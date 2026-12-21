using System.Collections.ObjectModel;
using Csaver.Application;
using Csaver.Core;

namespace Csaver.Presentation;

// One configured task on the Migrate page. Selection belongs to the row, and the last outcome is shown on it.
public sealed class MigrationTaskRow : ObservableObject
{
    private bool isSelected;

    public MigrationTaskRow(CatalogTask task, string pathStateLabel, string lastStatusLabel, StatusTone lastTone, string lastDetail, bool selected)
    {
        TaskId = task.TaskId;
        Group = task.Group;
        Source = task.Source;
        Destination = task.Destination;
        Guard = task.Guard;
        Enabled = task.Enabled;
        IsBroadRoot = task.IsBroadRoot;
        PathState = task.PathState;
        PathStateLabel = pathStateLabel;
        LastStatusLabel = lastStatusLabel;
        LastTone = lastTone;
        LastDetail = lastDetail;
        isSelected = task.Enabled && selected;
    }

    public string TaskId { get; }
    public string Group { get; }
    public string Source { get; }
    public string Destination { get; }
    public string Guard { get; }
    public bool Enabled { get; }
    public bool IsBroadRoot { get; }
    public string PathState { get; }
    public string PathStateLabel { get; }
    public string LastStatusLabel { get; }
    public StatusTone LastTone { get; }
    public bool HasOutcome => LastStatusLabel.Length > 0;
    // The reason for the last outcome, shown only when the engine gave it as translatable parts. Empty otherwise.
    public string LastDetail { get; }
    public bool HasDetail => LastDetail.Length > 0;

    public bool IsSelected { get => isSelected; set => SetProperty(ref isSelected, value); }
}

// Tasks that share a Group name. The page shows each group as one section.
public sealed class MigrationGroup(string name, IReadOnlyList<MigrationTaskRow> tasks)
{
    public string Name { get; } = name;
    public IReadOnlyList<MigrationTaskRow> Tasks { get; } = tasks;
    public int Count => Tasks.Count;
}

// An unfinished migration record that the recovery operation can check.
public sealed record RecoveryRow(string TaskId, string Group, string JournalPath, string State);

// The Migrate page. It lists the enabled and disabled tasks by group, runs preview and migration, and offers recovery
// for unfinished records. Every operation goes through OperationRunner, so only one runs at a time.
public sealed class MigrateViewModel : PageViewModel
{
    private readonly Localizer localizer;
    private readonly StatusPresenter presenter;
    private readonly MigrationCatalog catalog;
    private readonly OperationRequestFactory requests;
    private readonly IDialogService dialogs;
    private readonly Dictionary<string, MigrationTaskRow> rowsById = new(StringComparer.OrdinalIgnoreCase);
    private readonly Dictionary<string, Outcome> outcomes = new(StringComparer.OrdinalIgnoreCase);
    private OperationResult? lastResult;
    private bool broadRootAcknowledged;
    private string notice = string.Empty;
    private string resultSummary = string.Empty;
    private string recoveryText = string.Empty;

    public MigrateViewModel(Localizer localizer, StatusPresenter presenter, MigrationCatalog catalog, OperationRequestFactory requests,
        OperationRunner runner, IDialogService dialogs)
    {
        this.localizer = localizer;
        this.presenter = presenter;
        this.catalog = catalog;
        this.requests = requests;
        this.dialogs = dialogs;
        Runner = runner;

        RefreshCommand = new RelayCommand(Refresh, () => !Runner.IsRunning);
        SelectAllCommand = new RelayCommand(() => SetSelection(true), () => !Runner.IsRunning);
        SelectNoneCommand = new RelayCommand(() => SetSelection(false), () => !Runner.IsRunning);
        CancelCommand = new RelayCommand(() => Runner.Cancel(), () => Runner.CanCancel);
        ExplainCommand = new AsyncRelayCommand(ExplainAsync, () => !Runner.IsRunning, ShowFailure);
        PreviewCommand = new AsyncRelayCommand(PreviewAsync, () => !Runner.IsRunning, ShowFailure);
        MigrateCommand = new AsyncRelayCommand(MigrateAsync, () => !Runner.IsRunning, ShowFailure);
        RecoverCommand = new AsyncRelayCommand(RecoverAsync, () => !Runner.IsRunning && RecoveryItems.Count > 0, ShowFailure);

        runner.PropertyChanged += (_, e) =>
        {
            if (e.PropertyName is nameof(OperationRunner.IsRunning) or nameof(OperationRunner.CanCancel)) NotifyCommands();
        };
        localizer.CultureChanged += (_, _) => Refresh();
        Refresh();
    }

