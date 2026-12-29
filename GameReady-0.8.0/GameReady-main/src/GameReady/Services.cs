using System.Diagnostics;
using System.IO;
using System.Management;
using System.Net.NetworkInformation;
using System.Text.Json;
using System.Text.RegularExpressions;
using System.Windows.Threading;
using Microsoft.Win32;
using GameReady.Models;

namespace GameReady.Services;

public static class AppLog
{
 private static readonly object Gate = new();
 public static string DirectoryPath => Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "GameReady", "Logs");
 public static string FilePath => Path.Combine(DirectoryPath, $"gameready-{DateTime.Now:yyyyMMdd}.log");
 public static void Info(string s) => Write("INFO", s);
 public static void Warn(string s) => Write("WARN", s);
 public static void Error(string s, Exception? e = null) => Write("ERROR", e is null ? s : s + ": " + e);
 private static void Write(string level, string s) { try { lock (Gate) { Directory.CreateDirectory(DirectoryPath); File.AppendAllText(FilePath, $"[{DateTime.Now:yyyy-MM-dd HH:mm:ss}] [{level}] {s}{Environment.NewLine}"); } } catch { } }
}

public sealed record RunResult(int ExitCode, string Out, string Error);
public static class Runner
{
 public static async Task<RunResult> Run(string exe, IEnumerable<string> args, CancellationToken ct = default)
 {
  var psi = new ProcessStartInfo(exe) { UseShellExecute=false, RedirectStandardOutput=true, RedirectStandardError=true, CreateNoWindow=true };
  foreach (var a in args) psi.ArgumentList.Add(a);
  using var p = new Process { StartInfo=psi }; p.Start();
  var stdout=p.StandardOutput.ReadToEndAsync(ct); var stderr=p.StandardError.ReadToEndAsync(ct);
  await p.WaitForExitAsync(ct); return new(p.ExitCode, await stdout, await stderr);
 }
 public static void Open(string uri) => Process.Start(new ProcessStartInfo(uri) { UseShellExecute=true });
}

