using System.IO;

namespace StlBibliotek;

internal sealed record ModelEntry(string Path, string Note, bool Printed, bool Missing)
{
    public string Name => System.IO.Path.GetFileName(Path);
    public string Folder(string? root)
    {
        string folder = System.IO.Path.GetDirectoryName(Path)!;
        return root == null ? folder : System.IO.Path.GetRelativePath(root, folder);
    }
}