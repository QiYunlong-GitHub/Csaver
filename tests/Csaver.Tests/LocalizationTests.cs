using System.Globalization;
using System.Text.RegularExpressions;
using Microsoft.VisualStudio.TestTools.UnitTesting;
using Csaver.Application;

namespace Csaver.Tests;

[TestClass]
public sealed class LocalizationTests
{
    private static readonly Regex Placeholder = new(@"\{(\d+)(?:[,:][^}]*)?\}", RegexOptions.CultureInvariant);

    [TestMethod]
    public void BothCatalogsDefineTheSameKeys()
    {
        var english = LocalizationCatalog.ReadEmbedded(LocalizationCatalog.English);
        var chinese = LocalizationCatalog.ReadEmbedded(LocalizationCatalog.Chinese);

        var missingInChinese = english.Keys.Except(chinese.Keys, StringComparer.Ordinal).ToList();
        var missingInEnglish = chinese.Keys.Except(english.Keys, StringComparer.Ordinal).ToList();

        Assert.AreEqual(0, missingInChinese.Count, "Missing in zh-CN: " + string.Join(", ", missingInChinese));
        Assert.AreEqual(0, missingInEnglish.Count, "Missing in en-US: " + string.Join(", ", missingInEnglish));
        Assert.IsTrue(english.Count >= 27, "The catalogs must keep the existing window strings.");
    }

    [TestMethod]
    public void BothCatalogsUseTheSamePlaceholdersAndNoEmptyText()
    {
        var english = LocalizationCatalog.ReadEmbedded(LocalizationCatalog.English);
        var chinese = LocalizationCatalog.ReadEmbedded(LocalizationCatalog.Chinese);
        var problems = new List<string>();
        foreach (var (key, value) in english)
        {
            var translated = chinese[key];
            if (string.IsNullOrWhiteSpace(value) || string.IsNullOrWhiteSpace(translated)) problems.Add($"{key}: empty text");
            var expected = Placeholders(value);
            var actual = Placeholders(translated);
            if (!expected.SetEquals(actual)) problems.Add($"{key}: en-US uses {{{string.Join(",", expected)}}}, zh-CN uses {{{string.Join(",", actual)}}}");
            // Every template must be usable with string.Format.
            var args = Enumerable.Range(0, expected.Count == 0 ? 0 : expected.Max() + 1).Select(x => (object?)("a" + x)).ToArray();
            foreach (var template in new[] { value, translated })
            {
                try { _ = string.Format(CultureInfo.InvariantCulture, template, args); }
                catch (FormatException) { problems.Add($"{key}: invalid format string '{template}'"); }
            }
        }
        Assert.AreEqual(0, problems.Count, string.Join(Environment.NewLine, problems));
    }

    [TestMethod]
    public void LookupFallsBackFromChineseToEnglishToTheKey()
    {
        var service = new LocalizationService(Catalog(
            english: new() { ["Both"] = "Both", ["EnglishOnly"] = "English only" },
            chinese: new() { ["Both"] = "两者" }));

        service.SetCulture("zh-CN");

        Assert.AreEqual("两者", service["Both"]);
        Assert.AreEqual("English only", service["EnglishOnly"]);
        Assert.AreEqual("Nowhere", service["Nowhere"]);
    }

    [TestMethod]
    public void FormatFillsPlaceholdersInTheChosenLanguage()
    {
        var service = new LocalizationService(Catalog(
            english: new() { ["Copied"] = "Copied {0} of {1} files" },
            chinese: new() { ["Copied"] = "已复制 {0}/{1} 个文件" }));

        Assert.AreEqual("Copied 3 of 10 files", service.Format("Copied", 3, 10));
        service.SetCulture("zh-CN");
        Assert.AreEqual("已复制 3/10 个文件", service.Format("Copied", 3, 10));
        Assert.AreEqual("Unknown: 1, x", service.Format("Unknown", 1, "x"));
    }

