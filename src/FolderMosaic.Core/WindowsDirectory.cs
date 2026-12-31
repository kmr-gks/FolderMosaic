using System.ComponentModel;
using System.Runtime.InteropServices;
using Microsoft.Win32.SafeHandles;

namespace FolderMosaic.Core;

/// <summary>
/// Lists directories through Win32. The .NET enumeration API does not expose the reparse tag,
/// which is needed to tell links from cloud files.
/// </summary>
internal static partial class WindowsDirectory
{
    private const uint SymbolicLinkTag = 0xA000000C;
    private const uint MountPointTag = 0xA0000003;
    private const FileAttributes RecallOnDataAccess = (FileAttributes)0x00400000;

    private const FileAttributes PhysicalSizeDiffers =
        FileAttributes.Compressed | FileAttributes.SparseFile | FileAttributes.Offline | RecallOnDataAccess;

    private const int FindExInfoBasic = 1;
    private const int FindExSearchNameMatch = 0;
    private const int FindFirstExLargeFetch = 2;
    private const int ErrorSuccess = 0;
    private const int ErrorFileNotFound = 2;
    private const int ErrorNoMoreFiles = 18;
    private const uint InvalidFileSize = 0xFFFFFFFF;

    /// <summary>Lists a directory, without "." and "..".</summary>
    /// <exception cref="Win32Exception">The directory could not be read, or not to the end.</exception>
    public static IEnumerable<DirectoryEntry> Enumerate(string path)
    {
        using var handle = FindFirstFileEx(
            ToExtendedPath(Path.Join(path, "*")),
            FindExInfoBasic,
            out var data,
            FindExSearchNameMatch,
            0,
            FindFirstExLargeFetch);

        if (handle.IsInvalid)
        {
            var error = Marshal.GetLastPInvokeError();
            if (error == ErrorFileNotFound)
            {
                yield break; // The root of an empty drive has no entries at all.
            }

            throw new Win32Exception(error);
        }

        do
        {
            if (data.FileName is not ("." or ".."))
            {
                yield return ToEntry(path, data);
            }
        }
        while (FindNextFile(handle, out data));

        var endReason = Marshal.GetLastPInvokeError();
        if (endReason != ErrorNoMoreFiles)
        {
            throw new Win32Exception(endReason);
        }
    }

    private static DirectoryEntry ToEntry(string path, in FindData data)
    {
        var isDirectory = (data.Attributes & FileAttributes.Directory) != 0;

        // Other reparse points, such as OneDrive files, are ordinary content.
        var isLink = (data.Attributes & FileAttributes.ReparsePoint) != 0
            && data.Reserved0 is SymbolicLinkTag or MountPointTag;
        var length = ((long)data.FileSizeHigh << 32) | data.FileSizeLow;
        var physicalLength = !isDirectory && !isLink && (data.Attributes & PhysicalSizeDiffers) != 0
            ? GetPhysicalSize(Path.Join(path, data.FileName)) ?? length
            : length;
        return new DirectoryEntry(
            data.FileName,
            isDirectory,
            isLink,
            length,
            physicalLength,
            ToDateTime(data.CreationTime),
            ToDateTime(data.LastWriteTime));
    }

    /// <summary>Space a compressed, sparse or cloud file takes on disk, or null if it can't be read.</summary>
    private static long? GetPhysicalSize(string filePath)
    {
        var low = GetCompressedFileSize(ToExtendedPath(filePath), out var high);
        if (low == InvalidFileSize && Marshal.GetLastPInvokeError() != ErrorSuccess)
        {
            return null;
        }

        return ((long)high << 32) | low;
    }

    /// <summary>Adds the prefix that lifts the 260-character path limit.</summary>
    internal static string ToExtendedPath(string path)
    {
        if (path.StartsWith(@"\\?\", StringComparison.Ordinal) || path.StartsWith(@"\\.\", StringComparison.Ordinal))
        {
            return path;
        }

        return path.StartsWith(@"\\", StringComparison.Ordinal)
            ? string.Concat(@"\\?\UNC\", path.AsSpan(2))
            : @"\\?\" + path;
    }

    private static DateTime ToDateTime(System.Runtime.InteropServices.ComTypes.FILETIME time)
    {
        var ticks = ((long)time.dwHighDateTime << 32) | (uint)time.dwLowDateTime;

        // Broken file systems report nonsense dates; treat them as "very old" instead of failing.
        return ticks < 0 || ticks > DateTime.MaxValue.ToFileTimeUtc()
            ? DateTime.FromFileTimeUtc(0)
            : DateTime.FromFileTimeUtc(ticks);
    }

    [DllImport("kernel32.dll", EntryPoint = "FindFirstFileExW", CharSet = CharSet.Unicode, SetLastError = true)]
    private static extern SafeFindHandle FindFirstFileEx(
        string fileName, int infoLevel, out FindData data, int searchOp, nint searchFilter, int flags);

    [DllImport("kernel32.dll", EntryPoint = "FindNextFileW", CharSet = CharSet.Unicode, SetLastError = true)]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static extern bool FindNextFile(SafeFindHandle handle, out FindData data);

    [LibraryImport("kernel32.dll")]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static partial bool FindClose(nint handle);

    [LibraryImport("kernel32.dll", EntryPoint = "GetCompressedFileSizeW", StringMarshalling = StringMarshalling.Utf16, SetLastError = true)]
    private static partial uint GetCompressedFileSize(string fileName, out uint high);

    private sealed class SafeFindHandle() : SafeHandleZeroOrMinusOneIsInvalid(ownsHandle: true)
    {
        protected override bool ReleaseHandle() => FindClose(handle);
    }

    [StructLayout(LayoutKind.Sequential, CharSet = CharSet.Unicode)]
    private struct FindData
    {
        public FileAttributes Attributes;
        public System.Runtime.InteropServices.ComTypes.FILETIME CreationTime;
        public System.Runtime.InteropServices.ComTypes.FILETIME LastAccessTime;
        public System.Runtime.InteropServices.ComTypes.FILETIME LastWriteTime;
        public uint FileSizeHigh;
        public uint FileSizeLow;
        public uint Reserved0;
        public uint Reserved1;
        [MarshalAs(UnmanagedType.ByValTStr, SizeConst = 260)]
        public string FileName;
        [MarshalAs(UnmanagedType.ByValTStr, SizeConst = 14)]
        public string AlternateFileName;
    }
}
