using System.Globalization;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Media;
using FolderMosaic.Core;

namespace FolderMosaic;

/// <summary>Draws the contents of one folder as a treemap. Size is the area; colour and icon tell folders from files.</summary>
public sealed class TreemapView : Control
{
    private const double TextInset = 6;
    private const double LineHeight = 17;
    private const double Baseline = 13;
    private const double MinLabelWidth = 34;
    private const double IconSpace = KindIcon.IconSize + 5;
    private const double MinIconTile = 22;
    private const double MaxValueWidth = 200;

    private static readonly Typeface Regular = new(FontFamily.Default);
    private static readonly Typeface Strong = new(FontFamily.Default, weight: FontWeight.SemiBold);

    private List<Tile> _tiles = [];
    private FolderNode? _folder;
    private FolderNode? _selected;
    private FolderMetric _metric = FolderMetric.PhysicalSize;
    private Tile? _hovered;

    public TreemapView()
    {
        ClipToBounds = true;
        ToolTip.SetServiceEnabled(this, false); // Opened by this class, for one tile at a time.
        ActualThemeVariantChanged += (_, _) => InvalidateVisual();
    }

    /// <summary>A tile was clicked; the flag is set for a double click.</summary>
    public event Action<Tile, bool>? TileClicked;

    /// <summary>Sets everything that decides the picture, and redraws it.</summary>
    public void Show(FolderNode? folder, FolderMetric metric, FolderNode? selected)
    {
        if (folder != _folder)
        {
            SetHovered(null);
        }

        _folder = folder;
        _metric = metric;
        _selected = selected;
        InvalidateVisual();
    }

    public override void Render(DrawingContext drawing)
    {
        // A transparent background makes the gaps between tiles react to the mouse as well.
        drawing.DrawRectangle(Brushes.Transparent, null, new Rect(Bounds.Size));
        _tiles = _folder is null ? [] : Treemap.Compute(_folder, _metric, Bounds.Width, Bounds.Height);

        var palette = TilePalette.For(ActualThemeVariant);
        foreach (var tile in _tiles)
        {
            DrawTile(drawing, tile, palette);
        }

        foreach (var tile in _tiles)
        {
            if (tile.Kind == TileKind.Folder && tile.Folder == _selected)
            {
                DrawOutline(drawing, tile.Bounds, palette, 3);
            }
            else if (_hovered is { } hovered && IsSame(tile, hovered))
            {
                DrawOutline(drawing, tile.Bounds, palette, 1.5);
            }
        }
    }

    protected override void OnPointerMoved(PointerEventArgs e)
    {
        base.OnPointerMoved(e);
        SetHovered(HitTest(e));
    }

    protected override void OnPointerExited(PointerEventArgs e)
    {
        base.OnPointerExited(e);
        SetHovered(null);
    }

    protected override void OnPointerPressed(PointerPressedEventArgs e)
    {
        base.OnPointerPressed(e);
        var button = e.GetCurrentPoint(this).Properties.PointerUpdateKind;
        var isLeft = button == PointerUpdateKind.LeftButtonPressed;
        if (!isLeft && button != PointerUpdateKind.RightButtonPressed)
        {
            return;
        }

        if (HitTest(e) is { } tile)
        {
            TileClicked?.Invoke(tile, isLeft && e.ClickCount == 2);
            e.Handled = isLeft;
        }

        if (!isLeft)
        {
            ToolTip.SetIsOpen(this, false);
        }
    }

    private static bool IsSame(Tile a, Tile b) => a.Folder == b.Folder && a.Kind == b.Kind;

    private static void DrawOutline(DrawingContext drawing, TileBounds bounds, TilePalette palette, double thickness)
    {
        var inner = bounds.Shrink(thickness / 2, thickness / 2, thickness / 2, thickness / 2);
        drawing.DrawRectangle(null, new Pen(palette.Ink, thickness), ToRect(inner), 3, 3);
    }

    private static Rect ToRect(TileBounds bounds) => new(bounds.X, bounds.Y, bounds.Width, bounds.Height);

    private Tile? HitTest(PointerEventArgs e)
    {
        var position = e.GetPosition(this);
        return Treemap.HitTest(_tiles, position.X, position.Y);
    }

    private void SetHovered(Tile? tile)
    {
        var isSame = tile is { } current && _hovered is { } previous && IsSame(current, previous);
        if (tile is null && _hovered is null)
        {
            return;
        }

        _hovered = tile;
        if (!isSame)
        {
            ToolTip.SetIsOpen(this, false); // It opens again next to the pointer.
            InvalidateVisual();
        }

        if (tile is { } shown)
        {
            ToolTip.SetTip(this, TileText.Describe(shown, _metric, _folder!));
            ToolTip.SetIsOpen(this, ContextMenu?.IsOpen != true);
        }
    }

