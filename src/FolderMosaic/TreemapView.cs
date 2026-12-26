using System.Globalization;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Documents;
using System.Windows.Input;
using System.Windows.Media;
using FolderMosaic.Core;

namespace FolderMosaic;

/// <summary>Draws the contents of one folder as a treemap. Size is the area; colour and icon tell folders from files.</summary>
public sealed class TreemapView : FrameworkElement
{
    /// <summary>Follows the window's text colour, which also tells light from dark mode.</summary>
    public static readonly DependencyProperty ForegroundProperty = TextElement.ForegroundProperty.AddOwner(
        typeof(TreemapView),
        new FrameworkPropertyMetadata(
            Brushes.Black,
            FrameworkPropertyMetadataOptions.Inherits | FrameworkPropertyMetadataOptions.AffectsRender));

    private const double TextInset = 6;
    private const double LineHeight = 17;
    private const double MinLabelWidth = 34;
    private const double IconSpace = KindIcon.IconSize + 5;
    private const double MinIconTile = 22;
    private const double MaxValueWidth = 200;

    private static readonly Typeface Regular = new("Segoe UI, Yu Gothic UI");
    private static readonly Typeface Strong = new(
        new FontFamily("Segoe UI, Yu Gothic UI"), FontStyles.Normal, FontWeights.SemiBold, FontStretches.Normal);

    private readonly ToolTip _toolTip = new() { Placement = PlacementMode.Relative, IsHitTestVisible = false };
    private List<Tile> _tiles = [];
    private FolderNode? _folder;
    private FolderNode? _selected;
    private FolderMetric _metric = FolderMetric.PhysicalSize;
    private Tile? _hovered;

    public TreemapView()
    {
        ClipToBounds = true;
        SnapsToDevicePixels = true;
        _toolTip.PlacementTarget = this;
    }

    /// <summary>A tile was clicked; the flag is set for a double click.</summary>
    public event Action<Tile, bool>? TileClicked;

    public Brush Foreground
    {
        get => (Brush)GetValue(ForegroundProperty);
        set => SetValue(ForegroundProperty, value);
    }

    /// <summary>Sets everything that decides the picture, and redraws it.</summary>
    public void Show(FolderNode? folder, FolderMetric metric, FolderNode? selected)
    {
        if (folder != _folder)
        {
            SetHovered(null, default);
        }

        _folder = folder;
        _metric = metric;
        _selected = selected;
        InvalidateVisual();
    }

    protected override void OnRender(DrawingContext drawing)
    {
        // A transparent background makes the gaps between tiles react to the mouse as well.
        drawing.DrawRectangle(Brushes.Transparent, null, new Rect(RenderSize));
        _tiles = _folder is null ? [] : Treemap.Compute(_folder, _metric, ActualWidth, ActualHeight);

        var palette = TilePalette.For(Foreground);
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

    protected override void OnMouseMove(MouseEventArgs e)
    {
        var position = e.GetPosition(this);
        SetHovered(Treemap.HitTest(_tiles, position.X, position.Y), position);
    }

    protected override void OnMouseLeave(MouseEventArgs e) => SetHovered(null, default);

    protected override void OnMouseLeftButtonDown(MouseButtonEventArgs e)
    {
        var position = e.GetPosition(this);
        if (Treemap.HitTest(_tiles, position.X, position.Y) is { } tile)
        {
            TileClicked?.Invoke(tile, e.ClickCount == 2);
            e.Handled = true;
        }
    }

    protected override void OnMouseRightButtonDown(MouseButtonEventArgs e)
    {
        var position = e.GetPosition(this);
        if (Treemap.HitTest(_tiles, position.X, position.Y) is { } tile)
        {
            TileClicked?.Invoke(tile, false);
        }

        _toolTip.IsOpen = false;
    }

    private static bool IsSame(Tile a, Tile b) => a.Folder == b.Folder && a.Kind == b.Kind;

    private static void DrawOutline(DrawingContext drawing, TileBounds bounds, TilePalette palette, double thickness)
    {
        var inner = bounds.Shrink(thickness / 2, thickness / 2, thickness / 2, thickness / 2);
        drawing.DrawRoundedRectangle(null, new Pen(palette.Ink, thickness), ToRect(inner), 3, 3);
    }

    private static Rect ToRect(TileBounds bounds) => new(bounds.X, bounds.Y, bounds.Width, bounds.Height);

    private void SetHovered(Tile? tile, Point position)
    {
        var isSame = tile is { } current && _hovered is { } previous && IsSame(current, previous);
        _hovered = tile;
        if (tile is not { } shown)
        {
            _toolTip.IsOpen = false;
        }
        else
        {
            _toolTip.Content = TileText.Describe(shown, _metric, _folder!);
            _toolTip.HorizontalOffset = position.X + 14;
            _toolTip.VerticalOffset = position.Y + 18;
            _toolTip.IsOpen = ContextMenu?.IsOpen != true;
        }

        if (!isSame)
        {
            InvalidateVisual();
        }
    }

    private void DrawTile(DrawingContext drawing, Tile tile, TilePalette palette)
    {
        var radius = Math.Min(3, Math.Min(tile.Bounds.Width, tile.Bounds.Height) / 4);
        drawing.DrawRoundedRectangle(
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
                drawing.DrawText(value, new Point(x + width - valueWidth, y));
                nameSpace = nameWidth;
            }

            drawing.DrawText(CreateName(tile, palette, nameSpace), new Point(x + IconSpace, y));
            return;
        }

        drawing.DrawText(CreateName(tile, palette, nameSpace), new Point(x + IconSpace, y));

        // A number cut short would be misread, so it is shown whole or not at all.
        if (tile.Bounds.Height >= (2 * LineHeight) + 4 && valueWidth <= width + TextInset)
        {
            drawing.DrawText(value, new Point(x, y + LineHeight));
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
            drawing.DrawText(CreateName(tile, palette, width), new Point(x, y));
            y += LineHeight;
        }

        var value = CreateText(ValueFormatter.Format(tile.Value, _metric), Regular, palette.Ink, MaxValueWidth);
        if (y + LineHeight <= tile.Bounds.Bottom && value.WidthIncludingTrailingWhitespace <= width + TextInset)
        {
            drawing.DrawText(value, new Point(x, y));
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

    private FormattedText CreateText(string value, Typeface typeface, Brush ink, double width) => new(
        value,
        CultureInfo.CurrentUICulture,
        FlowDirection.LeftToRight,
        typeface,
        12,
        ink,
        VisualTreeHelper.GetDpi(this).PixelsPerDip)
    {
        MaxLineCount = 1,
        MaxTextWidth = width,
        Trimming = TextTrimming.CharacterEllipsis,
    };
}
