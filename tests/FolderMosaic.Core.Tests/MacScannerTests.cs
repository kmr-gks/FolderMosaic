using System.Globalization;
using System.Runtime.Versioning;

namespace FolderMosaic.Core.Tests;

[UnsupportedOSPlatform("windows")]
public sealed class MacScannerTests : IDisposable
{
    private readonly TestFolder _root = new();

    public void Dispose() => _root.Dispose();

    [MacFact]
    public async Task DoesNotFollowSymbolicLinks()
    {
        _root.Write("real/file.bin", 100);
        Directory.CreateSymbolicLink(_root.GetPath("link"), _root.GetPath("real"));

        var root = await _root.ScanAsync();

        Assert.Equal(100, root.TotalSize);
        Assert.Equal("real", Assert.Single(root.Children).Name);
    }

    [MacFact]
    public async Task ReportsFoldersThatCannotBeRead()
    {
        _root.Write("open/file.bin", 5);
        _root.Write("locked/file.bin", 7);
        File.SetUnixFileMode(_root.GetPath("locked"), UnixFileMode.None);
        try
        {
            var root = await _root.ScanAsync();

            Assert.Equal(5, root.TotalSize);
            Assert.Equal(1, root.TotalInaccessibleCount);
            Assert.True(Assert.Single(root.Children, child => child.Name == "locked").IsInaccessible);
        }
        finally
        {
            File.SetUnixFileMode(
                _root.GetPath("locked"), UnixFileMode.UserRead | UnixFileMode.UserWrite | UnixFileMode.UserExecute);
        }
    }

    [MacFact]
    public async Task MeasuresSparseFilesOnDisk()
    {
        TestFolder.Run("/usr/bin/truncate", "-s", "50000000", _root.GetPath("sparse.bin"));

        var root = await _root.ScanAsync();

        Assert.Equal(50_000_000, root.TotalSize);
        Assert.InRange(root.TotalPhysicalSize, 0, 1_000_000);
    }

    [MacFact]
    public async Task ReadsFoldersThatNeedSeveralCalls()
    {
        for (var i = 0; i < 5000; i++)
        {
            _root.Write($"多い/とても長い名前のファイル-{i}.bin", 3);
        }

        var root = await _root.ScanAsync();

        Assert.Equal(5000, root.TotalFileCount);
        Assert.Equal(15_000, root.TotalSize);
        Assert.Equal("多い", Assert.Single(root.Children).Name);
    }

    [MacFact]
    public async Task AgreesWithSystemTools()
    {
        const string folder = "/usr/share";
        var scanner = FolderScanner.Start(folder);
        await scanner.Completion.WaitAsync(TimeSpan.FromSeconds(60));

        // Regular files only, hard links counted every time, like the scanner does.
        var script = $"find -x {folder} -type f -print0 2>/dev/null | xargs -0 stat -f '%z %b' | awk '{{s+=$1; b+=$2; n++}} END {{printf \"%.0f %.0f %d\", s, b*512, n}}'";
        var expected = TestFolder.Run("/bin/sh", "-c", script)
            .Split(' ').Select(value => long.Parse(value, CultureInfo.InvariantCulture)).ToArray();
        var linkText = TestFolder.Run("/bin/sh", "-c", $"find -x {folder} ! -type f ! -type d 2>/dev/null | wc -l");

        Assert.Equal(expected[0], scanner.Root.TotalSize);
        Assert.Equal(expected[1], scanner.Root.TotalPhysicalSize);
        Assert.Equal(
            expected[2] + long.Parse(linkText.Trim(), CultureInfo.InvariantCulture), scanner.Root.TotalFileCount);
    }

    [MacFact]
    public void NormalizesPaths()
    {
        var home = Environment.GetFolderPath(Environment.SpecialFolder.UserProfile);
        Assert.Equal("/", FolderScanner.NormalizePath("/"));
        Assert.Equal("/usr", FolderScanner.NormalizePath(" /usr/ "));
        Assert.Equal(home, FolderScanner.NormalizePath("~"));
        Assert.Equal(home + "/a", FolderScanner.NormalizePath("~/a"));
    }
}
