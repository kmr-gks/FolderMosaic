using System.ComponentModel;
using System.Threading.Channels;

namespace FolderMosaic.Core;

/// <summary>
/// Scans a folder tree in the background, breadth first. <see cref="Root"/> can be read at any time
/// and fills up while the scan runs.
/// </summary>
public sealed class FolderScanner
{
    private const FileAttributes RecallOnDataAccess = (FileAttributes)0x00400000;

    private const FileAttributes PhysicalSizeDiffers =
        FileAttributes.Compressed | FileAttributes.SparseFile | FileAttributes.Offline | RecallOnDataAccess;

    private readonly Channel<FolderNode> _queue = Channel.CreateUnbounded<FolderNode>();
    private readonly CancellationToken _cancellation;
    private long _pending = 1;
    private long _processed;

    private FolderScanner(string rootPath, CancellationToken cancellation)
    {
        Root = new FolderNode(rootPath, null);
        _cancellation = cancellation;
        _queue.Writer.TryWrite(Root);
        Completion = Task.WhenAll(
            Enumerable.Range(0, Math.Clamp(Environment.ProcessorCount, 2, 8)).Select(_ => Task.Run(WorkAsync)));
    }

    public FolderNode Root { get; }

    /// <summary>Folders found but not read yet.</summary>
    public long PendingCount => Interlocked.Read(ref _pending);

    /// <summary>Folders read so far.</summary>
    public long ProcessedCount => Interlocked.Read(ref _processed);

    /// <summary>Ends when the whole tree is read, or is canceled when the scan is stopped.</summary>
    public Task Completion { get; }

    /// <exception cref="ArgumentException">The path is empty or malformed.</exception>
    /// <exception cref="DirectoryNotFoundException">The path is not an existing folder.</exception>
    public static FolderScanner Start(string path, CancellationToken cancellation = default)
    {
        var fullPath = NormalizePath(path);
        if (!Directory.Exists(fullPath))
        {
            throw new DirectoryNotFoundException($"フォルダが見つかりません: {fullPath}");
        }

        return new FolderScanner(fullPath, cancellation);
    }

    internal static string NormalizePath(string path)
    {
        var trimmed = path.Trim().Trim('"');
        if (trimmed.Length == 2 && trimmed[1] == ':')
        {
            trimmed += '\\'; // "C:" alone would mean the current folder on that drive.
        }

        return Path.TrimEndingDirectorySeparator(Path.GetFullPath(trimmed));
    }

    private async Task WorkAsync()
    {
        try
        {
            await ProcessQueueAsync().ConfigureAwait(false);
        }
        catch (Exception error)
        {
            _queue.Writer.TryComplete(error); // Otherwise the other workers would wait forever.
            throw;
        }
    }

    private async Task ProcessQueueAsync()
    {
        await foreach (var folder in _queue.Reader.ReadAllAsync(_cancellation).ConfigureAwait(false))
        {
            _cancellation.ThrowIfCancellationRequested();
            var contents = Read(folder);
            folder.SetContents(contents);

            Interlocked.Add(ref _pending, contents.Children.Length);
            foreach (var child in contents.Children)
            {
                _queue.Writer.TryWrite(child);
            }

            Interlocked.Increment(ref _processed);
            if (Interlocked.Decrement(ref _pending) == 0)
            {
                _queue.Writer.TryComplete();
            }
        }
    }

    private FolderContents Read(FolderNode folder)
    {
        var path = folder.FullPath;
        var children = new List<FolderNode>();
        long size = 0;
        long physicalSize = 0;
        long fileCount = 0;
        DateTime? lastActivity = null;
        var isInaccessible = false;

        try
        {
            foreach (var entry in NativeDirectory.Enumerate(path))
            {
                _cancellation.ThrowIfCancellationRequested();

                var activity = entry.CreationTimeUtc > entry.LastWriteTimeUtc
                    ? entry.CreationTimeUtc
                    : entry.LastWriteTimeUtc;
                if (lastActivity is null || activity > lastActivity)
                {
                    lastActivity = activity;
                }

                if (entry.IsDirectory)
                {
                    if (!entry.IsLink)
                    {
                        children.Add(new FolderNode(entry.Name, folder));
                    }

                    continue;
                }

                fileCount++;
                if (!entry.IsLink)
                {
                    size += entry.Length;
                    physicalSize += (entry.Attributes & PhysicalSizeDiffers) != 0
                        ? NativeDirectory.GetPhysicalSize(Path.Join(path, entry.Name)) ?? entry.Length
                        : entry.Length;
                }
            }
        }
        catch (Win32Exception)
        {
            // Usually "access denied". Keep whatever was read before the error.
            isInaccessible = true;
        }

        return new FolderContents([.. children], size, physicalSize, fileCount, lastActivity, isInaccessible);
    }
}
