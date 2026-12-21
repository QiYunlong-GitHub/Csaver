using System.Globalization;
using System.Reflection;
using System.Text.Json;
using Csaver.Core;

namespace Csaver.Application;

// Translated text for each supported culture. The catalogs are embedded in this assembly, so the
// single-file release carries both languages without separate resource assemblies.
public sealed class LocalizationCatalog
{
    public const string English = "en-US";
    public const string Chinese = "zh-CN";

    private static readonly Lazy<LocalizationCatalog> Embedded = new(() => new LocalizationCatalog(new Dictionary<string, IReadOnlyDictionary<string, string>>
    {
        [English] = ReadEmbedded(English),
        [Chinese] = ReadEmbedded(Chinese)
    }));

    private readonly Dictionary<string, IReadOnlyDictionary<string, string>> cultures;

    public LocalizationCatalog(IReadOnlyDictionary<string, IReadOnlyDictionary<string, string>> cultures)
    {
        this.cultures = new Dictionary<string, IReadOnlyDictionary<string, string>>(StringComparer.OrdinalIgnoreCase);
        foreach (var pair in cultures)
            this.cultures[pair.Key] = new Dictionary<string, string>(pair.Value, StringComparer.Ordinal);
    }

    public static IReadOnlyList<string> SupportedCultures { get; } = [English, Chinese];

    public static LocalizationCatalog Default => Embedded.Value;

    public bool TryGet(string culture, string key, out string value)
    {
        value = string.Empty;
        return cultures.TryGetValue(culture, out var entries) && entries.TryGetValue(key, out value!);
    }

    // Maps any culture name to a supported one: every Chinese variant uses Simplified Chinese,
    // and everything else uses English.
    public static string Normalize(string? culture) =>
        !string.IsNullOrWhiteSpace(culture) && culture.Trim().StartsWith("zh", StringComparison.OrdinalIgnoreCase) ? Chinese : English;

    // The window catalog and the engine catalog are embedded separately and merged here. A key in both is an error.
    public static IReadOnlyDictionary<string, string> ReadEmbedded(string culture)
    {
        var entries = new Dictionary<string, string>(StringComparer.Ordinal);
        ReadInto($"Csaver.Localization.{culture}.json", entries);
        ReadInto($"Csaver.Localization.engine.{culture}.json", entries);
        return entries;
    }

    private static void ReadInto(string name, Dictionary<string, string> entries)
    {
        using var stream = typeof(LocalizationCatalog).Assembly.GetManifestResourceStream(name)
            ?? throw new InvalidOperationException($"Embedded localization catalog is missing: {name}");
        using var document = JsonDocument.Parse(stream, new JsonDocumentOptions { CommentHandling = JsonCommentHandling.Skip, AllowTrailingCommas = true });
        foreach (var property in document.RootElement.EnumerateObject())
        {
            if (property.Value.ValueKind != JsonValueKind.String)
                throw new InvalidDataException($"Localization entry '{property.Name}' in {name} must be a string.");
            if (!entries.TryAdd(property.Name, property.Value.GetString()!))
                throw new InvalidDataException($"Localization key '{property.Name}' is defined more than once ({name}).");
        }
    }
}

public sealed class LocalizationService
{
    private readonly LocalizationCatalog catalog;

    public LocalizationService() : this(LocalizationCatalog.Default) { }

    public LocalizationService(LocalizationCatalog catalog) => this.catalog = catalog;

    public CultureInfo Culture { get; private set; } = CultureInfo.GetCultureInfo(LocalizationCatalog.English);
    public bool IsChinese => Culture.Name.StartsWith("zh", StringComparison.OrdinalIgnoreCase);
    public event EventHandler? CultureChanged;

    public void SetCulture(string name)
    {
        var normalized = LocalizationCatalog.Normalize(name);
        if (string.Equals(Culture.Name, normalized, StringComparison.OrdinalIgnoreCase)) return;
        Culture = CultureInfo.GetCultureInfo(normalized);
        CultureChanged?.Invoke(this, EventArgs.Empty);
    }

    // Lookup order: the current culture, then English, then the key itself.
    public string this[string key] => Template(key, Culture.Name) ?? key;

    // Like the indexer, but reports a missing key instead of returning the key itself.
    public bool TryGet(string key, out string text)
    {
        var template = Template(key, Culture.Name);
        text = template ?? string.Empty;
        return template is not null;
    }

    public string Format(string key, params object?[] args)
    {
        var template = Template(key, Culture.Name);
        if (template is null) return args.Length == 0 ? key : key + ": " + string.Join(", ", args);
        if (TryFormat(Culture, template, args, out var text)) return text;
        // A broken translation must not hide the message; use the English template instead.
        var english = Template(key, LocalizationCatalog.English);
        return english is not null && TryFormat(CultureInfo.GetCultureInfo(LocalizationCatalog.English), english, args, out text) ? text : template;
    }

    // Text for an engine message. English returns the message as the engine wrote it. Other cultures format the
    // template stored under the message key, and fall back to the English text when no template can be used.
    public string Text(LocalizedText text)
    {
        if (string.IsNullOrEmpty(text.Key) || string.Equals(Culture.Name, LocalizationCatalog.English, StringComparison.OrdinalIgnoreCase))
            return text.English;
        var template = Template(text.Key, Culture.Name);
        return template is not null && TryFormat(Culture, template, text.Args.ToArray(), out var formatted) ? formatted : text.English;
    }

    // The saved choice wins. Without one, the Windows display language decides on first start.
    public static string ResolveInitialCulture(string? saved, CultureInfo windowsCulture)
    {
        if (!string.IsNullOrWhiteSpace(saved))
        {
            var match = LocalizationCatalog.SupportedCultures.FirstOrDefault(x => x.Equals(saved.Trim(), StringComparison.OrdinalIgnoreCase));
            if (match is not null) return match;
        }
        return LocalizationCatalog.Normalize(windowsCulture.Name);
    }

    private string? Template(string key, string culture)
    {
        if (catalog.TryGet(culture, key, out var value)) return value;
        return catalog.TryGet(LocalizationCatalog.English, key, out value) ? value : null;
    }

    private static bool TryFormat(CultureInfo culture, string template, object?[] args, out string text)
    {
        try
        {
            text = string.Format(culture, template, args);
            return true;
        }
        catch (FormatException)
        {
            text = string.Empty;
            return false;
        }
    }
}
