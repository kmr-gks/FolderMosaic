using System.ComponentModel;
using System.Diagnostics;

namespace FolderMosaic;

/// <summary>Administrator rights, which let a scan read folders that are closed to the user.</summary>
internal static class Elevation
{
    private const int CancelledByUser = 1223; // ERROR_CANCELLED

    public static bool IsElevated { get; } = Environment.IsPrivilegedProcess;

    /// <summary>Starts another copy of the app as administrator, after Windows has asked the user.</summary>
    /// <param name="folder">The folder it scans at once, if any.</param>
    /// <returns>Whether it started; false if the user said no.</returns>
    /// <exception cref="Win32Exception">Windows could not start it.</exception>
    public static bool TryStartElevated(string? folder)
    {
        var start = new ProcessStartInfo(Environment.ProcessPath!) { UseShellExecute = true, Verb = "runas" };
        if (folder is not null)
        {
            start.ArgumentList.Add(folder);
        }

        try
        {
            Process.Start(start)?.Dispose();
            return true;
        }
        catch (Win32Exception error) when (error.NativeErrorCode == CancelledByUser)
        {
            return false;
        }
    }
}
