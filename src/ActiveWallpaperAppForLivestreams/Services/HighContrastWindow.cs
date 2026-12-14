using System.ComponentModel;
using System.Runtime.CompilerServices;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using Button = System.Windows.Controls.Button;
using CheckBox = System.Windows.Controls.CheckBox;
using Control = System.Windows.Controls.Control;
using Panel = System.Windows.Controls.Panel;
using TextBox = System.Windows.Controls.TextBox;
using WebView2 = Microsoft.Web.WebView2.Wpf.WebView2;

namespace ActiveWallpaperAppForLivestreams.Services;

/// <summary>
/// High Contrast colors for windows that keep their own layout.
/// System window, text, and control colors match the tray cue and donation rows.
/// The YouTube chat document itself is left unchanged.
/// </summary>
internal static class HighContrastWindow
{
    private static readonly ConditionalWeakTable<DependencyObject, BrushRecord> Originals = new();

    internal static void Apply(Window window) => Apply(window, SystemParameters.HighContrast);

    /// <summary>Reapply or restore colors when High Contrast changes while the window is open.</summary>
    internal static void Watch(Window window)
    {
        void OnChanged(object? sender, PropertyChangedEventArgs e)
        {
            if (e.PropertyName is null
                || e.PropertyName.Length == 0
                || e.PropertyName == nameof(SystemParameters.HighContrast))
            {
                Apply(window);
            }
        }

        SystemParameters.StaticPropertyChanged += OnChanged;
        window.Closed += (_, _) => SystemParameters.StaticPropertyChanged -= OnChanged;
    }

    internal static void Apply(Window window, bool highContrast)
    {
        if (!highContrast)
        {
            Restore(window);
            return;
        }

        Remember(window);
        window.Background = System.Windows.SystemColors.WindowBrush;
        window.Foreground = System.Windows.SystemColors.WindowTextBrush;
        if (window.Content is DependencyObject root)
        {
            ApplyToTree(root, highContrast: true);
        }
    }

    private static void Restore(Window window)
    {
        if (Originals.TryGetValue(window, out var windowRecord))
        {
            window.Background = windowRecord.Background;
            window.Foreground = windowRecord.Foreground;
        }

        if (window.Content is DependencyObject root)
        {
            RestoreTree(root);
        }
    }

    private static void ApplyToTree(DependencyObject node, bool highContrast)
    {
        Remember(node);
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
            case WebView2 view:
                // Match the control chrome only. Do not script or restyle the chat document.
                var color = System.Windows.SystemColors.WindowColor;
                view.DefaultBackgroundColor = System.Drawing.Color.FromArgb(color.A, color.R, color.G, color.B);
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

        _ = highContrast;
        foreach (var child in LogicalTreeHelper.GetChildren(node))
        {
            if (child is DependencyObject dependency)
            {
                ApplyToTree(dependency, highContrast);
            }
        }
    }

    private static void RestoreTree(DependencyObject node)
    {
        if (Originals.TryGetValue(node, out var record))
        {
            switch (node)
            {
                case TextBlock text:
                    text.Foreground = record.Foreground;
                    text.Background = record.Background;
                    break;
                case TextBox box:
                    box.Background = record.Background;
                    box.Foreground = record.Foreground;
                    box.BorderBrush = record.Border;
                    break;
                case Button button:
                    button.Background = record.Background;
                    button.Foreground = record.Foreground;
                    button.BorderBrush = record.Border;
                    break;
                case CheckBox check:
                    check.Foreground = record.Foreground;
                    break;
                case WebView2 view:
                    if (record.ViewBackground is System.Drawing.Color saved)
                    {
                        view.DefaultBackgroundColor = saved;
                    }

                    break;
                case Panel panel:
                    panel.Background = record.Background;
                    break;
                case Border border:
                    border.Background = record.Background;
                    border.BorderBrush = record.Border;
                    break;
                case Control control:
                    control.Background = record.Background;
                    control.Foreground = record.Foreground;
                    break;
            }
        }

        foreach (var child in LogicalTreeHelper.GetChildren(node))
        {
            if (child is DependencyObject dependency)
            {
                RestoreTree(dependency);
            }
        }
    }

    private static void Remember(DependencyObject node)
    {
        if (Originals.TryGetValue(node, out _))
        {
            return;
        }

        var record = new BrushRecord();
        switch (node)
        {
            case Window window:
                record.Background = window.Background;
                record.Foreground = window.Foreground;
                break;
            case TextBlock text:
                record.Foreground = text.Foreground;
                record.Background = text.Background;
                break;
            case TextBox box:
                record.Background = box.Background;
                record.Foreground = box.Foreground;
                record.Border = box.BorderBrush;
                break;
            case Button button:
                record.Background = button.Background;
                record.Foreground = button.Foreground;
                record.Border = button.BorderBrush;
                break;
            case CheckBox check:
                record.Foreground = check.Foreground;
                break;
            case WebView2 view:
                record.ViewBackground = view.DefaultBackgroundColor;
                break;
            case Panel panel:
                record.Background = panel.Background;
                break;
            case Border border:
                record.Background = border.Background;
                record.Border = border.BorderBrush;
                break;
            case Control control:
                record.Background = control.Background;
                record.Foreground = control.Foreground;
                break;
        }

        Originals.Add(node, record);
    }

    private sealed class BrushRecord
    {
        public System.Windows.Media.Brush? Background { get; set; }
        public System.Windows.Media.Brush? Foreground { get; set; }
        public System.Windows.Media.Brush? Border { get; set; }
        public System.Drawing.Color? ViewBackground { get; set; }
    }
}
