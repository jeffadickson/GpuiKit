using Avalonia;
using Avalonia.Controls;
using Avalonia.Controls.Primitives;

namespace GpuiKit.Avalonia.Controls;

/// <summary>Shared helpers for controls hosted in the TopLevel overlay layer.</summary>
internal static class GkOverlay
{
    public static OverlayLayer? LayerFor(Visual anchor) =>
        TopLevel.GetTopLevel(anchor) is { } top ? OverlayLayer.GetOverlayLayer(top) : null;

    /// <summary>Bounds of <paramref name="v"/> in the layer's coordinates.</summary>
    public static Rect? BoundsIn(Visual v, Visual layer) =>
        v.TranslatePoint(default, layer) is { } p
            ? new Rect(p.X, p.Y, v.Bounds.Width, v.Bounds.Height)
            : null;

    public static GpuiKit.Core.Rect ToCore(Rect r) => new((float)r.X, (float)r.Y, (float)r.Width, (float)r.Height);
}
