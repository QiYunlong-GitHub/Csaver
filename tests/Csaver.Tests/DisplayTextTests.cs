using System.Text.RegularExpressions;
using Microsoft.VisualStudio.TestTools.UnitTesting;
using Csaver.Application;
using Csaver.Core;
using Csaver.Presentation;

namespace Csaver.Tests;

// The window shows stored codes (statuses, states, operation kinds) through the catalogs. These tests
// fail when a code the program can show has no name, so new codes cannot appear untranslated.
[TestClass]
public sealed class DisplayTextTests
{
    private static readonly IReadOnlyDictionary<string, string> English = LocalizationCatalog.ReadEmbedded(LocalizationCatalog.English);

    [TestMethod]
    public void EveryStatusTheEngineAndWorkerWriteHasAName()
    {
        var sources = new[] { "NativeOperationEngine.cs", "WorkerBridge.cs", "OperationLock.cs" }
            .Select(x => File.ReadAllText(Path.Combine(RepositoryRoot(), "src", "Csaver.Windows", x)));
        // All-caps literals in these files are status codes; "FAIL" and "SKIP" are only prefixes used for matching.
        var codes = sources.SelectMany(x => Regex.Matches(x, "\"([A-Z]{2,}(?:_[A-Z]+)*)\"").Select(m => m.Groups[1].Value))
            .Where(x => x is not ("FAIL" or "SKIP")).ToHashSet(StringComparer.Ordinal);

        Assert.IsTrue(codes.Count >= 25, "Expected to find the engine's status codes.");
        var missing = codes.Where(x => !English.ContainsKey("Status." + x)).OrderBy(x => x).ToList();
        Assert.AreEqual(0, missing.Count, "Add Status.<code> entries for: " + string.Join(", ", missing));
    }

    [TestMethod]
    public void EveryOperationKindRepairPolicyAndPathStateHasAName()
    {
        var keys = Enum.GetNames<OperationKind>().Select(x => "Kind." + x)
            .Concat(Enum.GetNames<RepairPolicy>().Select(x => "RepairPolicy." + x))
            .Concat(new[] { "Absent", "Directory", "HealthyJunction", "WrongJunction", "UnsafeReparse", "File", "Invalid", "Unknown" }.Select(x => "PathState." + x))
            .Concat(new[] { "Retained", "Invalid" }.Select(x => "QuarantineState." + x))
            .Concat(new[] { "Unreadable", "Committed", "COMPLETED", "RecoveryRequired", "RollbackIncomplete" }.Select(x => "JournalState." + x));
        var missing = keys.Where(x => !English.ContainsKey(x)).ToList();
        Assert.AreEqual(0, missing.Count, "Missing catalog entries: " + string.Join(", ", missing));
    }

    [TestMethod]
    public void EveryJournalStateHasAName()
    {
        // The transition table in JournalStore lists every state a journal can be in.
        var source = File.ReadAllText(Path.Combine(RepositoryRoot(), "src", "Csaver.Application", "JournalStore.cs"));
        var table = source[source.IndexOf("Allowed =", StringComparison.Ordinal)..source.IndexOf("public void Create", StringComparison.Ordinal)];
        var states = Regex.Matches(table, "\"([A-Za-z]+)\"").Select(m => m.Groups[1].Value).ToHashSet(StringComparer.Ordinal);

        Assert.IsTrue(states.Count >= 15, "Expected to find the journal states.");
        var missing = states.Where(x => !English.ContainsKey("JournalState." + x)).OrderBy(x => x).ToList();
        Assert.AreEqual(0, missing.Count, "Add JournalState.<state> entries for: " + string.Join(", ", missing));
    }

    [TestMethod]
    public void EveryMenuCommandHasANameAndADescription()
    {
        var menu = Enum.GetValues<OperationKind>().Where(x => x != OperationKind.Health);
        var missing = menu.SelectMany(x => new[] { "Command." + x, x.ToString() }).Where(x => !English.ContainsKey(x)).ToList();
        Assert.AreEqual(0, missing.Count, "Missing catalog entries: " + string.Join(", ", missing));
    }

    [TestMethod]
    public void DisplayCodeTranslatesKnownCodesAndKeepsUnknownOnes()
    {
        var localizer = new Localizer(new LocalizationService());
        localizer.SetCulture("zh-CN");

        Assert.AreEqual("已迁移", localizer.DisplayCode("OK", "Status"));
        Assert.AreEqual("已迁移（联接）", localizer.DisplayCode("HealthyJunction", "PathState", "Status"));
        Assert.AreEqual("已迁移", localizer.DisplayCode("OK", "PathState", "Status"), "Later prefixes are tried when earlier ones have no entry.");
        Assert.AreEqual("迁移", localizer.DisplayCode(OperationKind.Migrate.ToString(), "Kind"));
        Assert.AreEqual("SOMETHING_NEW", localizer.DisplayCode("SOMETHING_NEW", "Status"));
        Assert.AreEqual(string.Empty, localizer.DisplayCode(null, "Status"));
        Assert.AreEqual(string.Empty, localizer.DisplayCode("  ", "Status"));

        localizer.SetCulture("en-US");
        Assert.AreEqual("Migrated", localizer.DisplayCode("OK", "Status"));
    }

    [TestMethod]
    public void TryGetReportsMissingKeys()
    {
        var service = new LocalizationService();
        Assert.IsTrue(service.TryGet("Common.Cancel", out var text));
        Assert.AreEqual("Cancel", text);
        Assert.IsFalse(service.TryGet("No.Such.Key", out text));
        Assert.AreEqual(string.Empty, text);
    }

    [TestMethod]
    public void ByteSizeUsesBinaryUnits()
    {
        Assert.AreEqual("0 B", ByteSize.Format(0));
        Assert.AreEqual("1023 B", ByteSize.Format(1023));
        Assert.AreEqual("1 KB", ByteSize.Format(1024));
        Assert.AreEqual("1.5 MB", ByteSize.Format(1024L * 1024 * 3 / 2));
        Assert.AreEqual("11.26 GB", ByteSize.Format(12_090_000_000));
        Assert.AreEqual("0 B", ByteSize.Format(-5));
    }

    [TestMethod]
    public void WorkspaceNotWritableKeepsTheEnglishMessage()
    {
        var error = new WorkspaceNotWritableException(new UnauthorizedAccessException("Access denied."));
        Assert.IsInstanceOfType<IOException>(error);
        Assert.AreEqual("Csaver must be extracted to a writable folder. Move it out of protected locations such as Program Files. (Access denied.)", error.Message);
    }

    private static string RepositoryRoot()
    {
        var current = new DirectoryInfo(AppContext.BaseDirectory);
        while (current is not null && !File.Exists(Path.Combine(current.FullName, "Csaver.Gui.slnx"))) current = current.Parent;
        return current?.FullName ?? throw new DirectoryNotFoundException("Repository root not found.");
    }
}
