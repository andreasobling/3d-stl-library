using System.IO;

namespace StlBibliotek.Tests;

public class LibraryIntegrationTests
{
    [Fact]
    public void ScannerFindsNestedStlFilesRegardlessOfExtensionCase()
    {
        using var directory = new TestDirectory();
        var first = directory.Write("same.stl");
        var second = directory.Write(Path.Combine("models", "same.STL"));
        directory.Write("model.obj");

        var result = Scanner.Scan(directory.Path);

        Assert.Equal(0, result.Errors);
        Assert.Equal(new[] { first, second }.Order(), result.Files.Select(file => file.Path).Order());
    }

    [Fact]
    public void ScannerReportsMissingRoot()
    {
        using var directory = new TestDirectory();
        Assert.Throws<DirectoryNotFoundException>(() =>
            Scanner.Scan(Path.Combine(directory.Path, "missing")));
    }

    [Fact]
    public void RescansPreserveMetadataWhenFilesChangeDisappearAndReturn()
    {
        using var directory = new TestDirectory();
        string root = Path.Combine(directory.Path, "STL_100%!");
        string model = directory.Write(Path.Combine("STL_100%!", "sub", "model.STL"));
        string db = Path.Combine(directory.Path, "db", "catalog.db");
        const string note = "Første linje\nAnden linje med æøå";
        var progress = new Progress<ScanProgress>();
        using (var library = new LocalLibrary(db))
        {
            Assert.Equal(@"D:\3D printing", Assert.Single(library.Roots));
            library.Roots = [root];
            library.Scan([root], progress);
            library.Save(model, note, true);
        }

        using var reopened = new LocalLibrary(db);
        Assert.Equal(root, Assert.Single(reopened.Roots));
        File.AppendAllText(model, "changed");
        reopened.Scan([Path.GetDirectoryName(model)!], progress);
        Assert.Equal(new ModelEntry(model, note, true, false), Assert.Single(reopened.Load([root])));

        File.Move(model, model + ".moved");
        reopened.Scan([root], progress);
        Assert.Equal(new ModelEntry(model, note, true, true), Assert.Single(reopened.Load([root])));

        File.Move(model + ".moved", model);
        reopened.Scan([root], progress);
        Assert.Equal(new ModelEntry(model, note, true, false), Assert.Single(reopened.Load([root])));
    }

    [Fact]
    public void PartialScanDoesNotMarkUnseenModelsAsMissing()
    {
        using var directory = new TestDirectory();
        string model = directory.Write("one.stl");
        using var catalog = new Catalog(Path.Combine(directory.Path, "catalog.db"));
        var initial = Scanner.Scan(directory.Path);
        catalog.Update([new(directory.Path, initial)], initial.Files);
        var missing = catalog.Update([new(directory.Path, new ScanResult([], Errors: 1))], []);
        Assert.Empty(missing);
        Assert.Equal(new ModelEntry(model, "", false, false), Assert.Single(catalog.Load([directory.Path])));
    }
    [Fact]
    public void RemovesOnlyConfirmedMissingRecordsAndKeepsFilesThatReappear()
    {
        using var directory = new TestDirectory();
        string missing = directory.Write("missing.stl");
        string unconfirmed = directory.Write("unconfirmed.stl");
        string restored = directory.Write("restored.stl");
        string present = directory.Write("present.stl");
        using var library = new LocalLibrary(Path.Combine(directory.Path, "catalog.db"));
        var progress = new Progress<ScanProgress>();
        library.Scan([directory.Path], progress);
        library.Save(missing, "Test note", true);
        foreach (string path in new[] { missing, restored, unconfirmed }) File.Delete(path);
        library.Scan([directory.Path], progress);
        File.WriteAllText(restored, "");

        Assert.Equal(1, library.RemoveMissing(new[] { missing, restored, present }));
        Assert.False(File.Exists(missing));
        Assert.True(File.Exists(restored));
        Assert.True(File.Exists(present));
        Assert.Equal(new[] { present, restored, unconfirmed }.Order(), library.Load([directory.Path]).Select(model => model.Path).Order());
        Assert.True(library.Load([directory.Path]).Single(model => model.Path == unconfirmed).Missing);
    }
    [Fact]
    public void SavesMultipleFoldersAndScansOverlappingFoldersWithoutDuplicates()
    {
        using var directory = new TestDirectory();
        string model = directory.Write(Path.Combine("one", "nested", "model.stl"));
        string other = directory.Write(Path.Combine("two", "other.stl"));
        string one = Path.Combine(directory.Path, "one");
        string two = Path.Combine(directory.Path, "two");
        string nested = Path.Combine(one, "nested");
        string db = Path.Combine(directory.Path, "catalog.db");
        using (var library = new LocalLibrary(db))
            library.Roots = [one, two, nested, one + Path.DirectorySeparatorChar];

        using var reopened = new LocalLibrary(db);
        Assert.Equal(new[] { one, two, nested }, reopened.Roots);
        var result = reopened.Scan(reopened.Roots, new Progress<ScanProgress>());
        Assert.Equal(2, result.FilesFound);
        Assert.Empty(result.Missing);
        Assert.Equal(new[] { model, other }.Order(), reopened.Load(reopened.Roots).Select(file => file.Path).Order());

        reopened.Save(model, "Existing note", true);
        reopened.Roots = [two];
        Assert.Equal(other, Assert.Single(reopened.Load(reopened.Roots)).Path);
        reopened.Roots = [one, two];
        Assert.Equal("Existing note", reopened.Load(reopened.Roots).Single(file => file.Path == model).Note);
    }

    [Fact]
    public void UnavailableFolderKeepsRecordsWhileAvailableFolderReportsMissingFiles()
    {
        using var directory = new TestDirectory();
        string gone = directory.Write(Path.Combine("library", "gone.stl"));
        string offline = directory.Write(Path.Combine("library", "offline", "model.stl"));
        string root = Path.Combine(directory.Path, "library");
        string unavailable = Path.Combine(root, "offline");
        using var library = new LocalLibrary(Path.Combine(directory.Path, "catalog.db"));
        library.Roots = [root, unavailable];
        var progress = new Progress<ScanProgress>();
        library.Scan(library.Roots, progress);
        library.Save(offline, "Keep this", true);

        File.Delete(gone);
        Directory.Move(unavailable, Path.Combine(directory.Path, "disconnected"));

        var result = library.Scan(library.Roots, progress);
        Assert.Equal(gone, Assert.Single(result.Missing).Path);
        Assert.True(result.Folders[0].Complete);
        Assert.NotNull(result.Folders[1].Failure);
        Assert.Equal(new ModelEntry(offline, "Keep this", true, false),
            library.Load(library.Roots).Single(file => file.Path == offline));
    }
}