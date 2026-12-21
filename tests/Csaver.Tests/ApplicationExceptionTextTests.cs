using Csaver.Application;
using Csaver.Core;
using Csaver.Presentation;
using Microsoft.VisualStudio.TestTools.UnitTesting;

namespace Csaver.Tests;

// The application layer keeps the type and English text of each exception it throws. Chinese shows the same text translated.
[TestClass]
public sealed class ApplicationExceptionTextTests
{
    [TestMethod]
    public void JournalCreateAndTransitionErrorsKeepTheirTypesAndText()
    {
        using var folder = new TempFolder();
        var existing = Path.Combine(folder.Path, "existing.json");
        var missing = Path.Combine(folder.Path, "missing.json");
        File.WriteAllText(existing, "{}");
        var store = new JournalStore();

        var exists = Assert.ThrowsException<IOException>(() => store.Create(existing, new NativeJournal()));
        var transition = Assert.ThrowsException<InvalidOperationException>(() => store.Transition(missing, new NativeJournal { State = "Nonexistent" }, "Copying"));
        var notLoaded = Assert.ThrowsException<InvalidDataException>(() => store.RecoverPreCutover(missing, "operation", "metadata"));

        Assert.AreEqual($"Journal already exists: {existing}", exists.Message);
        Assert.AreEqual("Invalid journal transition: Nonexistent -> Copying", transition.Message);
        Assert.AreEqual($"Journal could not be loaded: {missing}", notLoaded.Message);

        var chinese = ChineseLocalizer();
        Assert.AreEqual($"事务记录已存在：{existing}", ErrorText.For(chinese, exists));
        Assert.AreEqual("事务记录的状态转换无效：Nonexistent -> Copying", ErrorText.For(chinese, transition));
        Assert.AreEqual($"无法加载事务记录：{missing}", ErrorText.For(chinese, notLoaded));
    }

    [TestMethod]
    public void JournalRecoveryRefusalsKeepTheirTypesAndText()
    {
        using var folder = new TempFolder();
        var path = Path.Combine(folder.Path, "journal.json");
        AtomicFiles.WriteJson(path, new NativeJournal { Kind = "ForwardMigration", OperationId = "operation", State = "Copying" });
        var store = new JournalStore();

        var identity = Assert.ThrowsException<InvalidOperationException>(() => store.RecoverPreCutover(path, "another-operation", "metadata"));
        var state = Assert.ThrowsException<InvalidOperationException>(() => store.RecoverPreCutover(path, "operation", "metadata"));

        Assert.AreEqual("The selected journal identity changed; recovery is refused.", identity.Message);
        Assert.AreEqual("Only a RecoveryRequired journal can be recovered; current state is Copying.", state.Message);

        var chinese = ChineseLocalizer();
        Assert.AreEqual("所选事务记录的标识已变化；拒绝恢复。", ErrorText.For(chinese, identity));
        Assert.AreEqual("只能恢复状态为 RecoveryRequired 的事务记录；当前状态为 Copying。", ErrorText.For(chinese, state));
    }

    [TestMethod]
    public void AtomicWriteWithoutAParentKeepsItsTypeAndText()
    {
        var error = Assert.ThrowsException<InvalidOperationException>(() => AtomicFiles.WriteText(@"C:\", "text"));

        Assert.AreEqual("File parent is unavailable.", error.Message);
        Assert.AreEqual("无法确定文件的父目录。", ErrorText.For(ChineseLocalizer(), error));
    }

    [TestMethod]
    public void ReloadFailureNamesEachProblemInBothLanguages()
    {
        var failure = ConfigurationService.ReloadFailure(
        [
            new ValidationIssue("DuplicateTaskIdentity", "Duplicate task identity: SAME.", Args: ["SAME"]),
            new ValidationIssue("TasksEmpty", "At least one task is required."),
        ]);

        Assert.IsInstanceOfType(failure, typeof(InvalidDataException));
        Assert.AreEqual("The saved configuration could not be reloaded: Duplicate task identity: SAME.; At least one task is required.", failure.Message);
        Assert.AreEqual("无法重新加载已保存的配置：任务标识重复：SAME。；至少需要一个任务。", ErrorText.For(ChineseLocalizer(), failure));
    }

    [TestMethod]
    public void DuplicateResolvedSourcesKeepTheirTypeAndText()
    {
        var configuration = Configuration(
            Definition("a", @"C:\A", @"D:\A"),
            Definition("b", @"C:\A", @"D:\B"));

        var error = Assert.ThrowsException<InvalidOperationException>(() => new TaskResolver().Resolve(configuration));

        Assert.AreEqual("Resolved task set contains duplicate canonical sources.", error.Message);
        Assert.AreEqual("解析出的任务集中存在重复的规范源路径。", ErrorText.For(ChineseLocalizer(), error));
    }

    [TestMethod]
    public void OverlappingResolvedPathsNameTheirTasksInBothLanguages()
    {
        var configuration = Configuration(
            Definition("a", @"C:\A", @"D:\A"),
            Definition("b", @"C:\A\B", @"D:\B"));

        var error = Assert.ThrowsException<InvalidOperationException>(() => new TaskResolver().Resolve(configuration));

        Assert.AreEqual("Resolved task set contains overlapping paths: a and b.", error.Message);
        Assert.AreEqual("解析出的任务集中存在重叠路径：a 和 b。", ErrorText.For(ChineseLocalizer(), error));
    }

    private static Localizer ChineseLocalizer()
    {
        var localizer = new Localizer(new LocalizationService());
        localizer.SetCulture("zh-CN");
        return localizer;
    }

    private static MigrationConfiguration Configuration(params MigrationTaskDefinition[] tasks) => new()
    {
        DestRoot = @"D:\Dest",
        Tasks = [.. tasks],
    };

    private static MigrationTaskDefinition Definition(string taskId, string source, string destination) => new()
    {
        TaskId = taskId, Group = "Test", Source = source, Dest = destination,
    };
}
