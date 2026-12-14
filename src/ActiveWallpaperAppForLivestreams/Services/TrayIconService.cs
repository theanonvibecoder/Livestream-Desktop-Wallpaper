using System.Drawing;
using System.Reflection;
using System.Windows.Forms;
using ActiveWallpaperAppForLivestreams.Models;
using Microsoft.Win32;

namespace ActiveWallpaperAppForLivestreams.Services;

public sealed class TrayIconService : IDisposable
{
    private readonly NotifyIcon _notifyIcon;
    private readonly ContextMenuStrip _menu;
    private readonly ToolStripMenuItem _statusItem;
    private readonly ToolStripMenuItem _muteItem;
    private readonly ToolStripMenuItem _volumeCaption;
    private readonly TrackBar _volumeTrack;
    private readonly ToolStripControlHost _volumeHost;
    private readonly ToolStripMenuItem _brightnessCaption;
    private readonly TrackBar _brightnessTrack;
    private readonly ToolStripControlHost _brightnessHost;
    private readonly ToolStripMenuItem _quietHoursItem;
    private readonly ToolStripMenuItem _siteNightDimItem;
    private readonly ToolStripMenuItem _screensRoot;
    private readonly ToolStripMenuItem _donateItem;
    private readonly ToolStripMenuItem _aboutProjectItem;
    private readonly ToolStripMenuItem _unexpectedHostItem;
    private readonly ToolStripMenuItem _pauseItem;
    private readonly ToolStripMenuItem _noticeItem;
    private readonly ToolStripMenuItem _catalogRoot;
    private readonly ToolStripMenuItem _firstAvailableItem;
    private readonly ToolStripMenuItem _nextLiveItem;
    private readonly ToolStripMenuItem _autoFirstAvailableItem;
    private readonly ToolStripMenuItem _clearWebViewDataItem;
    private readonly ToolStripMenuItem _liveChatItem;
    private readonly ToolStripMenuItem _transportItem;
    private readonly ToolStripSeparator _transportSeparator = new() { Visible = false };
    private readonly SynchronizationContext? _ui;
    private Icon? _ownedIcon;
    private int _iconSlot;
    private bool _disposed;
    private bool _muted = true;
    private bool _paused;
    private bool _showUnavailableNotice = true;
    private string _statusText = "Starting…";
    private bool _catalogRebuildDeferred;
    private IReadOnlyList<StreamCategory>? _deferredCategories;
    private string? _deferredSelectedStreamId;
    private IReadOnlyDictionary<string, bool>? _deferredAvailability;
    private bool _deferredSweepRunning;
    private RecordedBroadcasts.Menu? _deferredRecorded;
    private string? _deferredRecordingUrl;
    private bool _deferredNoLiveStream;
    private IReadOnlyList<string> _recentIds = Array.Empty<string>();
    private IReadOnlyList<string>? _deferredRecentIds;
    private string _typeAhead = string.Empty;
    private DateTime _typeAheadAt = DateTime.MinValue;
    private ToolStripMenuItem? _typeAheadItem;
    private IReadOnlyList<StreamCategory> _catalogCategories = Array.Empty<StreamCategory>();
    private bool _deferredFirstAvailableEnabled = true;
    private string? _deferredFirstAvailableToolTip;
    private bool _noLiveStream;
    private string? _donateUrl;
    private string? _aboutProjectUrl;
    private int _volume = 100;
    private int _committedVolume = 100;
    private bool _volumeInternal;
    private int _brightness = 100;
    private int _appliedBrightness = -1;
    private int _appliedForChosen = -1;
    private int _committedBrightness = 100;
    private bool _brightnessInternal;
    private PlaybackHold.Kind _hold;
    private Font? _donateFont;
    private Font? _liveChatFont;
    private System.Windows.Forms.Timer? _balloonTimer;
    private int _balloonToken;
    private bool _screensDeferred;
    private IReadOnlyList<WallpaperScreen> _deferredConnectedScreens = Array.Empty<WallpaperScreen>();
    private WallpaperChoice _deferredScreenChoice = WallpaperChoice.PrimaryOnly;

    private static readonly MethodInfo? ShowContextMenuMethod =
        typeof(NotifyIcon).GetMethod(
            "ShowContextMenu",
            BindingFlags.Instance | BindingFlags.NonPublic,
            binder: null,
            Type.EmptyTypes,
            modifiers: null);

    public event EventHandler? SetUrlRequested;
    public event EventHandler? PickStreamRequested;
    public event EventHandler? MuteToggled;
    public event EventHandler<int>? VolumeChanging;
    public event EventHandler<int>? VolumeChanged;
    public event EventHandler<int>? BrightnessChanging;
    public event EventHandler<int>? BrightnessChanged;
    public event EventHandler? QuietHoursRequested;
    public event EventHandler? SiteNightDimToggled;
    public event EventHandler? UpdateCheckRequested;
    public event EventHandler? PauseToggled;
    internal event EventHandler<WallpaperChoice>? WallpaperScreensChanged;
    public event EventHandler? DonateRequested;
    public event EventHandler? AboutProjectRequested;
    public event EventHandler? UnexpectedDonationHostsToggled;
    public event EventHandler? ChecksRequested;
    public event EventHandler? TransportRequested;
    public event EventHandler? FirstAvailableRequested;
    public event EventHandler? NextLiveStreamRequested;
    public event EventHandler? AutoFirstAvailableToggled;
    public event EventHandler? ClearWebViewDataToggled;
    public event EventHandler? LiveChatToggled;
    public event EventHandler? UnavailableNoticeToggled;
    public event EventHandler? ReloadRequested;
    public event EventHandler? AboutRequested;
    public event EventHandler? QuitRequested;
    public event EventHandler<CatalogStream>? CatalogStreamSelected;
    public event EventHandler? NoLiveStreamRequested;

