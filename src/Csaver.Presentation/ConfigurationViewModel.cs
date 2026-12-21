using System.Collections.ObjectModel;
using System.ComponentModel;
using Csaver.Application;
using Csaver.Core;

namespace Csaver.Presentation;

// One task in the configuration editor. The source folder and the destination are the basic fields. The rest is in the
// Advanced section. Problem holds the first validation message for the task, or null when the task is valid.
public sealed class TaskEditorViewModel : ObservableObject
{
    private readonly Localizer localizer;
    private readonly string? dest;
    private string? originalRoot;
    private string? originalRel;
    private string? originalSource;
    private string taskId;
    private string group;
    private string guard;
    private bool disabled;
    private string? root;
    private string? rel;
    private string? source;
    private List<string> trustedReparsePoints;
    private string? problem;

    public TaskEditorViewModel(Localizer localizer, MigrationTaskDefinition definition, bool isMigrated)
    {
        this.localizer = localizer;
        taskId = definition.TaskId ?? string.Empty;
        group = definition.Group;
        guard = definition.Guard ?? string.Empty;
        disabled = definition.Disabled;
        root = definition.Root;
        rel = definition.Rel;
        source = definition.Source;
        dest = definition.Dest;
        trustedReparsePoints = [.. definition.TrustedReparsePoints];
        IsMigrated = isMigrated;
        AcceptSaved();
        localizer.CultureChanged += (_, _) => OnPropertyChanged(nameof(DestinationText));
    }

    public string TaskId { get => taskId; set => SetProperty(ref taskId, value); }
    public string Group { get => group; set => SetProperty(ref group, value); }
    public string Guard { get => guard; set => SetProperty(ref guard, value); }
    public bool Disabled { get => disabled; set => SetProperty(ref disabled, value); }

    // True when a healthy Junction links the source to the destination right now.
    public bool IsMigrated { get; private set; }

    public string? Problem
    {
        get => problem;
        internal set
        {
            if (SetProperty(ref problem, value)) OnPropertyChanged(nameof(HasProblem));
        }
    }

    public bool HasProblem => problem is not null;

    // The location as the file stores it: a known root and a relative path, or the absolute source.
    public string LocationText => string.IsNullOrWhiteSpace(source)
        ? string.Join('\\', new[] { root, rel }.Where(x => !string.IsNullOrWhiteSpace(x)))
        : source;

    public string DestinationText => dest ?? localizer["Config.Destination.Automatic"];

    // The raw source text. It may hold a wildcard in its last part. Setting it replaces the root and relative path.
    public string SourcePattern
    {
        get => source ?? string.Empty;
        set
        {
            var trimmed = value.Trim();
            if (string.Equals(trimmed, source ?? string.Empty, StringComparison.Ordinal)) return;
            source = trimmed.Length == 0 ? null : trimmed;
            if (source is not null)
            {
                root = null;
                rel = null;
            }
            OnPropertyChanged(nameof(SourcePattern));
            OnPropertyChanged(nameof(LocationText));
        }
    }

    // One relative path per line. The text is read back when its box loses focus, so typing is not interrupted.
    public string TrustedText
    {
        get => string.Join(Environment.NewLine, trustedReparsePoints);
        set
        {
            trustedReparsePoints = value.Split(['\r', '\n'], StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries).ToList();
            OnPropertyChanged(nameof(TrustedText));
        }
    }

    public bool TrustedEntriesValid => trustedReparsePoints.All(x => ReparsePointPaths.TryNormalizeDeclaration(x, out _));

    // True when the location differs from the one last saved. Migrated tasks use it to decide whether to warn.
    public bool LocationChanged =>
        !string.Equals(root, originalRoot, StringComparison.Ordinal) ||
        !string.Equals(rel, originalRel, StringComparison.Ordinal) ||
        !string.Equals(source, originalSource, StringComparison.Ordinal);

