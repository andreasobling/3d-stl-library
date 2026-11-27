using System.IO;
using System.Windows.Media.Media3D;

namespace StlBibliotek;

internal sealed record Preview(MeshGeometry3D Mesh, Vector3D Size, long Triangles, bool Simplified);

internal static class StlPreview
{
    private const int TriangleBudget = 240_000;

    public static Preview Load(string path, CancellationToken token)
    {
        using var reader = new StlReader(path);
        var bounds = new Bounds();
        reader.Read(bounds.Add, token);
        var size = bounds.Max - bounds.Min;
        double span = Math.Max(size.X, Math.Max(size.Y, size.Z));
        if (bounds.Count == 0 || span <= 0 || !double.IsFinite(span))
            throw new InvalidDataException("STL-filen indeholder ingen geometri, der kan vises.");

        int cells = bounds.Count > TriangleBudget ? 168 : 0;
        while (true)
        {
            var builder = new MeshBuilder(bounds.Min + size * 0.5, span, cells);
            try
            {
                reader.Read(builder.Add, token);
                return new(builder.Build(token), size, bounds.Count, cells > 0);
            }
            catch (PreviewBudgetExceededException)
            {
                cells = Math.Max(1, cells * 3 / 4);
            }
        }
    }

    private sealed class Bounds
    {
        public Point3D Min { get; private set; } = new(double.PositiveInfinity, double.PositiveInfinity, double.PositiveInfinity);
        public Point3D Max { get; private set; } = new(double.NegativeInfinity, double.NegativeInfinity, double.NegativeInfinity);
        public long Count { get; private set; }

        public void Add(Point3D a, Point3D b, Point3D c)
        {
            Include(a);
            Include(b);
            Include(c);
            Count++;
        }

        private void Include(Point3D point)
        {
            if (!double.IsFinite(point.X) || !double.IsFinite(point.Y) || !double.IsFinite(point.Z))
                throw new InvalidDataException("STL-filen indeholder en ugyldig koordinat.");
            Min = new(Math.Min(Min.X, point.X), Math.Min(Min.Y, point.Y), Math.Min(Min.Z, point.Z));
            Max = new(Math.Max(Max.X, point.X), Math.Max(Max.Y, point.Y), Math.Max(Max.Z, point.Z));
        }
    }

    private sealed class PreviewBudgetExceededException : Exception { }

    private sealed class MeshBuilder(Point3D center, double span, int cells)
    {
        private readonly Dictionary<Point3D, int> vertexIndices = new();
        private readonly List<(Vector3D Sum, int Count)> vertices = new();
        private readonly HashSet<(int, int, int)> faces = new();
        private readonly MeshGeometry3D mesh = new();

        public void Add(Point3D a, Point3D b, Point3D c)
        {
            int ai = GetIndex(a), bi = GetIndex(b), ci = GetIndex(c);
            if (ai == bi || bi == ci || ai == ci) return;

            if (cells > 0)
            {
                int low = Math.Min(ai, Math.Min(bi, ci));
                int high = Math.Max(ai, Math.Max(bi, ci));
                if (!faces.Add((low, ai + bi + ci - low - high, high))) return;
            }

            mesh.TriangleIndices.Add(ai);
            mesh.TriangleIndices.Add(bi);
            mesh.TriangleIndices.Add(ci);
            if (mesh.TriangleIndices.Count > TriangleBudget * 3)
                throw new PreviewBudgetExceededException();
        }

        private int GetIndex(Point3D point)
        {
            Vector3D position = (point - center) / span;
            var key = cells == 0 ? point : new Point3D(
                Math.Round(position.X * cells), Math.Round(position.Y * cells), Math.Round(position.Z * cells));
            if (vertexIndices.TryGetValue(key, out int index))
            {
                if (cells > 0)
                {
                    var vertex = vertices[index];
                    vertices[index] = (vertex.Sum + position, vertex.Count + 1);
                }
                return index;
            }

            index = vertices.Count;
            vertexIndices.Add(key, index);
            vertices.Add((position, 1));
            return index;
        }

        public MeshGeometry3D Build(CancellationToken token)
        {
            if (mesh.TriangleIndices.Count == 0)
                throw new InvalidDataException("STL-filen indeholder ingen geometri, der kan vises.");

            foreach (var (sum, count) in vertices)
            {
                token.ThrowIfCancellationRequested();
                mesh.Positions.Add((Point3D)(sum / count));
            }
            mesh.Freeze();
            return mesh;
        }
    }
}