using System.Diagnostics;
using System.Windows;
using ActiveWallpaperAppForLivestreams.Services;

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
        PrivacyPolicyText.Text = PrivacyPolicyFile.ReadForAbout(AppContext.BaseDirectory);
        PrivacyPolicyButton.IsEnabled = PrivacyPolicyFile.FindLocalPath(AppContext.BaseDirectory) is not null;
    }

    private void OpenPrivacyPolicy_Click(object sender, RoutedEventArgs e)
    {
        var path = PrivacyPolicyFile.FindLocalPath(AppContext.BaseDirectory);
        if (!PrivacyPolicyFile.IsLocalPolicyPath(path))
        {
            PrivacyPolicyText.Text = "The privacy policy file is not next to this app.";
            return;
        }

        try
        {
            Process.Start(new ProcessStartInfo(path!) { UseShellExecute = true });
        }
        catch (Exception ex)
        {
            PrivacyPolicyText.Text = "The privacy policy file could not be opened. " + ex.Message;
        }
    }

    private void Close_Click(object sender, RoutedEventArgs e)
    {
        DialogResult = true;
        Close();
    }
}