    public void ApplyLocation(TaskLocation location)
    {
        root = location.Root;
        rel = location.Rel;
        source = location.Source;
        OnPropertyChanged(nameof(LocationText));
        OnPropertyChanged(nameof(SourcePattern));
    }

    // Where the folder dialog should start: the absolute source, or the root folder joined with the relative path.
    public string? InitialFolder(IReadOnlyDictionary<string, string> roots)
    {
        if (!string.IsNullOrWhiteSpace(source)) return source;
        return root is not null && rel is not null && roots.TryGetValue(root, out var basePath) ? Path.Combine(basePath, rel) : null;
    }

    // Called after a successful save. The saved location becomes the one that later edits are compared with.
    public void AcceptSaved()
    {
        originalRoot = root;
        originalRel = rel;
        originalSource = source;
    }

    // Takes over the saved location and migrated state of the editor this one replaces, so Save still compares
    // against what the file held. Without this, a change made in the JSON view would look like a change to a new task.
    internal void InheritSavedState(TaskEditorViewModel earlier)
    {
        originalRoot = earlier.originalRoot;
        originalRel = earlier.originalRel;
        originalSource = earlier.originalSource;
        IsMigrated = earlier.IsMigrated;
    }

    public MigrationTaskDefinition ToDefinition() => new()
    {
        TaskId = TaskId.Trim(),
        Group = Group.Trim(),
        Root = string.IsNullOrWhiteSpace(source) ? root : null,
        Rel = string.IsNullOrWhiteSpace(source) ? rel : null,
        Source = string.IsNullOrWhiteSpace(source) ? null : source,
        Dest = dest,
        Guard = string.IsNullOrWhiteSpace(Guard) ? null : Guard.Trim(),
        Disabled = Disabled,
        TrustedReparsePoints = [.. trustedReparsePoints]
    };
}

// The configuration editor. Edits stay in memory until Save. Save first checks the problems the editor can see, then
// runs the full validation in ConfigurationService. Leaving the page or closing the window with unsaved edits asks first.
public sealed class ConfigurationViewModel : PageViewModel
{
    private static readonly HashSet<string> EditableProperties = new(StringComparer.Ordinal)
    {
        nameof(TaskEditorViewModel.TaskId),
        nameof(TaskEditorViewModel.Group),
        nameof(TaskEditorViewModel.Guard),
        nameof(TaskEditorViewModel.Disabled),
        nameof(TaskEditorViewModel.SourcePattern),
        nameof(TaskEditorViewModel.TrustedText),
        nameof(TaskEditorViewModel.LocationText)
    };

    private readonly Localizer localizer;
    private readonly ConfigurationService configurations;
    private readonly string configurationPath;
    private readonly IReadOnlyDictionary<string, string> roots;
    private readonly IFolderPicker folders;
    private readonly IDialogService dialogs;
    private readonly Func<MigrationTaskDefinition, string?, bool> isMigrated;
    private string destinationRoot = string.Empty;
    private string savedDestinationRoot = string.Empty;
    private TaskEditorViewModel? selected;
    private string status = string.Empty;
    private bool isDirty;
    private bool loading;
    private bool jsonView;
    private string jsonText = string.Empty;
    private string jsonBaseline = string.Empty;
    private string fileText = string.Empty;
    private bool fileLoadFailed;

