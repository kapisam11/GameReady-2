using System.Windows;
using GameReady.Services;

namespace GameReady;

public partial class MainWindow
{
 private async void FindMissingApps(object s,RoutedEventArgs e)
 {
  Busy(true);SetupOutput.Text="Checking what is already installed…";
  try
  {
   var r=await Runner.Run("winget",new[]{"list","--accept-source-agreements"});
   if(r.ExitCode!=0)throw new InvalidOperationException("WinGet exit code "+r.ExitCode);
   var installed=r.Out.Split(new[]{' ','\r','\n'},StringSplitOptions.RemoveEmptyEntries).ToHashSet(StringComparer.OrdinalIgnoreCase);
   foreach(var p in packages)p.IsSelected=!installed.Contains(p.Id);
   PackageList.Items.Refresh();
   SetupOutput.Text=$"{packages.Count(p=>p.IsSelected)} item(s) appear to be missing and are now selected. Untick any you do not want.";
  }
  catch(Exception ex){SetupOutput.Text="Scan failed: "+ex.Message;}
  finally{Busy(false);}
 }
}
