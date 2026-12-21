using System.Collections.ObjectModel;
using System.Globalization;
using Csaver.Application;
using Csaver.Core;

namespace Csaver.Presentation;

// One quarantine entry as the page shows it. The former destination is where the data was before a rollback moved it aside.
public sealed record QuarantineRow(QuarantineEntry Entry, string CreatedText, string SizeText, string PayloadText);

// The Quarantine page. It lists the data that rollbacks moved aside, with the former destination of each entry.
// Cleanup is not offered in this release.
public sealed class QuarantineViewModel : PageViewModel
{
    private readonly Localizer localizer;
    private readonly QuarantineService quarantine;
    private readonly Func<IEnumerable<string>> roots;
    private readonly IShellService shell;
    private QuarantineRow? selected;
    private string notice = string.Empty;

    // roots gives the destination roots of the current configuration. It is asked on every refresh, because the
    // configuration can change between refreshes.
    public QuarantineViewModel(Localizer localizer, QuarantineService quarantine, Func<IEnumerable<string>> roots, IShellService shell)
    {
        this.localizer = localizer;
        this.quarantine = quarantine;
        this.roots = roots;
        this.shell = shell;
        RefreshCommand = new RelayCommand(Refresh);
        OpenFolderCommand = new RelayCommand(OpenSelectedFolder, () => Selected is not null);
        localizer.CultureChanged += (_, _) => Refresh();
        Refresh();
    }

    public ObservableCollection<QuarantineRow> Entries { get; } = [];

    public QuarantineRow? Selected
    {
        get => selected;
        set
        {
            if (!SetProperty(ref selected, value)) return;
            OpenFolderCommand.NotifyCanExecuteChanged();
        }
    }

    public string Notice { get => notice; private set => SetProperty(ref notice, value); }
    public RelayCommand RefreshCommand { get; }
    public RelayCommand OpenFolderCommand { get; }

    // Reads the quarantine folders again and keeps the selection when the same entry is still there.
    public void Refresh()
    {
        var keep = Selected?.Entry.QuarantineId;
        Entries.Clear();
        foreach (var entry in quarantine.Load(roots()))
        {
            Entries.Add(new QuarantineRow(
                entry,
                entry.CreatedUtc is { } created ? created.ToLocalTime().ToString("yyyy-MM-dd HH:mm:ss", CultureInfo.InvariantCulture) : string.Empty,
                entry.SizeBytes is { } bytes ? bytes.ToString("N0", CultureInfo.InvariantCulture) : string.Empty,
                localizer[entry.PayloadExists ? "Quarantine.Yes" : "Quarantine.No"]));
        }
        Selected = keep is null ? null : Entries.FirstOrDefault(x => x.Entry.QuarantineId == keep);
        Notice = Entries.Count == 0 ? localizer["Quarantine.None"] : string.Empty;
    }

    // Opens the folder that holds the selected entry: its payload and its inventory record.
    private void OpenSelectedFolder()
    {
        if (Selected is null) return;
        var folder = Path.GetDirectoryName(Selected.Entry.StoredPath);
        if (string.IsNullOrEmpty(folder) || !Directory.Exists(folder))
        {
            Notice = localizer["Quarantine.FolderMissing"];
            return;
        }
        shell.OpenFolder(folder);
    }
}
