using System.Threading;
using System.Windows;
using ActiveWallpaperAppForLivestreams.Models;
using ActiveWallpaperAppForLivestreams.Services;
using Microsoft.Win32;

namespace ActiveWallpaperAppForLivestreams;

public partial class App : System.Windows.Application
{
    private const string SingleInstanceMutexName = @"Local\ActiveWallpaperAppForLivestreams-SingleInstance";
    internal const string QuitEventName = @"Local\ActiveWallpaperAppForLivestreams-Quit";

    /// <summary>
    /// Quit must not wait out a YouTube document fetch. That fetch is <see cref="YouTubeUrlHelper.LiveLookupTimeout"/>
    /// and runs before this lock is taken.
    /// </summary>
    internal static readonly TimeSpan QuitNavigationLockWait = TimeSpan.FromSeconds(3);

    /// <summary>
    /// Quit waits this long for an in-flight suspend or player command to release the WebView,
    /// then disposes anyway. It must not sit behind a hung command.
    /// </summary>
    internal static readonly TimeSpan QuitPlayerDrainWait = TimeSpan.FromSeconds(3);

    /// <summary>
    /// After the first lock wait fails, quit tells the in-flight navigation to stop and waits this long
    /// for it to release the lock before disposing the WebView.
    /// </summary>
    internal static readonly TimeSpan QuitNavigationStopWait = TimeSpan.FromSeconds(3);

    /// <summary>Quit does not sit on the UI thread waiting for WebView dispose past this.</summary>
    internal static readonly TimeSpan QuitWebViewDisposeWait = TimeSpan.FromSeconds(2);

    private readonly SemaphoreSlim _navLock = new(1, 1);
    private Mutex? _instanceMutex;
    private EventWaitHandle? _quitSignal;
    private RegisteredWaitHandle? _quitWait;
    private SettingsService? _settingsService;
    private StreamCatalogService? _catalogService;
    private AppSettings _settings = new();
    private WallpaperHost? _host;
    private DesktopWallpaper? _desktop;
    private WallpaperScreenSurfaces? _screenSurfaces;
    private TrayIconService? _tray;
    private TrayPointerWindow? _trayPointer;
    private string? _channelIdHint;
    private bool _quitting;
    private bool _isFirstRun;
    private int _webViewRecoveryQueued;
    private int _dialogOpen;
    private int _navFailRetryQueued;
    private System.Windows.Threading.DispatcherTimer? _liveFollowTimer;
    private int _liveFollowBusy;
    private string? _followedChannelId;
    private string? _followedVideoId;
    private System.Windows.Threading.DispatcherTimer? _catalogAvailabilityTimer;
    private CancellationTokenSource? _catalogProbeCts;
    private readonly CancellationTokenSource _liveLookupCts = new();
    private int _catalogProbeBusy;
    private bool _catalogSweepRunning;
    private bool _catalogSweepCompleted;
    private bool _catalogSweepFailed;
    // Chosen before a live stream was known. The next check result or the end of the sweep resolves it.
    private bool _awaitingFirstAvailable;
    private bool _awaitingFromAuto;
    private bool _availabilityMenuBuilt;
    private bool _menuBuiltDuringSweep;
    private IReadOnlyDictionary<string, bool>? _streamAvailability;
    private AvailabilityLog? _availabilityLog;
    private RecordedBroadcastLog? _recordedLog;
    private readonly CheckProgressLog _checkProgress = new();
    private CheckProgressWindow? _checksWindow;
    private RecordingTransportWindow? _transportWindow;
    private System.Windows.Threading.DispatcherTimer? _siteNightDimTimer;
    private LiveChatWindow? _liveChatWindow;
    private DonationPageWindow? _donationPageWindow;
    private bool _liveChatVisible;
    private System.Windows.Threading.DispatcherTimer? _transportTimer;
    private RecordingTransport.PlaybackSample _transportSample;
    private DateTime _transportHoldPositionUntil;
    private int _transportPollBusy;
    private int _transportSeekGeneration;
    private System.Windows.Threading.DispatcherTimer? _loadTimer;
    private StreamLoadProgress.Phase _loadPhase;
    private string? _loadName;
    private DateTime _loadPhaseStartedUtc;
    private int _loadGeneration;
    private bool _loadActive;
    private bool _showingUnavailableDesktop;
    private bool _workingPlayback;
    private int _switchGeneration;
    /// <summary>Livestream being confirmed while the current picture stays up. Cleared when that check ends.</summary>
    private string? _queuedLiveStreamId;
    private string? _unavailableFollowUpShown;
    private int _unavailableFollowUpBusy;
    private System.Windows.Threading.DispatcherTimer? _recordedBroadcastTimer;
    private System.Windows.Threading.DispatcherTimer? _foregroundDemandTimer;
    private int _demandStreak;
    private bool _demandHold;
    private bool _sessionLocked;
    private bool _quietHold;
    private bool _playbackHeld;
    private int _recordedBusy;

    protected override async void OnStartup(StartupEventArgs e)
    {
        if (WindowsUninstall.IsSignalQuit(e.Args))
        {
            WindowsUninstall.SignalRunningInstanceAndWait();
            Environment.Exit(0);
        }

        if (WindowsUninstall.IsProductUninstall(e.Args))
        {
            WindowsUninstall.RemoveInstalledProduct(AppContext.BaseDirectory);
            Environment.Exit(0);
        }

        if (FirstAvailablePreference.IsDisableRequest(e.Args))
        {
            FirstAvailablePreference.WriteDisableMarker(SettingsService.DefaultFolder);
            Environment.Exit(0);
        }

        base.OnStartup(e);

        if (!RuntimePrerequisitePrompt.IsWebView2RuntimeAvailable())
        {
            try
            {
                System.Windows.MessageBox.Show(
                    RuntimePrerequisitePrompt.WebView2MissingMessage,
                    AppVersion.ProductName,
                    MessageBoxButton.OK,
                    MessageBoxImage.Warning);
            }
            catch
            {
                // The message is the prompt. A desktop without a message box still stops here.
            }

            Shutdown();
            return;
        }

        DispatcherUnhandledException += (_, args) =>
        {
            AppLog.Error("Unhandled UI exception.", args.Exception);
            args.Handled = true;
        };

        try
        {
            _instanceMutex = new Mutex(initiallyOwned: false, SingleInstanceMutexName, out _);
            var ownsInstance = false;
            try
            {
                ownsInstance = _instanceMutex.WaitOne(0);
            }
            catch (AbandonedMutexException)
            {
                // Previous process crashed without releasing — we now own the mutex.
                ownsInstance = true;
                AppLog.Warn("Previous instance left an abandoned single-instance mutex; taking ownership.");
            }

            if (!ownsInstance)
            {
                AppLog.Warn("Another instance is already running; exiting this launch.");
                try
                {
                    System.Windows.MessageBox.Show(
                        AppVersion.ProductName + " is already running.\nUse the tray icon to control it, or Quit first.",
                        AppVersion.ProductName,
                        MessageBoxButton.OK,
                        MessageBoxImage.Information);
                }
                catch
                {
                    // ignore
                }

                _instanceMutex.Dispose();
                _instanceMutex = null;
                Shutdown();
                return;
            }

            _settingsService = new SettingsService();
            _catalogService = new StreamCatalogService();
            _availabilityLog = AvailabilityLog.CreateDefault();
            _availabilityLog.Load();
            _recordedLog = RecordedBroadcastLog.CreateDefault();
            _recordedLog.Load();
            _settings = _settingsService.Load();
            // A corrupt file is not a first launch. The unreadable copy was moved to settings.json.bad.
            _isFirstRun = !_settingsService.HadPersistedSettings && !_settingsService.HadUnreadableSettings;
            if (_isFirstRun)
            {
                _settings.Muted = true;
                _settings.Paused = false;
            }

            // The install marker applies only when this user has no settings file yet.
            if (_settingsService.ConsumeNoFirstAvailableMarker())
            {
                _settings.AutoSwitchToFirstAvailable = false;
            }

            _settings.Volume = WallpaperHost.ClampVolume(_settings.Volume);
            _settings.MaxBrightness = WallpaperHost.ClampBrightness(_settings.MaxBrightness);
            _settings.QuietHoursStartMinutes = QuietHours.Normalize(_settings.QuietHoursStartMinutes);
            _settings.QuietHoursEndMinutes = QuietHours.Normalize(_settings.QuietHoursEndMinutes);
            _settings.WallpaperScreenDeviceNames ??= new List<string>();

            if (_settings.NoLiveStream)
            {
                _settings.LastUrl = null;
                _settings.SelectedStreamId = null;
                _channelIdHint = null;
            }
            else
            {
                var startupUrl = _catalogService.ResolveStartupUrl(_settings, out var matched);
                _settings.LastUrl = startupUrl;
                if (matched is not null)
                {
                    _settings.SelectedStreamId = matched.Id;
                    _channelIdHint = matched.ChannelId;
                }
                else
                {
                    _settings.SelectedStreamId = null;
                    _channelIdHint = null;
                }
            }

            if (_settings.ClearWebViewDataOnNextStart)
            {
                if (WebViewProfile.TryClearBrowserData(
                        WallpaperHost.WebViewUserDataFolder(),
                        LiveChatPolicy.UserDataFolder(),
                        out var cleared))
                {
                    AppLog.Info(cleared);
                    _settings.ClearWebViewDataOnNextStart = false;
                }
                else
                {
                    AppLog.Warn(cleared);
                }
            }

            _settingsService.Save(_settings);

            StartQuitSignalWatcher();

            _host = new WallpaperHost
            {
                ShowActivated = false
            };
            _host.PictureWaitStarted += (_, _) => OnPictureWaitStarted();
            _host.WebViewNeedsReload += (_, _) =>
            {
                // The host already coalesced severity. This only serializes the work.
                if (Interlocked.Exchange(ref _webViewRecoveryQueued, 1) != 0)
                {
                    return;
                }

                QueueUi(async () =>
                {
                    try
                    {
                        while (!_quitting && _host is not null && _host.TryConsumeRecoveryRequest(out var recreate))
                        {
                            await RecoverWebViewAndReloadAsync(recreate);
                        }
                    }
                    finally
                    {
                        Interlocked.Exchange(ref _webViewRecoveryQueued, 0);
                    }
                });
            };
            _host.NavigationFailedNeedsRetry += (_, _) =>
            {
                if (Interlocked.Exchange(ref _navFailRetryQueued, 1) != 0)
                {
                    return;
                }

                QueueUi(async () =>
                {
                    try
                    {
                        AppLog.Warn("Retrying stream navigation after a WebView2 load failure.");
                        // Do not reset the failure budget — otherwise a dead URL retries forever.
                        await NavigateCurrentAsync(force: true, resetFailureBudget: false);
                    }
                    finally
                    {
                        Interlocked.Exchange(ref _navFailRetryQueued, 0);
                    }
                });
            };
            // Construct before Show so SourceInitialized can parent the HWND before the first paint.
            _desktop = new DesktopWallpaper(_host);
            _host.RememberVolume(_settings.Volume);
            _host.RememberBrightness(_settings.MaxBrightness);
            _desktop.Place(CurrentWallpaperScreens());
            _host.Show();
            var attached = _desktop.Attach();
            AppLog.Info(attached
                ? "Wallpaper window attached behind desktop icons."
                : "Wallpaper window running without WorkerW attachment (see log).");

            SystemEvents.DisplaySettingsChanged += OnDisplaySettingsChanged;
            SystemEvents.SessionSwitch += OnSessionSwitch;

            _tray = new TrayIconService();
            _tray.UpdateVolume(_settings.Volume);
            _tray.UpdateBrightness(_settings.MaxBrightness);
            _tray.UpdateQuietHours(_settings.QuietHoursEnabled);
            _tray.UpdateSiteNightDim(_settings.DimAtSiteNight);
            _siteNightDimTimer = new System.Windows.Threading.DispatcherTimer
            {
                Interval = TimeSpan.FromMinutes(1)
            };
            _siteNightDimTimer.Tick += (_, _) => ApplyScheduledBrightness();
            _siteNightDimTimer.Start();
            ApplyScheduledBrightness();
            ApplyWallpaperScreens();
            PublishAvailabilityMenu();
            ApplyAutoFirstAvailableAtStartup();
            RefreshTrayStatus();
            _tray.SetUrlRequested += (_, _) => QueueUi(ShowSetUrlDialogAsync);
            _tray.PickStreamRequested += (_, _) => QueueUi(ShowCatalogPickerAsync);
            _tray.CatalogStreamSelected += (_, stream) => QueueUi(() => ApplyCatalogStreamAsync(stream));
            _tray.NextLiveStreamRequested += (_, _) => QueueUi(PlayNextLiveStreamAsync);
            _tray.NoLiveStreamRequested += (_, _) => QueueUi(ClearLiveStreamAsync);
            _tray.FirstAvailableRequested += (_, _) => QueueUi(SwitchToFirstAvailableAsync);
            _tray.AutoFirstAvailableToggled += (_, _) => QueueUi(ToggleAutoFirstAvailableAsync);
            _tray.ClearWebViewDataToggled += (_, _) => QueueUi(ToggleClearWebViewDataAsync);
            _tray.LiveChatToggled += (_, _) => QueueUi(ToggleLiveChatAsync);
            _tray.UpdateLiveChat(false);
            _tray.MuteToggled += (_, _) => QueueUi(ToggleMuteAsync);
            _tray.VolumeChanging += (_, volume) => QueueUi(() => PreviewVolumeAsync(volume));
            _tray.VolumeChanged += (_, volume) => QueueUi(() => CommitVolumeAsync(volume));
            _tray.BrightnessChanging += (_, brightness) => QueueUi(() => PreviewBrightnessAsync(brightness));
            _tray.BrightnessChanged += (_, brightness) => QueueUi(() => CommitBrightnessAsync(brightness));
            _tray.QuietHoursRequested += (_, _) => QueueUi(ShowQuietHoursAsync);
            _tray.SiteNightDimToggled += (_, _) => QueueUi(ToggleSiteNightDimAsync);
            _tray.UpdateCheckRequested += (_, _) => QueueUi(ShowUpdateCheckAsync);
            _tray.WallpaperScreensChanged += (_, choice) => QueueUi(() => SetWallpaperScreensAsync(choice));
            _tray.DonateRequested += (_, _) => QueueUi(OpenDonationAsync);
            _tray.AboutProjectRequested += (_, _) => QueueUi(OpenAboutProjectAsync);
            _tray.UnexpectedDonationHostsToggled += (_, _) => QueueUi(ToggleUnexpectedDonationHostsAsync);
            _tray.UpdateUnexpectedDonationHosts(_settings.AllowUnexpectedDonationHosts);
            _tray.PauseToggled += (_, _) => QueueUi(TogglePauseAsync);
            _tray.ChecksRequested += (_, _) => QueueUi(() =>
            {
                ShowChecksWindow();
                return Task.CompletedTask;
            });
            _tray.TransportRequested += (_, _) => QueueUi(() =>
            {
                ShowTransportWindow();
                return Task.CompletedTask;
            });
            _tray.UnavailableNoticeToggled += (_, _) => QueueUi(ToggleUnavailableNoticeAsync);
            _tray.ReloadRequested += (_, _) => QueueUi(ReloadAsync);
            _tray.AboutRequested += (_, _) => QueueUi(ShowAboutDialog);
            _tray.QuitRequested += (_, _) => QueueUi(QuitAsync, isQuit: true);
            _trayPointer = TrayPointerWindow.TryShow();

            await NavigateCurrentAsync(force: true);
            StartLiveFollowTimer();
            StartCatalogAvailabilityTimer();
            StartRecordedBroadcastTimer();
            StartForegroundDemandTimer();
            _host?.YieldFocusToDesktop();
            RefreshTrayStatus();

            if (_isFirstRun)
            {
                var name = ResolveCurrentStreamName();
                var attachHint = attached
                    ? string.Empty
                    : " Desktop icons stay clickable if attach fell back to a top-level window; use tray Quit if the desktop looks wrong.";
                _tray.ShowInfo(
                    AppVersion.ProductName,
                    $"Running from the tray. Playing {name} (muted). Click the tray icon for controls.{attachHint}");
            }
        }
        catch (Exception ex)
        {
            AppLog.Error("Startup failed.", ex);
            try
            {
                _tray?.ShowInfo(
                    AppVersion.ProductName,
                    "Startup failed. Check %AppData%\\ActiveWallpaperAppForLivestreams\\app.log. If the Microsoft Edge WebView2 Runtime is missing, install it from https://developer.microsoft.com/microsoft-edge/webview2/");
            }
            catch
            {
                // ignore
            }

            // Avoid an orphan wallpaper window with no tray/quit path.
            try
            {
                await QuitAsync();
            }
            catch (Exception quitEx)
            {
                AppLog.Warn($"Startup failure cleanup: {quitEx.Message}");
                try { Shutdown(); } catch { /* ignore */ }
            }
        }
    }

