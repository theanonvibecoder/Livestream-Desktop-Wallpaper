using System.Runtime.InteropServices;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Interop;
using System.Windows.Media;
using System.Windows.Media.Animation;
using System.Windows.Threading;
using ActiveWallpaperAppForLivestreams.Services;
using ArrowPath = System.Windows.Shapes.Path;
using Button = System.Windows.Controls.Button;
using FontFamily = System.Windows.Media.FontFamily;

namespace ActiveWallpaperAppForLivestreams;

/// <summary>
/// Small corner window. It does not take focus, does not cover the desktop, and closes itself.
/// </summary>
internal sealed class TrayPointerWindow : Window
{
    private const int GwlExStyle = -20;
    private const int WsExNoActivate = 0x08000000;
    private const int WsExToolWindow = 0x00000080;

    private readonly ArrowPath _arrow;
    private readonly Grid _words;
    private readonly Grid _row;
    private readonly Border _frame;
    private readonly DispatcherTimer _timer;
    private TrayPointerCue.TaskbarEdge _edge = TrayPointerCue.TaskbarEdge.Bottom;
    private bool _closed;

    internal const string StartupTitle = "Running in the system tray";

    /// <summary>Failed-pick cue only. It opens the Live now folder and does not select a stream.</summary>
    internal const string OpenLiveNowCaption = "Open Live now";

    /// <summary>Startup cue copy when no title or detail is passed.</summary>
    internal static (string Title, string Detail) CueCopy(string? title, string? detail) =>
        (
            string.IsNullOrWhiteSpace(title) ? StartupTitle : title.Trim(),
            string.IsNullOrWhiteSpace(detail) ? AppVersion.ProductName : detail.Trim());