    [TestMethod]
    public void BrokenTranslationFallsBackToTheEnglishTemplate()
    {
        var service = new LocalizationService(Catalog(
            english: new() { ["Copied"] = "Copied {0} files" },
            chinese: new() { ["Copied"] = "已复制 {0 个文件" }));
        service.SetCulture("zh-CN");

        Assert.AreEqual("Copied 5 files", service.Format("Copied", 5));
    }

    [TestMethod]
    public void SetCultureNormalizesAndRaisesCultureChangedOnlyOnChange()
    {
        var service = new LocalizationService();
        var raised = 0;
        service.CultureChanged += (_, _) => raised++;

        service.SetCulture("zh-TW");
        service.SetCulture("zh-CN");
        service.SetCulture("fr-FR");

        Assert.AreEqual("en-US", service.Culture.Name);
        Assert.AreEqual(2, raised);
        Assert.IsFalse(service.IsChinese);
    }

    [TestMethod]
    public void InitialCulturePrefersTheSavedChoiceThenTheWindowsLanguage()
    {
        var english = CultureInfo.GetCultureInfo("en-US");
        var chinese = CultureInfo.GetCultureInfo("zh-CN");

        Assert.AreEqual("zh-CN", LocalizationService.ResolveInitialCulture("zh-CN", english));
        Assert.AreEqual("en-US", LocalizationService.ResolveInitialCulture("en-us", chinese));
        Assert.AreEqual("zh-CN", LocalizationService.ResolveInitialCulture(null, chinese));
        Assert.AreEqual("zh-CN", LocalizationService.ResolveInitialCulture(null, CultureInfo.GetCultureInfo("zh-TW")));
        Assert.AreEqual("en-US", LocalizationService.ResolveInitialCulture(null, CultureInfo.GetCultureInfo("fr-FR")));
        Assert.AreEqual("zh-CN", LocalizationService.ResolveInitialCulture("xx-YY", chinese));
    }

    [TestMethod]
    public void UiSettingsRoundTrip()
    {
        using var folder = new TempFolder();
        var store = new UiSettingsStore(Path.Combine(folder.Path, "data", "ui-settings.json"));

        store.Save(new UiSettings { Language = "zh-CN", Theme = UiTheme.Dark });
        var loaded = store.Load();

        Assert.AreEqual("zh-CN", loaded.Language);
        Assert.AreEqual(UiTheme.Dark, loaded.Theme);
    }

    [TestMethod]
    public void MissingOrMalformedUiSettingsFallBackToDefaults()
    {
        using var folder = new TempFolder();
        var path = Path.Combine(folder.Path, "ui-settings.json");
        var store = new UiSettingsStore(path);

        AssertDefaults(store.Load());
        foreach (var content in new[] { "{ not json", "[]", "{\"theme\":\"purple\"}", "{\"theme\":7}" })
        {
            File.WriteAllText(path, content);
            AssertDefaults(store.Load());
        }

        File.WriteAllText(path, "{\"language\":\"fr-FR\",\"theme\":\"light\"}");
        var partial = store.Load();
        Assert.IsNull(partial.Language);
        Assert.AreEqual(UiTheme.Light, partial.Theme);
    }

    [TestMethod]
    public void WorkspaceKeepsUiSettingsInTheDataFolder()
    {
        var workspace = new PortableWorkspace(@"C:\Portable\Csaver");
        Assert.AreEqual(@"C:\Portable\Csaver\data\ui-settings.json", workspace.UiSettingsPath);
    }

    private static void AssertDefaults(UiSettings settings)
    {
        Assert.IsNull(settings.Language);
        Assert.AreEqual(UiTheme.System, settings.Theme);
    }

    private static HashSet<int> Placeholders(string text) =>
        Placeholder.Matches(text.Replace("{{", string.Empty, StringComparison.Ordinal).Replace("}}", string.Empty, StringComparison.Ordinal))
            .Select(x => int.Parse(x.Groups[1].Value, CultureInfo.InvariantCulture)).ToHashSet();

    private static LocalizationCatalog Catalog(Dictionary<string, string> english, Dictionary<string, string> chinese) =>
        new(new Dictionary<string, IReadOnlyDictionary<string, string>>
        {
            [LocalizationCatalog.English] = english,
            [LocalizationCatalog.Chinese] = chinese
        });
}