    /// <summary>Quit must still run while a dialog is open. Every other tray action would nest inside ShowDialog.</summary>
    internal static bool ShouldAcceptTrayAction(bool dialogOpen, bool isQuit) =>
        isQuit || !dialogOpen;

    private void QueueUi(Func<Task> action, bool isQuit = false)
    {
        _ = Dispatcher.InvokeAsync(async () =>
        {
            if (_quitting)
            {
                return;
            }

            if (!ShouldAcceptTrayAction(Volatile.Read(ref _dialogOpen) != 0, isQuit))
            {
                AppLog.Info("Ignoring a tray action while a dialog is open.");
                return;
            }

            try
            {
                await action();
            }
            catch (Exception ex)
            {
                AppLog.Error("Tray/UI action failed.", ex);
            }
        });
    }

    private void QueueUi(Action action) => QueueUi(() =>
    {
        action();
        return Task.CompletedTask;
    });

    private void OnDisplaySettingsChanged(object? sender, EventArgs e)
    {
        _ = Dispatcher.InvokeAsync(() =>
        {
            if (_quitting)
            {
                return;
            }

            try
            {
                ApplyWallpaperScreens();
                _desktop?.EnsureAttached("display-change");
            }
            catch (Exception ex)
            {
                AppLog.Warn($"DisplaySettingsChanged handler: {ex.Message}");
            }
        });
    }

    private void OnSessionSwitch(object sender, SessionSwitchEventArgs e)
    {
        _ = Dispatcher.InvokeAsync(async () =>
        {
            if (_quitting || _host is null)
            {
                return;
            }

            if (e.Reason is SessionSwitchReason.SessionLock or SessionSwitchReason.ConsoleDisconnect)
            {
                _sessionLocked = true;
                AppLog.Info($"Session {e.Reason}: suspending WebView2.");
            }
            else if (e.Reason is SessionSwitchReason.SessionUnlock or SessionSwitchReason.ConsoleConnect)
            {
                _sessionLocked = false;
                AppLog.Info($"Session {e.Reason}: resuming WebView2 unless a fullscreen app is in front.");
            }
            else
            {
                return;
            }

            await SyncPlaybackHoldAsync("session");
            RefreshTrayStatus();
        });
    }

    private void StartForegroundDemandTimer()
    {
        if (_foregroundDemandTimer is not null)
        {
            return;
        }

        _foregroundDemandTimer = new System.Windows.Threading.DispatcherTimer
        {
            Interval = ForegroundDemand.PollInterval
        };
        _foregroundDemandTimer.Tick += (_, _) => OnForegroundDemandTick();
        _foregroundDemandTimer.Start();
        var quietChanged = NoteQuietHoursChange();
        if (quietChanged)
        {
            _ = SyncPlaybackHoldAsync(_quietHold ? "quiet-hours" : "quiet-hours-end");
            RefreshTrayStatus();
        }

        // Starting during quiet hours only catches up. It does not announce a change the user did not just see.
        if (QuietHours.ShouldAnnounce(initialSample: true, quietChanged))
        {
            AnnounceQuietHours();
        }
    }

    private void OnForegroundDemandTick()
    {
        if (_quitting || _host is null || _foregroundDemandTimer is null)
        {
            return;
        }

        var demanding = ForegroundDemand.IsHighDemand(ForegroundDemand.Sample());
        _demandStreak = ForegroundDemand.NextStreak(_demandStreak, demanding);
        var hold = ForegroundDemand.HoldAfterSample(_demandHold, _demandStreak);
        var gameChanged = hold != _demandHold;
        if (gameChanged)
        {
            _demandHold = hold;
            AppLog.Info(hold
                ? "Fullscreen app in front; suspending the livestream."
                : "Fullscreen app left; resuming the livestream.");
        }

        var quietChanged = NoteQuietHoursChange();
        if (!gameChanged && !quietChanged)
        {
            return;
        }

        _ = SyncPlaybackHoldAsync(gameChanged
            ? (hold ? "fullscreen" : "desktop")
            : (_quietHold ? "quiet-hours" : "quiet-hours-end"));
        RefreshTrayStatus();
        if (QuietHours.ShouldAnnounce(initialSample: false, quietChanged))
        {
            AnnounceQuietHours();
        }
    }

    private bool NoteQuietHoursChange()
    {
        var quiet = QuietHours.IsQuiet(
            _settings.QuietHoursEnabled,
            _settings.QuietHoursStartMinutes,
            _settings.QuietHoursEndMinutes,
            DateTime.Now.TimeOfDay);
        if (quiet == _quietHold)
        {
            return false;
        }

        _quietHold = quiet;
        AppLog.Info(quiet
            ? "Quiet hours started; suspending the livestream."
            : "Quiet hours ended; resuming the livestream.");
        return true;
    }

    private void AnnounceQuietHours()
    {
        _tray?.ShowQuietHoursNotice(QuietHours.NoticeBody(
            _quietHold,
            _settings.QuietHoursEndMinutes,
            CurrentHold(),
            _settings.Paused,
            _settings.NoLiveStream));
    }

    /// <summary>
    /// Suspends the player while the session is locked, a fullscreen app is in front, or quiet hours are on.
    /// The tray app keeps running. The user's pause setting is left as it was.
    /// </summary>
    private async Task SyncPlaybackHoldAsync(string reason)
    {
        if (_quitting || _host is null)
        {
            return;
        }

        await _navLock.WaitAsync();
        try
        {
            if (_quitting || _host is null)
            {
                return;
            }

            var hold = _sessionLocked || _demandHold || _quietHold;
            if (hold == _playbackHeld)
            {
                return;
            }

            if (hold)
            {
                _playbackHeld = true;
                await _host.TrySuspendAsync();
                if (_liveChatWindow is not null)
                {
                    await _liveChatWindow.SetPlaybackHeldAsync(true);
                }
            }
            else
            {
                await _host.ResumeAsync();
                _desktop?.EnsureAttached(reason);
                if (_liveChatWindow is not null && _liveChatVisible)
                {
                    await _liveChatWindow.SetPlaybackHeldAsync(false);
                }
            }

            if (!hold)
            {
                _playbackHeld = false;
            }
        }
        catch (Exception ex)
        {
            AppLog.Error("Playback hold failed.", ex);
        }
        finally
        {
            _navLock.Release();
        }
    }

    private async Task ShowFindingPageAsync()
    {
        if (_quitting || _host is null)
        {
            return;
        }

        var name = ResolveCurrentStreamName();
        var estimate = StreamLoadProgress.EstimateFor(StreamLoadProgress.Phase.FindingBroadcast, TimeSpan.Zero, name);
        var loadId = _host.MintLoadingId();
        var started = false;
        await _navLock.WaitAsync();
        try
        {
            if (_quitting || _host is null)
            {
                return;
            }

            if (_settings.NoLiveStream)
            {
                _showingUnavailableDesktop = false;
                EndLoad();
                await NavigateBlankUnderLockAsync(force: true);
                return;
            }

            started = await _host.NavigateAsync(
                YouTubeUrlHelper.PlayerShellLoadingUrl(estimate.Message, estimate.Percent, loadId),
                _settings.Muted,
                _settings.Paused,
                force: true,
                resetFailureBudget: false);
        }
        finally
        {
            _navLock.Release();
        }

        if (started)
        {
            _workingPlayback = false;
            BeginLoad(StreamLoadProgress.Phase.FindingBroadcast, name);
        }
    }

    private void BeginLoad(StreamLoadProgress.Phase phase, string? name)
    {
        _loadGeneration++;
        _loadActive = true;
        _loadPhase = phase;
        _loadName = name;
        _loadPhaseStartedUtc = DateTime.UtcNow;
        _loadTimer ??= new System.Windows.Threading.DispatcherTimer
        {
            Interval = StreamLoadProgress.SampleInterval
        };
        _loadTimer.Tick -= OnLoadTick;
        _loadTimer.Tick += OnLoadTick;
        _loadTimer.Start();
    }

    private void AdvanceLoad(StreamLoadProgress.Phase phase)
    {
        if (!_loadActive || _loadPhase == phase)
        {
            return;
        }

        _loadPhase = phase;
        _loadPhaseStartedUtc = DateTime.UtcNow;
    }

    private void EnsureOpeningPhase(string? name)
    {
        if (!_loadActive)
        {
            BeginLoad(StreamLoadProgress.Phase.OpeningPlayer, name);
            return;
        }

        if (_loadPhase == StreamLoadProgress.Phase.FindingBroadcast)
        {
            AdvanceLoad(StreamLoadProgress.Phase.OpeningPlayer);
        }
    }

    private void OnPictureWaitStarted()
    {
        if (_quitting)
        {
            return;
        }

        if (!_loadActive)
        {
            BeginLoad(StreamLoadProgress.Phase.WaitingForPicture, ResolveCurrentStreamName());
            return;
        }

        AdvanceLoad(StreamLoadProgress.Phase.WaitingForPicture);
    }

    private void EndLoad()
    {
        _loadActive = false;
        _loadTimer?.Stop();
    }

    private async void OnLoadTick(object? sender, EventArgs e)
    {
        if (_quitting || _host is null || !_loadActive)
        {
            EndLoad();
            return;
        }

        var generation = _loadGeneration;
        var estimate = StreamLoadProgress.EstimateFor(
            _loadPhase,
            DateTime.UtcNow - _loadPhaseStartedUtc,
            _loadName);
        var ready = await _host.UpdateLoadingAsync(estimate.Message, estimate.Percent);
        if (generation != _loadGeneration || !_loadActive)
        {
            return;
        }

        if (ready)
        {
            _host.ReleaseHeldPicture();
            EndLoad();
        }
    }

    private async Task NavigateCurrentAsync(
        bool force = false,
        bool resetFailureBudget = true,
        string? justFoundVideoId = null,
        string? justFoundChannelId = null,
        YouTubeUrlHelper.LiveBroadcastLookup? preparedLookup = null,
        string? preparedChannelId = null)
    {
        if (_host is null || _settingsService is null || _quitting)
        {
            return;
        }

        if (force)
        {
            _transportSample = default;
            PushTransportState();
        }

        if (_settings.NoLiveStream)
        {
            await StopForNoLiveStreamAsync();
            return;
        }

        // The document fetch stays outside the navigation lock. Quit waits less time than that
        // fetch, and mute/pause need the same lock.
        var requestedUrl = NavigationRequestUrl(_settings.LastUrl);
        var requestedHint = _channelIdHint;
        var lookupChannel = PreviewLiveLookupChannel(requestedUrl, requestedHint);
        YouTubeUrlHelper.LiveBroadcastLookup? lookup = null;
        string? lookupChannelId = null;
        if (YouTubeUrlHelper.CanUsePreparedLiveLookup(lookupChannel, preparedChannelId, preparedLookup.HasValue))
        {
            lookup = preparedLookup;
            lookupChannelId = preparedChannelId;
        }
        else if (!string.IsNullOrEmpty(lookupChannel))
        {
            if (_settings.NoLiveStream)
            {
                await StopForNoLiveStreamAsync();
                return;
            }

            await ShowFindingPageAsync();
            if (_quitting || _host is null || _settingsService is null)
            {
                return;
            }

            if (_settings.NoLiveStream)
            {
                await StopForNoLiveStreamAsync();
                return;
            }

            lookup = await YouTubeUrlHelper.LookupActiveLiveBroadcastAsync(lookupChannel, _liveLookupCts.Token);
            lookupChannelId = lookupChannel;
        }

        if (_quitting || _host is null || _settingsService is null)
        {
            return;
        }

        if (_settings.NoLiveStream)
        {
            await StopForNoLiveStreamAsync();
            return;
        }

        if (YouTubeUrlHelper.IsStaleNavigationRequest(
                requestedUrl,
                requestedHint,
                NavigationRequestUrl(_settings.LastUrl),
                _channelIdHint))
        {
            AppLog.Info("Skipping a stream resolve that finished after the selection changed.");
            return;
        }

        await _navLock.WaitAsync();
        try
        {
            if (_quitting || _host is null || _settingsService is null)
            {
                return;
            }

            if (_settings.NoLiveStream)
            {
                _showingUnavailableDesktop = false;
                EndLoad();
                await NavigateBlankUnderLockAsync(force: true);
                return;
            }

            if (YouTubeUrlHelper.IsStaleNavigationRequest(
                    requestedUrl,
                    requestedHint,
                    NavigationRequestUrl(_settings.LastUrl),
                    _channelIdHint))
            {
                AppLog.Info("Skipping a stream resolve that finished after the selection changed.");
                return;
            }

            await NavigateCurrentUnderLockAsync(
                force,
                resetFailureBudget,
                justFoundVideoId,
                justFoundChannelId,
                lookup,
                lookupChannelId);
        }
        finally
        {
            _navLock.Release();
        }
    }

    private string? PreviewLiveLookupChannel(string url, string? channelIdHint)
    {
        var channel = YouTubeUrlHelper.ChannelIdForLiveLookup(url, channelIdHint, _settings.Muted, _settings.Paused);
        if (channel is not null
            || YouTubeUrlHelper.TryResolve(url, _settings.Muted, channelIdHint, out _, out _, _settings.Paused))
        {
            return channel;
        }

        var fallback = _catalogService?.GetDefaultStream();
        return YouTubeUrlHelper.ChannelIdForLiveLookup(
            fallback?.Url ?? StreamCatalogService.DefaultLiveUrl,
            fallback?.ChannelId,
            _settings.Muted,
            _settings.Paused);
    }

    private static string NavigationRequestUrl(string? lastUrl) =>
        string.IsNullOrWhiteSpace(lastUrl) ? StreamCatalogService.DefaultLiveUrl : lastUrl!;