    private TrayPointerWindow(string titleText, string detailText, string? actionLabel, Action? action)
    {
        Width = TrayPointerCue.WidthDip;
        Height = TrayPointerCue.HeightDip;
        WindowStyle = WindowStyle.None;
        ResizeMode = ResizeMode.NoResize;
        ShowInTaskbar = false;
        ShowActivated = false;
        Topmost = true;
        WindowStartupLocation = WindowStartupLocation.Manual;
        UseLayoutRounding = true;
        SnapsToDevicePixels = true;
        Title = AppVersion.ProductName;
        FontFamily = new FontFamily("Segoe UI");

        var palette = TrayPointerCue.ChoosePalette(
            SystemParameters.HighContrast,
            TrayPointerCue.ReadAppsUseLightTheme(),
            SystemParameters.ClientAreaAnimation);
        Background = new SolidColorBrush(palette.Background);
        Foreground = new SolidColorBrush(palette.Foreground);

        var accent = new SolidColorBrush(palette.Accent);
        accent.Freeze();
        _arrow = new ArrowPath
        {
            Data = TrayPointerCue.CreateSoutheastArrow(),
            Stroke = accent,
            StrokeThickness = TrayPointerCue.ArrowStrokeDip,
            StrokeStartLineCap = PenLineCap.Round,
            StrokeEndLineCap = PenLineCap.Round,
            StrokeLineJoin = PenLineJoin.Round,
            Stretch = Stretch.None,
            SnapsToDevicePixels = true,
            UseLayoutRounding = true,
            IsHitTestVisible = false,
            Width = TrayPointerCue.ArrowSizeDip,
            Height = TrayPointerCue.ArrowSizeDip,
            RenderTransformOrigin = new System.Windows.Point(0.5, 0.5)
        };

        var title = new TextBlock
        {
            Text = titleText,
            FontWeight = FontWeights.SemiBold,
            TextWrapping = TextWrapping.Wrap
        };
        var detail = new TextBlock
        {
            Text = detailText,
            Margin = new Thickness(0, 2, 0, 0),
            TextWrapping = TextWrapping.Wrap
        };
        var dismiss = new Button
        {
            Content = "Close",
            Margin = new Thickness(8, 0, 0, 0),
            HorizontalAlignment = System.Windows.HorizontalAlignment.Right,
            VerticalAlignment = System.Windows.VerticalAlignment.Center,
            HorizontalContentAlignment = System.Windows.HorizontalAlignment.Right,
            Padding = new Thickness(6, 0, 6, 0),
            MinWidth = 0,
            MinHeight = 0,
            IsTabStop = true
        };
        System.Windows.Automation.AutomationProperties.SetName(dismiss, "Close tray hint");
        dismiss.Click += (_, _) => Dismiss();

        var text = new StackPanel { VerticalAlignment = System.Windows.VerticalAlignment.Center };
        text.Children.Add(title);
        text.Children.Add(detail);
        if (!string.IsNullOrWhiteSpace(actionLabel) && action is not null)
        {
            var open = new Button
            {
                Content = actionLabel,
                HorizontalAlignment = System.Windows.HorizontalAlignment.Left,
                Margin = new Thickness(0, 8, 0, 0),
                Padding = new Thickness(8, 2, 8, 2)
            };
            System.Windows.Automation.AutomationProperties.SetName(open, actionLabel);
            open.Click += (_, _) =>
            {
                try
                {
                    action();
                }
                catch (Exception ex)
                {
                    AppLog.Warn($"Tray cue action failed: {ex.Message}");
                }

                Dismiss();
            };
            text.Children.Add(open);
        }
        _words = new Grid { VerticalAlignment = System.Windows.VerticalAlignment.Center };
        _words.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
        _words.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
        Grid.SetColumn(text, 0);
        Grid.SetColumn(dismiss, 1);
        _words.Children.Add(text);
        _words.Children.Add(dismiss);

        _row = new Grid();
        _row.Children.Add(_words);
        _row.Children.Add(_arrow);

        _frame = new Border
        {
            BorderBrush = accent,
            BorderThickness = new Thickness(2),
            Child = _row,
            UseLayoutRounding = true,
            SnapsToDevicePixels = true
        };
        ApplyArrow(TrayPointerCue.TaskbarEdge.Bottom);
        Content = _frame;
        System.Windows.Automation.AutomationProperties.SetName(this, titleText + ". " + detailText);

        PreviewMouseLeftButtonDown += (_, e) =>
        {
            if (IsInsideButton(e.OriginalSource))
            {
                return;
            }

            Dismiss();
        };
        KeyDown += (_, e) =>
        {
            if (e.Key == Key.Escape)
            {
                Dismiss();
            }
        };

        _timer = new DispatcherTimer { Interval = TrayPointerCue.Duration };
        _timer.Tick += (_, _) => Dismiss();
        Loaded += (_, _) =>
        {
            _timer.Start();
            if (palette.Animate)
            {
                StartNudge();
            }
        };
    }

    /// <summary>Height of the text row plus Close, instead of a stacked button row.</summary>
    private double FitHeight()
    {
        _frame.Measure(new System.Windows.Size(Width, double.PositiveInfinity));
        var measured = Math.Ceiling(_frame.DesiredSize.Height);
        return measured > 1 ? measured : TrayPointerCue.HeightDip;
    }

    internal static TrayPointerWindow? TryShow(
        string? title = null,
        string? detail = null,
        string? actionLabel = null,
        Action? action = null)
    {
        try
        {
            var screen = System.Windows.Forms.Screen.PrimaryScreen;
            if (screen is null)
            {
                return null;
            }

            var copy = CueCopy(title, detail);
            var window = new TrayPointerWindow(copy.Title, copy.Detail, actionLabel, action);
            window.Height = window.FitHeight();
            var scale = PrimaryDpiScale();
            var anchor = TrayPointerCue.Place(
                TrayPointerCue.ToDips(screen.Bounds, scale),
                TrayPointerCue.ToDips(screen.WorkingArea, scale),
                window.Width,
                window.Height,
                TrayPointerCue.MarginDip);
            window.Left = anchor.Left;
            window.Top = anchor.Top;
            window.ApplyArrow(anchor.Edge);
            window.Show();
            return window;
        }
        catch (Exception ex)
        {
            AppLog.Warn($"Tray pointer could not be shown: {ex.Message}");
            return null;
        }
    }