    public ConfigurationViewModel(Localizer localizer, ConfigurationService configurations, string configurationPath,
        IReadOnlyDictionary<string, string> roots, IFolderPicker folders, IDialogService dialogs,
        Func<MigrationTaskDefinition, string?, bool> isMigrated, IProcessCatalog processes)
    {
        this.localizer = localizer;
        this.configurations = configurations;
        this.configurationPath = configurationPath;
        this.roots = roots;
        this.folders = folders;
        this.dialogs = dialogs;
        this.isMigrated = isMigrated;
        GuardPicker = new GuardPickerViewModel(localizer, processes);

        AddFolderCommand = new RelayCommand(AddFolder);
        RemoveTaskCommand = new RelayCommand(RemoveSelected, () => HasSelection);
        ChooseSourceCommand = new RelayCommand(ChooseSource, () => HasSelection);
        ChooseDestinationCommand = new RelayCommand(ChooseDestination);
        OpenGuardPickerCommand = new RelayCommand(GuardPicker.Open, () => HasSelection);
        CloseGuardPickerCommand = new RelayCommand(GuardPicker.Close);
        ApplyGuardCommand = new RelayCommand(ApplyGuard, () => HasSelection);
        SaveCommand = new RelayCommand(Save, () => IsDirty && !HasUnappliedJson);
        RevertCommand = new RelayCommand(Reload, () => IsDirty || HasUnappliedJson);
        ShowFormCommand = new RelayCommand(ShowForm, () => IsJsonView);
        ShowJsonCommand = new RelayCommand(ShowJson, () => IsFormView);
        ApplyJsonCommand = new RelayCommand(ApplyJson, () => IsJsonView);
        Reload();
    }

    public ObservableCollection<TaskEditorViewModel> Tasks { get; } = [];

    public TaskEditorViewModel? Selected
    {
        get => selected;
        set
        {
            if (!SetProperty(ref selected, value)) return;
            OnPropertyChanged(nameof(HasSelection));
            NotifySelectionCommands();
        }
    }

    public bool HasSelection => Selected is not null;

    public string DestinationRoot
    {
        get => destinationRoot;
        set
        {
            if (SetProperty(ref destinationRoot, value) && !loading) IsDirty = true;
        }
    }

    public string Status { get => status; private set => SetProperty(ref status, value); }

    public bool IsDirty
    {
        get => isDirty;
        private set
        {
            if (!SetProperty(ref isDirty, value)) return;
            NotifyEditState();
        }
    }

    // The form and the JSON view edit the same configuration. Only one of them is shown at a time.
    public bool IsFormView => !jsonView;
    public bool IsJsonView => jsonView;

    // The configuration as JSON text. Editing the text changes nothing until Apply loads it into the form.
    public string JsonText
    {
        get => jsonText;
        set
        {
            if (SetProperty(ref jsonText, value)) NotifyEditState();
        }
    }

    // True when the JSON view holds text that Apply has not loaded yet.
    public bool HasUnappliedJson => IsJsonView && !string.Equals(jsonText, jsonBaseline, StringComparison.Ordinal);

    public GuardPickerViewModel GuardPicker { get; }

    public RelayCommand AddFolderCommand { get; }
    public RelayCommand RemoveTaskCommand { get; }
    public RelayCommand ChooseSourceCommand { get; }
    public RelayCommand ChooseDestinationCommand { get; }
    public RelayCommand OpenGuardPickerCommand { get; }
    public RelayCommand CloseGuardPickerCommand { get; }
    public RelayCommand ApplyGuardCommand { get; }
    public RelayCommand SaveCommand { get; }
    public RelayCommand RevertCommand { get; }
    public RelayCommand ShowFormCommand { get; }
    public RelayCommand ShowJsonCommand { get; }
    public RelayCommand ApplyJsonCommand { get; }

    // Reads the file again and drops unsaved edits, including JSON text that was not applied.
    public void Reload()
    {
        loading = true;
        try
        {
            ClearEditors();

            var loaded = configurations.LoadFile(configurationPath);
            fileText = loaded.RawJson;
            fileLoadFailed = !loaded.IsValid || loaded.Configuration is null;
            if (!loaded.IsValid || loaded.Configuration is null)
            {
                DestinationRoot = string.Empty;
                savedDestinationRoot = string.Empty;
                Selected = null;
                Status = string.Join(" | ", loaded.Issues.Select(x => IssueText.For(localizer, x)));
                return;
            }

            savedDestinationRoot = (loaded.Configuration.DestRoot ?? string.Empty).Trim();
            ShowConfiguration(loaded.Configuration, []);
        }
        finally
        {
            loading = false;
            SetView(json: false);
            IsDirty = false;
        }
    }

