using System.Windows;
using GameReady.Services;
namespace GameReady;
public partial class App : Application
{
 protected override void OnStartup(StartupEventArgs e)
 {
  base.OnStartup(e);
  if(e.Args.Any(a=>string.Equals(a,"--maintenance-run",StringComparison.OrdinalIgnoreCase)))
  {
   try
   {
    var r=MaintenanceService.RunScheduledCleanup();
    MessageBox.Show($"GameReady weekly maintenance finished.\n\nDeleted: {r.Deleted}\nSkipped: {r.Skipped}\nSpace freed: {r.Bytes/1048576d:0.0} MB\n\nOnly files older than seven days directly inside your TEMP folder were considered.","GameReady maintenance",MessageBoxButton.OK,MessageBoxImage.Information);
    Shutdown(0);
   }
   catch(Exception ex)
   {
    AppLog.Error("Scheduled maintenance failed",ex);
    MessageBox.Show("GameReady maintenance failed: "+ex.Message,"GameReady maintenance",MessageBoxButton.OK,MessageBoxImage.Warning);
    Shutdown(1);
   }
   return;
  }
  if(e.Args.Contains("--update-check")){RunCheckAndExit();return;}
  AppLog.Info("GameReady started.");
  new MainWindow().Show();
 }
 private async void RunCheckAndExit(){try{await UpdateSchedule.RunCheck();}catch(Exception e){AppLog.Error("Scheduled check failed",e);}Shutdown();}
 protected override void OnExit(ExitEventArgs e) { AppLog.Info("GameReady exited."); base.OnExit(e); }
}
