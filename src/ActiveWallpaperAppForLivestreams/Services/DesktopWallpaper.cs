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
    private const int WsExTransparent = 0x00000020;
    private const int WsExLayered = 0x00080000;
    private const uint LwaAlpha = 0x00000002;

    private readonly Window _window;
    private readonly System.Windows.Threading.DispatcherTimer _healthTimer;
    private readonly EventHandler _healthTick;
    private System.Windows.Threading.DispatcherTimer? _childClickTimer;
    private EventHandler? _childClickTick;
    private IntPtr _hwnd = IntPtr.Zero;
    private IntPtr _workerW = IntPtr.Zero;
    private bool _attached;
    private bool _disposed;
    private int _consecutiveFailures;
    private DateTime _nextRetryUtc = DateTime.MinValue;
    private bool _inPosition;
    private bool _inAttach;
    private WallpaperScreen[] _chosenScreens = Array.Empty<WallpaperScreen>();
    private string? _lastPlacementLog;
    private readonly EventHandler _sourceInitialized;
    private static DateTime _lastWorkerSpawnUtc = DateTime.MinValue;
    private static IntPtr _lastSpawnedProgman = IntPtr.Zero;
    private static int _passClicks;
    private static int _subclassUnavailable;
    private static readonly object SubclassGate = new();
    private static readonly HashSet<IntPtr> SubclassedChildren = new();
    private static readonly EnumChildProc EnumChild = OnEnumChild;
    private static readonly SubclassProc ChildClickProc = OnChildClickThrough;
    private static readonly UIntPtr ChildSubclassId = new(0x41575031);
    private const uint GaParent = 1;
    private const uint WmNcHitTest = 0x0084;
    private const uint WmNcDestroy = 0x0082;
    private const uint WmParentNotify = 0x0210;
    private const int WmCreate = 0x0001;
    private const int HtTransparent = -1;

    private HwndSource? _hitTestSource;
    private HwndSourceHook? _hitTestHook;

    /// <summary>
    /// 0x052C flickers the desktop and can stack WorkerW windows. Retry the search often, the spawn rarely.
    /// </summary>
    internal static readonly TimeSpan WorkerSpawnMinimumInterval = TimeSpan.FromMinutes(2);

    /// <summary>
    /// WebView2 creates child HWNDs after the outer window is already click-through.
    /// The attach health tick is several seconds; this refresh is what keeps new children from eating clicks.
    /// </summary>
    internal static readonly TimeSpan ChildClickThroughRefreshInterval = TimeSpan.FromMilliseconds(300);

    internal static bool ShouldSpawnWorkerW(DateTime lastSpawnUtc, DateTime nowUtc) =>
        ShouldSpawnWorkerW(lastSpawnUtc, nowUtc, IntPtr.Zero, IntPtr.Zero);

    internal static bool ShouldSpawnWorkerW(
        DateTime lastSpawnUtc,
        DateTime nowUtc,
        IntPtr lastProgman,
        IntPtr progman)
    {
        // Explorer restart replaces Progman. A new shell needs one spawn even inside the throttle window.
        if (progman != IntPtr.Zero && progman != lastProgman)
        {
            return true;
        }

        var elapsed = nowUtc - lastSpawnUtc;
        return elapsed < TimeSpan.Zero || elapsed >= WorkerSpawnMinimumInterval;
    }

    /// <summary>
    /// GetParent is the owner for a WS_POPUP window, and that stays null after SetParent.
    /// GetAncestor(GA_PARENT) is the WorkerW the call actually used. Either handle means it stuck.
    /// </summary>
    internal static bool IsHostedBy(IntPtr expectedParent, IntPtr getParentResult, IntPtr getAncestorResult) =>
        expectedParent != IntPtr.Zero
        && (getParentResult == expectedParent || getAncestorResult == expectedParent);

    /// <summary>
    /// 0x052C creates extra top-level WorkerW windows. Skip it when a wallpaper WorkerW already exists.
    /// </summary>
    internal static bool NeedsWorkerSpawn(bool foundTopLevelSibling, bool foundProgmanChild) =>
        !foundTopLevelSibling && !foundProgmanChild;

    public DesktopWallpaper(Window window)
    {
        _window = window ?? throw new ArgumentNullException(nameof(window));
        _healthTick = (_, _) => EnsureAttached("health-check");
        _healthTimer = new System.Windows.Threading.DispatcherTimer
        {
            Interval = TimeSpan.FromSeconds(8)
        };
        _healthTimer.Tick += _healthTick;
        _window.DpiChanged += OnWindowDpiChanged;
        // Parent before the first paint. Show() raises this while the HWND exists and before it is visible.
        _sourceInitialized = OnWindowSourceInitialized;
        _window.SourceInitialized += _sourceInitialized;
    }

    private void OnWindowSourceInitialized(object? sender, EventArgs e)
    {
        if (_disposed)
        {
            return;
        }

        try
        {
            Attach();
        }
        catch (Exception ex)
        {
            AppLog.Warn($"Attach before first paint failed: {ex.Message}");
        }
    }

    public bool IsAttached
    {
        get
        {
            if (_disposed || !_attached || _hwnd == IntPtr.Zero || _workerW == IntPtr.Zero)
            {
                return false;
            }

            if (!IsWindow(_hwnd) || !IsWindow(_workerW))
            {
                return false;
            }

            return IsHostedByCurrentWorker();
        }
    }

    private bool IsHostedByCurrentWorker() =>
        IsHostedBy(_workerW, GetParent(_hwnd), GetAncestor(_hwnd, GaParent));

    public bool Attach()
    {
        if (_disposed)
        {
            return false;
        }

        if (_inAttach)
        {
            return IsAttached;
        }

        _inAttach = true;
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
                ReleaseToTopLevel();
                NoteFailure();
                StartHealthTimer();
                return false;
            }

            if (IsAttached)
            {
                PositionOverChosenScreens(attached: true);
                NoteSuccess();
                StartHealthTimer();
                return true;
            }

            Marshal.SetLastPInvokeError(0);
            var previous = SetParent(_hwnd, _workerW);
            var error = Marshal.GetLastPInvokeError();
            var parent = GetParent(_hwnd);
            var ancestor = GetAncestor(_hwnd, GaParent);
            if (_disposed)
            {
                return false;
            }

            if (!IsHostedBy(_workerW, parent, ancestor))
            {
                AppLog.Error(
                    $"SetParent failed to place wallpaper under WorkerW (previous=0x{previous.ToInt64():X}, win32={error}, parent=0x{parent.ToInt64():X}, ancestor=0x{ancestor.ToInt64():X}). Falling back to top-level window.");
                ReleaseToTopLevel();
                NoteFailure();
                StartHealthTimer();
                return false;
            }

            _attached = true;
            PositionOverChosenScreens(attached: true);
            NoteSuccess();
            AppLog.Info($"Attached wallpaper HWND 0x{_hwnd.ToInt64():X} under WorkerW 0x{_workerW.ToInt64():X}.");
            StartHealthTimer();
            return true;
        }
        catch (Exception ex)
        {
            if (_disposed)
            {
                return false;
            }

            AppLog.Error("Unexpected failure while attaching wallpaper window.", ex);
            try
            {
                ReleaseToTopLevel();
            }
            catch (Exception posEx)
            {
                AppLog.Warn($"Position fallback failed: {posEx.Message}");
            }

            NoteFailure();
            StartHealthTimer();
            return false;
        }
        finally
        {
            _inAttach = false;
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
            if (reason == "display-change")
            {
                PositionOverChosenScreens(attached: true);
            }

            return;
        }

        // Parent was lost (Explorer restart). Release immediately so the window does not cover icons
        // until the next health tick.
        if (_attached)
        {
            AppLog.Warn($"Wallpaper parent lost during {reason}; releasing to a click-through window.");
            ReleaseToTopLevel();
        }

        // The hit-test hook is the click-through path. WS_EX_LAYERED does not stick on this
        // window, and requiring it made every health tick call SetLayeredWindowAttributes.
        if (!_attached && _hwnd != IntPtr.Zero && IsWindow(_hwnd))
        {
            if (Volatile.Read(ref _passClicks) == 0 || _hitTestHook is null)
            {
                ApplyClickThrough(_hwnd, enabled: true);
            }
            else
            {
                RefreshChildClickThrough(_hwnd);
            }
        }

        if (DateTime.UtcNow < _nextRetryUtc)
        {
            return;
        }

        AppLog.Warn(
            $"Wallpaper attachment missing during {reason} (failures={_consecutiveFailures}); retrying WorkerW attach.");
        Attach();
    }

    /// <summary>
    /// Drop any WorkerW parent before positioning with screen coordinates.
    /// A leftover parent would treat those coordinates as child offsets.
    /// </summary>
    private void ReleaseToTopLevel()
    {
        _attached = false;
        _workerW = IntPtr.Zero;
        try
        {
            if (HasNonDesktopParent())
            {
                SetParent(_hwnd, IntPtr.Zero);
            }
        }
        catch (Exception ex)
        {
            AppLog.Warn($"Could not unparent wallpaper window: {ex.Message}");
        }

        PositionOverChosenScreens(attached: false);
    }

    /// <summary>
    /// Remember the screens to cover. Positioning waits until the window handle exists,
    /// so this can run before the first show.
    /// </summary>
    internal void Place(IReadOnlyList<WallpaperScreen> screens)
    {
        _chosenScreens = screens
            .Where(screen => screen.Width > 0 && screen.Height > 0)
            .ToArray();
        if (_hwnd != IntPtr.Zero && !_disposed)
        {
            PositionOverChosenScreens();
        }
    }

    private IReadOnlyList<WallpaperScreen> ScreensToCover()
    {
        if (_chosenScreens.Length > 0)
        {
            return _chosenScreens;
        }

        return WallpaperScreens.Resolve(WallpaperScreens.Connected(), WallpaperChoice.PrimaryOnly);
    }

    private void PositionOverChosenScreens(bool? attached = null)
    {
        if (_disposed || _inPosition)
        {
            return;
        }

        _inPosition = true;
        try
        {
            var isAttached = attached ?? IsAttached;
            var screens = ScreensToCover();
            if (screens.Count == 0)
            {
                AppLog.Warn("No screen information available for wallpaper sizing.");
                return;
            }

            var bounds = WallpaperScreens.Union(screens);
            _window.WindowState = WindowState.Normal;

            if (_hwnd == IntPtr.Zero)
            {
                var helper = new WindowInteropHelper(_window);
                helper.EnsureHandle();
                _hwnd = helper.Handle;
            }

            if (_hwnd == IntPtr.Zero || _disposed)
            {
                return;
            }

            // MoveWindow uses physical pixels. WPF Left/Top/Width/Height are DIPs.
            // Use the DPI at the center of the covered rectangle, not the window's current monitor:
            // PerMonitorV2 reports the DPI of wherever the HWND is now, which is wrong before the move.
            // When parented to WorkerW, coordinates are relative to the virtual desktop, not the primary origin.
            var virtualScreen = System.Windows.Forms.SystemInformation.VirtualScreen;
            var origin = WallpaperPixelOrigin(
                bounds.Left,
                bounds.Top,
                virtualScreen.Left,
                virtualScreen.Top,
                isAttached);
            var scale = DpiScaleForMonitorPoint(
                bounds.Left + Math.Max(bounds.Width, 1) / 2,
                bounds.Top + Math.Max(bounds.Height, 1) / 2,
                _hwnd);
            _window.Left = DipsFromPhysical(origin.X, scale);
            _window.Top = DipsFromPhysical(origin.Y, scale);
            _window.Width = DipsFromPhysical(bounds.Width, scale);
            _window.Height = DipsFromPhysical(bounds.Height, scale);
            ApplyClickThrough(_hwnd, enabled: !isAttached);
            MoveWindow(_hwnd, origin.X, origin.Y, bounds.Width, bounds.Height, true);
            ApplyScreenRegion(screens);
            var description =
                $"{screens.Count} screen(s) at ({origin.X},{origin.Y}), size {bounds.Width}x{bounds.Height}";
            if (!string.Equals(_lastPlacementLog, description, StringComparison.Ordinal))
            {
                _lastPlacementLog = description;
                AppLog.Info("Wallpaper placed across " + description + ".");
            }
        }
        finally
        {
            _inPosition = false;
        }
    }

    /// <summary>
    /// One window is a rectangle. The region keeps a screen that sits inside that rectangle,
    /// but was not chosen, from being covered.
    /// </summary>
    private void ApplyScreenRegion(IReadOnlyList<WallpaperScreen> screens)
    {
        if (_hwnd == IntPtr.Zero)
        {
            return;
        }

        var rects = WallpaperScreens.RegionRects(screens);
        if (rects.Count <= 1)
        {
            SetWindowRgn(_hwnd, IntPtr.Zero, true);
            return;
        }

        IntPtr combined = IntPtr.Zero;
        try
        {
            foreach (var rect in rects)
            {
                var right = (long)rect.X + rect.Width;
                var bottom = (long)rect.Y + rect.Height;
                if (rect.Width <= 0 || rect.Height <= 0 || right > int.MaxValue || bottom > int.MaxValue)
                {
                    continue;
                }

                var part = CreateRectRgn(rect.X, rect.Y, (int)right, (int)bottom);
                if (part == IntPtr.Zero)
                {
                    continue;
                }

                if (combined == IntPtr.Zero)
                {
                    combined = part;
                    continue;
                }

                var next = CreateRectRgn(0, 0, 0, 0);
                if (next == IntPtr.Zero)
                {
                    DeleteObject(part);
                    continue;
                }

                // A failed combine must not replace the region already built. An empty
                // replacement would hide the whole wallpaper.
                var kind = CombineRgn(next, combined, part, RgnOr);
                DeleteObject(part);
                if (kind == RegionError)
                {
                    DeleteObject(next);
                    continue;
                }

                DeleteObject(combined);
                combined = next;
            }

            if (combined == IntPtr.Zero)
            {
                AppLog.Warn("Could not build a screen region; leaving the window unclipped.");
                SetWindowRgn(_hwnd, IntPtr.Zero, true);
                return;
            }

            if (SetWindowRgn(_hwnd, combined, true) != 0)
            {
                combined = IntPtr.Zero;
            }
        }
        finally
        {
            if (combined != IntPtr.Zero)
            {
                DeleteObject(combined);
            }
        }
    }

    /// <summary>
    /// Attached placement is parent-relative to the virtual desktop. Top-level placement is screen coordinates.
    /// </summary>
    internal static (int X, int Y) WallpaperPixelOrigin(
        int boundsLeft,
        int boundsTop,
        int virtualLeft,
        int virtualTop,
        bool attached) =>
        attached
            ? (boundsLeft - virtualLeft, boundsTop - virtualTop)
            : (boundsLeft, boundsTop);

    internal static double DipsFromPhysical(int pixels, double dpiScale) =>
        pixels / (dpiScale > 0 ? dpiScale : 1.0);

    internal static double ScaleFromDpi(uint dpi) => dpi >= 96 ? dpi / 96.0 : 1.0;

    /// <summary>Effective scale of the monitor that contains this screen's center.</summary>
    internal static double ScaleForScreen(WallpaperScreen screen) =>
        DpiScaleForMonitorPoint(
            screen.Left + Math.Max(screen.Width, 1) / 2,
            screen.Top + Math.Max(screen.Height, 1) / 2,
            IntPtr.Zero);

    private void OnWindowDpiChanged(object sender, System.Windows.DpiChangedEventArgs e)
    {
        if (_disposed || _inPosition)
        {
            return;
        }

        try
        {
            PositionOverChosenScreens();
        }
        catch (Exception ex)
        {
            AppLog.Warn($"DPI change reposition failed: {ex.Message}");
        }
    }

    private void ApplyClickThrough(IntPtr hwnd, bool enabled)
    {
        Volatile.Write(ref _passClicks, enabled ? 1 : 0);
        EnsureHitTestHook();
        try
        {
            var ex = GetWindowLong(hwnd, GwlExStyle);
            if (enabled)
            {
                _ = SetWindowLong(
                    hwnd,
                    GwlExStyle,
                    ex | WsExLayered | WsExTransparent | WsExNoActivate | WsExToolWindow);
                // A shown WPF window often rejects WS_EX_LAYERED. SetLayeredWindowAttributes
                // then returns 87 on every retry. The hit-test hook still passes clicks through.
                if ((GetWindowLong(hwnd, GwlExStyle) & WsExLayered) != 0
                    && !SetLayeredWindowAttributes(hwnd, 0, 255, LwaAlpha))
                {
                    AppLog.Warn($"SetLayeredWindowAttributes failed: {Marshal.GetLastPInvokeError()}");
                }

                // The WebView2 child eats clicks even when the outer window is transparent.
                // HTTRANSPARENT does not require WS_EX_LAYERED, which would blank the video.
                RefreshChildClickThrough(hwnd);
                EnsureChildClickTimer();
            }
            else
            {
                StopChildClickTimer();
                // Drop both transparent and layered — layered left behind can confuse WorkerW compositing.
                _ = SetWindowLong(
                    hwnd,
                    GwlExStyle,
                    (ex | WsExNoActivate | WsExToolWindow) & ~(WsExTransparent | WsExLayered));
            }
        }
        catch (Exception ex)
        {
            AppLog.Warn($"Could not apply click-through styles: {ex.Message}");
        }
    }

    private void EnsureHitTestHook()
    {
        if (_hitTestHook is not null || _hwnd == IntPtr.Zero)
        {
            return;
        }

        var source = HwndSource.FromHwnd(_hwnd);
        if (source is null)
        {
            return;
        }

        _hitTestHook = OnTopLevelHitTest;
        _hitTestSource = source;
        source.AddHook(_hitTestHook);
    }

    private static IntPtr OnTopLevelHitTest(IntPtr hwnd, int msg, IntPtr wParam, IntPtr lParam, ref bool handled)
    {
        if ((uint)msg == WmNcHitTest && Volatile.Read(ref _passClicks) != 0)
        {
            handled = true;
            return new IntPtr(HtTransparent);
        }

        // Direct children only. Nested WebView windows are picked up by the refresh timer.
        if ((uint)msg == WmParentNotify
            && ((long)wParam & 0xFFFF) == WmCreate
            && Volatile.Read(ref _passClicks) != 0
            && lParam != IntPtr.Zero)
        {
            InstallChildSubclass(lParam);
        }

        return IntPtr.Zero;
    }

    private void EnsureChildClickTimer()
    {
        if (_disposed || _childClickTimer is not null)
        {
            return;
        }

        _childClickTick = (_, _) =>
        {
            if (_disposed || Volatile.Read(ref _passClicks) == 0 || _hwnd == IntPtr.Zero)
            {
                return;
            }

            RefreshChildClickThrough(_hwnd);
        };
        _childClickTimer = new System.Windows.Threading.DispatcherTimer
        {
            Interval = ChildClickThroughRefreshInterval
        };
        _childClickTimer.Tick += _childClickTick;
        _childClickTimer.Start();
    }

    private void StopChildClickTimer()
    {
        if (_childClickTimer is null)
        {
            return;
        }

        if (_childClickTick is not null)
        {
            _childClickTimer.Tick -= _childClickTick;
        }

        _childClickTimer.Stop();
        _childClickTimer = null;
        _childClickTick = null;
    }

    private static void RefreshChildClickThrough(IntPtr root)
    {
        if (Volatile.Read(ref _subclassUnavailable) != 0 || root == IntPtr.Zero || !IsWindow(root))
        {
            return;
        }

        EnumChildWindows(root, EnumChild, IntPtr.Zero);
    }

    private static bool OnEnumChild(IntPtr child, IntPtr lParam)
    {
        InstallChildSubclass(child);
        return true;
    }

    private static void InstallChildSubclass(IntPtr child)
    {
        if (Volatile.Read(ref _subclassUnavailable) != 0 || child == IntPtr.Zero || !IsWindow(child))
        {
            return;
        }

        lock (SubclassGate)
        {
            if (!SubclassedChildren.Add(child))
            {
                return;
            }
        }

        try
        {
            if (!SetWindowSubclass(child, ChildClickProc, ChildSubclassId, UIntPtr.Zero))
            {
                lock (SubclassGate)
                {
                    SubclassedChildren.Remove(child);
                }
            }
        }
        catch (EntryPointNotFoundException)
        {
            Volatile.Write(ref _subclassUnavailable, 1);
            lock (SubclassGate)
            {
                SubclassedChildren.Remove(child);
            }

            AppLog.Warn("comctl32 SetWindowSubclass is unavailable; only the outer window is click-through.");
        }
        catch (Exception ex)
        {
            lock (SubclassGate)
            {
                SubclassedChildren.Remove(child);
            }

            AppLog.Warn($"Child click-through subclass failed: {ex.Message}");
        }
    }

    private static IntPtr OnChildClickThrough(
        IntPtr hWnd,
        uint msg,
        IntPtr wParam,
        IntPtr lParam,
        UIntPtr id,
        UIntPtr data)
    {
        if (msg == WmNcDestroy)
        {
            try
            {
                RemoveWindowSubclass(hWnd, ChildClickProc, id);
            }
            catch
            {
                // The window is going away.
            }

            lock (SubclassGate)
            {
                SubclassedChildren.Remove(hWnd);
            }
        }
        else if (msg == WmNcHitTest && Volatile.Read(ref _passClicks) != 0)
        {
            return new IntPtr(HtTransparent);
        }

        return DefSubclassProc(hWnd, msg, wParam, lParam);
    }

    private void RemoveClickThroughHooks()
    {
        Volatile.Write(ref _passClicks, 0);
        if (_hitTestSource is not null && _hitTestHook is not null)
        {
            try
            {
                _hitTestSource.RemoveHook(_hitTestHook);
            }
            catch
            {
                // ignore
            }

            _hitTestHook = null;
            _hitTestSource = null;
        }

        IntPtr[] children;
        lock (SubclassGate)
        {
            children = SubclassedChildren.ToArray();
            SubclassedChildren.Clear();
        }

        foreach (var child in children)
        {
            if (!IsWindow(child))
            {
                continue;
            }

            try
            {
                RemoveWindowSubclass(child, ChildClickProc, ChildSubclassId);
            }
            catch
            {
                // ignore
            }
        }
    }

    private static double DpiScaleForMonitorPoint(int x, int y, IntPtr fallbackHwnd)
    {
        try
        {
            var monitor = MonitorFromPoint(new PointNative(x, y), MonitorDefaultToNearest);
            if (monitor != IntPtr.Zero
                && GetDpiForMonitor(monitor, DpiEffective, out var dpiX, out _) == 0)
            {
                return ScaleFromDpi(dpiX);
            }
        }
        catch (Exception ex) when (ex is DllNotFoundException or EntryPointNotFoundException)
        {
            // shcore.dll is present from Windows 8.1 on. Fall back to the window DPI.
        }

        return GetDpiScale(fallbackHwnd);
    }

    private static double GetDpiScale(IntPtr hwnd)
    {
        try
        {
            var dpi = GetDpiForWindow(hwnd);
            if (dpi >= 96)
            {
                return ScaleFromDpi(dpi);
            }
        }
        catch
        {
            // Pre-Win10 or API unavailable.
        }

        return 1.0;
    }

    public void Dispose()
    {
        if (_disposed)
        {
            return;
        }

        _disposed = true;
        try
        {
            _window.DpiChanged -= OnWindowDpiChanged;
            _window.SourceInitialized -= _sourceInitialized;
        }
        catch
        {
            // ignore
        }

        try
        {
            StopChildClickTimer();
            RemoveClickThroughHooks();
        }
        catch
        {
            // ignore
        }

        try
        {
            _healthTimer.Tick -= _healthTick;
            _healthTimer.Stop();
        }
        catch
        {
            // ignore
        }

        try
        {
            // Always attempt detach if HWND still exists — _attached may be stale if dispose raced mid-Attach.
            if (HasNonDesktopParent())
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
        _hwnd = IntPtr.Zero;
    }

    private void StartHealthTimer()
    {
        if (_disposed)
        {
            return;
        }

        if (!_healthTimer.IsEnabled)
        {
            _healthTimer.Start();
        }
    }

    private void NoteSuccess()
    {
        _consecutiveFailures = 0;
        _nextRetryUtc = DateTime.MinValue;
        // Healthy attach: check less often to cut idle Win32 chatter.
        if (!_disposed)
        {
            _healthTimer.Interval = TimeSpan.FromSeconds(30);
        }
    }

    private void NoteFailure()
    {
        if (_disposed)
        {
            return;
        }

        _consecutiveFailures++;
        _healthTimer.Interval = TimeSpan.FromSeconds(8);
        var seconds = Math.Min(60, 8 * Math.Pow(2, Math.Min(_consecutiveFailures - 1, 3)));
        _nextRetryUtc = DateTime.UtcNow.AddSeconds(seconds);
        AppLog.Info($"Next WorkerW attach retry after {_nextRetryUtc:O} ({seconds:0}s backoff).");
    }

    /// <summary>
    /// A WS_POPUP hosted by WorkerW reports no owner from GetParent. The ancestor is still that host.
    /// The desktop window is the ancestor of a real top-level window and is not a wallpaper parent.
    /// </summary>
    private bool HasNonDesktopParent()
    {
        if (_hwnd == IntPtr.Zero || !IsWindow(_hwnd))
        {
            return false;
        }

        if (GetParent(_hwnd) != IntPtr.Zero)
        {
            return true;
        }

        var ancestor = GetAncestor(_hwnd, GaParent);
        return ancestor != IntPtr.Zero && ancestor != GetDesktopWindow();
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

        var foundSibling = TryFindWallpaperWorker(progman, out workerW, out detail, allowProgmanChild: false);
        var foundProgmanChild = !foundSibling
            && TryFindWallpaperWorker(progman, out workerW, out detail, allowProgmanChild: true);
        if (!NeedsWorkerSpawn(foundSibling, foundProgmanChild))
        {
            return true;
        }

        // Older shells hide the icons in a top-level WorkerW and only create the wallpaper
        // sibling after 0x052C. Windows 11 already has that sibling under Progman.
        var now = DateTime.UtcNow;
        if (ShouldSpawnWorkerW(_lastWorkerSpawnUtc, now, _lastSpawnedProgman, progman))
        {
            SpawnWorkerW(progman);
            _lastWorkerSpawnUtc = now;
            _lastSpawnedProgman = progman;
        }

        if (TryFindWallpaperWorker(progman, out workerW, out detail, allowProgmanChild: false)
            || TryFindWallpaperWorker(progman, out workerW, out detail, allowProgmanChild: true))
        {
            return true;
        }

        detail = "WorkerW sibling after SHELLDLL_DefView not found";
        return false;
    }

    private static void SpawnWorkerW(IntPtr progman)
    {
        _ = SendMessageTimeout(
            progman,
            WmSpawnWorker,
            new IntPtr(0xD),
            new IntPtr(0x1),
            SmtoNormal,
            300,
            out _);

        _ = SendMessageTimeout(
            progman,
            WmSpawnWorker,
            IntPtr.Zero,
            IntPtr.Zero,
            SmtoNormal,
            300,
            out _);
    }

    private static bool TryFindWallpaperWorker(IntPtr progman, out IntPtr workerW, out string detail, bool allowProgmanChild)
    {
        workerW = IntPtr.Zero;
        detail = "missing";

        IntPtr foundWorker = IntPtr.Zero;
        EnumWindowsProc callback = (topHandle, _) =>
        {
            var shellView = FindWindowEx(topHandle, IntPtr.Zero, "SHELLDLL_DefView", null);
            if (shellView == IntPtr.Zero)
            {
                return true;
            }

            var next = FindWindowEx(IntPtr.Zero, topHandle, "WorkerW", null);
            if (next != IntPtr.Zero)
            {
                foundWorker = next;
                return false;
            }

            return true;
        };
        EnumWindows(callback, IntPtr.Zero);

        if (foundWorker != IntPtr.Zero && IsWindow(foundWorker))
        {
            workerW = foundWorker;
            detail = "ok";
            return true;
        }

        if (!allowProgmanChild)
        {
            return false;
        }

        // Skip a WorkerW that hosts the icons. Parenting there covers the desktop.
        var progmanWorker = IntPtr.Zero;
        while (true)
        {
            progmanWorker = FindWindowEx(progman, progmanWorker, "WorkerW", null);
            if (progmanWorker == IntPtr.Zero || !IsWindow(progmanWorker))
            {
                break;
            }

            var iconHost = FindWindowEx(progmanWorker, IntPtr.Zero, "SHELLDLL_DefView", null);
            if (iconHost != IntPtr.Zero)
            {
                continue;
            }

            workerW = progmanWorker;
            detail = "ok-progman-child";
            return true;
        }

        return false;
    }

    private delegate bool EnumWindowsProc(IntPtr hWnd, IntPtr lParam);

    private delegate bool EnumChildProc(IntPtr hwnd, IntPtr lParam);

    private delegate IntPtr SubclassProc(
        IntPtr hWnd,
        uint uMsg,
        IntPtr wParam,
        IntPtr lParam,
        UIntPtr uIdSubclass,
        UIntPtr dwRefData);

    [DllImport("user32.dll", SetLastError = true, CharSet = CharSet.Unicode)]
    private static extern IntPtr FindWindow(string lpClassName, string? lpWindowName);

    [DllImport("user32.dll", SetLastError = true, CharSet = CharSet.Unicode)]
    private static extern IntPtr FindWindowEx(IntPtr hwndParent, IntPtr hwndChildAfter, string? lpszClass, string? lpszWindow);

    [DllImport("user32.dll", SetLastError = true)]
    private static extern IntPtr SetParent(IntPtr hWndChild, IntPtr hWndNewParent);

    [DllImport("user32.dll", ExactSpelling = true)]
    private static extern IntPtr GetParent(IntPtr hWnd);

    [DllImport("user32.dll")]
    private static extern IntPtr GetAncestor(IntPtr hWnd, uint gaFlags);

    [DllImport("user32.dll")]
    private static extern IntPtr GetDesktopWindow();

    [DllImport("user32.dll", SetLastError = true)]
    private static extern bool SetLayeredWindowAttributes(IntPtr hwnd, uint crKey, byte bAlpha, uint dwFlags);

    [DllImport("user32.dll", SetLastError = true)]
    private static extern bool MoveWindow(IntPtr hWnd, int x, int y, int nWidth, int nHeight, bool bRepaint);

    [DllImport("user32.dll")]
    private static extern int SetWindowRgn(IntPtr hWnd, IntPtr hRgn, bool bRedraw);

    [DllImport("gdi32.dll")]
    private static extern IntPtr CreateRectRgn(int left, int top, int right, int bottom);

    [DllImport("gdi32.dll")]
    private static extern int CombineRgn(IntPtr dest, IntPtr source1, IntPtr source2, int mode);

    [DllImport("gdi32.dll")]
    private static extern bool DeleteObject(IntPtr hObject);

    private const int RgnOr = 2;
    private const int RegionError = 0;

    [DllImport("user32.dll")]
    private static extern bool IsWindow(IntPtr hWnd);

    [DllImport("user32.dll")]
    private static extern uint GetDpiForWindow(IntPtr hwnd);

    [DllImport("user32.dll")]
    private static extern IntPtr MonitorFromPoint(PointNative pt, uint dwFlags);

    [DllImport("shcore.dll")]
    private static extern int GetDpiForMonitor(IntPtr hmonitor, int dpiType, out uint dpiX, out uint dpiY);

    private const uint MonitorDefaultToNearest = 2;
    private const int DpiEffective = 0;

    [StructLayout(LayoutKind.Sequential)]
    private readonly struct PointNative
    {
        public readonly int X;
        public readonly int Y;

        public PointNative(int x, int y)
        {
            X = x;
            Y = y;
        }
    }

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

    [DllImport("user32.dll")]
    private static extern bool EnumChildWindows(IntPtr hwndParent, EnumChildProc lpEnumFunc, IntPtr lParam);

    [DllImport("comctl32.dll", SetLastError = true)]
    private static extern bool SetWindowSubclass(
        IntPtr hWnd,
        SubclassProc pfnSubclass,
        UIntPtr uIdSubclass,
        UIntPtr dwRefData);

    [DllImport("comctl32.dll", SetLastError = true)]
    private static extern bool RemoveWindowSubclass(IntPtr hWnd, SubclassProc pfnSubclass, UIntPtr uIdSubclass);

    [DllImport("comctl32.dll")]
    private static extern IntPtr DefSubclassProc(IntPtr hWnd, uint uMsg, IntPtr wParam, IntPtr lParam);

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
            ? unchecked((int)GetWindowLongPtr64(hWnd, nIndex).ToInt64())
            : GetWindowLong32(hWnd, nIndex);

    private static int SetWindowLong(IntPtr hWnd, int nIndex, int value) =>
        IntPtr.Size == 8
            ? unchecked((int)SetWindowLongPtr64(hWnd, nIndex, new IntPtr(value)).ToInt64())
            : SetWindowLong32(hWnd, nIndex, value);
}
