using System.Collections.ObjectModel;
using Csaver.Core;

namespace Csaver.Presentation;

// Runs one operation at a time and shows its progress. Cancelling is refused once the operation reaches its critical
// section, because stopping there could leave a cutover half done. The stage and message are shown in the current language.
public sealed class OperationRunner : ObservableObject
{
    private const int MaxLogLines = 500;
    private readonly IOperationExecutor executor;
    private readonly Localizer localizer;
    private CancellationTokenSource? cancellation;
    private bool isRunning;
    private bool criticalSection;
    private LocalizedText stageText = LocalizedText.Plain(string.Empty);
    private LocalizedText messageText = LocalizedText.Plain(string.Empty);
    private double? percent;

    public OperationRunner(IOperationExecutor executor, Localizer localizer)
    {
        this.executor = executor;
        this.localizer = localizer;
        localizer.CultureChanged += (_, _) =>
        {
            OnPropertyChanged(nameof(Stage));
            OnPropertyChanged(nameof(Message));
        };
    }

    public ObservableCollection<string> Log { get; } = [];

    public bool IsRunning
    {
        get => isRunning;
        private set
        {
            if (SetProperty(ref isRunning, value)) OnPropertyChanged(nameof(CanCancel));
        }
    }

    public bool InCriticalSection => criticalSection;
    public bool CanCancel => IsRunning && !criticalSection;
    public string Stage => localizer.Text(stageText);
    public string Message => localizer.Text(messageText);
    public double? Percent { get => percent; private set => SetProperty(ref percent, value); }

    public async Task<OperationResult> RunAsync(OperationRequest request)
    {
        if (IsRunning) throw new InvalidOperationException("Another operation is already running.");

        var source = new CancellationTokenSource();
        cancellation = source;
        criticalSection = false;
        SetProgressText(LocalizedText.Plain(string.Empty), LocalizedText.Plain(string.Empty));
        Percent = null;
        IsRunning = true;
        try
        {
            return await executor.RunAsync(request, new Progress<OperationProgress>(Report), source.Token);
        }
        catch (OperationCanceledException)
        {
            var cancelled = new OperationResult
            {
                OperationId = request.OperationId,
                Kind = request.Kind,
                StartedUtc = DateTimeOffset.UtcNow,
                CompletedUtc = DateTimeOffset.UtcNow,
                Cancelled = true
            };
            cancelled.SetMessage(EngineText.Cancelled());
            return cancelled;
        }
        finally
        {
            cancellation = null;
            criticalSection = false;
            IsRunning = false;
            source.Dispose();
        }
    }

    // Returns false when cancelling is not allowed right now, for example inside the critical section.
    public bool Cancel()
    {
        if (!CanCancel || cancellation is null) return false;
        cancellation.Cancel();
        return true;
    }

    private void Report(OperationProgress item)
    {
        criticalSection = item.CriticalSection;
        OnPropertyChanged(nameof(CanCancel));
        OnPropertyChanged(nameof(InCriticalSection));
        SetProgressText(item.StageText ?? LocalizedText.Plain(item.Stage), item.MessageText ?? LocalizedText.Plain(item.Message));
        Percent = item.Percent;
        Log.Add($"[{Stage}] [{item.TaskId}] {Message}");
        while (Log.Count > MaxLogLines) Log.RemoveAt(0);
    }

    private void SetProgressText(LocalizedText stage, LocalizedText message)
    {
        stageText = stage;
        messageText = message;
        OnPropertyChanged(nameof(Stage));
        OnPropertyChanged(nameof(Message));
    }
}
