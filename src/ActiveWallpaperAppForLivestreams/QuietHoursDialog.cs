using System.Windows;
using System.Windows.Controls;
using ActiveWallpaperAppForLivestreams.Services;
using Button = System.Windows.Controls.Button;
using CheckBox = System.Windows.Controls.CheckBox;
using FontFamily = System.Windows.Media.FontFamily;
using HorizontalAlignment = System.Windows.HorizontalAlignment;
using Orientation = System.Windows.Controls.Orientation;
using TextBox = System.Windows.Controls.TextBox;

namespace ActiveWallpaperAppForLivestreams;

internal sealed class QuietHoursDialog : Window
{
    private readonly CheckBox _enabled;
    private readonly TextBox _start;
    private readonly TextBox _end;
    private readonly TextBlock _error;

    internal bool EnabledHours { get; private set; }

    internal int StartMinutes { get; private set; }

    internal int EndMinutes { get; private set; }

    internal QuietHoursDialog(bool enabled, int startMinutes, int endMinutes)
    {
        Title = "Quiet hours";
        Width = 440;
        SizeToContent = SizeToContent.Height;
        WindowStartupLocation = WindowStartupLocation.CenterScreen;
        ResizeMode = ResizeMode.NoResize;
        ShowInTaskbar = false;
        FontFamily = new FontFamily("Segoe UI");
        HighContrastWindow.Apply(this);
        HighContrastWindow.Watch(this);

        _enabled = new CheckBox
        {
            Content = "Pause the wallpaper during these hours",
            IsChecked = enabled,
            Margin = new Thickness(0, 0, 0, 8)
        };
        System.Windows.Automation.AutomationProperties.SetName(_enabled, "Pause the wallpaper during these hours");
        _start = new TextBox { Text = QuietHours.Format(startMinutes), Width = 72 };
        _end = new TextBox { Text = QuietHours.Format(endMinutes), Width = 72 };
        System.Windows.Automation.AutomationProperties.SetName(_start, "Quiet hours start");
        System.Windows.Automation.AutomationProperties.SetName(_end, "Quiet hours end");
        _error = new TextBlock
        {
            TextWrapping = TextWrapping.Wrap,
            Margin = new Thickness(0, 8, 0, 0)
        };

        var fromLabel = new TextBlock
        {
            Text = "From",
            VerticalAlignment = VerticalAlignment.Center,
            Margin = new Thickness(0, 0, 8, 0)
        };
        var toLabel = new TextBlock
        {
            Text = "to",
            VerticalAlignment = VerticalAlignment.Center,
            Margin = new Thickness(8, 0, 8, 0)
        };
        System.Windows.Automation.AutomationProperties.SetLabeledBy(_start, fromLabel);
        System.Windows.Automation.AutomationProperties.SetLabeledBy(_end, toLabel);
        var times = new StackPanel { Orientation = Orientation.Horizontal };
        times.Children.Add(fromLabel);
        times.Children.Add(_start);
        times.Children.Add(toLabel);
        times.Children.Add(_end);
        times.Children.Add(new TextBlock
        {
            Text = "local time",
            VerticalAlignment = VerticalAlignment.Center,
            Margin = new Thickness(8, 0, 0, 0)
        });

        var ok = new Button
        {
            Content = "OK",
            Width = 80,
            IsDefault = true,
            Margin = new Thickness(0, 0, 8, 0)
        };
        var cancel = new Button { Content = "Cancel", Width = 80, IsCancel = true };
        ok.Click += (_, _) => Accept();
        var buttons = new StackPanel
        {
            Orientation = Orientation.Horizontal,
            HorizontalAlignment = HorizontalAlignment.Right,
            Margin = new Thickness(0, 16, 0, 0)
        };
        buttons.Children.Add(ok);
        buttons.Children.Add(cancel);

        var root = new StackPanel { Margin = new Thickness(16) };
        root.Children.Add(new TextBlock
        {
            Text = "Use 24-hour times, such as 22:00 and 07:00. A window that passes midnight is quiet overnight. The same start and end do not pause anything.",
            TextWrapping = TextWrapping.Wrap,
            Margin = new Thickness(0, 0, 0, 12)
        });
        root.Children.Add(_enabled);
        root.Children.Add(times);
        root.Children.Add(_error);
        root.Children.Add(buttons);
        Content = root;
        HighContrastWindow.Apply(this);
    }

    private void Accept()
    {
        if (!QuietHours.TryParse(_start.Text, out var start) || !QuietHours.TryParse(_end.Text, out var end))
        {
            _error.Text = "Enter times as HH:MM, from 00:00 through 23:59.";
            return;
        }

        EnabledHours = _enabled.IsChecked == true;
        StartMinutes = start;
        EndMinutes = end;
        DialogResult = true;
    }
}
