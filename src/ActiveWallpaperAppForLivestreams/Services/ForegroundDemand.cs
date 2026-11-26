using System.Runtime.InteropServices;
using System.Text;

namespace ActiveWallpaperAppForLivestreams.Services;

/// <summary>
/// Detects a fullscreen game or other high-demand foreground window so the livestream can suspend.
/// Exclusive Direct3D fullscreen comes from <c>SHQueryUserNotificationState</c>. Borderless fullscreen
/// is a visible window that covers its monitor and is not a captioned maximized window. A normal
/// maximized window stays in the work area, so the taskbar keeps it from matching. When the taskbar
/// hides itself, that maximized window still has a title bar and is left alone. Game Mode is not
/// queried: Windows does not expose a stable "this process is a game" check.
/// </summary>
internal static class ForegroundDemand
{
    internal const int CoverTolerancePx = 2;

    /// <summary>How often the foreground is sampled. Two samples must agree before suspend or resume.</summary>
    internal static readonly TimeSpan PollInterval = TimeSpan.FromSeconds(1);

    internal readonly record struct PixelRect(int Left, int Top, int Right, int Bottom);

    internal readonly record struct Window(
        bool Exists,
        bool OwnProcess,
        bool ShellOrDesktop,
        bool Cloaked,
        bool CoversMonitor,
        bool MaximizedWithCaption,
        bool ExclusiveFullscreen,
        bool PresentationMode);

    internal static bool IsHighDemand(Window window)
    {
        if (window.ExclusiveFullscreen)
        {
            return true;
        }

        if (!window.Exists || window.OwnProcess || window.ShellOrDesktop || window.Cloaked)
        {
            return false;
        }

        if (window.PresentationMode && window.CoversMonitor)
        {
            return true;
        }

        return window.CoversMonitor && !window.MaximizedWithCaption;
    }

    internal static int NextStreak(int streak, bool demanding)
    {
        if (demanding)
        {
            return streak > 0 ? Math.Min(streak + 1, 8) : 1;
        }

        return streak < 0 ? Math.Max(streak - 1, -8) : -1;
    }

    /// <summary>
    /// Suspend after two demanding samples in a row. Resume after two clear samples in a row.
    /// </summary>
    internal static bool HoldAfterSample(bool currentlyHeld, int streak) =>
        currentlyHeld ? streak > -2 : streak >= 2;

    internal static bool CoversMonitor(PixelRect window, PixelRect monitor) =>
        window.Left <= monitor.Left + CoverTolerancePx
        && window.Top <= monitor.Top + CoverTolerancePx
        && window.Right >= monitor.Right - CoverTolerancePx
        && window.Bottom >= monitor.Bottom - CoverTolerancePx;

    internal static Window Sample()
    {
        try
        {
            return SampleCore();
        }
        catch (Exception)
        {
            return default;
        }
    }

    private static Window SampleCore()
    {
        var state = QueryNotificationState();
        var exclusive = state == QueryRunningD3dFullScreen;
        var presentation = state == QueryPresentationMode;
        var hwnd = GetForegroundWindow();
        if (hwnd == IntPtr.Zero)
        {
            return new Window(false, false, false, false, false, false, exclusive, presentation);
        }

        var root = GetAncestor(hwnd, GaRoot);
        if (root != IntPtr.Zero)
        {
            hwnd = root;
        }

        _ = GetWindowThreadProcessId(hwnd, out var pid);
        var own = pid == (uint)Environment.ProcessId;
        var shell = hwnd == GetShellWindow()
            || hwnd == GetDesktopWindow()
            || IsShellClass(hwnd);
        var cloaked = IsCloaked(hwnd);
        var covers = false;
        if (!IsIconic(hwnd)
            && IsWindowVisible(hwnd)
            && GetWindowRect(hwnd, out var windowRect)
            && TryMonitorRect(hwnd, out var monitorRect))
        {
            covers = CoversMonitor(
                new PixelRect(windowRect.Left, windowRect.Top, windowRect.Right, windowRect.Bottom),
                monitorRect);
        }

        var style = GetStyle(hwnd);
        var captionedMaximize = IsZoomed(hwnd) && (style & WsCaption) == WsCaption;
        return new Window(true, own, shell, cloaked, covers, captionedMaximize, exclusive, presentation);
    }

    private static int QueryNotificationState()
    {
        return SHQueryUserNotificationState(out var state) == 0 ? state : 0;
    }