    public TrayIconService()
    {
        _statusItem = new ToolStripMenuItem("Playing: Starting…")
        {
            Enabled = false,
            AccessibleRole = AccessibleRole.StaticText
        };

        _donateItem = new ToolStripMenuItem("Donate")
        {
            Visible = false
        };
        _donateItem.Click += (_, _) =>
        {
            if (!_disposed && _donateUrl is not null)
            {
                DonateRequested?.Invoke(this, EventArgs.Empty);
            }
        };

        _aboutProjectItem = new ToolStripMenuItem("About project")
        {
            Visible = false
        };
        _aboutProjectItem.Click += (_, _) =>
        {
            if (!_disposed && _aboutProjectUrl is not null)
            {
                AboutProjectRequested?.Invoke(this, EventArgs.Empty);
            }
        };

        _unexpectedHostItem = new ToolStripMenuItem(DonationLinks.UnexpectedHostOverrideCaption)
        {
            CheckOnClick = false,
            Checked = false,
            Visible = PackageFeatures.DonationsEnabled,
            ToolTipText = "Off. Donation and About pages open only on catalog hosts."
        };
        _unexpectedHostItem.Click += (_, _) =>
        {
            if (!_disposed)
            {
                UnexpectedDonationHostsToggled?.Invoke(this, EventArgs.Empty);
            }
        };

        _volumeCaption = new ToolStripMenuItem(VolumeCaption(100))
        {
            Enabled = false
        };
        _volumeTrack = new TrackBar
        {
            Minimum = 0,
            Maximum = 100,
            TickFrequency = 25,
            SmallChange = 5,
            LargeChange = 10,
            Value = 100,
            Width = 168,
            Height = 32,
            AutoSize = false
        };
        _volumeTrack.ValueChanged += (_, _) =>
        {
            if (_disposed || _volumeInternal)
            {
                return;
            }

            _volume = _volumeTrack.Value;
            _volumeCaption.Text = VolumeCaption(_volume);
            ApplySliderAccessibility();
            VolumeChanging?.Invoke(this, _volume);
        };
        _volumeTrack.MouseUp += (_, _) => CommitVolume();
        _volumeTrack.KeyUp += (_, _) => CommitVolume();
        _volumeHost = new ToolStripControlHost(_volumeTrack)
        {
            AutoSize = false,
            Width = 180,
            Height = 36,
            Margin = new Padding(12, 2, 8, 2)
        };
        _volumeHost.ToolTipText = "Volume used when audio is on. Mute still silences the stream.";
        _volumeHost.AccessibleName = "Volume";
        _volumeTrack.AccessibleName = "Volume";

        _brightnessCaption = new ToolStripMenuItem(BrightnessCaption(100))
        {
            Enabled = false
        };
        _brightnessTrack = new TrackBar
        {
            Minimum = 0,
            Maximum = 100,
            TickFrequency = 25,
            SmallChange = 5,
            LargeChange = 10,
            Value = 100,
            Width = 168,
            Height = 32,
            AutoSize = false
        };
        _brightnessTrack.ValueChanged += (_, _) =>
        {
            if (_disposed || _brightnessInternal)
            {
                return;
            }

            _brightness = _brightnessTrack.Value;
            _brightnessCaption.Text = BrightnessCaption(_brightness, _appliedBrightness < 0 ? _brightness : AppliedForChoice(_brightness));
            ApplySliderAccessibility();
            BrightnessChanging?.Invoke(this, _brightness);
        };
        _brightnessTrack.MouseUp += (_, _) => CommitBrightness();
        _brightnessTrack.KeyUp += (_, _) => CommitBrightness();
        _brightnessHost = new ToolStripControlHost(_brightnessTrack)
        {
            AutoSize = false,
            Width = 180,
            Height = 36,
            Margin = new Padding(12, 2, 8, 2)
        };
        _brightnessHost.ToolTipText = "How bright the video can look. This does not change the volume.";
        _brightnessHost.AccessibleName = "Brightness";
        _brightnessTrack.AccessibleName = "Brightness";

        _quietHoursItem = new ToolStripMenuItem(QuietHours.MenuCaption)
        {
            ToolTipText = "Pause the wallpaper between two local times. Nothing is scheduled until you turn this on."
        };
        _quietHoursItem.Click += (_, _) =>
        {
            if (!_disposed)
            {
                QuietHoursRequested?.Invoke(this, EventArgs.Empty);
            }
        };

        _siteNightDimItem = new ToolStripMenuItem(BrightnessSchedule.MenuCaption)
        {
            CheckOnClick = false,
            Checked = false,
            ToolTipText = "Dim the picture outside the playing site's daytime window. This stays off until you turn it on, and it does not change the volume."
        };
        _siteNightDimItem.Click += (_, _) =>
        {
            if (!_disposed)
            {
                SiteNightDimToggled?.Invoke(this, EventArgs.Empty);
            }
        };

        _screensRoot = new ToolStripMenuItem("Screens")
        {
            ToolTipText = "Turn each screen on or off. One picture spans the screens that are on. The last screen stays on."
        };

        _muteItem = new ToolStripMenuItem { CheckOnClick = false };
        _muteItem.Click += (_, _) =>
        {
            if (!_disposed)
            {
                MuteToggled?.Invoke(this, EventArgs.Empty);
            }
        };

        _pauseItem = new ToolStripMenuItem { CheckOnClick = false };
        _pauseItem.Click += (_, _) =>
        {
            if (!_disposed)
            {
                PauseToggled?.Invoke(this, EventArgs.Empty);
            }
        };

        _noticeItem = new ToolStripMenuItem { CheckOnClick = false };
        _noticeItem.Click += (_, _) =>
        {
            if (!_disposed)
            {
                UnavailableNoticeToggled?.Invoke(this, EventArgs.Empty);
            }
        };

        _catalogRoot = new ToolStripMenuItem("Family Friendly streams");
        _firstAvailableItem = CreateItem(
            "Switch to first available livestream",
            () => FirstAvailableRequested?.Invoke(this, EventArgs.Empty));
        // Enabled before any live mark so a click during the startup sweep is accepted.
        _firstAvailableItem.Enabled = true;
        _firstAvailableItem.ToolTipText = CatalogMenuLayout.FirstAvailablePendingToolTip;
        _nextLiveItem = CreateItem(
            CatalogMenuLayout.NextLiveStreamCaption,
            () => NextLiveStreamRequested?.Invoke(this, EventArgs.Empty));
        _nextLiveItem.ToolTipText = "Play the next catalog stream that is already marked live.";
        _autoFirstAvailableItem = new ToolStripMenuItem { CheckOnClick = false };
        _autoFirstAvailableItem.Click += (_, _) =>
        {
            if (!_disposed)
            {
                AutoFirstAvailableToggled?.Invoke(this, EventArgs.Empty);
            }
        };
        ApplyAutoFirstAvailableMenu(_autoFirstAvailableItem, enabled: true);

        _clearWebViewDataItem = new ToolStripMenuItem { CheckOnClick = false };
        _clearWebViewDataItem.Click += (_, _) =>
        {
            if (!_disposed)
            {
                ClearWebViewDataToggled?.Invoke(this, EventArgs.Empty);
            }
        };
        ApplyClearWebViewDataMenu(_clearWebViewDataItem, armed: false);

        _liveChatItem = new ToolStripMenuItem(LiveChatPolicy.MenuCaption)
        {
            CheckOnClick = false,
            Checked = false,
            ToolTipText = "Show YouTube's live chat for the current stream. Chat stays off until you turn it on."
        };
        _liveChatItem.Click += (_, _) =>
        {
            if (!_disposed)
            {
                LiveChatToggled?.Invoke(this, EventArgs.Empty);
            }
        };

        _menu = new ContextMenuStrip
        {
            ShowCheckMargin = true,
            ShowImageMargin = false
        };
        _menu.Items.Add(_statusItem);
        _menu.Items.Add(_donateItem);
        _menu.Items.Add(_aboutProjectItem);
        _menu.Items.Add(_unexpectedHostItem);
        _menu.Items.Add(new ToolStripSeparator());
        _menu.Items.Add(CreateItem("Set YouTube URL…", () => SetUrlRequested?.Invoke(this, EventArgs.Empty)));
        _menu.Items.Add(CreateItem("Browse catalog…", () => PickStreamRequested?.Invoke(this, EventArgs.Empty)));
        _menu.Items.Add(_firstAvailableItem);
        _menu.Items.Add(_nextLiveItem);
        _menu.Items.Add(_autoFirstAvailableItem);
        _menu.Items.Add(new ToolStripSeparator());
        _menu.Items.Add(CreateItem(CheckProgressLog.WindowTitle + "…", () => ChecksRequested?.Invoke(this, EventArgs.Empty)));
        _transportItem = CreateItem(RecordingTransport.WindowTitle + "…", () => TransportRequested?.Invoke(this, EventArgs.Empty));
        ApplyRecordingTransportMenu(_transportItem, available: false);
        _menu.Items.Add(_noticeItem);
        _menu.Items.Add(new ToolStripSeparator());
        _menu.Items.Add(_screensRoot);
        _menu.Items.Add(_quietHoursItem);
        _menu.Items.Add(_siteNightDimItem);
        _menu.Items.Add(_brightnessCaption);
        _menu.Items.Add(_brightnessHost);
        _menu.Items.Add(_volumeCaption);
        _menu.Items.Add(_volumeHost);
        _menu.Items.Add(_muteItem);
        _menu.Items.Add(_pauseItem);
        _menu.Items.Add(CreateItem("Reload stream", () => ReloadRequested?.Invoke(this, EventArgs.Empty)));
        _menu.Items.Add(_clearWebViewDataItem);
        _menu.Items.Add(_liveChatItem);
        _menu.Items.Add(new ToolStripSeparator());
        _menu.Items.Add(CreateItem("Quit " + AppVersion.ProductName, () => QuitRequested?.Invoke(this, EventArgs.Empty)));
        _menu.Items.Add(CreateItem(UpdateCheck.MenuCaption, () => UpdateCheckRequested?.Invoke(this, EventArgs.Empty)));
        _menu.Items.Add(CreateItem("About…", () => AboutRequested?.Invoke(this, EventArgs.Empty)));
        _menu.Items.Add(_catalogRoot);
        // Hidden with the transport row, so Family Friendly streams stays the last visible row.
        _menu.Items.Add(_transportSeparator);
        _menu.Items.Add(_transportItem);
        _menu.Closing += (_, e) =>
        {
            if (e.CloseReason == ToolStripDropDownCloseReason.AppClicked && OutputSliderHasPointer())
            {
                e.Cancel = true;
                return;
            }

            CommitVolume();
            CommitBrightness();
        };
        _menu.Closed += (_, _) =>
        {
            _typeAhead = string.Empty;
            QueueCatalogRebuild();
        };
        _menu.KeyDown += OnCatalogTypeAhead;
        _menu.KeyDown += (_, e) => MoveSelectedSlider(e);
        _menu.KeyUp += (_, _) => CommitSelectedSlider();
        _catalogRoot.DropDown.KeyDown += (_, e) => MoveSelectedSlider(e);
        _catalogRoot.DropDown.KeyDown += OnCatalogTypeAhead;
        _menu.Renderer = Application.RenderWithVisualStyles
            ? new DonateMenuEmphasis.ProfessionalRenderer(_transportItem, _liveChatItem, _donateItem, _aboutProjectItem)
            : new DonateMenuEmphasis.SystemRenderer(_transportItem, _liveChatItem, _donateItem, _aboutProjectItem);
        _menu.Opening += (_, _) =>
        {
            ApplyDonateEmphasis();
            ApplyLiveChatEmphasis();
            ApplyMenuAccessibleDescriptions();
            ApplySliderAccessibility();
        };
        ApplyDonateEmphasis();
        ApplyLiveChatEmphasis();

        ApplyMutePauseLabels();
        ApplyUnavailableNoticeLabel();
        ApplyMenuAccessibleDescriptions();
        ApplySliderAccessibility();
        AnnounceTrayStatus();

        _ui = SynchronizationContext.Current;
        _notifyIcon = new NotifyIcon
        {
            Text = BuildTooltip(),
            Visible = true,
            ContextMenuStrip = _menu,
            BalloonTipIcon = ToolTipIcon.Info
        };
        ApplyLeafIcon();
        _notifyIcon.BalloonTipClosed += (_, _) => _balloonTimer?.Stop();
        SystemEvents.DisplaySettingsChanged += OnDisplaySettingsChanged;

        // Right-click already opens ContextMenuStrip. Left-click uses the same internal path
        // so the menu appears above the icon instead of flashing and closing.
        _notifyIcon.MouseUp += (_, e) =>
        {
            if (!_disposed && ShouldOpenMenuOnMouseUp(e.Button))
            {
                OpenMenu();
            }
        };

        try
        {
            _menu.AccessibleName = AppVersion.ProductName + " menu";
            _notifyIcon.Text = BuildTooltip();
        }
        catch
        {
            // ignore accessibility assignment failures
        }
    }

