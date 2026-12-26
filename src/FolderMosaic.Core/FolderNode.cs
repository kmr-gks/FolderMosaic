namespace FolderMosaic.Core;

/// <summary>
/// One folder in the scanned tree. Scanner threads write to it while the UI thread reads it,
/// so totals are updated atomically and <see cref="Children"/> is replaced as a whole.
/// </summary>
public sealed class FolderNode
{
    private FolderNode[] _children = [];
    private long _ownSize;
    private long _ownPhysicalSize;
    private long _ownFileCount;
    private long _totalSize;
    private long _totalPhysicalSize;
    private long _totalFileCount;
    private long _totalFolderCount;
    private long _totalInaccessibleCount;
    private long _lastActivityTicks;
    private volatile bool _isInaccessible;

    /// <param name="name">Folder name, or the full path for the root.</param>
    /// <param name="parent">Containing folder, or null for the root.</param>
    public FolderNode(string name, FolderNode? parent)
    {
        Name = name;
        Parent = parent;
    }

    public string Name { get; }

    public FolderNode? Parent { get; }

    public IReadOnlyList<FolderNode> Children => Volatile.Read(ref _children);

    public long TotalSize => Interlocked.Read(ref _totalSize);

    public long TotalPhysicalSize => Interlocked.Read(ref _totalPhysicalSize);

    public long TotalFileCount => Interlocked.Read(ref _totalFileCount);

    public long TotalFolderCount => Interlocked.Read(ref _totalFolderCount);

    public long TotalInaccessibleCount => Interlocked.Read(ref _totalInaccessibleCount);

    /// <summary>Whether this folder itself could not be read completely.</summary>
    public bool IsInaccessible => _isInaccessible;

    /// <summary>Newest creation or write time among the direct entries (UTC), or null if unknown.</summary>
    public DateTime? LastActivityUtc
    {
        get
        {
            var ticks = Interlocked.Read(ref _lastActivityTicks);
            return ticks == 0 ? null : new DateTime(ticks, DateTimeKind.Utc);
        }
    }

    public string FullPath => Parent is null ? Name : Path.Join(Parent.FullPath, Name);

    /// <summary>The metric for everything in this folder, at any depth.</summary>
    public long GetTotal(FolderMetric metric) => metric switch
    {
        FolderMetric.Size => TotalSize,
        FolderMetric.PhysicalSize => TotalPhysicalSize,
        FolderMetric.FileCount => TotalFileCount,
        _ => throw new ArgumentOutOfRangeException(nameof(metric)),
    };

    /// <summary>The metric for the files directly in this folder.</summary>
    public long GetOwn(FolderMetric metric) => metric switch
    {
        FolderMetric.Size => Interlocked.Read(ref _ownSize),
        FolderMetric.PhysicalSize => Interlocked.Read(ref _ownPhysicalSize),
        FolderMetric.FileCount => Interlocked.Read(ref _ownFileCount),
        _ => throw new ArgumentOutOfRangeException(nameof(metric)),
    };

    /// <summary>Records what was found directly in this folder and adds it to every ancestor.</summary>
    public void SetContents(in FolderContents contents)
    {
        _isInaccessible = contents.IsInaccessible;
        Interlocked.Exchange(ref _ownSize, contents.Size);
        Interlocked.Exchange(ref _ownPhysicalSize, contents.PhysicalSize);
        Interlocked.Exchange(ref _ownFileCount, contents.FileCount);
        Interlocked.Exchange(ref _lastActivityTicks, contents.LastActivityUtc?.Ticks ?? 0);
        Volatile.Write(ref _children, contents.Children);

        for (var node = this; node is not null; node = node.Parent)
        {
            Interlocked.Add(ref node._totalSize, contents.Size);
            Interlocked.Add(ref node._totalPhysicalSize, contents.PhysicalSize);
            Interlocked.Add(ref node._totalFileCount, contents.FileCount);
            Interlocked.Add(ref node._totalFolderCount, contents.Children.Length);
            Interlocked.Add(ref node._totalInaccessibleCount, contents.IsInaccessible ? 1 : 0);
        }
    }
}

/// <summary>What a scan found directly inside one folder.</summary>
public readonly record struct FolderContents(
    FolderNode[] Children,
    long Size,
    long PhysicalSize,
    long FileCount,
    DateTime? LastActivityUtc,
    bool IsInaccessible);

/// <summary>The value that is compared between folders.</summary>
public enum FolderMetric
{
    Size,
    PhysicalSize,
    FileCount,
}