    private void DrawTile(DrawingContext drawing, Tile tile, TilePalette palette)
    {
        var radius = Math.Min(3, Math.Min(tile.Bounds.Width, tile.Bounds.Height) / 4);
        drawing.DrawRectangle(
            palette.GetFill(tile.Kind, tile.Level), null, ToRect(tile.Bounds), radius, radius);

        var width = tile.Bounds.Width - (2 * TextInset);
        var nameSpace = width - IconSpace;
        if (nameSpace < MinLabelWidth || tile.Bounds.Height < LineHeight + 2)
        {
            if (width >= MinLabelWidth && tile.Bounds.Height >= (2 * LineHeight) + 4)
            {
                DrawStacked(drawing, tile, palette, width);
            }
            else if (Math.Min(tile.Bounds.Width, tile.Bounds.Height) >= MinIconTile)
            {
                KindIcon.Draw(
                    drawing,
                    tile.Kind,
                    new Point(
                        tile.Bounds.X + ((tile.Bounds.Width - KindIcon.IconSize) / 2),
                        tile.Bounds.Y + ((tile.Bounds.Height - KindIcon.IconSize) / 2)),
                    palette.Ink);
            }

            return;
        }

        var x = tile.Bounds.X + TextInset;
        var y = tile.Bounds.Y + 2;
        KindIcon.Draw(drawing, tile.Kind, new Point(x, y + 2.5), palette.Ink);
        var value = CreateText(ValueFormatter.Format(tile.Value, _metric), Regular, palette.Ink, MaxValueWidth);
        var valueWidth = value.WidthIncludingTrailingWhitespace;

        if (tile.IsOpen)
        {
            // Name on the left and size on the right of the header, if both fit.
            var nameWidth = nameSpace - valueWidth - 10;
            if (nameWidth >= MinLabelWidth)
            {
                DrawText(drawing, value, x + width - valueWidth, y);
                nameSpace = nameWidth;
            }

            DrawText(drawing, CreateName(tile, palette, nameSpace), x + IconSpace, y);
            return;
        }

        DrawText(drawing, CreateName(tile, palette, nameSpace), x + IconSpace, y);

        // A number cut short would be misread, so it is shown whole or not at all.
        if (tile.Bounds.Height >= (2 * LineHeight) + 4 && valueWidth <= width + TextInset)
        {
            DrawText(drawing, value, x, y + LineHeight);
        }
    }

    /// <summary>For narrow tiles: the icon, and the name and size on the lines below it.</summary>
    private void DrawStacked(DrawingContext drawing, Tile tile, TilePalette palette, double width)
    {
        var x = tile.Bounds.X + TextInset;
        var y = tile.Bounds.Y + 2;
        KindIcon.Draw(drawing, tile.Kind, new Point(x, y + 2.5), palette.Ink);
        y += LineHeight;

        // The icon already says "files", so their size comes first.
        if (tile.Kind != TileKind.Files)
        {
            DrawText(drawing, CreateName(tile, palette, width), x, y);
            y += LineHeight;
        }

        var value = CreateText(ValueFormatter.Format(tile.Value, _metric), Regular, palette.Ink, MaxValueWidth);
        if (y + LineHeight <= tile.Bounds.Bottom && value.WidthIncludingTrailingWhitespace <= width + TextInset)
        {
            DrawText(drawing, value, x, y);
        }
    }

    /// <summary>The tile's name. A count that would be cut short is left out, as it would be misread.</summary>
    private FormattedText CreateName(Tile tile, TilePalette palette, double width)
    {
        var name = CreateText(TileText.GetName(tile), Strong, palette.Ink, MaxValueWidth);
        return tile.Kind != TileKind.Folder && name.WidthIncludingTrailingWhitespace <= width
            ? name
            : CreateText(TileText.GetShortName(tile), Strong, palette.Ink, width);
    }

    /// <summary>Puts the baseline at a fixed height, as fonts differ in the space they leave above it.</summary>
    private static void DrawText(DrawingContext drawing, FormattedText text, double x, double y) =>
        drawing.DrawText(text, new Point(x, y + Baseline - text.Baseline));

    private FormattedText CreateText(string value, Typeface typeface, IBrush ink, double width) => new(
        value,
        CultureInfo.CurrentUICulture,
        FlowDirection.LeftToRight,
        typeface,
        12,
        ink)
    {
        MaxLineCount = 1,
        MaxTextWidth = width,
        Trimming = TextTrimming.CharacterEllipsis,
    };
}
