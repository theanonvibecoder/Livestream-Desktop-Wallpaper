using System.Runtime.InteropServices;
using System.Windows;
using System.Windows.Interop;

namespace ActiveWallpaperAppForLivestreams.Services;

/// <summary>
/// Attaches a WPF window behind desktop icons using the Progman / WorkerW HWND layering trick.
/// </summary>
public sealed class DesktopWallpaper : IDisposable
{
    private const uint WmSpawnWorker = 0x052C;
    private const uint SmtoNormal = 0x0000;
    private const int GwlExStyle = -20;
    private const int WsExNoActivate = 0x08000000;
    private const int WsExToolWindow = 0x00000080;

    private readonly Window _window;
    private readonly System.Windows.Threading.DispatcherTimer _healthTimer;
    private IntPtr _hwnd = IntPtr.Zero;
    private IntPtr _workerW = IntPtr.Zero;
    private bool _attached;
    private bool _disposed;
    private int _consecutiveFailures;
    private DateTime _nextRetryUtc = DateTime.MinValue;

    public DesktopWallpaper(Window window)
    {
        _window = window ?? throw new ArgumentNullException(nameof(window));
        _healthTimer = new System.Windows.Threading.DispatcherTimer
        {
            // Base interval; EnsureAttached applies backoff before doing real work.
            Interval = TimeSpan.FromSeconds(8)
        };
        _healthTimer.Tick += (_, _) => EnsureAttached("health-check");
    }

    public bool IsAttached
    {
        get
        {
            if (!_attached || _hwnd == IntPtr.Zero || _workerW == IntPtr.Zero)
            {
                return false;
            }

            if (!IsWindow(_hwnd) || !IsWindow(_workerW))
            {
                return false;
            }

            var parent = GetParent(_hwnd);
            return parent == _workerW;
        }
    }

    public bool Attach()
    {
        try
        {
            var helper = new WindowInteropHelper(_window);
            helper.EnsureHandle();
            _hwnd = helper.Handle;
            if (_hwnd == IntPtr.Zero)
            {
                AppLog.Error("Wallpaper window HWND is zero; cannot attach.");
                NoteFailure();
                return false;
            }

            ApplyNonActivatingStyles(_hwnd);

            if (!TryResolveWorkerW(out _workerW, out var detail))
            {
                AppLog.Warn($"WorkerW not available ({detail}). Showing as top-level borderless window instead.");
                _attached = false;
                PositionOverPrimaryMonitor(attached: false);
                NoteFailure();
                _healthTimer.Start();
                return false;
            }

            if (IsAttached)
            {
                PositionOverPrimaryMonitor(attached: true);
                NoteSuccess();
                _healthTimer.Start();
                return true;
            }

            var previous = SetParent(_hwnd, _workerW);
            var error = Marshal.GetLastWin32Error();

            // SetParent returns previous parent; zero can be legitimate (was top-level) OR failure.
            // Treat as failure only when GetParent does not equal WorkerW afterwards.
            var parent = GetParent(_hwnd);
            if (parent != _workerW)
            {
                AppLog.Error(
                    $"SetParent failed to place wallpaper under WorkerW (previous=0x{previous.ToInt64():X}, win32={error}, parent=0x{parent.ToInt64():X}). Falling back to top-level window.");
                _attached = false;
                PositionOverPrimaryMonitor(attached: false);
                NoteFailure();
                _healthTimer.Start();
                return false;
            }

            _attached = true;
            PositionOverPrimaryMonitor(attached: true);
            NoteSuccess();
            AppLog.Info($"Attached wallpaper HWND 0x{_hwnd.ToInt64():X} under WorkerW 0x{_workerW.ToInt64():X}.");
            _healthTimer.Start();
            return true;
        }
        catch (Exception ex)
        {
            AppLog.Error("Unexpected failure while attaching wallpaper window.", ex);
            _attached = false;
            PositionOverPrimaryMonitor(attached: false);
            NoteFailure();
            _healthTimer.Start();
            return false;
        }
    }

