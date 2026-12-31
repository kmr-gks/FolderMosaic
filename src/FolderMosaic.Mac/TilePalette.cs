using Avalonia.Media;
using Avalonia.Media.Immutable;
using Avalonia.Styling;
using FolderMosaic.Core;

namespace FolderMosaic;

/// <summary>Colours of the treemap, the same as on Windows: blue for folders, amber for files.</summary>
internal sealed class TilePalette
{
    private static readonly TilePalette Light = new(
        ["#cce3fd", "#b6d5f8", "#9dc8f7", "#84b9f3", "#6aabf1"], "#f8c471", "#191919");

    private static readonly TilePalette Dark = new(
        ["#0e3d7e", "#0f4a96", "#1757ac", "#1b64be", "#2370cd"], "#8a5210", "#ffffff");

    private readonly IBrush[] _folders;
    private readonly IBrush _files;

    private TilePalette(string[] folders, string files, string ink)
    {
        _folders = [.. folders.Select(ToBrush)];
        _files = ToBrush(files);
        Ink = ToBrush(ink);
    }

    /// <summary>For text, icons and outlines on any tile.</summary>
    public IBrush Ink { get; }

    public static TilePalette For(ThemeVariant theme) => theme == ThemeVariant.Dark ? Dark : Light;

    public IBrush GetFill(TileKind kind, int level) =>
        kind == TileKind.Files ? _files : _folders[Math.Min(level, _folders.Length - 1)];

    private static IBrush ToBrush(string color) => new ImmutableSolidColorBrush(Color.Parse(color));
}
