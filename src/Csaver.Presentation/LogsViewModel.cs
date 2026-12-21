using System.Collections.ObjectModel;
using System.Globalization;
using System.Text;
using Csaver.Core;

namespace Csaver.Presentation;

// One worker log file on the Logs page. The times and sizes are already formatted.
public sealed record LogFileRow(string Name, string Path, string WrittenText, string SizeText);

// The Logs page. It lists the worker logs in the logs folder, newest first, and shows the end of the selected file.
public sealed class LogsViewModel : PageViewModel
{
    private const int MaxLines = 400;
    private readonly Localizer localizer;
    private readonly string logsDirectory;
    private readonly IShellService shell;
    private LogFileRow? selected;
    private string text = string.Empty;
    private string notice = string.Empty;

    public LogsViewModel(Localizer localizer, string logsDirectory, IShellService shell)
    {
        this.localizer = localizer;
        this.logsDirectory = logsDirectory;
        this.shell = shell;
        RefreshCommand = new RelayCommand(Refresh);
        OpenFolderCommand = new RelayCommand(() => shell.OpenFolder(this.logsDirectory));
        localizer.CultureChanged += (_, _) => Refresh();
        Refresh();
    }

    public ObservableCollection<LogFileRow> Files { get; } = [];

    public LogFileRow? Selected
    {
        get => selected;
        set
        {
            if (!SetProperty(ref selected, value)) return;
            Text = ReadTail(value?.Path);
        }
    }

    public string Text { get => text; private set => SetProperty(ref text, value); }
    public string Notice { get => notice; private set => SetProperty(ref notice, value); }
    public RelayCommand RefreshCommand { get; }
    public RelayCommand OpenFolderCommand { get; }

    // Lists the log files again. The newest file is selected.
    public void Refresh()
    {
        Files.Clear();
        if (Directory.Exists(logsDirectory))
        {
            foreach (var file in new DirectoryInfo(logsDirectory).EnumerateFiles("*.log").OrderByDescending(x => x.LastWriteTime))
            {
                Files.Add(new LogFileRow(file.Name, file.FullName, file.LastWriteTime.ToString("yyyy-MM-dd HH:mm:ss", CultureInfo.InvariantCulture),
                    file.Length.ToString("N0", CultureInfo.InvariantCulture)));
            }
        }
        Notice = Files.Count == 0 ? localizer["Logs.None"] : string.Empty;
        Selected = Files.FirstOrDefault();
    }

    // Reads the file while a worker may still be writing it, and keeps only its last lines.
    private static string ReadTail(string? path)
    {
        if (path is null || !File.Exists(path)) return string.Empty;
        var lines = new List<string>();
        using var stream = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.ReadWrite);
        using var reader = new StreamReader(stream, Encoding.UTF8);
        while (reader.ReadLine() is { } line)
        {
            lines.Add(line);
            if (lines.Count > MaxLines) lines.RemoveAt(0);
        }
        return string.Join(Environment.NewLine, lines);
    }
}
