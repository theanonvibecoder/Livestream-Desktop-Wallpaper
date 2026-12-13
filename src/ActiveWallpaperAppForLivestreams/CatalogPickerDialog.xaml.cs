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

    private readonly IReadOnlyList<StreamCategory> _categories;
    private readonly string? _selectedStreamId;
    private readonly IReadOnlyDictionary<string, bool>? _availability;
    private readonly bool _availabilitySweepRunning;
    private readonly RecordedBroadcasts.Menu? _recorded;
    private readonly string? _selectedRecordingUrl;
    private readonly bool _noLiveStream;

    internal CatalogPickerDialog(
        IEnumerable<StreamCategory> categories,
        string? selectedStreamId = null,
        IReadOnlyDictionary<string, bool>? availability = null,
        bool availabilitySweepRunning = false,
        RecordedBroadcasts.Menu? recorded = null,
        string? selectedRecordingUrl = null,
        bool noLiveStream = false)
    {
        InitializeComponent();
        _categories = categories as IReadOnlyList<StreamCategory> ?? categories.ToList();
        _selectedStreamId = selectedStreamId;
        _availability = availability;
        _availabilitySweepRunning = availabilitySweepRunning;
        _recorded = recorded;
        _selectedRecordingUrl = selectedRecordingUrl;
        _noLiveStream = noLiveStream;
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

        var folders = CatalogMenuLayout.FilterBrowseFolders(
            CatalogMenuLayout.Build(
                _categories,
                _selectedStreamId,
                _availability,
                _availabilitySweepRunning,
                _recorded,
                _selectedRecordingUrl),
            NameFilter.Text,
            LiveNowFilter.IsChecked == true,
            _availability);
        foreach (var folder in folders)
        {
            CatalogTree.Items.Add(CreateNode(folder, _selectedStreamId, _selectedRecordingUrl, ref any));
        }

        if (!any && (!string.IsNullOrWhiteSpace(NameFilter.Text) || LiveNowFilter.IsChecked == true))
        {
            CatalogTree.Items.Add(new TreeViewItem
            {
                Header = CatalogMenuLayout.BrowseNoMatchMessage,
                IsEnabled = false,
                Focusable = false
            });
        }

        var filtering = !string.IsNullOrWhiteSpace(NameFilter.Text) || LiveNowFilter.IsChecked == true;
        if (!any && !filtering)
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
            IsExpanded = folder.Name == CatalogMenuLayout.LiveNowFolderName,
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

    private void Filter_Changed(object sender, RoutedEventArgs e) => RefreshFilter();

    private void NameFilter_TextChanged(object sender, TextChangedEventArgs e) => RefreshFilter();

    private void RefreshFilter()
    {
        if (_categories is null)
        {
            return;
        }

        FillTree();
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
                return;
            }

            SelectedStream = null;
            SelectedNoLiveStream = false;
            NotesText.Text = SelectPrompt;
            OkButton.IsEnabled = false;
            return;
        }

        if (ReferenceEquals(item.Tag, CatalogMenuLayout.NoLiveStreamTag))
        {
            SelectedStream = null;
            SelectedNoLiveStream = true;
            NotesText.Text = CatalogMenuLayout.NoLiveStreamToolTip;
            OkButton.IsEnabled = true;
        }
        else if (item.Tag is CatalogStream stream)
        {
            SelectedStream = stream;
            SelectedNoLiveStream = false;
            NotesText.Text = CatalogMenuLayout.BrowseNotes(stream);
            OkButton.IsEnabled = true;
        }
        else
        {
            SelectedStream = null;
            SelectedNoLiveStream = false;
            NotesText.Text = CatalogTree.Items.Count == 0 || IsEmptyPlaceholder()
                ? EmptyCatalogMessage
                : SelectPrompt;
            OkButton.IsEnabled = false;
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
