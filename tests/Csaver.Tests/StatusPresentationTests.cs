using System.Globalization;
using System.Text.RegularExpressions;
using Csaver.Application;
using Csaver.Core;
using Csaver.Presentation;
using Microsoft.VisualStudio.TestTools.UnitTesting;

namespace Csaver.Tests;

[TestClass]
public sealed class EngineMessageTests
{
    [TestMethod]
    public void EnglishWordingMatchesWhatTheEngineHasAlwaysWritten()
    {
        Assert.AreEqual("Elevated worker is healthy.", EngineText.Healthy().English);
        Assert.AreEqual("3 quarantine entries found.", EngineText.QuarantineCount(3).English);
        Assert.AreEqual("Operation cancelled before the critical cutover section.", EngineText.Cancelled().English);
        Assert.AreEqual("Explained configuration for 2 task(s); no paths, files, or audit artifacts were changed.", EngineText.ExplainSummary(2).English);
        Assert.AreEqual("Previewed 1 task(s); blocked=0; alreadyLinked=1; no migration paths or audit artifacts were changed.", EngineText.PreviewSummary(1, 0, 1).English);
        Assert.AreEqual("Repair previewed 3 task(s); no paths or audit artifacts were changed.", EngineText.RepairPreviewSummary(3).English);
        Assert.AreEqual("Recovered 1 incomplete transaction(s); no source, destination, staging data, manifest, or journal was deleted.", EngineText.RecoverySummary(1).English);
        Assert.AreEqual("Recovery refused for 2 transaction(s); no data was deleted.", EngineText.RecoveryRefused(2).English);
        Assert.AreEqual("Migration finished: 1 committed, 0 committed with staging left behind, 2 skipped, 3 failed, 4 not attempted.", EngineText.MigrationSummary(1, 0, 2, 3, 4).English);
        Assert.AreEqual("Repair finished for 5 task(s).", EngineText.RepairSummary(5).English);
        Assert.AreEqual("6 rollback candidate(s) listed; blocked records are shown with reasons.", EngineText.RollbackCandidates(6).English);
        Assert.AreEqual("Rollback preview complete; no changes made.", EngineText.RollbackPreviewComplete().English);
        Assert.AreEqual("Rollback execution complete.", EngineText.RollbackComplete().English);
    }

    [TestMethod]
    public void EnglishCatalogRendersEveryEngineMessageExactlyLikeTheEngine()
    {
        var english = LocalizationCatalog.ReadEmbedded(LocalizationCatalog.English);
        var messages = new[]
        {
            EngineText.Healthy(), EngineText.QuarantineCount(3), EngineText.Cancelled(), EngineText.ExplainSummary(2),
            EngineText.PreviewSummary(1, 0, 1), EngineText.RepairPreviewSummary(3), EngineText.RecoverySummary(1),
            EngineText.RecoveryRefused(2), EngineText.MigrationSummary(1, 0, 2, 3, 4), EngineText.RepairSummary(5),
            EngineText.RollbackCandidates(6), EngineText.RollbackPreviewComplete(), EngineText.RollbackComplete()
        };
        foreach (var message in messages)
        {
            string template = english[message.Key];
            Assert.AreEqual(message.English, string.Format(CultureInfo.InvariantCulture, template, message.Args.ToArray()), message.Key);
        }
    }

    [TestMethod]
    public void ChineseSummariesUseTheTranslationsAndKeepTheNumbers()
    {
        var localizer = new Localizer(new LocalizationService());
        localizer.SetCulture("zh-CN");

        Assert.AreEqual("已解释 2 个任务的配置；未修改路径、文件或审计产物。", localizer.Text(EngineText.ExplainSummary(2)));
        Assert.AreEqual("迁移完成：1 个已提交，0 个已提交但暂存未清理，2 个已跳过，3 个失败，4 个未执行。", localizer.Text(EngineText.MigrationSummary(1, 0, 2, 3, 4)));
        Assert.AreEqual("已完成 5 个任务的修复。", localizer.Text(EngineText.RepairSummary(5)));
    }

    [TestMethod]
    public void TextWithoutAKeyIsReturnedUnchangedInEveryLanguage()
    {
        var localizer = new Localizer(new LocalizationService());
        var plain = LocalizedText.Plain("Access is denied.");

        Assert.AreEqual("Access is denied.", localizer.Text(plain));
        localizer.SetCulture("zh-CN");
        Assert.AreEqual("Access is denied.", localizer.Text(plain));
        Assert.AreEqual("Repair finished for 5 task(s).", new Localizer(new LocalizationService()).Text(EngineText.RepairSummary(5)));
    }
}

