using Csaver.Application;
using Csaver.Core;
using Csaver.Presentation;
using Microsoft.VisualStudio.TestTools.UnitTesting;

namespace Csaver.Tests;

[TestClass]
public sealed class NoticeTextTests
{
    // Two tasks whose identities differ only by case. Configuration validation reports them as a duplicate.
    private const string DuplicateTasks = "{\"Tasks\":[{\"TaskId\":\"same\",\"Group\":\"A\",\"Source\":\"C:\\\\A\"},{\"TaskId\":\"SAME\",\"Group\":\"B\",\"Source\":\"C:\\\\B\"}]}";

    [TestMethod]
    public void AConfigurationProblemOnTheMigratePageIsShownInTheCurrentLanguage()
    {
        using var folder = new TempFolder();
        var fixture = new MigrateFixture(folder, configuration: DuplicateTasks);

        StringAssert.Contains(fixture.Model.Notice, "Duplicate task identity: SAME.");

        fixture.Localizer.SetCulture("zh-CN");
        StringAssert.StartsWith(fixture.Model.Notice, "必须先修正配置，才能列出任务：");
        StringAssert.Contains(fixture.Model.Notice, "任务标识重复：SAME。");
    }

    [TestMethod]
    public void TheRequestFactoryErrorIsShownInTheCurrentLanguage()
    {
        using var folder = new TempFolder();
        var workspace = new PortableWorkspace(folder.Path);
        workspace.Initialize(DuplicateTasks);
        var factory = new OperationRequestFactory(workspace, new ConfigurationService(), new TaskResolver());
        var error = Assert.ThrowsException<InvalidDataException>(() => factory.Create(OperationKind.PreviewMigration, ["same"], new OperationOptions()));

        var english = new Localizer(new LocalizationService());
        var chinese = new Localizer(new LocalizationService());
        chinese.SetCulture("zh-CN");
        Assert.AreEqual("Duplicate task identity: SAME.", ErrorText.For(english, error));
        Assert.AreEqual("任务标识重复：SAME。", ErrorText.For(chinese, error));
    }

    [TestMethod]
    public void AnErrorWithoutPartsShowsItsEnglishMessageInEveryLanguage()
    {
        var chinese = new Localizer(new LocalizationService());
        chinese.SetCulture("zh-CN");

        Assert.AreEqual("Access is denied.", ErrorText.For(chinese, new UnauthorizedAccessException("Access is denied.")));
    }
}