    private async Task NavigateCurrentUnderLockAsync(
        bool force,
        bool resetFailureBudget,
        string? justFoundVideoId,
        string? justFoundChannelId,
        YouTubeUrlHelper.LiveBroadcastLookup? preparedLookup,
        string? preparedChannelId)
    {
        if (_host is null || _settingsService is null || _quitting)
        {
            return;
        }

        if (_settings.NoLiveStream)
        {
            await NavigateBlankUnderLockAsync(force: true);
            return;
        }

        var url = NavigationRequestUrl(_settings.LastUrl);

        if (!YouTubeUrlHelper.TryResolve(url, _settings.Muted, _channelIdHint, out var target, out var error, _settings.Paused))
        {
            AppLog.Warn($"Invalid current URL ({error}); falling back to default Dustups Ranch (Sierra Blanca, TX, USA) live.");
            var fallback = _catalogService?.GetDefaultStream();
            url = fallback?.Url ?? StreamCatalogService.DefaultLiveUrl;
            _settings.LastUrl = url;
            _settings.SelectedStreamId = fallback?.Id;
            _channelIdHint = fallback?.ChannelId;
            _settingsService.Save(_settings);
            if (!YouTubeUrlHelper.TryResolve(url, _settings.Muted, _channelIdHint, out target, out error, _settings.Paused))
            {
                AppLog.Error($"Default URL also failed to resolve: {error}");
                return;
            }
        }

        if (string.Equals(target.Kind, "channel-live-embed", StringComparison.Ordinal))
        {
            var channelId = YouTubeUrlHelper.ExtractEmbedChannelId(target.Url) ?? _channelIdHint;
            var continuing = !string.IsNullOrEmpty(channelId)
                && string.Equals(channelId, _followedChannelId, StringComparison.Ordinal);
            var previousVideoId = continuing ? _followedVideoId : null;
            _followedChannelId = string.IsNullOrEmpty(channelId) ? null : channelId;

            YouTubeUrlHelper.LiveBroadcastLookup lookup;
            if (preparedLookup is { } ready
                && YouTubeUrlHelper.CanUsePreparedLiveLookup(channelId, preparedChannelId, hasPrepared: true))
            {
                lookup = ready;
            }
            else
            {
                AppLog.Warn($"Live lookup for channel {channelId} was not ready before the navigation lock; fetching while the lock is held.");
                lookup = await YouTubeUrlHelper.LookupActiveLiveBroadcastAsync(channelId, _liveLookupCts.Token);
            }

            if (lookup.Completed && !string.IsNullOrEmpty(channelId))
            {
                RememberChannelCheck(channelId, lookup.VideoId);
            }

            var playbackId = YouTubeUrlHelper.ChooseFollowedBroadcastVideoId(
                lookup,
                previousVideoId,
                channelId,
                justFoundChannelId,
                justFoundVideoId);
            if (playbackId is not null && TryResolveVideo(playbackId, out var liveTarget))
            {
                if (lookup.Completed && string.Equals(lookup.VideoId, playbackId, StringComparison.Ordinal))
                {
                    AppLog.Info($"Channel {channelId} is live as video {lookup.VideoId}.");
                }
                else if (string.Equals(playbackId, previousVideoId, StringComparison.Ordinal))
                {
                    AppLog.Info($"Live lookup failed for channel {channelId}; keeping video {previousVideoId}.");
                }
                else
                {
                    AppLog.Info($"Live lookup failed for channel {channelId}; playing the broadcast just found ({playbackId}).");
                }

                _followedVideoId = playbackId;
                target = liveTarget;
            }
            else if (lookup.Completed)
            {
                _followedVideoId = null;
                var unavailableMessage = YouTubeUrlHelper.UnavailableStreamMessage(ResolveCurrentStreamName());
                var followUp = CurrentUnavailableFollowUp(remember: true);
                var page = YouTubeUrlHelper.DesktopUnavailablePage(
                    _settings.ShowUnavailableNotice,
                    ResolveCurrentStreamName(),
                    followUp);
                AppLog.Info(_settings.ShowUnavailableNotice
                    ? $"No active broadcast found for channel {channelId}; {unavailableMessage}"
                    : $"No active broadcast found for channel {channelId}; desktop message is hidden.");
                target = new YouTubeUrlHelper.EmbedTarget(
                    page,
                    IsOfficialEmbed: false,
                    Kind: "unavailable-notice");
            }
            else
            {
                _followedVideoId = null;
                AppLog.Info($"Live lookup failed for channel {channelId}; using the live embed.");
            }
        }
        else if (string.Equals(target.Kind, "video-embed", StringComparison.Ordinal)
            && YouTubeUrlHelper.IsDustupsRanchChannel(_channelIdHint)
            && Uri.TryCreate(url, UriKind.Absolute, out var fixedUri)
            && YouTubeUrlHelper.TryExtractVideoId(fixedUri, out var fixedVideoId))
        {
            _followedChannelId = null;
            _followedVideoId = null;
            var preferred = await YouTubeUrlHelper.TryPreferLandscapeDustupsLiveAsync(
                _channelIdHint,
                fixedVideoId,
                _liveLookupCts.Token);
            if (preferred is not null
                && !string.Equals(preferred, fixedVideoId, StringComparison.Ordinal)
                && TryResolveVideo(preferred, out var landscapeTarget))
            {
                AppLog.Info(
                    $"Dustups live {fixedVideoId} is portrait; playing landscape live {preferred}.");
                _followedChannelId = _channelIdHint;
                _followedVideoId = preferred;
                target = landscapeTarget;
            }
        }
        else
        {
            _followedChannelId = null;
            _followedVideoId = null;
        }

        if (!YouTubeUrlHelper.IsAllowedWebViewNavigation(target.Url))
        {
            AppLog.Error($"Resolved target failed WebView allowlist: {YouTubeUrlHelper.HostForLog(target.Url)}");
            return;
        }

        if (_quitting || _host is null)
        {
            return;
        }

        AppLog.Info($"Resolved playback target kind={target.Kind}, officialEmbed={target.IsOfficialEmbed}");
        _showingUnavailableDesktop = string.Equals(target.Kind, "unavailable-notice", StringComparison.Ordinal);
        var streamUnavailableMessage = _showingUnavailableDesktop || !_settings.ShowUnavailableNotice
            ? null
            : YouTubeUrlHelper.UnavailableStreamMessage(ResolveCurrentStreamName());
        string? loadingMessage = null;
        int? loadingPercent = null;
        var wasLoading = _loadActive;
        if (_showingUnavailableDesktop)
        {
            EndLoad();
        }
        else if (YouTubeUrlHelper.ShouldUsePlayerShell(target.Url))
        {
            EnsureOpeningPhase(ResolveCurrentStreamName());
            var opening = StreamLoadProgress.EstimateFor(StreamLoadProgress.Phase.OpeningPlayer, TimeSpan.Zero, _loadName);
            loadingMessage = opening.Message;
            loadingPercent = opening.Percent;
        }

        var started = await _host.NavigateAsync(
            target.Url,
            _settings.Muted,
            _settings.Paused,
            force,
            resetFailureBudget,
            streamUnavailableMessage,
            loadingMessage,
            loadingPercent,
            streamUnavailableMessage is null ? null : CurrentUnavailableFollowUp(remember: true));
        if (started)
        {
            _workingPlayback = !_showingUnavailableDesktop && YouTubeUrlHelper.ShouldUsePlayerShell(target.Url);
        }

        SyncLiveChat();

        if (!started && !wasLoading)
        {
            EndLoad();
        }

        bool TryResolveVideo(string videoId, out YouTubeUrlHelper.EmbedTarget resolved) =>
            YouTubeUrlHelper.TryResolve(
                "https://www.youtube.com/watch?v=" + videoId,
                _settings.Muted,
                channelIdHint: null,
                out resolved,
                out _,
                _settings.Paused);
    }

    private void RebuildCatalogMenu()
    {
        if (_catalogService is null || _tray is null)
        {
            return;
        }

        _availabilityMenuBuilt = true;
        _menuBuiltDuringSweep = _catalogSweepRunning;
        var (firstAvailableEnabled, firstAvailableToolTip) = DescribeFirstAvailableOffer();
        _tray.RebuildCatalogMenu(
            _catalogService.FamilyFriendlyCategories,
            _settings.SelectedStreamId,
            _streamAvailability,
            MenuShowsCheckInProgress(),
            CurrentRecordedMenu(),
            SelectedRecordingUrl(),
            _settings.NoLiveStream,
            firstAvailableEnabled,
            firstAvailableToolTip,
            _settings.RecentStreamIds);
        // A rebuild that waits for the menu to close still leaves the command clickable.
        _tray.SetFirstAvailableOffer(firstAvailableEnabled, firstAvailableToolTip);
    }

    private async Task StopForNoLiveStreamAsync()
    {
        _followedChannelId = null;
        _followedVideoId = null;
        _showingUnavailableDesktop = false;
        EndLoad();
        await ShowBlankDesktopAsync(force: true);
    }

    private async Task ShowBlankDesktopAsync(bool force)
    {
        if (_host is null || _quitting)
        {
            return;
        }

        await _navLock.WaitAsync();
        try
        {
            // A stream picked while this blank navigation waited must stay on screen.
            if (!_settings.NoLiveStream)
            {
                return;
            }

            await NavigateBlankUnderLockAsync(force);
        }
        finally
        {
            _navLock.Release();
        }
    }

    private async Task NavigateBlankUnderLockAsync(bool force)
    {
        if (_quitting || _host is null)
        {
            return;
        }

        _workingPlayback = false;
        await _host.NavigateAsync(
            YouTubeUrlHelper.PlayerShellBlankUrl,
            _settings.Muted,
            _settings.Paused,
            force);
        SyncLiveChat();
    }

    private async Task ClearLiveStreamAsync()
    {
        if (_quitting || _settingsService is null)
        {
            return;
        }

        CancelAwaitingFirstAvailable();
        BumpSwitchGeneration();
        _workingPlayback = false;
        _settings.NoLiveStream = true;
        _settings.LastUrl = null;
        _settings.SelectedStreamId = null;
        _channelIdHint = null;
        _followedChannelId = null;
        _followedVideoId = null;
        _showingUnavailableDesktop = false;
        _settingsService.Save(_settings);
        EndLoad();
        RebuildCatalogMenu();
        RefreshTrayStatus();
        await NavigateCurrentAsync(force: true);
        _host?.YieldFocusToDesktop();
    }

    private RecordedBroadcasts.Menu CurrentRecordedMenu() =>
        RecordedBroadcasts.ToMenu(
            RecordedChannels(),
            channelId => _recordedLog?.Find(channelId));

    private IReadOnlyList<RecordedBroadcasts.ChannelSlot> RecordedChannels() =>
        _catalogService is null
            ? Array.Empty<RecordedBroadcasts.ChannelSlot>()
            : RecordedBroadcasts.DistinctChannels(_catalogService.FamilyFriendlyCategories);

    private string? SelectedRecordingUrl() =>
        string.IsNullOrWhiteSpace(_settings.SelectedStreamId) ? _settings.LastUrl : null;

    /// <summary>
    /// A saved link counts as the playing recording only when its channel is still on the Pre-recorded menu.
    /// </summary>
    private string? FindPlayingRecordingTitle()
    {
        if (_recordedLog is null)
        {
            return null;
        }

        var eligible = new HashSet<string>(StringComparer.Ordinal);
        foreach (var channel in RecordedChannels())
        {
            eligible.Add(channel.ChannelId);
        }

        return _recordedLog.FindTitle(_settings.LastUrl, eligible);
    }

    /// <summary>
    /// Live now gains a stream when that stream's check finishes. The sweep keeps going,
    /// and an open tray menu keeps its rows until it closes.
    /// </summary>
    private void StartCatalogAvailabilityTimer()
    {
        if (_catalogAvailabilityTimer is not null || _catalogService is null)
        {
            return;
        }

        _catalogProbeCts = new CancellationTokenSource();
        _catalogAvailabilityTimer = new System.Windows.Threading.DispatcherTimer();
        _catalogAvailabilityTimer.Tick += (_, _) =>
        {
            if (_quitting || _catalogAvailabilityTimer is null)
            {
                return;
            }

            _catalogAvailabilityTimer.Stop();
            _ = RunScheduledCatalogProbeAsync();
        };
        ArmCatalogProbe(startup: true);
    }

    private void ArmCatalogProbe(bool startup)
    {
        if (_quitting || _catalogAvailabilityTimer is null || _catalogService is null || _availabilityLog is null)
        {
            return;
        }

        var delay = CatalogAvailability.DelayUntilNextProbe(
            startup,
            CatalogStreams(),
            _availabilityLog.Find,
            DateTimeOffset.UtcNow);
        if (delay < TimeSpan.FromMilliseconds(1))
        {
            delay = TimeSpan.FromMilliseconds(1);
        }

        _catalogAvailabilityTimer.Interval = delay;
        _catalogAvailabilityTimer.Start();
        _checkProgress.Write(CheckProgressLog.NextCheckMessage(delay, DateTime.Now));
    }

    private void StartRecordedBroadcastTimer()
    {
        if (_recordedBroadcastTimer is not null || _catalogService is null || _recordedLog is null)
        {
            return;
        }

        _recordedBroadcastTimer = new System.Windows.Threading.DispatcherTimer
        {
            Interval = RecordedBroadcasts.InitialDelay
        };
        _recordedBroadcastTimer.Tick += (_, _) =>
        {
            if (_quitting || _recordedBroadcastTimer is null)
            {
                return;
            }

            _recordedBroadcastTimer.Interval = RecordedBroadcasts.LookupGap;
            if (Volatile.Read(ref _catalogProbeBusy) != 0 || _catalogSweepRunning)
            {
                return;
            }

            _ = RefreshDueRecordedListAsync(_liveLookupCts.Token);
        };
        _recordedBroadcastTimer.Start();
    }

    /// <summary>
    /// Fetches the Dustups Ranch Streams page when that list is due, writes one progress-log line,
    /// and rebuilds the tray menu when the saved videos change. Safe to call from the catalog sweep:
    /// the timer is the one that skips while that sweep is busy.
    /// </summary>
    private async Task RefreshDueRecordedListAsync(CancellationToken cancellationToken)
    {
        if (_quitting || _recordedLog is null || cancellationToken.IsCancellationRequested)
        {
            return;
        }

        if (Interlocked.Exchange(ref _recordedBusy, 1) != 0)
        {
            return;
        }

        try
        {
            var next = RecordedBroadcasts.ChooseNext(RecordedChannels(), _recordedLog.Find, DateTimeOffset.UtcNow);
            if (next is not { } channel)
            {
                return;
            }

            AppLog.Info($"Pre-recorded list: checking {channel.Name}.");
            var html = await YouTubeUrlHelper.TryFetchDocumentAsync(
                RecordedBroadcasts.StreamsPageUrl(channel.ChannelId),
                cancellationToken);
            if (_quitting || cancellationToken.IsCancellationRequested)
            {
                return;
            }

            var parsed = RecordedBroadcasts.Read(html);
            if (!parsed.Completed)
            {
                _recordedLog.RecordFailure(channel.ChannelId, DateTimeOffset.UtcNow);
                AppLog.Info($"Pre-recorded list: {channel.Name} could not be checked.");
                _checkProgress.Write(CheckProgressLog.FormatRecordingList(channel.Name, completed: false, videoCount: 0));
                return;
            }

            var listChanged = _recordedLog.Record(channel.ChannelId, parsed.Videos, DateTimeOffset.UtcNow);
            var singleTitle = parsed.Videos.Count == 1 ? parsed.Videos[0].Title : null;
            AppLog.Info($"Pre-recorded list: {channel.Name} has {parsed.Videos.Count} completed livestreams.");
            _checkProgress.Write(CheckProgressLog.FormatRecordingList(
                channel.Name,
                completed: true,
                parsed.Videos.Count,
                singleTitle));
            if (listChanged)
            {
                RebuildCatalogMenu();
            }
        }
        catch (OperationCanceledException)
        {
            // Quit cancelled the check.
        }
        catch (Exception ex)
        {
            AppLog.Error("Pre-recorded list check failed.", ex);
            _checkProgress.Write(CheckProgressLog.FormatRecordingList(null, completed: false, videoCount: 0));
        }
        finally
        {
            Interlocked.Exchange(ref _recordedBusy, 0);
        }
    }

