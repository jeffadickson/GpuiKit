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

    /// <summary>
    /// Makes <paramref name="host"/> cover the whole TopLevel and keep covering it on resize. <see cref="OverlayLayer"/> is a Canvas,
    /// so its children are NOT stretched; without this a full-window scrim or an edge-anchored panel collapses to its content size at (0,0).
    /// Returns a handle that stops tracking when disposed.
    /// </summary>
    public static IDisposable FillTopLevel(Control host, TopLevel topLevel)
    {
        void Apply()
        {
            host.Width = topLevel.ClientSize.Width;
            host.Height = topLevel.ClientSize.Height;
            Canvas.SetLeft(host, 0);
            Canvas.SetTop(host, 0);
        }
        Apply();
        return topLevel.GetObservable(TopLevel.ClientSizeProperty).Subscribe(new ActionObserver(Apply));
    }

    private sealed class ActionObserver(Action action) : IObserver<Size>
    {
        public void OnCompleted() { }

        public void OnError(Exception error) { }

        public void OnNext(Size value) => action();
    }

    public static GpuiKit.Core.Rect ToCore(Rect r) => new((float)r.X, (float)r.Y, (float)r.Width, (float)r.Height);
}
