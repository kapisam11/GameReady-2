using System.Diagnostics;
using System.Windows;
using GameReady.Services;

namespace GameReady
{
 public partial class MainWindow
 {
  private async void FindDriverUpdates(object s,RoutedEventArgs e)
  {
   Busy(true);
   try
   {
    var rows=(await WindowsUpdateService.ScanAsync(true)).Where(u=>u.Kind=="Driver").Select(u=>u.Title).ToList();
    DriverInventoryList.ItemsSource=rows.Count>0?rows:new List<string>{"Windows Update offers no newer drivers. Manufacturers may still have newer versions."};
   }
   catch(Exception ex){MessageBox.Show("Driver check failed: "+ex.Message);}
   finally{Busy(false);}
  }
  private async void ScheduleUpdateCheck(object s,RoutedEventArgs e)=>await UpdateSchedule.Change(true);
  private async void RemoveUpdateCheck(object s,RoutedEventArgs e)=>await UpdateSchedule.Change(false);
 }
}

namespace GameReady.Services
{
 public static class UpdateSchedule
 {
  private const string Task_="GameReady update check";
  public static async Task Change(bool on)
  {
   var args=on?new[]{"/Create","/F","/SC","DAILY","/ST","18:00","/TN",Task_,"/TR",$"\"{Environment.ProcessPath}\" --update-check"}:new[]{"/Delete","/F","/TN",Task_};
   try
   {
    var r=await Runner.Run("schtasks",args);
    MessageBox.Show(r.ExitCode!=0?r.Error:on?"GameReady will check daily at 18:00 while you are signed in. Keep GameReady.exe in the same folder.":"Daily check removed.");
   }
   catch(Exception ex){MessageBox.Show(ex.Message);}
  }

  public static async Task RunCheck()
  {
   var lines=new List<string>();var apps=new List<AppUpdate>();
   try{var u=await WindowsUpdateService.ScanAsync(true);lines.Add($"Windows updates: {u.Count(x=>x.Kind!="Driver")}, driver updates: {u.Count(x=>x.Kind=="Driver")}");}
   catch(Exception e){lines.Add("Windows Update check failed: "+e.Message);}
   try{apps=await AppUpdates.List();lines.Add($"App updates: {apps.Count}");}
   catch(Exception e){lines.Add("App check failed: "+e.Message);}
   try{lines.Add(await HardwareDiagnosticsService.GetStorageDiagnosticsAsync());}
   catch(Exception e){lines.Add("Drive check failed: "+e.Message);}
   var text=string.Join("\n",lines);AppLog.Info("Scheduled check: "+text);
   if(apps.Count==0){MessageBox.Show(text,"GameReady check");return;}
   if(MessageBox.Show(text+"\n\nInstall the app updates now? Choose No if you are busy.","GameReady check",MessageBoxButton.YesNo,MessageBoxImage.Question,MessageBoxResult.No)!=MessageBoxResult.Yes)return;
   var r=await new AppInstaller().Upgrade(new Progress<string>());
   MessageBox.Show(r.ExitCode==0?"App updates finished.":"Some app updates failed. See the installer history.","GameReady");
  }
 }

 public sealed record AppUpdate(string Id,string Old,string New);
 public static class AppUpdates
 {
  // Reads columns from the right, so app names with spaces and translated headers do not matter.
  public static async Task<List<AppUpdate>> List()
  {
   var r=await Runner.Run("winget",new[]{"upgrade","--source","winget","--accept-source-agreements"});
   return r.Out.Split('\n').Select(l=>l.Trim()).SkipWhile(l=>!l.StartsWith("---")).Skip(1)
    .Select(l=>l.Split(' ',StringSplitOptions.RemoveEmptyEntries))
    .Select(t=>t.Length>0&&t[^1]=="winget"?t[..^1]:t)
    .Where(t=>t.Length>=3&&t[^2].Any(char.IsDigit)&&t[^1].Any(char.IsDigit)&&t[^3].Contains('.'))
    .Select(t=>new AppUpdate(t[^3],t[^2],t[^1])).ToList();
  }
 }
}
