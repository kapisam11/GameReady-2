using System.Management;
using System.Text.RegularExpressions;

namespace GameReady.Services;

public sealed record DriverInventoryItem(string Device, string Class, string Provider, string Version, string Date, string Inf);

public static class HardwareDiagnosticsService
{
    public static IReadOnlyList<DriverInventoryItem> GetDriverInventory()
    {
        var items = new List<DriverInventoryItem>();
        using var searcher = new ManagementObjectSearcher("SELECT DeviceName, DeviceClass, Manufacturer, DriverVersion, DriverDate, InfName, IsSigned FROM Win32_PnPSignedDriver");
        foreach (ManagementObject item in searcher.Get())
        {
            try
            {
                string deviceClass = item["DeviceClass"]?.ToString() ?? "";
                if (!new[] { "DISPLAY", "SYSTEM", "MEDIA", "NET", "BLUETOOTH", "HDC", "SCSIADAPTER" }.Contains(deviceClass, StringComparer.OrdinalIgnoreCase))
                    continue;
                if (item["IsSigned"] is bool signed && !signed) continue;
                items.Add(new(
                    item["DeviceName"]?.ToString() ?? "Unknown device",
                    deviceClass,
                    item["Manufacturer"]?.ToString() ?? "Unknown provider",
                    item["DriverVersion"]?.ToString() ?? "Unknown version",
                    item["DriverDate"]?.ToString() ?? "Unknown date",
                    item["InfName"]?.ToString() ?? ""));
            }
            finally { item.Dispose(); }
        }
        return items.OrderBy(x => x.Class).ThenBy(x => x.Device).ToList();
    }

    public static async Task<string> GetStorageDiagnosticsAsync()
    {
        var lines = new List<string>();
        try
        {
            var scope = new ManagementScope(@"\\.\root\Microsoft\Windows\Storage");
            scope.Connect();
            using var searcher = new ManagementObjectSearcher(scope,
                new ObjectQuery("SELECT FriendlyName, MediaType, HealthStatus, OperationalStatus, Size, BusType FROM MSFT_PhysicalDisk"));
            foreach (ManagementObject disk in searcher.Get())
            {
                try
                {
                    string media = Convert.ToInt32(disk["MediaType"]) switch { 3 => "HDD", 4 => "SSD", 5 => "Storage-class memory", _ => "Unknown media" };
                    string health = Convert.ToInt32(disk["HealthStatus"]) switch { 0 => "Healthy", 1 => "Warning", 2 => "Unhealthy", _ => "Unknown" };
                    double size = Convert.ToDouble(disk["Size"]) / 1_000_000_000d;
                    lines.Add($"{disk["FriendlyName"]} · {media} · {health} · {size:0} GB");
                }
                finally { disk.Dispose(); }
            }
        }
        catch (Exception ex) { lines.Add("Physical-disk health provider unavailable: " + ex.Message); }

        try
        {
            var trim = await Runner.Run("fsutil", new[] { "behavior", "query", "DisableDeleteNotify" });
            if (trim.ExitCode == 0)
            {
                var parsed = Regex.Replace(trim.Out.Trim(), @"\s+", " ");
                lines.Add("TRIM status (raw Windows report): " + parsed);
                lines.Add("For NTFS, DisableDeleteNotify = 0 means TRIM notifications are enabled.");
            }
            else lines.Add("TRIM status unavailable: " + trim.Error.Trim());
        }
        catch (Exception ex) { lines.Add("TRIM status unavailable: " + ex.Message); }
        return string.Join(Environment.NewLine, lines);
    }
}
