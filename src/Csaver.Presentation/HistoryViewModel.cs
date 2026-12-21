using System.Collections.ObjectModel;
using System.Globalization;
using Csaver.Application;
using Csaver.Core;

namespace Csaver.Presentation;

public enum HistoryFilter { All, CanRollBack }

// One entry in the filter box. The label is translated.
public sealed record HistoryFilterChoice(HistoryFilter Filter, string Label);

// One result of a preview or a rollback. The paths are the ones the engine reports.
public sealed record HistoryResultRow(string HistoryId, string StatusLabel, StatusTone Tone, string Source, string Destination, string Detail);

// One saved operation record. Only the read-only rollback check sets the eligibility fields. A record that the check did
// not report is never offered for rollback, and a blocked record cannot be selected.
public sealed class HistoryRow : ObservableObject
{
    private bool isSelected;
    private bool isChecked;
    private bool canRollBack;
    private string eligibility = string.Empty;
    private string blockedReason = string.Empty;

    public HistoryRow(HistoryRecord record, string statusLabel, StatusTone tone, string startedText)
    {
        Record = record;
        StatusLabel = statusLabel;
        Tone = tone;
        StartedText = startedText;
    }

    public HistoryRecord Record { get; }
    public string HistoryId => Record.HistoryId;
    public string Group => Record.Group;
    public string Source => Record.Source;
    public string Destination => Record.Destination;
    public string StatusLabel { get; }
    public StatusTone Tone { get; }
    public string StartedText { get; }

    // The check reported this record, either as a candidate or as blocked. The "Can roll back" filter shows these records.
    public bool Checked { get => isChecked; private set => SetProperty(ref isChecked, value); }
    public bool CanRollBack { get => canRollBack; private set => SetProperty(ref canRollBack, value); }
    public string Eligibility { get => eligibility; private set => SetProperty(ref eligibility, value); }
    public string BlockedReason { get => blockedReason; private set => SetProperty(ref blockedReason, value); }

    public bool IsSelected { get => isSelected; set => SetProperty(ref isSelected, value && CanRollBack); }

    internal void ApplyCheck(bool candidate, string eligibilityText, string reason)
    {
        Checked = true;
        CanRollBack = candidate;
        Eligibility = eligibilityText;
        BlockedReason = candidate ? string.Empty : reason;
        if (!candidate) IsSelected = false;
    }

    internal void ClearCheck()
    {
        Checked = false;
        CanRollBack = false;
        Eligibility = string.Empty;
        BlockedReason = string.Empty;
        IsSelected = false;
    }
}

// The History page. It lists the saved operation records. The "Can roll back" filter runs the read-only rollback check
// and shows which records can be rolled back and why the others are blocked. Preview and rollback act only on selected
// candidates, and each request names those history records.
public sealed class HistoryViewModel : PageViewModel
{
    private readonly Localizer localizer;
    private readonly StatusPresenter presenter;
    private readonly HistoryService history;
    private readonly OperationRequestFactory requests;
    private readonly IDialogService dialogs;
    private readonly bool importExisting;
    private readonly List<HistoryRow> rows = [];
    private HistoryFilter filter = HistoryFilter.All;
    private HistoryRow? selected;
    private OperationResult? lastCheck;
    private bool broadRootAcknowledged;
    private string notice = string.Empty;
    private string resultSummary = string.Empty;
    private string detailText = string.Empty;

    // importExisting brings in records from earlier installs on the drives. Tests turn it off so they see only their own records.
    public HistoryViewModel(Localizer localizer, StatusPresenter presenter, HistoryService history, OperationRequestFactory requests,
        OperationRunner runner, IDialogService dialogs, bool importExisting = true)
    {
        this.localizer = localizer;
        this.presenter = presenter;
        this.history = history;
        this.requests = requests;
        this.dialogs = dialogs;
        this.importExisting = importExisting;
        Runner = runner;

        RefreshCommand = new AsyncRelayCommand(RefreshAsync, () => !Runner.IsRunning, ShowFailure);
        SelectEligibleCommand = new RelayCommand(() => SetEligibleSelection(true), () => !Runner.IsRunning);
        SelectNoneCommand = new RelayCommand(() => SetEligibleSelection(false), () => !Runner.IsRunning);
        CancelCommand = new RelayCommand(() => Runner.Cancel(), () => Runner.CanCancel);
        PreviewCommand = new AsyncRelayCommand(PreviewAsync, () => !Runner.IsRunning, ShowFailure);
        RollbackCommand = new AsyncRelayCommand(RollbackAsync, () => !Runner.IsRunning, ShowFailure);

        runner.PropertyChanged += (_, e) =>
        {
            if (e.PropertyName is nameof(OperationRunner.IsRunning) or nameof(OperationRunner.CanCancel)) NotifyCommands();
        };
        localizer.CultureChanged += (_, _) =>
        {
            RebuildFilters();
            LoadRecords();
        };
        RebuildFilters();
        LoadRecords();
    }

