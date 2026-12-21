using System.Collections.ObjectModel;
using Csaver.Application;
using Csaver.Core;

namespace Csaver.Presentation;

// One configured task on the Repair page. A task whose source is a wrong Junction or a plain folder needs repair, and
// the page highlights it.
public sealed class RepairTaskRow : ObservableObject
{
    private bool isSelected;

    public RepairTaskRow(CatalogTask task, string pathStateLabel, bool selected)
    {
        TaskId = task.TaskId;
        Group = task.Group;
        Source = task.Source;
        Destination = task.Destination;
        Enabled = task.Enabled;
        IsBroadRoot = task.IsBroadRoot;
        PathState = task.PathState;
        PathStateLabel = pathStateLabel;
        isSelected = task.Enabled && selected;
    }

    public string TaskId { get; }
    public string Group { get; }
    public string Source { get; }
    public string Destination { get; }
    public bool Enabled { get; }
    public bool IsBroadRoot { get; }
    public string PathState { get; }
    public string PathStateLabel { get; }

    // WrongJunction: the Junction points somewhere else. Directory: the data is still in a plain folder.
    public bool NeedsRepair => PathState is "WrongJunction" or "Directory";

    public bool IsSelected { get => isSelected; set => SetProperty(ref isSelected, value); }
}

// One entry in the conflict policy box. The label is translated.
public sealed record PolicyChoice(RepairPolicy Policy, string Label);

// One task from the last preview or repair. The conflict text is translated, and the paths are as the engine reports them.
public sealed record RepairResultRow(string TaskId, string StatusLabel, StatusTone Tone, string ConflictText,
    string Source, string Destination, string ArchivePath, string BackupPath, string Detail)
{
    public bool HasArchive => ArchivePath.Length > 0;
    public bool HasBackup => BackupPath.Length > 0;
}

// The Repair page. It lists the configured tasks, highlights the ones that need repair, and runs a preview or a repair
// with the chosen conflict policy. Both go through OperationRunner, so a repair never overlaps a migration.
public sealed class RepairViewModel : PageViewModel
{
    private readonly Localizer localizer;
    private readonly StatusPresenter presenter;
    private readonly MigrationCatalog catalog;
    private readonly OperationRequestFactory requests;
    private readonly IDialogService dialogs;
    private readonly Dictionary<string, RepairTaskRow> rowsById = new(StringComparer.OrdinalIgnoreCase);
    private OperationResult? lastResult;
    private RepairPolicy policy = RepairPolicy.DestWins;
    private bool abortOnConflict;
    private bool broadRootAcknowledged;
    private string notice = string.Empty;
    private string resultSummary = string.Empty;

    public RepairViewModel(Localizer localizer, StatusPresenter presenter, MigrationCatalog catalog, OperationRequestFactory requests,
        OperationRunner runner, IDialogService dialogs)
    {
        this.localizer = localizer;
        this.presenter = presenter;
        this.catalog = catalog;
        this.requests = requests;
        this.dialogs = dialogs;
        Runner = runner;

        RefreshCommand = new RelayCommand(Refresh, () => !Runner.IsRunning);
        SelectRepairableCommand = new RelayCommand(() => SetSelection(x => x.NeedsRepair), () => !Runner.IsRunning);
        SelectNoneCommand = new RelayCommand(() => SetSelection(_ => false), () => !Runner.IsRunning);
        CancelCommand = new RelayCommand(() => Runner.Cancel(), () => Runner.CanCancel);
        PreviewCommand = new AsyncRelayCommand(PreviewAsync, () => !Runner.IsRunning, ShowFailure);
        RunCommand = new AsyncRelayCommand(RunAsync, () => !Runner.IsRunning, ShowFailure);

        runner.PropertyChanged += (_, e) =>
        {
            if (e.PropertyName is nameof(OperationRunner.IsRunning) or nameof(OperationRunner.CanCancel)) NotifyCommands();
        };
        localizer.CultureChanged += (_, _) =>
        {
            RebuildPolicies();
            Refresh();
        };
        RebuildPolicies();
        Refresh();
    }

    public OperationRunner Runner { get; }
    public ObservableCollection<RepairTaskRow> Tasks { get; } = [];
    public ObservableCollection<PolicyChoice> Policies { get; } = [];
    public ObservableCollection<RepairResultRow> Results { get; } = [];

    public RepairPolicy Policy { get => policy; set => SetProperty(ref policy, value); }
    public bool AbortOnConflict { get => abortOnConflict; set => SetProperty(ref abortOnConflict, value); }
    public bool BroadRootAcknowledged { get => broadRootAcknowledged; set => SetProperty(ref broadRootAcknowledged, value); }
    public string Notice { get => notice; private set => SetProperty(ref notice, value); }
    public string ResultSummary { get => resultSummary; private set => SetProperty(ref resultSummary, value); }

    public RelayCommand RefreshCommand { get; }
    public RelayCommand SelectRepairableCommand { get; }
    public RelayCommand SelectNoneCommand { get; }
    public RelayCommand CancelCommand { get; }
    public AsyncRelayCommand PreviewCommand { get; }
    public AsyncRelayCommand RunCommand { get; }

