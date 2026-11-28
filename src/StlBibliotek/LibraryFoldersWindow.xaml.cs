using System.Collections.ObjectModel;
using System.IO;
using System.Windows;
using System.Windows.Controls;
using Microsoft.Win32;

namespace StlBibliotek;

public partial class LibraryFoldersWindow : Window
{
    private readonly ObservableCollection<string> folders;

    internal LibraryFoldersWindow(IReadOnlyList<string> roots, AppTheme theme)
    {
        folders = new(roots);
        InitializeComponent();
        DataContext = folders;
        ThemePalette.Apply(Resources, theme);
        SourceInitialized += (_, _) => ThemePalette.ApplyTitleBar(this, theme);
    }

    internal IReadOnlyList<string> Folders => folders.ToArray();

    private void AddFolders(object sender, RoutedEventArgs e)
    {
        var picker = new OpenFolderDialog { Title = "Vælg en eller flere biblioteksmapper", Multiselect = true };
        string? initial = FolderList.SelectedItem as string ?? folders.FirstOrDefault(Directory.Exists);
        if (Directory.Exists(initial)) picker.InitialDirectory = initial;
        if (picker.ShowDialog(this) != true) return;

        foreach (string path in picker.FolderNames)
        {
            string folder = LibraryFolders.Normalize(path);
            if (!folders.Contains(folder, StringComparer.OrdinalIgnoreCase)) folders.Add(folder);
        }
        SaveButton.IsEnabled = folders.Count > 0;
    }

    private void RemoveFolders(object sender, RoutedEventArgs e)
    {
        foreach (string folder in FolderList.SelectedItems.Cast<string>().ToArray())
            folders.Remove(folder);
        SaveButton.IsEnabled = folders.Count > 0;
    }

    private void SelectionChanged(object sender, SelectionChangedEventArgs e) =>
        RemoveButton.IsEnabled = FolderList.SelectedItems.Count > 0;

    private void SaveFolders(object sender, RoutedEventArgs e)
    {
        if (folders.Count > 0) DialogResult = true;
    }
}