public sealed class SystemInfoService
{
 private static string First(string query, string property)
 {
  using var s = new ManagementObjectSearcher(query);
  foreach (ManagementObject m in s.Get()) return m[property]?.ToString() ?? "Unknown";
  return "Unknown";
 }
 public SystemSnapshot ScanMetrics()
 {
  var x=new SystemSnapshot();
  Try(()=>{ using var q=new ManagementObjectSearcher("SELECT PercentProcessorTime FROM Win32_PerfFormattedData_PerfOS_Processor WHERE Name='_Total'"); foreach(ManagementObject m in q.Get()) { x.CpuUsage=Convert.ToDouble(m["PercentProcessorTime"]).ToString("0")+"%"; break; } },"live CPU usage");
  Try(()=>{ using var q=new ManagementObjectSearcher("SELECT UtilizationPercentage FROM Win32_PerfFormattedData_GPUPerformanceCounters_GPUEngine"); var vals=q.Get().Cast<ManagementObject>().Select(m=>Convert.ToDouble(m["UtilizationPercentage"])).ToList(); if(vals.Count>0)x.GpuUsage=Math.Min(100,vals.Max()).ToString("0")+"% (peak engine)"; },"live GPU usage");
  Try(()=>{ using var q=new ManagementObjectSearcher("SELECT TotalVisibleMemorySize, FreePhysicalMemory FROM Win32_OperatingSystem"); foreach(ManagementObject m in q.Get()) { double t=Convert.ToDouble(m["TotalVisibleMemorySize"])/1048576d, f=Convert.ToDouble(m["FreePhysicalMemory"])/1048576d; x.Ram=$"{t-f:0.0} GB used / {t:0.0} GB total"; break; } },"live RAM usage");
  Try(()=>{ using var q=new ManagementObjectSearcher("SELECT CurrentClockSpeed FROM Win32_Processor"); foreach(ManagementObject m in q.Get()) { x.CpuClock=Convert.ToString(m["CurrentClockSpeed"])+" MHz"; break; } },"CPU clock");
  Try(()=>{ using var q=new ManagementObjectSearcher("SELECT CurrentTemperature FROM MSAcpi_ThermalZoneTemperature"); foreach(ManagementObject m in q.Get()) { var c=Convert.ToDouble(m["CurrentTemperature"])/10d-273.15; x.CpuTemp=$"ACPI zone {c:0} °C (not CPU-specific)"; break; } },"live ACPI temperature");
  x.CheckedAt=DateTime.Now;return x;
 }
 public SystemSnapshot Scan()
 {
  var x=new SystemSnapshot();
  Try(()=>x.Cpu=First("SELECT Name FROM Win32_Processor","Name"),"CPU");
  Try(()=>x.CpuClock=First("SELECT CurrentClockSpeed FROM Win32_Processor","CurrentClockSpeed")+" MHz","CPU clock");
  Try(()=>x.Gpu=First("SELECT Name FROM Win32_VideoController","Name"),"GPU");
  Try(()=>x.Driver=First("SELECT DriverVersion FROM Win32_VideoController","DriverVersion"),"GPU driver");
  Try(()=>x.Board=First("SELECT Manufacturer, Product FROM Win32_BaseBoard","Product"),"board");
  Try(()=>{ using var s=new ManagementObjectSearcher("SELECT Manufacturer, Product FROM Win32_BaseBoard"); foreach(ManagementObject m in s.Get()) x.Board=$"{m["Manufacturer"]} {m["Product"]}"; },"board");
  Try(()=>{ using var s=new ManagementObjectSearcher("SELECT SMBIOSBIOSVersion FROM Win32_BIOS"); foreach(ManagementObject m in s.Get()) { x.Bios=m["SMBIOSBIOSVersion"]?.ToString() ?? "Unknown"; break; } },"BIOS");
  Try(()=>{ using var s=new ManagementObjectSearcher("SELECT Caption, Version, BuildNumber FROM Win32_OperatingSystem"); foreach(ManagementObject m in s.Get()) { x.Windows=$"{m["Caption"]} · {m["Version"]} (Build {m["BuildNumber"]})"; break; } },"Windows");
  Try(()=>{ using var s=new ManagementObjectSearcher("SELECT TotalVisibleMemorySize, FreePhysicalMemory FROM Win32_OperatingSystem"); foreach(ManagementObject m in s.Get()) { double t=Convert.ToDouble(m["TotalVisibleMemorySize"])/1048576d, f=Convert.ToDouble(m["FreePhysicalMemory"])/1048576d; x.Ram=$"{t-f:0.0} GB used / {t:0.0} GB total"; break; } },"RAM");
  Try(()=>{ x.Storage=string.Join("  |  ",DriveInfo.GetDrives().Where(d=>d.IsReady&&d.DriveType==DriveType.Fixed).Select(d=>$"{d.Name.TrimEnd('\\')} {d.AvailableFreeSpace/1073741824d:0} GB free / {d.TotalSize/1073741824d:0} GB")); },"storage");
  Try(()=>{ var n=NetworkInterface.GetAllNetworkInterfaces().FirstOrDefault(a=>a.OperationalStatus==OperationalStatus.Up&&a.NetworkInterfaceType!=NetworkInterfaceType.Loopback); x.Network=n is null?"No active adapter":$"{n.Name} · {n.NetworkInterfaceType}"; },"network");
  Try(()=>{ using var s=new ManagementObjectSearcher("SELECT PercentProcessorTime FROM Win32_PerfFormattedData_PerfOS_Processor WHERE Name='_Total'"); foreach(ManagementObject m in s.Get()) { x.CpuUsage=Convert.ToDouble(m["PercentProcessorTime"]).ToString("0")+"%"; break; } },"CPU usage");
  Try(()=>{ using var s=new ManagementObjectSearcher("SELECT UtilizationPercentage FROM Win32_PerfFormattedData_GPUPerformanceCounters_GPUEngine"); var vals=s.Get().Cast<ManagementObject>().Select(m=>Convert.ToDouble(m["UtilizationPercentage"])).ToList(); if(vals.Count>0)x.GpuUsage=Math.Min(100,vals.Max()).ToString("0")+"% (peak engine)"; },"GPU usage");
  Try(()=>{ using var s=new ManagementObjectSearcher("SELECT CurrentTemperature FROM MSAcpi_ThermalZoneTemperature"); foreach(ManagementObject m in s.Get()) { var c=Convert.ToDouble(m["CurrentTemperature"])/10d-273.15; x.CpuTemp=$"ACPI zone {c:0} °C (not CPU-specific)"; break; } },"ACPI temperature");
  Try(()=>x.PowerPlan=PowerPlans.GetName(PowerPlans.ActiveGuid()),"power plan");
  Try(()=>x.StartupCount=Startup.Get().Count,"startup");
  x.CheckedAt=DateTime.Now; return x;
 }
 private static void Try(Action a,string label){try{a();}catch(Exception e){AppLog.Warn(label+" query unavailable: "+e.Message);}}
}

