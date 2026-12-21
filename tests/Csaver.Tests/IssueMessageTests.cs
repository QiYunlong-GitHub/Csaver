using System.Text.RegularExpressions;
using Csaver.Application;
using Csaver.Core;
using Csaver.Presentation;
using Microsoft.VisualStudio.TestTools.UnitTesting;

namespace Csaver.Tests;

[TestClass]
public sealed class IssueMessageTests
{
    private static readonly string[] Inputs =
    [
        "{",
        "\"text\"",
        "{\"Tasks\":\"text\"}",
        "{\"Tasks\":[]}",
        "[1]",
        "{\"Tasks\":[{\"Group\":123,\"Source\":\"C:\\\\A\"}]}",
        "{\"Tasks\":[{\"Group\":\"A\",\"Source\":\"C:\\\\A\"}],\"DestRoot\":5}",
        "{\"tAsKs\":[{\"Group\":\"A\",\"Source\":\"C:\\\\A\"}],\"Tasks\":[{\"Group\":\"A\",\"Source\":\"C:\\\\A\"}]}",
        "{\"Tasks\":[{\"Group\":\"A\",\"Source\":\"C:\\\\A\"}],\"DestRoot\":\"D:\\\\A\",\"destRoot\":\"E:\\\\B\"}",
        "{\"Tasks\":[{\"Group\":\"A\",\"Source\":\"C:\\\\A\",\"Guard\":\"[\"}]}",
        "{\"Tasks\":[{\"TaskId\":\"same\",\"Group\":\"A\",\"Source\":\"C:\\\\A\"},{\"TaskId\":\"SAME\",\"Group\":\"B\",\"Source\":\"C:\\\\B\"}]}",
        "{\"Tasks\":[{\"Group\":\"A\"}]}",
        "{\"Tasks\":[{\"Source\":\"C:\\\\A\"}]}",
        "{\"Tasks\":[{\"Group\":\"A\",\"Source\":\"C:\\\\A\",\"Exclude\":true}]}",
        "{\"Tasks\":[{\"Group\":\"A\",\"Source\":\"C:\\\\A\\\\*\\\\B\"}]}",
        "{\"Tasks\":[{\"Group\":\"A\",\"Source\":\"C:\\\\A\",\"TrustedReparsePoints\":[\"..\\\\x\"]}]}",
    ];

    // Every English issue text must equal the message the engine wrote, so existing English assertions keep passing.
    [TestMethod]
    public void EnglishIssueTextIsTheMessageTheEngineWrites()
    {
        var localizer = new Localizer(new LocalizationService());
        localizer.SetCulture("en-US");
        var seen = new HashSet<string>(StringComparer.Ordinal);
        foreach (var json in Inputs)
        {
            foreach (var issue in new ConfigurationService().Parse(json).Issues)
            {
                seen.Add(issue.Code);
                Assert.AreEqual(issue.Message, IssueText.For(localizer, issue), issue.Code);
            }
        }

        var expected = new[]
        {
            "JsonMalformed", "TopLevelShapeInvalid", "TasksMustBeArray", "TasksEmpty", "TaskShapeInvalid", "TaskTypeInvalid",
            "DestRootTypeInvalid", "AmbiguousRootProperty", "GuardRegexInvalid", "DuplicateTaskIdentity", "GroupRequired",
            "SourceDefinitionMissing", "UnknownTaskProperty", "WildcardShapeInvalid", "TrustedReparsePointInvalid",
        };
        var missing = expected.Where(code => !seen.Contains(code)).ToList();
        Assert.AreEqual(0, missing.Count, "These inputs no longer produce: " + string.Join(", ", missing));
    }

    [TestMethod]
    public void ChineseIssueTextFormatsTheSameArguments()
    {
        var localizer = new Localizer(new LocalizationService());
        localizer.SetCulture("zh-CN");
        var duplicate = new ConfigurationService()
            .Parse("{\"Tasks\":[{\"TaskId\":\"same\",\"Group\":\"A\",\"Source\":\"C:\\\\A\"},{\"TaskId\":\"SAME\",\"Group\":\"B\",\"Source\":\"C:\\\\B\"}]}")
            .Issues.Single(x => x.Code == "DuplicateTaskIdentity");
        Assert.AreEqual("任务标识重复：SAME。", IssueText.For(localizer, duplicate));

        var scan = new ValidationIssue("DestinationScanFailed", "Destination scan failed: denied", TaskId: "a", Args: ["Destination", "failed", "denied"]);
        Assert.AreEqual("目标目录扫描失败：denied", IssueText.For(localizer, scan));
    }

    // Every code the application writes must have an Issue.<Code> entry in both catalogs.
    [TestMethod]
    public void EveryValidationCodeHasAnEntryInBothCatalogs()
    {
        var folder = Path.Combine(FindRepositoryRoot(), "src", "Csaver.Application");
        var source = string.Join("\n", Directory.GetFiles(folder, "*.cs").Select(path => File.ReadAllText(path)));
        var codes = Regex.Matches(source, "new\\(\"([A-Za-z]+)\"").Select(m => m.Groups[1].Value)
            .Concat(Regex.Matches(source, "Invalid\\(\\w+, \"([A-Za-z]+)\"").Select(m => m.Groups[1].Value))
            .Concat(new[] { "SourceScanFailed", "DestinationScanFailed" })
            .Distinct(StringComparer.Ordinal)
            .ToList();
        Assert.IsTrue(codes.Count >= 25, "The scan found too few validation codes, so the pattern no longer matches the source.");

        var english = LocalizationCatalog.ReadEmbedded(LocalizationCatalog.English);
        var chinese = LocalizationCatalog.ReadEmbedded(LocalizationCatalog.Chinese);
        var missing = codes.Select(code => "Issue." + code)
            .Where(key => !english.ContainsKey(key) || !chinese.ContainsKey(key))
            .ToList();
        Assert.AreEqual(0, missing.Count, "Add these to both catalogs: " + string.Join(", ", missing));
    }

    private static string FindRepositoryRoot()
    {
        var current = new DirectoryInfo(AppContext.BaseDirectory);
        while (current is not null && !File.Exists(Path.Combine(current.FullName, "Csaver.Gui.slnx"))) current = current.Parent;
        return current?.FullName ?? throw new DirectoryNotFoundException("The repository root was not found.");
    }
}
