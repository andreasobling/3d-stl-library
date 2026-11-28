using System.ComponentModel;
using System.Diagnostics;
using System.IO;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Data;
using System.Windows.Input;
using System.Windows.Threading;

namespace StlBibliotek;

public partial class MainWindow : Window
{
    private readonly ILibrary library;
    private readonly AppearanceSettingsStore? appearanceStore;
    private AppearanceSettings appearance;
    private bool appearanceReady;
    private readonly DispatcherTimer noteTimer = new() { Interval = TimeSpan.FromMilliseconds(450) };
    private ICollectionView? view;
    private ModelRow? active;
    private IReadOnlyList<string> roots = [];
    private LibraryFilter filter = new("", PrintFilter.All);
    private CancellationTokenSource? previewRequest;
    private bool showingSelection;
    private bool dirty;
    private Point? dragPosition;
    private readonly OrbitCamera orbitCamera = new();
    private string[] photos = [];
    private int photoIndex;
    private int photoRequest;

    internal MainWindow(ILibrary library, AppearanceSettingsStore? appearanceStore = null)
    {
        this.library = library;
        this.appearanceStore = appearanceStore;
        appearance = appearanceStore?.Load() ?? new();
        InitializeComponent();
        ThemePicker.SelectedIndex = (int)appearance.Theme;
        ApplyTheme();
        ApplyPanelLayout();
        SourceInitialized += (_, _) => ThemePalette.ApplyTitleBar(this, appearance.Theme);
        appearanceReady = true;
        ResetCamera();
        noteTimer.Tick += (_, _) => SaveNote();
        try
        {
            roots = library.Roots;
            RefreshLibrary();
        }
        catch (Exception error)
        {
            FolderButton.IsEnabled = ScanButton.IsEnabled = false;
            Status.Text = $"Kataloget kunne ikke åbnes. {error.Message}";
        }
    }

    private void RefreshLibrary()
    {
        string? selectedPath = active?.Entry.Path;
        string? singleRoot = roots.Count == 1 ? roots[0] : null;
        RootLabel.Text = singleRoot ?? $"{roots.Count:N0} biblioteksmapper";
        RootLabel.ToolTip = string.Join(Environment.NewLine, roots);
        var rows = library.Load(roots)
            .Select(entry => new ModelRow(entry, singleRoot))
            .OrderBy(row => row.Name, StringComparer.CurrentCultureIgnoreCase)
            .ThenBy(row => row.Folder, StringComparer.CurrentCultureIgnoreCase)
            .ToList();
        LibraryCount.Text = $"{rows.Count:N0} {(rows.Count == 1 ? "model" : "modeller")} i kataloget";
        view = CollectionViewSource.GetDefaultView(rows);
        view.Filter = Matches;
        Files.ItemsSource = view;
        if (selectedPath != null)
            Files.SelectedItem = rows.FirstOrDefault(row => StringComparer.OrdinalIgnoreCase.Equals(row.Entry.Path, selectedPath) && Matches(row));
        SetCount();
    }

    private bool Matches(object item) => filter.Matches(((ModelRow)item).Entry);

    private void FilterChanged(object sender, RoutedEventArgs e)
    {
        if (view == null) return;
        filter = new LibraryFilter(Search.Text, (PrintFilter)Filter.SelectedIndex);
        view.Refresh();
        if (ScanButton.IsEnabled) SetCount();
    }

    private void ResizeFileColumns(object sender, SizeChangedEventArgs e)
    {
        double available = e.NewSize.Width - FileStatusColumn.Width.Value - SystemParameters.VerticalScrollBarWidth;
        FileNameColumn.Width = new DataGridLength(Math.Max(20, available));
    }

    private void SetCount()
    {
        Status.ToolTip = null;
        int count = Files.Items.Count;
        Status.Text = count == 0 && string.IsNullOrWhiteSpace(Search.Text) && Filter.SelectedIndex == 0
            ? "Klik på Scan bibliotek for at finde STL-filer."
            : $"{count:N0} {(count == 1 ? "model" : "modeller")} vist";
    }

