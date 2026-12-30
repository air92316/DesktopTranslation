using System.Windows;
using System.Windows.Media;

namespace DesktopTranslation.Helpers;

/// <summary>Size of text and controls in our windows, on top of the scaling Windows applies for the monitor.</summary>
public static class UiScale
{
    public const double Min = 0.8;
    public const double Max = 2.5;
    public const double Step = 0.1;

    /// <summary>Beyond this the automatic size would fill the screen of a small high-resolution laptop.</summary>
    private const double MaxAutomatic = 1.5;

    /// <param name="setting">The size the user chose; 0 for automatic.</param>
    public static double Resolve(double setting) =>
        setting > 0 ? setting : Math.Min(Win32Interop.GetSystemDpiScale(), MaxAutomatic);

    /// <summary>Scales a dialog of fixed size, but never beyond the screen: its buttons must stay reachable.</summary>
    public static void ApplyToDialog(Window dialog, double setting)
    {
        var scale = Resolve(setting);
        if (dialog.Content is FrameworkElement root)
            root.LayoutTransform = new ScaleTransform(scale, scale);

        dialog.Width = Math.Min(dialog.Width * scale, SystemParameters.WorkArea.Width);
        dialog.Height = Math.Min(dialog.Height * scale, SystemParameters.WorkArea.Height);
    }
}