    public OperationRunner Runner { get; }
    public ObservableCollection<MigrationGroup> Groups { get; } = [];
    public ObservableCollection<RecoveryRow> RecoveryItems { get; } = [];
    public bool HasRecoveryWork => RecoveryItems.Count > 0;
    public string RecoveryText { get => recoveryText; private set => SetProperty(ref recoveryText, value); }

    public bool BroadRootAcknowledged { get => broadRootAcknowledged; set => SetProperty(ref broadRootAcknowledged, value); }
    public string Notice { get => notice; private set => SetProperty(ref notice, value); }
    public string ResultSummary { get => resultSummary; private set => SetProperty(ref resultSummary, value); }

    public RelayCommand RefreshCommand { get; }
    public RelayCommand SelectAllCommand { get; }
    public RelayCommand SelectNoneCommand { get; }
    public RelayCommand CancelCommand { get; }
    public AsyncRelayCommand ExplainCommand { get; }
    public AsyncRelayCommand PreviewCommand { get; }
    public AsyncRelayCommand MigrateCommand { get; }
    public AsyncRelayCommand RecoverCommand { get; }

    // Reloads the configuration and the recovery list. Selection is kept for tasks that still exist.
    public void Refresh()
    {
        var previouslySelected = rowsById.Values.Where(x => x.IsSelected).Select(x => x.TaskId).ToHashSet(StringComparer.OrdinalIgnoreCase);
        var firstLoad = rowsById.Count == 0;
        rowsById.Clear();
        Groups.Clear();
        RecoveryItems.Clear();

        var snapshot = catalog.Load();
        if (!snapshot.IsValid)
        {
            Notice = localizer.Format("Migrate.ConfigInvalid", ErrorText.Problems(localizer, snapshot.Problems));
        }
        else
        {
            foreach (var group in snapshot.Tasks.GroupBy(x => x.Group, StringComparer.Ordinal))
            {
                var rows = new List<MigrationTaskRow>();
                foreach (var task in group)
                {
                    var selected = previouslySelected.Contains(task.TaskId) || (firstLoad && task.Enabled);
                    var row = CreateRow(task, selected);
                    rows.Add(row);
                    rowsById[task.TaskId] = row;
                }
                Groups.Add(new MigrationGroup(group.Key, rows));
            }
            Notice = snapshot.Tasks.Count == 0 ? localizer["Migrate.NoTasks"] : string.Empty;
        }

        foreach (var item in snapshot.Recovery)
            RecoveryItems.Add(new RecoveryRow(item.TaskId, item.Group, item.JournalPath, LabelFor("JournalState", item.JournalState)));
        RecoveryText = localizer.Format("Migrate.RecoveryBody", RecoveryItems.Count);
        ResultSummary = lastResult is null ? localizer["Migrate.Result.None"] : presenter.Message(lastResult);
        OnPropertyChanged(nameof(HasRecoveryWork));
        NotifyCommands();
    }

    // Asked by the shell before the window closes. Closing during an operation could interrupt a cutover.
    public override bool ConfirmClose()
    {
        if (!Runner.IsRunning) return true;
        dialogs.Show(localizer[Runner.InCriticalSection ? "Operation.CloseDuringCutover" : "Operation.CloseWhileRunning"], DialogKind.Warning);
        return false;
    }

    // Read-only. The engine resolves the selected tasks and their warnings without changing any file.
    private async Task ExplainAsync()
    {
        var ids = SelectedIds();
        if (ids.Count == 0)
        {
            dialogs.Show(localizer["NoSelection"]);
            return;
        }
        await RunAsync(OperationKind.ExplainConfiguration, ids);
    }

    private async Task PreviewAsync()
    {
        var ids = SelectedIds();
        if (ids.Count == 0)
        {
            dialogs.Show(localizer["NoSelection"]);
            return;
        }
        await RunAsync(OperationKind.PreviewMigration, ids);
    }

