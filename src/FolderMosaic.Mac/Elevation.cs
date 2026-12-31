using System.Diagnostics;

namespace FolderMosaic;

/// <summary>Administrator rights, which let a scan read folders that are closed to the user.</summary>
internal static class Elevation
{
    // osascript receives the command as an argument, so that no path has to be escaped for AppleScript.
    private const string Script =
        "on run argv\ndo shell script (item 1 of argv) with administrator privileges\nend run";

    private const string CancelledByUser = "(-128)";

    public static bool IsElevated { get; } = Environment.IsPrivilegedProcess;

    /// <summary>Starts another copy of the app as administrator, after macOS has asked for the password.</summary>
    /// <param name="folder">The folder it scans at once, if any.</param>
    /// <returns>Whether it started; false if the user canceled.</returns>
    /// <exception cref="InvalidOperationException">macOS could not start it.</exception>
    public static async Task<bool> TryStartElevatedAsync(string? folder)
    {
        var start = new ProcessStartInfo("/usr/bin/osascript") { RedirectStandardError = true, UseShellExecute = false };
        start.ArgumentList.Add("-e");
        start.ArgumentList.Add(Script);
        start.ArgumentList.Add(CreateCommand(Environment.ProcessPath!, folder));

        using var process = Process.Start(start)!;
        var error = await process.StandardError.ReadToEndAsync();
        await process.WaitForExitAsync();
        if (process.ExitCode == 0)
        {
            return true;
        }

        return error.Contains(CancelledByUser, StringComparison.Ordinal)
            ? false
            : throw new InvalidOperationException(error.Trim());
    }

    /// <summary>A shell command that starts the app and returns at once.</summary>
    internal static string CreateCommand(string program, string? folder)
    {
        var command = Quote(program) + (folder is null ? "" : " " + Quote(folder));
        return command + " > /dev/null 2>&1 &";
    }

    private static string Quote(string value) => "'" + value.Replace("'", @"'\''") + "'";
}
