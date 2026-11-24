using System.Windows;
using ActiveWallpaperAppForLivestreams.Services;

namespace ActiveWallpaperAppForLivestreams;

public partial class CheckProgressWindow : Window
{
    private readonly CheckProgressLog _log;
    private bool _closed;
    private bool _placeholder;

    internal CheckProgressWindow(CheckProgressLog log)
    {
        _log = log;
        InitializeComponent();
        Title = CheckProgressLog.WindowTitle;
        System.Windows.Automation.AutomationProperties.SetName(this, CheckProgressLog.WindowTitle);
        FrequencyText.Text = CatalogAvailability.FormatCheckFrequency();

        var lines = _log.Subscribe(OnLineAdded);
        if (lines.Length == 0)
        {
            _placeholder = true;
            LogBox.Text = "Waiting for the next livestream check." + Environment.NewLine;
        }
        else
        {
            LogBox.Text = string.Join(Environment.NewLine, lines) + Environment.NewLine;
            ScrollToEnd();
        }
    }

    protected override void OnClosed(EventArgs e)
    {
        _closed = true;
        _log.Unsubscribe(OnLineAdded);
        base.OnClosed(e);
    }

    private void OnLineAdded(string line)
    {
        if (_closed)
        {
            return;
        }

        if (!Dispatcher.CheckAccess())
        {
            Dispatcher.BeginInvoke(new Action(() => AppendLine(line)));
            return;
        }

        AppendLine(line);
    }

    private void AppendLine(string line)
    {
        if (_closed)
        {
            return;
        }

        if (_placeholder)
        {
            _placeholder = false;
            LogBox.Clear();
        }

        LogBox.AppendText(line + Environment.NewLine);
        ScrollToEnd();
    }

    private void ScrollToEnd()
    {
        LogBox.CaretIndex = LogBox.Text.Length;
        LogBox.ScrollToEnd();
    }
}
