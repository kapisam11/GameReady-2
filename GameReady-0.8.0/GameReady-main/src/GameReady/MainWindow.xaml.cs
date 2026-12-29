using System.Diagnostics;
using System.Globalization;
using Microsoft.Win32;
using System.Windows.Media;
using System.Windows.Shapes;
using System.Windows;
using GameReady.Models;
using GameReady.Services;

namespace GameReady;

public partial class MainWindow : Window
{
 private readonly SystemInfoService info=new();
 private readonly AppInstaller installer=new();
 private readonly GameAutomation automation=new();
 private List<PackageItem> packages=new();
 private readonly System.Windows.Threading.DispatcherTimer monitorTimer=new(){Interval=TimeSpan.FromSeconds(5)};
 private bool monitorBusy;
 private readonly Queue<double> cpuHistory=new();
 private readonly Queue<double> gpuHistory=new();
 private IReadOnlyList<WindowsUpdateItem> foundWindowsUpdates=Array.Empty<WindowsUpdateItem>();

 public MainWindow()
 {
  InitializeComponent();LogPath.Text=AppLog.FilePath;
  automation.Status+=s=>Dispatcher.Invoke(()=>AutomationStatus.Text=s);
  monitorTimer.Tick+=async(_,_)=>await RefreshTelemetry();
  Loaded+=async(_,_)=>{await Scan();await CheckWinget();RefreshStartupList();RefreshStartupFolderList();RefreshProcessList();GameGraphicsList.ItemsSource=GameGraphicsProfileService.GetSaved();RefreshInstallerHistoryList();await RefreshMaintenanceStatus();monitorTimer.Start();await ResumeSetup();await RunAutoCheck();};
  Closing+=(_,_)=>{monitorTimer.Stop();if(automation.Enabled)automation.Stop();};
 }
 private void Navigate(object sender,RoutedEventArgs e)
 {
  if(sender is not System.Windows.Controls.Button b||!int.TryParse(b.Tag?.ToString(),out var i))return;
  Tabs.SelectedIndex=i;string[] names={"Dashboard","PC Setup","Updates","Drivers","Performance","Startup Manager","Background Apps","Gaming Automation","Settings & Logs"};PageTitle.Text=names[i];PageSubtitle.Text=i==0?"Your PC at a glance":"Windows gaming PC tools";
  if(i==5)RefreshStartupList();if(i==6)RefreshProcessList();
 }
 private async Task RefreshTelemetry()
 {
  if(monitorBusy||!IsLoaded||!IsVisible)return;monitorBusy=true;
  try
  {
   var m=await Task.Run(info.ScanMetrics);
   CpuStats.Text=$"Usage: {m.CpuUsage} · Clock: {m.CpuClock} · Temperature: {m.CpuTemp}";
   GpuStats.Text=$"Usage: {m.GpuUsage} · Temperature: {m.GpuTemp}";
   Ram.Text=m.Ram;
   var nv=await NvidiaSensors.Read();if(nv is not null)GpuStats.Text=nv.Value.Text;
   AddHistory(cpuHistory,Percent(m.CpuUsage));AddHistory(gpuHistory,Percent(m.GpuUsage));DrawPerformanceChart();
  }
  catch(Exception ex){AppLog.Warn("Live telemetry refresh failed: "+ex.Message);}
  finally{monitorBusy=false;}
 }
 private static double Percent(string value)
 {
  var part=value.Split('%')[0].Trim();
  return double.TryParse(part,NumberStyles.Float,CultureInfo.InvariantCulture,out var number)?Math.Clamp(number,0,100):double.NaN;
 }
 private static void AddHistory(Queue<double> history,double value)
 {
  if(!double.IsFinite(value))return;history.Enqueue(value);while(history.Count>60)history.Dequeue();
 }
 private void DrawPerformanceChart()
 {
  if(PerformanceChart.ActualWidth<10||PerformanceChart.ActualHeight<10)return;
  PerformanceChart.Children.Clear();double w=PerformanceChart.ActualWidth,h=PerformanceChart.ActualHeight;
  for(int i=1;i<4;i++){var line=new System.Windows.Shapes.Line{X1=0,X2=w,Y1=h*i/4,Y2=h*i/4,Stroke=new SolidColorBrush(Color.FromRgb(45,57,75)),StrokeThickness=1};PerformanceChart.Children.Add(line);}
  DrawSeries(cpuHistory,Brushes.MediumPurple,w,h);DrawSeries(gpuHistory,Brushes.MediumTurquoise,w,h);
 }
 private void DrawSeries(IEnumerable<double> values,Brush brush,double width,double height)
 {
  var data=values.ToArray();if(data.Length<2)return;var line=new Polyline{Stroke=brush,StrokeThickness=2,SnapsToDevicePixels=true};
  for(int i=0;i<data.Length;i++)line.Points.Add(new Point((width-4)*i/Math.Max(1,data.Length-1),height-4-(data[i]/100d)*(height-8)));
  PerformanceChart.Children.Add(line);
 }
 private async Task Scan()
 {
  try
  {
   OverallStatus.Text="Scanning hardware…";var s=await Task.Run(info.Scan);
   Cpu.Text=s.Cpu;CpuStats.Text=$"Usage: {s.CpuUsage} · Clock: {s.CpuClock} · Temperature: {s.CpuTemp}";
   Gpu.Text=s.Gpu;GpuStats.Text=$"Usage: {s.GpuUsage} · Temperature: {s.GpuTemp}";
   Ram.Text=s.Ram;Board.Text=s.Board;Bios.Text="BIOS: "+s.Bios;Windows.Text=s.Windows;Driver.Text="GPU driver: "+s.Driver;DriverDetails.Text=$"{s.Gpu}\nDriver version: {s.Driver}\nNo universal safe chipset-driver version query is available.";
   Power.Text=s.PowerPlan;Network.Text=s.Network;Storage.Text=s.Storage;OverallStatus.Text="System scan complete";LastScan.Text=$"Checked {s.CheckedAt:G} · {s.StartupCount} current-user startup entries";
   packages=AppInstaller.Packages(s.Gpu);PackageList.ItemsSource=packages;AppLog.Info("Hardware scan complete.");
  }
  catch(Exception e){OverallStatus.Text="Some hardware information unavailable";AppLog.Error("Hardware scan failed",e);}
 }
 private async Task CheckWinget(){try{WingetStatus.Text="WinGet: "+await installer.Version();}catch(Exception e){WingetStatus.Text="WinGet unavailable. Install/update App Installer from Microsoft Store. "+e.Message;}}
 private async void RefreshDashboard(object s,RoutedEventArgs e)=>await Scan();
 private async void InstallPackages(object s,RoutedEventArgs e)
 {
  var selected=packages.Where(p=>p.IsSelected).ToList();if(selected.Count==0){SetupOutput.Text="Select at least one package.";return;}
  if(MessageBox.Show($"Install {selected.Count} selected package(s) using WinGet? Installer prompts may appear.","Confirm PC setup",MessageBoxButton.YesNo,MessageBoxImage.Question)!=MessageBoxResult.Yes)return;
  Busy(true);var failures=new List<string>();
  try{foreach(var p in selected){try{var r=await installer.Install(p,new Progress<string>(v=>SetupOutput.Text=v));if(r.ExitCode!=0)failures.Add($"{p.Name} (exit {r.ExitCode}): {r.Error}");}catch(Exception ex){failures.Add(p.Name+": "+ex.Message);}}
   RefreshInstallerHistoryList();SetupOutput.Text=failures.Count==0?$"Finished processing {selected.Count} package(s). Review any app-specific installer prompts.":"Finished with issues:\n"+string.Join("\n",failures);
  }finally{Busy(false);}
 }
 private void SelectAll(object s,RoutedEventArgs e){foreach(var p in packages)p.IsSelected=true;PackageList.Items.Refresh();}
 private void SelectNone(object s,RoutedEventArgs e){foreach(var p in packages)p.IsSelected=false;PackageList.Items.Refresh();}
 private async void MaxPerformance(object s,RoutedEventArgs e)
 {
  if(MessageBox.Show("Activate Ultimate Performance if supported and enable current-user Game Mode preferences? The original values are backed up for restoration.","Confirm performance profile",MessageBoxButton.YesNo,MessageBoxImage.Question)!=MessageBoxResult.Yes)return;
  Busy(true);try{await PowerPlans.Activate();GameModeSettings.Enable();GamingSession.CloseSelected();GraphicsPreferences.EnableGlobal();RefreshRate.OfferMaximum();PerformanceOutput.Text="Profile activated. Original power plan and Game Mode values backed up. No overclock, voltage, fan or service changes were made.";AppLog.Info("Max Performance activated.");await Scan();}
  catch(Exception ex){PerformanceOutput.Text="Could not fully activate: "+ex.Message;AppLog.Error("Performance activation failed",ex);}finally{Busy(false);}
 }
 private async void RestoreNormal(object s,RoutedEventArgs e)
 {
  if(MessageBox.Show("Restore the saved power plan and Game Mode values, and re-enable startup entries previously disabled by GameReady? App/Windows updates will not be undone.","Restore normal mode",MessageBoxButton.YesNo,MessageBoxImage.Warning)!=MessageBoxResult.Yes)return;
  Busy(true);var result=new List<string>();
  try{try{await PowerPlans.Restore();result.Add("Original power plan restored (if a backup existed).");}catch(Exception ex){result.Add("Power plan: "+ex.Message);}
   try{GameModeSettings.Restore();result.Add("Game Mode values restored (if a backup existed).");}catch(Exception ex){result.Add("Game Mode: "+ex.Message);}
   try{RefreshRate.Restore();GamingSession.ReopenClosed();result.Add("Display mode reset and closed apps reopened where possible.");}catch(Exception ex){result.Add("Apps/display: "+ex.Message);}
   try{GraphicsPreferences.Restore();result.Add("Graphics preferences restored.");}catch(Exception ex){result.Add("Graphics: "+ex.Message);}
   try{Startup.RestoreAll();StartupFolderService.RestoreAll();result.Add("GameReady-disabled registry and Startup folder entries restored where possible.");}catch(Exception ex){result.Add("Startup: "+ex.Message);}
   PerformanceOutput.Text=string.Join("\n",result);AppLog.Info("Restore Normal Mode: "+string.Join(" | ",result));await Scan();RefreshStartupList();RefreshStartupFolderList();
  }finally{Busy(false);}
 }
 private async void UpgradeApps(object s,RoutedEventArgs e)
 {
  if(MessageBox.Show("Run WinGet upgrade --all for WinGet-managed packages? Review installer prompts.","Confirm application updates",MessageBoxButton.YesNo,MessageBoxImage.Question)!=MessageBoxResult.Yes)return;
  Busy(true);try{var r=await installer.Upgrade(new Progress<string>(v=>UpdateOutput.Text=v));UpdateOutput.Text=$"WinGet exit code: {r.ExitCode}\n{r.Out}\n{r.Error}";RefreshInstallerHistoryList();}catch(Exception ex){UpdateOutput.Text=ex.Message;AppLog.Error("WinGet upgrade failed",ex);}finally{Busy(false);}
 }
 private async void ScanWindowsUpdates(object s,RoutedEventArgs e)
 {
  Busy(true);UpdateOutput.Text="Contacting Windows Update…";
  try
  {
   foundWindowsUpdates=await WindowsUpdateService.ScanAsync(IncludeDriverUpdates.IsChecked==true);
   WindowsUpdateList.ItemsSource=foundWindowsUpdates.Select(u=>$"[{u.Kind}] {u.Title} — {u.Details}").ToList();
   UpdateOutput.Text=foundWindowsUpdates.Count==0?"No applicable updates were returned by Windows Update.":$"Found {foundWindowsUpdates.Count} applicable update(s). Review the list before installing.";
   PendingUpdateStatus.Text=foundWindowsUpdates.Count==0?"No applicable updates found.":$"{foundWindowsUpdates.Count} update(s) found; open Updates to review.";
   AppLog.Info("Windows Update scan complete: "+foundWindowsUpdates.Count+" update(s).");
  }
  catch(Exception ex){UpdateOutput.Text="Windows Update scan failed: "+ex.Message;AppLog.Error("Windows Update scan failed",ex);}
  finally{Busy(false);}
 }
 private async void InstallWindowsUpdates(object s,RoutedEventArgs e)
 {
  bool includeDrivers=IncludeDriverUpdates.IsChecked==true;
  if(foundWindowsUpdates.Count==0){UpdateOutput.Text="Scan for updates first.";return;}
  if(!IsAdmin()){UpdateOutput.Text="Installing updates needs administrator rights. Close GameReady, right-click it and choose Run as administrator.";return;}
  string preview=string.Join("\n",foundWindowsUpdates.Take(8).Select(u=>$"• [{u.Kind}] {u.Title}"));
  if(foundWindowsUpdates.Count>8)preview+=$"\n…and {foundWindowsUpdates.Count-8} more.";
  string warning=includeDrivers?"\n\nDriver updates are included. Review device names carefully; manufacturer-specific packages may be preferable.":"";
  if(MessageBox.Show($"Download and install {foundWindowsUpdates.Count} update(s)?\n\n{preview}{warning}\n\nWindows may request a restart later, but GameReady will not restart the PC.","Confirm Windows updates",MessageBoxButton.YesNo,MessageBoxImage.Warning)!=MessageBoxResult.Yes)return;
  Busy(true);UpdateOutput.Text="Downloading and installing updates…";
  try
  {
   var report=await WindowsUpdateService.InstallAsync(includeDrivers);
   UpdateOutput.Text=report.Summary+"\n"+string.Join("\n",report.Results)+(report.RebootRequired?"\n\nA restart is required to finish some updates. Save your work and restart when convenient.":"");
   if(report.RebootRequired)MessageBox.Show("Windows Update reports that a restart is required. GameReady has not restarted your PC.","Restart required",MessageBoxButton.OK,MessageBoxImage.Information);
   foundWindowsUpdates=Array.Empty<WindowsUpdateItem>();WindowsUpdateList.ItemsSource=null;PendingUpdateStatus.Text=report.RebootRequired?"Updates installed; restart required.":"Update installation attempted; rescan to verify remaining updates.";
  }
  catch(Exception ex){UpdateOutput.Text="Windows Update installation failed: "+ex.Message;AppLog.Error("Windows Update installation failed",ex);}
  finally{Busy(false);}
 }
 private async void RefreshDriverInventory(object s,RoutedEventArgs e)
 {
  try
  {
   DriverInventoryList.ItemsSource=await Task.Run(()=>HardwareDiagnosticsService.GetDriverInventory()
    .Select(d=>$"[{d.Class}] {d.Device} | {d.Provider} | v{d.Version} | {d.Date} | {d.Inf}").ToList());
  }
  catch(Exception ex){DriverInventoryList.ItemsSource=new[]{ "Driver inventory unavailable: "+ex.Message };AppLog.Warn("Driver inventory failed: "+ex.Message);}
 }
 private async void CheckStorageDiagnostics(object s,RoutedEventArgs e)
 {
  StorageDiagnostics.Text="Checking Windows storage health provider and TRIM configuration…";
  try{StorageDiagnostics.Text=await HardwareDiagnosticsService.GetStorageDiagnosticsAsync();AppLog.Info("Storage diagnostics completed.");}
  catch(Exception ex){StorageDiagnostics.Text="Storage diagnostics unavailable: "+ex.Message;AppLog.Warn("Storage diagnostics failed: "+ex.Message);}
 }
 private void OpenOptimizeDrives(object s,RoutedEventArgs e){try{Runner.Open("dfrgui.exe");}catch(Exception ex){MessageBox.Show(ex.Message);}}
 private void OpenWindowsUpdate(object s,RoutedEventArgs e)=>WindowsLinks.WindowsUpdate();
 private void OpenUpdateHistory(object s,RoutedEventArgs e)=>WindowsLinks.UpdateHistory();
 private void OpenOptionalDrivers(object s,RoutedEventArgs e)=>WindowsLinks.OptionalDrivers();
 private void OpenGraphics(object s,RoutedEventArgs e)=>WindowsLinks.Graphics();
 private void OpenNvidia(object s,RoutedEventArgs e)=>WindowsLinks.Nvidia();
 private void OpenAmd(object s,RoutedEventArgs e)=>WindowsLinks.Amd();
 private void OpenIntel(object s,RoutedEventArgs e)=>WindowsLinks.Intel();
 private void OpenDirectX(object s,RoutedEventArgs e)=>WindowsLinks.DirectXLegacy();
 private void OpenStartupSettings(object s,RoutedEventArgs e)=>WindowsLinks.Startup();
 private void OpenStoreUpdates(object s,RoutedEventArgs e){try{Runner.Open("ms-windows-store://downloadsandupdates");}catch(Exception ex){MessageBox.Show(ex.Message);}}
 private void OpenTaskScheduler(object s,RoutedEventArgs e){try{Runner.Open("taskschd.msc");}catch(Exception ex){MessageBox.Show(ex.Message);}}
 private async void RefreshScheduledTasks(object s,RoutedEventArgs e)
 {
  ScheduledTaskList.ItemsSource=new[]{"Reading scheduled tasks…"};
  try{ScheduledTaskList.ItemsSource=await ScheduledTaskInventoryService.GetUserAndThirdPartyTasksAsync();}
  catch(Exception ex){ScheduledTaskList.ItemsSource=new[]{"Task inventory unavailable: "+ex.Message};AppLog.Warn("Scheduled task inventory failed: "+ex.Message);}
 }
 private void RefreshStartupFolderList()
 {
  try{StartupFolderList.ItemsSource=StartupFolderService.Get().Select(x=>$"{x.Scope} | {x.Name} | {x.Path}").ToList();}
  catch(Exception ex){StartupFolderList.ItemsSource=new[]{"Could not read Startup folders: "+ex.Message};}
 }
 private void DisableStartupFolder(object s,RoutedEventArgs e)
 {
  var selected=StartupFolderList.SelectedItems.Cast<string>().ToList();
  var eligible=selected.Where(x=>x.StartsWith("Current user | ",StringComparison.Ordinal)).ToList();
  if(eligible.Count==0){MessageBox.Show("Select one or more entries marked Current user. All-users entries are read-only.");return;}
  if(MessageBox.Show($"Move {eligible.Count} current-user Startup item(s) to the GameReady backup folder? This is reversible.","Confirm startup folder change",MessageBoxButton.YesNo,MessageBoxImage.Warning)!=MessageBoxResult.Yes)return;
  foreach(var row in eligible){var parts=row.Split(" | ",3);if(parts.Length==3)try{StartupFolderService.DisableCurrentUser(parts[2]);}catch(Exception ex){AppLog.Error("Startup folder disable failed",ex);}}
  RefreshStartupFolderList();
 }
 private void RestoreStartupFolder(object s,RoutedEventArgs e)
 {
  try{StartupFolderService.RestoreAll();RefreshStartupFolderList();}catch(Exception ex){MessageBox.Show(ex.Message);}
 }
 private async Task RefreshMaintenanceStatus()
 {
  try{MaintenanceStatus.Text=await MaintenanceService.StatusAsync();}catch(Exception ex){MaintenanceStatus.Text="Schedule status unavailable: "+ex.Message;}
 }
 private async void ScheduleMaintenance(object s,RoutedEventArgs e)
 {
  if(MessageBox.Show("Schedule a weekly cleanup every Sunday at 03:00? It runs only while you are signed in and only deletes files older than seven days directly inside your user TEMP folder.","Confirm weekly maintenance",MessageBoxButton.YesNo,MessageBoxImage.Warning)!=MessageBoxResult.Yes)return;
  try{MaintenanceStatus.Text=await MaintenanceService.ScheduleWeeklyAsync();}catch(Exception ex){MaintenanceStatus.Text=ex.Message;AppLog.Error("Maintenance scheduling failed",ex);}
 }
 private async void RemoveMaintenanceSchedule(object s,RoutedEventArgs e)
 {
  try{MaintenanceStatus.Text=await MaintenanceService.RemoveScheduleAsync();}catch(Exception ex){MaintenanceStatus.Text=ex.Message;AppLog.Error("Maintenance schedule removal failed",ex);}
 }
 private async void CreateRestorePoint(object s,RoutedEventArgs e)
 {
  if(MessageBox.Show("Windows will ask for administrator approval. Create a System Restore point named 'GameReady before maintenance'? System Protection must be enabled. No settings are changed by this action.","Create restore point",MessageBoxButton.YesNo,MessageBoxImage.Warning)!=MessageBoxResult.Yes)return;
  try{PerformanceOutput.Text="Waiting for Windows restore point operation…";PerformanceOutput.Text=await RestorePointService.CreateAsync();}
  catch(Exception ex){PerformanceOutput.Text="Restore point was not confirmed: "+ex.Message;AppLog.Error("Restore point creation failed",ex);}
 }
 private void CheckDisplayDiagnostics(object s,RoutedEventArgs e)
 {
  try{DisplaySummary.Text=DisplayDiagnosticsService.GetSummary();}catch(Exception ex){DisplaySummary.Text=ex.Message;}
 }
 private void SelectGameForGraphics(object s,RoutedEventArgs e)
 {
  var dialog=new OpenFileDialog{Title="Choose a game executable",Filter="Windows applications (*.exe)|*.exe",CheckFileExists=true};
  if(dialog.ShowDialog(this)!=true)return;
  try
  {
   GameGraphicsProfileService.Add(dialog.FileName);
   if(MessageBox.Show("Use the high-performance GPU for this game? Restore Normal Mode undoes it.","GPU preference",MessageBoxButton.YesNo)==MessageBoxResult.Yes)GraphicsPreferences.HighPerformance(dialog.FileName);GameGraphicsPathRefresh();
   GameExecutablePath.Text=dialog.FileName;
   WindowsLinks.Graphics();
   MessageBox.Show("Windows Graphics settings has opened. Find the selected game in the app list (add it as a Desktop app and browse to the executable if needed), then choose the GPU preference supported by your PC. GameReady does not force a preference through undocumented registry settings.","Per-game graphics preference",MessageBoxButton.OK,MessageBoxImage.Information);
  }
  catch(Exception ex){MessageBox.Show("Could not save game selection: "+ex.Message);}
 }
 private void GameGraphicsPathRefresh()=>GameGraphicsList.ItemsSource=GameGraphicsProfileService.GetSaved();

