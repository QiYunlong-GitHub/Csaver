using System.Text.RegularExpressions;
using System.Xml.Linq;
using Microsoft.VisualStudio.TestTools.UnitTesting;

namespace Csaver.Tests;

// Repository checks for the window markup. Colors must come from the Fluent theme so light and
// dark modes both work, and user-facing text must come from the catalogs so both languages work.
[TestClass]
public sealed class XamlConventionTests
{
    private static readonly HashSet<string> ColorProperties = new(StringComparer.Ordinal)
    {
        "Background", "Foreground", "BorderBrush", "Fill", "Stroke", "Color", "CaretBrush", "SelectionBrush", "OpacityMask",
        "TextElement.Foreground", "TextBlock.Foreground", "Control.Background", "Control.Foreground", "Border.Background", "Border.BorderBrush"
    };

    private static readonly HashSet<string> TextProperties = new(StringComparer.Ordinal)
    {
        "Text", "Content", "Header", "ToolTip", "Title", "AutomationProperties.Name", "AutomationProperties.HelpText", "ToolTipService.ToolTip"
    };

    // Brand names are the same in every language.
    private static readonly HashSet<string> AllowedText = new(StringComparer.Ordinal) { "Csaver" };

    // Resource values written as element text that are never shown to the user.
    private static readonly HashSet<string> NonTextElements = new(StringComparer.Ordinal)
    {
        "FontFamily", "Thickness", "CornerRadius", "Double", "Int32", "Boolean", "GridLength", "Duration", "Color"
    };

    private static readonly Regex HexColor = new("^#[0-9A-Fa-f]{3,8}$", RegexOptions.CultureInvariant);

    [TestMethod]
    public void AppXamlUsesThemeBrushesInsteadOfLiteralColors()
    {
        var problems = new List<string>();
        foreach (var file in XamlFiles())
        {
            foreach (var element in XDocument.Load(file).Descendants())
            {
                foreach (var attribute in element.Attributes())
                {
                    var name = attribute.Name.LocalName;
                    if (HexColor.IsMatch(attribute.Value.Trim())) problems.Add($"{Relative(file)}: {element.Name.LocalName}.{name}=\"{attribute.Value}\"");
                    else if (ColorProperties.Contains(name) && IsLiteralColor(attribute.Value)) problems.Add($"{Relative(file)}: {element.Name.LocalName}.{name}=\"{attribute.Value}\"");
                }
                if (element.Name.LocalName == "Setter" && ColorProperties.Contains((string?)element.Attribute("Property") ?? string.Empty) &&
                    element.Attribute("Value") is { } value && IsLiteralColor(value.Value))
                    problems.Add($"{Relative(file)}: Setter {element.Attribute("Property")!.Value}=\"{value.Value}\"");
                if (element.Name.LocalName is "Color" or "SolidColorBrush" && !element.HasElements && IsLiteralColor(element.Value))
                    problems.Add($"{Relative(file)}: <{element.Name.LocalName}>{element.Value.Trim()}</{element.Name.LocalName}>");
            }
        }
        Assert.AreEqual(0, problems.Count, "Use Fluent theme brushes (DynamicResource) instead of literal colors:" + Environment.NewLine + string.Join(Environment.NewLine, problems));
    }

    [TestMethod]
    public void AllXamlTakesUserFacingTextFromTheCatalogs()
    {
        var problems = new List<string>();
        foreach (var file in XamlFiles())
        {
            foreach (var element in XDocument.Load(file).Descendants())
            {
                foreach (var attribute in element.Attributes())
                    if (TextProperties.Contains(attribute.Name.LocalName) && IsLiteralText(attribute.Value))
                        problems.Add($"{Relative(file)}: {element.Name.LocalName}.{attribute.Name.LocalName}=\"{attribute.Value}\"");
                if (element.Name.LocalName == "Setter" && TextProperties.Contains((string?)element.Attribute("Property") ?? string.Empty) &&
                    element.Attribute("Value") is { } value && IsLiteralText(value.Value))
                    problems.Add($"{Relative(file)}: Setter {element.Attribute("Property")!.Value}=\"{value.Value}\"");
                if (NonTextElements.Contains(element.Name.LocalName)) continue;
                foreach (var text in element.Nodes().OfType<XText>())
                    if (IsLiteralText(text.Value)) problems.Add($"{Relative(file)}: <{element.Name.LocalName}> contains \"{text.Value.Trim()}\"");
            }
        }
        Assert.AreEqual(0, problems.Count, "Use {loc:Text Key} or a bound property instead of literal text:" + Environment.NewLine + string.Join(Environment.NewLine, problems));
    }

    [TestMethod]
    public void TheChecksFindLiteralColorsAndText()
    {
        Assert.IsTrue(IsLiteralColor("Red"));
        Assert.IsTrue(IsLiteralColor("#FF0000"));
        Assert.IsFalse(IsLiteralColor("Transparent"));
        Assert.IsFalse(IsLiteralColor("{DynamicResource TextFillColorPrimaryBrush}"));
        Assert.IsTrue(IsLiteralText("Save"));
        Assert.IsTrue(IsLiteralText("{}{0} files"));
        Assert.IsFalse(IsLiteralText("{loc:Text Settings.Theme}"));
        Assert.IsFalse(IsLiteralText("Csaver"));
        Assert.IsFalse(IsLiteralText("\uE713"));
        Assert.IsFalse(IsLiteralText("  →  "));
    }

    private static bool IsLiteralColor(string value)
    {
        var text = value.Trim();
        if (text.Length == 0 || text.Equals("Transparent", StringComparison.Ordinal)) return false;
        return !(text.StartsWith('{') && !text.StartsWith("{}", StringComparison.Ordinal));
    }

    private static bool IsLiteralText(string value)
    {
        var text = value.Trim();
        if (text.StartsWith('{') && !text.StartsWith("{}", StringComparison.Ordinal)) return false;
        if (text.StartsWith("{}", StringComparison.Ordinal)) text = text[2..];
        return text.Any(char.IsLetter) && !AllowedText.Contains(text);
    }

    private static IEnumerable<string> XamlFiles()
    {
        var app = Path.Combine(RepositoryRoot(), "src", "Csaver.App");
        var files = Directory.GetFiles(app, "*.xaml", SearchOption.AllDirectories)
            .Where(x => !x.Contains($"{Path.DirectorySeparatorChar}obj{Path.DirectorySeparatorChar}", StringComparison.OrdinalIgnoreCase) &&
                        !x.Contains($"{Path.DirectorySeparatorChar}bin{Path.DirectorySeparatorChar}", StringComparison.OrdinalIgnoreCase))
            .ToList();
        Assert.IsTrue(files.Count >= 5, "Expected the shell, page, and theme XAML files.");
        return files;
    }

    private static string Relative(string file) => Path.GetRelativePath(RepositoryRoot(), file);

    private static string RepositoryRoot()
    {
        var current = new DirectoryInfo(AppContext.BaseDirectory);
        while (current is not null && !File.Exists(Path.Combine(current.FullName, "Csaver.Gui.slnx"))) current = current.Parent;
        return current?.FullName ?? throw new DirectoryNotFoundException("Repository root not found.");
    }
}
