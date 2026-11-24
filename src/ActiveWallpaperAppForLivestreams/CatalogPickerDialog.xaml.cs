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

    public CatalogPickerDialog(
        IEnumerable<StreamCategory> categories,
        string? selectedStreamId = null,
        IReadOnlyDictionary<string, bool>? availability = null,
        bool availabilitySweepRunning = false)
    {
        InitializeComponent();

        var any = false;
        foreach (var folder in CatalogMenuLayout.Build(categories, selectedStreamId, availability, availabilitySweepRunning))
        {
            var categoryNode = new TreeViewItem
            {
                Header = folder.Name,
                IsExpanded = folder.Name == CatalogMenuLayout.LiveNowFolderName,
                Focusable = true
            };

            foreach (var row in folder.Rows)
            {
                if (row.Stream is null)
                {
                    categoryNode.Items.Add(new TreeViewItem
                    {
                        Header = row.Label,
                        IsEnabled = false,
                        Focusable = false
                    });
                    continue;
                }

                any = true;
                var isCurrent = string.Equals(row.Stream.Id, selectedStreamId, StringComparison.OrdinalIgnoreCase);
                categoryNode.Items.Add(new TreeViewItem
                {
                    Header = row.Label,
                    Tag = row.Stream,
                    IsSelected = isCurrent,
                    ToolTip = row.ToolTip
                });
            }

            CatalogTree.Items.Add(categoryNode);
        }

        if (!any)
        {
            CatalogTree.Items.Add(new TreeViewItem
            {
                Header = EmptyCatalogMessage,
                IsEnabled = false,
                Focusable = false
            });
            NotesText.Text = EmptyCatalogMessage;
            OkButton.IsEnabled = false;
        }
        else
        {
            NotesText.Text = SelectPrompt;
        }

        Loaded += (_, _) =>
        {
            Activate();
            CatalogTree.Focus();
        };
    }

    private void CatalogTree_SelectedItemChanged(object sender, RoutedPropertyChangedEventArgs<object> e)
    {
        if (CatalogTree.SelectedItem is TreeViewItem { Tag: CatalogStream stream })
        {
            SelectedStream = stream;
            NotesText.Text = string.IsNullOrWhiteSpace(stream.Notes)
                ? stream.Url
                : $"{stream.Notes}\n{stream.Url}";
            OkButton.IsEnabled = true;
        }
        else
        {
            SelectedStream = null;
            NotesText.Text = CatalogTree.Items.Count == 0 || IsEmptyPlaceholder()
                ? EmptyCatalogMessage
                : SelectPrompt;
            OkButton.IsEnabled = false;
        }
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
                return item.Tag is CatalogStream ? item : null;
            }

            source = VisualTreeHelper.GetParent(source);
        }

        return null;
    }

    private void CatalogTree_KeyDown(object sender, System.Windows.Input.KeyEventArgs e)
    {
        if (e.Key == Key.Enter && SelectedStream is not null)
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
        if (SelectedStream is null)
        {
            NotesText.Text = "Select a stream under a category first.";
            return;
        }

        DialogResult = true;
        Close();
    }
}
