using Csaver.Core;

namespace Csaver.Windows;

// Allows one mutating worker operation at a time for this Csaver installation. The lock is a file
// opened with FileShare.None, so the operating system releases it when the worker exits, including
// after a crash. A Mutex is not used because it must be released on the thread that acquired it,
// and the worker resumes on other threads after each await.
internal static class OperationLock
{
    public static FileStream? TryAcquire()
    {
        var directory = Path.Combine(AppContext.BaseDirectory, "data");
        try
        {
            Directory.CreateDirectory(directory);
            return new FileStream(Path.Combine(directory, "operation.lock"), FileMode.OpenOrCreate, FileAccess.ReadWrite, FileShare.None);
        }
        catch (IOException) { return null; }
        catch (UnauthorizedAccessException) { return null; }
    }

    public static OperationResult BusyResult(OperationRequest request)
    {
        var result = new OperationResult
        {
            OperationId = request.OperationId,
            Kind = request.Kind,
            StartedUtc = DateTimeOffset.UtcNow,
            CompletedUtc = DateTimeOffset.UtcNow,
            Success = false,
        };
        result.SetMessage(EngineText.OperationBusy());
        return result;
    }
}
