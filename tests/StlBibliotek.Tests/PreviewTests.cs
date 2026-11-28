using System.IO;
using System.Text;
using System.Windows.Media.Media3D;

namespace StlBibliotek.Tests;

public class PreviewTests
{
    [Fact]
    public void AsciiPreviewReportsBoundsAndAFrozenMesh()
    {
        using var directory = new TestDirectory();
        string file = directory.Write("triangle.stl", """
            solid triangle
              facet normal 0 0 1
                outer loop
                  vertex 0 0 0
                  vertex 2 0 0
                  vertex 0 3 0
                endloop
              endfacet
            endsolid triangle
            """);

        var preview = StlPreview.Load(file, TestContext.Current.CancellationToken);

        Assert.Equal(1, preview.Triangles);
        Assert.Equal(new Vector3D(2, 3, 0), preview.Size);
        Assert.Equal(3, preview.Mesh.TriangleIndices.Count);
        Assert.True(preview.Mesh.IsFrozen);
        Assert.False(preview.Simplified);
    }

    [Fact]
    public void BinaryHeaderStartingWithSolidIsStillParsedAsBinary()
    {
        using var directory = new TestDirectory();
        string file = directory.Write("binary.stl");
        using (var writer = new BinaryWriter(File.Create(file)))
        {
            WriteHeader(writer, "solid binary", 1);
            WriteFace(writer, 0, 0, 2, 0, 0, 3);
        }

        var preview = StlPreview.Load(file, TestContext.Current.CancellationToken);
        Assert.Equal(1, preview.Triangles);
        Assert.Equal(new Vector3D(2, 3, 0), preview.Size);
    }

    [Fact]
    public void SimplifyingDenseMeshPreservesSurfaceCoverage()
    {
        using var directory = new TestDirectory();
        string file = directory.Write("plane.stl");
        const int side = 350;
        using (var writer = new BinaryWriter(File.Create(file)))
        {
            WriteHeader(writer, "plane", side * side * 2);
            for (int x = 0; x < side; x++)
            for (int y = 0; y < side; y++)
            {
                WriteFace(writer, x, y, x + 1, y, x, y + 1);
                WriteFace(writer, x + 1, y, x + 1, y + 1, x, y + 1);
            }
        }

        var preview = StlPreview.Load(file, TestContext.Current.CancellationToken);
        Assert.True(preview.Simplified);
        Assert.Equal(side * side * 2, preview.Triangles);
        Assert.InRange(preview.Mesh.TriangleIndices.Count / 3, 1, 240_000);
        double area = 0;
        var points = preview.Mesh.Positions;
        var indices = preview.Mesh.TriangleIndices;
        for (int i = 0; i < indices.Count; i += 3)
        {
            var a = points[indices[i]];
            area += Vector3D.CrossProduct(points[indices[i + 1]] - a, points[indices[i + 2]] - a).Length / 2;
        }
        Assert.InRange(area, 0.97, 1.01);
    }

    [Fact]
    public void RejectsTruncatedStlAndHonorsCancellation()
    {
        using var directory = new TestDirectory();
        string file = directory.Write("broken.stl", "solid broken\nfacet normal 0 0 1");
        Assert.Throws<InvalidDataException>(() => StlPreview.Load(file, TestContext.Current.CancellationToken));
        Assert.Throws<OperationCanceledException>(() => StlPreview.Load(file, new CancellationToken(true)));
    }

    [Fact]
    public void GallerySortsMatchingImageFirstAndOnlyUsesTheModelsFolder()
    {
        using var directory = new TestDirectory();
        string model = directory.Write("Nightmare.stl");
        string alternate = directory.Write("Alternate.PNG");
        string match = directory.Write("Nightmare.JPG");
        directory.Write("notes.txt");
        directory.Write(Path.Combine("sub", "nested.jpg"));

        Assert.Equal(new[] { match, alternate }, FolderPhotos.Find(model));
    }

    [Fact]
    public void OrbitChangesAngleAndZoomChangesDistance()
    {
        var camera = new OrbitCamera();
        camera.SetModelSize(new Vector3D(2, 3, 4));
        var start = camera.GetView(800, 400, 43);
        camera.Rotate(40, 20);
        var rotated = camera.GetView(800, 400, 43);
        Assert.NotEqual(start.LookDirection, rotated.LookDirection);
        Assert.Equal(((Vector3D)start.Position).Length, ((Vector3D)rotated.Position).Length, 8);
        camera.Zoom(120);
        Assert.True(((Vector3D)camera.GetView(800, 400, 43).Position).Length < ((Vector3D)rotated.Position).Length);
    }

    private static void WriteHeader(BinaryWriter writer, string title, uint count)
    {
        var header = new byte[80];
        Encoding.ASCII.GetBytes(title).CopyTo(header, 0);
        writer.Write(header);
        writer.Write(count);
    }

    private static void WriteFace(BinaryWriter writer, float ax, float ay, float bx, float by, float cx, float cy)
    {
        writer.Write(0f);
        writer.Write(0f);
        writer.Write(1f);
        writer.Write(ax);
        writer.Write(ay);
        writer.Write(0f);
        writer.Write(bx);
        writer.Write(by);
        writer.Write(0f);
        writer.Write(cx);
        writer.Write(cy);
        writer.Write(0f);
        writer.Write((ushort)0);
    }
}