    private void ChooseFolders(object sender, RoutedEventArgs e)
    {
        if (!SaveNote(showError: true)) return;
        var dialog = new LibraryFoldersWindow(roots, appearance.Theme) { Owner = this };
        if (dialog.ShowDialog() != true) return;
        try
        {
            library.Roots = dialog.Folders;
            roots = library.Roots;
            RefreshLibrary();
        }
        catch (Exception error)
        {
            Status.Text = $"Mapperne kunne ikke gemmes. {error.Message}";
        }
    }

    private async void Scan(object sender, RoutedEventArgs e)
    {
        if (!SaveNote(showError: true)) return;
        ScanButton.IsEnabled = FolderButton.IsEnabled = false;
        Status.Text = "Scanner efter STL-filer…";
        Status.ToolTip = null;
        var scanRoots = roots;
        var progress = new Progress<ScanProgress>(step =>
        {
            Status.Text = $"Scanner mappe {step.Number:N0} af {step.Total:N0} · {step.FilesFound:N0} STL-filer fundet i mappen";
            Status.ToolTip = step.Folder;
        });
        try
        {
            var result = await Task.Run(() => library.Scan(scanRoots, progress));
            if (!IsLoaded || !SaveNote(showError: true)) return;

            int unreadable = result.Folders.Count(folder => folder.Result == null);
            int errors = result.Folders.Sum(folder => folder.Result?.Errors ?? 0);
            string summary = unreadable == scanRoots.Count
                ? "Ingen af biblioteksmapperne kunne åbnes"
                : $"Scanning færdig · {result.FilesFound:N0} STL-filer fundet";
            if (unreadable > 0 && unreadable < scanRoots.Count)
                summary += $" · {unreadable:N0} {(unreadable == 1 ? "mappe kunne" : "mapper kunne")} ikke åbnes";
            if (errors > 0) summary += $" · {errors:N0} læsefejl";
            summary += ReviewMissingModels(result.Missing, scanRoots.Count == 1 ? scanRoots[0] : null);

            RefreshLibrary();
            Status.Text = summary;
            if (unreadable > 0 || errors > 0)
                Status.ToolTip = string.Join(Environment.NewLine, result.Folders.Where(folder => !folder.Complete).Select(folder =>
                    folder.Failure == null ? $"{folder.Folder} · {folder.Result!.Errors:N0} læsefejl" : folder.Failure));
        }
        catch (Exception error)
        {
            Status.Text = $"Scanningen kunne ikke gennemføres. {error.Message}";
        }
        finally
        {
            ScanButton.IsEnabled = FolderButton.IsEnabled = true;
        }
    }

    private string ReviewMissingModels(IReadOnlyList<ModelEntry> missing, string? relativeTo)
    {
        if (missing.Count == 0) return "";
        var ordered = missing.OrderBy(model => model.Path, StringComparer.CurrentCultureIgnoreCase).ToArray();
        var dialog = new MissingFilesWindow(ordered, relativeTo, appearance.Theme) { Owner = this };
        if (dialog.ShowDialog() != true) return $" · {ordered.Length:N0} manglende poster beholdt";

        try
        {
            int removed = library.RemoveMissing(ordered.Select(model => model.Path).ToArray());
            return $" · {removed:N0} manglende poster slettet";
        }
        catch (Exception error)
        {
            return $" · Poster kunne ikke slettes. {error.Message}";
        }
    }

    private void ChangeTheme(object sender, SelectionChangedEventArgs e)
    {
        if (!appearanceReady || ThemePicker.SelectedItem is not ComboBoxItem { Tag: string tag } ||
            !Enum.TryParse<AppTheme>(tag, out var theme)) return;

        appearance = appearance with { Theme = theme };
        ApplyTheme();
        PersistAppearance();
    }

    private void ApplyTheme()
    {
        ThemePalette.Apply(Resources, appearance.Theme);
        ThemePalette.ApplyTitleBar(this, appearance.Theme);
    }

