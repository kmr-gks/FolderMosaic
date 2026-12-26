using System.Windows.Media;
using FolderMosaic.Core;

namespace FolderMosaic;

/// <summary>Colours of the treemap: blue for folders, amber for files. Shades of blue show nesting only.</summary>
internal sealed class TilePalette
{
    private static readonly TilePalette Light = new(
        ["#cce3fd", "#b6d5f8", "#9dc8f7", "#84b9f3", "#6aabf1"], "#f8c471", "#191919");

    private static readonly TilePalette Dark = new(
        ["#0e3d7e", "#0f4a96", "#1757ac", "#1b64be", "#2370cd"], "#8a5210", "#ffffff");

    private readonly Brush[] _folders;
    private readonly Brush _files;

    private TilePalette(string[] folders, string files, string ink)
    {
        _folders = [.. folders.Select(ToBrush)];
        _files = ToBrush(files);
        Ink = ToBrush(ink);
    }

    /// <summary>For text, icons and outlines on any tile.</summary>
    public Brush Ink { get; }

    /// <summary>Picks the light or dark colours from the window's text colour.</summary>
    public static TilePalette For(Brush foreground) =>
        foreground is SolidColorBrush { Color: var color } && (color.R + color.G + color.B) > 3 * 128 ? Dark : Light;

    public Brush GetFill(TileKind kind, int level) =>
        kind == TileKind.Files ? _files : _folders[Math.Min(level, _folders.Length - 1)];

    private static Brush ToBrush(string color)
    {
        var brush = new SolidColorBrush((Color)ColorConverter.ConvertFromString(color));
        brush.Freeze();
        return brush;
    }
}