    internal void UpdateStatus(
        string? streamName,
        bool muted,
        bool paused,
        bool noLiveStream = false,
        PlaybackHold.Kind hold = PlaybackHold.Kind.None)
    {
        if (_disposed)
        {
            return;
        }

        _muted = muted;
        _paused = paused;
        _noLiveStream = noLiveStream;
        _hold = hold;
        _statusText = string.IsNullOrWhiteSpace(streamName) ? "Custom YouTube URL" : streamName.Trim();
        ApplyPlaybackStatusText();
        ApplyMutePauseLabels();
        ApplySliderAccessibility();
        _notifyIcon.Text = BuildTooltip();
    }

    public void UpdateMuteState(bool muted)
    {
        if (_disposed)
        {
            return;
        }

        _muted = muted;
        ApplyMutePauseLabels();
        _notifyIcon.Text = BuildTooltip();
    }

    public void UpdatePauseState(bool paused)
    {
        if (_disposed)
        {
            return;
        }

        _paused = paused;
        ApplyPlaybackStatusText();
        ApplyMutePauseLabels();
        _notifyIcon.Text = BuildTooltip();
    }

    private void ApplyPlaybackStatusText()
    {
        if (_noLiveStream)
        {
            _statusText = CatalogMenuLayout.NoLiveStreamStatus;
            _statusItem.Text = _statusText;
            AnnounceTrayStatus();
            return;
        }

        _statusItem.Text = PlaybackHold.StatusLine(_hold, _paused, EscapeMenuText(_statusText));
        AnnounceTrayStatus();
    }

    /// <summary>The disabled status row names the current status so a screen reader can read the change.</summary>
    private void AnnounceTrayStatus()
    {
        _statusItem.AccessibleName = _statusItem.Text;
        _statusItem.AccessibleDescription = _statusItem.Text;
        try
        {
            _statusItem.AccessibleRole = AccessibleRole.StaticText;
            _menu.AccessibleDescription = _statusItem.Text;
            _statusItem.AccessibilityObject.RaiseAutomationNotification(
                System.Windows.Forms.Automation.AutomationNotificationKind.ItemAdded,
                System.Windows.Forms.Automation.AutomationNotificationProcessing.MostRecent,
                _statusItem.Text);
        }
        catch (Exception ex) when (ex is InvalidOperationException or NotSupportedException)
        {
            // The accessible status name still carries the current wording.
        }
    }

    internal void RebuildCatalogMenu(
        IEnumerable<StreamCategory> categories,
        string? selectedStreamId,
        IReadOnlyDictionary<string, bool>? availability = null,
        bool availabilitySweepRunning = false,
        RecordedBroadcasts.Menu? recorded = null,
        string? selectedRecordingUrl = null,
        bool noLiveStream = false,
        bool firstAvailableEnabled = true,
        string? firstAvailableToolTip = null,
        IReadOnlyList<string>? recentIds = null)
    {
        if (_disposed)
        {
            return;
        }

        // The probe finishes on the UI thread and replaces these items. Doing that while the
        // menu is open disposes the row under the pointer.
        if (!ShouldApplyCatalogRebuild(IsCatalogMenuOpen()))
        {
            _catalogRebuildDeferred = true;
            _deferredCategories = categories as IReadOnlyList<StreamCategory> ?? categories.ToList();
            _deferredSelectedStreamId = selectedStreamId;
            _deferredAvailability = availability;
            _deferredSweepRunning = availabilitySweepRunning;
            _deferredRecorded = recorded;
            _deferredRecordingUrl = selectedRecordingUrl;
            _deferredNoLiveStream = noLiveStream;
            _deferredFirstAvailableEnabled = firstAvailableEnabled;
            _deferredFirstAvailableToolTip = firstAvailableToolTip;
            _deferredRecentIds = recentIds;
            return;
        }

        ApplyCatalogRebuild(
            categories,
            selectedStreamId,
            availability,
            availabilitySweepRunning,
            recorded,
            selectedRecordingUrl,
            noLiveStream,
            firstAvailableEnabled,
            firstAvailableToolTip,
            recentIds);
    }

    /// <summary>A catalog rebuild waits until the tray menu closes.</summary>
    internal static bool ShouldApplyCatalogRebuild(bool menuOpen) => !menuOpen;

    /// <summary>
    /// Menu Closed runs while the click is still hiding the dropdown. Rebuilding on that stack
    /// disposes the dropdown and WinForms throws ObjectDisposedException.
    /// </summary>
    internal static bool RebuildCatalogOnMenuClosedStack() => false;

    /// <summary>Right-click is handled by <see cref="NotifyIcon"/>. Left-click needs the same menu.</summary>
    internal static bool ShouldOpenMenuOnMouseUp(MouseButtons button) => button == MouseButtons.Left;

    /// <summary><see cref="NotifyIcon"/> keeps the real menu opener internal.</summary>
    internal static bool NotifyIconShowsContextMenu => ShowContextMenuMethod is not null;

