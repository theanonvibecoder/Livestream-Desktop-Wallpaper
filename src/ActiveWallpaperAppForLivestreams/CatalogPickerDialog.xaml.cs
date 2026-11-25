using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using ActiveWallpaperAppForLivestreams.Models;
using ActiveWallpaperAppForLivestreams.Services;

namespace ActiveWallpaperAppForLivestreams;

public partial class CatalogPickerDialog : Window
{
    private const string SelectPrompt = "Select a stream to see details.";
    private const string EmptyCatalogMessage = "No Family Friendly streams are available in the catalog.";

    public CatalogStream? SelectedStream { get; private set; }

    public bool SelectedNoLiveStream { get; private set; }

    public event EventHandler<IReadOnlyList<string>>? PinsChanged;

    private readonly IReadOnlyList<StreamCategory> _categories;
    private readonly string? _selectedStreamId;
    private readonly IReadOnlyDictionary<string, bool>? _availability;
    private readonly bool _availabilitySweepRunning;
    private readonly RecordedBroadcasts.Menu? _recorded;
    private readonly string? _selectedRecordingUrl;
    private readonly bool _noLiveStream;
    private List<string> _pins;

    internal CatalogPickerDialog(
        IEnumerable<StreamCategory> categories,
        string? selectedStreamId = null,
        IReadOnlyDictionary<string, bool>? availability = null,
        bool availabilitySweepRunning = false,
        RecordedBroadcasts.Menu? recorded = null,
        string? selectedRecordingUrl = null,
        bool noLiveStream = false,
        IReadOnlyList<string>? pinnedStreamIds = null)
    {
        InitializeComponent();
        _categories = categories as IReadOnlyList<StreamCategory> ?? categories.ToList();
        _selectedStreamId = selectedStreamId;
        _availability = availability;
        _availabilitySweepRunning = availabilitySweepRunning;
        _recorded = recorded;
        _selectedRecordingUrl = selectedRecordingUrl;
        _noLiveStream = noLiveStream;
        _pins = CatalogMenuLayout.NormalizePins(pinnedStreamIds, _categories).ToList();
        FillTree();

        Loaded += (_, _) =>
        {
            Activate();
            CatalogTree.Focus();
        };
    }

    private void FillTree()
    {
        CatalogTree.Items.Clear();
        var any = false;
        var none = CatalogMenuLayout.NoLiveStreamRow(_noLiveStream);
        CatalogTree.Items.Add(new TreeViewItem
        {
            Header = none.Label,
            Tag = CatalogMenuLayout.NoLiveStreamTag,
            IsSelected = none.IsCurrent,
            ToolTip = none.ToolTip
        });

        foreach (var folder in CatalogMenuLayout.Build(
            _categories,
            _selectedStreamId,
            _availability,
            _availabilitySweepRunning,
            _recorded,
            _selectedRecordingUrl,
            _pins))
        {
            CatalogTree.Items.Add(CreateNode(folder, _selectedStreamId, _selectedRecordingUrl, ref any));
        }

        if (!any)
        {
            CatalogTree.Items.Add(new TreeViewItem
            {
                Header = EmptyCatalogMessage,
                IsEnabled = false,
                Focusable = false
            });
        }

        if (_noLiveStream)
        {
            // The tree may not raise selection until it is shown. OK has to work immediately.
            SelectedNoLiveStream = true;
            NotesText.Text = CatalogMenuLayout.NoLiveStreamToolTip;
            OkButton.IsEnabled = true;
        }
        else if (!any)
        {
            NotesText.Text = EmptyCatalogMessage;
            OkButton.IsEnabled = false;
        }
        else if (SelectedStream is null && !SelectedNoLiveStream)
        {
            NotesText.Text = SelectPrompt;
        }

        UpdatePinButton();
    }

    private void Pin_Click(object sender, RoutedEventArgs e)
    {
        if (SelectedStream is not { } stream || !CanPin(stream))
        {
            return;
        }

        _pins = CatalogMenuLayout.TogglePin(_pins, stream.Id, _categories).ToList();
        PinsChanged?.Invoke(this, _pins);
        var keep = stream.Id;
        FillTree();
        SelectStream(keep);
        UpdatePinButton();
    }

    private void UpdatePinButton()
    {
        var stream = SelectedStream;
        var canPin = stream is not null && CanPin(stream);
        PinButton.IsEnabled = canPin;
        var pinned = canPin && CatalogMenuLayout.IsPinned(_pins, stream!.Id);
        PinButton.Content = pinned ? "_Unpin" : "_Pin";
        PinButton.SetValue(System.Windows.Automation.AutomationProperties.NameProperty, pinned ? "Unpin" : "Pin");
    }

    private static bool CanPin(CatalogStream stream) =>
        !stream.Id.StartsWith(RecordedBroadcasts.IdPrefix, StringComparison.Ordinal);

    private void SelectStream(string streamId)
    {
        if (FindItem(CatalogTree.Items, streamId) is { } item)
        {
            item.IsSelected = true;
            item.BringIntoView();
        }
    }

    private static TreeViewItem? FindItem(ItemCollection items, string streamId)
    {
        foreach (var entry in items)
        {
            if (entry is not TreeViewItem item)
            {
                continue;
            }

            if (item.Tag is CatalogStream stream
                && string.Equals(stream.Id, streamId, StringComparison.OrdinalIgnoreCase))
            {
                return item;
            }

            var nested = FindItem(item.Items, streamId);
            if (nested is not null)
            {
                item.IsExpanded = true;
                return nested;
            }
        }

        return null;
    }

