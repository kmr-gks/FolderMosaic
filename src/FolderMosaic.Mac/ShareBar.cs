using Avalonia;
using Avalonia.Controls;
using Avalonia.Media;
using Avalonia.Media.Immutable;
using FolderMosaic.Core;

namespace FolderMosaic;

/// <summary>A thin horizontal bar whose length shows a share from 0 to 1.</summary>
public sealed class ShareBar : Control
{
    public static readonly StyledProperty<double> ShareProperty = AvaloniaProperty.Register<ShareBar, double>(nameof(Share));

    public static readonly StyledProperty<TileKind> KindProperty = AvaloniaProperty.Register<ShareBar, TileKind>(nameof(Kind));

    private static readonly IBrush FolderFill = new ImmutableSolidColorBrush(Color.FromRgb(0x33, 0x8C, 0xED));
    private static readonly IBrush FilesFill = new ImmutableSolidColorBrush(Color.FromRgb(0xD2, 0x8E, 0x05));

    static ShareBar() => AffectsRender<ShareBar>(ShareProperty, KindProperty);

    public double Share
    {
        get => GetValue(ShareProperty);
        set => SetValue(ShareProperty, value);
    }

    public TileKind Kind
    {
        get => GetValue(KindProperty);
        set => SetValue(KindProperty, value);
    }

    public override void Render(DrawingContext context)
    {
        if (Share <= 0)
        {
            return;
        }

        var width = Math.Max(2, Bounds.Width * Share);
        var radius = Math.Min(Bounds.Height, width) / 2;
        context.DrawRectangle(
            Kind == TileKind.Files ? FilesFill : FolderFill, null, new Rect(0, 0, width, Bounds.Height), radius, radius);
    }
}
