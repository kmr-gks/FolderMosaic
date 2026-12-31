using System.Runtime.Versioning;
using System.Security.AccessControl;
using System.Security.Principal;

namespace FolderMosaic.Core.Tests;

[SupportedOSPlatform("windows")]
public sealed class WindowsScannerTests : IDisposable
{
    private readonly TestFolder _root = new();

    public void Dispose() => _root.Dispose();

    [WindowsFact]
    public async Task DoesNotFollowJunctions()
    {
        _root.Write("real/file.bin", 100);
        TestFolder.Run("cmd.exe", "/c", "mklink", "/J", _root.GetPath("link"), _root.GetPath("real"));
        Assert.True(File.Exists(_root.GetPath("link/file.bin")));

        var root = await _root.ScanAsync();

        Assert.Equal(100, root.TotalSize);
        Assert.Equal("real", Assert.Single(root.Children).Name);
        Directory.Delete(_root.GetPath("link")); // The recursive cleanup can't remove a junction.
    }

    [WindowsFact]
    public async Task ReportsFoldersThatCannotBeRead()
    {
        _root.Write("open/file.bin", 5);
        var locked = Directory.CreateDirectory(_root.GetPath("locked"));
        var rule = new FileSystemAccessRule(
            WindowsIdentity.GetCurrent().User!, FileSystemRights.ListDirectory, AccessControlType.Deny);
        var security = locked.GetAccessControl();
        security.AddAccessRule(rule);
        locked.SetAccessControl(security);
        try
        {
            var root = await _root.ScanAsync();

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

    [WindowsFact]
    public async Task MeasuresCompressedFilesOnDisk()
    {
        _root.Write("zeros.bin", 1_000_000);
        TestFolder.Run("compact.exe", "/c", _root.GetPath("zeros.bin"));
        Assert.True(File.GetAttributes(_root.GetPath("zeros.bin")).HasFlag(FileAttributes.Compressed));

        var root = await _root.ScanAsync();

        Assert.Equal(1_000_000, root.TotalSize);
        Assert.InRange(root.TotalPhysicalSize, 0, 500_000);
    }

    [WindowsFact]
    public void NormalizesPaths()
    {
        Assert.Equal(@"C:\", FolderScanner.NormalizePath("C:"));
        Assert.Equal(@"C:\", FolderScanner.NormalizePath(@"C:\"));
        Assert.Equal(@"C:\Windows", FolderScanner.NormalizePath(@" ""C:\Windows\"" "));
    }

    [Theory]
    [InlineData(@"C:\a", @"\\?\C:\a")]
    [InlineData(@"\\server\share\a", @"\\?\UNC\server\share\a")]
    [InlineData(@"\\?\C:\a", @"\\?\C:\a")]
    public void AddsLongPathPrefix(string input, string expected) =>
        Assert.Equal(expected, WindowsDirectory.ToExtendedPath(input));
}
