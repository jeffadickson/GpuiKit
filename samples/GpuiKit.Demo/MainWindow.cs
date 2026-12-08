using Avalonia;
using Avalonia.Controls;
using Avalonia.Layout;
using Avalonia.Markup.Xaml.MarkupExtensions;
using Avalonia.Media;
using Avalonia.Styling;
using GpuiKit.Avalonia.Controls;
using GpuiKit.Avalonia.Theming;
using GpuiKit.Core;
using GpuiKit.Core.Theming;
using GpuiKit.Integrations;

namespace GpuiKit.Demo;

/// <summary>Code-built gallery of the Phase 2 spike controls. Built in code so the demo has no XAML-only failure modes.</summary>
public class MainWindow : Window
{
    /// <summary>The full-height gallery content (inside the ScrollViewer); screenshots render this so they are not limited by screen height.</summary>
    public StackPanel Gallery { get; }

    private readonly TextBlock _status = new() { Text = "Ready" };
    private Control? _tooltipTrigger;
    private GkHoverCard? _card;

    public MainWindow()
    {
        Title = "GpuiKit demo";
        Width = 900;
        Height = 700;
        this[!BackgroundProperty] = new DynamicResourceExtension("GkBackground"); // ThemeDictionaries need a live variant

        var root = new DockPanel { Margin = new Thickness(16) };
        var top = Toolbar();
        DockPanel.SetDock(top, global::Avalonia.Controls.Dock.Top);
        DockPanel.SetDock(_status, global::Avalonia.Controls.Dock.Bottom);
        _status.Margin = new Thickness(0, 8, 0, 0);
        root.Children.Add(top);
        root.Children.Add(_status);

        var body = new StackPanel { Spacing = 20, Margin = new Thickness(0, 16, 0, 0) };
        Gallery = body;
        body.Background = null;
        body[!Panel.BackgroundProperty] = new DynamicResourceExtension("GkBackground"); // opaque, so text antialiases cleanly in captures
        body.Children.Add(Section("Buttons", ButtonsRow()));
        body.Children.Add(Section("Badges & alerts", Feedback()));
        body.Children.Add(Section("Card, avatar, gauge, loading", Display()));
        body.Children.Add(Section("Form controls", Inputs()));
        body.Children.Add(Section("Tabs & accordion", TabsAndAccordion()));
        body.Children.Add(Section("Pagination, time field, toasts", Composites()));
        body.Children.Add(Section("Navigation & misc", Misc()));
        body.Children.Add(Section("Calendar & date picker", Dates()));
        body.Children.Add(Section("Tooltip & hover card", TooltipsAndCards()));
        body.Children.Add(Section("Carousel, questionnaire, colour picker", Models()));
        body.Children.Add(Section("Integrations: editor, markdown, diff, chart", Integrations()));
        body.Children.Add(Section("Popover / Dialog", OverlayRow()));
        body.Children.Add(Section("Table (10,000 rows, virtualized)", Table()));
        root.Children.Add(new ScrollViewer { Content = body });
        Content = root;
    }

    private Control Toolbar()
    {
        var themes = new ComboBox { ItemsSource = new[] { "Default", "Ayu" }, SelectedIndex = 0, Width = 140 };
        themes.SelectionChanged += (_, _) =>
        {
            var set = themes.SelectedIndex == 1 ? LoadAyu() : ThemeSet.Default();
            if (set is not null)
            {
                GkThemeManager.Apply(Application.Current!, set);
                _status.Text = $"Theme: {set.Name}";
            }
        };

        var dark = new ToggleSwitch { OnContent = "Dark", OffContent = "Light" };
        dark.IsCheckedChanged += (_, _) => RequestedThemeVariant = dark.IsChecked == true ? ThemeVariant.Dark : ThemeVariant.Light;

        return new StackPanel
        {
            Orientation = Orientation.Horizontal,
            Spacing = 16,
            Children = { new TextBlock { Text = "GpuiKit", FontSize = 20, FontWeight = FontWeight.Bold, VerticalAlignment = VerticalAlignment.Center }, themes, dark },
        };
    }

    // Looks for the Rust theme next to the exe (copied by the build) or in the reference tree.
    private static ThemeSet? LoadAyu()
    {
        foreach (var path in new[]
        {
            Path.Combine(AppContext.BaseDirectory, "themes", "ayu.json"),
            Path.GetFullPath(Path.Combine(AppContext.BaseDirectory, "../../../../../../gpui-kit-0.8.0/themes/ayu.json")),
        })
        {
            if (File.Exists(path)) return ThemeSet.Load(path);
        }
        return null;
    }

