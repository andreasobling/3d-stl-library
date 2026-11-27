using System.Globalization;
using System.IO;
using System.Windows.Media.Media3D;

namespace StlBibliotek;

internal sealed record Preview(MeshGeometry3D Mesh, Vector3D Size, long Triangles, bool Simplified);

internal static class StlPreview
{
    private const int TriangleBudget = 240_000;

    public static Preview Load(string path, CancellationToken token)
    {
        using var stream = File.OpenRead(path);
        using var binary = new BinaryReader(stream);
        long binaryCount = 0;
        if (stream.Length >= 84)
        {
            stream.Position = 80;
            binaryCount = binary.ReadUInt32();
        }
        bool isBinary = stream.Length >= 84 && stream.Length == 84 + 50 * binaryCount;

        var bounds = new Bounds();
        ReadFaces(stream, binary, isBinary, binaryCount, bounds.Add, token);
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
                ReadFaces(stream, binary, isBinary, binaryCount, builder.Add, token);
                return new(builder.Build(token), size, bounds.Count, cells > 0);
            }
            catch (PreviewBudgetExceededException)
            {
                cells = Math.Max(1, cells * 3 / 4);
            }
        }
    }

    private static void ReadFaces(Stream stream, BinaryReader binary, bool isBinary, long count,
        Action<Point3D, Point3D, Point3D> add, CancellationToken token)
    {
        if (isBinary)
        {
            stream.Position = 84;
            Span<byte> normal = stackalloc byte[12];
            for (long i = 0; i < count; i++)
            {
                token.ThrowIfCancellationRequested();
                stream.ReadExactly(normal);
                var a = ReadPoint(binary);
                var b = ReadPoint(binary);
                var c = ReadPoint(binary);
                binary.ReadUInt16();
                add(a, b, c);
            }
            return;
        }

        stream.Position = 0;
        using var reader = new StreamReader(stream, leaveOpen: true);
        ReadText(reader, add, token);
    }

    private static Point3D ReadPoint(BinaryReader reader) =>
        new(reader.ReadSingle(), reader.ReadSingle(), reader.ReadSingle());

    private static void ReadText(StreamReader reader, Action<Point3D, Point3D, Point3D> add,
        CancellationToken token)
    {
        string? first;
        do { first = reader.ReadLine(); } while (first != null && string.IsNullOrWhiteSpace(first));
        if (first == null || !string.Equals(first.TrimStart().Split((char[]?)null, 2)[0], "solid", StringComparison.OrdinalIgnoreCase))
            throw new InvalidDataException("Filen har ikke et gyldigt STL-format.");

        var points = new Point3D[3];
        int vertex = 0;
        bool inFacet = false;
        bool ended = false;
        while (reader.ReadLine() is { } line)
        {
            token.ThrowIfCancellationRequested();
            var parts = line.Split((char[]?)null, StringSplitOptions.RemoveEmptyEntries);
            if (parts.Length == 0) continue;
            switch (parts[0].ToLowerInvariant())
            {
                case "solid":
                    ended = false;
                    break;
                case "facet" when !inFacet:
                    inFacet = true;
                    vertex = 0;
                    ended = false;
                    break;
                case "vertex" when inFacet && vertex < 3 && parts.Length == 4:
                    points[vertex++] = new(Parse(parts[1]), Parse(parts[2]), Parse(parts[3]));
                    break;
                case "endfacet" when inFacet && vertex == 3:
                    add(points[0], points[1], points[2]);
                    inFacet = false;
                    break;
                case "outer" or "endloop" when inFacet:
                    break;
                case "endsolid" when !inFacet:
                    ended = true;
                    break;
                default:
                    throw new InvalidDataException("Filen indeholder ugyldige STL-data.");
            }
        }
        if (!ended || inFacet) throw new InvalidDataException("STL-filen ser ud til at være afkortet.");
    }

    private static double Parse(string value) =>
        double.TryParse(value, NumberStyles.Float, CultureInfo.InvariantCulture, out double result)
            ? result : throw new InvalidDataException("STL-filen indeholder en ugyldig koordinat.");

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