    // Asked before another page is shown. Unsaved edits are dropped only when the user agrees.
    public override bool ConfirmLeave() => ConfirmDiscard();

    // Asked before the window closes. Unsaved edits are dropped only when the user agrees.
    public override bool ConfirmClose() => ConfirmDiscard();

    private TaskEditorViewModel CreateEditor(MigrationTaskDefinition task, bool migrated)
    {
        var editor = new TaskEditorViewModel(localizer, task, migrated);
        editor.PropertyChanged += OnEditorChanged;
        return editor;
    }

    private void OnEditorChanged(object? sender, PropertyChangedEventArgs e)
    {
        if (loading || e.PropertyName is null || !EditableProperties.Contains(e.PropertyName)) return;
        IsDirty = true;
        RefreshProblems();
    }

    private void RefreshProblems()
    {
        foreach (var editor in Tasks) editor.Problem = ProblemFor(editor);
    }

    // The first problem the editor can see for a task. Full validation of the file still happens in ConfigurationService.
    private string? ProblemFor(TaskEditorViewModel editor)
    {
        var id = editor.TaskId.Trim();
        if (id.Length == 0) return localizer["Config.TaskId.Required"];
        if (Tasks.Count(x => string.Equals(x.TaskId.Trim(), id, StringComparison.OrdinalIgnoreCase)) > 1) return localizer["Config.TaskId.Duplicate"];
        if (editor.Group.Trim().Length == 0) return localizer["Config.Group.Required"];
        if (editor.LocationText.Trim().Length == 0) return localizer["Config.Source.Required"];

        var pattern = editor.SourcePattern;
        if (pattern.Length > 0)
        {
            if (!IsAbsoluteSource(pattern)) return localizer["Config.Source.NotAbsolute"];
            if (WildcardMisplaced(pattern)) return localizer["Issue.WildcardShapeInvalid"];
        }

        var guardText = editor.Guard.Trim();
        if (guardText.Length > 0 && !GuardExpressionBuilder.IsValid(guardText)) return localizer.Format("Config.Guard.Invalid", guardText);
        if (!editor.TrustedEntriesValid) return localizer["Config.Trusted.Invalid"];
        return null;
    }

    // Sources may begin with environment variables or ~. The resolver expands both before it uses the path,
    // so the editor checks the expanded form. Otherwise it would reject entries the loader and resolver accept.
    private static bool IsAbsoluteSource(string text)
    {
        var expanded = Environment.ExpandEnvironmentVariables(text.Trim());
        if (expanded.StartsWith('~')) expanded = Environment.GetFolderPath(Environment.SpecialFolder.UserProfile) + expanded[1..];
        return !expanded.Contains('%') && Path.IsPathFullyQualified(expanded);
    }

    // Wildcards are allowed only in the final path component, as ConfigurationService requires.
    private static bool WildcardMisplaced(string text)
    {
        var first = text.IndexOfAny(['*', '?']);
        return first >= 0 && text[(first + 1)..].IndexOfAny(['\\', '/']) >= 0;
    }

    private void AddFolder()
    {
        var picked = folders.PickFolder(null);
        if (string.IsNullOrWhiteSpace(picked)) return;

        TaskLocation location;
        try
        {
            location = TaskLocationMapper.Map(picked, roots);
        }
        catch (Exception ex) when (ex is InvalidOperationException or ArgumentException or NotSupportedException)
        {
            Status = ErrorText.For(localizer, ex);
            return;
        }

        var group = TaskIds.GroupFor(picked);
        var definition = new MigrationTaskDefinition
        {
            TaskId = TaskIds.Unique(TaskIds.FromFolderName(group), Tasks.Select(x => x.TaskId)),
            Group = group,
            Root = location.Root,
            Rel = location.Rel,
            Source = location.Source,
            Disabled = false
        };
        var editor = CreateEditor(definition, migrated: false);
        Tasks.Add(editor);
        Selected = editor;
        IsDirty = true;
        RefreshProblems();
        Status = string.Empty;
    }

