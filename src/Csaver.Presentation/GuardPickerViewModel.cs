using System.Collections.ObjectModel;
using Csaver.Application;

namespace Csaver.Presentation;

// One running program in the Guard picker. Checked means its process name is added to the Guard pattern.
public sealed class ProgramChoice : ObservableObject
{
    private bool isChecked;

    public ProgramChoice(RunningProgram program)
    {
        ProcessName = program.ProcessName;
        Title = program.Title;
    }

    public string ProcessName { get; }
    public string Title { get; }
    public bool IsChecked { get => isChecked; set => SetProperty(ref isChecked, value); }
}

// Lists the running programs, filtered by a search text, and adds the checked process names to a Guard pattern.
// Checked programs stay checked when the filter changes.
public sealed class GuardPickerViewModel : ObservableObject
{
    private readonly Localizer localizer;
    private readonly IProcessCatalog processes;
    private readonly List<ProgramChoice> all = [];
    private bool isOpen;
    private string filter = string.Empty;
    private string error = string.Empty;

    public GuardPickerViewModel(Localizer localizer, IProcessCatalog processes)
    {
        this.localizer = localizer;
        this.processes = processes;
    }

    public ObservableCollection<ProgramChoice> Visible { get; } = [];
    public bool IsOpen { get => isOpen; private set => SetProperty(ref isOpen, value); }
    public string Error { get => error; private set => SetProperty(ref error, value); }

    public string Filter
    {
        get => filter;
        set
        {
            if (SetProperty(ref filter, value)) ShowMatches();
        }
    }

    // Reads the running programs again and opens the picker. Checks from an earlier opening are dropped.
    public void Open()
    {
        all.Clear();
        all.AddRange(processes.ListRunning().Select(x => new ProgramChoice(x)));
        Error = string.Empty;
        ShowMatches();
        IsOpen = true;
    }

    public void Close() => IsOpen = false;

    // Adds the checked programs to the existing pattern. The picker closes only when the result is valid. Otherwise the
    // reason is shown here and the pattern is left as it was.
    public GuardBuild Apply(string existing)
    {
        var names = all.Where(x => x.IsChecked).Select(x => x.ProcessName).ToList();
        if (names.Count == 0)
        {
            Error = localizer["Config.Guard.NoneChecked"];
            return new GuardBuild(false, existing, GuardExpressionBuilder.Empty);
        }

        var build = GuardExpressionBuilder.Build(existing, names);
        if (build.IsValid)
        {
            Error = string.Empty;
            IsOpen = false;
        }
        else
        {
            Error = build.Error == GuardExpressionBuilder.Empty
                ? localizer["Config.Guard.Empty"]
                : localizer.Format("Config.Guard.Invalid", existing);
        }
        return build;
    }

    private void ShowMatches()
    {
        var text = Filter.Trim();
        Visible.Clear();
        foreach (var choice in all.Where(x => text.Length == 0
                     || x.ProcessName.Contains(text, StringComparison.OrdinalIgnoreCase)
                     || x.Title.Contains(text, StringComparison.OrdinalIgnoreCase)))
            Visible.Add(choice);
    }
}