    private async Task RunScheduledCatalogProbeAsync()
    {
        try
        {
            if (CatalogAvailability.ShouldPauseCatalogChecks(_sessionLocked, _demandHold))
            {
                return;
            }

            await ProbeCatalogAvailabilityAsync().ConfigureAwait(true);
        }
        finally
        {
            if (CatalogAvailability.ShouldPauseCatalogChecks(_sessionLocked, _demandHold))
            {
                ArmPausedCatalogProbe();
            }
            else
            {
                ArmCatalogProbe(startup: false);
            }
        }
    }

    private void ArmPausedCatalogProbe()
    {
        if (_quitting || _catalogAvailabilityTimer is null)
        {
            return;
        }

        _catalogAvailabilityTimer.Interval = CatalogAvailability.PausedCheckRetry;
        _catalogAvailabilityTimer.Start();
    }

    private async Task ProbeCatalogAvailabilityAsync()
    {
        if (_quitting || _catalogService is null || _availabilityLog is null || Interlocked.Exchange(ref _catalogProbeBusy, 1) != 0)
        {
            return;
        }

        try
        {
            var streams = CatalogStreams();
            var now = DateTimeOffset.UtcNow;
            var priorityLiveIds = PriorityLiveIds();
            var due = CatalogAvailability.OrderDueStreams(
                streams,
                _availabilityLog.Find,
                now,
                priorityLiveIds: priorityLiveIds);
            var groups = CatalogAvailability.SplitPriority(due, priorityLiveIds);
            var token = _catalogProbeCts?.Token ?? CancellationToken.None;
            var livestreams = groups.Priority.Count + groups.Others.Count;
            _checkProgress.SetSweepSummary(CatalogAvailability.FormatSweepSummary(livestreams));
            // The selected or queued livestream is probed first. The Dustups Ranch pre-recorded
            // list is fetched next, which is what inserts that video into the tray menu. The
            // other livestreams follow and are the list the progress window counts.
            _catalogSweepRunning = true;
            PublishAvailabilityMenu();
            var answers = new Dictionary<string, bool>(StringComparer.OrdinalIgnoreCase);
            try
            {
                if (groups.Priority.Count > 0)
                {
                    var first = await CatalogAvailability.ProbeAsync(
                        groups.Priority,
                        token,
                        RecordProbeResult,
                        ReportUnchecked).ConfigureAwait(true);
                    CopyAnswers(answers, first);
                }

                if (_quitting || token.IsCancellationRequested)
                {
                    _checkProgress.Write(CheckProgressLog.CheckStoppedMessage);
                    return;
                }

                NoteFreshPriorityLives(streams, priorityLiveIds, groups.Priority);
                await RefreshDueRecordedListAsync(token).ConfigureAwait(true);
                if (_quitting || token.IsCancellationRequested)
                {
                    _checkProgress.Write(CheckProgressLog.CheckStoppedMessage);
                    return;
                }

                if (groups.Others.Count == 0 && groups.Priority.Count == 0)
                {
                    _catalogSweepRunning = false;
                    AppLog.Info("Catalog availability: no streams are due for a check.");
                    _checkProgress.SetSweepSummary(CatalogAvailability.FormatSweepSummary(0));
                    _checkProgress.Write(CheckProgressLog.NoStreamsDueMessage);
                    FinishCatalogSweep(failed: false);
                    PublishAvailabilityMenu();
                    return;
                }

                if (groups.Others.Count > 0)
                {
                    var summary = CatalogAvailability.FormatSweepSummary(groups.Others.Count);
                    AppLog.Info($"Catalog availability: {summary} Other livestreams follow the selected stream and the pre-recorded list.");
                    _checkProgress.SetSweepSummary(summary);
                    _checkProgress.Write(CatalogAvailability.FormatSweepLogLine(groups.Others.Count));
                    var rest = await CatalogAvailability.ProbeAsync(
                        groups.Others,
                        token,
                        RecordProbeResult,
                        ReportUnchecked).ConfigureAwait(true);
                    CopyAnswers(answers, rest);
                }
            }
            finally
            {
                _catalogSweepRunning = false;
                _availabilityLog?.Flush();
            }

            if (_quitting)
            {
                _checkProgress.Write(CheckProgressLog.CheckStoppedMessage);
                return;
            }

            var catalogDue = groups.Priority.Count + groups.Others.Count;
            var catalogAnswers = 0;
            var live = 0;
            foreach (var pair in answers)
            {
                if (pair.Key.StartsWith(RecordedBroadcasts.IdPrefix, StringComparison.Ordinal))
                {
                    continue;
                }

                catalogAnswers++;
                if (pair.Value)
                {
                    live++;
                }
            }

            var unknown = catalogDue - catalogAnswers;
            AppLog.Info($"Catalog availability: {live} live, {catalogAnswers - live} offline, {unknown} unknown.");
            _checkProgress.Write(CheckProgressLog.SweepFinishedMessage(live, catalogAnswers - live, unknown));
            FinishCatalogSweep(failed: false);
            PublishAvailabilityMenu(probeLearnedNothing: catalogAnswers == 0);
        }
        catch (OperationCanceledException)
        {
            _checkProgress.Write(CheckProgressLog.CheckStoppedMessage);
            if (_quitting)
            {
                _catalogSweepRunning = false;
                return;
            }

            FinishCatalogSweep(failed: true);
            PublishAvailabilityMenu(probeLearnedNothing: _streamAvailability is null);
        }
        catch (Exception ex)
        {
            AppLog.Error("Catalog availability check failed.", ex);
            _checkProgress.Write(CheckProgressLog.CheckFailedMessage);
            if (_quitting)
            {
                _catalogSweepRunning = false;
                return;
            }

            FinishCatalogSweep(failed: true);
            PublishAvailabilityMenu(probeLearnedNothing: _streamAvailability is null);
        }
        finally
        {
            Interlocked.Exchange(ref _catalogProbeBusy, 0);
        }
    }

    private static string FormatCheckResult(string? name, bool? available, string? timeZone) =>
        CheckProgressLog.FormatResult(
            name,
            available,
            StreamDaylight.TryDescribeBrief(timeZone, DateTimeOffset.Now));

    private void RecordProbeResult(CatalogStream stream, bool available)
    {
        _checkProgress.Write(FormatCheckResult(stream.Name, available, stream.TimeZone));
        if (_availabilityLog is null)
        {
            return;
        }

        var changed = _availabilityLog.Record(stream.Id, stream.ChannelId, available, DateTimeOffset.UtcNow);
        if (!CatalogAvailability.ShouldRefreshMenuAfterProbe(changed))
        {
            return;
        }

        if (Dispatcher.CheckAccess())
        {
            PublishAvailabilityMenu();
            return;
        }

        Dispatcher.BeginInvoke(new Action(() =>
        {
            if (!_quitting)
            {
                PublishAvailabilityMenu();
            }
        }));
    }

    private void ReportUnchecked(CatalogStream stream)
    {
        _checkProgress.Write(FormatCheckResult(stream.Name, null, stream.TimeZone));
    }

    private void RememberChannelCheck(string channelId, string? liveVideoId)
    {
        if (_availabilityLog is null || _catalogService is null || string.IsNullOrWhiteSpace(channelId))
        {
            return;
        }

        var selectedId = _settings.SelectedStreamId;
        if (string.IsNullOrWhiteSpace(selectedId))
        {
            return;
        }

        var catalog = CatalogStreams();
        var selected = catalog.FirstOrDefault(stream =>
            string.Equals(stream.Id, selectedId, StringComparison.OrdinalIgnoreCase)
            && string.Equals(stream.ChannelId, channelId, StringComparison.Ordinal));
        if (selected is null)
        {
            return;
        }

        var stored = false;
        var changed = false;
        foreach (var update in CatalogAvailability.UpdatesForChannelLookup(catalog, channelId, liveVideoId))
        {
            stored = true;
            if (!_availabilityLog.Record(update.StreamId, update.ChannelId, update.Available, DateTimeOffset.UtcNow))
            {
                continue;
            }

            changed = true;
            var zone = catalog.FirstOrDefault(stream =>
                string.Equals(stream.Id, update.StreamId, StringComparison.OrdinalIgnoreCase))?.TimeZone;
            _checkProgress.Write(FormatCheckResult(update.Name, update.Available, zone));
        }

        // A repeated live answer still refreshes CheckedAt. The menu drops a check older than
        // the freshness window, so that answer has to be published even when the flag did not change.
        if (stored)
        {
            _availabilityLog.Flush();
        }

        if (stored && !_quitting && CatalogAvailability.ShouldRefreshMenuAfterProbe(changed))
        {
            PublishAvailabilityMenu();
        }
    }

    private void PublishAvailabilityMenu(bool probeLearnedNothing = false)
    {
        if (_catalogService is null || _availabilityLog is null)
        {
            return;
        }

        var menu = CatalogAvailability.MenuAvailability(CatalogStreams(), _availabilityLog.Find, DateTimeOffset.UtcNow);
        IReadOnlyDictionary<string, bool>? next = menu is null && probeLearnedNothing
            ? new Dictionary<string, bool>(StringComparer.OrdinalIgnoreCase)
            : menu;

        // Rebuilding the tray menu walks every category. Skip that when the dots, Live now rows,
        // and the checking placeholder would look the same. A sweep that already shows a live
        // stream does not need a second rebuild just because the sweep started or finished.
        var mapUnchanged = CatalogAvailability.SameMenuAvailability(_streamAvailability, next);
        var sweepUnchanged = _menuBuiltDuringSweep == _catalogSweepRunning;
        var skipRebuild = _availabilityMenuBuilt
            && mapUnchanged
            && (sweepUnchanged || CatalogAvailability.MenuShowsALiveStream(next));
        if (!skipRebuild)
        {
            _streamAvailability = next;
            RebuildCatalogMenu();
        }

        // A skipped catalog rebuild still has to enable the command and finish a pending switch.
        RefreshFirstAvailableOffer();
        RefreshUnavailableFollowUp();
        if (_awaitingFirstAvailable)
        {
            QueueUi(FulfillAwaitingFirstAvailableAsync);
        }
    }

    private List<CatalogStream> CatalogStreams() =>
        _catalogService?.FamilyFriendlyCategories.SelectMany(category => category.Streams).ToList()
        ?? new List<CatalogStream>();

    /// <summary>
    /// The livestream waiting on a confirm-before-switch, then the one already selected.
    /// On a first launch that is Dustups Ranch. A recording id is not a livestream.
    /// </summary>
    private List<string> PriorityLiveIds()
    {
        var ids = new List<string>(2);
        AddPriorityLive(ids, _queuedLiveStreamId);
        AddPriorityLive(ids, _settings.SelectedStreamId);
        return ids;
    }

    private static void AddPriorityLive(List<string> ids, string? id)
    {
        if (string.IsNullOrWhiteSpace(id)
            || id.StartsWith(RecordedBroadcasts.IdPrefix, StringComparison.Ordinal)
            || ids.Exists(existing => string.Equals(existing, id, StringComparison.OrdinalIgnoreCase)))
        {
            return;
        }

        ids.Add(id);
    }

    /// <summary>
    /// A selected or queued livestream that was checked recently is not asked again.
    /// The progress log still names that saved result before the pre-recorded list.
    /// </summary>
    private void NoteFreshPriorityLives(
        IReadOnlyList<CatalogStream> streams,
        IReadOnlyList<string> priorityIds,
        IReadOnlyList<CatalogStream> probed)
    {
        if (_availabilityLog is null)
        {
            return;
        }

        var probedIds = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        foreach (var stream in probed)
        {
            if (!string.IsNullOrWhiteSpace(stream.Id))
            {
                probedIds.Add(stream.Id);
            }
        }

        foreach (var id in priorityIds)
        {
            if (probedIds.Contains(id))
            {
                continue;
            }

            CatalogStream? stream = null;
            foreach (var candidate in streams)
            {
                if (string.Equals(candidate.Id, id, StringComparison.OrdinalIgnoreCase))
                {
                    stream = candidate;
                    break;
                }
            }

            if (stream is null)
            {
                continue;
            }

            var check = _availabilityLog.Find(stream.Id);
            if (check is not { } saved)
            {
                continue;
            }

            _checkProgress.Write(FormatCheckResult(stream.Name, saved.Available, stream.TimeZone));
        }
    }

    private static void CopyAnswers(
        Dictionary<string, bool> into,
        IReadOnlyDictionary<string, bool> from)
    {
        foreach (var pair in from)
        {
            into[pair.Key] = pair.Value;
        }
    }

    /// <summary>
    /// A channel broadcast id changes when the stream starts or the next one replaces it.
    /// Resolving only on the first navigation leaves the wallpaper on an ended or unavailable player.
    /// </summary>
    private void StartLiveFollowTimer()
    {
        if (_liveFollowTimer is not null)
        {
            return;
        }

        _liveFollowTimer = new System.Windows.Threading.DispatcherTimer
        {
            Interval = YouTubeUrlHelper.LiveBroadcastRefreshInterval,
        };
        _liveFollowTimer.Tick += (_, _) =>
        {
            if (_quitting || _followedChannelId is null)
            {
                return;
            }

            _ = FollowLiveBroadcastAsync();
        };
        _liveFollowTimer.Start();
    }

    private async Task FollowLiveBroadcastAsync()
    {
        if (_quitting || Interlocked.Exchange(ref _liveFollowBusy, 1) != 0)
        {
            return;
        }

        try
        {
            var channelId = _followedChannelId;
            if (channelId is null)
            {
                return;
            }

            var lookup = await YouTubeUrlHelper.LookupActiveLiveBroadcastAsync(channelId, _liveLookupCts.Token);
            if (_quitting || !string.Equals(channelId, _followedChannelId, StringComparison.Ordinal))
            {
                return;
            }

            if (lookup.Completed)
            {
                RememberChannelCheck(channelId, lookup.VideoId);
            }

            if (!YouTubeUrlHelper.ShouldSwitchLiveBroadcast(_followedVideoId, lookup))
            {
                return;
            }

            AppLog.Info($"Channel {channelId} broadcast changed from {_followedVideoId ?? "(none)"} to {lookup.VideoId}.");
            await NavigateCurrentAsync(
                justFoundVideoId: lookup.VideoId,
                justFoundChannelId: channelId,
                preparedLookup: lookup,
                preparedChannelId: channelId);
        }
        catch (Exception ex)
        {
            AppLog.Error("Live broadcast refresh failed.", ex);
        }
        finally
        {
            Interlocked.Exchange(ref _liveFollowBusy, 0);
        }
    }

