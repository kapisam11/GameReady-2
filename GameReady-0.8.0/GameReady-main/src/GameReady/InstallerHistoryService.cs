using System.IO;
using System.Text.Json;

namespace GameReady.Services;

public sealed record InstallerHistoryEntry(DateTime Timestamp, string Action, string Package, int ExitCode, string Details);

public static class InstallerHistoryService
{
    private static readonly object Gate = new();
    private static readonly string FilePath = Path.Combine(
        Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "GameReady", "installer-history.json");

    public static IReadOnlyList<InstallerHistoryEntry> GetRecent()
    {
        lock (Gate)
        {
            try
            {
                if (!File.Exists(FilePath)) return Array.Empty<InstallerHistoryEntry>();
                return (JsonSerializer.Deserialize<List<InstallerHistoryEntry>>(File.ReadAllText(FilePath)) ?? new())
                    .OrderByDescending(x => x.Timestamp).Take(100).ToList();
            }
            catch (Exception ex) { AppLog.Warn("Could not read installer history: " + ex.Message); return Array.Empty<InstallerHistoryEntry>(); }
        }
    }

    public static void Record(string action, string package, int exitCode, string details)
    {
        lock (Gate)
        {
            try
            {
                var entries = GetRecent().ToList();
                string summary = (details ?? "").Trim();
                if (summary.Length > 1600) summary = summary[..1600] + "…";
                entries.Add(new(DateTime.Now, action, package, exitCode, summary));
                Directory.CreateDirectory(Path.GetDirectoryName(FilePath)!);
                File.WriteAllText(FilePath, JsonSerializer.Serialize(entries.OrderByDescending(x => x.Timestamp).Take(100),
                    new JsonSerializerOptions { WriteIndented = true }));
            }
            catch (Exception ex) { AppLog.Warn("Could not write installer history: " + ex.Message); }
        }
    }
}
