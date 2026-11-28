using System.Windows;

namespace StlBibliotek;

public partial class MissingFilesWindow : Window
{
    internal MissingFilesWindow(IReadOnlyList<ModelEntry> missing, string? root, AppTheme theme)
    {
        InitializeComponent();
        ThemePalette.Apply(Resources, theme);
        SourceInitialized += (_, _) => ThemePalette.ApplyTitleBar(this, theme);
        Summary.Text = missing.Count == 1 ? "1 STL-fil mangler" : $"{missing.Count:N0} STL-filer mangler";
        MissingPaths.ItemsSource = missing.Select(model => root == null ? model.Path : System.IO.Path.GetRelativePath(root, model.Path)).ToArray();
    }

    private void KeepEntries(object sender, RoutedEventArgs e) => DialogResult = false;

    private void ConfirmDelete(object sender, RoutedEventArgs e) => DialogResult = true;
}