    private void ApplyPanelLayout()
    {
        ListColumn.Width = new GridLength(appearance.ListShare ?? 0.36, GridUnitType.Star);
        PreviewColumn.Width = new GridLength(1 - (appearance.ListShare ?? 0.36), GridUnitType.Star);
        DetailsRow.Height = appearance.DetailsHeight is { } height ? new GridLength(height) : GridLength.Auto;
        SetNoteHeight();
    }

    private void SavePanelLayout(object sender, RoutedEventArgs e)
    {
        if (!appearanceReady || e is KeyEventArgs { Key: not (Key.Left or Key.Right or Key.Up or Key.Down) }) return;

        double left = ListColumn.Width.Value;
        double right = PreviewColumn.Width.Value;
        appearance = appearance with
        {
            ListShare = left / (left + right),
            DetailsHeight = DetailsRow.Height.IsAuto ? null : DetailsRow.Height.Value
        };
        SetNoteHeight();
        PersistAppearance();
    }

    private void ResetLayout(object sender, RoutedEventArgs e)
    {
        appearance = appearance with { ListShare = null, DetailsHeight = null };
        ApplyPanelLayout();
        PersistAppearance();
    }

    private void SetNoteHeight()
    {
        Note.MaxHeight = DetailsRow.Height.IsAuto ? 96 : double.PositiveInfinity;
    }

    private void ModelPanelSizeChanged(object sender, SizeChangedEventArgs e)
    {
        // Reserve enough room for the model title, divider and preview as the window shrinks.
        DetailsRow.MaxHeight = Math.Max(DetailsRow.MinHeight, e.NewSize.Height - 165);
    }

    private void PersistAppearance()
    {
        try
        {
            appearanceStore?.Save(appearance);
        }
        catch (Exception error) when (error is IOException or UnauthorizedAccessException)
        {
            Status.Text = $"Indstillingerne kunne ikke gemmes. {error.Message}";
        }
    }

    private async void SelectModel(object sender, SelectionChangedEventArgs e)
    {
        if (showingSelection || ReferenceEquals(Files.SelectedItem, active)) return;
        if (!SaveNote(showError: true))
        {
            showingSelection = true;
            Files.SelectedItem = active != null && Files.Items.Contains(active) ? active : null;
            showingSelection = false;
            return;
        }

        previewRequest?.Cancel();
        previewRequest = null;
        active = Files.SelectedItem as ModelRow;
        ResetGallery();
        if (active != null) _ = FindPhotos(active);
        showingSelection = true;
        Note.Text = active?.Entry.Note ?? "";
        Printed.IsChecked = active?.Entry.Printed ?? false;
        Note.IsEnabled = Printed.IsEnabled = active != null;
        OpenFolder.IsEnabled = active != null && Directory.Exists(Path.GetDirectoryName(active.Entry.Path));
        showingSelection = false;

        ModelTitle.Text = active?.Name ?? "Vælg en model";
        ModelPath.Text = active?.Folder ?? "";
        ModelTitle.ToolTip = ModelPath.ToolTip = active?.Entry.Path;
        ModelInfo.Text = "";
        Geometry.Geometry = null;
        ResetCamera();

        if (active == null || active.Entry.Missing)
        {
            ShowPreviewMessage(active == null ? "Ingen model valgt" : "Filen mangler. Scan igen, hvis den er tilbage.");
            return;
        }

        ShowPreviewMessage("Indlæser 3D-forhåndsvisning…");
        string path = active.Entry.Path;
        using var request = new CancellationTokenSource();
        previewRequest = request;
        try
        {
            var preview = await Task.Run(() => StlPreview.Load(path, request.Token));
            if (request.IsCancellationRequested) return;

            Geometry.Geometry = preview.Mesh;
            orbitCamera.SetModelSize(preview.Size);
            UpdateCamera();
            PreviewMessage.Visibility = Visibility.Collapsed;
            string triangleLabel = preview.Triangles == 1 ? "trekant" : "trekanter";
            ModelInfo.Text = $"{preview.Triangles:N0} {triangleLabel} · {preview.Size.X:0.##} × {preview.Size.Y:0.##} × {preview.Size.Z:0.##} STL-enheder";
            ModelInfo.Text += preview.Simplified ? "\nForenklet visning · Træk for at rotere, rul for at zoome" :
                "\nTræk for at rotere, rul for at zoome";
        }
        catch (OperationCanceledException) when (request.IsCancellationRequested) { }
        catch (Exception error)
        {
            if (!request.IsCancellationRequested) ShowPreviewMessage($"Forhåndsvisningen kunne ikke åbnes.\n{error.Message}");
        }
        finally
        {
            if (ReferenceEquals(previewRequest, request)) previewRequest = null;
        }
    }

