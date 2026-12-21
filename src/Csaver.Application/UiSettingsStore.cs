using System.Text.Json;
using Csaver.Core;

namespace Csaver.Application;

public enum UiTheme { System, Light, Dark }

// Window preferences only. Nothing here affects migration, repair, or rollback.
public sealed class UiSettings
{
    public int SchemaVersion { get; set; } = 1;
    // Null until the user picks a language; until then the Windows display language decides.
    public string? Language { get; set; }
    public UiTheme Theme { get; set; } = UiTheme.System;
}

public sealed class UiSettingsStore(string path)
{
    public string Path { get; } = path;

    // A missing, unreadable, or malformed file yields defaults, so a bad settings file never stops the app.
    public UiSettings Load()
    {
        try
        {
            if (!File.Exists(Path)) return new UiSettings();
            var settings = JsonSerializer.Deserialize<UiSettings>(File.ReadAllText(Path), JsonDefaults.Options) ?? new UiSettings();
            if (!Enum.IsDefined(settings.Theme)) settings.Theme = UiTheme.System;
            if (settings.Language is not null)
                settings.Language = LocalizationCatalog.SupportedCultures.FirstOrDefault(x => x.Equals(settings.Language.Trim(), StringComparison.OrdinalIgnoreCase));
            return settings;
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or JsonException or NotSupportedException)
        {
            return new UiSettings();
        }
    }

    public void Save(UiSettings settings) => AtomicFiles.WriteJson(Path, settings);
}