    private void QueueCatalogRebuild()
    {
        if (_disposed)
        {
            return;
        }

        if (RebuildCatalogOnMenuClosedStack())
        {
            ApplyDeferredCatalogRebuild();
            ApplyDeferredScreenMenu();
            return;
        }

        if (_ui is not null)
        {
            _ui.Post(static state =>
            {
                var tray = (TrayIconService)state!;
                tray.ApplyDeferredCatalogRebuild();
                tray.ApplyDeferredScreenMenu();
            }, this);
            return;
        }

        try
        {
            if (_menu.IsHandleCreated)
            {
                _menu.BeginInvoke(new Action(() =>
                {
                    ApplyDeferredCatalogRebuild();
                    ApplyDeferredScreenMenu();
                }));
                return;
            }
        }
        catch (Exception ex) when (ex is InvalidOperationException or ObjectDisposedException)
        {
            AppLog.Warn($"Could not queue the catalog menu refresh: {ex.Message}");
        }
    }

    private void ApplyDeferredCatalogRebuild()
    {
        if (_disposed || !_catalogRebuildDeferred || _deferredCategories is null)
        {
            return;
        }

        // The menu can be open again before this queued refresh runs.
        if (!ShouldApplyCatalogRebuild(IsCatalogMenuOpen()))
        {
            return;
        }

        var categories = _deferredCategories;
        var selected = _deferredSelectedStreamId;
        var availability = _deferredAvailability;
        var sweepRunning = _deferredSweepRunning;
        var recorded = _deferredRecorded;
        var recordingUrl = _deferredRecordingUrl;
        var noLiveStream = _deferredNoLiveStream;
        var firstAvailableEnabled = _deferredFirstAvailableEnabled;
        var firstAvailableToolTip = _deferredFirstAvailableToolTip;
        var recentIds = _deferredRecentIds;
        _catalogRebuildDeferred = false;
        _deferredCategories = null;
        _deferredAvailability = null;
        _deferredSweepRunning = false;
        _deferredRecorded = null;
        _deferredRecordingUrl = null;
        _deferredNoLiveStream = false;
        _deferredFirstAvailableEnabled = true;
        _deferredFirstAvailableToolTip = null;
        ApplyCatalogRebuild(
            categories,
            selected,
            availability,
            sweepRunning,
            recorded,
            recordingUrl,
            noLiveStream,
            firstAvailableEnabled,
            firstAvailableToolTip,
            recentIds);
        ApplyDeferredScreenMenu();
    }

    private bool IsCatalogMenuOpen()
    {
        if (_disposed || _menu.Visible)
        {
            return !_disposed && _menu.Visible;
        }

        return DropDownIsOpen(_catalogRoot);
    }

    private static bool DropDownIsOpen(ToolStripMenuItem item)
    {
        if (item.DropDown is { Visible: true })
        {
            return true;
        }

        foreach (ToolStripItem child in item.DropDownItems)
        {
            if (child is ToolStripMenuItem nested && DropDownIsOpen(nested))
            {
                return true;
            }
        }

        return false;
    }

    private void ApplyCatalogRebuild(
        IEnumerable<StreamCategory> categories,
        string? selectedStreamId,
        IReadOnlyDictionary<string, bool>? availability,
        bool availabilitySweepRunning,
        RecordedBroadcasts.Menu? recorded,
        string? selectedRecordingUrl,
        bool noLiveStream,
        bool firstAvailableEnabled = true,
        string? firstAvailableToolTip = null,
        IReadOnlyList<string>? recentIds = null)
    {
        if (_disposed)
        {
            return;
        }

        // This rebuild is newer than a snapshot taken while the menu was open.
        _catalogRebuildDeferred = false;
        _deferredCategories = null;
        _deferredSelectedStreamId = null;
        _deferredAvailability = null;
        _deferredSweepRunning = false;
        _deferredRecorded = null;
        _deferredRecordingUrl = null;
        _deferredNoLiveStream = false;
        _deferredFirstAvailableEnabled = true;
        _deferredFirstAvailableToolTip = null;

        var categoryList = categories as IReadOnlyList<StreamCategory> ?? categories.ToList();
        _catalogCategories = categoryList;
        _recentIds = recentIds ?? _recentIds;
        ApplyFirstAvailableItem(firstAvailableEnabled, firstAvailableToolTip);
        DisposeDropDownItems(_catalogRoot);
        _typeAheadItem = new ToolStripMenuItem("Type a name to find a stream")
        {
            Enabled = false,
            ToolTipText = "Type letters while Family Friendly streams is open. The matching stream is highlighted."
        };
        _catalogRoot.DropDownItems.Add(_typeAheadItem);
        _catalogRoot.DropDownItems.Add(CreateNoLiveStreamItem(noLiveStream));
        _catalogRoot.DropDownItems.Add(CreateFolderItem(
            CatalogMenuLayout.RecentStreamsFolder(categoryList, _recentIds, selectedStreamId, availability),
            selectedStreamId,
            selectedRecordingUrl));

        foreach (var folder in CatalogMenuLayout.Build(
            categoryList,
            selectedStreamId,
            availability,
            availabilitySweepRunning,
            recorded,
            selectedRecordingUrl))
        {
            var categoryItem = CreateFolderItem(folder, selectedStreamId, selectedRecordingUrl);
            if (categoryItem.DropDownItems.Count > 0)
            {
                _catalogRoot.DropDownItems.Add(categoryItem);
            }
        }

        if (_catalogRoot.DropDownItems.Count == 0)
        {
            _catalogRoot.DropDownItems.Add(new ToolStripMenuItem("(no Family Friendly streams)") { Enabled = false });
        }

        ApplyMenuAccessibleDescriptions();
    }

    private void ApplyFirstAvailableItem(bool enabled, string? toolTip) =>
        SetFirstAvailableOffer(
            enabled,
            string.IsNullOrWhiteSpace(toolTip) ? CatalogMenuLayout.FirstAvailablePendingToolTip : toolTip);

    /// <summary>
    /// The command stays clickable while checks are still running. A catalog rebuild that is waiting
    /// for the menu to close keeps this offer, so closing the menu does not gray the item out again.
    /// </summary>
    internal void SetFirstAvailableOffer(bool enabled, string toolTip)
    {
        if (_disposed)
        {
            return;
        }

        _firstAvailableItem.Enabled = enabled;
        _firstAvailableItem.ToolTipText = toolTip;
        DescribeFromToolTip(_firstAvailableItem);
        if (_catalogRebuildDeferred)
        {
            _deferredFirstAvailableEnabled = enabled;
            _deferredFirstAvailableToolTip = toolTip;
        }
    }

    /// <summary>Other tray notes. Windows itself raises a shorter request up to about 10 seconds.</summary>
    internal const int InfoBalloonTimeoutMs = 5000;

    public void ShowInfo(string title, string text) =>
        ShowBalloon(title, text, InfoBalloonTimeoutMs, dismissOnTimer: false);

    /// <summary>Quiet hours only. The balloon is closed after <see cref="QuietHours.NoticeTimeoutMs"/>.</summary>
    internal void ShowQuietHoursNotice(string text) =>
        ShowBalloon(QuietHours.NoticeTitle, text, QuietHours.NoticeTimeoutMs, dismissOnTimer: true);

    private void ShowBalloon(string title, string text, int timeoutMs, bool dismissOnTimer)
    {
        if (_disposed || string.IsNullOrWhiteSpace(text))
        {
            return;
        }

        _balloonToken++;
        var token = _balloonToken;
        _balloonTimer?.Stop();
        try
        {
            // Balloon tips truncate; keep copy short.
            var tip = text.Length <= 240 ? text : text[..237] + "…";
            _notifyIcon.BalloonTipIcon = ToolTipIcon.Info;
            _notifyIcon.BalloonTipTitle = title;
            _notifyIcon.BalloonTipText = tip;
            _notifyIcon.ShowBalloonTip(timeoutMs);
        }
        catch
        {
            // Balloon tips are best-effort.
            return;
        }

        if (!dismissOnTimer)
        {
            return;
        }

        _balloonTimer ??= new System.Windows.Forms.Timer();
        _balloonTimer.Tick -= OnBalloonDismissTick;
        _balloonTimer.Tick += OnBalloonDismissTick;
        _balloonTimer.Interval = timeoutMs;
        _balloonTimer.Tag = token;
        _balloonTimer.Start();
    }

