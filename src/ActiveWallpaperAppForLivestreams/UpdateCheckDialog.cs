using System.Windows;
using System.Windows.Controls;
using ActiveWallpaperAppForLivestreams.Services;
using Button = System.Windows.Controls.Button;
using FontFamily = System.Windows.Media.FontFamily;
using HorizontalAlignment = System.Windows.HorizontalAlignment;

namespace ActiveWallpaperAppForLivestreams;

/// <summary>Shown only from the tray item. The constructor does not contact a server.</summary>
internal sealed class UpdateCheckDialog : Window
{
    internal UpdateCheckDialog()
    {
        Title = "Check for updates";
        Width = 460;
        SizeToContent = SizeToContent.Height;
        WindowStartupLocation = WindowStartupLocation.CenterScreen;
        ResizeMode = ResizeMode.NoResize;
        ShowInTaskbar = false;
        FontFamily = new FontFamily("Segoe UI");

        var close = new Button
        {
            Content = "Close",
            Width = 80,
            IsCancel = true,
            IsDefault = true,
            HorizontalAlignment = HorizontalAlignment.Right,
            Margin = new Thickness(0, 16, 0, 0)
        };
        close.Click += (_, _) => Close();

        var root = new StackPanel { Margin = new Thickness(16) };
        root.Children.Add(new TextBlock
        {
            Text = UpdateCheck.Message(AppVersion.Display),
            TextWrapping = TextWrapping.Wrap
        });
        if (UpdateCheck.OffersStorePage)
        {
            var store = new Button
            {
                Content = "Open Microsoft Store updates",
                HorizontalAlignment = HorizontalAlignment.Left,
                Margin = new Thickness(0, 16, 0, 0)
            };
            store.Click += (_, _) => UpdateCheck.TryOpenStoreUpdates(out _);
            root.Children.Add(store);
        }

        root.Children.Add(close);
        Content = root;
    }
}