    private static bool IsShellClass(IntPtr hwnd)
    {
        var name = new StringBuilder(64);
        return GetClassName(hwnd, name, name.Capacity) > 0 && ShellClasses.Contains(name.ToString());
    }

    private static bool IsCloaked(IntPtr hwnd)
    {
        return DwmGetWindowAttribute(hwnd, DwmWaCloaked, out var cloaked, sizeof(int)) == 0 && cloaked != 0;
    }

    private static bool TryMonitorRect(IntPtr hwnd, out PixelRect rect)
    {
        rect = default;
        var monitor = MonitorFromWindow(hwnd, MonitorDefaultToNearest);
        if (monitor == IntPtr.Zero)
        {
            return false;
        }

        var info = new MonitorInfo { cbSize = Marshal.SizeOf<MonitorInfo>() };
        if (!GetMonitorInfo(monitor, ref info))
        {
            return false;
        }

        rect = new PixelRect(info.rcMonitor.Left, info.rcMonitor.Top, info.rcMonitor.Right, info.rcMonitor.Bottom);
        return rect.Right > rect.Left && rect.Bottom > rect.Top;
    }

    private static nint GetStyle(IntPtr hwnd) =>
        IntPtr.Size == 8 ? GetWindowLongPtr(hwnd, GwlStyle) : GetWindowLong(hwnd, GwlStyle);

    private const int GaRoot = 2;
    private const int GwlStyle = -16;
    private const int WsCaption = 0x00C00000;
    private const int DwmWaCloaked = 14;
    private const uint MonitorDefaultToNearest = 2;
    private const int QueryRunningD3dFullScreen = 3;
    private const int QueryPresentationMode = 4;

    private static readonly HashSet<string> ShellClasses = new(StringComparer.Ordinal)
    {
        "Progman",
        "WorkerW",
        "Shell_TrayWnd",
        "Shell_SecondaryTrayWnd",
        "NotifyIconOverflowWindow",
    };

    [StructLayout(LayoutKind.Sequential)]
    private struct RectData
    {
        public int Left;
        public int Top;
        public int Right;
        public int Bottom;
    }

    [StructLayout(LayoutKind.Sequential)]
    private struct MonitorInfo
    {
        public int cbSize;
        public RectData rcMonitor;
        public RectData rcWork;
        public uint dwFlags;
    }

    [DllImport("user32.dll")]
    private static extern IntPtr GetForegroundWindow();

    [DllImport("user32.dll")]
    private static extern IntPtr GetAncestor(IntPtr hwnd, uint flags);

    [DllImport("user32.dll")]
    private static extern IntPtr GetShellWindow();

    [DllImport("user32.dll")]
    private static extern IntPtr GetDesktopWindow();

    [DllImport("user32.dll")]
    private static extern uint GetWindowThreadProcessId(IntPtr hwnd, out uint processId);

    [DllImport("user32.dll")]
    private static extern bool GetWindowRect(IntPtr hwnd, out RectData rect);

    [DllImport("user32.dll")]
    private static extern bool IsWindowVisible(IntPtr hwnd);

    [DllImport("user32.dll")]
    private static extern bool IsIconic(IntPtr hwnd);

    [DllImport("user32.dll")]
    private static extern bool IsZoomed(IntPtr hwnd);

    [DllImport("user32.dll", CharSet = CharSet.Unicode)]
    private static extern int GetClassName(IntPtr hwnd, StringBuilder name, int maxCount);

    [DllImport("user32.dll", EntryPoint = "GetWindowLongW")]
    private static extern nint GetWindowLong(IntPtr hwnd, int index);

    [DllImport("user32.dll", EntryPoint = "GetWindowLongPtrW")]
    private static extern nint GetWindowLongPtr(IntPtr hwnd, int index);

    [DllImport("user32.dll")]
    private static extern IntPtr MonitorFromWindow(IntPtr hwnd, uint flags);

    [DllImport("user32.dll", CharSet = CharSet.Unicode)]
    private static extern bool GetMonitorInfo(IntPtr monitor, ref MonitorInfo info);

    [DllImport("shell32.dll")]
    private static extern int SHQueryUserNotificationState(out int state);

    [DllImport("dwmapi.dll")]
    private static extern int DwmGetWindowAttribute(IntPtr hwnd, int attribute, out int value, int size);
}