    public void EnsureAttached(string reason)
    {
        if (_disposed)
        {
            return;
        }

        if (IsAttached)
        {
            // Cheap re-assert size in case DPI/monitor mode changed.
            if (reason == "display-change")
            {
                PositionOverPrimaryMonitor(attached: true);
            }

            return;
        }

        if (DateTime.UtcNow < _nextRetryUtc)
        {
            return;
        }

        AppLog.Warn(
            $"Wallpaper attachment missing during {reason} (failures={_consecutiveFailures}); retrying WorkerW attach.");
        Attach();
    }

    public void PositionOverPrimaryMonitor(bool? attached = null)
    {
        var isAttached = attached ?? IsAttached;
        var screen = System.Windows.Forms.Screen.PrimaryScreen
                     ?? System.Windows.Forms.Screen.AllScreens.FirstOrDefault();
        if (screen is null)
        {
            AppLog.Warn("No screen information available for wallpaper sizing.");
            return;
        }

        // Screen.Bounds are physical pixels — correct for MoveWindow.
        var bounds = screen.Bounds;
        _window.WindowState = WindowState.Normal;

        if (_hwnd == IntPtr.Zero)
        {
            var helper = new WindowInteropHelper(_window);
            helper.EnsureHandle();
            _hwnd = helper.Handle;
        }

        if (_hwnd == IntPtr.Zero)
        {
            return;
        }

        if (isAttached)
        {
            // Child of WorkerW: coordinates are relative to the parent (usually full monitor).
            _window.Left = 0;
            _window.Top = 0;
            _window.Width = bounds.Width;
            _window.Height = bounds.Height;
            MoveWindow(_hwnd, 0, 0, bounds.Width, bounds.Height, true);
        }
        else
        {
            _window.Left = bounds.Left;
            _window.Top = bounds.Top;
            _window.Width = bounds.Width;
            _window.Height = bounds.Height;
            MoveWindow(_hwnd, bounds.Left, bounds.Top, bounds.Width, bounds.Height, true);
        }
    }

    public void Dispose()
    {
        if (_disposed)
        {
            return;
        }

        _disposed = true;
        _healthTimer.Stop();

        try
        {
            if (_hwnd != IntPtr.Zero && IsWindow(_hwnd) && _attached)
            {
                SetParent(_hwnd, IntPtr.Zero);
            }
        }
        catch (Exception ex)
        {
            AppLog.Error("Failed to detach wallpaper window during dispose.", ex);
        }

        _attached = false;
        _workerW = IntPtr.Zero;
    }

    private void NoteSuccess()
    {
        _consecutiveFailures = 0;
        _nextRetryUtc = DateTime.MinValue;
    }

    private void NoteFailure()
    {
        _consecutiveFailures++;
        // Back off: 8s, 16s, 32s… capped at 60s so Explorer restart is recovered without busy looping.
        var seconds = Math.Min(60, 8 * Math.Pow(2, Math.Min(_consecutiveFailures - 1, 3)));
        _nextRetryUtc = DateTime.UtcNow.AddSeconds(seconds);
        AppLog.Info($"Next WorkerW attach retry after {_nextRetryUtc:O} ({seconds:0}s backoff).");
    }

    private static void ApplyNonActivatingStyles(IntPtr hwnd)
    {
        try
        {
            var ex = GetWindowLong(hwnd, GwlExStyle);
            _ = SetWindowLong(hwnd, GwlExStyle, ex | WsExNoActivate | WsExToolWindow);
        }
        catch (Exception ex)
        {
            AppLog.Warn($"Could not apply WS_EX_NOACTIVATE styles: {ex.Message}");
        }
    }

