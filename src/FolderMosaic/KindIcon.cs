using System.Windows;
using System.Windows.Documents;
using System.Windows.Media;
using FolderMosaic.Core;

namespace FolderMosaic;

/// <summary>A small tile with a folder or document icon, in the same colours as the treemap.</summary>
public sealed class KindIcon : FrameworkElement
{
    /// <summary>Width and height of the icon itself.</summary>
    public const double IconSize = 12;

    public static readonly DependencyProperty KindProperty = DependencyProperty.Register(
        nameof(Kind),
        typeof(TileKind),
        typeof(KindIcon),
        new FrameworkPropertyMetadata(TileKind.Folder, FrameworkPropertyMetadataOptions.AffectsRender));

    /// <summary>Follows the window's text colour, which also tells light from dark mode.</summary>
    public static readonly DependencyProperty ForegroundProperty = TextElement.ForegroundProperty.AddOwner(
        typeof(KindIcon),
        new FrameworkPropertyMetadata(
            Brushes.Black,
            FrameworkPropertyMetadataOptions.Inherits | FrameworkPropertyMetadataOptions.AffectsRender));

    // A solid folder with a tab, and an outlined sheet with a folded corner and lines of text.
    private static readonly Geometry FolderShape = Parse("M0,2.5 Q0,1.5 1,1.5 H4.3 L5.8,3 H11 Q12,3 12,4 V9.5 Q12,10.5 11,10.5 H1 Q0,10.5 0,9.5 Z");
    private static readonly Geometry FileShape = Parse("M2,0.6 H7.2 L10,3.4 V11.4 H2 Z M7.2,0.6 V3.4 H10 M4,6 H8 M4,8.4 H8");

    public TileKind Kind
    {
        get => (TileKind)GetValue(KindProperty);
        set => SetValue(KindProperty, value);
    }

    public Brush Foreground
    {
        get => (Brush)GetValue(ForegroundProperty);
        set => SetValue(ForegroundProperty, value);
    }

    /// <summary>Draws only the icon, with its top left corner at the given point.</summary>
    internal static void Draw(DrawingContext drawing, TileKind kind, Point position, Brush ink)
    {
        drawing.PushTransform(new TranslateTransform(position.X, position.Y));
        if (kind == TileKind.Files)
        {
            drawing.DrawGeometry(null, new Pen(ink, 1.1) { LineJoin = PenLineJoin.Round }, FileShape);
        }
        else
        {
            drawing.DrawGeometry(ink, null, FolderShape);
        }

        drawing.Pop();
    }

    protected override Size MeasureOverride(Size availableSize) => new(IconSize + 8, IconSize + 5);

    protected override void OnRender(DrawingContext drawing)
    {
        var palette = TilePalette.For(Foreground);
        drawing.DrawRoundedRectangle(palette.GetFill(Kind, 2), null, new Rect(RenderSize), 3, 3);
        Draw(
            drawing,
            Kind,
            new Point((ActualWidth - IconSize) / 2, (ActualHeight - IconSize) / 2),
            palette.Ink);
    }

    private static Geometry Parse(string path)
    {
        var geometry = Geometry.Parse(path);
        geometry.Freeze();
        return geometry;
    }
}
