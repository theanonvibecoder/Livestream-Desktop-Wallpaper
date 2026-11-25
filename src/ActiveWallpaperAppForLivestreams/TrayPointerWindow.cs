using System.Runtime.InteropServices;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Interop;
using System.Windows.Media;
using System.Windows.Media.Animation;
using System.Windows.Threading;
using ActiveWallpaperAppForLivestreams.Services;
using Button = System.Windows.Controls.Button;
using FontFamily = System.Windows.Media.FontFamily;
using Grid = System.Windows.Controls.Grid;

namespace ActiveWallpaperAppForLivestreams;

/// <summary>
/// Small corner window. It does not take focus, does not cover the desktop, and closes itself.
/// </summary>
internal sealed class TrayPointerWindow : Window
{
    private const int GwlExStyle = -20;
    private const int WsExNoActivate = 0x08000000;
    private const int WsExToolWindow = 0x00000080;

    private readonly TextBlock _arrow;
    private readonly StackPanel _words;
    private readonly Grid _row;
    private readonly DispatcherTimer _timer;
    private TrayPointerCue.TaskbarEdge _edge = TrayPointerCue.TaskbarEdge.Bottom;
    private bool _closed;

    private TrayPointerWindow()
    {
        Width = TrayPointerCue.WidthDip;
        Height = TrayPointerCue.HeightDip;
        WindowStyle = WindowStyle.None;
        ResizeMode = ResizeMode.NoResize;
        ShowInTaskbar = false;
        ShowActivated = false;
        Topmost = true;
        WindowStartupLocation = WindowStartupLocation.Manual;
        Title = AppVersion.ProductName;
        FontFamily = new FontFamily("Segoe UI");

        var palette = TrayPointerCue.ChoosePalette(
            SystemParameters.HighContrast,
            TrayPointerCue.ReadAppsUseLightTheme(),
            SystemParameters.ClientAreaAnimation);
        Background = new SolidColorBrush(palette.Background);
        Foreground = new SolidColorBrush(palette.Foreground);

        _arrow = new TextBlock
        {
            FontSize = 28,
            Foreground = new SolidColorBrush(palette.Accent),
            VerticalAlignment = System.Windows.VerticalAlignment.Center,
            RenderTransformOrigin = new System.Windows.Point(0.5, 0.5)
        };

        var title = new TextBlock
        {
            Text = "Running in the system tray",
            FontWeight = FontWeights.SemiBold,
            TextWrapping = TextWrapping.Wrap
        };
        var detail = new TextBlock
        {
            Text = AppVersion.ProductName,
            Margin = new Thickness(0, 2, 0, 0),
            TextWrapping = TextWrapping.Wrap
        };
        var dismiss = new Button
        {
            Content = "Close",
            Margin = new Thickness(0, 8, 0, 0),
            HorizontalAlignment = System.Windows.HorizontalAlignment.Left,
            Padding = new Thickness(10, 2, 10, 2),
            IsTabStop = true
        };
        System.Windows.Automation.AutomationProperties.SetName(dismiss, "Close tray hint");
        dismiss.Click += (_, _) => Dismiss();

        _words = new StackPanel { VerticalAlignment = System.Windows.VerticalAlignment.Center };
        _words.Children.Add(title);
        _words.Children.Add(detail);
        _words.Children.Add(dismiss);

        _row = new Grid();
        _row.ColumnDefinitions.Add(new System.Windows.Controls.ColumnDefinition());
        _row.ColumnDefinitions.Add(new System.Windows.Controls.ColumnDefinition());
        _row.Children.Add(_words);
        _row.Children.Add(_arrow);
        ApplyArrow(TrayPointerCue.TaskbarEdge.Bottom);

        Content = new Border
        {
            BorderBrush = new SolidColorBrush(palette.Accent),
            BorderThickness = new Thickness(2),
            Padding = new Thickness(12, 8, 12, 8),
            Child = _row
        };
        System.Windows.Automation.AutomationProperties.SetName(
            this,
            AppVersion.ProductName + " is running in the system tray.");

        PreviewMouseLeftButtonDown += (_, _) => Dismiss();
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

    internal static TrayPointerWindow? TryShow()
    {
        try
        {
            var screen = System.Windows.Forms.Screen.PrimaryScreen;
            if (screen is null)
            {
                return null;
            }

            var window = new TrayPointerWindow();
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
        _arrow.Text = hint.Glyph;
        _arrow.LayoutTransform = new RotateTransform(hint.AngleDegrees);
        _arrow.RenderTransform = new TranslateTransform();
        if (hint.OnRight)
        {
            _row.ColumnDefinitions[0].Width = new GridLength(1, GridUnitType.Star);
            _row.ColumnDefinitions[1].Width = GridLength.Auto;
            Grid.SetColumn(_words, 0);
            Grid.SetColumn(_arrow, 1);
            _arrow.Margin = new Thickness(12, 0, 0, 0);
            _arrow.HorizontalAlignment = System.Windows.HorizontalAlignment.Right;
        }
        else
        {
            _row.ColumnDefinitions[0].Width = GridLength.Auto;
            _row.ColumnDefinitions[1].Width = new GridLength(1, GridUnitType.Star);
            Grid.SetColumn(_arrow, 0);
            Grid.SetColumn(_words, 1);
            _arrow.Margin = new Thickness(0, 0, 12, 0);
            _arrow.HorizontalAlignment = System.Windows.HorizontalAlignment.Left;
        }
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
