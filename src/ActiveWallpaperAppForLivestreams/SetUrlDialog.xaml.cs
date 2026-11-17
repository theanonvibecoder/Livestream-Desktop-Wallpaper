using System.Windows;
using System.Windows.Controls;
using ActiveWallpaperAppForLivestreams.Services;

namespace ActiveWallpaperAppForLivestreams;

public partial class SetUrlDialog : Window
{
    public string? ConfirmedUrl { get; private set; }

    public SetUrlDialog(string? initialUrl = null)
    {
        InitializeComponent();
        UrlBox.Text = initialUrl ?? string.Empty;
        Loaded += (_, _) =>
        {
            UrlBox.Focus();
            UrlBox.SelectAll();
        };
    }

    private void UrlBox_TextChanged(object sender, TextChangedEventArgs e)
    {
        ErrorText.Text = string.Empty;
    }

    private void Ok_Click(object sender, RoutedEventArgs e)
    {
        var raw = UrlBox.Text?.Trim() ?? string.Empty;
        if (!YouTubeUrlHelper.TryResolve(raw, muted: true, channelIdHint: null, out var target, out var error))
        {
            ErrorText.Text = ToFriendlyError(error);
            UrlBox.Focus();
            UrlBox.SelectAll();
            return;
        }

        ConfirmedUrl = raw;
        DialogResult = true;
        Close();
    }

    private void Cancel_Click(object sender, RoutedEventArgs e)
    {
        DialogResult = false;
        Close();
    }

    private static string ToFriendlyError(string error) => error switch
    {
        "URL is empty." => "Enter a YouTube URL first.",
        "Not a valid http(s) URL." => "That doesn’t look like a valid web URL.",
        "Unsupported or unsafe URL scheme." => "Only http(s) YouTube links are allowed.",
        _ when error.Contains("Only YouTube", StringComparison.OrdinalIgnoreCase)
            => "Use a YouTube watch, live, embed, shorts, or youtu.be link.",
        _ when error.Contains("Could not find", StringComparison.OrdinalIgnoreCase)
            => "Couldn’t find a video or channel live target in that link.",
        _ => error
    };
}