public static class PowerPlans
{
 private const string Template="e9a42b02-d5df-448d-aa00-03f14749eb61";
 private static readonly string Backup=Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),"GameReady","original-power-plan.txt");
 private static readonly string UltimateGuidFile=Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),"GameReady","ultimate-performance-guid.txt");
 private static readonly Regex GuidRx=new(@"[0-9a-fA-F]{8}-[0-9a-fA-F]{4}-[0-9a-fA-F]{4}-[0-9a-fA-F]{4}-[0-9a-fA-F]{12}");
 public static string ActiveGuid(){var r=Runner.Run("powercfg",new[]{"/getactivescheme"}).GetAwaiter().GetResult();var m=GuidRx.Match(r.Out+r.Error);if(!m.Success)throw new InvalidOperationException("Windows did not return an active power plan.");return m.Value;}
 public static string GetName(string guid){var r=Runner.Run("powercfg",new[]{"/list"}).GetAwaiter().GetResult();foreach(var line in r.Out.Split('\n'))if(line.Contains(guid,StringComparison.OrdinalIgnoreCase))return Regex.Replace(line,@"\s*\*?\s*"+Regex.Escape(guid)+@"\s*"," ").Trim().Trim('(',')');return "Power plan";}
 public static async Task<string> EnsureUltimate(CancellationToken ct=default)
 {
  var list=await Runner.Run("powercfg",new[]{"/list"},ct);
  if(File.Exists(UltimateGuidFile))
  {
   var saved=(await File.ReadAllTextAsync(UltimateGuidFile,ct)).Trim();
   if(GuidRx.IsMatch(saved)&&list.Out.Contains(saved,StringComparison.OrdinalIgnoreCase))return saved;
  }
  foreach(var line in list.Out.Split('\n')) if(line.Contains("Ultimate Performance",StringComparison.OrdinalIgnoreCase))
  {
   var found=GuidRx.Match(line);
   if(found.Success){Directory.CreateDirectory(Path.GetDirectoryName(UltimateGuidFile)!);await File.WriteAllTextAsync(UltimateGuidFile,found.Value,ct);return found.Value;}
  }
  var dup=await Runner.Run("powercfg",new[]{"/duplicatescheme",Template},ct);
  if(dup.ExitCode!=0)throw new InvalidOperationException("Ultimate Performance is unsupported or could not be created: "+dup.Error);
  var m=GuidRx.Match(dup.Out+dup.Error);if(!m.Success)throw new InvalidOperationException("Windows did not return the generated power-plan GUID.");
  Directory.CreateDirectory(Path.GetDirectoryName(UltimateGuidFile)!);await File.WriteAllTextAsync(UltimateGuidFile,m.Value,ct);return m.Value;
 }
 public static async Task Activate()
 {
  var before=ActiveGuid(); if(!File.Exists(Backup)){Directory.CreateDirectory(Path.GetDirectoryName(Backup)!);await File.WriteAllTextAsync(Backup,before);}
  string guid;string planName;
  try{guid=await EnsureUltimate();planName="Ultimate Performance";}
  catch(Exception ultimateError)
  {
   const string highPerformance="8c5e7fda-e8bf-4a96-9a85-a6e23a8c635c";
   var list=await Runner.Run("powercfg",new[]{"/list"});
   if(!list.Out.Contains(highPerformance,StringComparison.OrdinalIgnoreCase))throw new InvalidOperationException("Ultimate Performance is unavailable and Windows High Performance is not present. "+ultimateError.Message);
   guid=highPerformance;planName="High Performance fallback";AppLog.Warn("Ultimate Performance unavailable; using High Performance fallback: "+ultimateError.Message);
  }
  var r=await Runner.Run("powercfg",new[]{"/setactive",guid});
  if(r.ExitCode!=0)throw new InvalidOperationException(r.Error);AppLog.Info($"{planName} active ({guid}); original={before}");
 }
 public static async Task Restore()
 {
  if(!File.Exists(Backup))return;var guid=(await File.ReadAllTextAsync(Backup)).Trim();
  if(!GuidRx.IsMatch(guid))throw new InvalidOperationException("Saved power-plan GUID is invalid.");
  var r=await Runner.Run("powercfg",new[]{"/setactive",guid});if(r.ExitCode!=0)throw new InvalidOperationException(r.Error);File.Delete(Backup);AppLog.Info("Original power plan restored.");
 }
}