    private void ShowPreviewMessage(string message)
    {
        PreviewMessage.Text = message;
        PreviewMessage.Visibility = Visibility.Visible;
    }

    private void NoteChanged(object sender, TextChangedEventArgs e)
    {
        if (showingSelection || active == null) return;
        dirty = true;
        noteTimer.Stop();
        noteTimer.Start();
    }

    private void SaveOnBlur(object sender, KeyboardFocusChangedEventArgs e) => SaveNote();

    private bool SaveNote(bool showError = false)
    {
        noteTimer.Stop();
        if (!dirty || active == null) return true;
        return SaveMetadata(active.Entry.Printed, showError);
    }

    private bool SaveMetadata(bool printed, bool showError)
    {
        if (active == null) return true;
        try
        {
            library.Save(active.Entry.Path, Note.Text, printed);
            active.Entry = active.Entry with { Note = Note.Text, Printed = printed };
            dirty = false;
            return true;
        }
        catch (Exception error)
        {
            Status.Text = $"Ændringerne kunne ikke gemmes. {error.Message}";
            if (showError) MessageBox.Show(this, Status.Text, Title, MessageBoxButton.OK, MessageBoxImage.Warning);
            return false;
        }
    }

    private void SavePrinted(object sender, RoutedEventArgs e)
    {
        if (active == null) return;
        if (!SaveMetadata(Printed.IsChecked == true, showError: true))
        {
            Printed.IsChecked = active.Entry.Printed;
            return;
        }

        if (Filter.SelectedIndex is 1 or 2) view?.Refresh();
        if (ScanButton.IsEnabled) SetCount();
    }

    private void ShowInExplorer(object sender, RoutedEventArgs e)
    {
        if (active == null) return;
        try
        {
            Process.Start(new ProcessStartInfo("explorer.exe")
            {
                ArgumentList = { Path.GetDirectoryName(active.Entry.Path)! },
                UseShellExecute = true
            });
        }
        catch (Exception error)
        {
            Status.Text = $"Mappen kunne ikke åbnes. {error.Message}";
        }
    }

    private void OnClosing(object? sender, CancelEventArgs e)
    {
        if (!SaveNote(showError: true))
        {
            e.Cancel = true;
            return;
        }
        previewRequest?.Cancel();
        library.Dispose();
    }

    private void ResetCamera()
    {
        orbitCamera.Reset();
        UpdateCamera();
    }

    private void UpdateCamera()
    {
        var view = orbitCamera.GetView(PreviewArea.ActualWidth, PreviewArea.ActualHeight, Camera.FieldOfView);
        Camera.Position = view.Position;
        Camera.LookDirection = view.LookDirection;
        Camera.UpDirection = new(0, 0, 1);
    }

    private void OrbitStart(object sender, MouseButtonEventArgs e)
    {
        if (Geometry.Geometry == null || Gallery.Visibility == Visibility.Visible) return;
        dragPosition = e.GetPosition(PreviewArea);
        PreviewArea.CaptureMouse();
    }

    private void OrbitMove(object sender, MouseEventArgs e)
    {
        if (dragPosition is not { } previous || !PreviewArea.IsMouseCaptured) return;
        var point = e.GetPosition(PreviewArea);
        orbitCamera.Rotate(point.X - previous.X, point.Y - previous.Y);
        dragPosition = point;
        UpdateCamera();
    }

