using System.Windows;
using System.Windows.Automation;
using System.Windows.Automation.Peers;
using System.Windows.Controls;
using ActiveWallpaperAppForLivestreams.Services;
using Button = System.Windows.Controls.Button;
using FontFamily = System.Windows.Media.FontFamily;
using HorizontalAlignment = System.Windows.HorizontalAlignment;

namespace ActiveWallpaperAppForLivestreams;

/// <summary>Shown only from the tray item. Opening it does not contact a server.</summary>
internal sealed class UpdateCheckDialog : Window
{
    private readonly TextBlock _result;

    internal UpdateCheckDialog()
    {
        Title = UpdateCheck.WindowTitle;
        Width = 420;
        SizeToContent = SizeToContent.Height;
        WindowStartupLocation = WindowStartupLocation.CenterScreen;
        ResizeMode = ResizeMode.NoResize;
        ShowInTaskbar = false;
        FontFamily = new FontFamily("Segoe UI");
        HighContrastWindow.Apply(this);
        HighContrastWindow.Watch(this);

        _result = new TextBlock
        {
            TextWrapping = TextWrapping.Wrap,
            Margin = new Thickness(0, 12, 0, 0)
        };
        AutomationProperties.SetName(_result, "Update check result");
        AutomationProperties.SetLiveSetting(_result, AutomationLiveSetting.Polite);

        var check = new Button
        {
            Content = UpdateCheck.CheckButtonCaption,
            HorizontalAlignment = HorizontalAlignment.Left,
            IsDefault = true,
            Margin = new Thickness(0, 16, 0, 0),
            Padding = new Thickness(10, 4, 10, 4)
        };
        AutomationProperties.SetName(check, UpdateCheck.CheckButtonCaption);
        check.Click += (_, _) => RunCheck();

        var close = new Button
        {
            Content = "Close",
            Width = 80,
            IsCancel = true,
            HorizontalAlignment = HorizontalAlignment.Right,
            Margin = new Thickness(0, 16, 0, 0)
        };
        AutomationProperties.SetName(close, "Close");
        close.Click += (_, _) => Close();

        var root = new StackPanel { Margin = new Thickness(16) };
        root.Children.Add(new TextBlock
        {
            Text = UpdateCheck.VersionLine(AppVersion.Display),
            TextWrapping = TextWrapping.Wrap
        });
        root.Children.Add(_result);
        root.Children.Add(check);
        root.Children.Add(close);
        Content = root;
        HighContrastWindow.Apply(this);
    }

    private void RunCheck()
    {
        if (UpdateCheck.OffersStorePage && !UpdateCheck.TryOpenStoreUpdates(out _))
        {
            _result.Text = "The Store updates page did not open.";
            AnnounceCheckResult();
            return;
        }

        _result.Text = UpdateCheck.CheckResult();
        AnnounceCheckResult();
    }

    private void AnnounceCheckResult()
    {
        AutomationProperties.SetName(_result, _result.Text);
        var peer = UIElementAutomationPeer.FromElement(_result)
            ?? UIElementAutomationPeer.CreatePeerForElement(_result);
        peer?.RaiseAutomationEvent(AutomationEvents.LiveRegionChanged);
    }
}