    // Reloads the configuration and the task states. Selection is kept for tasks that still exist. On the first load the
    // enabled tasks start selected, as they do on the Migrate page.
    public void Refresh()
    {
        var firstLoad = rowsById.Count == 0;
        var previouslySelected = rowsById.Values.Where(x => x.IsSelected).Select(x => x.TaskId).ToHashSet(StringComparer.OrdinalIgnoreCase);
        rowsById.Clear();
        Tasks.Clear();

        var snapshot = catalog.Load();
        if (!snapshot.IsValid)
        {
            Notice = localizer.Format("Repair.ConfigInvalid", ErrorText.Problems(localizer, snapshot.Problems));
        }
        else
        {
            foreach (var task in snapshot.Tasks)
            {
                var selected = previouslySelected.Contains(task.TaskId) || (firstLoad && task.Enabled);
                var row = new RepairTaskRow(task, LabelFor("PathState", task.PathState), selected);
                rowsById[task.TaskId] = row;
                Tasks.Add(row);
            }
            Notice = snapshot.Tasks.Count == 0 ? localizer["Repair.NoTasks"] : string.Empty;
        }

        RebuildResults();
        NotifyCommands();
    }

    // Asked by the shell before the window closes. Closing during an operation could interrupt a cutover.
    public override bool ConfirmClose()
    {
        if (!Runner.IsRunning) return true;
        dialogs.Show(localizer[Runner.InCriticalSection ? "Operation.CloseDuringCutover" : "Operation.CloseWhileRunning"], DialogKind.Warning);
        return false;
    }

    // A preview changes nothing, so it runs without a confirmation.
    private async Task PreviewAsync()
    {
        var ids = SelectedIds();
        if (ids.Count == 0)
        {
            dialogs.Show(localizer["NoSelection"]);
            return;
        }
        await ExecuteAsync(OperationKind.PreviewRepair, ids);
    }

    // A repair merges folders and replaces Junctions, so it asks first and lists the source and destination of each task.
    private async Task RunAsync()
    {
        var ids = SelectedIds();
        if (ids.Count == 0)
        {
            dialogs.Show(localizer["NoSelection"]);
            return;
        }
        if (!BroadRootsAcknowledged(ids)) return;

        var plan = string.Join(Environment.NewLine, Tasks
            .Where(x => ids.Contains(x.TaskId, StringComparer.OrdinalIgnoreCase))
            .Select(x => $"{x.Source}  →  {x.Destination}"));
        if (!dialogs.Confirm(localizer["Repair.ConfirmRun"] + Environment.NewLine + Environment.NewLine + plan, DialogKind.Warning)) return;
        await ExecuteAsync(OperationKind.Repair, ids);
    }

    private async Task ExecuteAsync(OperationKind kind, IReadOnlyList<string> taskIds)
    {
        OperationRequest request;
        try
        {
            request = requests.Create(kind, taskIds, new OperationOptions(BroadRootAcknowledged, Policy, AbortOnConflict));
        }
        catch (Exception ex) when (ex is InvalidDataException or InvalidOperationException or IOException or UnauthorizedAccessException)
        {
            Notice = ErrorText.For(localizer, ex);
            return;
        }

        lastResult = await Runner.RunAsync(request);
        Refresh();
    }

    private bool BroadRootsAcknowledged(IReadOnlyList<string> taskIds)
    {
        var broad = Tasks.Any(x => x.IsBroadRoot && taskIds.Contains(x.TaskId, StringComparer.OrdinalIgnoreCase));
        if (!broad || BroadRootAcknowledged) return true;
        dialogs.Show(localizer["Repair.BroadRootRequired"], DialogKind.Warning);
        return false;
    }

    private void RebuildPolicies()
    {
        Policies.Clear();
        foreach (var value in Enum.GetValues<RepairPolicy>())
            Policies.Add(new PolicyChoice(value, localizer.DisplayCode(value.ToString(), "RepairPolicy")));
    }

    // Rebuilt from the stored result, so the text follows the language that is current now.
    private void RebuildResults()
    {
        Results.Clear();
        if (lastResult is null)
        {
            ResultSummary = localizer["Repair.Result.None"];
            return;
        }

        ResultSummary = presenter.Message(lastResult);
        foreach (var item in lastResult.Tasks)
        {
            Results.Add(new RepairResultRow(item.TaskId, presenter.Label(item.Status), presenter.Tone(item.Status),
                localizer.Format("Repair.Conflicts", item.ConflictCount), item.Source, item.Destination,
                item.ArchivePath, item.BackupPath, ResultDetail.For(localizer, item.DetailParts, item.Detail)));
        }
    }

    private List<string> SelectedIds() => Tasks.Where(x => x.Enabled && x.IsSelected).Select(x => x.TaskId).ToList();

    private void SetSelection(Func<RepairTaskRow, bool> selected)
    {
        foreach (var row in Tasks.Where(x => x.Enabled)) row.IsSelected = selected(row);
    }

    private void ShowFailure(Exception ex) => Notice = ErrorText.For(localizer, ex);

    private string LabelFor(string prefix, string code) => localizer.DisplayCode(code, prefix);

    private void NotifyCommands()
    {
        RefreshCommand.NotifyCanExecuteChanged();
        SelectRepairableCommand.NotifyCanExecuteChanged();
        SelectNoneCommand.NotifyCanExecuteChanged();
        CancelCommand.NotifyCanExecuteChanged();
        PreviewCommand.NotifyCanExecuteChanged();
        RunCommand.NotifyCanExecuteChanged();
    }
}
