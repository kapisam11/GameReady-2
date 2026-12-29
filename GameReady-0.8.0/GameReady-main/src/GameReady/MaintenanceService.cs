using System.IO;
using System.Diagnostics;

namespace GameReady.Services;

public static class MaintenanceService
{
    private const string TaskName = "GameReadyWeeklySafeMaintenance";

    public static async Task<string> StatusAsync()
    {
        var r = await Runner.Run("schtasks.exe", new[] { "/Query", "/TN", TaskName, "/FO", "LIST" });
        return r.ExitCode == 0 ? "Scheduled: weekly Sunday at 03:00 (only while you are signed in)." : "Not scheduled.";
    }

    public static async Task<string> ScheduleWeeklyAsync()
    {
        string exe = Environment.ProcessPath ?? throw new InvalidOperationException("Could not locate GameReady.exe.");
        if (!File.Exists(exe)) throw new FileNotFoundException("GameReady executable was not found.", exe);
        string taskAction = $"\"{exe}\" --maintenance-run";
        var r = await Runner.Run("schtasks.exe", new[]
        {
            "/Create", "/SC", "WEEKLY", "/D", "SUN", "/ST", "03:00",
            "/TN", TaskName, "/TR", taskAction, "/F", "/IT"
        });
        if (r.ExitCode != 0) throw new InvalidOperationException((r.Error + " " + r.Out).Trim());
        AppLog.Info("Scheduled weekly safe maintenance for Sunday 03:00, interactive current-user context.");
        return "Weekly maintenance scheduled for Sunday at 03:00. It runs only while you are signed in and performs the same narrow TEMP cleanup.";
    }

    public static async Task<string> RemoveScheduleAsync()
    {
        var r = await Runner.Run("schtasks.exe", new[] { "/Delete", "/TN", TaskName, "/F" });
        if (r.ExitCode != 0 && !((r.Error + r.Out).Contains("cannot find", StringComparison.OrdinalIgnoreCase)))
            throw new InvalidOperationException((r.Error + " " + r.Out).Trim());
        AppLog.Info("Removed weekly safe maintenance schedule.");
        return "Weekly maintenance schedule removed.";
    }

    public static (int Deleted, int Skipped, long Bytes) RunScheduledCleanup()
    {
        var result = SafeCleanup.Run();
        AppLog.Info($"Scheduled maintenance finished: {result.Deleted} deleted, {result.Skipped} skipped, {result.Bytes} bytes.");
        return result;
    }
}

public static class RestorePointService
{
    public static async Task<string> CreateAsync()
    {
        string script = "Checkpoint-Computer -Description 'GameReady before maintenance' -RestorePointType 'MODIFY_SETTINGS'";
        var psi = new ProcessStartInfo("powershell.exe")
        {
            UseShellExecute = true,
            Verb = "runas",
            Arguments = "-NoProfile -NonInteractive -Command \"" + script + "\""
        };
        using var process = Process.Start(psi) ?? throw new InvalidOperationException("Could not start elevated PowerShell.");
        await process.WaitForExitAsync();
        if (process.ExitCode != 0)
            throw new InvalidOperationException("Windows could not create a restore point. Check that System Protection is enabled and that Windows allows a restore point at this time.");
        AppLog.Info("System restore point creation command completed successfully.");
        return "Windows reported that the restore point command completed. Restore point availability can be verified in System Protection.";
    }
}

public sealed record StartupFolderEntry(string Name, string Path, string Scope, bool CanDisable);

public static class StartupFolderService
{
    private static readonly string CurrentFolder = Environment.GetFolderPath(Environment.SpecialFolder.Startup);
    private static readonly string CommonFolder = Environment.GetFolderPath(Environment.SpecialFolder.CommonStartup);
    private static readonly string BackupFolder = Path.Combine(
        Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "GameReady", "StartupFolderBackup");

