using System.Text.RegularExpressions;
using Csaver.Application;
using Csaver.Core;
using Csaver.Presentation;
using Microsoft.VisualStudio.TestTools.UnitTesting;

namespace Csaver.Tests;

[TestClass]
public sealed class GuardExpressionBuilderTests
{
    [TestMethod]
    public void ProgramNamesAreEscapedSoDotsMatchLiterally()
    {
        var build = GuardExpressionBuilder.Build(null, ["app.exe"]);

        Assert.IsTrue(build.IsValid);
        Assert.AreEqual("app\\.exe", build.Expression);
        var regex = new Regex(build.Expression, RegexOptions.IgnoreCase | RegexOptions.CultureInvariant);
        Assert.IsTrue(regex.IsMatch("APP.EXE"));
        Assert.IsFalse(regex.IsMatch("appXexe"));
    }

    [TestMethod]
    public void NewNamesAreMergedAfterTheExistingAlternativesInTheirOrder()
    {
        var build = GuardExpressionBuilder.Build("workbuddy|genie|doubao", ["Weixin"]);

        Assert.AreEqual("workbuddy|genie|doubao|Weixin", build.Expression);
        Assert.IsTrue(build.IsValid);
    }

    [TestMethod]
    public void DuplicatesAreRemovedIgnoringCase()
    {
        var build = GuardExpressionBuilder.Build("WeChat|wechat|WeChat", ["WeChat", "weixin", "Weixin"]);

        Assert.AreEqual("WeChat|weixin", build.Expression);
        Assert.IsTrue(build.IsValid);
    }

    [TestMethod]
    public void EmptyAlternativesAreDroppedBecauseTheyWouldMatchEveryProcess()
    {
        var build = GuardExpressionBuilder.Build("a||b|  |", []);

        Assert.IsTrue(build.IsValid);
        Assert.AreEqual("a|b", build.Expression);
        Assert.IsFalse(new Regex(build.Expression).IsMatch("xyz"), "An empty alternative would have matched this name too.");
    }

    [TestMethod]
    public void APipeInsideAGroupOrAnEscapeIsNotASplitPoint()
    {
        var build = GuardExpressionBuilder.Build("(a|b)|c\\|d", ["Weixin"]);

        Assert.AreEqual("(a|b)|c\\|d|Weixin", build.Expression);
        Assert.IsTrue(build.IsValid);
    }

    [TestMethod]
    public void AnInvalidExistingPatternIsRefusedAndNothingIsBuilt()
    {
        var build = GuardExpressionBuilder.Build("(abc", ["Weixin"]);

        Assert.IsFalse(build.IsValid);
        Assert.AreEqual(GuardExpressionBuilder.InvalidExpression, build.Error);
        Assert.AreEqual("(abc", build.Expression);
    }

    [TestMethod]
    public void NoNamesAndNoPatternIsReportedAsEmpty()
    {
        var build = GuardExpressionBuilder.Build("   ", []);

        Assert.IsFalse(build.IsValid);
        Assert.AreEqual(GuardExpressionBuilder.Empty, build.Error);
    }
}

[TestClass]
public sealed class GuardPickerViewModelTests
{
    [TestMethod]
    public void ThePickerFiltersTheRunningProgramsAndKeepsChecksWhenFiltering()
    {
        var localizer = new Localizer(new LocalizationService());
        var picker = new GuardPickerViewModel(localizer, new FakeProcessCatalog());

        picker.Open();
        Assert.AreEqual(3, picker.Visible.Count);

        picker.Filter = "wei";
        Assert.AreEqual(1, picker.Visible.Count, "Only Weixin contains 'wei'.");
        picker.Visible[0].IsChecked = true;

        picker.Filter = string.Empty;
        Assert.IsTrue(picker.Visible.Single(x => x.ProcessName == "Weixin").IsChecked);
    }

    [TestMethod]
    public void ApplyMergesTheCheckedNamesAndClosesOnlyWhenValid()
    {
        var localizer = new Localizer(new LocalizationService());
        var picker = new GuardPickerViewModel(localizer, new FakeProcessCatalog());
        picker.Open();

        var none = picker.Apply("feishu|lark");
        Assert.IsFalse(none.IsValid);
        Assert.AreEqual(localizer["Config.Guard.NoneChecked"], picker.Error);
        Assert.IsTrue(picker.IsOpen);

        picker.Visible.Single(x => x.ProcessName == "chrome").IsChecked = true;
        var applied = picker.Apply("feishu|lark");
        Assert.IsTrue(applied.IsValid);
        Assert.AreEqual("feishu|lark|chrome", applied.Expression);
        Assert.IsFalse(picker.IsOpen);
    }

