using System.IO;

namespace StlBibliotek.Tests;

public class AppearanceSettingsTests
{
    [Fact]
    public void SavesThemeAndPanelSizesAndCanResetOnlyTheLayout()
    {
        using var folder = new TestDirectory();
        string path = Path.Combine(folder.Path, "settings", "appearance.json");
        var store = new AppearanceSettingsStore(path);
        Assert.Equal(new AppearanceSettings(), store.Load());

        var custom = new AppearanceSettings(AppTheme.Slate, 0.48, 185);
        store.Save(custom);
        Assert.Equal(custom, new AppearanceSettingsStore(path).Load());

        var resetLayout = custom with { ListShare = null, DetailsHeight = null };
        store.Save(resetLayout);
        Assert.Equal(new AppearanceSettings(AppTheme.Slate), new AppearanceSettingsStore(path).Load());
    }

    [Theory]
    [InlineData("invalid JSON")]
    [InlineData("{\"Theme\": 99, \"ListShare\": 3, \"DetailsHeight\": -1}")]
    public void FallsBackToDefaultsForInvalidSavedSettings(string json)
    {
        using var folder = new TestDirectory();
        string path = folder.Write("appearance.json", json);
        Assert.Equal(new AppearanceSettings(), new AppearanceSettingsStore(path).Load());
    }
}