public static class GameModeSettings
{
 private const string PathKey=@"Software\Microsoft\GameBar";
 private static readonly string Backup=Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),"GameReady","game-mode.json");
 private sealed record Entry(bool Exists,string? Value,RegistryValueKind Kind);
 private sealed record State(Entry Auto,Entry Allow);
 public static void Enable()
 {
  using var k=Registry.CurrentUser.CreateSubKey(PathKey,true);
  if(!File.Exists(Backup)){var state=new State(Read(k,"AutoGameModeEnabled"),Read(k,"AllowAutoGameMode"));Directory.CreateDirectory(System.IO.Path.GetDirectoryName(Backup)!);File.WriteAllText(Backup,JsonSerializer.Serialize(state));}
  k.SetValue("AutoGameModeEnabled",1,RegistryValueKind.DWord);k.SetValue("AllowAutoGameMode",1,RegistryValueKind.DWord);
 }
 private static Entry Read(RegistryKey k,string n){var v=k.GetValue(n);var kind=v is null?RegistryValueKind.DWord:k.GetValueKind(n);return new(v is not null,v?.ToString(),kind);}
 public static void Restore()
 {
  if(!File.Exists(Backup))return;var s=JsonSerializer.Deserialize<State>(File.ReadAllText(Backup));if(s is null)return;
  using var k=Registry.CurrentUser.CreateSubKey(PathKey,true);Put(k,"AutoGameModeEnabled",s.Auto);Put(k,"AllowAutoGameMode",s.Allow);File.Delete(Backup);
 }
 private static void Put(RegistryKey k,string n,Entry e){if(!e.Exists){k.DeleteValue(n,false);return;}object v=e.Value??"";if(e.Kind==RegistryValueKind.DWord&&int.TryParse(e.Value,out var i))v=i;else if(e.Kind==RegistryValueKind.QWord&&long.TryParse(e.Value,out var l))v=l;k.SetValue(n,v,e.Kind);}
}

public static class Startup
{
 private const string RunKey=@"Software\Microsoft\Windows\CurrentVersion\Run";
 private const string Prefix="GameReady.Disabled.";
 public sealed record Entry(string Name,string Command,bool Disabled);
 public static List<Entry> Get(){using var k=Registry.CurrentUser.OpenSubKey(RunKey);if(k is null)return new();return k.GetValueNames().Select(n=>new Entry(n,k.GetValue(n)?.ToString()??"",n.StartsWith(Prefix,StringComparison.OrdinalIgnoreCase))).OrderBy(x=>x.Disabled).ThenBy(x=>x.Name).ToList();}
 public static void Disable(string name){using var k=Registry.CurrentUser.OpenSubKey(RunKey,true)??Registry.CurrentUser.CreateSubKey(RunKey);if(name.StartsWith(Prefix,StringComparison.OrdinalIgnoreCase))return;var v=k.GetValue(name)??throw new InvalidOperationException("Startup entry no longer exists.");k.SetValue(Prefix+name,v);k.DeleteValue(name,false);AppLog.Info("Disabled current-user startup item "+name);}
 public static void RestoreAll(){using var k=Registry.CurrentUser.OpenSubKey(RunKey,true);if(k is null)return;foreach(var n in k.GetValueNames().Where(n=>n.StartsWith(Prefix,StringComparison.OrdinalIgnoreCase)).ToArray()){var original=n[Prefix.Length..];var value=k.GetValue(n);if(value is not null&&k.GetValue(original) is null){k.SetValue(original,value);k.DeleteValue(n,false);}}}
}

