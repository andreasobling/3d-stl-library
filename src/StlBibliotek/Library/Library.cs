using System.IO;

namespace StlBibliotek;

internal sealed record ScanProgress(string Folder, int Number, int Total, int FilesFound);
internal sealed record FolderScan(string Folder, ScanResult? Result, string? Failure = null)
{
    public bool Complete => Result is { Errors: 0 };
}
internal sealed record LibraryScan(int FilesFound, IReadOnlyList<FolderScan> Folders, IReadOnlyList<ModelEntry> Missing);

internal interface ILibrary : IDisposable
{
    IReadOnlyList<string> Roots { get; set; }
    IReadOnlyList<ModelEntry> Load(IReadOnlyList<string> roots);
    void Save(string path, string note, bool printed);
    LibraryScan Scan(IReadOnlyList<string> roots, IProgress<ScanProgress> progress);
    int RemoveMissing(IReadOnlyList<string> paths);
}

internal sealed class LocalLibrary(string database) : ILibrary
{
    // A scan runs on a worker thread and owns a separate SQLite connection.
    private readonly Lazy<Catalog> catalog = new(() => new Catalog(database));

    public IReadOnlyList<string> Roots
    {
        get => catalog.Value.Roots;
        set => catalog.Value.Roots = value;
    }

    public IReadOnlyList<ModelEntry> Load(IReadOnlyList<string> roots) => catalog.Value.Load(roots);

    public void Save(string path, string note, bool printed) => catalog.Value.Save(path, note, printed);

    public LibraryScan Scan(IReadOnlyList<string> roots, IProgress<ScanProgress> progress)
    {
        var folders = new List<FolderScan>();
        for (int i = 0; i < roots.Count; i++)
        {
            string folder = roots[i];
            int number = i + 1;
            progress.Report(new(folder, number, roots.Count, 0));
            try
            {
                var result = Scanner.Scan(folder, count => progress.Report(new(folder, number, roots.Count, count)));
                folders.Add(new(folder, result));
            }
            catch (Exception error) when (error is IOException or UnauthorizedAccessException)
            {
                folders.Add(new(folder, null, error.Message));
            }
        }

        var files = folders.Where(folder => folder.Result != null).SelectMany(folder => folder.Result!.Files)
            .DistinctBy(file => file.Path, StringComparer.OrdinalIgnoreCase).ToArray();
        if (folders.All(folder => folder.Result == null)) return new(0, folders, []);

        using var connection = new Catalog(database);
        return new(files.Length, folders, connection.Update(folders, files));
    }

    public int RemoveMissing(IReadOnlyList<string> paths) => catalog.Value.RemoveMissing(paths);

    public void Dispose()
    {
        if (catalog.IsValueCreated) catalog.Value.Dispose();
    }
}