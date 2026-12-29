using System.Diagnostics;
using System.IO;
using System.Runtime.InteropServices;
using System.Text.Json;
using System.Windows;

namespace GameReady.Services;

public static class GamingSession
{
 private static readonly string Dir=Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),"GameReady");
 private static readonly string Selected=Path.Combine(Dir,"auto-close.txt");
 private static readonly string Closed=Path.Combine(Dir,"closed-apps.json");

 public static void SaveAutoClose(IEnumerable<string> names){Directory.CreateDirectory(Dir);File.WriteAllLines(Selected,names.Distinct());}

 public static void CloseSelected()
 {
  if(!File.Exists(Selected))return;
  var names=File.ReadAllLines(Selected).ToHashSet(StringComparer.OrdinalIgnoreCase);
  var paths=File.Exists(Closed)?JsonSerializer.Deserialize<List<string>>(File.ReadAllText(Closed))??new():new List<string>();
  foreach(var app in UserProcesses.Get().Where(a=>names.Contains(a.Name)))
   try
   {
    using var p=Process.GetProcessById(app.Id);var path=p.MainModule?.FileName;
    UserProcesses.Close(app.Id);
    if(path is not null&&!paths.Contains(path))paths.Add(path);
   }
   catch(Exception e){AppLog.Warn("Could not close "+app.Name+": "+e.Message);}
  Directory.CreateDirectory(Dir);File.WriteAllText(Closed,JsonSerializer.Serialize(paths));
 }

 public static void ReopenClosed()
 {
  if(!File.Exists(Closed))return;
  foreach(var path in JsonSerializer.Deserialize<List<string>>(File.ReadAllText(Closed))??new())
   try
   {
    if(Process.GetProcessesByName(Path.GetFileNameWithoutExtension(path)).Length>0||!File.Exists(path))continue;
    // Starting through Explorer keeps the app from inheriting administrator rights.
    Process.Start("explorer.exe",$"\"{path}\"");
   }
   catch(Exception e){AppLog.Warn("Could not reopen "+path+": "+e.Message);}
  File.Delete(Closed);
 }
}

public static class RefreshRate
{
 [StructLayout(LayoutKind.Sequential,CharSet=CharSet.Unicode)]
 private struct DevMode
 {
  [MarshalAs(UnmanagedType.ByValTStr,SizeConst=32)]public string DeviceName;
  public ushort SpecVersion,DriverVersion,Size,DriverExtra;
  public uint Fields;
  public int PositionX,PositionY;
  public uint Orientation,FixedOutput;
  public short Color,Duplex,YResolution,TTOption,Collate;
  [MarshalAs(UnmanagedType.ByValTStr,SizeConst=32)]public string FormName;
  public ushort LogPixels;
  public uint BitsPerPel,Width,Height,DisplayFlags,Frequency,IcmMethod,IcmIntent,MediaType,DitherType,Reserved1,Reserved2,PanningWidth,PanningHeight;
 }
 [DllImport("user32.dll",CharSet=CharSet.Unicode)]private static extern bool EnumDisplaySettingsW(string? device,int mode,ref DevMode dm);
 [DllImport("user32.dll",CharSet=CharSet.Unicode)]private static extern int ChangeDisplaySettingsW(ref DevMode dm,uint flags);
 [DllImport("user32.dll",EntryPoint="ChangeDisplaySettingsW")]private static extern int ResetDisplay(IntPtr dm,uint flags);
 private static DevMode Empty()=>new(){DeviceName="",FormName="",Size=(ushort)Marshal.SizeOf<DevMode>()};

 public static void OfferMaximum()
 {
  var current=Empty();if(!EnumDisplaySettingsW(null,-1,ref current))return;
  var best=current;var mode=Empty();
  for(int i=0;EnumDisplaySettingsW(null,i,ref mode);i++)
   if(mode.Width==current.Width&&mode.Height==current.Height&&mode.BitsPerPel==current.BitsPerPel&&mode.DisplayFlags==current.DisplayFlags&&mode.Frequency>best.Frequency)best=mode;
  if(best.Frequency<=current.Frequency)return;
  if(MessageBox.Show($"Switch the main display from {current.Frequency} Hz to {best.Frequency} Hz until you restore normal mode?","Refresh rate",MessageBoxButton.YesNo)!=MessageBoxResult.Yes)return;
  best.Fields=0x80000|0x100000|0x400000;
  if(ChangeDisplaySettingsW(ref best,0)!=0)AppLog.Warn("Windows rejected the refresh rate change.");
 }
 // Returns to the display mode saved in Windows.
 public static void Restore()=>ResetDisplay(IntPtr.Zero,0);
}

public static class NvidiaSensors
{
 public static async Task<(int Temp,string Text)?> Read()
 {
  try
  {
   var r=await Runner.Run("nvidia-smi",new[]{"--query-gpu=temperature.gpu,clocks.gr,utilization.gpu","--format=csv,noheader,nounits"});
   var v=r.Out.Split('\n')[0].Split(',',StringSplitOptions.TrimEntries);
   if(r.ExitCode!=0||v.Length<3||!int.TryParse(v[0],out var t))return null;
   return (t,$"Usage: {v[2]}% · Clock: {v[1]} MHz · Temperature: {t} °C"+(t>=85?" · HIGH, check cooling":""));
  }
  catch{return null;}
 }
}
