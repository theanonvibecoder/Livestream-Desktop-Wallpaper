using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using ActiveWallpaperAppForLivestreams.Models;

namespace ActiveWallpaperAppForLivestreams;

public partial class CatalogPickerDialog : Window
{
    public CatalogStream? SelectedStream { get; private set; }

    public CatalogPickerDialog(IEnumerable<StreamCategory> categories, string? selectedStreamId = null)
    {
        InitializeComponent();

        var any = false;
        foreach (var category in categories.Where(c => c.FamilyFriendly))
        {
            var categoryNode = new TreeViewItem
            {
                Header = category.Name,
                IsExpanded = true,
                Tag = category,
                Focusable = true
            };

            foreach (var stream in category.Streams)
            {
                any = true;
                var isCurrent = string.Equals(stream.Id, selectedStreamId, StringComparison.OrdinalIgnoreCase);
                var streamNode = new TreeViewItem
                {
                    Header = isCurrent ? $"{stream.Name}  (current)" : stream.Name,
                    Tag = stream,
                    IsSelected = isCurrent,
                    ToolTip = string.IsNullOrWhiteSpace(stream.Notes) ? stream.Url : stream.Notes
                };
                categoryNode.Items.Add(streamNode);
            }

            CatalogTree.Items.Add(categoryNode);
        }

        if (!any)
        {
            NotesText.Text = "No Family Friendly streams are available in the catalog.";
            OkButton.IsEnabled = false;
        }

        Loaded += (_, _) => CatalogTree.Focus();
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
            NotesText.Text = CatalogTree.Items.Count == 0
                ? "No Family Friendly streams are available in the catalog."
                : "Select a stream under a category.";
            OkButton.IsEnabled = false;
        }
    }

    private void CatalogTree_MouseDoubleClick(object sender, MouseButtonEventArgs e)
    {
        if (SelectedStream is not null)
        {
            AcceptSelection();
        }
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
