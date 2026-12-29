using System.Diagnostics;
using System.IO;
using System.Management;
using System.Text.Json;
using System.Windows;
using Microsoft.Win32;
using GameReady.Services;

namespace GameReady
{
 public partial class MainWindow
 {
  private static readonly string AutoCheckFile=Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),"GameReady","auto-check.flag");

  private void ToggleAutoCheck(object s,RoutedEventArgs e)
  {
   try
   {
    Directory.CreateDirectory(Path.GetDirectoryName(AutoCheckFile)!);
    if(AutoCheckBox.IsChecked==true)File.WriteAllText(AutoCheckFile,"on");else File.Delete(AutoCheckFile);
   }
   catch(Exception ex){AppLog.Warn("Could not save setting: "+ex.Message);}
  }
  private async Task RunAutoCheck()
  {
   AutoCheckBox.IsChecked=File.Exists(AutoCheckFile);
   if(AutoCheckBox.IsChecked!=true)return;
   try
   {
    PendingUpdateStatus.Text="Checking for updates…";
    var windows=await WindowsUpdateService.ScanAsync(false);
    var apps=await Runner.Run("winget",new[]{"upgrade","--accept-source-agreements"});
    PendingUpdateStatus.Text=$"{windows.Count} Windows update(s) found. App updates are listed on the Updates page.";
    UpdateOutput.Text=apps.Out;
   }
   catch(Exception ex){PendingUpdateStatus.Text="Automatic check failed: "+ex.Message;}
  }
  private void ShowUpdateHistory(object s,RoutedEventArgs e)
  {
   try
   {
    dynamic session=Activator.CreateInstance(Type.GetTypeFromProgID("Microsoft.Update.Session")!)!;
    dynamic searcher=session.CreateUpdateSearcher();
    int total=searcher.GetTotalHistoryCount();
    var rows=new List<string>();
    if(total>0)foreach(dynamic h in searcher.QueryHistory(0,Math.Min(total,50)))
    {
     int code=h.ResultCode;
     string status=code==2?"Succeeded":code==3?"Succeeded with errors":code==4?"Failed":code==5?"Cancelled":"In progress";
     rows.Add($"{((DateTime)h.Date).ToLocalTime():g} | {status} | {h.Title}");
    }
    WindowsUpdateList.ItemsSource=rows;
   }
   catch(Exception ex){UpdateOutput.Text="History unavailable: "+ex.Message;}
  }
  private void ShowChipsetDrivers(object s,RoutedEventArgs e)
  {
   try
   {
    using var q=new ManagementObjectSearcher("SELECT DeviceName, DriverVersion, Manufacturer FROM Win32_PnPSignedDriver WHERE DeviceClass='SYSTEM'");
    var rows=q.Get().Cast<ManagementObject>()
     .Select(m=>(Name:m["DeviceName"]?.ToString()??"",Version:m["DriverVersion"]?.ToString()??"",Maker:m["Manufacturer"]?.ToString()??""))
     .Where(d=>(d.Maker.Contains("Intel")||d.Maker.Contains("AMD")||d.Maker.Contains("Advanced Micro"))&&new[]{"SMBus","Chipset","GPIO","PSP","Management Engine","LPC"}.Any(k=>d.Name.Contains(k,StringComparison.OrdinalIgnoreCase)))
     .Select(d=>$"{d.Name} | v{d.Version}").ToList();
    DriverInventoryList.ItemsSource=rows.Count>0?rows:new List<string>{"No chipset devices with a vendor driver were found."};
   }
   catch(Exception ex){MessageBox.Show(ex.Message);}
  }
  private async void ToggleHags(object s,RoutedEventArgs e)
  {
   const string key=@"SYSTEM\CurrentControlSet\Control\GraphicsDrivers";
   try
   {
    using var k=Registry.LocalMachine.OpenSubKey(key);
    if(k?.GetValue("HwSchMode") is not int mode){MessageBox.Show("Windows does not report a GPU scheduling setting on this PC. Use Windows Graphics settings.");return;}
    int next=mode==2?1:2;
    if(MessageBox.Show($"Turn hardware-accelerated GPU scheduling {(next==2?"on":"off")}? It takes effect after a restart. Use this button again to switch back.","GPU scheduling",MessageBoxButton.YesNo)!=MessageBoxResult.Yes)return;
    using var p=Process.Start(new ProcessStartInfo("reg.exe",$"add \"HKLM\\{key}\" /v HwSchMode /t REG_DWORD /d {next} /f"){UseShellExecute=true,Verb="runas"})!;
    await p.WaitForExitAsync();
    PerformanceOutput.Text=p.ExitCode==0?"Saved. Restart when convenient.":"The setting was not changed.";
   }
   catch(Exception ex){PerformanceOutput.Text="GPU scheduling not changed: "+ex.Message;}
  }
 }
}

namespace GameReady.Services
{
 // The same per-user values that Windows Graphics settings writes. Originals are saved first.
 public static class GraphicsPreferences
 {
  private const string Key=@"Software\Microsoft\DirectX\UserGpuPreferences";
  private const string Global="DirectXUserGlobalSettings";
  private static readonly string Backup=Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),"GameReady","graphics-backup.json");

  private static Dictionary<string,string?> Load()=>File.Exists(Backup)?JsonSerializer.Deserialize<Dictionary<string,string?>>(File.ReadAllText(Backup))??new():new();
  private static void Set(string name,string value)
  {
   using var k=Registry.CurrentUser.CreateSubKey(Key);
   var saved=Load();
   if(!saved.ContainsKey(name)){saved[name]=k.GetValue(name) as string;Directory.CreateDirectory(Path.GetDirectoryName(Backup)!);File.WriteAllText(Backup,JsonSerializer.Serialize(saved));}
   k.SetValue(name,value);
  }
  public static void HighPerformance(string exe)=>Set(exe,"GpuPreference=2;");
  public static void EnableGlobal()
  {
   using var k=Registry.CurrentUser.CreateSubKey(Key);
   var parts=(k.GetValue(Global) as string??"").Split(';',StringSplitOptions.RemoveEmptyEntries).Where(x=>x.Contains('=')).ToDictionary(x=>x.Split('=')[0],x=>x.Split('=')[1]);
   parts["VRROptimizeEnable"]="1";
   if(Environment.OSVersion.Version.Build>=22000)parts["SwapEffectUpgradeEnable"]="1";
   Set(Global,string.Concat(parts.Select(x=>$"{x.Key}={x.Value};")));
  }
  public static void Restore()
  {
   if(!File.Exists(Backup))return;
   using var k=Registry.CurrentUser.CreateSubKey(Key);
   foreach(var (name,value) in Load())if(value is null)k.DeleteValue(name,false);else k.SetValue(name,value);
   File.Delete(Backup);
  }
 }
}