public sealed class AppInstaller
{
 public static List<PackageItem> Packages(string gpu)
 {
  var p=new List<PackageItem>{
   new(){Name="Steam",Id="Valve.Steam",Description="PC game library"},
   new(){Name="Epic Games Launcher",Id="EpicGames.EpicGamesLauncher",Description="PC game library"},
   new(){Name="Discord",Id="Discord.Discord",Description="Voice and community chat"},
   new(){Name="WinRAR",Id="RARLab.WinRAR",Description="Archive utility (requested package ID)"},
   new(){Name="OBS Studio",Id="OBSProject.OBSStudio",Description="Recording and streaming"},
   new(){Name="Microsoft PowerToys",Id="Microsoft.PowerToys",Description="Windows productivity tools"},
   new(){Name="MSI Afterburner",Id="Guru3D.Afterburner",Description="GPU monitoring"},
   new(){Name="DirectX End-User Runtime",Id="Microsoft.DirectX",Description="Legacy DirectX components for older games"},
   new(){Name="HWiNFO64",Id="REALiX.HWiNFO",Description="Hardware monitoring"},
   new(){Name="CrystalDiskInfo",Id="CrystalDewWorld.CrystalDiskInfo",Description="Drive health"},
   new(){Name="Visual C++ 2015–2022 x64 Runtime",Id="Microsoft.VCRedist.2015+.x64",Description="Common 64-bit game runtime dependency"},
   new(){Name="Visual C++ 2015–2022 x86 Runtime",Id="Microsoft.VCRedist.2015+.x86",Description="32-bit game/runtime compatibility"},
   new(){Name=".NET Desktop Runtime 8",Id="Microsoft.DotNet.DesktopRuntime.8",Description="Desktop runtime"},
   new(){Name="VLC",Id="VideoLAN.VLC",Description="Media player"},
   new(){Name="Everything",Id="voidtools.Everything",Description="Fast file search"},
   new(){Name="Battle.net",Id="Blizzard.Battle.net",Description="Blizzard game launcher"},
   new(){Name="EA app",Id="ElectronicArts.EADesktop",Description="EA game launcher"},
   new(){Name="Ubisoft Connect",Id="Ubisoft.Connect",Description="Ubisoft game launcher"},
   new(){Name="GOG GALAXY",Id="GOG.Galaxy",Description="DRM-free game library client"},
   new(){Name="Playnite",Id="Playnite.Playnite",Description="Unified game library manager"},
   new(){Name="Mozilla Firefox",Id="Mozilla.Firefox",Description="Web browser"},
   new(){Name="Google Chrome",Id="Google.Chrome",Description="Web browser"},
   new(){Name="ShareX",Id="ShareX.ShareX",Description="Screenshots and screen capture"},
   new(){Name="Notepad++",Id="Notepad++.Notepad++",Description="Lightweight text editor"},
   new(){Name="Microsoft PowerShell 7",Id="Microsoft.PowerShell",Description="Modern command-line shell"},
   new(){Name="Git",Id="Git.Git",Description="Version control for developers"},
   new(){Name="HandBrake",Id="HandBrake.HandBrake",Description="Video transcoder"},
  };return p;
 }
 public async Task<RunResult> Install(PackageItem p,IProgress<string> progress){var check=await Runner.Run("winget",new[]{"list","--id",p.Id,"-e","--source","winget"});if(check.ExitCode==0&&check.Out.Contains(p.Id,StringComparison.OrdinalIgnoreCase)){progress.Report(p.Name+" is already installed — skipped.");InstallerHistoryService.Record("Install skipped",p.Name+" ("+p.Id+")",0,check.Out);return new(0,"Already installed; skipped.","");}progress.Report("Installing "+p.Name+"…");var r=await Runner.Run("winget",new[]{"install","--id",p.Id,"-e","--source","winget","--accept-source-agreements","--accept-package-agreements"});AppLog.Info($"winget install {p.Id}: {r.ExitCode}");InstallerHistoryService.Record("Install",p.Name+" ("+p.Id+")",r.ExitCode,r.Out+"\n"+r.Error);return r;}
 public async Task<RunResult> Upgrade(IProgress<string> progress){progress.Report("Running WinGet upgrade --all…");var before=await AppUpdates.List();var r=await Runner.Run("winget",new[]{"upgrade","--all","--accept-source-agreements","--accept-package-agreements"});AppLog.Info("winget upgrade --all: "+r.ExitCode);InstallerHistoryService.Record("Bulk upgrade","WinGet upgrade --all",r.ExitCode,r.Out+"\n"+r.Error);var left=(await AppUpdates.List()).Select(a=>a.Id).ToHashSet();foreach(var a in before)InstallerHistoryService.Record(left.Contains(a.Id)?"Update not applied":"Updated",a.Id+" "+a.Old+" → "+a.New,left.Contains(a.Id)?r.ExitCode:0,"");return r;}
 public async Task<string> Version(){var r=await Runner.Run("winget",new[]{"--version"});return r.ExitCode==0?r.Out.Trim():"WinGet unavailable";}
}

