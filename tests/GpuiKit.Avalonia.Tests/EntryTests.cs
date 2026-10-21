using Avalonia;
using Avalonia.Controls;
using Avalonia.Headless;
using Avalonia.Headless.XUnit;
using Avalonia.Input;
using Avalonia.Interactivity;
using Avalonia.VisualTree;
using GpuiKit.Avalonia.Controls;
using GpuiKit.Core;

namespace GpuiKit.Avalonia.Tests;

public class EntryTests
{
    private static Window Show(Control content)
    {
        var win = new Window { Width = 500, Height = 300, Content = content };
        win.Show();
        win.UpdateLayout();
        return win;
    }

    private static void Click(Button b) => b.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));

    [AvaloniaFact]
    public void NumberInputButtonsStepWithPrecisionAndBounds()
    {
        var n = new GkNumberInput { Text = "0.1", Step = 0.2, Maximum = 0.5 };
        Show(n);
        var up = n.GetVisualDescendants().OfType<Button>().Single(b => b.Name == "PART_Up");
        var down = n.GetVisualDescendants().OfType<Button>().Single(b => b.Name == "PART_Down");
        Click(up);
        Assert.Equal("0.3", n.Text);       // the Rust test stepping_preserves_precision
        Click(up);
        Assert.Equal("0.5", n.Text);
        Click(up);
        Assert.Equal("0.5", n.Text);       // at the maximum: unchanged
        Click(down);
        Assert.Equal("0.3", n.Text);
    }

    [AvaloniaFact]
    public void NumberInputArrowKeysStepAndIgnoreNonNumbers()
    {
        var n = new GkNumberInput { Text = "abc" };
        var win = Show(n);
        n.GetVisualDescendants().OfType<TextBox>().Single().Focus();
        win.KeyPressQwerty(PhysicalKey.ArrowUp, RawInputModifiers.None);
        Assert.Equal("1", n.Text);         // unparsable current value steps from 0
        win.KeyPressQwerty(PhysicalKey.ArrowDown, RawInputModifiers.None);
        win.KeyPressQwerty(PhysicalKey.ArrowDown, RawInputModifiers.None);
        Assert.Equal("-1", n.Text);
    }

    [AvaloniaFact]
    public void OtpAcceptsDigitsOnlyUpToLengthAndCompletes()
    {
        var completed = 0;
        var otp = new GkOtpInput { Length = 4 };
        otp.Completed += (_, _) => completed++;
        var win = Show(otp);
        otp.Focus();
        foreach (var k in new[] { PhysicalKey.Digit1, PhysicalKey.A, PhysicalKey.Digit2, PhysicalKey.Digit3, PhysicalKey.Digit4, PhysicalKey.Digit5 })
        {
            win.KeyPressQwerty(k, RawInputModifiers.None);
            win.KeyReleaseQwerty(k, RawInputModifiers.None);
        }
        Assert.Equal("1234", otp.Value);   // 'a' ignored, '5' beyond length ignored
        Assert.Equal(1, completed);
        win.KeyPressQwerty(PhysicalKey.Backspace, RawInputModifiers.None);
        Assert.Equal("123", otp.Value);
        var cells = otp.GetVisualDescendants().OfType<Border>().Where(b => b.Classes.Contains("gk-otp-cell")).ToList();
        Assert.Equal(4, cells.Count);
        Assert.Equal(3, cells.Count(c => c.Classes.Contains("filled")));
        Assert.Contains("active", cells[3].Classes);
    }

    [AvaloniaFact]
    public void SelectShowsSelectedItemAndChangesSelection()
    {
        var s = new GkSelect
        {
            Items = { new GkSelectItem { Content = "Apple" }, new GkSelectItem { Content = "Banana" } },
            SelectedIndex = 0,
        };
        Show(s);
        Assert.Equal("Apple", ((GkSelectItem)s.SelectedItem!).Content);
        s.SelectedIndex = 1;
        Assert.Equal("Banana", ((GkSelectItem)s.SelectedItem!).Content);
        s.IsDropDownOpen = true;
        Assert.True(s.IsDropDownOpen);
    }
}