    private static Control Section(string title, Control content) => new StackPanel
    {
        Spacing = 8,
        Children = { new TextBlock { Text = title, FontWeight = FontWeight.SemiBold, FontSize = 16 }, content },
    };

    private Control ButtonsRow()
    {
        GkButton Make(string text, string theme)
        {
            var b = new GkButton { Content = text };
            b.Theme = (ControlTheme)Application.Current!.FindResource(theme)!;
            var count = 0;
            b.Click += (_, _) => _status.Text = $"{text} clicked {++count}x";
            return b;
        }

        var disabled = Make("Disabled", "GkButtonPrimary");
        disabled.IsEnabled = false;
        return new StackPanel
        {
            Orientation = Orientation.Horizontal,
            Spacing = 8,
            Children = { Make("Primary", "GkButtonPrimary"), Make("Secondary", "GkButtonSecondary"), Make("Danger", "GkButtonDanger"), Make("Ghost", "GkButtonGhost"), disabled },
        };
    }

    private static Control Feedback()
    {
        var badges = new StackPanel { Orientation = Orientation.Horizontal, Spacing = 8 };
        foreach (var v in Enum.GetValues<GkVariant>())
        {
            badges.Children.Add(new GkBadge { Content = v.ToString(), Variant = v });
        }
        return new StackPanel
        {
            Spacing = 10,
            Children =
            {
                badges,
                new GkAlert { Title = "Saved", Variant = GkVariant.Success, Content = "Your changes were stored." },
                new GkAlert { Title = "Disk almost full", Variant = GkVariant.Warning, Content = "92% used." },
                new GkAlert { Title = "Upload failed", Variant = GkVariant.Danger, Content = "Check your connection and retry." },
                new GkAlert { Variant = GkVariant.Info, Content = "Alerts without a title just show the body." },
            },
        };
    }

    private static Control Display()
    {
        var gauges = new StackPanel { Orientation = Orientation.Horizontal, Spacing = 16 };
        foreach (var v in new[] { 30.0, 70.0, 92.0 })
        {
            gauges.Children.Add(new GkGauge { Value = v, Width = 130 });
        }
        return new StackPanel
        {
            Orientation = Orientation.Horizontal,
            Spacing = 24,
            Children =
            {
                new GkCard { Title = "Card", Width = 220, Content = new TextBlock { Text = "Bordered container with a title.", TextWrapping = TextWrapping.Wrap } },
                new StackPanel { Spacing = 8, Children = { new GkAvatar { DisplayName = "Ada Lovelace" }, new GkAvatar { DisplayName = "Grace Hopper" } } },
                gauges,
                new StackPanel { Spacing = 8, Width = 140, Children = { new GkSpinner(), new GkSkeleton(), new GkSkeleton { Width = 90 } } },
            },
        };
    }

    private static Control Inputs()
    {
        var progress = new GkProgressBar { Value = 64 };
        var slider = new GkSlider { Minimum = 0, Maximum = 100, Value = 64, Width = 260, HorizontalAlignment = HorizontalAlignment.Left };
        slider.PropertyChanged += (_, e) => { if (e.Property == global::Avalonia.Controls.Primitives.RangeBase.ValueProperty) progress.Value = slider.Value; };
        return new StackPanel
        {
            Spacing = 12,
            Children =
            {
                new StackPanel { Orientation = Orientation.Horizontal, Spacing = 24, Children =
                {
                    new GkSwitch { IsChecked = true }, new GkSwitch(),
                    new GkCheckBox { Content = "Checked", IsChecked = true }, new GkCheckBox { Content = "Unchecked" },
                    new GkRadioButton { Content = "One", IsChecked = true, GroupName = "r" }, new GkRadioButton { Content = "Two", GroupName = "r" },
                } },
                new GkTextBox { PlaceholderText = "Placeholder text", Width = 260, HorizontalAlignment = HorizontalAlignment.Left },
                new GkTextBox { Text = "Filled value", Width = 260, HorizontalAlignment = HorizontalAlignment.Left },
                slider,
                new StackPanel { Width = 260, HorizontalAlignment = HorizontalAlignment.Left, Children = { progress } },
            },
        };
    }

