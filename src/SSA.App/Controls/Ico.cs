using System.Windows;
using System.Windows.Documents;
using System.Windows.Media;

namespace SSA.App;

/// <summary>
/// SSA's own outline icon. Draws a named path from <see cref="IconSet"/> on a 24×24 grid with
/// round caps, in the inherited foreground colour, so it follows the button or text it sits in.
/// Usage: &lt;app:Ico Kind="scan" Size="18" /&gt;
/// </summary>
public sealed class Ico : FrameworkElement
{
    public static readonly DependencyProperty KindProperty = DependencyProperty.Register(
        nameof(Kind), typeof(string), typeof(Ico), new FrameworkPropertyMetadata("", FrameworkPropertyMetadataOptions.AffectsRender));

    public static readonly DependencyProperty SizeProperty = DependencyProperty.Register(
        nameof(Size), typeof(double), typeof(Ico),
        new FrameworkPropertyMetadata(16.0, FrameworkPropertyMetadataOptions.AffectsMeasure | FrameworkPropertyMetadataOptions.AffectsRender));

    public static readonly DependencyProperty ForegroundProperty = TextElement.ForegroundProperty.AddOwner(
        typeof(Ico), new FrameworkPropertyMetadata(Brushes.Black, FrameworkPropertyMetadataOptions.Inherits | FrameworkPropertyMetadataOptions.AffectsRender));

    /// <summary>Line width on the 24-unit grid (so it scales with <see cref="Size"/>).</summary>
    public static readonly DependencyProperty StrokeThicknessProperty = DependencyProperty.Register(
        nameof(StrokeThickness), typeof(double), typeof(Ico), new FrameworkPropertyMetadata(1.9, FrameworkPropertyMetadataOptions.AffectsRender));

    public string Kind { get => (string)GetValue(KindProperty); set => SetValue(KindProperty, value); }
    public double Size { get => (double)GetValue(SizeProperty); set => SetValue(SizeProperty, value); }
    public Brush Foreground { get => (Brush)GetValue(ForegroundProperty); set => SetValue(ForegroundProperty, value); }
    public double StrokeThickness { get => (double)GetValue(StrokeThicknessProperty); set => SetValue(StrokeThicknessProperty, value); }

    static Ico()
    {
        // Icons are drawn for left-to-right; never mirror them in the right-to-left layout.
        FlowDirectionProperty.OverrideMetadata(typeof(Ico), new FrameworkPropertyMetadata(FlowDirection.LeftToRight));
        VerticalAlignmentProperty.OverrideMetadata(typeof(Ico), new FrameworkPropertyMetadata(VerticalAlignment.Center));
        FocusableProperty.OverrideMetadata(typeof(Ico), new FrameworkPropertyMetadata(false));
    }

    public Ico() => FlowDirection = FlowDirection.LeftToRight;

    protected override System.Windows.Size MeasureOverride(System.Windows.Size available) => new(Size, Size);

    protected override void OnRender(DrawingContext dc)
    {
        var geometry = IconSet.Get(Kind);
        if (geometry == null) return;
        double scale = Size / 24.0;
        var pen = new Pen(Foreground, StrokeThickness)
        {
            StartLineCap = PenLineCap.Round,
            EndLineCap = PenLineCap.Round,
            LineJoin = PenLineJoin.Round,
        };
        // centre inside the arranged box
        dc.PushTransform(new TranslateTransform((ActualWidth - Size) / 2, (ActualHeight - Size) / 2));
        dc.PushTransform(new ScaleTransform(scale, scale));
        dc.DrawGeometry(null, pen, geometry);
        dc.Pop();
        dc.Pop();
    }
}
