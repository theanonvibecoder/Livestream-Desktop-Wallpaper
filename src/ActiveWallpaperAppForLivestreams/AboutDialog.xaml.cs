using System.Windows;

namespace ActiveWallpaperAppForLivestreams;

public partial class AboutDialog : Window
{
    public AboutDialog()
    {
        InitializeComponent();
        Title = AppVersion.AboutTitle;
        System.Windows.Automation.AutomationProperties.SetName(this, AppVersion.AboutTitle);
        NameText.Text = AppVersion.ProductName;
        VersionText.Text = AppVersion.Display;
        PriceText.Text = AppVersion.PriceLine;
        LicenseText.Text = AppVersion.LicenseLine;
        BrowserDataText.Text = AppVersion.BrowserDataLine;
        DonationSafetyText.Text = AppVersion.DonationSafetyLine;
        UninstallText.Text = AppVersion.UninstallKeepsSettingsLine;
    }

    private void Close_Click(object sender, RoutedEventArgs e)
    {
        DialogResult = true;
        Close();
    }
}
