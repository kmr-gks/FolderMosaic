using FolderMosaic.Core;

namespace FolderMosaic;

/// <summary>Wording shared by the treemap and the list.</summary>
internal static class TileText
{
    public static string GetName(Tile tile) => tile.Kind switch
    {
        TileKind.Files => GetFilesName(tile.Folder),
        TileKind.Others => $"ほか {tile.Count:N0} フォルダ",
        _ => tile.Folder.Name,
    };

    /// <summary>The name without a count, for when there is no room for the whole name.</summary>
    public static string GetShortName(Tile tile) => tile.Kind switch
    {
        TileKind.Files => "ファイル",
        TileKind.Others => "ほか",
        _ => tile.Folder.Name,
    };

    /// <summary>Names the files directly in a folder, which are always shown together.</summary>
    public static string GetFilesName(FolderNode folder) =>
        $"ファイル {folder.GetOwn(FolderMetric.FileCount):N0}個";

    public static string Describe(Tile tile, FolderMetric metric, FolderNode viewed)
    {
        var share = GetShare(tile.Value, viewed.GetTotal(metric));
        var title = tile.Kind switch
        {
            TileKind.Files => $"「{tile.Folder.Name}」の直下の{GetName(tile)}",
            TileKind.Others => $"「{tile.Folder.Name}」の小さなフォルダ {tile.Count:N0}個",
            _ => GetName(tile),
        };
        var heading = $"{title}\n{ValueFormatter.Format(tile.Value, metric)}　(表示中の {share:P1})";
        return tile.Kind == TileKind.Folder ? $"{heading}\n{DescribeFolder(tile.Folder)}" : heading;
    }

    public static string DescribeFolder(FolderNode folder)
    {
        var text = $"サイズ {ValueFormatter.FormatSize(folder.TotalSize)}"
            + $"　ディスク上 {ValueFormatter.FormatSize(folder.TotalPhysicalSize)}"
            + $"\nファイル {folder.TotalFileCount:N0}　フォルダ {folder.TotalFolderCount:N0}";
        if (folder.LastActivityUtc is { } activity)
        {
            text += $"\n直下の最終更新 {activity.ToLocalTime():g}";
        }

        return folder.TotalInaccessibleCount > 0
            ? $"{text}\n⚠ 読み取れないフォルダ {folder.TotalInaccessibleCount:N0}"
            : text;
    }

    /// <summary>A share from 0 to 1. Totals keep changing during a scan, so it is limited to that range.</summary>
    public static double GetShare(long value, long total) =>
        total <= 0 ? 0 : Math.Clamp((double)value / total, 0, 1);
}
