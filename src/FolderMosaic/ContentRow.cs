using System.ComponentModel;
using FolderMosaic.Core;

namespace FolderMosaic;

/// <summary>One line of the list: a subfolder, or the files directly in the folder.</summary>
public sealed class ContentRow(FolderNode folder, bool isFiles) : INotifyPropertyChanged
{
    public event PropertyChangedEventHandler? PropertyChanged;

    /// <summary>The subfolder, or the containing folder when <see cref="IsFiles"/> is set.</summary>
    public FolderNode Folder => folder;

    public bool IsFiles => isFiles;

    public string Name => isFiles ? TileText.GetFilesName(folder) : folder.Name;

    public TileKind Kind => isFiles ? TileKind.Files : TileKind.Folder;

    public long Value { get; private set; }

    public string ValueText { get; private set; } = "";

    public string ShareText { get; private set; } = "";

    /// <summary>Share of the folder being viewed, from 0 to 1.</summary>
    public double Share { get; private set; }

    public bool HasWarning => !isFiles && folder.TotalInaccessibleCount > 0;

    public string Details => isFiles ? $"{Name}\n{ValueText}" : $"{Name}\n{TileText.DescribeFolder(folder)}";

    public override string ToString() => $"{Name} {ValueText} {ShareText}";

    public void Update(FolderMetric metric, long total)
    {
        Value = isFiles ? folder.GetOwn(metric) : folder.GetTotal(metric);
        ValueText = ValueFormatter.Format(Value, metric);
        Share = TileText.GetShare(Value, total);
        ShareText = Share.ToString("P1");
        PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(null));
    }
}
