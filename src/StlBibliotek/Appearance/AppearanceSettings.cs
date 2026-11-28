using System.IO;
using System.Text.Json;
using System.Text.Json.Serialization;

namespace StlBibliotek;

internal enum AppTheme { White, Black, Slate }

internal sealed record AppearanceSettings(
    AppTheme Theme = AppTheme.White,
    double? ListShare = null,
    double? DetailsHeight = null);

internal sealed class AppearanceSettingsStore(string path)
{
    private static readonly JsonSerializerOptions Options = new()
    {
        Converters = { new JsonStringEnumConverter() },
        WriteIndented = true
    };

    public AppearanceSettings Load()
    {
        try
        {
            var settings = JsonSerializer.Deserialize<AppearanceSettings>(File.ReadAllText(path), Options);
            if (settings == null) return new();
            return settings with
            {
                Theme = Enum.IsDefined(settings.Theme) ? settings.Theme : AppTheme.White,
                ListShare = settings.ListShare is > 0 and < 1 ? settings.ListShare : null,
                DetailsHeight = settings.DetailsHeight is >= 90 and <= 5000 ? settings.DetailsHeight : null
            };
        }
        catch (Exception error) when (error is IOException or UnauthorizedAccessException or JsonException)
        {
            return new();
        }
    }

    public void Save(AppearanceSettings settings)
    {
        string directory = Path.GetDirectoryName(path)!;
        Directory.CreateDirectory(directory);
        string temporary = Path.Combine(directory, $".{Guid.NewGuid():N}.tmp");
        try
        {
            File.WriteAllText(temporary, JsonSerializer.Serialize(settings, Options));
            File.Move(temporary, path, overwrite: true);
        }
        finally
        {
            if (File.Exists(temporary)) File.Delete(temporary);
        }
    }
}