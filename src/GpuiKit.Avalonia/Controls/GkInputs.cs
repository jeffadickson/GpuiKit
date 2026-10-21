using Avalonia;
using Avalonia.Controls;
using Avalonia.Controls.Primitives;

namespace GpuiKit.Avalonia.Controls;

// Thin subclasses: behaviour (keyboard, automation, binding) is Avalonia's; look is the Gk* ControlThemes.
// Each overrides the style key so themes target it without restyling the host app's stock controls.

/// <summary>On/off switch (gpui <c>switch</c>).</summary>
public class GkSwitch : ToggleButton
{
    protected override Type StyleKeyOverride => typeof(GkSwitch);
}

public class GkCheckBox : CheckBox
{
    protected override Type StyleKeyOverride => typeof(GkCheckBox);
}

public class GkRadioButton : RadioButton
{
    protected override Type StyleKeyOverride => typeof(GkRadioButton);
}

public class GkSlider : Slider
{
    protected override Type StyleKeyOverride => typeof(GkSlider);
}

public class GkProgressBar : ProgressBar
{
    protected override Type StyleKeyOverride => typeof(GkProgressBar);
}

/// <summary>Text input with optional placeholder (<see cref="TextBox.PlaceholderText"/>).</summary>
public class GkTextBox : TextBox
{
    protected override Type StyleKeyOverride => typeof(GkTextBox);
}

public class GkTabControl : TabControl
{
    protected override Type StyleKeyOverride => typeof(GkTabControl);
}

public class GkTabItem : TabItem
{
    protected override Type StyleKeyOverride => typeof(GkTabItem);
}

/// <summary>Collapsible section with a header (gpui <c>accordion</c>/<c>collapsible</c>).</summary>
public class GkExpander : Expander
{
    protected override Type StyleKeyOverride => typeof(GkExpander);
}
