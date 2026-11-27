using System.Globalization;
using System.IO;
using System.Windows.Media.Media3D;

namespace StlBibliotek;

internal sealed class StlReader(string path) : IDisposable
{
    private readonly FileStream stream = File.OpenRead(path);

    public void Read(Action<Point3D, Point3D, Point3D> add, CancellationToken token)
    {
        token.ThrowIfCancellationRequested();
        using var binary = new BinaryReader(stream, System.Text.Encoding.UTF8, leaveOpen: true);
        long binaryCount = 0;
        if (stream.Length >= 84)
        {
            stream.Position = 80;
            binaryCount = binary.ReadUInt32();
        }
        bool isBinary = stream.Length >= 84 && stream.Length == 84 + 50 * binaryCount;

        ReadFaces(stream, binary, isBinary, binaryCount, add, token);
    }

    public void Dispose() => stream.Dispose();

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

}
