using Microsoft.UI.Xaml.Media;
using Windows.UI.ViewManagement;

namespace Oblivious;

// Native controls use their theme resources. Supply the same system pairs to the
// chart paths, calendar cells and other visuals that are created in code.
internal sealed class HighContrastPalette(UISettings settings)
{
    internal SolidColorBrush Text { get; } = new(settings.UIElementColor(UIElementType.WindowText));
    internal SolidColorBrush Surface { get; } = new(settings.UIElementColor(UIElementType.Window));
    internal SolidColorBrush Selection { get; } = new(settings.UIElementColor(UIElementType.Highlight));
    internal SolidColorBrush SelectedText { get; } = new(settings.UIElementColor(UIElementType.HighlightText));
    internal SolidColorBrush Link { get; } = new(settings.UIElementColor(UIElementType.Hotlight));
    internal SolidColorBrush Disabled { get; } = new(settings.UIElementColor(UIElementType.GrayText));
}
