using Avalonia.Controls;

namespace GpuiKit.Avalonia.Controls;

/// <summary>
/// Themed button. Derives from <see cref="Button"/> (so commands, keyboard activation and automation come
/// for free); look is entirely in the <c>GkButton*</c> ControlThemes. Needs its own type only so ControlThemes
/// can target it without clobbering every <see cref="Button"/> in the host app.
/// </summary>
public class GkButton : Button
{
    protected override Type StyleKeyOverride => typeof(GkButton);
}