    private void RemoveSelected()
    {
        if (Selected is not { } editor) return;
        var message = localizer[editor.IsMigrated ? "Config.Remove.Migrated" : "Config.Remove.Confirm"];
        if (!dialogs.Confirm(message, DialogKind.Warning)) return;

        var index = Tasks.IndexOf(editor);
        editor.PropertyChanged -= OnEditorChanged;
        Tasks.Remove(editor);
        Selected = Tasks.Count == 0 ? null : Tasks[Math.Min(index, Tasks.Count - 1)];
        IsDirty = true;
        RefreshProblems();
    }

    private void ChooseSource()
    {
        if (Selected is not { } editor) return;
        var picked = folders.PickFolder(editor.InitialFolder(roots));
        if (string.IsNullOrWhiteSpace(picked)) return;

        TaskLocation location;
        try
        {
            location = TaskLocationMapper.Map(picked, roots);
        }
        catch (Exception ex) when (ex is InvalidOperationException or ArgumentException or NotSupportedException)
        {
            Status = ErrorText.For(localizer, ex);
            return;
        }

        if (editor.IsMigrated && !dialogs.Confirm(localizer["Config.Warn.MigratedPath"], DialogKind.Warning)) return;
        editor.ApplyLocation(location);
    }

    private void ChooseDestination()
    {
        var picked = folders.PickFolder(string.IsNullOrWhiteSpace(DestinationRoot) ? null : DestinationRoot);
        if (string.IsNullOrWhiteSpace(picked)) return;
        if (Tasks.Any(x => x.IsMigrated) && !dialogs.Confirm(localizer["Config.Warn.DestinationMigrated"], DialogKind.Warning)) return;
        DestinationRoot = picked;
    }

    private void ApplyGuard()
    {
        if (Selected is not { } editor) return;
        var build = GuardPicker.Apply(editor.Guard);
        if (build.IsValid) editor.Guard = build.Expression;
    }

    private void Save()
    {
        // The problem line is shown only for the selected task, so Save selects the first task that has one.
        if (Tasks.FirstOrDefault(x => x.HasProblem) is { } flagged)
        {
            Selected = flagged;
            Status = localizer["Config.Save.Blocked"];
            return;
        }

        var migratedMoved = Tasks.Any(x => x.IsMigrated && x.LocationChanged);
        var rootMoved = !string.Equals(DestinationRoot.Trim(), savedDestinationRoot, StringComparison.Ordinal) && Tasks.Any(x => x.IsMigrated);
        if (migratedMoved || rootMoved)
        {
            var warning = migratedMoved ? localizer["Config.Warn.MigratedPath"] : localizer["Config.Warn.DestinationMigrated"];
            if (!dialogs.Confirm(warning, DialogKind.Warning)) return;
        }

        try
        {
            var result = configurations.ValidateAndSave(configurationPath, configurations.SerializeCanonical(BuildModel()));
            if (!result.IsValid)
            {
                Status = string.Join(" | ", result.Issues.Select(x => IssueText.For(localizer, x)));
                return;
            }

            savedDestinationRoot = DestinationRoot.Trim();
            foreach (var editor in Tasks) editor.AcceptSaved();
            fileLoadFailed = false;
            IsDirty = false;
            Status = localizer["Config.Saved"];
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or InvalidDataException)
        {
            Status = ErrorText.For(localizer, ex);
        }
    }

    // Refreshes the commands that depend on the view, the unsaved state, or the JSON text.
    private void NotifyEditState()
    {
        SaveCommand.NotifyCanExecuteChanged();
        RevertCommand.NotifyCanExecuteChanged();
        ShowFormCommand.NotifyCanExecuteChanged();
        ShowJsonCommand.NotifyCanExecuteChanged();
        ApplyJsonCommand.NotifyCanExecuteChanged();
    }