public sealed record ProcessEntry(int Id,string Name,string Title);
public static class UserProcesses
{
 private static readonly HashSet<string> Protected=new(StringComparer.OrdinalIgnoreCase){"System","Idle","Registry","smss","csrss","wininit","services","lsass","winlogon","svchost","dwm","fontdrvhost","spoolsv","audiodg","MsMpEng","NisSrv","SecurityHealthService","EasyAntiCheat","EasyAntiCheat_EOS","BEService","vgc","vgtray","FACEITService","NVDisplay.Container","RadeonSoftware"};
 public static List<ProcessEntry> Get()=>Process.GetProcesses().Select(p=>{try{return new ProcessEntry(p.Id,p.ProcessName,p.MainWindowTitle);}catch{return null;}}).Where(p=>p is not null&&!Protected.Contains(p.Name)&&!string.IsNullOrWhiteSpace(p.Title)).Cast<ProcessEntry>().OrderBy(p=>p.Name).ToList();
 public static void Close(int id){using var p=Process.GetProcessById(id);if(Protected.Contains(p.ProcessName)||p.MainWindowHandle==IntPtr.Zero)throw new InvalidOperationException("This process is protected or is not a visible user app.");p.CloseMainWindow();AppLog.Info("Requested graceful close for "+p.ProcessName);}
}

public sealed record NetworkReport(string Adapter,string Type,string Status,string Dns,string Ping);
public static class NetworkCheck
{
 public static async Task<NetworkReport> Run()
 {
  var n=NetworkInterface.GetAllNetworkInterfaces().FirstOrDefault(a=>a.OperationalStatus==OperationalStatus.Up&&a.NetworkInterfaceType!=NetworkInterfaceType.Loopback);
  if(n is null)return new("None","None","Disconnected","Unavailable","Unavailable");
  var dns=string.Join(", ",n.GetIPProperties().DnsAddresses.Select(a=>a.ToString()));var samples=new List<long>();
  try{using var p=new Ping();for(int i=0;i<4;i++){var r=await p.SendPingAsync("1.1.1.1",1500);if(r.Status==IPStatus.Success)samples.Add(r.RoundtripTime);}}catch(Exception e){return new(n.Name,n.NetworkInterfaceType.ToString(),n.OperationalStatus.ToString(),dns,e.Message);}
  return new(n.Name,n.NetworkInterfaceType.ToString(),n.OperationalStatus.ToString(),dns,samples.Count==0?"No ICMP replies":$"{samples.Average():0} ms avg; {4-samples.Count} lost");
 }
}

public static class SafeCleanup
{
 public static (int Deleted,int Skipped,long Bytes) Run()
 {
  var root=Path.GetFullPath(Path.GetTempPath());var cutoff=DateTime.UtcNow.AddDays(-7);int del=0,skip=0;long bytes=0;
  foreach(var f in Directory.EnumerateFiles(root,"*",SearchOption.TopDirectoryOnly)){try{var i=new FileInfo(f);if(i.LastWriteTimeUtc>cutoff){skip++;continue;}var len=i.Length;i.Delete();del++;bytes+=len;}catch{skip++;}}
  AppLog.Info($"Temp cleanup deleted={del}, skipped={skip}, bytes={bytes}");return(del,skip,bytes);
 }
}

