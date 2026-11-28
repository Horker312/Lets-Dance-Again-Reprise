using System.Windows;
using System.IO;
using System.Windows.Media;
using System.Windows.Media.Imaging;
namespace FacialStudio;
public static class Program {
 [STAThread]public static void Main(string[] args){
  if(args.Length==4&&args[0].EndsWith("-smoke",StringComparison.Ordinal)) StartupLog.DirectoryOverride=Path.Combine(Path.GetDirectoryName(Path.GetFullPath(args[3]))!,"Logs");
  StartupLog.Stage("Main entered");
  try{
   AppDomain.CurrentDomain.UnhandledException+=(_,e)=>{if(e.ExceptionObject is Exception error)StartupLog.Error("AppDomain.UnhandledException; terminating="+e.IsTerminating,error);else StartupLog.Write("ERROR","Unhandled non-Exception object");};
   TaskScheduler.UnobservedTaskException+=(_,e)=>StartupLog.Error("TaskScheduler.UnobservedTaskException",e.Exception);
   AppDomain.CurrentDomain.ProcessExit+=(_,_)=>StartupLog.Write("EXIT","ProcessExit; Exit code="+Environment.ExitCode);
   StartupLog.Write("STARTUP",$"Process ID={Environment.ProcessId}; Application version={typeof(Program).Assembly.GetName().Version}; OS version={Environment.OSVersion}; .NET runtime version={System.Runtime.InteropServices.RuntimeInformation.FrameworkDescription}; BaseDirectory={AppContext.BaseDirectory}; CurrentDirectory={Environment.CurrentDirectory}");
   RunApplication(args);
  }catch(Exception error){StartupLog.Error("Main fatal",error);Environment.ExitCode=1;if(!args.Any(a=>a.EndsWith("-smoke",StringComparison.Ordinal)))ShowStartupError();}
 }
 [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.NoInlining)]
 static void ShowStartupError(){try{MessageBox.Show("Facial Studio를 시작하지 못했습니다. 시작 진단 로그를 확인해주세요.\n"+StartupLog.LogPath,"Facial Studio 시작 오류",MessageBoxButton.OK,MessageBoxImage.Error);}catch{}}
 [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.NoInlining)]
 static void RunApplication(string[] args){
  bool automatic=args.Length==4&&args[0]=="--auto-jslot-smoke";bool jslot=args.Length==4&&(args[0]=="--jslot-smoke"||args[0]=="--jslot-smoke-confirmed");bool smoke=args.Length==4&&args[0]=="--preview-smoke";
  if(smoke||jslot||automatic)L.SettingsPath=Path.Combine(Path.GetDirectoryName(Path.GetFullPath(args[3]))!,"smoke-language.json");
  StartupLog.Stage("WPF Application creation started");
  var app=new Application();StartupLog.Stage("WPF Application created");
  app.DispatcherUnhandledException+=(_,e)=>{StartupLog.Error("DispatcherUnhandledException",e.Exception);Environment.ExitCode=1;e.Handled=false;};
  app.Exit+=(_,e)=>{if(e.ApplicationExitCode!=0)Environment.ExitCode=e.ApplicationExitCode;StartupLog.Write("EXIT",$"Application exit; Exit code={Environment.ExitCode}; WPF exit code={e.ApplicationExitCode}");};
  StartupLog.Initialize("Language resources",()=>{L.ReloadLanguages();return true;});
  var window=StartupLog.Initialize("MainWindow construction",()=>new MainWindow());
  window.SourceInitialized+=(_,_)=>StartupLog.Stage("Window SourceInitialized");
  window.Loaded+=(_,_)=>StartupLog.Stage("Window Loaded");
  bool rendered=false;window.ContentRendered+=async(_,_)=>{if(rendered)return;rendered=true;StartupLog.Stage("Window ContentRendered");await window.InitializeResourcesAsync();};
  window.Closing+=(_,e)=>StartupLog.Write("EXIT","Window.Closing; cancelled="+e.Cancel);
  window.Closed+=(_,_)=>StartupLog.Write("EXIT","Window.Closed");
  if(jslot)window.Loaded+=async(_,_)=>{try{var result=window.LoadRaceMenuSmoke(args[1],args[2],args[0]=="--jslot-smoke-confirmed");File.WriteAllText(args[3]+".report.json",System.Text.Json.JsonSerializer.Serialize(new{result.Status,result.MorphsApplied,result.SculptVertices,result.Messages,parts=result.Scene.Parts.Select(p=>new{p.Name,vertices=p.Reference.Length,expressions=p.Tri?.Morphs.Count})},new System.Text.Json.JsonSerializerOptions{WriteIndented=true}));await Task.Delay(150);window.UpdateLayout();var image=new RenderTargetBitmap((int)window.ActualWidth,(int)window.ActualHeight,96,96,PixelFormats.Pbgra32);image.Render(window);var encoder=new PngBitmapEncoder();encoder.Frames.Add(BitmapFrame.Create(image));using var stream=File.Create(args[3]);encoder.Save(stream);}catch(Exception e){File.WriteAllText(args[3]+".error.txt",e.ToString());Environment.ExitCode=1;}finally{window.CleanForSmoke();window.Close();}};
  if(smoke)window.Loaded+=async(_,_)=>{try{window.LoadPreviewSmoke(args[1],args[2]);await Task.Delay(200);window.UpdateLayout();var bitmap=new RenderTargetBitmap((int)window.ActualWidth,(int)window.ActualHeight,96,96,PixelFormats.Pbgra32);bitmap.Render(window);var encoder=new PngBitmapEncoder();encoder.Frames.Add(BitmapFrame.Create(bitmap));using(var stream=File.Create(args[3]))encoder.Save(stream);}catch(Exception error){File.WriteAllText(args[3]+".error.txt",error.ToString());Environment.ExitCode=1;}finally{window.CleanForSmoke();window.Close();}};
  if(automatic){FaceAssets.FaceAssociations.StorePath=args[3]+".associations.json";window.Loaded+=async(_,_)=>{try{bool loaded=await window.LoadAutomaticSmoke(args[1],args[2]);if(!loaded)throw new InvalidDataException("Automatic import failed; see face-import.log");await Task.Delay(100);window.UpdateLayout();var image=new RenderTargetBitmap((int)window.ActualWidth,(int)window.ActualHeight,96,96,PixelFormats.Pbgra32);image.Render(window);var encoder=new PngBitmapEncoder();encoder.Frames.Add(BitmapFrame.Create(image));using(var output=File.Create(args[3]))encoder.Save(output);File.WriteAllText(args[3]+".report.json",System.Text.Json.JsonSerializer.Serialize(new{loaded,parts=window.ImportedScene?.Parts.Count,window.ImportedScene?.JslotPath,window.ImportedScene?.ExportedNifPath,usvfsObserved=window.ImportedScene?.Resources?.UsvfsObserved,pluginOrderVerified=window.ImportedScene?.Resources?.PluginOrderVerified,gameCompared=false,presetOnly=true}));}catch(Exception e){File.WriteAllText(args[3]+".error.txt",e.ToString());Environment.ExitCode=1;}finally{window.CleanForSmoke();window.Close();}};}
  StartupLog.Stage("Application.Run entered");int exit=app.Run(window);if(exit!=0)Environment.ExitCode=exit;StartupLog.Write("EXIT","Application.Run returned; Exit code="+Environment.ExitCode);
 }
}
