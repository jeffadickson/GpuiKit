using Avalonia;
using Avalonia.Controls;
using Avalonia.Media;

namespace GpuiKit.Avalonia.Controls;

/// <summary>
/// Semicircular gauge (idea from ReaLTaiizor's ParrotGauge). Owner-drawn: a track arc plus a value arc whose colour
/// follows the value: success below <see cref="WarnAt"/>, warning below <see cref="DangerAt"/>, else danger
/// (both thresholds are fractions of the range).
/// </summary>
public class GkGauge : Control
{
    public static readonly StyledProperty<double> ValueProperty = AvaloniaProperty.Register<GkGauge, double>(nameof(Value));
    public static readonly StyledProperty<double> MinimumProperty = AvaloniaProperty.Register<GkGauge, double>(nameof(Minimum));
    public static readonly StyledProperty<double> MaximumProperty = AvaloniaProperty.Register<GkGauge, double>(nameof(Maximum), 100);
    public static readonly StyledProperty<double> WarnAtProperty = AvaloniaProperty.Register<GkGauge, double>(nameof(WarnAt), 0.6);
    public static readonly StyledProperty<double> DangerAtProperty = AvaloniaProperty.Register<GkGauge, double>(nameof(DangerAt), 0.85);
    public static readonly StyledProperty<double> ThicknessProperty = AvaloniaProperty.Register<GkGauge, double>(nameof(Thickness), 10);

    static GkGauge()
    {
        AffectsRender<GkGauge>(ValueProperty, MinimumProperty, MaximumProperty, WarnAtProperty, DangerAtProperty, ThicknessProperty);
        AffectsMeasure<GkGauge>(ThicknessProperty);
    }

    public double Value { get => GetValue(ValueProperty); set => SetValue(ValueProperty, value); }

    public double Minimum { get => GetValue(MinimumProperty); set => SetValue(MinimumProperty, value); }

    public double Maximum { get => GetValue(MaximumProperty); set => SetValue(MaximumProperty, value); }

    public double WarnAt { get => GetValue(WarnAtProperty); set => SetValue(WarnAtProperty, value); }

    public double DangerAt { get => GetValue(DangerAtProperty); set => SetValue(DangerAtProperty, value); }

    public double Thickness { get => GetValue(ThicknessProperty); set => SetValue(ThicknessProperty, value); }

    /// <summary>Value as a 0..1 fraction of the range, clamped; 0 when the range is empty.</summary>
    public double Fraction => Maximum <= Minimum ? 0 : Math.Clamp((Value - Minimum) / (Maximum - Minimum), 0, 1);

    /// <summary>Theme resource key for the value arc at the current fraction.</summary>
    public string ValueBrushKey => Fraction >= DangerAt ? "GkDangerBackground" : Fraction >= WarnAt ? "GkWarningBackground" : "GkSuccessBackground";

    protected override Size MeasureOverride(Size availableSize)
    {
        var w = double.IsInfinity(availableSize.Width) ? 160 : availableSize.Width;
        return new Size(w, w / 2 + Thickness / 2);
    }

    public override void Render(DrawingContext context)
    {
        var radius = Math.Min(Bounds.Width / 2, Bounds.Height) - Thickness / 2;
        if (radius <= 0) return;
        var center = new Point(Bounds.Width / 2, Bounds.Height - Thickness / 2);

        IBrush Lookup(string key, IBrush fallback) =>
            this.TryFindResource(key, ActualThemeVariant, out var v) && v is IBrush b ? b : fallback;

        var track = new Pen(Lookup("GkMutedBackground", Brushes.LightGray), Thickness, lineCap: PenLineCap.Round);
        context.DrawGeometry(null, track, Arc(center, radius, 1.0));
        if (Fraction > 0)
        {
            var value = new Pen(Lookup(ValueBrushKey, Brushes.Green), Thickness, lineCap: PenLineCap.Round);
            context.DrawGeometry(null, value, Arc(center, radius, Fraction));
        }
    }

    /// <summary>Arc from the left end of the semicircle sweeping clockwise over the top by <paramref name="fraction"/> of 180 degrees.</summary>
    internal static Geometry Arc(Point center, double radius, double fraction)
    {
        var angle = Math.PI * (1 - fraction); // PI = left end, 0 = right end
        var start = new Point(center.X - radius, center.Y);
        var end = new Point(center.X + radius * Math.Cos(angle), center.Y - radius * Math.Sin(angle));
        var g = new StreamGeometry();
        using var ctx = g.Open();
        ctx.BeginFigure(start, false);
        ctx.ArcTo(end, new Size(radius, radius), 0, false, SweepDirection.Clockwise);
        ctx.EndFigure(false);
        return g;
    }
}
