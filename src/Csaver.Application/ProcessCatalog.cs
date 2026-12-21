using System.ComponentModel;
using System.Diagnostics;

namespace Csaver.Application;

// A running program as the Guard picker shows it. ProcessName is the text a Guard pattern is matched against.
public sealed record RunningProgram(string ProcessName, string Title);

public interface IProcessCatalog
{
    IReadOnlyList<RunningProgram> ListRunning();
}

// Lists the running processes, one entry per process name. The title is the main window title when the process has one.
public sealed class SystemProcessCatalog : IProcessCatalog
{
    public IReadOnlyList<RunningProgram> ListRunning()
    {
        var byName = new Dictionary<string, RunningProgram>(StringComparer.OrdinalIgnoreCase);
        foreach (var process in Process.GetProcesses())
        {
            using (process)
            {
                try
                {
                    var name = process.ProcessName;
                    if (string.IsNullOrWhiteSpace(name)) continue;
                    var title = ReadTitle(process);
                    if (!byName.TryGetValue(name, out var known) || (known.Title.Length == 0 && title.Length > 0))
                        byName[name] = new RunningProgram(name, title);
                }
                catch (Exception ex) when (ex is InvalidOperationException or Win32Exception or NotSupportedException)
                {
                    // The process exited, or its name needs more rights than this user has. It is left out.
                }
            }
        }

        return byName.Values
            .OrderBy(x => x.Title.Length == 0)
            .ThenBy(x => x.ProcessName, StringComparer.OrdinalIgnoreCase)
            .ToList();
    }

    private static string ReadTitle(Process process)
    {
        try
        {
            return process.MainWindowTitle;
        }
        catch (Exception ex) when (ex is InvalidOperationException or Win32Exception or NotSupportedException)
        {
            return string.Empty;
        }
    }
}