    private static TreeViewItem CreateNode(
        CatalogMenuLayout.Folder folder,
        string? selectedStreamId,
        string? selectedRecordingUrl,
        ref bool any)
    {
        var node = new TreeViewItem
        {
            Header = folder.Name,
            IsExpanded = folder.Name is CatalogMenuLayout.LiveNowFolderName or CatalogMenuLayout.PinnedFolderName,
            Focusable = true
        };

        foreach (var child in folder.Children)
        {
            node.Items.Add(CreateNode(child, selectedStreamId, selectedRecordingUrl, ref any));
        }

        foreach (var row in folder.Rows)
        {
            if (row.Stream is null)
            {
                node.Items.Add(new TreeViewItem
                {
                    Header = row.Label,
                    IsEnabled = false,
                    Focusable = false
                });
                continue;
            }

            any = true;
            var recording = row.Stream.Id.StartsWith(RecordedBroadcasts.IdPrefix, StringComparison.Ordinal);
            var isCurrent = string.Equals(row.Stream.Id, selectedStreamId, StringComparison.OrdinalIgnoreCase)
                || (recording
                    && selectedRecordingUrl is not null
                    && string.Equals(row.Stream.Url, selectedRecordingUrl, StringComparison.Ordinal));
            node.Items.Add(new TreeViewItem
            {
                Header = row.Label,
                Tag = row.Stream,
                IsSelected = isCurrent,
                ToolTip = row.ToolTip
            });
        }

        return node;
    }

    private void CatalogTree_SelectedItemChanged(object sender, RoutedPropertyChangedEventArgs<object> e)
    {
        if (CatalogTree.SelectedItem is not TreeViewItem item)
        {
            // The tree can report no selected item while the None row is still marked selected.
            if (NoneRowIsSelected())
            {
                SelectedStream = null;
                SelectedNoLiveStream = true;
                NotesText.Text = CatalogMenuLayout.NoLiveStreamToolTip;
                OkButton.IsEnabled = true;
                UpdatePinButton();
                return;
            }

            SelectedStream = null;
            SelectedNoLiveStream = false;
            NotesText.Text = SelectPrompt;
            OkButton.IsEnabled = false;
            UpdatePinButton();
            return;
        }

        if (ReferenceEquals(item.Tag, CatalogMenuLayout.NoLiveStreamTag))
        {
            SelectedStream = null;
            SelectedNoLiveStream = true;
            NotesText.Text = CatalogMenuLayout.NoLiveStreamToolTip;
            OkButton.IsEnabled = true;
            UpdatePinButton();
        }
        else if (item.Tag is CatalogStream stream)
        {
            SelectedStream = stream;
            SelectedNoLiveStream = false;
            NotesText.Text = string.IsNullOrWhiteSpace(stream.Notes)
                ? stream.Url
                : $"{stream.Notes}\n{stream.Url}";
            OkButton.IsEnabled = true;
            UpdatePinButton();
        }
        else
        {
            SelectedStream = null;
            SelectedNoLiveStream = false;
            NotesText.Text = CatalogTree.Items.Count == 0 || IsEmptyPlaceholder()
                ? EmptyCatalogMessage
                : SelectPrompt;
            OkButton.IsEnabled = false;
            UpdatePinButton();
        }
    }

    private bool NoneRowIsSelected()
    {
        foreach (var entry in CatalogTree.Items)
        {
            if (entry is TreeViewItem item
                && item.IsSelected
                && ReferenceEquals(item.Tag, CatalogMenuLayout.NoLiveStreamTag))
            {
                return true;
            }
        }

        return false;
    }

    private bool IsEmptyPlaceholder() =>
        CatalogTree.Items.Count == 1
        && CatalogTree.Items[0] is TreeViewItem { IsEnabled: false };

    private void CatalogTree_MouseDoubleClick(object sender, MouseButtonEventArgs e)
    {
        // The event bubbles. Double-clicking a category header to expand it must not accept
        // whichever stream happens to be selected.
        if (FindStreamItem(e.OriginalSource as DependencyObject) is null)
        {
            return;
        }

        AcceptSelection();
        e.Handled = true;
    }

    private static TreeViewItem? FindStreamItem(DependencyObject? source)
    {
        while (source is not null)
        {
            if (source is TreeViewItem item)
            {
                return item.Tag is CatalogStream || ReferenceEquals(item.Tag, CatalogMenuLayout.NoLiveStreamTag)
                    ? item
                    : null;
            }

            source = VisualTreeHelper.GetParent(source);
        }

        return null;
    }

    private void CatalogTree_KeyDown(object sender, System.Windows.Input.KeyEventArgs e)
    {
        if (e.Key == Key.Enter && (SelectedStream is not null || SelectedNoLiveStream))
        {
            AcceptSelection();
            e.Handled = true;
        }
    }

    private void Ok_Click(object sender, RoutedEventArgs e) => AcceptSelection();

    private void Cancel_Click(object sender, RoutedEventArgs e)
    {
        DialogResult = false;
        Close();
    }

    private void AcceptSelection()
    {
        if (SelectedStream is null && !SelectedNoLiveStream)
        {
            NotesText.Text = "Select a stream under a category first.";
            return;
        }

        DialogResult = true;
        Close();
    }
}
