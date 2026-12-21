using System.Text.Json;
using Csaver.Application;
using Microsoft.VisualStudio.TestTools.UnitTesting;

namespace Csaver.Tests;

[TestClass]
public sealed class QuarantineTests
{
    [TestMethod]
    public void TheRootOfADestinationFollowsTheAppDataMovedRule()
    {
        Assert.AreEqual(@"D:\AppDataMoved", DestinationRootRegistry.RootOf(@"D:\AppDataMoved\Roaming\Trae"));
        Assert.AreEqual(@"D:\AppDataMoved", DestinationRootRegistry.RootOf(@"D:\AppDataMoved"));
        Assert.AreEqual(@"C:\work\dest", DestinationRootRegistry.RootOf(@"C:\work\dest\alpha"));
        Assert.AreEqual(@"D:\AppDataMoved2", DestinationRootRegistry.RootOf(@"D:\AppDataMoved2\alpha"));
    }

    [TestMethod]
    public void AnEntryUnderTheConfiguredDestinationRootIsListedWithItsFormerDestination()
    {
        using var folder = new TempFolder();
        var workspace = new PortableWorkspace(folder.Path);
        Directory.CreateDirectory(workspace.ConfigurationDirectory);
        var destRoot = Path.Combine(folder.Path, "dest-root");
        var destination = Path.Combine(destRoot, "alpha");
        Directory.CreateDirectory(destination);
        var rootText = destRoot.Replace("\\", "\\\\", StringComparison.Ordinal);
        var sourceText = Path.Combine(folder.Path, "src", "alpha").Replace("\\", "\\\\", StringComparison.Ordinal);
        File.WriteAllText(workspace.ConfigurationPath, $$"""
            {
              "DestRoot": "{{rootText}}",
              "Tasks": [ { "TaskId": "alpha", "Group": "Test", "Source": "{{sourceText}}", "Dest": "{{rootText}}\\alpha" } ]
            }
            """);

        var quarantineDirectory = Path.Combine(destRoot, ".csaver-quarantine", "q1");
        var payload = Path.Combine(quarantineDirectory, "payload");
        Directory.CreateDirectory(payload);
        File.WriteAllText(Path.Combine(quarantineDirectory, "inventory.json"), JsonSerializer.Serialize(new Dictionary<string, string>
        {
            ["QuarantineId"] = "q1",
            ["OperationId"] = "op1",
            ["Source"] = Path.Combine(folder.Path, "src", "alpha"),
            ["OriginalPath"] = destination,
            ["StoredPath"] = payload,
            ["CreatedUtc"] = "2026-01-01T00:00:00Z"
        }));

        var service = new QuarantineService(new Csaver.Windows.WindowsTreeService());
        var roots = QuarantineService.RootsFor(workspace, new ConfigurationService(), new TaskResolver());

        var entry = service.Load(roots).Single(x => x.QuarantineId == "q1");
        Assert.AreEqual(destination, entry.OriginalPath);
        Assert.IsTrue(entry.PayloadExists);
        Assert.IsFalse(service.Load().Any(x => x.QuarantineId == "q1"), "A root the configuration does not name must stay unread.");
    }
}
