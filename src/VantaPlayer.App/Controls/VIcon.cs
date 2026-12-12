using System.Globalization;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Documents;
using System.Windows.Media;

namespace VantaPlayer.Desktop.Controls;

/// <summary>
/// Draws a vector icon from a 24x24 geometry using the inherited Foreground colour, so icons
/// follow hover/pressed colour changes automatically. Optional centred Label (e.g. "10").
/// </summary>
public sealed class VIcon : FrameworkElement
{
    public static readonly DependencyProperty DataProperty = DependencyProperty.Register(
        nameof(Data), typeof(Geometry), typeof(VIcon),
        new FrameworkPropertyMetadata(null, FrameworkPropertyMetadataOptions.AffectsRender));

    public static readonly DependencyProperty ForegroundProperty = TextElement.ForegroundProperty.AddOwner(
        typeof(VIcon),
        new FrameworkPropertyMetadata(Brushes.White,
            FrameworkPropertyMetadataOptions.AffectsRender | FrameworkPropertyMetadataOptions.Inherits));

    public static readonly DependencyProperty StrokeThicknessProperty = DependencyProperty.Register(
        nameof(StrokeThickness), typeof(double), typeof(VIcon),
        new FrameworkPropertyMetadata(1.75, FrameworkPropertyMetadataOptions.AffectsRender));

    public static readonly DependencyProperty IsFilledProperty = DependencyProperty.Register(
        nameof(IsFilled), typeof(bool), typeof(VIcon),
        new FrameworkPropertyMetadata(false, FrameworkPropertyMetadataOptions.AffectsRender));

    public static readonly DependencyProperty LabelProperty = DependencyProperty.Register(
        nameof(Label), typeof(string), typeof(VIcon),
        new FrameworkPropertyMetadata(null, FrameworkPropertyMetadataOptions.AffectsRender));

    static VIcon()
    {
        WidthProperty.OverrideMetadata(typeof(VIcon), new FrameworkPropertyMetadata(20.0));
        HeightProperty.OverrideMetadata(typeof(VIcon), new FrameworkPropertyMetadata(20.0));
        IsHitTestVisibleProperty.OverrideMetadata(typeof(VIcon), new UIPropertyMetadata(false));
    }

    public Geometry? Data { get => (Geometry?)GetValue(DataProperty); set => SetValue(DataProperty, value); }
    public Brush Foreground { get => (Brush)GetValue(ForegroundProperty); set => SetValue(ForegroundProperty, value); }
    public double StrokeThickness { get => (double)GetValue(StrokeThicknessProperty); set => SetValue(StrokeThicknessProperty, value); }
    public bool IsFilled { get => (bool)GetValue(IsFilledProperty); set => SetValue(IsFilledProperty, value); }
    public string? Label { get => (string?)GetValue(LabelProperty); set => SetValue(LabelProperty, value); }

    protected override void OnRender(DrawingContext dc)
    {
        base.OnRender(dc);
        var geometry = Data;
        if (geometry == null || ActualWidth <= 0 || ActualHeight <= 0) return;

        double scale = Math.Min(ActualWidth, ActualHeight) / 24.0;
        double ox = (ActualWidth - 24 * scale) / 2;
        double oy = (ActualHeight - 24 * scale) / 2;

        dc.PushTransform(new TranslateTransform(ox, oy));
        dc.PushTransform(new ScaleTransform(scale, scale));

        var brush = Foreground;
        var pen = new Pen(brush, StrokeThickness)
        {
            StartLineCap = PenLineCap.Round,
            EndLineCap = PenLineCap.Round,
            LineJoin = PenLineJoin.Round
        };
        dc.DrawGeometry(IsFilled ? brush : null, pen, geometry);

        if (!string.IsNullOrEmpty(Label))
        {
            var text = new FormattedText(
                Label, CultureInfo.InvariantCulture, FlowDirection.LeftToRight,
                new Typeface(new FontFamily("Segoe UI"), FontStyles.Normal, FontWeights.SemiBold, FontStretches.Normal),
                7.2, brush, VisualTreeHelper.GetDpi(this).PixelsPerDip * scale);
            dc.DrawText(text, new Point(12 - text.Width / 2, 13.2 - text.Height / 2));
        }

        dc.Pop();
        dc.Pop();
    }
}
