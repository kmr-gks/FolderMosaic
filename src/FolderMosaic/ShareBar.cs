using System.Windows;
using System.Windows.Media;

namespace FolderMosaic;

/// <summary>A thin horizontal bar whose length shows a share from 0 to 1.</summary>
public sealed class ShareBar : FrameworkElement
{
    public static readonly DependencyProperty ShareProperty = DependencyProperty.Register(
        nameof(Share),
        typeof(double),
        typeof(ShareBar),
        new FrameworkPropertyMetadata(0.0, FrameworkPropertyMetadataOptions.AffectsRender));

    private static readonly Brush Fill = CreateFill();

    public double Share
    {
        get => (double)GetValue(ShareProperty);
        set => SetValue(ShareProperty, value);
    }

    protected override void OnRender(DrawingContext drawing)
    {
        if (Share <= 0)
        {
            return;
        }

        var width = Math.Max(2, ActualWidth * Share);
        var radius = Math.Min(ActualHeight, width) / 2;
        drawing.DrawRoundedRectangle(Fill, null, new Rect(0, 0, width, ActualHeight), radius, radius);
    }

    private static Brush CreateFill()
    {
        var brush = new SolidColorBrush(Color.FromRgb(0x33, 0x8C, 0xED));
        brush.Freeze();
        return brush;
    }
}
