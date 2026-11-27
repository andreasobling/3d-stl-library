namespace StlBibliotek;

internal enum PrintFilter { All, Printed, NotPrinted, Missing }

internal sealed class LibraryFilter(string query, PrintFilter status)
{
    private readonly string[] words = query.Split((char[]?)null, StringSplitOptions.RemoveEmptyEntries);

    public bool Matches(ModelEntry entry)
    {
        bool include = status switch
        {
            PrintFilter.Printed => entry.Printed && !entry.Missing,
            PrintFilter.NotPrinted => !entry.Printed && !entry.Missing,
            PrintFilter.Missing => entry.Missing,
            _ => true
        };
        return include && words.All(word => entry.Path.Contains(word, StringComparison.OrdinalIgnoreCase));
    }
}