    private void OrbitEnd(object sender, MouseButtonEventArgs e)
    {
        dragPosition = null;
        PreviewArea.ReleaseMouseCapture();
    }

    private void Zoom(object sender, MouseWheelEventArgs e)
    {
        if (Geometry.Geometry == null || Gallery.Visibility == Visibility.Visible) return;
        orbitCamera.Zoom(e.Delta);
        UpdateCamera();
    }

    private void PreviewSizeChanged(object sender, SizeChangedEventArgs e)
    {
        if (IsInitialized) UpdateCamera();
    }

    private void ResetGallery()
    {
        photoRequest++;
        photos = [];
        photoIndex = 0;
        GalleryButton.Visibility = Visibility.Collapsed;
        ActivateModelView();
    }

    private async Task FindPhotos(ModelRow model)
    {
        string path = model.Entry.Path;
        try
        {
            var images = await Task.Run(() => FolderPhotos.Find(path));

            if (!ReferenceEquals(active, model) || images.Length == 0) return;
            photos = images;
            GalleryButtonLabel.Text = $"Billeder ({photos.Length:N0})";
            GalleryButton.Visibility = Visibility.Visible;
        }
        catch (Exception error) when (error is IOException or UnauthorizedAccessException) { }
    }

    private void ShowModel(object sender, RoutedEventArgs e) => ActivateModelView();

    private void ActivateModelView()
    {
        photoRequest++;
        Gallery.Visibility = Visibility.Collapsed;
        Viewport.Visibility = Visibility.Visible;
        GalleryImage.Source = null;
        ModelButton.Tag = "Active";
        GalleryButton.Tag = null;
    }

    private async void ShowGallery(object sender, RoutedEventArgs e)
    {
        if (photos.Length == 0 || Gallery.Visibility == Visibility.Visible) return;
        Gallery.Visibility = Visibility.Visible;
        Viewport.Visibility = Visibility.Hidden;
        ModelButton.Tag = null;
        GalleryButton.Tag = "Active";
        await ShowPhoto();
    }

    private async void PreviousPhoto(object sender, RoutedEventArgs e)
    {
        if (photoIndex == 0) return;
        photoIndex--;
        await ShowPhoto();
    }

    private async void NextPhoto(object sender, RoutedEventArgs e)
    {
        if (photoIndex + 1 >= photos.Length) return;
        photoIndex++;
        await ShowPhoto();
    }

    private async Task ShowPhoto()
    {
        int request = ++photoRequest;
        string path = photos[photoIndex];
        PreviousPhotoButton.IsEnabled = photoIndex > 0;
        NextPhotoButton.IsEnabled = photoIndex + 1 < photos.Length;
        GalleryCaption.Text = $"{photoIndex + 1:N0} / {photos.Length:N0} · {Path.GetFileName(path)}";
        GalleryCaption.ToolTip = Path.GetFileName(path);
        GalleryImage.Source = null;
        GalleryMessage.Text = "Indlæser billede…";
        try
        {
            var image = await Task.Run(() => FolderPhotos.Load(path));
            if (request != photoRequest) return;
            GalleryImage.Source = image;
            GalleryMessage.Text = "";
        }
        catch (Exception error) when (error is IOException or UnauthorizedAccessException or NotSupportedException or ArgumentException or FormatException
                                      or System.Runtime.InteropServices.COMException)
        {
            if (request == photoRequest)
                GalleryMessage.Text = "Billedet kunne ikke åbnes.";
        }
    }

    private sealed class ModelRow(ModelEntry entry, string? root) : INotifyPropertyChanged
    {
        private ModelEntry entry = entry;
        public ModelEntry Entry
        {
            get => entry;
            set
            {
                entry = value;
                PropertyChanged?.Invoke(this, new(nameof(Status)));
            }
        }

        public string Name => entry.Name;
        public string Folder { get; } = entry.Folder(root);
        public string Status => entry.Missing ? "Mangler" : entry.Printed ? "Printet" : "Ikke printet";
        public event PropertyChangedEventHandler? PropertyChanged;
    }
}