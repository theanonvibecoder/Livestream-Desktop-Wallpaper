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
        SummaryText.Text = AppVersion.Summary;
        PriceText.Text = AppVersion.PriceLine;
        LicenseText.Text = AppVersion.LicenseLine;
        PrivacyText.Text = AppVersion.PrivacyLine;
    }

    private void Close_Click(object sender, RoutedEventArgs e)
    {
        DialogResult = true;
        Close();
    }
}
