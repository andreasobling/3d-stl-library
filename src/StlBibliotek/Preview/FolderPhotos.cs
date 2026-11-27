using System.IO;
using System.Windows.Media.Imaging;

namespace StlBibliotek;

internal static class FolderPhotos
{
    public static string[] Find(string modelPath)
    {
        string modelName = Path.GetFileNameWithoutExtension(modelPath);
        return Directory.EnumerateFiles(Path.GetDirectoryName(modelPath)!)
            .Where(file => Path.GetExtension(file).ToUpperInvariant() is ".JPG" or ".JPEG" or ".PNG" or ".BMP" or ".GIF" or ".TIF" or ".TIFF")
            .OrderByDescending(file => string.Equals(Path.GetFileNameWithoutExtension(file), modelName, StringComparison.OrdinalIgnoreCase))
            .ThenBy(Path.GetFileName, StringComparer.CurrentCultureIgnoreCase)
            .ToArray();
    }

    public static BitmapImage Load(string path)
    {
        using var stream = File.OpenRead(path);
        var image = new BitmapImage();
        image.BeginInit();
        image.StreamSource = stream;
        image.CacheOption = BitmapCacheOption.OnLoad;
        image.DecodePixelWidth = 1600;
        image.EndInit();
        image.Freeze();
        return image;
    }
}