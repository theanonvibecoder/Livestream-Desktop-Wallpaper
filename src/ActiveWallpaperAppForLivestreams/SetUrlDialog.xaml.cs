using System.Windows;
using ActiveWallpaperAppForLivestreams.Services;

namespace ActiveWallpaperAppForLivestreams;

public partial class SetUrlDialog : Window
{
    public string? ConfirmedUrl { get; private set; }

    public SetUrlDialog(string? initialUrl = null)
    {
        InitializeComponent();
        UrlBox.Text = initialUrl ?? string.Empty;
        UrlBox.SelectAll();
        UrlBox.Focus();
    }

    private void Ok_Click(object sender, RoutedEventArgs e)
    {
        if (!YouTubeUrlHelper.TryCreateEmbedUrl(UrlBox.Text, muted: true, out _, out var error))
        {
            ErrorText.Text = error;
            return;
        }

        ConfirmedUrl = UrlBox.Text.Trim();
        DialogResult = true;
        Close();
    }

    private void Cancel_Click(object sender, RoutedEventArgs e)
    {
        DialogResult = false;
        Close();
    }
}