[TestClass]
public sealed class StatusPresentationTests
{
    [TestMethod]
    public void LabelsShowTheNameAndTheCodeInEachLanguage()
    {
        var localizer = new Localizer(new LocalizationService());
        var presenter = new StatusPresenter(localizer);

        Assert.AreEqual("Migrated (OK)", presenter.Label("OK"));
        Assert.AreEqual("Failed; recovery needed (FAIL_TRANSACTION)", presenter.Label("FAIL_TRANSACTION"));
        Assert.AreEqual("UNMAPPED_CODE", presenter.Label("UNMAPPED_CODE"));
        Assert.AreEqual(string.Empty, presenter.Label(null));

        localizer.SetCulture("zh-CN");

        Assert.AreEqual("已迁移 (OK)", presenter.Label("OK"));
        Assert.AreEqual("失败，需要恢复 (FAIL_TRANSACTION)", presenter.Label("FAIL_TRANSACTION"));
    }

    [TestMethod]
    public void TonesGroupTheCodesForTheStatusColours()
    {
        var presenter = new StatusPresenter(new Localizer(new LocalizationService()));

        Assert.AreEqual(StatusTone.Success, presenter.Tone("OK"));
        Assert.AreEqual(StatusTone.Success, presenter.Tone("SKIP_ALREADY_LINK"));
        Assert.AreEqual(StatusTone.Attention, presenter.Tone("COMMITTED_WITH_STAGING"));
        Assert.AreEqual(StatusTone.Attention, presenter.Tone("FAIL_MANIFEST"));
        Assert.AreEqual(StatusTone.Failure, presenter.Tone("FAIL_TRANSACTION"));
        Assert.AreEqual(StatusTone.Failure, presenter.Tone("PREFLIGHT_FAILED"));
        Assert.AreEqual(StatusTone.Neutral, presenter.Tone("PLAN"));
    }

    [TestMethod]
    public void OperationSummaryFollowsTheLanguageOfTheWindow()
    {
        var localizer = new Localizer(new LocalizationService());
        var presenter = new StatusPresenter(localizer);
        var result = new OperationResult { Success = true };
        result.SetMessage(EngineText.RepairSummary(2));

        Assert.AreEqual("Repair finished for 2 task(s).", presenter.Message(result));
        localizer.SetCulture("zh-CN");
        Assert.AreEqual("已完成 2 个任务的修复。", presenter.Message(result));

        var untranslated = new OperationResult { Message = "Csaver could not start." };
        Assert.AreEqual("Csaver could not start.", presenter.Message(untranslated));
    }

    [TestMethod]
    public void EveryStatusCodeHasALabelInBothLanguages()
    {
        var english = LocalizationCatalog.ReadEmbedded(LocalizationCatalog.English);
        var chinese = LocalizationCatalog.ReadEmbedded(LocalizationCatalog.Chinese);
        var missing = StatusCodes.All
            .Select(code => $"Status.{code}")
            .Where(key => !english.ContainsKey(key) || !chinese.ContainsKey(key))
            .ToList();

        Assert.AreEqual(0, missing.Count, string.Join(", ", missing));
        Assert.AreEqual(StatusCodes.All.Count, StatusCodes.All.Distinct(StringComparer.Ordinal).Count());
    }

    [TestMethod]
    public void EveryStatusTheEngineWritesIsListed()
    {
        var windows = Path.Combine(FindRepositoryRoot(), "src", "Csaver.Windows");
        var assignment = new Regex(@"\bStatus\s*=(?!=)\s*([^;,\r\n]*)", RegexOptions.CultureInvariant);
        var literal = new Regex("\"([A-Z][A-Z0-9]*(?:_[A-Z0-9]+)*)\"", RegexOptions.CultureInvariant);
        var written = new SortedSet<string>(StringComparer.Ordinal);

        foreach (var file in Directory.GetFiles(windows, "*.cs", SearchOption.AllDirectories)
                     .Where(x => !x.Contains($"{Path.DirectorySeparatorChar}obj{Path.DirectorySeparatorChar}", StringComparison.OrdinalIgnoreCase)
                              && !x.Contains($"{Path.DirectorySeparatorChar}bin{Path.DirectorySeparatorChar}", StringComparison.OrdinalIgnoreCase)))
        {
            foreach (Match match in assignment.Matches(File.ReadAllText(file)))
                foreach (Match code in literal.Matches(match.Groups[1].Value))
                    written.Add(code.Groups[1].Value);
        }

        Assert.IsTrue(written.Count >= 20, "The scan found too few status codes, so the pattern no longer matches the engine source.");
        var unlisted = written.Except(StatusCodes.All, StringComparer.Ordinal).ToList();
        Assert.AreEqual(0, unlisted.Count, "Add these to StatusCodes and to both catalogs: " + string.Join(", ", unlisted));
    }

    private static string FindRepositoryRoot()
    {
        var current = new DirectoryInfo(AppContext.BaseDirectory);
        while (current is not null && !File.Exists(Path.Combine(current.FullName, "Csaver.Gui.slnx"))) current = current.Parent;
        return current?.FullName ?? throw new DirectoryNotFoundException("Csaver.Gui.slnx was not found above the test output.");
    }
}