    private static bool TryResolveWorkerW(out IntPtr workerW, out string detail)
    {
        workerW = IntPtr.Zero;
        detail = "unknown";

        var progman = FindWindow("Progman", null);
        if (progman == IntPtr.Zero)
        {
            detail = "Progman window not found";
            return false;
        }

        // Spawn / refresh a WorkerW behind the desktop icons.
        _ = SendMessageTimeout(
            progman,
            WmSpawnWorker,
            new IntPtr(0xD),
            new IntPtr(0x1),
            SmtoNormal,
            1000,
            out _);

        // Some Windows builds respond better to the zero/zero form.
        _ = SendMessageTimeout(
            progman,
            WmSpawnWorker,
            IntPtr.Zero,
            IntPtr.Zero,
            SmtoNormal,
            1000,
            out _);

        IntPtr foundWorker = IntPtr.Zero;
        EnumWindows((topHandle, _) =>
        {
            var shellView = FindWindowEx(topHandle, IntPtr.Zero, "SHELLDLL_DefView", null);
            if (shellView != IntPtr.Zero)
            {
                // WorkerW immediately after the one hosting the icons is the wallpaper layer.
                foundWorker = FindWindowEx(IntPtr.Zero, topHandle, "WorkerW", null);
            }

            return true;
        }, IntPtr.Zero);

        if (foundWorker == IntPtr.Zero || !IsWindow(foundWorker))
        {
            // Fallback used on some builds: WorkerW child of Progman.
            var progmanWorker = FindWindowEx(progman, IntPtr.Zero, "WorkerW", null);
            if (progmanWorker != IntPtr.Zero && IsWindow(progmanWorker))
            {
                workerW = progmanWorker;
                detail = "ok-progman-child";
                return true;
            }

            detail = "WorkerW sibling after SHELLDLL_DefView not found";
            return false;
        }

        workerW = foundWorker;
        detail = "ok";
        return true;
    }

    private delegate bool EnumWindowsProc(IntPtr hWnd, IntPtr lParam);

    [DllImport("user32.dll", SetLastError = true, CharSet = CharSet.Unicode)]
    private static extern IntPtr FindWindow(string lpClassName, string? lpWindowName);

    [DllImport("user32.dll", SetLastError = true, CharSet = CharSet.Unicode)]
    private static extern IntPtr FindWindowEx(IntPtr hwndParent, IntPtr hwndChildAfter, string? lpszClass, string? lpszWindow);

    [DllImport("user32.dll", SetLastError = true)]
    private static extern IntPtr SetParent(IntPtr hWndChild, IntPtr hWndNewParent);

    [DllImport("user32.dll", ExactSpelling = true)]
    private static extern IntPtr GetParent(IntPtr hWnd);

    [DllImport("user32.dll", SetLastError = true)]
    private static extern bool MoveWindow(IntPtr hWnd, int x, int y, int nWidth, int nHeight, bool bRepaint);

    [DllImport("user32.dll")]
    private static extern bool IsWindow(IntPtr hWnd);

    [DllImport("user32.dll", SetLastError = true)]
    private static extern IntPtr SendMessageTimeout(
        IntPtr hWnd,
        uint msg,
        IntPtr wParam,
        IntPtr lParam,
        uint fuFlags,
        uint uTimeout,
        out IntPtr lpdwResult);

    [DllImport("user32.dll")]
    private static extern bool EnumWindows(EnumWindowsProc lpEnumFunc, IntPtr lParam);

    [DllImport("user32.dll", EntryPoint = "GetWindowLong")]
    private static extern int GetWindowLong32(IntPtr hWnd, int nIndex);

    [DllImport("user32.dll", EntryPoint = "GetWindowLongPtr")]
    private static extern IntPtr GetWindowLongPtr64(IntPtr hWnd, int nIndex);

    [DllImport("user32.dll", EntryPoint = "SetWindowLong")]
    private static extern int SetWindowLong32(IntPtr hWnd, int nIndex, int dwNewLong);

    [DllImport("user32.dll", EntryPoint = "SetWindowLongPtr")]
    private static extern IntPtr SetWindowLongPtr64(IntPtr hWnd, int nIndex, IntPtr dwNewLong);

    private static int GetWindowLong(IntPtr hWnd, int nIndex) =>
        IntPtr.Size == 8
            ? GetWindowLongPtr64(hWnd, nIndex).ToInt32()
            : GetWindowLong32(hWnd, nIndex);

    private static int SetWindowLong(IntPtr hWnd, int nIndex, int value) =>
        IntPtr.Size == 8
            ? SetWindowLongPtr64(hWnd, nIndex, new IntPtr(value)).ToInt32()
            : SetWindowLong32(hWnd, nIndex, value);
}
