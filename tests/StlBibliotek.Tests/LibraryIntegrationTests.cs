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

        var result = Scanner.Scan(directory.Path, new Progress<int>());

        Assert.Equal(0, result.Errors);
        Assert.Equal(new[] { first, second }.Order(), result.Files.Select(file => file.Path).Order());
    }

    [Fact]
    public void ScannerReportsMissingRoot()
    {
        using var directory = new TestDirectory();
        Assert.Throws<DirectoryNotFoundException>(() =>
            Scanner.Scan(Path.Combine(directory.Path, "missing"), new Progress<int>()));
    }

    [Fact]
    public void RescansPreserveMetadataWhenFilesChangeDisappearAndReturn()
    {
        using var directory = new TestDirectory();
        string root = Path.Combine(directory.Path, "STL_100%!");
        string model = directory.Write(Path.Combine("STL_100%!", "sub", "model.STL"));
        string db = Path.Combine(directory.Path, "db", "catalog.db");
        const string note = "Første linje\nAnden linje med æøå";
        var progress = new Progress<int>();
        using (var library = new LocalLibrary(db))
        {
            Assert.Equal(@"D:\3D printing", library.Root);
            library.Root = root;
            library.Scan(root, progress);
            library.Save(model, note, true);
        }

        using var reopened = new LocalLibrary(db);
        Assert.Equal(root, reopened.Root);
        File.AppendAllText(model, "changed");
        reopened.Scan(Path.GetDirectoryName(model)!, progress);
        Assert.Equal(new ModelEntry(model, note, true, false), Assert.Single(reopened.Load(root)));

        File.Move(model, model + ".moved");
        reopened.Scan(root, progress);
        Assert.Equal(new ModelEntry(model, note, true, true), Assert.Single(reopened.Load(root)));

        File.Move(model + ".moved", model);
        reopened.Scan(root, progress);
        Assert.Equal(new ModelEntry(model, note, true, false), Assert.Single(reopened.Load(root)));
    }

    [Fact]
    public void PartialScanDoesNotMarkUnseenModelsAsMissing()
    {
        using var directory = new TestDirectory();
        string model = directory.Write("one.stl");
        using var catalog = new Catalog(Path.Combine(directory.Path, "catalog.db"));
        catalog.Update(directory.Path, Scanner.Scan(directory.Path, new Progress<int>()));
        catalog.Update(directory.Path, new ScanResult([], Errors: 1));
        Assert.Equal(new ModelEntry(model, "", false, false), Assert.Single(catalog.Load(directory.Path)));
    }
}