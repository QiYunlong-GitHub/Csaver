using Csaver.Core;

namespace Csaver.Presentation;

// Runs a prepared operation. The Windows app runs mutating operations in the elevated worker and the rest in this
// process. Tests use a fake.
public interface IOperationExecutor
{
    Task<OperationResult> RunAsync(OperationRequest request, IProgress<OperationProgress> progress, CancellationToken cancellationToken);
}

public static class OperationKinds
{
    // Operations that change files or audit records. They always run in the elevated worker.
    public static bool IsMutating(this OperationKind kind) =>
        kind is OperationKind.Migrate or OperationKind.Repair or OperationKind.Rollback or OperationKind.RecoverIncompleteMigration;
}
