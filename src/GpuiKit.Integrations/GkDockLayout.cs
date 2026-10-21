using Avalonia.Controls;
using Dock.Avalonia.Controls;
using Dock.Model.Avalonia;
using Dock.Model.Avalonia.Controls;
using Dock.Model.Controls;
using Dock.Model.Core;

namespace GpuiKit.Integrations;

/// <summary>A dockable panel description: id, title and content.</summary>
public sealed record GkPanel(string Id, string Title, Control Content);

/// <summary>
/// Builds a Dock.Avalonia layout: a left tool dock, a central tabbed document dock and an optional bottom tool dock. The result is
/// shown in a <see cref="DockControl"/>. Persisting/restoring layouts uses Dock's own serializer and is not wrapped here.
/// </summary>
public static class GkDockLayout
{
    /// <summary>Creates a ready-to-host <see cref="DockControl"/> from panel descriptions.</summary>
    public static DockControl Create(
        IReadOnlyList<GkPanel> leftTools,
        IReadOnlyList<GkPanel> documents,
        IReadOnlyList<GkPanel>? bottomTools = null)
    {
        var factory = new Factory();

        var left = new ToolDock
        {
            Id = "left",
            Title = "Tools",
            Proportion = 0.25,
            Alignment = Alignment.Left,
            VisibleDockables = factory.CreateList<IDockable>(leftTools.Select(p => Tool(p)).ToArray()),
        };
        var center = new DocumentDock
        {
            Id = "documents",
            Title = "Documents",
            Proportion = 0.75,
            CanCreateDocument = false,
            VisibleDockables = factory.CreateList<IDockable>(documents.Select(p => Doc(p)).ToArray()),
        };
        if (center.VisibleDockables is { Count: > 0 } docs)
        {
            center.ActiveDockable = docs[0];
        }
        if (left.VisibleDockables is { Count: > 0 } tools)
        {
            left.ActiveDockable = tools[0];
        }

        var row = new ProportionalDock
        {
            Id = "row",
            Orientation = Dock.Model.Core.Orientation.Horizontal,
            VisibleDockables = factory.CreateList<IDockable>(left, new ProportionalDockSplitter { Id = "split-1" }, center),
        };

        IDockable main = row;
        if (bottomTools is { Count: > 0 })
        {
            var bottom = new ToolDock
            {
                Id = "bottom",
                Title = "Panels",
                Proportion = 0.3,
                Alignment = Alignment.Bottom,
                VisibleDockables = factory.CreateList<IDockable>(bottomTools.Select(p => Tool(p)).ToArray()),
            };
            bottom.ActiveDockable = bottom.VisibleDockables![0];
            row.Proportion = 0.7;
            main = new ProportionalDock
            {
                Id = "column",
                Orientation = Dock.Model.Core.Orientation.Vertical,
                VisibleDockables = factory.CreateList<IDockable>(row, new ProportionalDockSplitter { Id = "split-2" }, bottom),
            };
        }

        var root = new RootDock
        {
            Id = "root",
            IsCollapsable = false,
            VisibleDockables = factory.CreateList<IDockable>(main),
            ActiveDockable = main,
            DefaultDockable = main,
        };
        factory.InitLayout(root);

        return new DockControl { Factory = factory, Layout = root };
    }

    private static Tool Tool(GkPanel p) => new() { Id = p.Id, Title = p.Title, Content = p.Content, CanClose = false };

    private static Document Doc(GkPanel p) => new() { Id = p.Id, Title = p.Title, Content = p.Content };
}
