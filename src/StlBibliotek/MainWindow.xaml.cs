using System.ComponentModel;
using System.Diagnostics;
using System.IO;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Data;
using System.Windows.Input;
using System.Windows.Threading;
using Microsoft.Win32;

namespace StlBibliotek;

public partial class MainWindow : Window
{
    private readonly ILibrary library;
    private readonly DispatcherTimer noteTimer = new() { Interval = TimeSpan.FromMilliseconds(450) };
    private ICollectionView? view;
    private ModelRow? active;
    private string root = "";
    private LibraryFilter filter = new("", PrintFilter.All);
    private CancellationTokenSource? previewRequest;
    private bool showingSelection;
    private bool dirty;
    private Point? dragPosition;
    private readonly OrbitCamera orbitCamera = new();
    private string[] photos = [];
    private int photoIndex;
    private int photoRequest;

    internal MainWindow(ILibrary library)
    {
        this.library = library;
        InitializeComponent();
        ResetCamera();
        noteTimer.Tick += (_, _) => SaveNote();
        try
        {
            root = library.Root;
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
        RootLabel.Text = root;
        RootLabel.ToolTip = root;
        var rows = library.Load(root)
            .Select(entry => new ModelRow(entry, root))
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

    private void SetCount()
    {
        int count = Files.Items.Count;
        Status.Text = count == 0 && string.IsNullOrWhiteSpace(Search.Text) && Filter.SelectedIndex == 0
            ? "Klik på Scan bibliotek for at finde STL-filer."
            : $"{count:N0} {(count == 1 ? "model" : "modeller")} vist";
    }

    private void ChooseFolder(object sender, RoutedEventArgs e)
    {
        if (!SaveNote(showError: true)) return;
        var dialog = new OpenFolderDialog { Title = "Vælg bibliotekets mappe" };
        if (Directory.Exists(root)) dialog.InitialDirectory = root;
        if (dialog.ShowDialog(this) != true) return;
        try
        {
            string chosen = Path.TrimEndingDirectorySeparator(dialog.FolderName);
            library.Root = chosen;
            root = chosen;
            RefreshLibrary();
        }
        catch (Exception error)
        {
            Status.Text = $"Mappen kunne ikke vælges. {error.Message}";
        }
    }

    private async void Scan(object sender, RoutedEventArgs e)
    {
        if (!SaveNote(showError: true)) return;
        ScanButton.IsEnabled = FolderButton.IsEnabled = false;
        Status.Text = "Scanner efter STL-filer…";
        string scanRoot = root;
        var progress = new Progress<int>(count => Status.Text = $"Scanner… {count:N0} STL-filer fundet");
        try
        {
            var result = await Task.Run(() => library.Scan(scanRoot, progress));
            if (!SaveNote(showError: true)) return;
            RefreshLibrary();
            Status.Text = $"Scanning færdig · {result.Files.Count:N0} STL-filer fundet";
            if (result.Errors > 0)
                Status.Text += $" · {result.Errors:N0} læsefejl. Tidligere registrerede filer beholder deres status.";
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

    private sealed class ModelRow(ModelEntry entry, string root) : INotifyPropertyChanged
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