    public static IReadOnlyList<StartupFolderEntry> Get()
    {
        var rows = new List<StartupFolderEntry>();
        AddFolder(CurrentFolder, "Current user", true, rows);
        AddFolder(CommonFolder, "All users (read-only)", false, rows);
        if (Directory.Exists(BackupFolder))
            foreach (var file in Directory.EnumerateFiles(BackupFolder, "*", SearchOption.TopDirectoryOnly))
                rows.Add(new(Path.GetFileName(file), file, "Disabled by GameReady", false));
        return rows.OrderBy(x => x.Scope).ThenBy(x => x.Name).ToList();
    }

    private static void AddFolder(string folder, string scope, bool canDisable, List<StartupFolderEntry> rows)
    {
        if (!Directory.Exists(folder)) return;
        foreach (var file in Directory.EnumerateFiles(folder, "*", SearchOption.TopDirectoryOnly))
            rows.Add(new(Path.GetFileName(file), file, scope, canDisable));
    }

    public static void DisableCurrentUser(string path)
    {
        string full = Path.GetFullPath(path);
        string root = Path.GetFullPath(CurrentFolder);
        if (!full.StartsWith(root + Path.DirectorySeparatorChar, StringComparison.OrdinalIgnoreCase) || !File.Exists(full))
            throw new InvalidOperationException("Only an existing file in your current-user Startup folder can be disabled.");
        Directory.CreateDirectory(BackupFolder);
        string destination = Path.Combine(BackupFolder, Path.GetFileName(full));
        if (File.Exists(destination)) destination = Path.Combine(BackupFolder, Guid.NewGuid().ToString("N") + "-" + Path.GetFileName(full));
        File.Move(full, destination);
        AppLog.Info("Moved current-user Startup item to reversible GameReady backup: " + full);
    }

    public static void RestoreAll()
    {
        if (!Directory.Exists(BackupFolder)) return;
        Directory.CreateDirectory(CurrentFolder);
        foreach (var file in Directory.EnumerateFiles(BackupFolder, "*", SearchOption.TopDirectoryOnly).ToArray())
        {
            string target = Path.Combine(CurrentFolder, Path.GetFileName(file));
            if (File.Exists(target)) { AppLog.Warn("Skipped startup restore because target exists: " + target); continue; }
            File.Move(file, target);
            AppLog.Info("Restored Startup folder item: " + target);
        }
    }
}

public static class ScheduledTaskInventoryService
{
    public static async Task<IReadOnlyList<string>> GetUserAndThirdPartyTasksAsync()
    {
        const string script = "$ErrorActionPreference='Stop'; Get-ScheduledTask | Where-Object { $_.TaskPath -notlike '\\Microsoft\\Windows\\*' } | Select-Object @{n='Name';e={$_.TaskName}},@{n='Path';e={$_.TaskPath}},@{n='State';e={$_.State.ToString()}} | ConvertTo-Json -Compress";
        var result = await Runner.Run("powershell.exe", new[] { "-NoProfile", "-NonInteractive", "-Command", script });
        if (result.ExitCode != 0) throw new InvalidOperationException((result.Error + " " + result.Out).Trim());
        if (string.IsNullOrWhiteSpace(result.Out)) return new List<string>();
        using var json = System.Text.Json.JsonDocument.Parse(result.Out);
        var rows = new List<string>();
        void Add(System.Text.Json.JsonElement item)
        {
            string name = item.TryGetProperty("Name", out var n) ? n.GetString() ?? "Task" : "Task";
            string path = item.TryGetProperty("Path", out var p) ? p.GetString() ?? "" : "";
            string state = item.TryGetProperty("State", out var st) ? st.GetString() ?? "Unknown" : "Unknown";
            rows.Add($"{state} | {path}{name}");
        }
        if (json.RootElement.ValueKind == System.Text.Json.JsonValueKind.Array)
            foreach (var item in json.RootElement.EnumerateArray()) Add(item);
        else if (json.RootElement.ValueKind == System.Text.Json.JsonValueKind.Object) Add(json.RootElement);
        return rows.OrderBy(x => x, StringComparer.OrdinalIgnoreCase).Take(250).ToList();
    }
}
