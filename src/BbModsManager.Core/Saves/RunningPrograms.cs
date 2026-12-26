using System.ComponentModel;
using System.Diagnostics;

namespace BbModsManager.Core.Saves;

/// <summary>Finds out if the game or Lantern Engine is open.</summary>
public static class RunningPrograms
{
    // Windows can hide the path of a program, so look for the known names too
    private static readonly string[] KnownNames = ["Bloodborne", "Lantern Engine", "bb-start", "bb-probe"];

    /// <summary>The names of the open programs that belong to Lantern Engine, by path or by name.</summary>
    public static IReadOnlyList<string> Find(string engineFolder)
    {
        string folder = Path.TrimEndingDirectorySeparator(Path.GetFullPath(engineFolder)) + Path.DirectorySeparatorChar;
        var found = new SortedSet<string>();
        foreach (Process process in Process.GetProcesses())
            using (process)
                if (process.Id != Environment.ProcessId
                    && (KnownNames.Contains(process.ProcessName, StringComparer.OrdinalIgnoreCase)
                        || PathOf(process)?.StartsWith(folder, StringComparison.OrdinalIgnoreCase) == true))
                    found.Add(process.ProcessName);
        return [.. found];
    }

    private static string? PathOf(Process process)
    {
        try
        {
            return process.MainModule?.FileName;
        }
        catch (Exception e) when (e is Win32Exception or InvalidOperationException)
        {
            return null; // a system program, or one that has just closed
        }
    }
}
