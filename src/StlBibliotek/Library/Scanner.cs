using System.IO;

namespace StlBibliotek;

internal sealed record ScannedFile(string Path, long Size, long Modified);
internal sealed record ScanResult(List<ScannedFile> Files, int Errors);

internal static class Scanner
{
    public static ScanResult Scan(string root, Action<int>? progress = null)
    {
        if (!Directory.Exists(root))
            throw new DirectoryNotFoundException($"Kan ikke åbne {root}. Kontrollér drevet eller vælg en anden mappe.");

        var files = new List<ScannedFile>();
        var pending = new Stack<string>();
        pending.Push(root);
        int errors = 0;
        while (pending.TryPop(out var directory))
        {
            try
            {
                foreach (string path in Directory.EnumerateFileSystemEntries(directory))
                {
                    try
                    {
                        var attributes = File.GetAttributes(path);
                        if ((attributes & FileAttributes.Directory) != 0)
                        {
                            // Junctions and symbolic directories can lead outside the library or create cycles.
                            if ((attributes & FileAttributes.ReparsePoint) == 0) pending.Push(path);
                        }
                        else if (Path.GetExtension(path).Equals(".stl", StringComparison.OrdinalIgnoreCase))
                        {
                            var info = new FileInfo(path);
                            files.Add(new(path, info.Length, info.LastWriteTimeUtc.Ticks));
                            if (files.Count % 100 == 0) progress?.Invoke(files.Count);
                        }
                    }
                    catch (Exception error) when (error is IOException or UnauthorizedAccessException)
                    {
                        errors++;
                    }
                }
            }
            catch (Exception error) when (directory != root && error is (IOException or UnauthorizedAccessException))
            {
                errors++;
            }
        }
        return new(files, errors);
    }
}