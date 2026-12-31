namespace FolderMosaic.Core.Tests;

/// <summary>A test that only makes sense on Windows.</summary>
public sealed class WindowsFactAttribute : FactAttribute
{
    public WindowsFactAttribute() => Skip = OperatingSystem.IsWindows() ? null : "Windows only";
}

/// <summary>A test that only makes sense on macOS.</summary>
public sealed class MacFactAttribute : FactAttribute
{
    public MacFactAttribute() => Skip = OperatingSystem.IsMacOS() ? null : "macOS only";
}
