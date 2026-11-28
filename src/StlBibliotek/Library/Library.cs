namespace StlBibliotek;

internal interface ILibrary : IDisposable
{
    string Root { get; set; }
    IReadOnlyList<ModelEntry> Load(string root);
    void Save(string path, string note, bool printed);
    ScanResult Scan(string root, IProgress<int> progress);
    int RemoveMissing(IReadOnlyList<string> paths);
}

internal sealed class LocalLibrary(string database) : ILibrary
{
    // A scan runs on a worker thread and owns a separate SQLite connection.
    private readonly Lazy<Catalog> catalog = new(() => new Catalog(database));

    public string Root
    {
        get => catalog.Value.Root;
        set => catalog.Value.Root = value;
    }

    public IReadOnlyList<ModelEntry> Load(string root) => catalog.Value.Load(root);

    public void Save(string path, string note, bool printed) => catalog.Value.Save(path, note, printed);

    public ScanResult Scan(string root, IProgress<int> progress)
    {
        var scan = Scanner.Scan(root, progress);
        using var connection = new Catalog(database);
        connection.Update(root, scan);
        return scan;
    }

    public int RemoveMissing(IReadOnlyList<string> paths) => catalog.Value.RemoveMissing(paths);

    public void Dispose()
    {
        if (catalog.IsValueCreated) catalog.Value.Dispose();
    }
}