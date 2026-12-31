using System.Buffers.Binary;
using System.ComponentModel;
using System.Runtime.InteropServices;
using System.Text;
using Microsoft.Win32.SafeHandles;

namespace FolderMosaic.Core;

/// <summary>
/// Lists directories through getattrlistbulk, which returns names, sizes and dates of many entries
/// at once. The .NET enumeration API does not expose the space taken on disk or mount points.
/// </summary>
internal static partial class MacDirectory
{
    // From <sys/attr.h> and <sys/vnode.h>.
    internal const uint ReturnedAttributes = 0x80000000;
    internal const uint EntryError = 0x20000000;
    internal const uint EntryName = 0x00000001;
    internal const uint ObjectType = 0x00000008;
    internal const uint CreationTime = 0x00000200;
    internal const uint ModificationTime = 0x00000400;
    internal const uint MountStatus = 0x00000004;
    internal const uint AllocatedSize = 0x00000004;
    internal const uint DataLength = 0x00000200;
    internal const uint IsMountPoint = 0x00000001;
    internal const uint RegularFile = 1;
    internal const uint DirectoryType = 2;
    internal const uint SymbolicLink = 5;

    private const int BufferSize = 128 * 1024;
    private const int OpenDirectoryReadOnly = 0x00100000 | 0x01000000; // O_DIRECTORY | O_CLOEXEC
    private const int Interrupted = 4; // EINTR

    private static readonly Lazy<int> DownloadsOff = new(TurnOffDownloads);

    /// <summary>Lists a directory, without "." and "..".</summary>
    /// <exception cref="Win32Exception">The directory could not be read, or not to the end.</exception>
    public static IEnumerable<DirectoryEntry> Enumerate(string path)
    {
        _ = DownloadsOff.Value;
        using var directory = Open(path, OpenDirectoryReadOnly);
        if (directory.IsInvalid)
        {
            throw new Win32Exception(Marshal.GetLastPInvokeError());
        }

        var request = new AttributeList
        {
            BitmapCount = 5,
            Common = ReturnedAttributes | EntryError | EntryName | ObjectType | CreationTime | ModificationTime,
            Directory = MountStatus,
            File = AllocatedSize | DataLength,
        };
        var buffer = new byte[BufferSize];
        while (true)
        {
            var count = GetAttributesInBulk(directory, ref request, buffer, buffer.Length, 0);
            if (count == 0)
            {
                yield break;
            }

            if (count < 0)
            {
                var error = Marshal.GetLastPInvokeError();
                if (error == Interrupted)
                {
                    continue;
                }

                throw new Win32Exception(error);
            }

            var offset = 0;
            for (var i = 0; i < count; i++)
            {
                if (Parse(buffer.AsSpan(offset), out var length) is { } entry)
                {
                    yield return entry;
                }

                offset += length;
            }
        }
    }

    /// <summary>Reads one packed entry, or returns null if the system reported an error for it.</summary>
    /// <param name="data">Starts at the entry; may contain more after it.</param>
    /// <param name="length">Bytes the entry takes.</param>
    internal static DirectoryEntry? Parse(ReadOnlySpan<byte> data, out int length)
    {
        length = BinaryPrimitives.ReadInt32LittleEndian(data);

        // Five words say which attributes follow. Those come in a fixed order, each aligned to 4 bytes.
        var common = BinaryPrimitives.ReadUInt32LittleEndian(data[4..]);
        var directory = BinaryPrimitives.ReadUInt32LittleEndian(data[12..]);
        var file = BinaryPrimitives.ReadUInt32LittleEndian(data[16..]);
        var position = 24;

        if ((common & EntryError) != 0 && ReadUInt32(data, ref position) != 0)
        {
            return null;
        }

        var name = "";
        if ((common & EntryName) != 0)
        {
            var start = position + (int)ReadUInt32(data, ref position);
            var size = (int)ReadUInt32(data, ref position);
            name = Encoding.UTF8.GetString(data.Slice(start, size).TrimEnd((byte)0));
        }

        var type = (common & ObjectType) != 0 ? ReadUInt32(data, ref position) : 0;
        var created = (common & CreationTime) != 0 ? ReadTime(data, ref position) : DateTime.UnixEpoch;
        var modified = (common & ModificationTime) != 0 ? ReadTime(data, ref position) : DateTime.UnixEpoch;
        var mountStatus = (directory & MountStatus) != 0 ? ReadUInt32(data, ref position) : 0;
        var physicalLength = (file & AllocatedSize) != 0 ? ReadInt64(data, ref position) : 0;
        var dataLength = (file & DataLength) != 0 ? ReadInt64(data, ref position) : 0;

        var isFile = type == RegularFile;
        return new DirectoryEntry(
            name,
            type == DirectoryType,
            type == SymbolicLink || (mountStatus & IsMountPoint) != 0,
            isFile ? dataLength : 0,
            isFile ? physicalLength : 0,
            created,
            modified);
    }

    /// <summary>Reading a folder that exists only in iCloud would download it. Makes such reads fail instead.</summary>
    private static int TurnOffDownloads()
    {
        const int materializeDatalessFiles = 3;
        const int wholeProcess = 0;
        const int off = 1;
        return SetIoPolicy(materializeDatalessFiles, wholeProcess, off);
    }

    private static uint ReadUInt32(ReadOnlySpan<byte> data, ref int position)
    {
        var value = BinaryPrimitives.ReadUInt32LittleEndian(data[position..]);
        position += sizeof(uint);
        return value;
    }

    private static long ReadInt64(ReadOnlySpan<byte> data, ref int position)
    {
        var value = BinaryPrimitives.ReadInt64LittleEndian(data[position..]);
        position += sizeof(long);
        return value;
    }

    private static DateTime ReadTime(ReadOnlySpan<byte> data, ref int position)
    {
        var seconds = ReadInt64(data, ref position);
        var nanoseconds = ReadInt64(data, ref position);

        // Broken file systems report nonsense dates; treat them as "very old" instead of failing.
        var limit = (long)(DateTime.MaxValue - DateTime.UnixEpoch).TotalSeconds;
        return seconds < 0 || seconds >= limit
            ? DateTime.UnixEpoch
            : DateTime.UnixEpoch.AddSeconds(seconds).AddTicks(nanoseconds / 100);
    }

    // open is variadic in C, but without O_CREAT it takes no variadic argument, so this is safe on Apple silicon.
    [LibraryImport("libc", EntryPoint = "open", StringMarshalling = StringMarshalling.Utf8, SetLastError = true)]
    private static partial SafeFileHandle Open(string path, int flags);

    [LibraryImport("libc", EntryPoint = "getattrlistbulk", SetLastError = true)]
    private static partial int GetAttributesInBulk(
        SafeFileHandle directory, ref AttributeList request, [Out] byte[] buffer, nint bufferSize, ulong options);

    [LibraryImport("libc", EntryPoint = "setiopolicy_np")]
    private static partial int SetIoPolicy(int type, int scope, int policy);

    [StructLayout(LayoutKind.Sequential)]
    private struct AttributeList
    {
        public ushort BitmapCount;
        public ushort Reserved;
        public uint Common;
        public uint Volume;
        public uint Directory;
        public uint File;
        public uint Fork;
    }
}
