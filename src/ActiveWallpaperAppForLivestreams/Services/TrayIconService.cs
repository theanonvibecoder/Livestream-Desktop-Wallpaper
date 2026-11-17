using System.Drawing;
using System.Windows.Forms;
using ActiveWallpaperAppForLivestreams.Models;

namespace ActiveWallpaperAppForLivestreams.Services;

public sealed class TrayIconService : IDisposable
{
    private readonly NotifyIcon _notifyIcon;
    private readonly ContextMenuStrip _menu;
    private readonly ToolStripMenuItem _muteItem;
    private readonly ToolStripMenuItem _pauseItem;
    private readonly ToolStripMenuItem _catalogRoot;
    private bool _disposed;

    public event EventHandler? SetUrlRequested;
    public event EventHandler? PickStreamRequested;
    public event EventHandler? MuteToggled;
    public event EventHandler? PauseToggled;
    public event EventHandler? ReloadRequested;
    public event EventHandler? QuitRequested;
    public event EventHandler<CatalogStream>? CatalogStreamSelected;

    public TrayIconService()
    {
        _muteItem = new ToolStripMenuItem("Unmute");
        _muteItem.Click += (_, _) =>
        {
            if (!_disposed)
            {
                MuteToggled?.Invoke(this, EventArgs.Empty);
            }
        };

        _pauseItem = new ToolStripMenuItem("Pause");
        _pauseItem.Click += (_, _) =>
        {
            if (!_disposed)
            {
                PauseToggled?.Invoke(this, EventArgs.Empty);
            }
        };

        _catalogRoot = new ToolStripMenuItem("Streams");

        _menu = new ContextMenuStrip();
        _menu.Items.Add("Set URL…", null, (_, _) =>
        {
            if (!_disposed)
            {
                SetUrlRequested?.Invoke(this, EventArgs.Empty);
            }
        });
        _menu.Items.Add("Browse catalog…", null, (_, _) =>
        {
            if (!_disposed)
            {
                PickStreamRequested?.Invoke(this, EventArgs.Empty);
            }
        });
        _menu.Items.Add(_catalogRoot);
        _menu.Items.Add(new ToolStripSeparator());
        _menu.Items.Add(_muteItem);
        _menu.Items.Add(_pauseItem);
        _menu.Items.Add("Reload", null, (_, _) =>
        {
            if (!_disposed)
            {
                ReloadRequested?.Invoke(this, EventArgs.Empty);
            }
        });
        _menu.Items.Add(new ToolStripSeparator());
        _menu.Items.Add("Quit", null, (_, _) =>
        {
            if (!_disposed)
            {
                QuitRequested?.Invoke(this, EventArgs.Empty);
            }
        });

        _notifyIcon = new NotifyIcon
        {
            Text = $"Active Wallpaper {AppVersion.Display}",
            Icon = SystemIcons.Application,
            Visible = true,
            ContextMenuStrip = _menu
        };

        _notifyIcon.DoubleClick += (_, _) =>
        {
            if (!_disposed)
            {
                PickStreamRequested?.Invoke(this, EventArgs.Empty);
            }
        };
    }

    public void RebuildCatalogMenu(IEnumerable<StreamCategory> categories, string? selectedStreamId)
    {
        if (_disposed)
        {
            return;
        }

        _catalogRoot.DropDownItems.Clear();

        foreach (var category in categories.Where(c => c.FamilyFriendly))
        {
            var categoryItem = new ToolStripMenuItem(category.Name);
            foreach (var stream in category.Streams)
            {
                var item = new ToolStripMenuItem(stream.Name)
                {
                    Checked = string.Equals(stream.Id, selectedStreamId, StringComparison.OrdinalIgnoreCase),
                    Tag = stream
                };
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
                categoryItem.DropDownItems.Add(item);
            }

            if (categoryItem.DropDownItems.Count > 0)
            {
                _catalogRoot.DropDownItems.Add(categoryItem);
            }
        }

        if (_catalogRoot.DropDownItems.Count == 0)
        {
            _catalogRoot.DropDownItems.Add(new ToolStripMenuItem("(no streams)") { Enabled = false });
        }
    }

    public void UpdateMuteState(bool muted)
    {
        if (!_disposed)
        {
            _muteItem.Text = muted ? "Unmute" : "Mute";
        }
    }

    public void UpdatePauseState(bool paused)
    {
        if (!_disposed)
        {
            _pauseItem.Text = paused ? "Resume" : "Pause";
        }
    }

    public void ShowInfo(string title, string text)
    {
        if (_disposed)
        {
            return;
        }

        try
        {
            _notifyIcon.BalloonTipTitle = title;
            _notifyIcon.BalloonTipText = text;
            _notifyIcon.ShowBalloonTip(3000);
        }
        catch
        {
            // Balloon tips are best-effort.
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
            _notifyIcon.Visible = false;
            _notifyIcon.ContextMenuStrip = null;
            _notifyIcon.Dispose();
        }
        catch
        {
            // ignore
        }

        try
        {
            _menu.Dispose();
        }
        catch
        {
            // ignore
        }
    }
}