    private static Control TabsAndAccordion()
    {
        var tabs = new GkTabControl
        {
            Items =
            {
                new GkTabItem { Header = "Account", Content = new TextBlock { Text = "Account settings" } },
                new GkTabItem { Header = "Password", Content = new TextBlock { Text = "Change password" } },
                new GkTabItem { Header = "Billing", Content = new TextBlock { Text = "Billing details" } },
            },
        };
        return new StackPanel
        {
            Spacing = 12,
            Children =
            {
                tabs,
                new StackPanel { Width = 360, HorizontalAlignment = HorizontalAlignment.Left, Children =
                {
                    new GkExpander { Header = "Is it accessible?", IsExpanded = true, Content = new TextBlock { Text = "Yes. Keyboard and automation come from Avalonia." } },
                    new GkExpander { Header = "Is it themed?", Content = new TextBlock { Text = "Yes, from the Gk theme brushes." } },
                } },
            },
        };
    }

    private GkToaster? _toaster;
    private GkDialog? _dialog;

    /// <summary>Opens a dialog, toasts and a popover for screenshot capture.</summary>
    public void OpenOverlaysForCapture()
    {
        _toaster ??= new GkToaster(this);
        _toaster.Show(new GkToast("Saved", "Your changes were stored.", GkVariant.Success));
        _toaster.Show(new GkToast("Disk almost full", "92% used.", GkVariant.Warning));
        _dialog!.IsOpen = true;
    }

    /// <summary>Scrolls the tooltip row to the middle of the window so a whole-window capture shows it.</summary>
    public void ScrollToTooltips() => _tooltipTrigger?.BringIntoView(new global::Avalonia.Rect(-40, -120, 400, 300));

    /// <summary>Shows the first tooltip and the hover card for screenshot capture (a capture has no pointer to hover with).</summary>
    public void OpenTooltipsForCapture()
    {
        if (_tooltipTrigger is { } trigger && GkTooltip.HostFor(trigger) is { } host)
        {
            GkTooltip.SetShowDelay(trigger, 0);
            trigger.RaiseEvent(new global::Avalonia.Input.PointerEventArgs(global::Avalonia.Input.InputElement.PointerEnteredEvent, trigger,
                new global::Avalonia.Input.Pointer(1, global::Avalonia.Input.PointerType.Mouse, true), trigger, new global::Avalonia.Point(5, 5),
                0, new global::Avalonia.Input.PointerPointProperties(), global::Avalonia.Input.KeyModifiers.None));
            host.Step(200);
        }
        if (_card is { } card)
        {
            card.Model.OnTriggerHover(true);
            card.Step(600);
        }
    }

    private static Control Dates()
    {
        var cal = new GkCalendar { SelectedDate = new DateOnly(2026, 10, 21) };
        cal.ShowMonth(2026, 10);
        return new StackPanel
        {
            Orientation = Orientation.Horizontal,
            Spacing = 24,
            Children = { cal, new GkDatePicker { VerticalAlignment = VerticalAlignment.Top } },
        };
    }

    private static Control Integrations()
    {
        var editor = new GkCodeEditor
        {
            Language = ".cs",
            Height = 150,
            Text = "// Syntax highlighting via TextMate\npublic static int Fib(int n) =>\n    n < 2 ? n : Fib(n - 1) + Fib(n - 2);\n",
        };
        var chart = new GkChart { Height = 180, Width = 420 };
        chart.AddLine(new double[] { 0, 1, 2, 3, 4, 5 }, new double[] { 1, 3, 2, 5, 4, 6 }, "visits");
        chart.AddLine(new double[] { 0, 1, 2, 3, 4, 5 }, new double[] { 2, 2, 3, 3, 5, 5 }, "signups");
        return new StackPanel
        {
            Spacing = 12,
            Children =
            {
                new Border { Child = editor, BorderThickness = new Thickness(1), CornerRadius = new CornerRadius(6), ClipToBounds = true, [!Border.BorderBrushProperty] = new DynamicResourceExtension("GkBorder") },
                new GkMarkdown { Source = "## Markdown\n\nRendered with **Markdown.Avalonia**: lists, `code`, [links](https://example.com).\n\n- one\n- two", Height = 140 },
                new Border { Height = 150, Child = new GkDiffView { OldText = "alpha\nbeta\ngamma", NewText = "alpha\nBETA\ngamma\ndelta" }, BorderThickness = new Thickness(1), [!Border.BorderBrushProperty] = new DynamicResourceExtension("GkBorder") },
                chart,
            },
        };
    }

