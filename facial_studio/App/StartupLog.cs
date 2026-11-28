using System.Diagnostics;
using System.IO;
using System.Text;
namespace FacialStudio;

// No WPF, localization or game-resource dependency. Diagnostics must never throw.
public static class StartupLog {
 static readonly Stopwatch clock=Stopwatch.StartNew();
 static readonly object gate=new();
 static string stage="Main";
 internal static string? DirectoryOverride=null; // isolated test harness only
 const long Limit=512*1024;
 public static string CurrentStage=>Volatile.Read(ref stage);
 public static string LogPath=>Path.Combine(DirectoryOverride??Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),"FacialStudio","Logs"),"startup.log");
 public static void Stage(string value){Volatile.Write(ref stage,value);Write("STARTUP",value);}
 public static T Initialize<T>(string name,Func<T> create){
  Stage(name+" started");
  try{var value=create();Stage(name+" completed");return value;}
  catch(Exception error){Error(name,error);throw;}
 }
 public static void Error(string where,Exception error){
  try{Write("ERROR",$"stage={where}; lastStage={CurrentStage}; {error}");}catch{}
 }
 public static void Write(string category,string message){
  try{
   // Serialize threads and processes; bounded waits keep logging from hanging startup.
   lock(gate){
    string path=LogPath;
    string key=Convert.ToHexString(System.Security.Cryptography.SHA256.HashData(Encoding.UTF8.GetBytes(path.ToUpperInvariant())))[..24];
    using var mutex=new Mutex(false,@"Local\FacialStudioStartup-"+key);
    bool held=false;
    try{
     try{held=mutex.WaitOne(200);}catch(AbandonedMutexException){held=true;}
     if(!held)return;
     Directory.CreateDirectory(Path.GetDirectoryName(path)!);
     if(File.Exists(path)&&new FileInfo(path).Length>=Limit&&File.Exists(path+".1"))File.Move(path+".1",path+".2",true);
     Append(path,category,message);
    }finally{if(held)mutex.ReleaseMutex();}
   }
  }catch{
   try{
    lock(gate){
     string directory=Path.GetDirectoryName(LogPath)!;
     Directory.CreateDirectory(directory);
     Append(Path.Combine(directory,$"startup-{Environment.ProcessId}.log"),category,message);
    }
   }catch{}
  }
 }
 static void Append(string path,string category,string message){
  if(File.Exists(path)&&new FileInfo(path).Length>=Limit)File.Move(path,path+".1",true);
  if(message.Length>24576)message=message[..24576]+" [truncated]";
  string line=$"{DateTimeOffset.Now:O} +{clock.Elapsed.TotalMilliseconds:F1}ms pid={Environment.ProcessId} tid={Environment.CurrentManagedThreadId} [{category}] {message}{Environment.NewLine}";
  using var file=new FileStream(path,FileMode.Append,FileAccess.Write,FileShare.ReadWrite|FileShare.Delete);
  file.Write(Encoding.UTF8.GetBytes(line));file.Flush(true);
 }
}
