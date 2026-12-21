using System.Text.Json;
using Csaver.Core;

namespace Csaver.Application;

public sealed class QuarantineService(ITreeService trees)
{
    // Reads the quarantine folders under the discovered roots and under the extra roots. A rollback keeps its quarantine in
    // the root of the task's destination, and that root is not always a discovered one.
    public List<QuarantineEntry> Load(IEnumerable<string>? extraRoots = null)
    {
        var output = new List<QuarantineEntry>();
        foreach (var root in DestinationRootRegistry.DiscoverRoots(extraRoots))
        {
            var quarantineRoot = Path.Combine(root, ".csaver-quarantine");
            if (!Directory.Exists(quarantineRoot)) continue;
            foreach (var directory in Directory.EnumerateDirectories(quarantineRoot)) output.Add(Read(directory));
        }
        return output.OrderByDescending(x => x.CreatedUtc).ToList();
    }

    // The roots the configuration's destinations use: the destination root itself and the root each task's destination
    // resolves to. A configuration that cannot be resolved contributes nothing here. The Migrate page reports that problem.
    public static List<string> RootsFor(PortableWorkspace workspace, ConfigurationService configurations, TaskResolver resolver)
    {
        var roots = new List<string>();
        var loaded = configurations.LoadFile(workspace.ConfigurationPath);
        if (!loaded.IsValid || loaded.Configuration is null) return roots;
        if (!string.IsNullOrWhiteSpace(loaded.Configuration.DestRoot)) roots.Add(loaded.Configuration.DestRoot);

        List<ResolvedMigrationTask> resolved;
        try
        {
            resolved = resolver.Resolve(loaded.Configuration);
        }
        catch (Exception ex) when (ex is ArgumentException or InvalidDataException or InvalidOperationException or IOException or NotSupportedException)
        {
            return roots;
        }

        foreach (var task in resolved)
        {
            try
            {
                roots.Add(DestinationRootRegistry.RootOf(task.Destination));
            }
            catch (Exception ex) when (ex is ArgumentException or NotSupportedException)
            {
                // A destination that cannot be a path contributes nothing.
            }
        }
        return roots;
    }

    private QuarantineEntry Read(string directory)
    {
        var id = Path.GetFileName(directory);
        var inventoryPath = Path.Combine(directory, "inventory.json");
        var payload = Path.Combine(directory, "payload");
        try
        {
            using var document = JsonDocument.Parse(File.ReadAllText(inventoryPath));
            var root = document.RootElement;
            var stored = Get(root, "StoredPath", payload);
            if (!Path.GetFullPath(stored).Equals(Path.GetFullPath(payload), StringComparison.OrdinalIgnoreCase))
                throw EngineException.BadData(null, EngineText.StoredPathMismatch());
            if (!Directory.Exists(payload)) throw EngineException.BadData(null, EngineText.QuarantinePayloadMissing());
            long? bytes = null;
            if (Directory.Exists(payload)) bytes = trees.GetStatistics(payload).Bytes;
            var journalPath = Get(root, "Journal", Get(root, "JournalPath", string.Empty));
            var journalState = string.Empty;
            if (File.Exists(journalPath))
            {
                try
                {
                    using var journal = JsonDocument.Parse(File.ReadAllText(journalPath));
                    journalState = Get(journal.RootElement, "State", string.Empty);
                }
                catch { journalState = "Unreadable"; }
            }
            return new QuarantineEntry
            {
                QuarantineId = Get(root, "QuarantineId", id), OperationId = Get(root, "OperationId", id),
                Source = Get(root, "Source", string.Empty), OriginalPath = Get(root, "OriginalPath", string.Empty), StoredPath = stored,
                CreatedUtc = DateTimeOffset.TryParse(Get(root, "CreatedUtc", string.Empty), out var created) ? created : null,
                SizeBytes = bytes, State = Get(root, "CleanupState", Get(root, "Status", "Retained")), JournalState = journalState,
                PayloadExists = Directory.Exists(payload)
            };
        }
        catch (Exception ex)
        {
            return new QuarantineEntry { QuarantineId = id, StoredPath = payload, PayloadExists = Directory.Exists(payload), State = "Invalid", Error = ex.Message };
        }
    }

    private static string Get(JsonElement root, string name, string fallback)
    {
        foreach (var property in root.EnumerateObject())
            if (property.Name.Equals(name, StringComparison.OrdinalIgnoreCase) && property.Value.ValueKind == JsonValueKind.String) return property.Value.GetString() ?? fallback;
        return fallback;
    }
}
