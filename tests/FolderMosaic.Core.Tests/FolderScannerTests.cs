using System.Diagnostics;
using System.Security.AccessControl;
using System.Security.Principal;

namespace FolderMosaic.Core.Tests;

public sealed class FolderScannerTests : IDisposable
{
    private readonly string _root = Directory.CreateTempSubdirectory("FolderMosaicTests").FullName;

    public void Dispose() => Directory.Delete(_root, recursive: true);

    [Fact]
    public async Task AddsUpSizesAndCounts()
    {
        Write(@"top.bin", 10);
        Write(@"a\one.bin", 100);
        Write(@"a\b\two.bin", 1000);
        Directory.CreateDirectory(Path.Combine(_root, "empty"));

        var root = await ScanAsync(_root);

        Assert.Equal(1110, root.TotalSize);
        Assert.Equal(3, root.TotalFileCount);
        Assert.Equal(3, root.TotalFolderCount);
        Assert.Equal(0, root.TotalInaccessibleCount);
        var a = Assert.Single(root.Children, child => child.Name == "a");
        Assert.Equal(1100, a.TotalSize);
        Assert.Equal(Path.Combine(_root, "a"), a.FullPath);
        Assert.Equal(10, root.GetOwn(FolderMetric.Size));
    }

    [Fact]
    public async Task CountsEveryFolderInAWideTree()
    {
        for (var i = 0; i < 30; i++)
        {
            for (var j = 0; j < 10; j++)
            {
                Write($@"{i}\{j}\file.bin", 7);
            }
        }

        var scanner = FolderScanner.Start(_root);
        await scanner.Completion.WaitAsync(TimeSpan.FromSeconds(20));

        Assert.Equal(300 * 7, scanner.Root.TotalSize);
        Assert.Equal(330, scanner.Root.TotalFolderCount);
        Assert.Equal(331, scanner.ProcessedCount);
        Assert.Equal(0, scanner.PendingCount);
    }

    [Fact]
    public async Task DoesNotFollowJunctions()
    {
        Write(@"real\file.bin", 100);
        Run("cmd.exe", $"/c mklink /J \"{Path.Combine(_root, "link")}\" \"{Path.Combine(_root, "real")}\"");
        Assert.True(File.Exists(Path.Combine(_root, "link", "file.bin")));

        var root = await ScanAsync(_root);

        Assert.Equal(100, root.TotalSize);
        Assert.Equal("real", Assert.Single(root.Children).Name);
        Directory.Delete(Path.Combine(_root, "link")); // The recursive cleanup can't remove a junction.
    }

    [Fact]
    public async Task ReadsPathsLongerThan260Characters()
    {
        var folder = string.Join('\\', Enumerable.Repeat(new string('x', 60), 6));
        Write(Path.Combine(folder, "file.bin"), 42);

        var root = await ScanAsync(_root);

        Assert.Equal(42, root.TotalSize);
        Assert.Equal(0, root.TotalInaccessibleCount);
    }

    [Fact]
    public async Task ReportsFoldersThatCannotBeRead()
    {
        Write(@"open\file.bin", 5);
        var locked = Directory.CreateDirectory(Path.Combine(_root, "locked"));
        var rule = new FileSystemAccessRule(
            WindowsIdentity.GetCurrent().User!, FileSystemRights.ListDirectory, AccessControlType.Deny);
        var security = locked.GetAccessControl();
        security.AddAccessRule(rule);
        locked.SetAccessControl(security);
        try
        {
            var root = await ScanAsync(_root);

            Assert.Equal(5, root.TotalSize);
            Assert.Equal(1, root.TotalInaccessibleCount);
            Assert.True(Assert.Single(root.Children, child => child.Name == "locked").IsInaccessible);
        }
        finally
        {
            security.RemoveAccessRule(rule);
            locked.SetAccessControl(security);
        }
    }

    [Fact]
    public async Task UsesTheLastWriteTimeForActivity()
    {
        Write(@"a\file.bin", 1);
        var file = Path.Combine(_root, "a", "file.bin");
        var written = new DateTime(2024, 5, 6, 7, 8, 9, DateTimeKind.Utc);
        File.SetCreationTimeUtc(file, new DateTime(2001, 1, 1, 0, 0, 0, DateTimeKind.Utc));
        File.SetLastWriteTimeUtc(file, written);

        var root = await ScanAsync(_root);

        Assert.Equal(written, Assert.Single(root.Children).LastActivityUtc);
    }

    [Fact]
    public async Task MeasuresCompressedFilesOnDisk()
    {
        Write("zeros.bin", 1_000_000);
        Run("compact.exe", $"/c \"{Path.Combine(_root, "zeros.bin")}\"");
        Assert.True(File.GetAttributes(Path.Combine(_root, "zeros.bin")).HasFlag(FileAttributes.Compressed));

        var root = await ScanAsync(_root);

        Assert.Equal(1_000_000, root.TotalSize);
        Assert.InRange(root.TotalPhysicalSize, 0, 500_000);
    }

    [Fact]
    public async Task StopsWhenCanceled()
    {
        using var cancellation = new CancellationTokenSource();
        cancellation.Cancel();

        var scanner = FolderScanner.Start(_root, cancellation.Token);

        await Assert.ThrowsAnyAsync<OperationCanceledException>(
            () => scanner.Completion.WaitAsync(TimeSpan.FromSeconds(20)));
    }

    [Fact]
    public void RejectsMissingFolder() =>
        Assert.Throws<DirectoryNotFoundException>(() => FolderScanner.Start(Path.Combine(_root, "missing")));

    [Theory]
    [InlineData("C:", @"C:\")]
    [InlineData(@"C:\", @"C:\")]
    [InlineData(@" ""C:\Windows\"" ", @"C:\Windows")]
    public void NormalizesPaths(string input, string expected) =>
        Assert.Equal(expected, FolderScanner.NormalizePath(input));

    [Theory]
    [InlineData(@"C:\a", @"\\?\C:\a")]
    [InlineData(@"\\server\share\a", @"\\?\UNC\server\share\a")]
    [InlineData(@"\\?\C:\a", @"\\?\C:\a")]
    public void AddsLongPathPrefix(string input, string expected) =>
        Assert.Equal(expected, NativeDirectory.ToExtendedPath(input));

    private static async Task<FolderNode> ScanAsync(string path)
    {
        var scanner = FolderScanner.Start(path);
        await scanner.Completion.WaitAsync(TimeSpan.FromSeconds(20));
        return scanner.Root;
    }

    private static void Run(string program, string arguments)
    {
        using var process = Process.Start(new ProcessStartInfo(program, arguments)
        {
            CreateNoWindow = true,
            RedirectStandardOutput = true,
        })!;
        process.StandardOutput.ReadToEnd();
        process.WaitForExit();
        Assert.Equal(0, process.ExitCode);
    }

    private void Write(string relativePath, int length)
    {
        var path = Path.Combine(_root, relativePath);
        Directory.CreateDirectory(Path.GetDirectoryName(path)!);
        File.WriteAllBytes(path, new byte[length]);
    }
}
