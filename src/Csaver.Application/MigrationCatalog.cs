using Csaver.Core;

namespace Csaver.Application;

public sealed record CatalogTask(string TaskId, string Group, string Source, string Destination, string Guard, bool Enabled, bool IsBroadRoot, string PathState);

// An unfinished forward migration that the recovery operation can check. TaskId links it to a configured task.
public sealed record RecoveryItem(string TaskId, string Group, string JournalPath, string JournalState);

public sealed record CatalogSnapshot(bool IsValid, IReadOnlyList<LocalizedText> Problems, IReadOnlyList<CatalogTask> Tasks, IReadOnlyList<RecoveryItem> Recovery);

// Reads the configuration, resolves its tasks, and reports the state of each source path. It changes no files.
public sealed class MigrationCatalog
{
    private readonly PortableWorkspace workspace;
    private readonly ConfigurationService configurations;
    private readonly TaskResolver resolver;
    private readonly IJunctionService junctions;
    private readonly Func<IEnumerable<string>> findIncompleteJournals;

    // The journal search scans every destination drive by default. Tests pass their own list.
    public MigrationCatalog(PortableWorkspace workspace, ConfigurationService configurations, TaskResolver resolver, IJunctionService junctions,
        Func<IEnumerable<string>>? findIncompleteJournals = null)
    {
        this.workspace = workspace;
        this.configurations = configurations;
        this.resolver = resolver;
        this.junctions = junctions;
        this.findIncompleteJournals = findIncompleteJournals ?? (() => workspace.FindIncompleteJournals());
    }

    public CatalogSnapshot Load()
    {
        var recovery = FindRecovery();
        var loaded = configurations.LoadFile(workspace.ConfigurationPath);
        if (!loaded.IsValid || loaded.Configuration is null)
            return new CatalogSnapshot(false, ValidationDetails.Parts(loaded.Issues), [], recovery);

        List<ResolvedMigrationTask> resolved;
        try
        {
            resolved = resolver.Resolve(loaded.Configuration);
        }
        catch (Exception ex) when (ex is ArgumentException or InvalidDataException or InvalidOperationException or IOException or NotSupportedException)
        {
            return new CatalogSnapshot(false, [EngineException.MessageOf(ex)], [], recovery);
        }

        var tasks = resolved
            .Select(task => new CatalogTask(task.TaskId, task.Group, task.Source, task.Destination, task.Guard, !task.Disabled, task.IsBroadRoot, DescribePath(task)))
            .ToList();
        return new CatalogSnapshot(true, [], tasks, recovery);
    }

    private string DescribePath(ResolvedMigrationTask task)
    {
        try
        {
            return PathStates.Describe(junctions.Inspect(task.Source), task.Destination);
        }
        catch (Exception ex) when (ex is ArgumentException or IOException or UnauthorizedAccessException or NotSupportedException)
        {
            return "Unknown";
        }
    }

    private List<RecoveryItem> FindRecovery()
    {
        var store = new JournalStore();
        var items = new List<RecoveryItem>();
        foreach (var path in findIncompleteJournals())
        {
            var journal = store.Load(path);
            if (journal is null || !string.Equals(journal.Kind, "ForwardMigration", StringComparison.OrdinalIgnoreCase) || string.IsNullOrWhiteSpace(journal.TaskId)) continue;
            items.Add(new RecoveryItem(journal.TaskId, journal.Group, path, journal.State));
        }
        return items;
    }
}
