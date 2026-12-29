namespace GameReady.Models;
public sealed class SystemSnapshot
{
 public string Cpu { get; set; } = "Unknown";
 public string Gpu { get; set; } = "Unknown";
 public string CpuUsage { get; set; } = "Unavailable";
 public string CpuClock { get; set; } = "Unavailable";
 public string GpuUsage { get; set; } = "Unavailable";
 public string CpuTemp { get; set; } = "Not exposed";
 public string GpuTemp { get; set; } = "Not exposed";
 public string Ram { get; set; } = "Unknown";
 public string Board { get; set; } = "Unknown";
 public string Bios { get; set; } = "Unknown";
 public string Windows { get; set; } = "Unknown";
 public string Driver { get; set; } = "Unknown";
 public string Storage { get; set; } = "Unknown";
 public string PowerPlan { get; set; } = "Unknown";
 public string Network { get; set; } = "Unknown";
 public int StartupCount { get; set; }
 public DateTime CheckedAt { get; set; } = DateTime.Now;
}
public sealed class PackageItem
{
 public string Name { get; set; } = "";
 public string Id { get; set; } = "";
 public string Description { get; set; } = "";
 public bool IsSelected { get; set; } = true;
}