    private async Task MigrateAsync()
    {
        var ids = SelectedIds();
        if (ids.Count == 0)
        {
            dialogs.Show(localizer["NoSelection"]);
            return;
        }
        if (!BroadRootsAcknowledged(ids)) return;

        var plan = string.Join(Environment.NewLine, rowsById.Values
            .Where(x => ids.Contains(x.TaskId, StringComparer.OrdinalIgnoreCase))
            .Select(x => $"{x.Source}  →  {x.Destination}"));
        if (!dialogs.Confirm(localizer["Migrate.ConfirmMigrate"] + Environment.NewLine + Environment.NewLine + plan, DialogKind.Warning)) return;
        await RunAsync(OperationKind.Migrate, ids);
    }

    private async Task RecoverAsync()
    {
        var ids = RecoveryItems.Select(x => x.TaskId).Distinct(StringComparer.OrdinalIgnoreCase).ToList();
        if (ids.Count == 0) return;
        var message = localizer["Migrate.RecoverConfirmNote"] + Environment.NewLine + Environment.NewLine
            + string.Join(Environment.NewLine, RecoveryItems.Select(x => x.JournalPath));
        if (!dialogs.Confirm(message, DialogKind.Warning)) return;
        await RunAsync(OperationKind.RecoverIncompleteMigration, ids);
    }

    private async Task RunAsync(OperationKind kind, IReadOnlyList<string> taskIds)
    {
        OperationRequest request;
        try
        {
            request = requests.Create(kind, taskIds, new OperationOptions(BroadRootAcknowledged));
        }
        catch (Exception ex) when (ex is InvalidDataException or InvalidOperationException or IOException or UnauthorizedAccessException)
        {
            Notice = ErrorText.For(localizer, ex);
            return;
        }

        var result = await Runner.RunAsync(request);
        lastResult = result;
        foreach (var item in result.Tasks)
            outcomes[item.TaskId] = new Outcome(item.Status, item.DetailParts, item.Detail);
        Refresh();
    }

    private bool BroadRootsAcknowledged(IReadOnlyList<string> taskIds)
    {
        var broad = rowsById.Values.Any(x => x.IsBroadRoot && taskIds.Contains(x.TaskId, StringComparer.OrdinalIgnoreCase));
        if (!broad || BroadRootAcknowledged) return true;
        dialogs.Show(localizer["Migrate.BroadRootRequired"], DialogKind.Warning);
        return false;
    }

    private List<string> SelectedIds() =>
        rowsById.Values.Where(x => x.Enabled && x.IsSelected).Select(x => x.TaskId).ToList();

    private void SetSelection(bool selected)
    {
        foreach (var row in rowsById.Values.Where(x => x.Enabled)) row.IsSelected = selected;
    }

    private void ShowFailure(Exception ex) => Notice = ErrorText.For(localizer, ex);

    private string LabelFor(string prefix, string code) => localizer.DisplayCode(code, prefix);

    // Labels are made here, not when the operation finishes, so a language change relabels the rows.
    private MigrationTaskRow CreateRow(CatalogTask task, bool selected)
    {
        var pathState = LabelFor("PathState", task.PathState);
        if (!outcomes.TryGetValue(task.TaskId, out var outcome))
            return new MigrationTaskRow(task, pathState, string.Empty, StatusTone.Neutral, string.Empty, selected);
        var reason = outcome.DetailParts is { Count: > 0 } parts ? ResultDetail.For(localizer, parts, outcome.Detail) : string.Empty;
        return new MigrationTaskRow(task, pathState, presenter.Label(outcome.Status), presenter.Tone(outcome.Status), reason, selected);
    }

    private void NotifyCommands()
    {
        RefreshCommand.NotifyCanExecuteChanged();
        SelectAllCommand.NotifyCanExecuteChanged();
        SelectNoneCommand.NotifyCanExecuteChanged();
        CancelCommand.NotifyCanExecuteChanged();
        ExplainCommand.NotifyCanExecuteChanged();
        PreviewCommand.NotifyCanExecuteChanged();
        MigrateCommand.NotifyCanExecuteChanged();
        RecoverCommand.NotifyCanExecuteChanged();
    }

    // The status code and the English text are kept. The labels are made from them at each refresh.
    private sealed record Outcome(string Status, IReadOnlyList<LocalizedText>? DetailParts, string Detail);
}