    private Control TooltipsAndCards()
    {
        var save = new GkButton { Content = "Hover for tooltip" };
        _tooltipTrigger = save;
        GkTooltip.SetTip(save, "Save the document");
        var below = new GkButton { Content = "Tooltip below", Theme = (ControlTheme)Application.Current!.FindResource("GkButtonSecondary")! };
        GkTooltip.SetTip(below, "Placed below the trigger");
        GkTooltip.SetPlacement(below, Placement.Bottom);
        var card = new GkHoverCard
        {
            Content = new TextBlock { Text = "@gpuikit", TextDecorations = TextDecorations.Underline, VerticalAlignment = VerticalAlignment.Center },
            CardContent = new StackPanel
            {
                Width = 220, Spacing = 4,
                Children =
                {
                    new TextBlock { Text = "GpuiKit", FontWeight = FontWeight.SemiBold },
                    new TextBlock { Text = "C# / Avalonia port of gpui-kit. Opens after 600ms, closes 300ms after you leave.", TextWrapping = TextWrapping.Wrap },
                },
            },
        };
        _card = card;
        return new StackPanel { Orientation = Orientation.Horizontal, Spacing = 16, Margin = new Thickness(0, 60, 0, 120), Children = { save, below, card } };
    }

    private Control Models()
    {
        var carousel = new GkCarousel { IsLooping = true, Height = 140, Width = 420, HorizontalAlignment = HorizontalAlignment.Left };
        foreach (var (text, color) in new[] { ("Slide one", "#3b82f6"), ("Slide two", "#22c55e"), ("Slide three", "#f97316") })
        {
            carousel.Items.Add(new Border
            {
                Background = new SolidColorBrush(Color.Parse(color)),
                Child = new TextBlock { Text = text, Foreground = Brushes.White, FontSize = 22, HorizontalAlignment = HorizontalAlignment.Center, VerticalAlignment = VerticalAlignment.Center },
            });
        }

        var questionnaire = new GkQuestionnaire
        {
            Width = 420,
            HorizontalAlignment = HorizontalAlignment.Left,
            Model = new QuestionnaireModel(new[]
            {
                new QuestionnaireItem("lang", "Which language do you use most?")
                {
                    Required = true,
                    Choices = new[] { new QuestionnaireChoice("rust", "Rust"), new QuestionnaireChoice("cs", "C#"), new QuestionnaireChoice("other", "Something else") },
                    Input = new QuestionnaireInput("Tell us more"),
                },
                new QuestionnaireItem("why", "What do you build?")
                {
                    Multiple = true,
                    Choices = new[] { new QuestionnaireChoice("ui", "Desktop UI"), new QuestionnaireChoice("cli", "Command-line tools") },
                },
            }).WithShortcuts(QuestionnaireShortcutMode.Letters),
        };
        questionnaire.Model!.ActivateChoice("lang", "cs");

        return new StackPanel
        {
            Spacing = 16,
            Children =
            {
                carousel,
                questionnaire,
                new StackPanel { Orientation = Orientation.Horizontal, Spacing = 8, Children =
                {
                    new TextBlock { Text = "Colour", VerticalAlignment = VerticalAlignment.Center },
                    new GkColorPicker { Color = Color.Parse("#3b82f6") },
                } },
            },
        };
    }

    private Control Misc()
    {
        var sheet = new GkSheet { Title = "Settings", Content = new TextBlock { Text = "Sheet content. Esc or click outside to close." } };
        var openSheet = new GkButton { Content = "Open sheet", Theme = (ControlTheme)Application.Current!.FindResource("GkButtonSecondary")! };
        openSheet.Click += (_, _) => sheet.IsOpen = true;
        return new StackPanel
        {
            Spacing = 12,
            Children =
            {
                new GkBreadcrumb { Items = new[] { new GkCrumb("Home"), new GkCrumb("Docs"), new GkCrumb("Components") } },
                new GkStepper { Steps = new[] { new GkStep("Account"), new GkStep("Plan", "Pick one"), new GkStep("Payment") }, Current = 1 },
                new StackPanel { Orientation = Orientation.Horizontal, Spacing = 16, Children =
                {
                    new GkRating { Value = 3 },
                    new GkTag { Content = "rust", IsRemovable = true }, new GkTag { Content = "csharp" },
                    new StackPanel { Orientation = Orientation.Horizontal, Spacing = 4, Children = { new GkKbd { Content = "Ctrl" }, new GkKbd { Content = "K" } } },
                    openSheet, sheet,
                } },
                new GkEmpty { Title = "No results", Description = "Try adjusting your search.", Width = 360, HorizontalAlignment = HorizontalAlignment.Left },
            },
        };
    }

