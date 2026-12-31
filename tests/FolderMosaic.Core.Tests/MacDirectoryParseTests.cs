using System.Text;

namespace FolderMosaic.Core.Tests;

/// <summary>Checks the decoding of macOS directory data, on any system.</summary>
public sealed class MacDirectoryParseTests
{
    private const uint CommonAttributes = MacDirectory.ReturnedAttributes
        | MacDirectory.EntryName | MacDirectory.ObjectType | MacDirectory.CreationTime | MacDirectory.ModificationTime;

    private static readonly DateTime Created = new(2020, 1, 2, 3, 4, 5, DateTimeKind.Utc);
    private static readonly DateTime Modified = new(2024, 5, 6, 7, 8, 9, DateTimeKind.Utc);

    [Fact]
    public void ReadsFiles()
    {
        var data = Build("写真.jpg", MacDirectory.RegularFile, null, (4096, 1234));

        var entry = MacDirectory.Parse([.. data, 0xFF, 0xFF], out var length);

        Assert.Equal(data.Length, length);
        Assert.Equal(new DirectoryEntry("写真.jpg", false, false, 1234, 4096, Created, Modified), entry);
    }

    [Theory]
    [InlineData(0u, false)]
    [InlineData(MacDirectory.IsMountPoint, true)]
    public void TellsMountPointsFromFolders(uint mountStatus, bool isLink)
    {
        var entry = MacDirectory.Parse(Build("Data", MacDirectory.DirectoryType, mountStatus, null), out _);

        Assert.Equal(new DirectoryEntry("Data", true, isLink, 0, 0, Created, Modified), entry);
    }

    [Fact]
    public void ReadsSymbolicLinksAsLinks()
    {
        var entry = MacDirectory.Parse(Build("link", MacDirectory.SymbolicLink, null, (0, 11)), out _);

        Assert.Equal(new DirectoryEntry("link", false, true, 0, 0, Created, Modified), entry);
    }

    [Fact]
    public void SkipsEntriesWithAnError()
    {
        var data = Build("broken", MacDirectory.RegularFile, null, null, error: 13);

        Assert.Null(MacDirectory.Parse(data, out var length));
        Assert.Equal(data.Length, length);
    }

    private static byte[] Build(
        string name, uint type, uint? mountStatus, (long Physical, long Data)? sizes, uint? error = null)
    {
        using var stream = new MemoryStream();
        using var writer = new BinaryWriter(stream);
        writer.Write(0); // Length, filled in below.
        writer.Write(CommonAttributes | (error is null ? 0 : MacDirectory.EntryError));
        writer.Write(0u);
        writer.Write(mountStatus is null ? 0 : MacDirectory.MountStatus);
        writer.Write(sizes is null ? 0 : MacDirectory.AllocatedSize | MacDirectory.DataLength);
        writer.Write(0u);
        if (error is { } code)
        {
            writer.Write(code);
        }

        var reference = (int)stream.Position;
        writer.Write(0L);
        writer.Write(type);
        WriteTime(writer, Created);
        WriteTime(writer, Modified);
        if (mountStatus is { } status)
        {
            writer.Write(status);
        }

        if (sizes is { } values)
        {
            writer.Write(values.Physical);
            writer.Write(values.Data);
        }

        // The name comes last, zero-terminated and padded; the reference is relative to itself.
        var start = (int)stream.Position;
        var bytes = Encoding.UTF8.GetBytes(name + "\0");
        writer.Write(bytes);
        writer.Write(new byte[(4 - (bytes.Length % 4)) % 4]);
        var length = (int)stream.Position;
        stream.Position = reference;
        writer.Write(start - reference);
        writer.Write(bytes.Length);
        stream.Position = 0;
        writer.Write(length);
        return stream.ToArray();
    }

    private static void WriteTime(BinaryWriter writer, DateTime time)
    {
        writer.Write((long)(time - DateTime.UnixEpoch).TotalSeconds);
        writer.Write(0L);
    }
}