    private async Task RecoverWebViewAndReloadAsync(bool recreateControl)
    {
        if (_quitting || _host is null)
        {
            return;
        }

        await _navLock.WaitAsync();
        try
        {
            if (_quitting || _host is null)
            {
                return;
            }

            if (recreateControl)
            {
                AppLog.Warn("Recreating WebView2 after browser process exit, then reloading stream.");
                await _host.RecoverAfterProcessFailureAsync();
            }
            else
            {
                AppLog.Warn("Reloading stream after renderer exit without recreating WebView2.");
            }
        }
        finally
        {
            _navLock.Release();
        }

        if (_quitting || _host is null)
        {
            return;
        }

        // Keep the process-failure streak so a crash loop can hit the give-up cap.
        // The live lookup has to run outside this lock.
        await NavigateCurrentAsync(force: true, resetFailureBudget: false);
    }

    private Task ShowAboutDialog()
    {
        if (_quitting)
        {
            return Task.CompletedTask;
        }

        if (Interlocked.Exchange(ref _dialogOpen, 1) != 0)
        {
            AppLog.Info("Ignoring About — another dialog is already open.");
            return Task.CompletedTask;
        }

        try
        {
            var dialog = new AboutDialog
            {
                ShowActivated = true
            };
            dialog.ShowDialog();
            _host?.YieldFocusToDesktop();
        }
        finally
        {
            Interlocked.Exchange(ref _dialogOpen, 0);
        }

        return Task.CompletedTask;
    }

    private async Task ShowSetUrlDialogAsync()
    {
        if (_quitting)
        {
            return;
        }

        if (Interlocked.Exchange(ref _dialogOpen, 1) != 0)
        {
            AppLog.Info("Ignoring Set URL — another dialog is already open.");
            return;
        }

        try
        {
            var dialog = new SetUrlDialog(_settings.LastUrl)
            {
                ShowActivated = true
            };

            var acceptedDialog = dialog.ShowDialog() == true;
            var confirmed = dialog.ConfirmedUrl?.Trim() ?? string.Empty;
            // Quit can close the dialog from inside ShowDialog's nested pump.
            if (_quitting || !acceptedDialog || confirmed.Length == 0)
            {
                _host?.YieldFocusToDesktop();
                return;
            }

            if (!YouTubeUrlHelper.TryResolve(confirmed, _settings.Muted, null, out var pasted, out var error))
            {
                // Dialog already validated; this is a defensive re-check — keep feedback in-app log only.
                AppLog.Warn($"Set URL rejected after dialog: {error}");
                _host?.YieldFocusToDesktop();
                return;
            }

            var match = _catalogService?.FindByUrl(confirmed);
            if (match is not null)
            {
                await ApplyCatalogStreamAsync(match);
                _host?.YieldFocusToDesktop();
                return;
            }

            CancelAwaitingFirstAvailable();
            var generation = BumpSwitchGeneration();
            var sameUrl = string.Equals(confirmed, _settings.LastUrl, StringComparison.OrdinalIgnoreCase);
            if (StreamSwitch.Choose(
                    _workingPlayback,
                    sameUrl,
                    StreamSwitch.PastedUrlNeedsConfirmation(pasted.Kind)) == StreamSwitch.Decision.ConfirmFirst)
            {
                await ConfirmPastedChannelAsync(confirmed, generation);
                _host?.YieldFocusToDesktop();
                return;
            }

            CommitPastedUrl(confirmed, pastedChannelId: null);
            await NavigateCurrentAsync(force: true);
            _host?.YieldFocusToDesktop();
        }
        finally
        {
            Interlocked.Exchange(ref _dialogOpen, 0);
        }
    }

    private async Task ShowCatalogPickerAsync()
    {
        if (_catalogService is null || _quitting)
        {
            return;
        }

        if (Interlocked.Exchange(ref _dialogOpen, 1) != 0)
        {
            AppLog.Info("Ignoring catalog picker — another dialog is already open.");
            return;
        }

        try
        {
            var dialog = new CatalogPickerDialog(
                _catalogService.FamilyFriendlyCategories,
                _settings.SelectedStreamId,
                _streamAvailability,
                MenuShowsCheckInProgress(),
                CurrentRecordedMenu(),
                SelectedRecordingUrl(),
                _settings.NoLiveStream)
            {
                ShowActivated = true
            };

            var accepted = dialog.ShowDialog() == true;
            if (_quitting || !accepted)
            {
                _host?.YieldFocusToDesktop();
            }
            else if (dialog.SelectedNoLiveStream)
            {
                await ClearLiveStreamAsync();
            }
            else if (dialog.SelectedStream is { } selected)
            {
                await ApplyCatalogStreamAsync(selected);
            }
            else
            {
                _host?.YieldFocusToDesktop();
            }
        }
        finally
        {
            Interlocked.Exchange(ref _dialogOpen, 0);
        }
    }

    private async Task ApplyCatalogStreamAsync(CatalogStream stream)
    {
        if (_quitting || _catalogService is null)
        {
            return;
        }

        var recording = RecordedBroadcasts.IsAllowed(stream, _catalogService.FamilyFriendlyCategories);
        if (!_catalogService.IsFamilyFriendlyStream(stream) && !recording)
        {
            AppLog.Warn($"Rejected non–Family Friendly or unknown catalog stream '{stream.Id}'.");
            return;
        }

        CancelAwaitingFirstAvailable();
        var generation = BumpSwitchGeneration();
        var same = IsSameCatalogSelection(stream, recording);
        var kind = PlaybackKind(stream);
        if (StreamSwitch.Choose(
                _workingPlayback,
                same,
                StreamSwitch.CatalogNeedsConfirmation(recording, kind)) == StreamSwitch.Decision.ConfirmFirst)
        {
            await ConfirmCatalogSwitchAsync(stream, kind, generation);
            _host?.YieldFocusToDesktop();
            return;
        }

        RememberCatalogSelection(stream);
        RebuildCatalogMenu();
        RefreshTrayStatus();
        await NavigateCurrentAsync(force: true);
        _host?.YieldFocusToDesktop();
        // The tray status already names the stream. A balloon tip also plays the Windows alert chime.
    }

    private async Task ConfirmCatalogSwitchAsync(CatalogStream stream, string? kind, int generation)
    {
        _queuedLiveStreamId = stream.Id;
        try
        {
            await ConfirmCatalogSwitchCoreAsync(stream, kind, generation);
        }
        finally
        {
            if (string.Equals(_queuedLiveStreamId, stream.Id, StringComparison.OrdinalIgnoreCase))
            {
                _queuedLiveStreamId = null;
            }
        }
    }

    private async Task ConfirmCatalogSwitchCoreAsync(CatalogStream stream, string? kind, int generation)
    {
        var channel = YouTubeUrlHelper.ChannelIdForLiveLookup(
            stream.Url,
            stream.ChannelId,
            _settings.Muted,
            _settings.Paused);
        YouTubeUrlHelper.LiveBroadcastLookup? prepared = null;
        string? preparedChannel = null;
        bool? available;
        if (string.Equals(kind, "channel-live-embed", StringComparison.Ordinal) && !string.IsNullOrEmpty(channel))
        {
            var lookup = await YouTubeUrlHelper.LookupActiveLiveBroadcastAsync(channel, _liveLookupCts.Token);
            if (!SwitchStillCurrent(generation))
            {
                return;
            }

            prepared = lookup;
            preparedChannel = channel;
            available = lookup.Completed ? !string.IsNullOrEmpty(lookup.VideoId) : null;
        }
        else
        {
            available = await YouTubeUrlHelper.TryProbePlaybackAvailableAsync(
                stream.Url,
                stream.ChannelId,
                _liveLookupCts.Token);
            if (!SwitchStillCurrent(generation))
            {
                return;
            }
        }

        if (available == true)
        {
            RememberCatalogSelection(stream);
            RebuildCatalogMenu();
            RefreshTrayStatus();
            await NavigateCurrentAsync(
                force: true,
                preparedLookup: prepared,
                preparedChannelId: preparedChannel);
            return;
        }

        if (CatalogAvailability.ShouldDropLiveNowMark(available))
        {
            NoteStreamOffline(stream);
        }

        NoteRejectedSwitch(stream.Name, available == false);
    }

    /// <summary>
    /// The recheck finished and the stream is not on air. Drop the stale Live now row and keep the current picture.
    /// </summary>
    private void NoteStreamOffline(CatalogStream stream)
    {
        if (_availabilityLog is null || string.IsNullOrWhiteSpace(stream.Id))
        {
            return;
        }

        _availabilityLog.Record(stream.Id, stream.ChannelId, available: false, DateTimeOffset.UtcNow);
        _availabilityLog.Flush();
        PublishAvailabilityMenu();
    }

    private async Task ConfirmPastedChannelAsync(string url, int generation)
    {
        var channel = YouTubeUrlHelper.ChannelIdForLiveLookup(url, null, _settings.Muted, _settings.Paused);
        if (string.IsNullOrEmpty(channel))
        {
            NoteRejectedSwitch(null, unavailable: false);
            return;
        }

        var lookup = await YouTubeUrlHelper.LookupActiveLiveBroadcastAsync(channel, _liveLookupCts.Token);
        if (!SwitchStillCurrent(generation))
        {
            return;
        }

        if (lookup.Completed && !string.IsNullOrEmpty(lookup.VideoId))
        {
            CommitPastedUrl(url, channel);
            await NavigateCurrentAsync(
                force: true,
                preparedLookup: lookup,
                preparedChannelId: channel);
            return;
        }

        NoteRejectedSwitch(null, lookup.Completed);
    }

    private void CommitPastedUrl(string url, string? pastedChannelId)
    {
        _settings.NoLiveStream = false;
        _settings.LastUrl = url;
        _settings.SelectedStreamId = null;
        _channelIdHint = pastedChannelId;
        _settings.Paused = false;
        _settingsService?.Save(_settings);
        RebuildCatalogMenu();
        RefreshTrayStatus();
    }

    private void NoteRejectedSwitch(string? name, bool unavailable)
    {
        var title = unavailable ? StreamSwitch.UnavailableTitle : StreamSwitch.UncheckedTitle;
        AppLog.Info(title + " — " + StreamSwitch.Detail(name));
        CloseTrayPointer();
        _trayPointer = TrayPointerWindow.TryShow(
            title,
            StreamSwitch.Detail(name),
            TrayPointerWindow.OpenLiveNowCaption,
            () => _tray?.OpenLiveNow());
    }

    private static string? PlaybackKind(CatalogStream stream) =>
        YouTubeUrlHelper.TryResolve(stream.Url, muted: true, stream.ChannelId, out var target, out _, paused: false)
            ? target.Kind
            : null;

    private bool IsSameCatalogSelection(CatalogStream stream, bool recording)
    {
        if (recording)
        {
            return string.IsNullOrWhiteSpace(_settings.SelectedStreamId)
                && string.Equals(_settings.LastUrl, stream.Url, StringComparison.OrdinalIgnoreCase);
        }

        return string.Equals(_settings.SelectedStreamId, stream.Id, StringComparison.OrdinalIgnoreCase);
    }

    private int BumpSwitchGeneration() => ++_switchGeneration;

    private bool SwitchStillCurrent(int generation) =>
        generation == _switchGeneration && !_quitting && !_settings.NoLiveStream;

    private async Task SwitchToFirstAvailableAsync() =>
        await ResolveFirstAvailableAsync(allowWait: true, announce: true, fromAuto: false);

    private Task FulfillAwaitingFirstAvailableAsync()
    {
        if (!_awaitingFirstAvailable || _quitting)
        {
            return Task.CompletedTask;
        }

        return ResolveFirstAvailableAsync(allowWait: false, announce: !_awaitingFromAuto, fromAuto: _awaitingFromAuto);
    }

    /// <summary>
    /// The saved preference uses the same choice as the tray command. Startup stays quiet:
    /// it changes the stream when one is already known, or waits for the check, without a balloon.
    /// </summary>
    private void ApplyAutoFirstAvailableAtStartup()
    {
        if (!_settings.AutoSwitchToFirstAvailable || _quitting || _catalogService is null)
        {
            return;
        }

        var choice = CurrentFirstAvailableChoice(out var first);
        if (choice == CatalogMenuLayout.FirstAvailableChoice.SwitchNow && first is not null)
        {
            RememberCatalogSelection(first);
            RebuildCatalogMenu();
            return;
        }

        if (choice == CatalogMenuLayout.FirstAvailableChoice.WaitForCheck)
        {
            _awaitingFirstAvailable = true;
            _awaitingFromAuto = true;
            RefreshUnavailableFollowUp();
        }
    }

    private async Task ToggleAutoFirstAvailableAsync()
    {
        if (_quitting || _settingsService is null)
        {
            return;
        }

        _settings.AutoSwitchToFirstAvailable = !_settings.AutoSwitchToFirstAvailable;
        _settingsService.Save(_settings);
        RefreshTrayStatus();
        RefreshUnavailableFollowUp();
        if (!_settings.AutoSwitchToFirstAvailable)
        {
            if (_awaitingFromAuto)
            {
                CancelAwaitingFirstAvailable();
                // The Live now row was held on "checking" for this wait.
                RebuildCatalogMenu();
            }

            return;
        }

        await ResolveFirstAvailableAsync(allowWait: true, announce: false, fromAuto: true);
    }

    private Task ToggleClearWebViewDataAsync()
    {
        if (_quitting || _settingsService is null)
        {
            return Task.CompletedTask;
        }

        _settings.ClearWebViewDataOnNextStart = !_settings.ClearWebViewDataOnNextStart;
        _settingsService.Save(_settings);
        _tray?.UpdateClearWebViewData(_settings.ClearWebViewDataOnNextStart);
        if (_settings.ClearWebViewDataOnNextStart)
        {
            CloseTrayPointer();
            _trayPointer = TrayPointerWindow.TryShow(
                WebViewProfile.ClearCueTitle,
                WebViewProfile.ClearCueDetail);
        }

        return Task.CompletedTask;
    }

    private void CancelAwaitingFirstAvailable()
    {
        _awaitingFirstAvailable = false;
        _awaitingFromAuto = false;
        RefreshUnavailableFollowUp();
    }

    private void RememberCatalogSelection(CatalogStream stream)
    {
        if (_catalogService is null)
        {
            return;
        }

        var recording = RecordedBroadcasts.IsAllowed(stream, _catalogService.FamilyFriendlyCategories);
        _settings.NoLiveStream = false;
        if (recording)
        {
            _settings.LastUrl = stream.Url;
            _settings.SelectedStreamId = null;
            _channelIdHint = null;
        }
        else
        {
            var canonical = _catalogService.FindById(stream.Id) ?? stream;
            _settings.LastUrl = canonical.Url;
            _settings.SelectedStreamId = canonical.Id;
            _channelIdHint = canonical.ChannelId;
        }

        _settings.Paused = false;
        if (!recording)
        {
            _settings.RecentStreamIds = CatalogMenuLayout.RememberRecent(
                _settings.RecentStreamIds,
                _settings.SelectedStreamId);
        }

        _settingsService?.Save(_settings);
    }