    private void ApplyArrow(TrayPointerCue.TaskbarEdge edge)
    {
        _edge = edge;
        var hint = TrayPointerCue.ArrowFor(edge);
        _arrow.LayoutTransform = new RotateTransform(hint.AngleDegrees);
        _arrow.RenderTransform = new TranslateTransform();
        var inset = TrayPointerCue.ArrowCornerInsetDip;
        var clear = TrayPointerCue.ArrowSizeDip - 4;
        if (hint.OnRight)
        {
            _arrow.HorizontalAlignment = System.Windows.HorizontalAlignment.Right;
            _words.Margin = new Thickness(0, 0, clear, 0);
            _frame.Padding = hint.AlongBottom
                ? new Thickness(10, 4, inset, inset)
                : new Thickness(10, inset, inset, 4);
        }
        else
        {
            _arrow.HorizontalAlignment = System.Windows.HorizontalAlignment.Left;
            _words.Margin = new Thickness(clear, 0, 0, 0);
            _frame.Padding = new Thickness(inset, 4, 10, inset);
        }

        _arrow.VerticalAlignment = hint.AlongBottom
            ? System.Windows.VerticalAlignment.Bottom
            : System.Windows.VerticalAlignment.Top;
    }

    private void StartNudge()
    {
        if (_arrow.RenderTransform is not TranslateTransform transform)
        {
            return;
        }

        var hint = TrayPointerCue.ArrowFor(_edge);
        Nudge(transform, TranslateTransform.XProperty, hint.NudgeX);
        Nudge(transform, TranslateTransform.YProperty, hint.NudgeY);
    }

    private static void Nudge(TranslateTransform transform, DependencyProperty property, double distance)
    {
        transform.BeginAnimation(property, new DoubleAnimation(0, distance, TimeSpan.FromMilliseconds(450))
        {
            AutoReverse = true,
            RepeatBehavior = RepeatBehavior.Forever,
            EasingFunction = new QuadraticEase { EasingMode = EasingMode.EaseInOut }
        });
    }

    private static bool IsInsideButton(object? source)
    {
        var current = source as DependencyObject;
        while (current is not null)
        {
            if (current is Button)
            {
                return true;
            }

            current = VisualTreeHelper.GetParent(current);
        }

        return false;
    }

    private void Dismiss()
    {
        if (_closed)
        {
            return;
        }

        _closed = true;
        _timer.Stop();
        try
        {
            Close();
        }
        catch (Exception ex)
        {
            AppLog.Warn($"Tray pointer close: {ex.Message}");
        }
    }

    protected override void OnSourceInitialized(EventArgs e)
    {
        base.OnSourceInitialized(e);
        try
        {
            var hwnd = new WindowInteropHelper(this).Handle;
            var style = GetWindowLong(hwnd, GwlExStyle);
            SetWindowLong(hwnd, GwlExStyle, style | WsExNoActivate | WsExToolWindow);
        }
        catch (Exception ex)
        {
            AppLog.Warn($"Tray pointer style: {ex.Message}");
        }
    }

    private static double PrimaryDpiScale()
    {
        try
        {
            using var graphics = System.Drawing.Graphics.FromHwnd(IntPtr.Zero);
            return graphics.DpiX > 0 ? graphics.DpiX / 96.0 : 1;
        }
        catch
        {
            return 1;
        }
    }

    [DllImport("user32.dll", EntryPoint = "GetWindowLong", SetLastError = true)]
    private static extern int GetWindowLong(IntPtr hWnd, int nIndex);

    [DllImport("user32.dll", EntryPoint = "SetWindowLong", SetLastError = true)]
    private static extern int SetWindowLong(IntPtr hWnd, int nIndex, int dwNewLong);
}
