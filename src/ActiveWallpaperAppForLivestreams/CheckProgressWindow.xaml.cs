using System.Windows;
using ActiveWallpaperAppForLivestreams.Services;

namespace ActiveWallpaperAppForLivestreams;

public partial class CheckProgressWindow : Window
{
    private readonly CheckProgressLog _log;
    private bool _closed;
    private bool _placeholder;
    private bool _placedInWorkArea;
    private int _visibleLines;

    internal readonly record struct WorkAreaPlacement(double Left, double Top, double Width, double Height);

    internal CheckProgressWindow(CheckProgressLog log)
    {
        _log = log;
        InitializeComponent();
        LogBox.FontFamily = CheckLogFont.Create();
        PlaceOnPrimaryWorkArea();
        Title = CheckProgressLog.WindowTitle;
        System.Windows.Automation.AutomationProperties.SetName(this, CheckProgressLog.WindowTitle);
        FrequencyText.Text = CatalogAvailability.FormatCheckFrequency();
        SweepText.Text = _log.SweepSummary;
        _log.SubscribeSweepSummary(OnSweepSummary);

        var lines = _log.Subscribe(OnLineAdded);
        if (lines.Length == 0)
        {
            _placeholder = true;
            LogBox.Text = CheckProgressLog.WaitingMessage + Environment.NewLine;
        }
        else
        {
            LogBox.Text = string.Join(Environment.NewLine, lines) + Environment.NewLine;
            _visibleLines = lines.Length;
            ScrollToEnd();
        }
    }

    /// <summary>The stored log already drops lines past <see cref="CheckProgressLog.MaxLines"/>. The window has to follow that cap.</summary>
    internal static bool ShouldRebuildVisibleLog(int visibleLines) =>
        visibleLines >= CheckProgressLog.MaxLines;

    /// <summary>
    /// Pixel height of <see cref="System.Windows.Forms.Screen.PrimaryScreen"/>'s working area
    /// divided by the WPF primary work-area height. That ratio turns working-area pixels into DIPs.
    /// </summary>
    internal static double WorkAreaDpiScale(int pixelHeight, double dipHeight) =>
        pixelHeight > 0 && dipHeight > 0 && double.IsFinite(dipHeight) ? pixelHeight / dipHeight : 1;

    /// <summary>The checks log opens at half the screen width.</summary>
    internal const double OpenWidthFraction = 0.5;

    /// <summary>Half of <paramref name="screenWidth"/>, or 0 when that width is unusable.</summary>
    internal static double OpenWidth(double screenWidth) =>
        double.IsFinite(screenWidth) && screenWidth > 0 ? screenWidth * OpenWidthFraction : 0;

    /// <summary>
    /// The window is as tall as the primary work area and stays inside it.
    /// Width stays as requested unless that would run past the area.
    /// </summary>
    internal static WorkAreaPlacement FitToWorkArea(
        double areaLeft,
        double areaTop,
        double areaWidth,
        double areaHeight,
        double windowWidth,
        double minWidth)
    {
        if (!double.IsFinite(areaLeft))
        {
            areaLeft = 0;
        }

        if (!double.IsFinite(areaTop))
        {
            areaTop = 0;
        }

        if (!double.IsFinite(areaWidth) || areaWidth < 0)
        {
            areaWidth = 0;
        }

        if (!double.IsFinite(areaHeight) || areaHeight < 0)
        {
            areaHeight = 0;
        }

        if (!double.IsFinite(windowWidth) || windowWidth < 0)
        {
            windowWidth = 0;
        }

        if (!double.IsFinite(minWidth) || minWidth < 0)
        {
            minWidth = 0;
        }

        var width = windowWidth > 0 ? windowWidth : minWidth;
        if (areaWidth > 0 && width > areaWidth)
        {
            width = areaWidth;
        }

        var left = areaWidth > width ? areaLeft + ((areaWidth - width) / 2) : areaLeft;
        return new WorkAreaPlacement(left, areaTop, width, areaHeight);
    }

    private void PlaceOnPrimaryWorkArea()
    {
        if (_placedInWorkArea)
        {
            return;
        }

        var screen = System.Windows.Forms.Screen.PrimaryScreen
            ?? System.Windows.Forms.Screen.AllScreens.FirstOrDefault();
        if (screen is null)
        {
            return;
        }

        var pixels = screen.WorkingArea;
        if (pixels.Width <= 0 || pixels.Height <= 0)
        {
            return;
        }

        var dips = SystemParameters.WorkArea;
        var scale = WorkAreaDpiScale(pixels.Height, dips.Height);
        var fit = FitToWorkArea(
            pixels.Left / scale,
            pixels.Top / scale,
            pixels.Width / scale,
            pixels.Height / scale,
            OpenWidth(screen.Bounds.Width / scale),
            MinWidth);
        if (fit.Width <= 0 || fit.Height <= 0)
        {
            return;
        }

        if (fit.Height < MinHeight)
        {
            MinHeight = fit.Height;
        }

        if (fit.Width < MinWidth)
        {
            MinWidth = fit.Width;
        }

        WindowStartupLocation = WindowStartupLocation.Manual;
        Left = fit.Left;
        Top = fit.Top;
        Width = fit.Width;
        Height = fit.Height;
        _placedInWorkArea = true;
    }

    protected override void OnClosed(EventArgs e)
    {
        _closed = true;
        _log.Unsubscribe(OnLineAdded);
        _log.UnsubscribeSweepSummary(OnSweepSummary);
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

    private void OnSweepSummary(string summary)
    {
        if (_closed)
        {
            return;
        }

        if (!Dispatcher.CheckAccess())
        {
            Dispatcher.BeginInvoke(new Action(() => ShowSweepSummary(summary)));
            return;
        }

        ShowSweepSummary(summary);
    }

    private void ShowSweepSummary(string summary)
    {
        if (_closed)
        {
            return;
        }

        SweepText.Text = summary;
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
            _visibleLines = 0;
        }

        if (ShouldRebuildVisibleLog(_visibleLines))
        {
            var lines = _log.Snapshot();
            LogBox.Text = lines.Length == 0
                ? string.Empty
                : string.Join(Environment.NewLine, lines) + Environment.NewLine;
            _visibleLines = lines.Length;
        }
        else
        {
            LogBox.AppendText(line + Environment.NewLine);
            _visibleLines++;
        }

        ScrollToEnd();
    }

    private void ScrollToEnd()
    {
        LogBox.CaretIndex = LogBox.Text.Length;
        LogBox.ScrollToEnd();
    }
}