public static class WindowsLinks
{
 public static void WindowsUpdate()=>Runner.Open("ms-settings:windowsupdate");
 public static void OptionalDrivers()=>Runner.Open("ms-settings:windowsupdate-optionalupdates");
 public static void UpdateHistory()=>Runner.Open("ms-settings:windowsupdate-history");
 public static void Graphics()=>Runner.Open("ms-settings:display-advancedgraphics");
 public static void Startup()=>Runner.Open("ms-settings:startupapps");
 public static void Nvidia()=>Runner.Open("https://www.nvidia.com/en-us/software/nvidia-app/");
 public static void Amd()=>Runner.Open("https://www.amd.com/en/support/download/drivers.html");
 public static void Intel()=>Runner.Open("https://www.intel.com/content/www/us/en/download-center/home.html");
 public static void DirectXLegacy()=>Runner.Open("https://www.microsoft.com/en-us/download/details.aspx?id=35");
}

public sealed class GameAutomation
{
 private readonly DispatcherTimer timer=new(){Interval=TimeSpan.FromSeconds(3)};
 private readonly SemaphoreSlim transitionGate=new(1,1);
 private string[] names=Array.Empty<string>();private bool wasRunning;
 public bool Enabled{get;private set;} public event Action<string>? Status;
 public GameAutomation(){timer.Tick+=(_,_)=>Check();}
 public void Start(string list){names=list.Split(',',StringSplitOptions.RemoveEmptyEntries|StringSplitOptions.TrimEntries).Select(Path.GetFileNameWithoutExtension).Where(x=>!string.IsNullOrWhiteSpace(x)).ToArray()!;if(names.Length==0)throw new InvalidOperationException("Enter one or more process names.");Enabled=true;wasRunning=false;timer.Start();Status?.Invoke("Watching: "+string.Join(", ",names));}
 public void Stop(){timer.Stop();Enabled=false;if(wasRunning){try{Restore().GetAwaiter().GetResult();}catch(Exception e){AppLog.Error("Game automation stop restore failed",e);Status?.Invoke("Restore issue: "+e.Message);}}wasRunning=false;Status?.Invoke("Automation stopped.");}
 private void Check(){if(!Enabled)return;bool active=Process.GetProcesses().Any(p=>{try{return names.Contains(p.ProcessName,StringComparer.OrdinalIgnoreCase);}catch{return false;}});if(active&&!wasRunning){wasRunning=true;_=Activate();}else if(!active&&wasRunning){wasRunning=false;_=Restore();}}
 private async Task Activate()
 {
  await transitionGate.WaitAsync();
  try
  {
   await PowerPlans.Activate();GameModeSettings.Enable();GamingSession.CloseSelected();
   Status?.Invoke("Game detected — performance profile active.");
  }
  catch(Exception e)
  {
   AppLog.Error("Game automation activate failed",e);
   try{await PowerPlans.Restore();}catch(Exception restoreError){AppLog.Error("Partial activation rollback failed",restoreError);}
   Status?.Invoke("Activation issue: "+e.Message);
  }
  finally{transitionGate.Release();}
 }
 private async Task Restore()
 {
  await transitionGate.WaitAsync();
  try
  {
   var errors=new List<string>();
   try{await PowerPlans.Restore();}catch(Exception e){errors.Add("Power plan: "+e.Message);AppLog.Error("Game automation power restore failed",e);}
   try{GameModeSettings.Restore();}catch(Exception e){errors.Add("Game Mode: "+e.Message);AppLog.Error("Game automation Game Mode restore failed",e);}
   try{GamingSession.ReopenClosed();}catch(Exception e){errors.Add("Reopen apps: "+e.Message);}
   Status?.Invoke(errors.Count==0?"Game closed — saved settings restored.":"Restore issues: "+string.Join(" | ",errors));
  }
  finally{transitionGate.Release();}
 }
}
