using System.Windows;
using System.Windows.Documents;
using System.Windows.Media;

namespace Noxium;

/// <summary>
/// Crisp stroke icon drawn from the embedded Lucide geometry set (24×24 viewBox).
/// Falls back to the inherited TextElement.Foreground when Stroke is not set.
/// </summary>
public class Icon : FrameworkElement
{
    public static readonly DependencyProperty GlyphProperty = DependencyProperty.Register(
        nameof(Glyph), typeof(string), typeof(Icon), new FrameworkPropertyMetadata(null, FrameworkPropertyMetadataOptions.AffectsRender));

    public static readonly DependencyProperty StrokeProperty = DependencyProperty.Register(
        nameof(Stroke), typeof(Brush), typeof(Icon), new FrameworkPropertyMetadata(null, FrameworkPropertyMetadataOptions.AffectsRender));

    public static readonly DependencyProperty FillProperty = DependencyProperty.Register(
        nameof(Fill), typeof(Brush), typeof(Icon), new FrameworkPropertyMetadata(null, FrameworkPropertyMetadataOptions.AffectsRender));

    public static readonly DependencyProperty StrokeThicknessProperty = DependencyProperty.Register(
        nameof(StrokeThickness), typeof(double), typeof(Icon), new FrameworkPropertyMetadata(1.75, FrameworkPropertyMetadataOptions.AffectsRender));

    public string? Glyph { get => (string?)GetValue(GlyphProperty); set => SetValue(GlyphProperty, value); }
    public Brush? Stroke { get => (Brush?)GetValue(StrokeProperty); set => SetValue(StrokeProperty, value); }
    public Brush? Fill { get => (Brush?)GetValue(FillProperty); set => SetValue(FillProperty, value); }
    public double StrokeThickness { get => (double)GetValue(StrokeThicknessProperty); set => SetValue(StrokeThicknessProperty, value); }

    static readonly Dictionary<string, Geometry> Cache = new();
    static readonly Pen NoPen = new(Brushes.Transparent, 0);

    public static Geometry? GeometryFor(string? name)
    {
        if (string.IsNullOrEmpty(name)) return null;
        if (Cache.TryGetValue(name, out var g)) return g;
        if (!Icons.Data.TryGetValue(name, out var d)) return null;
        try
        {
            g = Geometry.Parse(d);
            g.Freeze();
        }
        catch { g = null; }
        if (g != null) Cache[name] = g;
        return g;
    }

    static Geometry? StrokeGeometry(string? name)
    {
        if (string.IsNullOrEmpty(name)) return null;
        if (Cache.TryGetValue(name + "#s", out var g)) return g;
        if (!Icons.Data.TryGetValue(name, out var d)) return null;
        try
        {
            g = Geometry.Parse(d);
            // widen the fill geometry so unfilled icons can be drawn as solid glyphs
            var widened = g.GetWidenedPathGeometry(new Pen(Brushes.Black, 2.0) { LineJoin = PenLineJoin.Round, StartLineCap = PenLineCap.Round, EndLineCap = PenLineCap.Round });
            widened.Freeze();
            g = widened;
        }
        catch { g = null; }
        if (g != null) Cache[name + "#s"] = g;
        return g;
    }

    /// <summary>Returns a solid glyph geometry (strokes widened to fills) for use in Path elements.</summary>
    public static Geometry? SolidGeometry(string name) => StrokeGeometry(name);

    protected override void OnRender(DrawingContext dc)
    {
        double w = ActualWidth, h = ActualHeight;
        if (w <= 0 || h <= 0) return;
        double size = Math.Min(w, h);
        if (Fill != null && Stroke == null)
        {
            // solid glyph mode (filled icons like active star/heart)
            var sg = StrokeGeometry(Glyph);
            if (sg == null) return;
            double s0 = size / 24.0;
            dc.PushTransform(new TranslateTransform((w - 24 * s0) / 2, (h - 24 * s0) / 2));
            dc.PushTransform(new ScaleTransform(s0, s0));
            dc.DrawGeometry(Fill, null, sg);
            dc.Pop(); dc.Pop();
            return;
        }
        var geo = GeometryFor(Glyph);
        if (geo == null) return;
        double pad = StrokeThickness * 0.5 + 0.25;
        double scale = (size - pad * 2) / 24.0;
        if (scale <= 0) return;
        var stroke = Stroke ?? TextElement.GetForeground(this);
        var pen = new Pen(stroke, StrokeThickness) { LineJoin = PenLineJoin.Round, StartLineCap = PenLineCap.Round, EndLineCap = PenLineCap.Round };
        pen.Freeze();
        dc.PushTransform(new TranslateTransform((w - 24 * scale) / 2, (h - 24 * scale) / 2));
        dc.PushTransform(new ScaleTransform(scale, scale));
        dc.DrawGeometry(Fill, pen, geo);
        dc.Pop(); dc.Pop();
    }
}