    private void OnBalloonDismissTick(object? sender, EventArgs e)
    {
        _balloonTimer?.Stop();
        if (_disposed || _balloonTimer?.Tag is not int token || token != _balloonToken)
        {
            return;
        }

        try
        {
            if (!string.Equals(_notifyIcon.BalloonTipTitle, QuietHours.NoticeTitle, StringComparison.Ordinal))
            {
                return;
            }
        }
        catch (ObjectDisposedException)
        {
            return;
        }

        TrayBalloon.TryHide(_notifyIcon);
    }

    public void BeginQuitVisual()
    {
        if (_disposed)
        {
            return;
        }

        try
        {
            _notifyIcon.Visible = false;
            _menu.Enabled = false;
        }
        catch
        {
            // ignore
        }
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
            _balloonTimer?.Stop();
            _balloonTimer?.Dispose();
            _balloonTimer = null;
        }
        catch
        {
            // ignore
        }

        try
        {
            SystemEvents.DisplaySettingsChanged -= OnDisplaySettingsChanged;
        }
        catch
        {
            // ignore
        }

        try
        {
            _notifyIcon.Visible = false;
            _notifyIcon.ContextMenuStrip = null;
            _notifyIcon.Icon = null;
            _notifyIcon.Dispose();
            _ownedIcon?.Dispose();
            _ownedIcon = null;
        }
        catch
        {
            // ignore
        }