 private void RefreshStartup(object s,RoutedEventArgs e){RefreshStartupList();RefreshStartupFolderList();}
 private void RefreshStartupList(object? s=null,RoutedEventArgs? e=null)
 {
  try{StartupList.ItemsSource=Startup.Get().Select(x=>$"{(x.Disabled?"[DISABLED] ":"")}{x.Name}  |  {x.Command}").ToList();}
  catch(Exception ex){MessageBox.Show("Could not read startup entries: "+ex.Message);}
 }
 private void DisableStartup(object s,RoutedEventArgs e)
 {
  var selected=StartupList.SelectedItems.Cast<string>().ToList();if(selected.Count==0)return;
  if(MessageBox.Show($"Disable {selected.Count} selected current-user startup item(s)? They will be retained for restoration.","Confirm startup change",MessageBoxButton.YesNo,MessageBoxImage.Warning)!=MessageBoxResult.Yes)return;
  foreach(var row in selected){if(row.StartsWith("[DISABLED]"))continue;var name=row.Split("  |  ",2)[0];try{Startup.Disable(name);}catch(Exception ex){AppLog.Error("Startup disable failed",ex);}}
  RefreshStartupList();RefreshStartupFolderList();
 }
 private void RestoreStartup(object s,RoutedEventArgs e){try{Startup.RestoreAll();StartupFolderService.RestoreAll();RefreshStartupList();RefreshStartupFolderList();}catch(Exception ex){MessageBox.Show(ex.Message);}}
 private void RefreshProcesses(object s,RoutedEventArgs e)=>RefreshProcessList();
 private void RefreshProcessList(){try{ProcessList.ItemsSource=UserProcesses.Get().Select(p=>$"{p.Id} | {p.Name} | {p.Title}").ToList();}catch(Exception ex){MessageBox.Show(ex.Message);}}
 private void CloseProcesses(object s,RoutedEventArgs e)
 {
  var selected=ProcessList.SelectedItems.Cast<string>().ToList();if(selected.Count==0)return;
  if(MessageBox.Show($"Request a normal close for {selected.Count} selected app(s)? Save work first.","Close apps",MessageBoxButton.YesNo,MessageBoxImage.Warning)!=MessageBoxResult.Yes)return;
  foreach(var row in selected){if(int.TryParse(row.Split('|')[0].Trim(),out var id))try{UserProcesses.Close(id);}catch(Exception ex){AppLog.Warn("Close request failed: "+ex.Message);}}
  RefreshProcessList();
 }
 private void SaveAutoClose(object s,RoutedEventArgs e)
 {
  var names=ProcessList.SelectedItems.Cast<string>().Select(r=>r.Split('|')[1].Trim()).ToList();
  GamingSession.SaveAutoClose(names);
  MessageBox.Show(names.Count==0?"Auto-close list cleared.":"These apps will be asked to close when gaming mode starts: "+string.Join(", ",names));
 }
 private void StartAutomation(object s,RoutedEventArgs e){try{automation.Start(GameNames.Text);AutomationStatus.Text="Automation enabled.";}catch(Exception ex){AutomationStatus.Text=ex.Message;}}
 private void StopAutomation(object s,RoutedEventArgs e)=>automation.Stop();
 private void CleanupTemp(object s,RoutedEventArgs e)
 {
  if(MessageBox.Show("Delete files older than seven days directly inside your user TEMP folder? Files in use are skipped. No folders or personal files are removed.","Confirm temp cleanup",MessageBoxButton.YesNo,MessageBoxImage.Warning)!=MessageBoxResult.Yes)return;
  try{var r=SafeCleanup.Run();PerformanceOutput.Text=$"Cleanup complete: {r.Deleted} deleted, {r.Skipped} skipped, {r.Bytes/1048576d:0.0} MB freed.";}catch(Exception ex){PerformanceOutput.Text=ex.Message;AppLog.Error("Temp cleanup failed",ex);}
 }
 private async void RunNetwork(object s,RoutedEventArgs e)
 {
  NetworkOutput.Text="Testing adapter and ping…";try{var n=await NetworkCheck.Run();NetworkOutput.Text=$"Adapter: {n.Adapter}\nType: {n.Type}\nStatus: {n.Status}\nDNS: {n.Dns}\nPing 1.1.1.1: {n.Ping}\n\nICMP may be blocked; this is not a direct measurement of game-server latency.";}catch(Exception ex){NetworkOutput.Text=ex.Message;}
 }
 private void RefreshInstallerHistory(object s,RoutedEventArgs e)=>RefreshInstallerHistoryList();
 private void RefreshInstallerHistoryList()
 {
  try{InstallerHistoryList.ItemsSource=InstallerHistoryService.GetRecent().Select(x=>$"{x.Timestamp:G} | {x.Action} | {x.Package} | exit {x.ExitCode}\\n{x.Details}").ToList();}
  catch(Exception ex){InstallerHistoryList.ItemsSource=new[]{"Installer history unavailable: "+ex.Message};}
 }
 private void OpenLogs(object s,RoutedEventArgs e){try{Runner.Open(AppLog.DirectoryPath);}catch(Exception ex){MessageBox.Show(ex.Message);}}
 private void Busy(bool busy){System.Windows.Input.Mouse.OverrideCursor=busy?System.Windows.Input.Cursors.Wait:null;IsEnabled=!busy;}
}
