using Avalonia;
using Avalonia.Controls;
using Avalonia.Media;
using ScottPlot;
using ScottPlot.Avalonia;

namespace GpuiKit.Integrations;

/// <summary>
/// Chart host (ScottPlot). Series colours come from the theme's <c>chart.1..5</c> tokens, in order, and the plot frame follows the
/// Gk background/foreground/border brushes. Call <see cref="ApplyTheme"/> after the control is attached or the theme variant changes.
/// </summary>
public class GkChart : AvaPlot
{
    /// <summary>Resource keys for the five series colours (Rust: <c>chart.1</c>..<c>chart.5</c>).</summary>
    public static readonly string[] SeriesKeys = { "GkChart1", "GkChart2", "GkChart3", "GkChart4", "GkChart5" };

    public GkChart()
    {
        ActualThemeVariantChanged += (_, _) => ApplyTheme();
    }

    protected override void OnAttachedToVisualTree(VisualTreeAttachmentEventArgs e)
    {
        base.OnAttachedToVisualTree(e);
        ApplyTheme();
    }

    /// <summary>Adds a line series with the next theme colour.</summary>
    public ScottPlot.Plottables.Scatter AddLine(IReadOnlyList<double> xs, IReadOnlyList<double> ys, string? label = null)
    {
        var scatter = Plot.Add.Scatter(xs.ToArray(), ys.ToArray());
        scatter.Color = SeriesColor(Plot.PlottableList.OfType<ScottPlot.Plottables.Scatter>().Count() - 1);
        if (label is not null) scatter.LegendText = label;
        Refresh();
        return scatter;
    }

    public ScottPlot.Color SeriesColor(int index)
    {
        var key = SeriesKeys[((index % SeriesKeys.Length) + SeriesKeys.Length) % SeriesKeys.Length];
        return TryBrush(key) is { } c ? ToPlot(c) : ScottPlot.Colors.Blue;
    }

    public void ApplyTheme()
    {
        if (TryBrush("GkBackground") is { } bg) Plot.FigureBackground.Color = ToPlot(bg);
        if (TryBrush("GkBackground") is { } bg2) Plot.DataBackground.Color = ToPlot(bg2);
        if (TryBrush("GkForeground") is { } fg)
        {
            Plot.Axes.Color(ToPlot(fg));
        }
        if (TryBrush("GkChartGrid") is { } grid) Plot.Grid.MajorLineColor = ToPlot(grid);
        Refresh();
    }

    private global::Avalonia.Media.Color? TryBrush(string key) =>
        this.TryFindResource(key, ActualThemeVariant, out var v) && v is ISolidColorBrush b ? b.Color : null;

    private static ScottPlot.Color ToPlot(global::Avalonia.Media.Color c) => new(c.R, c.G, c.B, c.A);
}