    [TestMethod]
    public void AnInvalidPatternKeepsThePickerOpenWithAReason()
    {
        var localizer = new Localizer(new LocalizationService());
        var picker = new GuardPickerViewModel(localizer, new FakeProcessCatalog());
        picker.Open();
        picker.Visible.Single(x => x.ProcessName == "chrome").IsChecked = true;

        var build = picker.Apply("(broken");

        Assert.IsFalse(build.IsValid);
        Assert.IsTrue(picker.IsOpen);
        Assert.AreEqual(localizer.Format("Config.Guard.Invalid", "(broken"), picker.Error);
    }

    [TestMethod]
    public void TheSystemProcessListReturnsProgramsWithoutFailing()
    {
        var programs = new SystemProcessCatalog().ListRunning();

        Assert.IsTrue(programs.Count > 0);
        Assert.AreEqual(programs.Count, programs.Select(x => x.ProcessName).Distinct(StringComparer.OrdinalIgnoreCase).Count());
    }
}

[TestClass]
public sealed class TaskIdTests
{
    [TestMethod]
    public void FolderNamesBecomeLowerCaseSlugs()
    {
        Assert.AreEqual("trae-cn", TaskIds.FromFolderName("Trae CN"));
        Assert.AreEqual("codebuddy", TaskIds.FromFolderName("CodeBuddy"));
        Assert.AreEqual("微信", TaskIds.FromFolderName("微信"));
        Assert.AreEqual("task", TaskIds.FromFolderName("!!"));
    }

    [TestMethod]
    public void UniqueAddsTheFirstFreeSuffixIgnoringCase()
    {
        Assert.AreEqual("trae", TaskIds.Unique("trae", ["Other"]));
        Assert.AreEqual("trae-2", TaskIds.Unique("trae", ["TRAE"]));
        Assert.AreEqual("trae-3", TaskIds.Unique("trae", ["trae", "trae-2"]));
    }

    [TestMethod]
    public void GroupIsTheFolderNameAndADriveRootIsCustom()
    {
        Assert.AreEqual("Trae", TaskIds.GroupFor(@"C:\Users\me\AppData\Roaming\Trae"));
        Assert.AreEqual("Trae", TaskIds.GroupFor(@"C:\Users\me\AppData\Roaming\Trae\"));
        Assert.AreEqual("Custom", TaskIds.GroupFor(@"C:\"));
    }
}

[TestClass]
public sealed class TaskMigrationStatusTests
{
    [TestMethod]
    public void ATaskIsMigratedOnlyWhileItsSourceIsAJunctionToItsDestination()
    {
        using var folder = new TempFolder();
        var destinationRoot = Path.Combine(folder.Path, "dest");
        var task = new MigrationTaskDefinition { TaskId = "alpha", Group = "DevCache", Root = "Home", Rel = ".alpha" };
        var expectedDestination = Path.Combine(destinationRoot, "Home", ".alpha");
        var resolver = new TaskResolver();

        Assert.IsTrue(TaskMigrationStatus.IsMigrated(task, destinationRoot, resolver, new JunctionTo(expectedDestination)));
        Assert.IsFalse(TaskMigrationStatus.IsMigrated(task, destinationRoot, resolver, new JunctionTo(Path.Combine(folder.Path, "elsewhere"))));
        Assert.IsFalse(TaskMigrationStatus.IsMigrated(task, destinationRoot, resolver, new PlainFolder()));
    }

    // Every path reports a Junction that points at the given target.
    private sealed class JunctionTo(string target) : IJunctionService
    {
        public JunctionInfo Inspect(string path) => new(Exists: true, IsDirectory: true, IsReparsePoint: true, IsJunction: true, Target: target);
        public void Create(string path, string target) => throw new NotSupportedException();
        public void Delete(string path) => throw new NotSupportedException();
    }

    // Every path is an ordinary folder.
    private sealed class PlainFolder : IJunctionService
    {
        public JunctionInfo Inspect(string path) => new(Exists: true, IsDirectory: true, IsReparsePoint: false, IsJunction: false, Target: null);
        public void Create(string path, string target) => throw new NotSupportedException();
        public void Delete(string path) => throw new NotSupportedException();
    }
}