    private Task PlayNextLiveStreamAsync()
    {
        if (_quitting || _catalogService is null)
        {
            return Task.CompletedTask;
        }

        var next = CatalogMenuLayout.NextLiveStream(
            _catalogService.FamilyFriendlyCategories,
            _streamAvailability,
            _settings.SelectedStreamId);
        if (next is null)
        {
            CloseTrayPointer();
            _trayPointer = TrayPointerWindow.TryShow(
                CatalogMenuLayout.NextLiveStreamCaption,
                CatalogMenuLayout.NextLiveStreamNoneMessage);
            return Task.CompletedTask;
        }

        return ApplyCatalogStreamAsync(next);
    }

    private Task ResolveFirstAvailableAsync(bool allowWait, bool announce, bool fromAuto)
    {
        if (_quitting || _catalogService is null)
        {
            return Task.CompletedTask;
        }

        var choice = CurrentFirstAvailableChoice(out var first);
        if (!allowWait && choice == CatalogMenuLayout.FirstAvailableChoice.WaitForCheck)
        {
            return Task.CompletedTask;
        }

        if (choice == CatalogMenuLayout.FirstAvailableChoice.SwitchNow && first is not null)
        {
            CancelAwaitingFirstAvailable();
            return ApplyCatalogStreamAsync(first);
        }

        // Turning auto-switch back on before the first sweep must not treat a partial
        // offline picture as the final "none are live" answer.
        if (allowWait
            && fromAuto
            && !_catalogSweepCompleted
            && choice is CatalogMenuLayout.FirstAvailableChoice.NoneLive
                or CatalogMenuLayout.FirstAvailableChoice.CheckDidNotFinish)
        {
            _awaitingFirstAvailable = true;
            _awaitingFromAuto = true;
            RefreshFirstAvailableOffer();
            RebuildCatalogMenu();
            return Task.CompletedTask;
        }

        // The playing stream's own lookup can publish offline rows before the catalog sweep
        // starts. That partial picture must not cancel a startup auto-switch.
        if (!allowWait
            && fromAuto
            && CatalogMenuLayout.ShouldHoldAutoSwitch(_catalogSweepCompleted, choice))
        {
            return Task.CompletedTask;
        }

        _awaitingFirstAvailable = choice == CatalogMenuLayout.FirstAvailableChoice.WaitForCheck;
        _awaitingFromAuto = _awaitingFirstAvailable && fromAuto;
        if (announce)
        {
            var message = CatalogMenuLayout.FirstAvailableResultMessage(choice, first);
            if (message.Length > 0)
            {
                _tray?.ShowInfo(AppVersion.ProductName, message);
            }
        }

        RefreshFirstAvailableOffer();
        // Publish rebuilt the menu before this wait was cleared. Match the row to the result.
        RebuildCatalogMenu();
        return Task.CompletedTask;
    }

    /// <summary>
    /// Live now stays on "checking" while a startup wait is open. The sweep flag alone goes false
    /// during the delay before the first catalog check, and a channel lookup can fill offline rows then.
    /// </summary>
    private bool MenuShowsCheckInProgress() =>
        _catalogSweepRunning
        || CatalogMenuLayout.StartupWaitKeepsCheckOpen(_awaitingFirstAvailable, _catalogSweepCompleted);

    private CatalogMenuLayout.FirstAvailableChoice CurrentFirstAvailableChoice(out CatalogStream? first)
    {
        first = CurrentFirstAvailable();
        return CatalogMenuLayout.ChooseFirstAvailableAction(
            first,
            _settings.SelectedStreamId,
            ChecksStillRunning(),
            _catalogSweepFailed,
            _streamAvailability is { Count: 0 });
    }

    private bool ChecksStillRunning() =>
        CatalogMenuLayout.StartupWaitKeepsCheckOpen(_awaitingFirstAvailable, _catalogSweepCompleted)
        || CatalogMenuLayout.ChecksStillRunning(
            _catalogSweepRunning,
            _catalogSweepCompleted,
            _streamAvailability is not null);

    /// <summary>
    /// Smaller line under the desktop unavailable sentence. Null hides it.
    /// Auto-switch is armed only while a startup or toggle wait is still open. Picking a stream cancels that wait.
    /// </summary>
    private string? CurrentUnavailableFollowUp(bool remember = false)
    {
        string? line = null;
        if (_settings.ShowUnavailableNotice)
        {
            var first = CurrentFirstAvailable();
            var armed = _settings.AutoSwitchToFirstAvailable && _awaitingFirstAvailable;
            var switchNow = armed
                && CatalogMenuLayout.ShouldOfferFirstAvailableSwitch(first, _settings.SelectedStreamId);
            var otherLive = switchNow
                || (_catalogService is not null && CatalogMenuLayout.HasOtherLiveStream(
                    _catalogService.FamilyFriendlyCategories,
                    _streamAvailability,
                    _settings.SelectedStreamId));
            line = YouTubeUrlHelper.UnavailableStatusLine(
                _catalogSweepRunning,
                otherLive,
                switchNow || (armed && !otherLive),
                switchNow ? first?.Name : null);
        }

        if (remember)
        {
            _unavailableFollowUpShown = line;
        }

        return line;
    }

    private void RefreshUnavailableFollowUp()
    {
        if (_host is null || _quitting)
        {
            return;
        }

        var line = CurrentUnavailableFollowUp();
        if (_unavailableFollowUpBusy == 0
            && string.Equals(line, _unavailableFollowUpShown, StringComparison.Ordinal))
        {
            return;
        }

        if (Interlocked.CompareExchange(ref _unavailableFollowUpBusy, 1, 0) != 0)
        {
            return;
        }

        _ = PushUnavailableFollowUpAsync();
    }

    private async Task PushUnavailableFollowUpAsync()
    {
        try
        {
            if (_host is null || _quitting)
            {
                return;
            }

            await _host.SetUnavailableFollowUpAsync(() =>
            {
                var line = CurrentUnavailableFollowUp();
                _unavailableFollowUpShown = line;
                return line;
            });
        }
        finally
        {
            Interlocked.Exchange(ref _unavailableFollowUpBusy, 0);
            if (_host is not null && !_quitting)
            {
                RefreshUnavailableFollowUp();
            }
        }
    }

    private CatalogStream? CurrentFirstAvailable() =>
        _catalogService is null
            ? null
            : CatalogMenuLayout.FirstAvailableLiveStream(
                _catalogService.FamilyFriendlyCategories,
                _streamAvailability);

    private (bool Enabled, string ToolTip) DescribeFirstAvailableOffer()
    {
        var first = CurrentFirstAvailable();
        var checksStillRunning = ChecksStillRunning();
        var noAnswers = _streamAvailability is { Count: 0 };
        return (
            CatalogMenuLayout.ShouldEnableFirstAvailableSwitch(first, _settings.SelectedStreamId),
            CatalogMenuLayout.FirstAvailableToolTip(
                first,
                _settings.SelectedStreamId,
                checksStillRunning,
                _catalogSweepFailed,
                noAnswers));
    }

    private void RefreshFirstAvailableOffer()
    {
        if (_tray is null)
        {
            return;
        }

        var (enabled, toolTip) = DescribeFirstAvailableOffer();
        _tray.SetFirstAvailableOffer(enabled, toolTip);
    }

    /// <summary>The sweep reached an answer a pending first-available request can use.</summary>
    private void FinishCatalogSweep(bool failed)
    {
        _catalogSweepRunning = false;
        if (_quitting)
        {
            return;
        }

        _catalogSweepCompleted = true;
        _catalogSweepFailed = failed;
    }

    private async Task ToggleMuteAsync()
    {
        if (_quitting || _host is null)
        {
            return;
        }

        // Prefer in-page mute scripts over a full WebView reload (keeps the livestream warm).
        _settings.Muted = !_settings.Muted;
        _settingsService?.Save(_settings);
        RefreshTrayStatus();

        await _navLock.WaitAsync();
        try
        {
            if (_quitting || _host is null)
            {
                return;
            }

            await _host.SetMutedAsync(_settings.Muted);
            _host.YieldFocusToDesktop();
        }
        finally
        {
            _navLock.Release();
        }
    }

    private async Task TogglePauseAsync()
    {
        if (_quitting || _host is null)
        {
            return;
        }

        _settings.Paused = !_settings.Paused;
        _settingsService?.Save(_settings);
        RefreshTrayStatus();
        PushTransportState();

        await _navLock.WaitAsync();
        try
        {
            if (_quitting || _host is null)
            {
                return;
            }

            await _host.SetPausedAsync(_settings.Paused);
        }
        finally
        {
            _navLock.Release();
        }
    }

    private async Task ToggleUnavailableNoticeAsync()
    {
        if (_quitting || _host is null || _settingsService is null)
        {
            return;
        }

        _settings.ShowUnavailableNotice = !_settings.ShowUnavailableNotice;
        _settingsService.Save(_settings);
        RefreshTrayStatus();

        var message = _settings.ShowUnavailableNotice
            ? YouTubeUrlHelper.UnavailableStreamMessage(ResolveCurrentStreamName())
            : null;

        await _navLock.WaitAsync();
        try
        {
            if (_quitting || _host is null)
            {
                return;
            }

            if (_showingUnavailableDesktop)
            {
                var followUp = CurrentUnavailableFollowUp(remember: true);
                var page = YouTubeUrlHelper.DesktopUnavailablePage(
                    _settings.ShowUnavailableNotice,
                    ResolveCurrentStreamName(),
                    followUp);
                await _host.NavigateAsync(
                    page,
                    _settings.Muted,
                    _settings.Paused,
                    force: true,
                    resetFailureBudget: false,
                    unavailableMessage: null);
                return;
            }

            await _host.SetEmbedUnavailableMessageAsync(message);
        }
        finally
        {
            _navLock.Release();
        }
    }

    private void ShowChecksWindow()
    {
        if (_quitting)
        {
            return;
        }

        if (_checksWindow is { IsVisible: true })
        {
            _checksWindow.Activate();
            return;
        }

        var window = new CheckProgressWindow(_checkProgress);
        window.Closed += (_, _) =>
        {
            if (ReferenceEquals(_checksWindow, window))
            {
                _checksWindow = null;
            }

            try
            {
                _host?.YieldFocusToDesktop();
            }
            catch
            {
                // Quit may already be tearing the wallpaper window down.
            }
        };
        _checksWindow = window;
        window.Show();
    }

    private Task ToggleLiveChatAsync()
    {
        if (_quitting)
        {
            return Task.CompletedTask;
        }

        _liveChatVisible = !_liveChatVisible;
        _tray?.UpdateLiveChat(_liveChatVisible);
        if (!_liveChatVisible)
        {
            CloseLiveChatWindow();
            return Task.CompletedTask;
        }

        return ShowLiveChatWindowAsync();
    }

    private async Task ShowLiveChatWindowAsync()
    {
        if (_quitting || !_liveChatVisible)
        {
            return;
        }

        if (_liveChatWindow is null)
        {
            var window = new LiveChatWindow();
            window.ClosedByUser += (_, _) =>
            {
                if (!ReferenceEquals(_liveChatWindow, window))
                {
                    return;
                }

                RememberLiveChatPlacement(window);
                _liveChatWindow = null;
                _liveChatVisible = false;
                _tray?.UpdateLiveChat(false);
            };
            window.RestorePlacement(
                _settings.LiveChatLeft,
                _settings.LiveChatTop,
                _settings.LiveChatWidth,
                _settings.LiveChatHeight);
            window.PlacementChanged += (_, _) => RememberLiveChatPlacement(window);
            _liveChatWindow = window;
            window.Show();
            if (_playbackHeld || _sessionLocked || _demandHold || _quietHold)
            {
                await window.SetPlaybackHeldAsync(true);
            }

            // The leaf menu opened chat on purpose. Move focus into that window after it is shown.
            // If playback hold hid the window, focus moves when that hold shows it again.
            window.FocusFromLeafMenu();
        }

        await RefreshLiveChatAsync();
    }

    private int _liveChatRefresh;
    private string? _chatLookupFailedChannel;
    private DateTimeOffset? _chatLookupFailedAt;
    private string? _chatLastKnownChannel;
    private string? _chatLastKnownVideoId;
    private string? _chatLastKnownPlayback;
    private bool _chatLastKnownReplay;
    private bool _chatShowingKeptVideo;

    private async Task RefreshLiveChatAsync()
    {
        if (!_liveChatVisible || _liveChatWindow is null || _quitting)
        {
            return;
        }

        var refresh = ++_liveChatRefresh;
        var window = _liveChatWindow;
        var videoId = LiveChatPolicy.ResolveChatVideoId(
            _settings.NoLiveStream,
            _showingUnavailableDesktop,
            _followedVideoId,
            _settings.LastUrl);
        _chatShowingKeptVideo = false;
        var playbackKey = LiveChatPolicy.ChatPlaybackKey(
            _settings.SelectedStreamId,
            _settings.LastUrl,
            _followedChannelId);
        if (videoId is not null
            && LiveChatPolicy.IsPlayableVideoId(_followedVideoId)
            && !string.IsNullOrEmpty(_followedChannelId))
        {
            RememberChatVideo(_followedChannelId, _followedVideoId, playbackKey, IsRecordingPlayback());
        }

        if (videoId is null)
        {
            var channelId = LiveChatPolicy.ChannelIdForChatLookup(
                _settings.NoLiveStream,
                _showingUnavailableDesktop,
                _followedVideoId,
                _followedChannelId,
                _settings.LastUrl,
                _channelIdHint,
                _settings.Muted,
                _settings.Paused);
            var waitingAfterFailure = !string.IsNullOrEmpty(channelId)
                && string.Equals(channelId, _chatLookupFailedChannel, StringComparison.Ordinal)
                && !LiveChatPolicy.ShouldRetryChatLookup(_chatLookupFailedAt, DateTimeOffset.UtcNow);
            if (!string.IsNullOrEmpty(channelId) && !waitingAfterFailure)
            {
                var lookup = await YouTubeUrlHelper.LookupActiveLiveBroadcastAsync(channelId, _liveLookupCts.Token);
                if (refresh != _liveChatRefresh || !_liveChatVisible || !ReferenceEquals(_liveChatWindow, window) || _quitting)
                {
                    return;
                }

                if (lookup.Completed && LiveChatPolicy.IsPlayableVideoId(lookup.VideoId))
                {
                    videoId = lookup.VideoId;
                    RememberChatVideo(channelId, lookup.VideoId, playbackKey, IsRecordingPlayback());
                    _chatLookupFailedChannel = null;
                    _chatLookupFailedAt = null;
                }
                else if (!lookup.Completed)
                {
                    _chatLookupFailedChannel = channelId;
                    _chatLookupFailedAt = DateTimeOffset.UtcNow;
                    videoId = LiveChatPolicy.ChatVideoAfterFailedLookup(
                        channelId,
                        playbackKey,
                        _chatLastKnownChannel,
                        _chatLastKnownVideoId,
                        _chatLastKnownPlayback);
                    _chatShowingKeptVideo = videoId is not null;
                }
                else if (string.Equals(channelId, _chatLastKnownChannel, StringComparison.Ordinal))
                {
                    _chatLastKnownChannel = null;
                    _chatLastKnownVideoId = null;
                    _chatLastKnownPlayback = null;
                }
            }
            else if (waitingAfterFailure)
            {
                videoId = LiveChatPolicy.ChatVideoAfterFailedLookup(
                    channelId,
                    playbackKey,
                    _chatLastKnownChannel,
                    _chatLastKnownVideoId,
                    _chatLastKnownPlayback);
                _chatShowingKeptVideo = videoId is not null;
            }
        }

        if (refresh != _liveChatRefresh || !_liveChatVisible || !ReferenceEquals(_liveChatWindow, window) || _quitting)
        {
            return;
        }

        await window.ShowChatAsync(
            videoId,
            LiveChatPolicy.ReplayForKeptChatVideo(_chatShowingKeptVideo, _chatLastKnownReplay, IsRecordingPlayback()));
    }

