using Csaver.Application;
using Csaver.Core;
using Csaver.Presentation;
using Csaver.Windows;

namespace Csaver.App.Services;

// Runs prepared operations for the window. Mutating operations go to the elevated worker, as they always have.
// Read-only operations run in this process.
public sealed class OperationExecutor(PortableWorkspace workspace, ITreeService trees, IJunctionService junctions,
    ConfigurationService configurations, TaskResolver resolver) : IOperationExecutor
{
    public Task<OperationResult> RunAsync(OperationRequest request, IProgress<OperationProgress> progress, CancellationToken cancellationToken)
    {
        if (request.Kind.IsMutating())
        {
            var executable = Environment.ProcessPath ?? throw new InvalidOperationException("The application path is unavailable.");
            return new WorkerClient(executable, workspace).RunElevatedAsync(request, progress, cancellationToken);
        }

        var engine = new NativeOperationEngine(junctions, trees, configurations, resolver, new JournalStore());
        return engine.ExecuteAsync(request, progress, cancellationToken);
    }
}
