using System.Diagnostics;

namespace FolderMosaic.Core.Tests;

/// <summary>A temporary folder that is deleted with everything in it.</summary>
internal sealed class TestFolder : IDisposable
{
    public string Root { get; } = Directory.CreateTempSubdirectory("FolderMosaicTests").FullName;

    public void Dispose() => Directory.Delete(Root, recursive: true);

    public string GetPath(string relativePath) =>
        Path.Combine(Root, relativePath.Replace('/', Path.DirectorySeparatorChar));

    public void Write(string relativePath, int length)
    {
        var path = GetPath(relativePath);
        Directory.CreateDirectory(Path.GetDirectoryName(path)!);
        File.WriteAllBytes(path, new byte[length]);
    }

    public async Task<FolderNode> ScanAsync()
    {
        var scanner = FolderScanner.Start(Root);
        await scanner.Completion.WaitAsync(TimeSpan.FromSeconds(20));
        return scanner.Root;
    }

    public static string Run(string program, params string[] arguments)
    {
        using var process = Process.Start(new ProcessStartInfo(program, arguments)
        {
            CreateNoWindow = true,
            RedirectStandardOutput = true,
        })!;
        var output = process.StandardOutput.ReadToEnd();
        process.WaitForExit();
        Assert.Equal(0, process.ExitCode);
        return output;
    }
}
