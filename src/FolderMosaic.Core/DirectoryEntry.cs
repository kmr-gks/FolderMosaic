using System.ComponentModel;

namespace FolderMosaic.Core;

/// <summary>One entry of a directory listing.</summary>
/// <param name="IsLink">
/// Links and mount points lead to data that lives elsewhere, so counting them would count it twice.
/// </param>
/// <param name="PhysicalLength">Space taken on disk.</param>
internal readonly record struct DirectoryEntry(
    string Name,
    bool IsDirectory,
    bool IsLink,
    long Length,
    long PhysicalLength,
    DateTime CreationTimeUtc,
    DateTime LastWriteTimeUtc)
{
    /// <summary>Lists a directory with the calls of the current system, without "." and "..".</summary>
    /// <exception cref="Win32Exception">The directory could not be read, or not to the end.</exception>
    public static IEnumerable<DirectoryEntry> Enumerate(string path) =>
        OperatingSystem.IsWindows() ? WindowsDirectory.Enumerate(path)
        : OperatingSystem.IsMacOS() ? MacDirectory.Enumerate(path)
        : throw new PlatformNotSupportedException();
}
