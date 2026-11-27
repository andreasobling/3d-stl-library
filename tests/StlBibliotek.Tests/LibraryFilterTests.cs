namespace StlBibliotek.Tests;

public class LibraryFilterTests
{
    private static readonly ModelEntry Model = new(@"D:\3D printing\Rollespil\Axe Beak.stl", "", false, false);

    [Theory]
    [InlineData("ROLLESPIL  beak", true)]
    [InlineData("axE\t.stl", true)]
    [InlineData("beak nightmare", false)]
    [InlineData("   ", true)]
    public void SearchRequiresEveryWordAcrossNameAndPath(string query, bool expected) =>
        Assert.Equal(expected, new LibraryFilter(query, PrintFilter.All).Matches(Model));

    [Theory]
    [InlineData("Printed", true, false, true)]
    [InlineData("Printed", true, true, false)]
    [InlineData("NotPrinted", false, false, true)]
    [InlineData("NotPrinted", false, true, false)]
    [InlineData("Missing", true, true, true)]
    [InlineData("Missing", false, false, false)]
    [InlineData("All", true, true, true)]
    public void StatusFilterAccountsForMissingFiles(string filter, bool printed, bool missing, bool expected)
    {
        var entry = Model with { Printed = printed, Missing = missing };
        Assert.Equal(expected, new LibraryFilter("", Enum.Parse<PrintFilter>(filter)).Matches(entry));
    }
}