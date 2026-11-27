using System.IO;

namespace StlBibliotek;

internal sealed record ModelEntry(string Path, string Note, bool Printed, bool Missing)
{
    public string Name => System.IO.Path.GetFileName(Path);
    public string Folder(string root) => System.IO.Path.GetRelativePath(root, System.IO.Path.GetDirectoryName(Path)!);
}