using System.Diagnostics;
using System.IO;
using System.Security.Principal;
using System.Windows;
using Microsoft.Win32;
using GameReady.Services;

namespace GameReady;

public partial class MainWindow
{
 private const string RunOnceKey=@"Software\Microsoft\Windows\CurrentVersion\RunOnce";
 private const int MaxRounds=5;
 private static readonly string SelectionFile=Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),"GameReady","setup-selection.txt");

 private static bool IsAdmin()
 {
  using var id=WindowsIdentity.GetCurrent();
  return new WindowsPrincipal(id).IsInRole(WindowsBuiltInRole.Administrator);
 }

 private async void SetUpMyPc(object s,RoutedEventArgs e)
 {
  if(MessageBox.Show("Set up this PC? GameReady will try to create a restore point, add the Ultimate Performance plan, install the selected apps, update apps and install Windows updates. Save your work first.","Set up my PC",MessageBoxButton.YesNo,MessageBoxImage.Question)!=MessageBoxResult.Yes)return;
  try
  {
   Directory.CreateDirectory(Path.GetDirectoryName(SelectionFile)!);
   File.WriteAllLines(SelectionFile,packages.Where(p=>p.IsSelected).Select(p=>p.Id));
   if(IsAdmin())await RunSetup(1,true);else Elevate("--setup");
  }
  catch(Exception ex){SetupOutput.Text="Setup could not start: "+ex.Message;AppLog.Error("Setup start failed",ex);}
 }

 private static void Elevate(string argument)
 {
  Process.Start(new ProcessStartInfo(Environment.ProcessPath!){UseShellExecute=true,Verb="runas",Arguments=argument});
  Application.Current.Shutdown();
 }

 private async Task ResumeSetup()
 {
  try
  {
   foreach(var a in Environment.GetCommandLineArgs().Skip(1))
   {
    if(a=="--setup"&&IsAdmin()){Tabs.SelectedIndex=1;await RunSetup(1,true);return;}
    if(!a.StartsWith("--resume-setup=")||!int.TryParse(a.Split('=')[1],out var round))continue;
    Tabs.SelectedIndex=1;
    if(IsAdmin()){await RunSetup(round,false);return;}
    if(MessageBox.Show("Continue setting up your PC after the restart?","GameReady",MessageBoxButton.YesNo,MessageBoxImage.Question)==MessageBoxResult.Yes)Elevate(a);
   }
  }
  catch(Exception ex){SetupOutput.Text="Setup could not continue: "+ex.Message;AppLog.Error("Setup resume failed",ex);}
 }

 private async Task RunSetup(int round,bool firstRun)
 {
  Busy(true);var issues=new List<string>();
  async Task Step(string name,Func<Task> action)
  {
   SetupOutput.Text=name+"…";
   try{await action();}catch(Exception ex){issues.Add(name+": "+ex.Message);AppLog.Error(name+" failed",ex);}
  }
  try
  {
   if(firstRun)
   {
    await Step("Creating restore point",async()=>await RestorePointService.CreateAsync());
    await Step("Preparing Ultimate Performance",async()=>await PowerPlans.EnsureUltimate());
    var ids=File.Exists(SelectionFile)?File.ReadAllLines(SelectionFile).ToHashSet():packages.Select(p=>p.Id).ToHashSet();
    foreach(var p in packages.Where(p=>ids.Contains(p.Id)))
     await Step("Installing "+p.Name,async()=>{var r=await installer.Install(p,new Progress<string>(v=>SetupOutput.Text=v));if(r.ExitCode!=0)throw new InvalidOperationException("WinGet exit code "+r.ExitCode);});
    await Step("Updating apps",async()=>{var r=await installer.Upgrade(new Progress<string>(v=>SetupOutput.Text=v));if(r.ExitCode!=0)throw new InvalidOperationException("WinGet exit code "+r.ExitCode);});
   }
   bool restart=false,done=false;
   await Step("Installing Windows updates",async()=>
   {
    for(;round<=MaxRounds;round++)
    {
     if((await WindowsUpdateService.ScanAsync(false)).Count==0){done=true;return;}
     var report=await WindowsUpdateService.InstallAsync(false);
     if(report.RebootRequired){restart=true;return;}
    }
   });
   if(restart&&round<MaxRounds)
   {
    using var key=Registry.CurrentUser.CreateSubKey(RunOnceKey);
    key.SetValue("GameReadySetup",$"\"{Environment.ProcessPath}\" --resume-setup={round+1}");
   }
   var summary=restart?(round<MaxRounds?"Restart when you are ready. Setup continues after you sign in.":"A restart is needed. Check Windows Update afterwards."):done?"Setup finished. No more software updates were found.":"Setup stopped with updates possibly remaining. Check Windows Update.";
   var gpu=Gpu.Text;
   if(gpu.Contains("NVIDIA",StringComparison.OrdinalIgnoreCase))summary+="\nInstall the NVIDIA App from the Drivers page.";
   else if(gpu.Contains("AMD",StringComparison.OrdinalIgnoreCase)||gpu.Contains("Radeon",StringComparison.OrdinalIgnoreCase))summary+="\nInstall AMD Software from the Drivers page.";
   else if(gpu.Contains("Intel",StringComparison.OrdinalIgnoreCase))summary+="\nGet Intel graphics software from the Drivers page.";
   if(issues.Count>0)summary+="\n\nIssues:\n"+string.Join("\n",issues);
   SetupOutput.Text=summary;RefreshInstallerHistoryList();
   MessageBox.Show(summary,"GameReady setup");
  }
  finally{Busy(false);}
 }
}