    public OperationRunner Runner { get; }
    public ObservableCollection<HistoryFilterChoice> Filters { get; } = [];
    public ObservableCollection<HistoryRow> Visible { get; } = [];
    public ObservableCollection<HistoryResultRow> Results { get; } = [];

    public HistoryFilter Filter
    {
        get => filter;
        set
        {
            if (SetProperty(ref filter, value)) _ = ApplyFilterAsync();
        }
    }

    public HistoryRow? Selected
    {
        get => selected;
        set
        {
            if (!SetProperty(ref selected, value)) return;
            DetailText = BuildDetail(value);
        }
    }

    public string DetailText { get => detailText; private set => SetProperty(ref detailText, value); }
    public bool BroadRootAcknowledged { get => broadRootAcknowledged; set => SetProperty(ref broadRootAcknowledged, value); }
    public string Notice { get => notice; private set => SetProperty(ref notice, value); }
    public string ResultSummary { get => resultSummary; private set => SetProperty(ref resultSummary, value); }

    public AsyncRelayCommand RefreshCommand { get; }
    public RelayCommand SelectEligibleCommand { get; }
    public RelayCommand SelectNoneCommand { get; }
    public RelayCommand CancelCommand { get; }
    public AsyncRelayCommand PreviewCommand { get; }
    public AsyncRelayCommand RollbackCommand { get; }

    // Writes every saved record to CSV. The file format and the formula escaping belong to HistoryService.
    public void ExportCsv(string path)
    {
        try
        {
            history.ExportCsv(path, rows.Select(x => x.Record));
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            Notice = ErrorText.For(localizer, ex);
        }
    }

    // Asked by the shell before the window closes. Closing during an operation could interrupt a rollback.
    public override bool ConfirmClose()
    {
        if (!Runner.IsRunning) return true;
        dialogs.Show(localizer[Runner.InCriticalSection ? "Operation.CloseDuringCutover" : "Operation.CloseWhileRunning"], DialogKind.Warning);
        return false;
    }

    // Reloads the records from disk. A check made before the reload is stale, so the check runs again when its filter is on.
    private async Task RefreshAsync()
    {
        lastCheck = null;
        LoadRecords();
        if (filter == HistoryFilter.CanRollBack) await CheckAsync();
        NotifyCommands();
    }

    private async Task ApplyFilterAsync()
    {
        RebuildVisible();
        if (filter == HistoryFilter.CanRollBack) await CheckAsync();
        NotifyCommands();
    }

    // The read-only check. It changes no file and no record. It only reports which records can be rolled back and why not.
    private async Task CheckAsync()
    {
        OperationResult result;
        try
        {
            result = await Runner.RunAsync(requests.CreateForHistory(OperationKind.ListRollback, [], new OperationOptions()));
        }
        catch (Exception ex) when (ex is InvalidOperationException or IOException or UnauthorizedAccessException or InvalidDataException)
        {
            Notice = ErrorText.For(localizer, ex);
            return;
        }

        lastCheck = result;
        ApplyCheck(result);
        ResultSummary = presenter.Message(result);
    }

    private void ApplyCheck(OperationResult result)
    {
        var byId = new Dictionary<string, OperationTaskResult>(StringComparer.OrdinalIgnoreCase);
        foreach (var item in result.Tasks) byId.TryAdd(item.TaskId, item);
        foreach (var row in rows)
        {
            if (!byId.TryGetValue(row.HistoryId, out var item))
            {
                row.ClearCheck();
                continue;
            }
            var candidate = item.Status == "ROLLBACK_CANDIDATE";
            row.ApplyCheck(candidate, localizer[candidate ? "History.Eligible" : "History.Blocked"], ResultDetail.For(localizer, item.DetailParts, item.Detail));
        }
        RebuildVisible();
        NotifyCommands();
    }

    private async Task PreviewAsync()
    {
        var ids = SelectedIds();
        if (ids.Count == 0)
        {
            dialogs.Show(localizer["NoSelection"]);
            return;
        }
        await ExecuteAsync(OperationKind.PreviewRollback, ids);
    }

    // A rollback moves data back to its source, so it asks first and lists each record's source and destination.
    private async Task RollbackAsync()
    {
        var ids = SelectedIds();
        if (ids.Count == 0)
        {
            dialogs.Show(localizer["NoSelection"]);
            return;
        }
        var chosen = rows.Where(x => ids.Contains(x.HistoryId, StringComparer.OrdinalIgnoreCase)).ToList();
        if (!BroadRootAcknowledged && chosen.Any(x => TaskResolver.IsBroadRoot(x.Source)))
        {
            dialogs.Show(localizer["BroadAck"], DialogKind.Warning);
            return;
        }

        var plan = string.Join(Environment.NewLine, chosen.Select(x => $"{x.Source}  →  {x.Destination}"));
        if (!dialogs.Confirm(localizer["History.ConfirmRollback"] + Environment.NewLine + Environment.NewLine + plan, DialogKind.Warning)) return;
        await ExecuteAsync(OperationKind.Rollback, ids);
    }