    private void RememberChatVideo(string? channelId, string? videoId, string playbackKey, bool replay)
    {
        _chatLastKnownChannel = channelId;
        _chatLastKnownVideoId = videoId;
        _chatLastKnownPlayback = playbackKey;
        _chatLastKnownReplay = replay;
    }


    private Task ToggleUnexpectedDonationHostsAsync()
    {
        if (_quitting || _settingsService is null)
        {
            return Task.CompletedTask;
        }

        if (!_settings.AllowUnexpectedDonationHosts)
        {
            var answer = System.Windows.MessageBox.Show(
                DonationLinks.UnexpectedHostOverrideWarning,
                AppVersion.ProductName,
                MessageBoxButton.YesNo,
                MessageBoxImage.Warning,
                MessageBoxResult.No);
            if (answer != MessageBoxResult.Yes)
            {
                _tray?.UpdateUnexpectedDonationHosts(false);
                return Task.CompletedTask;
            }
        }

        _settings.AllowUnexpectedDonationHosts = !_settings.AllowUnexpectedDonationHosts;
        _settingsService.Save(_settings);
        _tray?.UpdateUnexpectedDonationHosts(_settings.AllowUnexpectedDonationHosts);
        return Task.CompletedTask;
    }

    private bool DonationHostMayOpen(string url)
    {
        var hosts = DonationLinks.KnownCatalogHosts(
            _catalogService?.FamilyFriendlyCategories
                .SelectMany(category => category.Streams)
                .SelectMany(stream => new[] { stream.DonationUrl, stream.AboutUrl })
            ?? []);
        return DonationLinks.HostMayOpen(url, hosts, _settings.AllowUnexpectedDonationHosts);
    }

    private void NoteUnexpectedDonationHost(string url, bool aboutPage)
    {
        AppLog.Warn($"Link for {YouTubeUrlHelper.HostForLog(url)} is not a catalog host; not opening it.");
        CloseTrayPointer();
        _trayPointer = TrayPointerWindow.TryShow(
            DonationLinks.UnexpectedHostTitleFor(aboutPage),
            DonationLinks.UnexpectedHostDetail);
    }

    private void SyncLiveChat()
    {
        if (!_liveChatVisible || _liveChatWindow is null || _quitting)
        {
            return;
        }

        _ = RefreshLiveChatAsync();
    }

    private void RememberLiveChatPlacement(LiveChatWindow window)
    {
        if (_settingsService is null || !window.TryReadPlacement(out var left, out var top, out var width, out var height))
        {
            return;
        }

        if (_settings.LiveChatLeft == left
            && _settings.LiveChatTop == top
            && _settings.LiveChatWidth == width
            && _settings.LiveChatHeight == height)
        {
            return;
        }

        _settings.LiveChatLeft = left;
        _settings.LiveChatTop = top;
        _settings.LiveChatWidth = width;
        _settings.LiveChatHeight = height;
        _settingsService.Save(_settings);
    }

    private void CloseLiveChatWindow()
    {
        var window = _liveChatWindow;
        _liveChatWindow = null;
        if (window is not null)
        {
            RememberLiveChatPlacement(window);
        }

        window?.CloseFromApp();
    }

    private void ShowDonationChecking(bool aboutPage)
    {
        if (_quitting)
        {
            return;
        }

        if (_donationPageWindow is null)
        {
            var window = new DonationPageWindow();
            window.Closed += (_, _) =>
            {
                if (ReferenceEquals(_donationPageWindow, window))
                {
                    _donationPageWindow = null;
                }
            };
            _donationPageWindow = window;
        }

        _donationPageWindow.ShowChecking(aboutPage);
    }

    private void CloseDonationPageWindow()
    {
        var window = _donationPageWindow;
        _donationPageWindow = null;
        window?.CloseFromApp();
    }

    private void ShowTransportWindow()
    {
        if (_quitting || !RecordingTransportMenuAvailable())
        {
            return;
        }

        if (_transportWindow is { IsVisible: true })
        {
            _transportWindow.Activate();
            PushTransportState();
            return;
        }

        var window = new RecordingTransportWindow();
        window.PauseRequested += (_, _) => QueueUi(TogglePauseAsync);
        window.SeekRequested += (_, seconds) => QueueUi(() => SeekRecordingAsync(seconds));
        window.PreviousRequested += (_, _) => QueueUi(() => PlayNeighborRecordingAsync(-1));
        window.NextRequested += (_, _) => QueueUi(() => PlayNeighborRecordingAsync(1));
        window.Closed += (_, _) =>
        {
            if (ReferenceEquals(_transportWindow, window))
            {
                _transportWindow = null;
                _transportTimer?.Stop();
            }

            try
            {
                _host?.YieldFocusToDesktop();
            }
            catch
            {
                // Quit may already be tearing the wallpaper window down.
            }
        };
        _transportWindow = window;
        window.Show();
        PushTransportState();
        _transportTimer ??= new System.Windows.Threading.DispatcherTimer
        {
            Interval = RecordingTransport.SampleInterval
        };
        _transportTimer.Tick -= OnTransportTick;
        _transportTimer.Tick += OnTransportTick;
        _transportTimer.Start();
    }

    private async void OnTransportTick(object? sender, EventArgs e)
    {
        if (_quitting || _host is null || _transportWindow is not { IsVisible: true })
        {
            _transportTimer?.Stop();
            return;
        }

        if (!IsRecordingPlayback())
        {
            _transportSample = default;
            PushTransportState();
            return;
        }

        if (Interlocked.Exchange(ref _transportPollBusy, 1) != 0)
        {
            return;
        }

        try
        {
            var sample = await _host.TryReadPositionAsync();
            if (_quitting || sample is null || _transportWindow is not { IsVisible: true })
            {
                return;
            }

            if (DateTime.UtcNow < _transportHoldPositionUntil && _transportSample.CurrentSeconds is not null)
            {
                _transportSample = new RecordingTransport.PlaybackSample(
                    _transportSample.CurrentSeconds,
                    sample.Value.DurationSeconds ?? _transportSample.DurationSeconds);
            }
            else if (sample.Value.CurrentSeconds is not null || sample.Value.DurationSeconds is not null)
            {
                _transportSample = sample.Value;
            }

            PushTransportState();
        }
        finally
        {
            Interlocked.Exchange(ref _transportPollBusy, 0);
        }
    }

    private IReadOnlyList<CatalogStream> DustupsRecordings() =>
        CurrentRecordedMenu().Channels.SelectMany(channel => channel.Recordings).ToList();

    private Task PlayNeighborRecordingAsync(int direction)
    {
        if (_quitting || !IsRecordingPlayback())
        {
            return Task.CompletedTask;
        }

        var next = RecordingTransport.NeighborRecording(DustupsRecordings(), _settings.LastUrl, direction);
        return next is null ? Task.CompletedTask : ApplyCatalogStreamAsync(next);
    }

    private async Task SeekRecordingAsync(double seconds)
    {
        if (_quitting || _host is null || !IsRecordingPlayback())
        {
            return;
        }

        var generation = Interlocked.Increment(ref _transportSeekGeneration);
        var target = RecordingTransport.ClampSeconds(seconds, _transportSample.DurationSeconds);
        _transportSample = new RecordingTransport.PlaybackSample(target, _transportSample.DurationSeconds);
        _transportHoldPositionUntil = DateTime.UtcNow.AddMilliseconds(900);
        PushTransportState();

        await _navLock.WaitAsync();
        try
        {
            if (_quitting || _host is null || !IsRecordingPlayback() || generation != Volatile.Read(ref _transportSeekGeneration))
            {
                return;
            }

            await _host.SeekAsync(target, _settings.Paused);
        }
        finally
        {
            _navLock.Release();
        }
    }

    private bool IsRecordingPlayback() =>
        !_showingUnavailableDesktop
        && RecordingTransportMenuAvailable();

    private bool RecordingTransportMenuAvailable() =>
        RecordingTransport.ShowTransportMenu(
            _settings.NoLiveStream,
            _settings.SelectedStreamId,
            FindPlayingRecordingTitle() is not null);

    private void PushTransportState()
    {
        if (_transportWindow is not { IsVisible: true })
        {
            return;
        }

        var available = IsRecordingPlayback();
        _transportWindow.Apply(RecordingTransport.Create(
            available ? ResolveCurrentStreamName() : null,
            _settings.Paused,
            available,
            available ? _transportSample : default));
    }

    private void RefreshTrayStatus()
    {
        _tray?.UpdateStatus(
            ResolveCurrentStreamName(),
            _settings.Muted,
            _settings.Paused,
            _settings.NoLiveStream,
            CurrentHold());
        _tray?.UpdateUnavailableNotice(_settings.ShowUnavailableNotice);
        _tray?.UpdateAutoFirstAvailable(_settings.AutoSwitchToFirstAvailable);
        _tray?.UpdateClearWebViewData(_settings.ClearWebViewDataOnNextStart);
        var playing = PlayingCatalogStream();
        _tray?.UpdateDonation(DonationLinks.MenuText(playing, _settings.NoLiveStream), playing?.DonationUrl);
        _tray?.UpdateAboutProject(DonationLinks.AboutMenuText(playing, _settings.NoLiveStream), playing?.AboutUrl);
        var transport = RecordingTransportMenuAvailable();
        _tray?.UpdateRecordingTransport(transport);
        ApplyScheduledBrightness();
        if (!transport && _transportWindow is { IsVisible: true })
        {
            _transportWindow.Close();
        }
    }

    private CatalogStream? PlayingCatalogStream()
    {
        if (_settings.NoLiveStream || _catalogService is null)
        {
            return null;
        }

        if (!string.IsNullOrWhiteSpace(_settings.SelectedStreamId))
        {
            var named = _catalogService.FindById(_settings.SelectedStreamId);
            if (named is null || named.Id.StartsWith(RecordedBroadcasts.IdPrefix, StringComparison.Ordinal))
            {
                return null;
            }

            return named;
        }

        return _catalogService.FindByUrl(_settings.LastUrl);
    }

    private PlaybackHold.Kind CurrentHold() =>
        PlaybackHold.Choose(_sessionLocked, _demandHold, _quietHold);

    private WallpaperChoice CurrentWallpaperChoice() =>
        WallpaperScreens.FromSettings(_settings.WallpaperAllScreens, _settings.WallpaperScreenDeviceNames);

    private IReadOnlyList<WallpaperScreen> CurrentWallpaperScreens() =>
        WallpaperScreens.Resolve(WallpaperScreens.Connected(), CurrentWallpaperChoice());

    private void ApplyWallpaperScreens()
    {
        var connected = WallpaperScreens.Connected();
        var choice = CurrentWallpaperChoice();
        var screens = WallpaperScreens.Resolve(connected, choice);
        if (_host is not null && _desktop is not null)
        {
            _screenSurfaces ??= new WallpaperScreenSurfaces(_host);
            _screenSurfaces.Apply(_desktop, screens);
        }
        else
        {
            _desktop?.Place(screens);
        }

        _tray?.UpdateWallpaperScreens(connected, choice);
    }

    private Task SetWallpaperScreensAsync(WallpaperChoice choice)
    {
        _settings.WallpaperAllScreens = choice.AllScreens;
        _settings.WallpaperScreenDeviceNames = choice.DeviceNames.ToList();
        _settingsService?.Save(_settings);
        ApplyWallpaperScreens();
        return Task.CompletedTask;
    }

    private Task PreviewVolumeAsync(int volume)
    {
        if (_quitting || _host is null)
        {
            return Task.CompletedTask;
        }

        _settings.Volume = WallpaperHost.ClampVolume(volume);
        return _host.SetVolumeAsync(_settings.Volume);
    }

    private Task CommitVolumeAsync(int volume)
    {
        _settings.Volume = WallpaperHost.ClampVolume(volume);
        _settingsService?.Save(_settings);
        RefreshTrayStatus();
        return _host is null || _quitting
            ? Task.CompletedTask
            : _host.SetVolumeAsync(_settings.Volume);
    }

    private Task PreviewBrightnessAsync(int brightness)
    {
        if (_quitting || _host is null)
        {
            return Task.CompletedTask;
        }

        _settings.MaxBrightness = WallpaperHost.ClampBrightness(brightness);
        var applied = ScheduledBrightness();
        _tray?.UpdateAppliedBrightness(_settings.MaxBrightness, applied);
        return _host.SetBrightnessAsync(applied);
    }

    private Task CommitBrightnessAsync(int brightness)
    {
        _settings.MaxBrightness = WallpaperHost.ClampBrightness(brightness);
        _settingsService?.Save(_settings);
        RefreshTrayStatus();
        return _host is null || _quitting
            ? Task.CompletedTask
            : _host.SetBrightnessAsync(ScheduledBrightness());
    }

    private int ScheduledBrightness() =>
        BrightnessSchedule.EffectiveBrightness(
            _settings.DimAtSiteNight,
            _settings.MaxBrightness,
            PlayingCatalogStream()?.TimeZone ?? PlayingRecordingTimeZone(),
            DateTimeOffset.Now);

    private string? PlayingRecordingTimeZone()
    {
        var title = FindPlayingRecordingTitle();
        if (title is null || _catalogService is null)
        {
            return null;
        }

        return _catalogService.FamilyFriendlyCategories
            .SelectMany(category => category.Streams)
            .FirstOrDefault(stream => string.Equals(stream.ChannelId, RecordedBroadcasts.DustupsRanchChannelId, StringComparison.Ordinal))
            ?.TimeZone;
    }

    private void ApplyScheduledBrightness()
    {
        if (_quitting || _host is null)
        {
            return;
        }

        var applied = ScheduledBrightness();
        _tray?.UpdateAppliedBrightness(_settings.MaxBrightness, applied);
        _ = _host.SetBrightnessAsync(applied);
    }

    private Task ToggleSiteNightDimAsync()
    {
        if (_quitting || _settingsService is null)
        {
            return Task.CompletedTask;
        }

        _settings.DimAtSiteNight = !_settings.DimAtSiteNight;
        _settingsService.Save(_settings);
        _tray?.UpdateSiteNightDim(_settings.DimAtSiteNight);
        ApplyScheduledBrightness();
        return Task.CompletedTask;
    }

    private Task ShowQuietHoursAsync()
    {
        if (_quitting || _settingsService is null)
        {
            return Task.CompletedTask;
        }

        var dialog = new QuietHoursDialog(
            _settings.QuietHoursEnabled,
            _settings.QuietHoursStartMinutes,
            _settings.QuietHoursEndMinutes);
        var accepted = dialog.ShowDialog() == true;
        if (_quitting || !accepted)
        {
            return Task.CompletedTask;
        }

        _settings.QuietHoursEnabled = dialog.EnabledHours;
        _settings.QuietHoursStartMinutes = dialog.StartMinutes;
        _settings.QuietHoursEndMinutes = dialog.EndMinutes;
        _settingsService.Save(_settings);
        _tray?.UpdateQuietHours(_settings.QuietHoursEnabled);
        var quietChanged = NoteQuietHoursChange();
        if (quietChanged)
        {
            _ = SyncPlaybackHoldAsync(_quietHold ? "quiet-hours" : "quiet-hours-end");
        }

        RefreshTrayStatus();
        if (QuietHours.ShouldAnnounce(initialSample: false, quietChanged))
        {
            AnnounceQuietHours();
        }
        return Task.CompletedTask;
    }