        try
        {
            if (_donateFont is not null)
            {
                _donateItem.Font = _menu.Font;
                _aboutProjectItem.Font = _menu.Font;
                _transportItem.Font = _menu.Font;
                _donateFont.Dispose();
                _donateFont = null;
            }

            if (_liveChatFont is not null)
            {
                _liveChatItem.Font = _menu.Font;
                _liveChatFont.Dispose();
                _liveChatFont = null;
            }

            _menu.Dispose();
        }
        catch
        {
            // ignore
        }
    }

    /// <summary>
    /// Opens the tray menu with Family Friendly streams and Live now expanded.
    /// It does not select a stream.
    /// </summary>
    internal void OpenLiveNow()
    {
        if (_disposed || ShowContextMenuMethod is null)
        {
            return;
        }

        void Expand(object? sender, EventArgs e)
        {
            _menu.Opened -= Expand;
            try
            {
                _catalogRoot.ShowDropDown();
                foreach (ToolStripItem item in _catalogRoot.DropDownItems)
                {
                    if (item is ToolStripMenuItem menu
                        && string.Equals(menu.Text, CatalogMenuLayout.LiveNowFolderName, StringComparison.Ordinal))
                    {
                        menu.ShowDropDown();
                        break;
                    }
                }
            }
            catch (Exception ex)
            {
                AppLog.Warn($"Could not open Live now: {ex.Message}");
            }
        }

        if (_menu.Visible)
        {
            Expand(null, EventArgs.Empty);
            return;
        }

        _menu.Opened += Expand;
        OpenMenu();
    }

    private void OpenMenu()
    {
        if (_disposed)
        {
            return;
        }

        if (ShowContextMenuMethod is null)
        {
            AppLog.Warn("NotifyIcon.ShowContextMenu is missing; a left click cannot open the tray menu.");
            return;
        }

        try
        {
            ShowContextMenuMethod.Invoke(_notifyIcon, null);
        }
        catch (Exception ex)
        {
            AppLog.Warn($"Could not open the tray menu from a left click: {ex.Message}");
        }
    }

    private void ApplyMutePauseLabels()
    {
        ApplyMuteMenu(_muteItem, _muted);

        _pauseItem.Checked = _paused;
        _pauseItem.Text = _paused ? "Resume playback" : "Pause playback";
        _pauseItem.ToolTipText = "Best-effort only — some YouTube embeds ignore pause.";
        DescribeFromToolTip(_pauseItem);
        DescribeFromToolTip(_muteItem);
    }

    /// <summary>Copies each tooltip onto the accessible description, including pause being best-effort.</summary>
    internal void ApplyMenuAccessibleDescriptions()
    {
        if (_disposed)
        {
            return;
        }

        DescribeItems(_menu.Items);
    }

    internal string PauseAccessibleDescription
    {
        get
        {
            ApplyMenuAccessibleDescriptions();
            return _pauseItem.AccessibleDescription ?? string.Empty;
        }
    }

    internal string StatusAccessibleName => _statusItem.AccessibleName ?? string.Empty;

    internal string StatusText => _statusItem.Text ?? string.Empty;

    internal bool StatusItemEnabled => _statusItem.Enabled;

    internal string VolumeAccessibleName
    {
        get
        {
            ApplySliderAccessibility();
            return _volumeTrack.AccessibleName ?? string.Empty;
        }
    }

    internal string BrightnessAccessibleName
    {
        get
        {
            ApplySliderAccessibility();
            return _brightnessTrack.AccessibleName ?? string.Empty;
        }
    }

    private static void DescribeItems(ToolStripItemCollection items)
    {
        foreach (ToolStripItem item in items)
        {
            DescribeFromToolTip(item);
            if (item is ToolStripMenuItem menu && menu.HasDropDownItems)
            {
                DescribeItems(menu.DropDownItems);
            }
        }
    }

    private static void DescribeFromToolTip(ToolStripItem item)
    {
        if (!string.IsNullOrWhiteSpace(item.ToolTipText))
        {
            item.AccessibleDescription = item.ToolTipText;
        }
    }

    private void ApplySliderAccessibility()
    {
        var volumeName = VolumeCaption(_volume);
        _volumeTrack.AccessibleName = volumeName;
        _volumeTrack.AccessibleDescription = volumeName;
        _volumeHost.AccessibleName = volumeName;
        _volumeHost.AccessibleDescription = string.IsNullOrWhiteSpace(_volumeHost.ToolTipText)
            ? volumeName
            : _volumeHost.ToolTipText + " " + volumeName;
        _volumeTrack.TabStop = true;

        var applied = _appliedBrightness < 0 ? _brightness : AppliedForChoice(_brightness);
        var brightnessName = BrightnessCaption(_brightness, applied);
        _brightnessTrack.AccessibleName = brightnessName;
        _brightnessTrack.AccessibleDescription = brightnessName;
        _brightnessHost.AccessibleName = brightnessName;
        _brightnessHost.AccessibleDescription = string.IsNullOrWhiteSpace(_brightnessHost.ToolTipText)
            ? brightnessName
            : _brightnessHost.ToolTipText + " " + brightnessName;
        _brightnessTrack.TabStop = true;
    }

    private ToolStripControlHost? SelectedSliderHost()
    {
        if (_volumeHost.Selected)
        {
            return _volumeHost;
        }

        if (_brightnessHost.Selected)
        {
            return _brightnessHost;
        }

        return null;
    }

    private void MoveSelectedSlider(KeyEventArgs e)
    {
        if (_volumeTrack.Focused || _brightnessTrack.Focused)
        {
            return;
        }

        var host = SelectedSliderHost();
        if (host is null)
        {
            return;
        }

        var track = ReferenceEquals(host, _volumeHost) ? _volumeTrack : _brightnessTrack;
        if (e.KeyCode is Keys.Left or Keys.Down)
        {
            track.Value = Math.Max(track.Minimum, track.Value - track.SmallChange);
            e.Handled = true;
        }
        else if (e.KeyCode is Keys.Right or Keys.Up)
        {
            track.Value = Math.Min(track.Maximum, track.Value + track.SmallChange);
            e.Handled = true;
        }
        else if (e.KeyCode == Keys.Home)
        {
            track.Value = track.Minimum;
            e.Handled = true;
        }
        else if (e.KeyCode == Keys.End)
        {
            track.Value = track.Maximum;
            e.Handled = true;
        }
    }

    private void CommitSelectedSlider()
    {
        if (ReferenceEquals(SelectedSliderHost(), _volumeHost) || _volumeTrack.Focused)
        {
            CommitVolume();
        }

        if (ReferenceEquals(SelectedSliderHost(), _brightnessHost) || _brightnessTrack.Focused)
        {
            CommitBrightness();
        }
    }

    public void UpdateUnavailableNotice(bool show)
    {
        if (_disposed)
        {
            return;
        }

        _showUnavailableNotice = show;
        ApplyUnavailableNoticeLabel();
    }

    private void ApplyUnavailableNoticeLabel() =>
        ApplyUnavailableNoticeMenu(_noticeItem, _showUnavailableNotice);

    public void UpdateRecordingTransport(bool available)
    {
        if (_disposed)
        {
            return;
        }

        ApplyRecordingTransportMenu(_transportItem, available);
        _transportSeparator.Visible = available;
    }

    /// <summary>
    /// Shown and enabled only while a pre-recorded video is the current choice.
    /// A livestream, None, or a custom URL that is not a saved recording hides it.
    /// </summary>
    internal static void ApplyRecordingTransportMenu(ToolStripMenuItem item, bool available)
    {
        item.Visible = available;
        item.Enabled = available;
        item.ToolTipText = available
            ? "Pause, jump, and move through this pre-recorded video."
            : null;
    }

    public void UpdateAutoFirstAvailable(bool enabled)
    {
        if (_disposed)
        {
            return;
        }

        ApplyAutoFirstAvailableMenu(_autoFirstAvailableItem, enabled);
    }

    public void UpdateClearWebViewData(bool armed)
    {
        if (_disposed)
        {
            return;
        }

        ApplyClearWebViewDataMenu(_clearWebViewDataItem, armed);
    }

    /// <summary>A check means the WebView2 folder is deleted the next time the app starts.</summary>
    internal static void ApplyClearWebViewDataMenu(ToolStripMenuItem item, bool armed)
    {
        item.CheckOnClick = false;
        item.Checked = armed;
        item.Text = WebViewProfile.ClearOnNextStartCaption;
        item.ToolTipText = armed
            ? "On. The WebView2 folder is deleted the next time the app starts."
            : "Off. YouTube playback data stays in the WebView2 folder until you turn this on.";
    }

    /// <summary>One checked row. The check means startup auto-switch is on.</summary>
    internal static void ApplyAutoFirstAvailableMenu(ToolStripMenuItem item, bool enabled)
    {
        item.CheckOnClick = false;
        item.Checked = enabled;
        item.Text = "Auto-switch to first livestream";
        item.ToolTipText = enabled
            ? "On. Startup plays the first livestream a check has marked live."
            : "Off. Startup keeps the saved livestream.";
    }

    /// <summary>
    /// The caption is the action. A check beside "Unmute audio" would look like that action is selected.
    /// </summary>
    internal static void ApplyMuteMenu(ToolStripMenuItem item, bool muted)
    {
        item.Checked = false;
        item.Text = muted ? "Unmute audio" : "Mute audio";
        item.ToolTipText = muted ? "Audio is muted." : "Audio is on.";
    }

    /// <summary>
    /// The caption is the action. A check beside "Hide unavailable message" would look like that action is selected.
    /// </summary>
    internal static void ApplyUnavailableNoticeMenu(ToolStripMenuItem item, bool show)
    {
        item.Checked = false;
        item.Text = show ? "Hide unavailable message" : "Show unavailable message";
        item.ToolTipText = show
            ? "The desktop names the selected livestream when it is offline."
            : "The desktop stays blank when the selected livestream is offline.";
    }

    private void OnDisplaySettingsChanged(object? sender, EventArgs e)
    {
        if (_disposed)
        {
            return;
        }

        if (_ui is null)
        {
            ApplyLeafIcon();
            return;
        }

        _ui.Post(_ =>
        {
            if (!_disposed)
            {
                ApplyLeafIcon();
            }
        }, null);
    }

    private void ApplyLeafIcon()
    {
        if (_disposed)
        {
            return;
        }

        var slot = LeafTrayIcon.CurrentTraySlotPixels();
        if (slot == _iconSlot && _ownedIcon is not null)
        {
            return;
        }

        var next = LeafTrayIcon.Create(slot);
        var previous = _ownedIcon;
        _ownedIcon = next;
        _iconSlot = slot;
        _notifyIcon.Icon = next;
        previous?.Dispose();
    }

    /// <summary>
    /// Top-level captions in menu order. Separators and rows that are not placed on the menu are skipped.
    /// <see cref="ToolStripItem.Visible"/> is false until the menu itself is open, so this uses
    /// <see cref="ToolStripItem.Available"/>, which is what hiding a row sets.
    /// </summary>
    internal void UpdateLiveChat(bool shown)
    {
        if (_disposed)
        {
            return;
        }

        _liveChatItem.Checked = shown;
        _liveChatItem.Text = LiveChatPolicy.MenuCaptionFor(shown);
        ApplyLiveChatEmphasis();
        DescribeFromToolTip(_liveChatItem);
    }

    /// <summary>
    /// How the live chat row is drawn: caption, bold, underline, and text color.
    /// </summary>
    internal (string Text, bool Bold, bool Underline, Color ForeColor, bool NeighborBold) LiveChatMenuAppearance()
    {
        ApplyLiveChatEmphasis();
        var neighborBold = _clearWebViewDataItem.Font?.Bold == true;
        return (
            _liveChatItem.Text ?? string.Empty,
            _liveChatItem.Font?.Bold == true,
            _liveChatItem.Font?.Underline == true,
            _liveChatItem.ForeColor,
            neighborBold);
    }

    internal IReadOnlyList<string> MainMenuCaptions()
    {
        var captions = new List<string>();
        foreach (ToolStripItem item in _menu.Items)
        {
            if (item is ToolStripSeparator || string.IsNullOrEmpty(item.Text) || !item.Available)
            {
                continue;
            }

            captions.Add(item.Text);
        }

        return captions;
    }

    /// <summary>
    /// Recording transport is the last main-menu item, with its separator directly above it.
    /// The separator is placed on the menu only while the row is. The row is bold.
    /// </summary>
    internal bool RecordingTransportIsBottomGroup()
    {
        var count = _menu.Items.Count;
        return count >= 2
            && ReferenceEquals(_menu.Items[count - 1], _transportItem)
            && ReferenceEquals(_menu.Items[count - 2], _transportSeparator)
            && _transportSeparator.Available == _transportItem.Available
            && _transportItem.Font is { Bold: true };
    }

    private void OnCatalogTypeAhead(object? sender, KeyEventArgs e)
    {
        if (_disposed || !_catalogRoot.DropDown.Visible)
        {
            return;
        }

        if (e.KeyCode == Keys.Back)
        {
            if (_typeAhead.Length > 0)
            {
                _typeAhead = _typeAhead[..^1];
            }

            e.Handled = true;
            HighlightTypeAhead();
            return;
        }

        if (e.KeyCode == Keys.Escape)
        {
            _typeAhead = string.Empty;
            return;
        }

        var ch = KeyChar(e);
        if (ch is null)
        {
            return;
        }

        if (DateTime.UtcNow - _typeAheadAt > TimeSpan.FromSeconds(1.5))
        {
            _typeAhead = string.Empty;
        }

        _typeAheadAt = DateTime.UtcNow;
        _typeAhead += ch.Value;
        e.Handled = true;
        HighlightTypeAhead();
    }

    private static char? KeyChar(KeyEventArgs e)
    {
        if (e.KeyCode >= Keys.A && e.KeyCode <= Keys.Z)
        {
            return (char)('a' + (e.KeyCode - Keys.A));
        }

        if (e.KeyCode >= Keys.D0 && e.KeyCode <= Keys.D9)
        {
            return (char)('0' + (e.KeyCode - Keys.D0));
        }

        if (e.KeyCode == Keys.Space)
        {
            return ' ';
        }

        return null;
    }

    private void HighlightTypeAhead()
    {
        if (_typeAheadItem is not null)
        {
            _typeAheadItem.Text = string.IsNullOrEmpty(_typeAhead)
                ? "Type a name to find a stream"
                : EscapeMenuText("Search: " + _typeAhead);
        }

        var match = CatalogMenuLayout.TypeAheadMatch(_catalogCategories, _typeAhead);
        if (match is null)
        {
            return;
        }

        var item = FindStreamItem(_catalogRoot.DropDownItems, match.Id);
        if (item is null)
        {
            return;
        }

        item.Select();
        if (item.OwnerItem is ToolStripMenuItem parent)
        {
            parent.ShowDropDown();
            item.Select();
        }
    }

    private static ToolStripMenuItem? FindStreamItem(ToolStripItemCollection items, string streamId)
    {
        foreach (ToolStripItem entry in items)
        {
            if (entry is not ToolStripMenuItem item)
            {
                continue;
            }

            if (item.Tag is CatalogStream stream
                && string.Equals(stream.Id, streamId, StringComparison.OrdinalIgnoreCase))
            {
                return item;
            }

            if (item.HasDropDownItems)
            {
                var nested = FindStreamItem(item.DropDownItems, streamId);
                if (nested is not null)
                {
                    return nested;
                }
            }
        }

        return null;
    }

    private ToolStripMenuItem CreateFolderItem(
        CatalogMenuLayout.Folder folder,
        string? selectedStreamId,
        string? selectedRecordingUrl)
    {
        var categoryItem = new ToolStripMenuItem(EscapeMenuText(folder.Name));
        foreach (var child in folder.Children)
        {
            var nested = CreateFolderItem(child, selectedStreamId, selectedRecordingUrl);
            if (nested.DropDownItems.Count > 0)
            {
                categoryItem.DropDownItems.Add(nested);
            }
        }

        foreach (var row in folder.Rows)
        {
            var recording = row.Stream is not null
                && row.Stream.Id.StartsWith(RecordedBroadcasts.IdPrefix, StringComparison.Ordinal);
            var item = new ToolStripMenuItem(EscapeMenuText(row.Label))
            {
                Checked = row.Stream is not null
                    && (string.Equals(row.Stream.Id, selectedStreamId, StringComparison.OrdinalIgnoreCase)
                        || (recording
                            && selectedRecordingUrl is not null
                            && string.Equals(row.Stream.Url, selectedRecordingUrl, StringComparison.Ordinal))),
                Enabled = row.Stream is not null,
                Tag = row.Stream,
                ToolTipText = row.ToolTip
            };
            if (row.Stream is not null)
            {
                item.Click += (_, _) =>
                {
                    if (_disposed)
                    {
                        return;
                    }

                    if (item.Tag is CatalogStream selected)
                    {
                        CatalogStreamSelected?.Invoke(this, selected);
                    }
                };
            }

            categoryItem.DropDownItems.Add(item);
        }

        return categoryItem;
    }

    /// <summary>ToolStrip mnemonics treat a single ampersand as an access key and hide it.</summary>
    internal static string EscapeMenuText(string text) =>
        text.Replace("&", "&&", StringComparison.Ordinal);

    private ToolStripMenuItem CreateNoLiveStreamItem(bool selected)
    {
        var row = CatalogMenuLayout.NoLiveStreamRow(selected);
        var item = new ToolStripMenuItem(EscapeMenuText(row.Label))
        {
            Checked = row.IsCurrent,
            Enabled = true,
            ToolTipText = row.ToolTip
        };
        item.Click += (_, _) =>
        {
            if (!_disposed)
            {
                NoLiveStreamRequested?.Invoke(this, EventArgs.Empty);
            }
        };
        return item;
    }

    private string BuildTooltip() =>
        FormatTooltip(_noLiveStream, _statusText, _paused, _muted, _volume, _hold);

    /// <summary>
    /// .NET 8 <see cref="NotifyIcon"/> accepts 127 characters. Playback state stays ahead of the
    /// stream name so a long name is the part that is cut.
    /// </summary>
    internal const int TrayTipLimit = 127;

    internal static string FormatTooltip(
        bool noLiveStream,
        string statusText,
        bool paused,
        bool muted,
        int volume = 100,
        PlaybackHold.Kind hold = PlaybackHold.Kind.None)
    {
        var audio = muted ? "muted" : volume >= 100 ? "sound on" : $"sound {Math.Clamp(volume, 0, 100)}%";
        var prefix = AppVersion.ProductName + " " + AppVersion.Display;
        string tip;
        if (noLiveStream)
        {
            tip = prefix + " — no livestream, " + audio;
        }
        else
        {
            var play = PlaybackHold.TooltipWord(hold, paused);
            var name = string.IsNullOrWhiteSpace(statusText) ? "livestream" : statusText.Trim();
            tip = prefix + " — " + play + ", " + audio + " — " + name;
        }

        return tip.Length <= TrayTipLimit ? tip : tip[..TrayTipLimit];
    }

    private ToolStripMenuItem CreateItem(string text, Action action)
    {
        var item = new ToolStripMenuItem(text);
        item.Click += (_, _) =>
        {
            if (!_disposed)
            {
                action();
            }
        };
        return item;
    }

    public void UpdateVolume(int volume)
    {
        if (_disposed)
        {
            return;
        }

        _volume = Math.Clamp(volume, 0, 100);
        _committedVolume = _volume;
        _volumeInternal = true;
        _volumeTrack.Value = _volume;
        _volumeInternal = false;
        _volumeCaption.Text = VolumeCaption(_volume);
        ApplySliderAccessibility();
        _notifyIcon.Text = BuildTooltip();
    }

    public void UpdateDonation(string? label, string? url)
    {
        if (_disposed)
        {
            return;
        }

        if (string.IsNullOrWhiteSpace(label) || !DonationLinks.TryNormalize(url, out var safe))
        {
            _donateUrl = null;
            _donateItem.Visible = false;
            return;
        }

        _donateUrl = safe;
        _donateItem.Text = EscapeMenuText(label);
        _donateItem.ToolTipText = "Opens this project's donation page.";
        ApplyDonateEmphasis();
        _donateItem.Visible = true;
    }

    public void UpdateUnexpectedDonationHosts(bool allowed)
    {
        if (_disposed)
        {
            return;
        }

        _unexpectedHostItem.Checked = allowed;
        _unexpectedHostItem.Text = DonationLinks.UnexpectedHostOverrideCaption;
        _unexpectedHostItem.ToolTipText = allowed
            ? "On. This is advised against, because an unexpected host can be opened."
            : "Off. Donation and About pages open only on catalog hosts.";
    }

    public void UpdateAboutProject(string? label, string? url)
    {
        if (_disposed)
        {
            return;
        }

        if (string.IsNullOrWhiteSpace(label) || !DonationLinks.TryNormalize(url, out var safe))
        {
            _aboutProjectUrl = null;
            _aboutProjectItem.Visible = false;
            return;
        }

        _aboutProjectUrl = safe;
        _aboutProjectItem.Text = EscapeMenuText(label);
        _aboutProjectItem.ToolTipText = "Opens this project's about page.";
        ApplyDonateEmphasis();
        _aboutProjectItem.Visible = true;
    }

    /// <summary>
    /// Bold text and a color chosen for the menu surface. Reapplied when the menu opens
    /// so a theme change is picked up without a timer.
    /// </summary>
    private void ApplyDonateEmphasis()
    {
        if (_disposed)
        {
            return;
        }

        var source = _menu.Font;
        if (_donateFont is null
            || _donateFont.Style != FontStyle.Bold
            || !string.Equals(_donateFont.FontFamily.Name, source.FontFamily.Name, StringComparison.Ordinal)
            || Math.Abs(_donateFont.SizeInPoints - source.SizeInPoints) > 0.1f)
        {
            var next = new Font(source, FontStyle.Bold);
            var previous = _donateFont;
            _donateFont = next;
            _donateItem.Font = next;
            _aboutProjectItem.Font = next;
            _transportItem.Font = next;
            previous?.Dispose();
        }

        var surface = DonateMenuEmphasis.MenuSurface(_menu);
        var color = DonateMenuEmphasis.TextColor(surface, SystemInformation.HighContrast, SystemColors.HotTrack);
        _donateItem.ForeColor = color;
        _aboutProjectItem.ForeColor = color;
        _transportItem.ForeColor = DonateMenuEmphasis.TransportTextColor(
            surface,
            SystemInformation.HighContrast,
            SystemColors.HotTrack);
    }

    /// <summary>
    /// Bold, underlined live chat text in a color chosen for the menu surface.
    /// The caption stays Show live chat, or Hide live chat while chat is open.
    /// </summary>
    private void ApplyLiveChatEmphasis()
    {
        if (_disposed)
        {
            return;
        }

        var source = _menu.Font;
        const FontStyle style = FontStyle.Bold | FontStyle.Underline;
        if (_liveChatFont is null
            || _liveChatFont.Style != style
            || !string.Equals(_liveChatFont.FontFamily.Name, source.FontFamily.Name, StringComparison.Ordinal)
            || Math.Abs(_liveChatFont.SizeInPoints - source.SizeInPoints) > 0.1f)
        {
            var next = new Font(source, style);
            var previous = _liveChatFont;
            _liveChatFont = next;
            _liveChatItem.Font = next;
            previous?.Dispose();
        }

        var surface = DonateMenuEmphasis.MenuSurface(_menu);
        _liveChatItem.ForeColor = DonateMenuEmphasis.LiveChatTextColor(
            surface,
            SystemInformation.HighContrast,
            SystemColors.HotTrack);
    }

    internal void UpdateWallpaperScreens(IReadOnlyList<WallpaperScreen> connected, WallpaperChoice choice)
    {
        if (_disposed)
        {
            return;
        }

        if (!ShouldApplyCatalogRebuild(IsCatalogMenuOpen()))
        {
            _screensDeferred = true;
            _deferredConnectedScreens = connected;
            _deferredScreenChoice = choice;
            return;
        }

        ApplyScreenMenu(connected, choice);
    }

    internal static string VolumeCaption(int volume) => $"Volume {Math.Clamp(volume, 0, 100)}%";

    internal static string BrightnessCaption(int brightness) =>
        BrightnessCaption(brightness, brightness);

    /// <summary>Shows the brightness actually applied. The slider value stays the chosen brightness.</summary>
    internal static string BrightnessCaption(int chosen, int applied)
    {
        var chosenValue = Math.Clamp(chosen, 0, 100);
        var appliedValue = Math.Clamp(applied, 0, 100);
        if (appliedValue == chosenValue)
        {
            return $"Brightness {chosenValue}%";
        }

        return $"Brightness {appliedValue}% (night, chosen {chosenValue}%)";
    }

    private int AppliedForChoice(int chosen)
    {
        if (_appliedBrightness < 0 || _appliedForChosen < 0)
        {
            return chosen;
        }

        if (_appliedBrightness == _appliedForChosen || _appliedForChosen <= 0)
        {
            return chosen;
        }

        return Math.Clamp((int)Math.Round(chosen * (_appliedBrightness / (double)_appliedForChosen)), 0, 100);
    }

    public void UpdateAppliedBrightness(int chosen, int applied)
    {
        if (_disposed)
        {
            return;
        }

        _appliedForChosen = Math.Clamp(chosen, 0, 100);
        _appliedBrightness = Math.Clamp(applied, 0, 100);
        _brightnessCaption.Text = BrightnessCaption(chosen, applied);
        ApplySliderAccessibility();
    }

    public void UpdateBrightness(int brightness)
    {
        if (_disposed)
        {
            return;
        }

        _brightness = Math.Clamp(brightness, 0, 100);
        _committedBrightness = _brightness;
        _brightnessInternal = true;
        _brightnessTrack.Value = _brightness;
        _brightnessInternal = false;
        _brightnessCaption.Text = BrightnessCaption(_brightness, _appliedBrightness < 0 ? _brightness : _appliedBrightness);
        ApplySliderAccessibility();
    }

    public void UpdateSiteNightDim(bool enabled)
    {
        if (_disposed)
        {
            return;
        }

        _siteNightDimItem.Checked = enabled;
        _siteNightDimItem.Text = BrightnessSchedule.Caption(enabled);
    }

    public void UpdateQuietHours(bool enabled)
    {
        if (_disposed)
        {
            return;
        }

        _quietHoursItem.Text = QuietHours.Caption(enabled);
    }

    private void CommitBrightness()
    {
        if (_disposed)
        {
            return;
        }

        var value = _brightnessTrack.Value;
        if (value == _committedBrightness)
        {
            return;
        }

        _committedBrightness = value;
        _brightness = value;
        BrightnessChanged?.Invoke(this, value);
    }

    private void CommitVolume()
    {
        if (_disposed)
        {
            return;
        }

        var value = _volumeTrack.Value;
        if (value == _committedVolume)
        {
            return;
        }

        _committedVolume = value;
        _volume = value;
        VolumeChanged?.Invoke(this, value);
    }

    private bool OutputSliderHasPointer() =>
        SliderHasPointer(_volumeTrack) || SliderHasPointer(_brightnessTrack);

    private static bool SliderHasPointer(TrackBar track)
    {
        try
        {
            return track.Capture
                || track.ClientRectangle.Contains(track.PointToClient(Cursor.Position));
        }
        catch (ObjectDisposedException)
        {
            return false;
        }
    }

    private void ApplyDeferredScreenMenu()
    {
        if (_disposed || !_screensDeferred)
        {
            return;
        }

        if (!ShouldApplyCatalogRebuild(IsCatalogMenuOpen()))
        {
            return;
        }

        var connected = _deferredConnectedScreens;
        var choice = _deferredScreenChoice;
        _screensDeferred = false;
        ApplyScreenMenu(connected, choice);
    }

    private void ApplyScreenMenu(IReadOnlyList<WallpaperScreen> connected, WallpaperChoice choice)
    {
        _screensDeferred = false;
        DisposeDropDownItems(_screensRoot);
        var resolved = WallpaperScreens.Resolve(connected, choice);
        var all = new ToolStripMenuItem("All screens")
        {
            Checked = choice.AllScreens,
            ToolTipText = "Cover every screen, including a monitor plugged in later."
        };
        all.Click += (_, _) =>
        {
            if (_disposed)
            {
                return;
            }

            WallpaperScreensChanged?.Invoke(
                this,
                WallpaperScreens.Toggle(connected, choice, deviceName: null, toggleAll: true));
        };
        _screensRoot.DropDownItems.Add(all);

        if (connected.Count == 0)
        {
            _screensRoot.DropDownItems.Add(new ToolStripMenuItem("No screens found") { Enabled = false });
            return;
        }

        foreach (var screen in connected)
        {
            var deviceName = screen.DeviceName;
            var on = resolved.Any(chosen =>
                string.Equals(chosen.DeviceName, deviceName, StringComparison.OrdinalIgnoreCase));
            var item = new ToolStripMenuItem(EscapeMenuText(WallpaperScreens.OnOffLabel(screen, on)))
            {
                Checked = on,
                ToolTipText = "Turn this screen on or off. " + deviceName
            };
            item.Click += (_, _) =>
            {
                if (_disposed)
                {
                    return;
                }

                WallpaperScreensChanged?.Invoke(
                    this,
                    WallpaperScreens.Toggle(connected, choice, deviceName, toggleAll: false));
            };
            _screensRoot.DropDownItems.Add(item);
        }
    }

    private static void DisposeDropDownItems(ToolStripMenuItem root)
    {
        try
        {
            while (root.DropDownItems.Count > 0)
            {
                var item = root.DropDownItems[0];
                root.DropDownItems.RemoveAt(0);
                if (item is ToolStripMenuItem nested)
                {
                    DisposeDropDownItems(nested);
                }

                item.Dispose();
            }
        }
        catch (ObjectDisposedException)
        {
            // The click that closed the menu may already be tearing this dropdown down.
        }
    }
}