    private void SetView(bool json)
    {
        if (jsonView == json) return;
        jsonView = json;
        OnPropertyChanged(nameof(IsFormView));
        OnPropertyChanged(nameof(IsJsonView));
        NotifyEditState();
    }

    // The configuration as Save would write it, including edits that are not saved yet.
    private MigrationConfiguration BuildModel() => new()
    {
        DestRoot = string.IsNullOrWhiteSpace(DestinationRoot) ? null : DestinationRoot.Trim(),
        Tasks = Tasks.Select(x => x.ToDefinition()).ToList()
    };

    private void ClearEditors()
    {
        foreach (var editor in Tasks) editor.PropertyChanged -= OnEditorChanged;
        Tasks.Clear();
        GuardPicker.Close();
    }

    // Shows the tasks of a configuration in the editors. A task that already had an editor in "earlier" keeps that
    // editor's saved location and migrated state, so Save still checks a migrated task that the JSON view changed.
    private void ShowConfiguration(MigrationConfiguration configuration, IReadOnlyList<TaskEditorViewModel> earlier)
    {
        DestinationRoot = configuration.DestRoot ?? string.Empty;
        foreach (var task in configuration.Tasks)
        {
            var editor = CreateEditor(task, isMigrated(task, DestinationRoot));
            var id = (task.TaskId ?? string.Empty).Trim();
            if (earlier.FirstOrDefault(x => string.Equals(x.TaskId.Trim(), id, StringComparison.OrdinalIgnoreCase)) is { } prior)
                editor.InheritSavedState(prior);
            Tasks.Add(editor);
        }
        Selected = Tasks.FirstOrDefault();
        Status = string.Empty;
        RefreshProblems();
    }

    // Opens the JSON view. A file that did not load is shown as it is on disk, so its problem can be fixed in the text.
    private void ShowJson()
    {
        var text = fileLoadFailed && !IsDirty ? fileText : configurations.SerializeCanonical(BuildModel());
        jsonBaseline = text;
        JsonText = text;
        SetView(json: true);
    }

    // Returns to the form. Text that was not applied is dropped, after the user agrees.
    private void ShowForm()
    {
        if (HasUnappliedJson && !dialogs.Confirm(localizer["Config.DiscardChanges"], DialogKind.Warning)) return;
        SetView(json: false);
    }

    // Checks the JSON text and loads it into the editors. Nothing is written to disk here. Save does that.
    private void ApplyJson()
    {
        var parsed = configurations.Parse(JsonText);
        if (!parsed.IsValid || parsed.Configuration is null)
        {
            Status = string.Join(" | ", parsed.Issues.Select(x => IssueText.For(localizer, x)));
            return;
        }

        // Leaving a migrated task out of the text leaves its link and its History record in place. Ask first, as Remove does.
        var kept = parsed.Configuration.Tasks.Select(x => (x.TaskId ?? string.Empty).Trim()).ToHashSet(StringComparer.OrdinalIgnoreCase);
        var dropsMigrated = Tasks.Any(x => x.IsMigrated && !kept.Contains(x.TaskId.Trim()));
        if (dropsMigrated && !dialogs.Confirm(localizer["Config.Remove.Migrated"], DialogKind.Warning)) return;

        var earlier = Tasks.ToList();
        loading = true;
        try
        {
            ClearEditors();
            ShowConfiguration(parsed.Configuration, earlier);
        }
        finally
        {
            loading = false;
        }
        IsDirty = true;
        SetView(json: false);
    }

    private void NotifySelectionCommands()
    {
        RemoveTaskCommand.NotifyCanExecuteChanged();
        ChooseSourceCommand.NotifyCanExecuteChanged();
        OpenGuardPickerCommand.NotifyCanExecuteChanged();
        ApplyGuardCommand.NotifyCanExecuteChanged();
    }

    private bool ConfirmDiscard()
    {
        if (!IsDirty && !HasUnappliedJson) return true;
        if (!dialogs.Confirm(localizer["Config.DiscardChanges"], DialogKind.Warning)) return false;
        Reload();
        return true;
    }
}