    private Control Composites()
    {
        var pager = new GkPagination { CurrentPage = 5, TotalPages = 20, VisiblePages = 7 };
        var time = new GkTimeField { Precision = TimePrecision.Second, Time = new TimeOnly(9, 30, 15) };
        var time12 = new GkTimeField { HourCycle = HourCycle.H12, Time = new TimeOnly(15, 5) };

        var toastButtons = new StackPanel { Orientation = Orientation.Horizontal, Spacing = 8 };
        foreach (var v in new[] { GkVariant.Default, GkVariant.Success, GkVariant.Warning, GkVariant.Danger })
        {
            var b = new GkButton { Content = $"{v} toast" };
            b.Theme = (ControlTheme)Application.Current!.FindResource("GkButtonSecondary")!;
            b.Click += (_, _) =>
            {
                _toaster ??= new GkToaster(TopLevel.GetTopLevel(this)!);
                _toaster.Show(new GkToast($"{v} notification", "Hover to pause; auto-hides after 5s.", v));
            };
            toastButtons.Children.Add(b);
        }
        return new StackPanel
        {
            Spacing = 12,
            Children =
            {
                pager,
                new StackPanel { Orientation = Orientation.Horizontal, Spacing = 16, Children = { time, time12 } },
                toastButtons,
            },
        };
    }

    private Control OverlayRow()
    {
        var trigger = new GkButton { Content = "Open popover" };
        var popover = new GkPopover
        {
            Trigger = trigger,
            Content = new StackPanel { Spacing = 4, Children = { new TextBlock { Text = "Popover content" }, new TextBlock { Text = "Esc or click outside to close", Opacity = 0.7 } } },
        };
        trigger.Click += (_, _) => popover.IsOpen = !popover.IsOpen;

        var placement = new ComboBox { ItemsSource = Enum.GetValues<Placement>(), SelectedItem = Placement.Bottom, Width = 110 };
        placement.SelectionChanged += (_, _) => popover.Placement = (Placement?)placement.SelectedItem;
        var align = new ComboBox { ItemsSource = Enum.GetValues<Align>(), SelectedItem = Align.Center, Width = 110 };
        align.SelectionChanged += (_, _) => popover.Align = (Align)align.SelectedItem!;

        var confirm = new GkButton { Content = "Confirm" };
        var cancel = new GkButton { Content = "Cancel", Theme = (ControlTheme)Application.Current!.FindResource("GkButtonSecondary")! };
        var dialog = new GkDialog
        {
            Title = "Delete item?",
            Content = new StackPanel
            {
                Spacing = 12,
                Children =
                {
                    new TextBlock { Text = "This cannot be undone.", TextWrapping = TextWrapping.Wrap },
                    new StackPanel { Orientation = Orientation.Horizontal, Spacing = 8, HorizontalAlignment = HorizontalAlignment.Right, Children = { cancel, confirm } },
                },
            },
        };
        _dialog = dialog;
        confirm.Click += (_, _) => { dialog.IsOpen = false; _status.Text = "Confirmed"; };
        cancel.Click += (_, _) => { dialog.IsOpen = false; _status.Text = "Cancelled"; };
        var open = new GkButton { Content = "Open dialog", Theme = (ControlTheme)Application.Current!.FindResource("GkButtonDanger")! };
        open.Click += (_, _) => dialog.IsOpen = true;

        return new StackPanel
        {
            Orientation = Orientation.Horizontal,
            Spacing = 8,
            Children = { trigger, placement, align, popover, open, dialog },
        };
    }

    private sealed record Person(int Id, string Name, string Role, double Score);

    private static Control Table()
    {
        var roles = new[] { "Engineer", "Designer", "Manager", "Analyst" };
        var rows = Enumerable.Range(1, 10_000).Select(i => new Person(i, $"Person {i}", roles[i % roles.Length], Math.Round(i % 97 * 1.03, 1))).ToList();
        var table = new GkTable { ItemsSource = rows, Height = 260, IsReadOnly = true };
        table.Columns.Add(new DataGridTextColumn { Header = "Id", Binding = new global::Avalonia.Data.Binding(nameof(Person.Id)), Width = new DataGridLength(70) });
        table.Columns.Add(new DataGridTextColumn { Header = "Name", Binding = new global::Avalonia.Data.Binding(nameof(Person.Name)), Width = new DataGridLength(1, DataGridLengthUnitType.Star) });
        table.Columns.Add(new DataGridTextColumn { Header = "Role", Binding = new global::Avalonia.Data.Binding(nameof(Person.Role)), Width = new DataGridLength(140) });
        table.Columns.Add(new DataGridTextColumn { Header = "Score", Binding = new global::Avalonia.Data.Binding(nameof(Person.Score)), Width = new DataGridLength(90) });
        return table;
    }
}
