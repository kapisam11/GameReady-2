using System.IO;
using Microsoft.Win32;
using System.Management;

namespace GameReady.Services;

public static class DisplayDiagnosticsService
{
    public static string GetSummary()
    {
        var lines = new List<string>();
        try
        {
            using var searcher = new ManagementObjectSearcher("SELECT Name, CurrentHorizontalResolution, CurrentVerticalResolution, CurrentRefreshRate, VideoModeDescription FROM Win32_VideoController");
            foreach (ManagementObject item in searcher.Get())
            {
                try
                {
                    string name = item["Name"]?.ToString() ?? "Display adapter";
                    string width = item["CurrentHorizontalResolution"]?.ToString() ?? "?";
                    string height = item["CurrentVerticalResolution"]?.ToString() ?? "?";
                    string hz = item["CurrentRefreshRate"]?.ToString() ?? "?";
                    lines.Add($"{name}: {width} × {height} @ {hz} Hz (WMI-reported)");
                }
                finally { item.Dispose(); }
            }
        }
        catch (Exception ex) { lines.Add("Display mode query unavailable: " + ex.Message); }

        try
        {
            using var key = Registry.LocalMachine.OpenSubKey(@"SYSTEM\CurrentControlSet\Control\GraphicsDrivers");
            object? value = key?.GetValue("HwSchMode");
            lines.Add(value is null
                ? "Hardware-accelerated GPU scheduling: Windows default / not explicitly configured."
                : "Hardware-accelerated GPU scheduling registry preference: " + Convert.ToString(value) + " (Windows may require sign-out or restart; verify in Settings).");
        }
        catch (Exception ex) { lines.Add("HAGS status unavailable: " + ex.Message); }

        lines.Add("Variable refresh rate and per-game GPU preference are controlled by Windows and the display/GPU driver. Use Windows Graphics settings to review supported choices.");
        return string.Join(Environment.NewLine, lines);
    }
}

public static class GameGraphicsProfileService
{
    private static readonly string FilePath = Path.Combine(
        Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "GameReady", "game-graphics-apps.json");

    public static List<string> GetSaved()
    {
        try
        {
            if (!File.Exists(FilePath)) return new();
            return System.Text.Json.JsonSerializer.Deserialize<List<string>>(File.ReadAllText(FilePath)) ?? new();
        }
        catch (Exception ex) { AppLog.Warn("Could not read saved game graphics list: " + ex.Message); return new(); }
    }

    public static void Add(string executable)
    {
        string full = Path.GetFullPath(executable);
        if (!File.Exists(full) || !string.Equals(Path.GetExtension(full), ".exe", StringComparison.OrdinalIgnoreCase))
            throw new InvalidOperationException("Choose an existing Windows .exe file.");
        var saved = GetSaved();
        if (!saved.Contains(full, StringComparer.OrdinalIgnoreCase)) saved.Add(full);
        Directory.CreateDirectory(Path.GetDirectoryName(FilePath)!);
        File.WriteAllText(FilePath, System.Text.Json.JsonSerializer.Serialize(saved, new System.Text.Json.JsonSerializerOptions { WriteIndented = true }));
        AppLog.Info("Saved game executable for Windows graphics preference workflow: " + full);
    }
}
