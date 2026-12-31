namespace FolderMosaic.Core.Tests;

public sealed class FolderScannerTests : IDisposable
{
    private readonly TestFolder _root = new();

    public void Dispose() => _root.Dispose();

    [Fact]
    public async Task AddsUpSizesAndCounts()
    {
        _root.Write("top.bin", 10);
        _root.Write("a/one.bin", 100);
        _root.Write("a/b/two.bin", 1000);
        Directory.CreateDirectory(_root.GetPath("empty"));

        var root = await _root.ScanAsync();

        Assert.Equal(1110, root.TotalSize);
        Assert.Equal(3, root.TotalFileCount);
        Assert.Equal(3, root.TotalFolderCount);
        Assert.Equal(0, root.TotalInaccessibleCount);
        var a = Assert.Single(root.Children, child => child.Name == "a");
        Assert.Equal(1100, a.TotalSize);
        Assert.Equal(_root.GetPath("a"), a.FullPath);
        Assert.Equal(10, root.GetOwn(FolderMetric.Size));
    }

    [Fact]
    public async Task CountsEveryFolderInAWideTree()
    {
        for (var i = 0; i < 30; i++)
        {
            for (var j = 0; j < 10; j++)
            {
                _root.Write($"{i}/{j}/file.bin", 7);
            }
        }

        var scanner = FolderScanner.Start(_root.Root);
        await scanner.Completion.WaitAsync(TimeSpan.FromSeconds(20));

        Assert.Equal(300 * 7, scanner.Root.TotalSize);
        Assert.Equal(330, scanner.Root.TotalFolderCount);
        Assert.Equal(331, scanner.ProcessedCount);
        Assert.Equal(0, scanner.PendingCount);
    }

    [Fact]
    public async Task ReadsPathsLongerThan260Characters()
    {
        _root.Write(string.Join('/', Enumerable.Repeat(new string('x', 60), 6)) + "/file.bin", 42);

        var root = await _root.ScanAsync();

        Assert.Equal(42, root.TotalSize);
        Assert.Equal(0, root.TotalInaccessibleCount);
    }

    [Fact]
    public async Task UsesTheLastWriteTimeForActivity()
    {
        _root.Write("a/file.bin", 1);
        var file = _root.GetPath("a/file.bin");
        var written = new DateTime(2024, 5, 6, 7, 8, 9, DateTimeKind.Utc);
        File.SetCreationTimeUtc(file, new DateTime(2001, 1, 1, 0, 0, 0, DateTimeKind.Utc));
        File.SetLastWriteTimeUtc(file, written);

        var root = await _root.ScanAsync();

        Assert.Equal(written, Assert.Single(root.Children).LastActivityUtc);
    }

    [Fact]
    public async Task StopsWhenCanceled()
    {
        using var cancellation = new CancellationTokenSource();
        cancellation.Cancel();

        var scanner = FolderScanner.Start(_root.Root, cancellation.Token);

        await Assert.ThrowsAnyAsync<OperationCanceledException>(
            () => scanner.Completion.WaitAsync(TimeSpan.FromSeconds(20)));
    }

    [Fact]
    public void RejectsMissingFolder() =>
        Assert.Throws<DirectoryNotFoundException>(() => FolderScanner.Start(_root.GetPath("missing")));
}
