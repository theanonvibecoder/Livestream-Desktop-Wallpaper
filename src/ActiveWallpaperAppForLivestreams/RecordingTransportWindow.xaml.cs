using System.Windows;
using System.Windows.Controls.Primitives;
using ActiveWallpaperAppForLivestreams.Services;

namespace ActiveWallpaperAppForLivestreams;

public partial class RecordingTransportWindow : Window
{
    private bool _closed;
    private bool _placedNearTray;
    private bool _dragging;
    private bool _applying;
    private bool _canSeek;
    private double _current;
    private double? _duration;

    internal event EventHandler? PauseRequested;

    internal event EventHandler? PreviousRequested;

    internal event EventHandler? NextRequested;

    internal event EventHandler<double>? SeekRequested;

    internal RecordingTransportWindow()
    {
        InitializeComponent();
        Title = RecordingTransport.WindowTitle;
        System.Windows.Automation.AutomationProperties.SetName(this, RecordingTransport.WindowTitle);
        PreviousButton.Click += (_, _) => PreviousRequested?.Invoke(this, EventArgs.Empty);
        NextButton.Click += (_, _) => NextRequested?.Invoke(this, EventArgs.Empty);
        PauseButton.Click += (_, _) => PauseRequested?.Invoke(this, EventArgs.Empty);
        RestartButton.Click += (_, _) => RequestSeek(0);
        BackShortButton.Click += (_, _) => RequestSeek(RecordingTransport.JumpBy(_current, -RecordingTransport.ShortJumpSeconds, _duration));
        ForwardShortButton.Click += (_, _) => RequestSeek(RecordingTransport.JumpBy(_current, RecordingTransport.ShortJumpSeconds, _duration));
        BackLongButton.Click += (_, _) => RequestSeek(RecordingTransport.JumpBy(_current, -RecordingTransport.LongJumpSeconds, _duration));
        ForwardLongButton.Click += (_, _) => RequestSeek(RecordingTransport.JumpBy(_current, RecordingTransport.LongJumpSeconds, _duration));
        PositionSlider.ValueChanged += OnSliderValueChanged;
        PositionSlider.AddHandler(Thumb.DragStartedEvent, new DragStartedEventHandler((_, _) => _dragging = true));
        PositionSlider.AddHandler(Thumb.DragCompletedEvent, new DragCompletedEventHandler(OnDragCompleted));
        Loaded += (_, _) => PlaceNearSystemTray();
        ContentRendered += (_, _) =>
        {
            _placedNearTray = false;
            PlaceNearSystemTray();
        };
        Apply(RecordingTransport.Create(null, paused: false, available: false, default));
    }

    /// <summary>
    /// Opens flush with the bottom-right of the usable desktop, beside the system tray.
    /// </summary>
    internal void PlaceNearSystemTray()
    {
        if (_closed || _placedNearTray)
        {
            return;
        }

        UpdateLayout();
        var width = ActualWidth > 0 ? ActualWidth : Width;
        var height = ActualHeight;
        if (width <= 0 || height <= 0)
        {
            return;
        }

        var area = SystemParameters.WorkArea;
        var corner = RecordingTransport.BottomRight(area.Left, area.Top, area.Right, area.Bottom, width, height);
        Left = corner.Left;
        Top = corner.Top;
        _placedNearTray = true;
    }

    internal void Apply(RecordingTransport.TransportView view)
    {
        if (_closed)
        {
            return;
        }

        Title = view.CanPause
            ? RecordingTransport.WindowTitle + " — " + view.Heading
            : RecordingTransport.WindowTitle;
        TitleText.Text = view.CanPause ? view.Heading : string.Empty;
        PreviousButton.IsEnabled = view.CanPause;
        NextButton.IsEnabled = view.CanPause;
        ToolTip = view.Hint;
        PauseButton.Content = view.PauseLabel;
        PauseButton.IsEnabled = view.CanPause;
        RestartButton.IsEnabled = view.CanSeek;
        BackShortButton.IsEnabled = view.CanSeek;
        ForwardShortButton.IsEnabled = view.CanSeek;
        BackLongButton.IsEnabled = view.CanSeek;
        ForwardLongButton.IsEnabled = view.CanSeek;
        PositionSlider.IsEnabled = view.CanSeek;
        _canSeek = view.CanSeek;
        _duration = view.CanSeek ? view.SliderMaximum : null;
        if (_dragging)
        {
            return;
        }

        _current = view.SliderValue;
        _applying = true;
        var maximum = view.SliderMaximum <= 0 ? 1 : view.SliderMaximum;
        PositionSlider.Maximum = maximum;
        PositionSlider.Value = Math.Clamp(view.SliderValue, 0, maximum);
        TimeReadout.Text = view.Readout;
        _applying = false;
    }

    protected override void OnClosed(EventArgs e)
    {
        _closed = true;
        base.OnClosed(e);
    }

    private void OnSliderValueChanged(object sender, RoutedPropertyChangedEventArgs<double> e)
    {
        if (_applying)
        {
            return;
        }

        if (_dragging)
        {
            TimeReadout.Text = RecordingTransport.FormatReadout(PositionSlider.Value, _duration);
            return;
        }

        if (_canSeek)
        {
            RequestSeek(PositionSlider.Value);
        }
    }

    private void OnDragCompleted(object sender, DragCompletedEventArgs e)
    {
        _dragging = false;
        if (!_canSeek)
        {
            return;
        }

        _current = PositionSlider.Value;
        TimeReadout.Text = RecordingTransport.FormatReadout(_current, _duration);
        RequestSeek(_current);
    }

    private void RequestSeek(double seconds)
    {
        if (_closed || !_canSeek)
        {
            return;
        }

        SeekRequested?.Invoke(this, seconds);
    }
}
