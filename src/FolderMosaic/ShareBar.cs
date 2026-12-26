using System.Windows;
using System.Windows.Media;
using FolderMosaic.Core;

namespace FolderMosaic;

/// <summary>A thin horizontal bar whose length shows a share from 0 to 1.</summary>
public sealed class ShareBar : FrameworkElement
{
    public static readonly DependencyProperty ShareProperty = DependencyProperty.Register(
        nameof(Share),
        typeof(double),
        typeof(ShareBar),
        new FrameworkPropertyMetadata(0.0, FrameworkPropertyMetadataOptions.AffectsRender));

    public static readonly DependencyProperty KindProperty = DependencyProperty.Register(
        nameof(Kind),
        typeof(TileKind),
        typeof(ShareBar),
        new FrameworkPropertyMetadata(TileKind.Folder, FrameworkPropertyMetadataOptions.AffectsRender));

    private static readonly Brush FolderFill = CreateFill(0x33, 0x8C, 0xED);
    private static readonly Brush FilesFill = CreateFill(0xD2, 0x8E, 0x05);

    public double Share
    {
        get => (double)GetValue(ShareProperty);
        set => SetValue(ShareProperty, value);
    }

    public TileKind Kind
    {
        get => (TileKind)GetValue(KindProperty);
        set => SetValue(KindProperty, value);
    }

    protected override void OnRender(DrawingContext drawing)
    {
        if (Share <= 0)
        {
            return;
        }

        var width = Math.Max(2, ActualWidth * Share);
        var radius = Math.Min(ActualHeight, width) / 2;
        var fill = Kind == TileKind.Files ? FilesFill : FolderFill;
        drawing.DrawRoundedRectangle(fill, null, new Rect(0, 0, width, ActualHeight), radius, radius);
    }

    private static Brush CreateFill(byte red, byte green, byte blue)
    {
        var brush = new SolidColorBrush(Color.FromRgb(red, green, blue));
        brush.Freeze();
        return brush;
    }
}
