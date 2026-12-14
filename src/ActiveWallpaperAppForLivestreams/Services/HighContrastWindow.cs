using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using Button = System.Windows.Controls.Button;
using CheckBox = System.Windows.Controls.CheckBox;
using Control = System.Windows.Controls.Control;
using Panel = System.Windows.Controls.Panel;
using TextBox = System.Windows.Controls.TextBox;

namespace ActiveWallpaperAppForLivestreams.Services;

/// <summary>
/// High Contrast colors for windows that keep their own layout.
/// System window, text, and control colors match the tray cue and donation rows.
/// </summary>
internal static class HighContrastWindow
{
    internal static void Apply(Window window) => Apply(window, SystemParameters.HighContrast);

    internal static void Apply(Window window, bool highContrast)
    {
        if (!highContrast)
        {
            return;
        }

        window.Background = System.Windows.SystemColors.WindowBrush;
        window.Foreground = System.Windows.SystemColors.WindowTextBrush;
        if (window.Content is DependencyObject root)
        {
            ApplyToTree(root);
        }
    }

    private static void ApplyToTree(DependencyObject node)
    {
        switch (node)
        {
            case TextBlock text:
                text.Foreground = System.Windows.SystemColors.WindowTextBrush;
                text.Background = System.Windows.SystemColors.WindowBrush;
                break;
            case TextBox box:
                box.Background = System.Windows.SystemColors.WindowBrush;
                box.Foreground = System.Windows.SystemColors.WindowTextBrush;
                box.BorderBrush = System.Windows.SystemColors.WindowTextBrush;
                break;
            case Button button:
                button.Background = System.Windows.SystemColors.ControlBrush;
                button.Foreground = System.Windows.SystemColors.ControlTextBrush;
                button.BorderBrush = System.Windows.SystemColors.ControlTextBrush;
                break;
            case CheckBox check:
                check.Foreground = System.Windows.SystemColors.WindowTextBrush;
                break;
            case Panel panel:
                panel.Background = System.Windows.SystemColors.WindowBrush;
                break;
            case Border border:
                border.Background = System.Windows.SystemColors.WindowBrush;
                border.BorderBrush = System.Windows.SystemColors.WindowTextBrush;
                break;
            case Control control:
                control.Background = System.Windows.SystemColors.WindowBrush;
                control.Foreground = System.Windows.SystemColors.WindowTextBrush;
                break;
        }

        foreach (var child in LogicalTreeHelper.GetChildren(node))
        {
            if (child is DependencyObject dependency)
            {
                ApplyToTree(dependency);
            }
        }
    }
}
