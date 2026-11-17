using System.Windows;
using System.Windows.Controls;
using ActiveWallpaperAppForLivestreams.Models;

namespace ActiveWallpaperAppForLivestreams;

public partial class CatalogPickerDialog : Window
{
    public CatalogStream? SelectedStream { get; private set; }

    public CatalogPickerDialog(IEnumerable<StreamCategory> categories, string? selectedStreamId = null)
    {
        InitializeComponent();

        foreach (var category in categories.Where(c => c.FamilyFriendly))
        {
            var categoryNode = new TreeViewItem
            {
                Header = category.Name,
                IsExpanded = true,
                Tag = category
            };

            foreach (var stream in category.Streams)
            {
                var streamNode = new TreeViewItem
                {
                    Header = stream.Name,
                    Tag = stream,
                    IsSelected = string.Equals(stream.Id, selectedStreamId, StringComparison.OrdinalIgnoreCase)
                };
                categoryNode.Items.Add(streamNode);
            }

            CatalogTree.Items.Add(categoryNode);
        }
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
            NotesText.Text = string.Empty;
            OkButton.IsEnabled = false;
        }
    }

    private void Ok_Click(object sender, RoutedEventArgs e)
    {
        if (SelectedStream is null)
        {
            return;
        }

        DialogResult = true;
        Close();
    }

    private void Cancel_Click(object sender, RoutedEventArgs e)
    {
        DialogResult = false;
        Close();
    }
}