    /// <summary>Tray click only. Startup and the foreground timer do not call this.</summary>
    private Task ShowUpdateCheckAsync()
    {
        if (_quitting)
        {
            return Task.CompletedTask;
        }

        var dialog = new UpdateCheckDialog();
        dialog.ShowDialog();
        return Task.CompletedTask;
    }

    private async Task OpenDonationAsync()
    {
        var stream = PlayingCatalogStream();
        if (DonationLinks.MenuText(stream, _settings.NoLiveStream) is null
            || !DonationLinks.TryNormalize(stream?.DonationUrl, out var url))
        {
            _tray?.UpdateDonation(null, null);
            return;
        }

        ShowDonationChecking(aboutPage: false);
        var open = url;
        try
        {
            var resolved = await DonationLinks.ResolveBrowserUrlAsync(url, stream?.AboutUrl);
            if (string.IsNullOrEmpty(resolved))
            {
                CloseDonationPageWindow();
                NotePrivateDonation(url);
                return;
            }

            if (DonationLinks.TryNormalize(resolved, out var safe))
            {
                open = safe;
            }

            if (!string.Equals(open, url, StringComparison.Ordinal))
            {
                AppLog.Info($"Donation page blocked a direct open; opening {YouTubeUrlHelper.HostForLog(open)}.");
            }
        }
        catch (Exception ex)
        {
            AppLog.Warn($"Could not check the donation page: {ex.Message}");
        }

        if (_quitting)
        {
            return;
        }

        var followed = await DonationLinks.ResolveDonationRedirectsAsync(open, DonationHostMayOpen);
        if (followed.HostRefused || followed.Refusal == DonationLinks.DonationOpenRefusal.UnexpectedHost)
        {
            CloseDonationPageWindow();
            NoteUnexpectedDonationHost(open, aboutPage: false);
            return;
        }

        if (followed.Check != DonationLinks.PublicAddressCheck.Public
            || string.IsNullOrEmpty(followed.Url)
            || followed.Refusal != DonationLinks.DonationOpenRefusal.None)
        {
            CloseDonationPageWindow();
            NoteDonationRefusal(open, followed);
            return;
        }

        open = followed.Url;

        var donationCheck = await DonationLinks.ClassifyPublicAddressAsync(open);
        if (donationCheck != DonationLinks.PublicAddressCheck.Public)
        {
            CloseDonationPageWindow();
            NoteBlockedOpen(open, donationCheck);
            return;
        }

        if (!DonationHostMayOpen(open))
        {
            CloseDonationPageWindow();
            NoteUnexpectedDonationHost(open, aboutPage: false);
            return;
        }

        var donationRecheck = await DonationLinks.CheckAndSelectPublicAddressAsync(open);
        if (donationRecheck.Check != DonationLinks.PublicAddressCheck.Public || donationRecheck.Address is null)
        {
            CloseDonationPageWindow();
            NoteBlockedOpen(open, donationRecheck.Check);
            return;
        }

        await OpenCheckedPageAsync(open, donationRecheck.Address, aboutPage: false);
    }

    private async Task OpenCheckedPageAsync(string url, System.Net.IPAddress address, bool aboutPage)
    {
        if (_quitting || DonationLinks.IsNonPublicAddress(address))
        {
            if (DonationLinks.IsNonPublicAddress(address))
            {
                NoteBlockedOpen(url, DonationLinks.PublicAddressCheck.Private, aboutPage);
            }

            return;
        }

        try
        {
            if (_donationPageWindow is null)
            {
                var window = new DonationPageWindow();
                window.Closed += (_, _) =>
                {
                    if (ReferenceEquals(_donationPageWindow, window))
                    {
                        _donationPageWindow = null;
                    }
                };
                _donationPageWindow = window;
            }

            await _donationPageWindow.ShowPageAsync(
                url,
                address,
                DonationHostMayOpen,
                aboutPage,
                (blockedUrl, check, about) => NoteBlockedOpen(blockedUrl, check, about),
                NoteUnexpectedDonationHost);
        }
        catch (Exception ex)
        {
            AppLog.Warn(
                aboutPage
                    ? $"Could not open the project about page: {ex.Message}"
                    : $"Could not open the donation page: {ex.Message}");
        }
    }

    private void NotePrivateDonation(string url) =>
        NoteBlockedOpen(url, DonationLinks.PublicAddressCheck.Private, aboutPage: false);

    private void NoteDonationRefusal(string url, DonationLinks.DonationOpenResult result)
    {
        var message = DonationLinks.DonationRefusalMessage(result);
        AppLog.Warn($"Link for {YouTubeUrlHelper.HostForLog(url)} stayed closed: {message.Detail}");
        CloseTrayPointer();
        _trayPointer = TrayPointerWindow.TryShow(message.Title, message.Detail);
    }

    private void NoteBlockedOpen(string url, DonationLinks.PublicAddressCheck check, bool aboutPage = false)
    {
        var lookupFailed = check == DonationLinks.PublicAddressCheck.LookupFailed;
        AppLog.Warn(
            lookupFailed
                ? $"Link for {YouTubeUrlHelper.HostForLog(url)} could not be looked up; not opening it."
                : $"Link for {YouTubeUrlHelper.HostForLog(url)} points at a private network; not opening it.");
        CloseTrayPointer();
        _trayPointer = TrayPointerWindow.TryShow(
            DonationLinks.BlockedOpenTitle(aboutPage, check),
            lookupFailed ? DonationLinks.LookupFailedDetail : DonationLinks.PrivateNetworkDetail);
    }

    private async Task OpenAboutProjectAsync()
    {
        var stream = PlayingCatalogStream();
        if (DonationLinks.AboutMenuText(stream, _settings.NoLiveStream) is null
            || !DonationLinks.TryNormalize(stream?.AboutUrl, out var url))
        {
            _tray?.UpdateAboutProject(null, null);
            return;
        }

        ShowDonationChecking(aboutPage: true);
        var about = await DonationLinks.ResolveAboutBrowserUrlAsync(url, DonationHostMayOpen);
        if (about.HostRefused)
        {
            CloseDonationPageWindow();
            NoteUnexpectedDonationHost(url, aboutPage: true);
            return;
        }

        if (about.Check != DonationLinks.PublicAddressCheck.Public || string.IsNullOrEmpty(about.Url))
        {
            CloseDonationPageWindow();
            NoteBlockedOpen(
                url,
                about.Check == DonationLinks.PublicAddressCheck.Public
                    ? DonationLinks.PublicAddressCheck.Private
                    : about.Check,
                aboutPage: true);
            return;
        }

        if (_quitting)
        {
            return;
        }

        if (!DonationHostMayOpen(about.Url))
        {
            CloseDonationPageWindow();
            NoteUnexpectedDonationHost(about.Url, aboutPage: true);
            return;
        }

        var aboutRecheck = await DonationLinks.CheckAndSelectPublicAddressAsync(about.Url);
        if (aboutRecheck.Check != DonationLinks.PublicAddressCheck.Public || aboutRecheck.Address is null)
        {
            CloseDonationPageWindow();
            NoteBlockedOpen(about.Url, aboutRecheck.Check, aboutPage: true);
            return;
        }

        await OpenCheckedPageAsync(about.Url, aboutRecheck.Address, aboutPage: true);
    }

    private string ResolveCurrentStreamName()
    {
        if (_settings.NoLiveStream)
        {
            return CatalogMenuLayout.NoLiveStreamStatus;
        }

        if (!string.IsNullOrWhiteSpace(_settings.SelectedStreamId))
        {
            var named = _catalogService?.FindById(_settings.SelectedStreamId);
            if (named is not null)
            {
                return named.Name;
            }
        }

        var recordedTitle = FindPlayingRecordingTitle();
        if (!string.IsNullOrWhiteSpace(recordedTitle))
        {
            return recordedTitle;
        }

        var byUrl = _catalogService?.FindByUrl(_settings.LastUrl);
        return byUrl?.Name ?? "Custom YouTube URL";
    }

    private async Task ReloadAsync()
    {
        if (_quitting || _host is null)
        {
            return;
        }

        await NavigateCurrentAsync(force: true);
    }

    private void StartQuitSignalWatcher()
    {
        try
        {
            _quitSignal = new EventWaitHandle(false, EventResetMode.AutoReset, QuitEventName);
            // Drain any stale signal left from a previous session.
            while (_quitSignal.WaitOne(0))
            {
            }

            _quitWait = ThreadPool.RegisterWaitForSingleObject(
                _quitSignal,
                (_, _) =>
                {
                    try
                    {
                        Dispatcher.InvokeAsync(() => QueueUi(QuitAsync));
                    }
                    catch (Exception ex)
                    {
                        AppLog.Warn($"Quit signal dispatch failed: {ex.Message}");
                    }
                },
                state: null,
                millisecondsTimeOutInterval: -1,
                executeOnlyOnce: false);

            AppLog.Info($"Listening for quit signal '{QuitEventName}'.");
        }
        catch (Exception ex)
        {
            AppLog.Warn($"Could not start quit signal watcher: {ex.Message}");
        }
    }

    private void StopQuitSignalWatcher()
    {
        try
        {
            _quitWait?.Unregister(null);
            _quitWait = null;
        }
        catch
        {
            // ignore
        }

        try
        {
            _quitSignal?.Dispose();
            _quitSignal = null;
        }
        catch
        {
            // ignore
        }
    }

    private void CloseTransientDialogs()
    {
        try
        {
            foreach (Window window in Windows)
            {
                if (ReferenceEquals(window, _host))
                {
                    continue;
                }

                try
                {
                    window.Close();
                }
                catch
                {
                    // ignore
                }
            }
        }
        catch
        {
            // ignore
        }
    }

    private void CloseTrayPointer()
    {
        var pointer = _trayPointer;
        _trayPointer = null;
        if (pointer is null)
        {
            return;
        }

        try
        {
            pointer.Close();
        }
        catch (Exception ex)
        {
            AppLog.Warn($"Tray pointer close: {ex.Message}");
        }
    }

    private async Task QuitAsync()
    {
        if (_quitting)
        {
            return;
        }

        _quitting = true;
        _availabilityLog?.Flush();
        BumpSwitchGeneration();
        EndLoad();
        _liveFollowTimer?.Stop();
        _liveFollowTimer = null;
        _catalogAvailabilityTimer?.Stop();
        _catalogAvailabilityTimer = null;
        _recordedBroadcastTimer?.Stop();
        _recordedBroadcastTimer = null;
        _foregroundDemandTimer?.Stop();
        _foregroundDemandTimer = null;
        try
        {
            _catalogProbeCts?.Cancel();
            _liveLookupCts.Cancel();
        }
        catch
        {
            // ignore
        }
        AppLog.Info("Quit requested — tearing down.");
        CloseTrayPointer();
        _tray?.BeginQuitVisual();
        CloseTransientDialogs();
        StopQuitSignalWatcher();

        try
        {
            SystemEvents.DisplaySettingsChanged -= OnDisplaySettingsChanged;
            SystemEvents.SessionSwitch -= OnSessionSwitch;
        }
        catch
        {
            // ignore
        }

        var heldNavLock = false;
        try
        {
            // Hold the nav lock through teardown so no navigate resumes mid-dispose.
            heldNavLock = await _navLock.WaitAsync(QuitNavigationLockWait);
            if (!heldNavLock)
            {
                AppLog.Warn("Nav lock still held on quit; stopping navigation and waiting for it to release.");
                heldNavLock = await _navLock.WaitAsync(QuitNavigationStopWait);
                if (!heldNavLock)
                {
                    AppLog.Warn("Navigation did not release the lock; disposing the WebView after the wait.");
                }
            }
        }
        catch (Exception ex)
        {
            AppLog.Warn($"Nav lock drain on quit: {ex.Message}");
        }

        try
        {
            try
            {
                if (_liveChatWindow is not null)
                {
                    RememberLiveChatPlacement(_liveChatWindow);
                }

                _settingsService?.Save(_settings);
            }
            catch (Exception ex)
            {
                AppLog.Warn($"Settings save on quit: {ex.Message}");
            }

            try
            {
                _screenSurfaces?.Dispose();
                _screenSurfaces = null;
                _desktop?.Dispose();
                _desktop = null;
            }
            catch (Exception ex)
            {
                AppLog.Warn($"Desktop detach on quit: {ex.Message}");
            }

            try
            {
                if (_host is not null)
                {
                    await _host.DrainPlayerWorkAsync(QuitPlayerDrainWait);
                }
            }
            catch (Exception ex)
            {
                AppLog.Warn($"Player drain on quit: {ex.Message}");
            }

            try
            {
                CloseLiveChatWindow();
                CloseDonationPageWindow();
            }
            catch (Exception ex)
            {
                AppLog.Warn($"Live chat close on quit: {ex.Message}");
            }

            try
            {
                if (_host is not null)
                {
                    var dispose = _host.DisposeWebViewAsync();
                    var finished = await Task.WhenAny(dispose, Task.Delay(QuitWebViewDisposeWait));
                    if (!ReferenceEquals(finished, dispose))
                    {
                        AppLog.Warn("WebView dispose timed out; continuing quit.");
                    }
                    else
                    {
                        await dispose;
                    }

                    _host.Close();
                    _host = null;
                }
            }
            catch (Exception ex)
            {
                AppLog.Warn($"Host close on quit: {ex.Message}");
                _host = null;
            }

            try
            {
                _tray?.Dispose();
                _tray = null;
            }
            catch (Exception ex)
            {
                AppLog.Warn($"Tray dispose on quit: {ex.Message}");
            }
        }
        finally
        {
            if (heldNavLock)
            {
                try { _navLock.Release(); } catch { /* ignore */ }
            }
        }

        Shutdown();
    }

    protected override void OnExit(ExitEventArgs e)
    {
        _quitting = true;
        _availabilityLog?.Flush();
        _foregroundDemandTimer?.Stop();
        _foregroundDemandTimer = null;
        try
        {
            SystemEvents.DisplaySettingsChanged -= OnDisplaySettingsChanged;
            SystemEvents.SessionSwitch -= OnSessionSwitch;
        }
        catch
        {
            // ignore
        }

        try
        {
            _screenSurfaces?.Dispose();
            _screenSurfaces = null;
            _desktop?.Dispose();
            _desktop = null;
        }
        catch
        {
            // ignore
        }

        try
        {
            CloseTrayPointer();
            _tray?.Dispose();
            _tray = null;
        }
        catch
        {
            // ignore
        }

        var host = _host;
        _host = null;
        if (host is not null)
        {
            try
            {
                var dispose = host.DisposeWebViewAsync();
                if (!dispose.IsCompleted)
                {
                    AppLog.Warn("WebView dispose was still running at exit.");
                }
            }
            catch
            {
                // ignore
            }
        }

        try
        {
            StopQuitSignalWatcher();
        }
        catch
        {
            // ignore
        }

        try
        {
            if (_instanceMutex is not null)
            {
                try { _instanceMutex.ReleaseMutex(); } catch { /* ignore */ }
                _instanceMutex.Dispose();
                _instanceMutex = null;
            }
        }
        catch
        {
            // ignore
        }

        base.OnExit(e);
    }
}
