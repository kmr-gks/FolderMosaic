using Avalonia;
using Avalonia.Controls;
using Avalonia.Media;
using FolderMosaic.Core;

namespace FolderMosaic;

/// <summary>A small tile with a folder or document icon, in the same colours as the treemap.</summary>
public sealed class KindIcon : Control
{
    /// <summary>Width and height of the icon itself.</summary>
    public const double IconSize = 12;

    public static readonly StyledProperty<TileKind> KindProperty = AvaloniaProperty.Register<KindIcon, TileKind>(nameof(Kind));

    // A solid folder with a tab, and an outlined sheet with a folded corner and lines of text.
    private static readonly Geometry FolderShape = Geometry.Parse("M0,2.5 Q0,1.5 1,1.5 H4.3 L5.8,3 H11 Q12,3 12,4 V9.5 Q12,10.5 11,10.5 H1 Q0,10.5 0,9.5 Z");
    private static readonly Geometry FileShape = Geometry.Parse("M2,0.6 H7.2 L10,3.4 V11.4 H2 Z M7.2,0.6 V3.4 H10 M4,6 H8 M4,8.4 H8");

    static KindIcon() => AffectsRender<KindIcon>(KindProperty);

    public KindIcon() => ActualThemeVariantChanged += (_, _) => InvalidateVisual();

    public TileKind Kind
    {
        get => GetValue(KindProperty);
        set => SetValue(KindProperty, value);
    }

    public override void Render(DrawingContext context)
    {
        var palette = TilePalette.For(ActualThemeVariant);
        context.DrawRectangle(palette.GetFill(Kind, 2), null, new Rect(Bounds.Size), 3, 3);
        Draw(
            context,
            Kind,
            new Point((Bounds.Width - IconSize) / 2, (Bounds.Height - IconSize) / 2),
            palette.Ink);
    }

    /// <summary>Draws only the icon, with its top left corner at the given point.</summary>
    internal static void Draw(DrawingContext context, TileKind kind, Point position, IBrush ink)
    {
        using var transform = context.PushTransform(Matrix.CreateTranslation(position.X, position.Y));
        if (kind == TileKind.Files)
        {
            context.DrawGeometry(null, new Pen(ink, 1.1, lineJoin: PenLineJoin.Round), FileShape);
        }
        else
        {
            context.DrawGeometry(ink, null, FolderShape);
        }
    }

    protected override Size MeasureOverride(Size availableSize) => new(IconSize + 8, IconSize + 5);
}
