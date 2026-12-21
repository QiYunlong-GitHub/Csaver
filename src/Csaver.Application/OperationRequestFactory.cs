using System.Security.Cryptography;
using Csaver.Core;

namespace Csaver.Application;

// Choices that apply to one operation. Defaults keep the request conservative.
public sealed record OperationOptions(bool BroadRootAcknowledged = false, RepairPolicy RepairPolicy = RepairPolicy.DestWins, bool AbortOnConflict = false);

// Builds an operation request from the configuration as it is now. The selected tasks are frozen into the request,
// so the engine refuses to run if the configuration changes between preparing the request and starting it.
public sealed class OperationRequestFactory
{
    private readonly PortableWorkspace workspace;
    private readonly ConfigurationService configurations;
    private readonly TaskResolver resolver;

    public OperationRequestFactory(PortableWorkspace workspace, ConfigurationService configurations, TaskResolver resolver)
    {
        this.workspace = workspace;
        this.configurations = configurations;
        this.resolver = resolver;
    }

    public OperationRequest Create(OperationKind kind, IReadOnlyCollection<string> taskIds, OperationOptions? options = null)
    {
        var settings = options ?? new OperationOptions();
        var loaded = configurations.LoadFile(workspace.ConfigurationPath);
        if (!loaded.IsValid || loaded.Configuration is null)
            throw EngineException.Attach(new InvalidDataException(string.Join(Environment.NewLine, loaded.Issues.Select(x => x.Message))), ValidationDetails.Parts(loaded.Issues).ToArray());

        var wanted = taskIds.Distinct(StringComparer.OrdinalIgnoreCase).ToList();
        var selected = resolver.Resolve(loaded.Configuration)
            .Where(x => wanted.Contains(x.TaskId, StringComparer.OrdinalIgnoreCase))
            .ToList();
        if (selected.Count != wanted.Count)
            throw EngineException.Invalid(EngineText.SelectedTasksMissing());

        var frozen = selected.Select(TaskResolver.Freeze).ToList();
        return new OperationRequest
        {
            OperationId = Guid.NewGuid().ToString("N"),
            Kind = kind,
            BaseDirectory = workspace.BaseDirectory,
            ConfigurationPath = workspace.ConfigurationPath,
            ConfigurationSha256 = workspace.ComputeConfigurationSha256(),
            SelectedTaskIds = selected.Select(x => x.TaskId).ToList(),
            FrozenTasks = frozen,
            ResolvedTaskSetHash = TaskResolver.ComputeResolvedTaskSetHash(frozen),
            BroadRootAcknowledged = settings.BroadRootAcknowledged,
            RepairPolicy = settings.RepairPolicy,
            AbortOnConflict = settings.AbortOnConflict,
            Nonce = Convert.ToHexString(RandomNumberGenerator.GetBytes(32)).ToLowerInvariant()
        };
    }

    // Rollback and its read-only check name history records, not configured tasks, so the request carries no frozen tasks.
    public OperationRequest CreateForHistory(OperationKind kind, IReadOnlyCollection<string> historyIds, OperationOptions? options = null)
    {
        var settings = options ?? new OperationOptions();
        return new OperationRequest
        {
            OperationId = Guid.NewGuid().ToString("N"),
            Kind = kind,
            BaseDirectory = workspace.BaseDirectory,
            ConfigurationPath = workspace.ConfigurationPath,
            ConfigurationSha256 = workspace.ComputeConfigurationSha256(),
            SelectedHistoryIds = historyIds.Distinct(StringComparer.OrdinalIgnoreCase).ToList(),
            BroadRootAcknowledged = settings.BroadRootAcknowledged,
            Nonce = Convert.ToHexString(RandomNumberGenerator.GetBytes(32)).ToLowerInvariant()
        };
    }
}