    private async Task ExecuteAsync(OperationKind kind, IReadOnlyList<string> ids)
    {
        OperationRequest request;
        try
        {
            request = requests.CreateForHistory(kind, ids, new OperationOptions(BroadRootAcknowledged));
        }
        catch (Exception ex) when (ex is InvalidDataException or InvalidOperationException or IOException or UnauthorizedAccessException)
        {
            Notice = ErrorText.For(localizer, ex);
            return;
        }

        var result = await Runner.RunAsync(request);
        Results.Clear();
        foreach (var item in result.Tasks)
        {
            Results.Add(new HistoryResultRow(item.TaskId, presenter.Label(item.Status), presenter.Tone(item.Status),
                item.Source, item.Destination, ResultDetail.For(localizer, item.DetailParts, item.Detail)));
        }
        ResultSummary = presenter.Message(result);

        // A rollback changes the record and moves data to Quarantine, so the records and the check are read again.
        lastCheck = null;
        LoadRecords();
        if (filter == HistoryFilter.CanRollBack) await CheckAsync();
        NotifyCommands();
    }

    private void LoadRecords()
    {
        rows.Clear();
        foreach (var record in history.Load(importExisting).OrderByDescending(x => x.StartedUtc))
        {
            rows.Add(new HistoryRow(record, presenter.Label(record.Status), presenter.Tone(record.Status), FormatTime(record.StartedUtc)));
        }
        if (lastCheck is not null) ApplyCheck(lastCheck);
        RebuildVisible();
    }

    private void RebuildFilters()
    {
        Filters.Clear();
        Filters.Add(new HistoryFilterChoice(HistoryFilter.All, localizer["History.Filter.All"]));
        Filters.Add(new HistoryFilterChoice(HistoryFilter.CanRollBack, localizer["History.Filter.CanRollBack"]));
    }

    // The All filter lists every record. The Can roll back filter lists only the records the check reported.
    private void RebuildVisible()
    {
        Visible.Clear();
        foreach (var row in rows.Where(x => filter == HistoryFilter.All || x.Checked)) Visible.Add(row);
        if (selected is not null && !Visible.Contains(selected)) Selected = null;
        else DetailText = BuildDetail(selected);
    }

    private void SetEligibleSelection(bool value)
    {
        foreach (var row in Visible.Where(x => x.CanRollBack)) row.IsSelected = value;
    }

    private List<string> SelectedIds() => rows.Where(x => x.IsSelected && x.CanRollBack).Select(x => x.HistoryId).ToList();

    private string BuildDetail(HistoryRow? row)
    {
        if (row is null) return localizer["History.Detail.None"];

        var record = row.Record;
        var lines = new List<string>
        {
            $"{localizer["History.Detail.Operation"]}: {record.OperationId}",
            $"{localizer["History.Detail.Kind"]}: {localizer.DisplayCode(record.Kind.ToString(), "Kind")}",
            $"{localizer["History.Detail.Status"]}: {row.StatusLabel}",
            $"{localizer["History.Detail.Started"]}: {row.StartedText}",
            $"{localizer["History.Detail.Files"]}: {record.FileCount?.ToString(CultureInfo.InvariantCulture) ?? string.Empty}",
            $"{localizer["History.Detail.Journal"]}: {record.JournalPath}",
            $"{localizer["History.Detail.Quarantine"]}: {record.QuarantinePath}",
            $"{localizer["History.Detail.Message"]}: {ResultDetail.For(localizer, record.DetailParts, record.Detail)}"
        };
        if (row.Checked)
        {
            lines.Add($"{localizer["History.Detail.Eligibility"]}: {row.Eligibility}");
            if (row.BlockedReason.Length > 0) lines.Add($"{localizer["History.Detail.Reason"]}: {row.BlockedReason}");
        }
        return string.Join(Environment.NewLine, lines);
    }

    private static string FormatTime(DateTimeOffset utc) => utc.ToLocalTime().ToString("yyyy-MM-dd HH:mm:ss", CultureInfo.InvariantCulture);

    private void ShowFailure(Exception ex) => Notice = ErrorText.For(localizer, ex);

    private void NotifyCommands()
    {
        RefreshCommand.NotifyCanExecuteChanged();
        SelectEligibleCommand.NotifyCanExecuteChanged();
        SelectNoneCommand.NotifyCanExecuteChanged();
        CancelCommand.NotifyCanExecuteChanged();
        PreviewCommand.NotifyCanExecuteChanged();
        RollbackCommand.NotifyCanExecuteChanged();
    }
}
