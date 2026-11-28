using System.IO;
using System.Security.Cryptography;
using System.Text.Json;
using System.Diagnostics;
namespace DanceStudio;

public sealed record PreviousOutput(string Path,uint Token,string ExportId,Dictionary<string,string> Files);
public sealed record ExportReceipt(string Folder,IReadOnlyList<string> Warnings);
public static class PackageUpdates {
 public static ExportReceipt? LastReceipt{get;internal set;}
 public static void RequireGameClosed(){if(Process.GetProcessesByName("SkyrimSE").Length>0)throw new IOException(UiText.T("releaseGameRunning"));}
 public static string Hash(string path){using var f=File.OpenRead(path);return Convert.ToHexStringLower(SHA256.HashData(f));}
 public static void SafeTree(string root,string parent){root=Path.GetFullPath(root);var boundary=Path.GetFullPath(parent).TrimEnd(Path.DirectorySeparatorChar);if(!root.StartsWith(boundary+Path.DirectorySeparatorChar,StringComparison.OrdinalIgnoreCase))throw new IOException("Output path escapes selected directory");for(var d=new DirectoryInfo(root);d!=null&&(d.FullName==boundary||d.FullName.StartsWith(boundary+Path.DirectorySeparatorChar,StringComparison.OrdinalIgnoreCase));d=d.Parent)if(d.Exists&&(d.Attributes&FileAttributes.ReparsePoint)!=0)throw new IOException("Linked output directories cannot be modified");var stack=new Stack<(string path,int depth)>();if(Directory.Exists(root))stack.Push((root,0));int count=0;while(stack.TryPop(out var current)){foreach(string entry in Directory.EnumerateFileSystemEntries(current.path)){if(++count>512||current.depth>8)throw new IOException("Package tree budget");var attributes=File.GetAttributes(entry);if((attributes&FileAttributes.ReparsePoint)!=0)throw new IOException("Linked output resources cannot be modified");if((attributes&FileAttributes.Directory)!=0)stack.Push((entry,current.depth+1));}}}
 public static (HashSet<uint> Tokens,Dictionary<string,long> Times) Inventory(string parent){var tokens=new HashSet<uint>();var times=new Dictionary<string,long>();int count=0;foreach(string folder in Directory.EnumerateDirectories(parent)){if(++count>8192)throw new IOException("Output directory scan limit reached");string name=Path.GetFileName(folder);if(name.StartsWith('.'))continue;int separator=name.IndexOf(" - ",StringComparison.Ordinal);if(name.StartsWith("DS_",StringComparison.OrdinalIgnoreCase)&&separator>3&&uint.TryParse(name[3..separator],out uint folderToken)&&folderToken is >0 and <=16777215)tokens.Add(folderToken);string file=Path.Combine(folder,"song.json");try{if(!File.Exists(file)||new FileInfo(file).Length>1024*1024)continue;using var d=JsonDocument.Parse(File.ReadAllText(file));var j=d.RootElement;if(j.TryGetProperty("token",out var token)&&token.ValueKind==JsonValueKind.Number&&token.TryGetUInt32(out uint value)&&value>0)tokens.Add(value);if(j.TryGetProperty("id",out var id)&&id.ValueKind==JsonValueKind.String&&j.TryGetProperty("exportedAt",out var time)&&time.ValueKind==JsonValueKind.Number&&time.TryGetInt64(out long stamp)&&stamp>=0&&stamp<=253402300799999L){string key=id.GetString()!;times[key]=Math.Max(times.GetValueOrDefault(key),stamp);}}catch(Exception e)when(e is IOException or JsonException or InvalidOperationException or UnauthorizedAccessException){}}return(tokens,times);}

 static Dictionary<string,string> Files(string folder){var files=Directory.EnumerateFiles(folder,"*",new EnumerationOptions{RecurseSubdirectories=true,AttributesToSkip=0,MaxRecursionDepth=8}).Take(65).ToArray();if(files.Length>64)throw new IOException("Package file count exceeds limit");return files.ToDictionary(f=>Path.GetRelativePath(folder,f).Replace('\\','/'),Hash,StringComparer.OrdinalIgnoreCase);}
 public static void Validate(string folder){
  using var d=JsonDocument.Parse(File.ReadAllText(Path.Combine(folder,"song.json")));var j=d.RootElement;if(j.GetProperty("schemaVersion").GetInt32()!=4)throw new InvalidDataException("Expected game package schema 4");var hashes=j.GetProperty("hashes");double duration=j.GetProperty("duration").GetDouble();if(!double.IsFinite(duration)||duration<=0||duration>1800||!j.TryGetProperty("projectId",out _)||!Guid.TryParse(j.GetProperty("exportId").GetString(),out _))throw new InvalidDataException("Invalid package metadata");foreach(var key in new[]{"music","dance","danceFemale","danceMale","cameraSamples","facialTimeline"})if(j.TryGetProperty(key,out var track)){string name=track.GetString()!;if(key=="dance"&&name=="mt_idle.hkx")name=j.GetProperty("danceFemale").GetString()!;if(!hashes.TryGetProperty(name,out _))throw new InvalidDataException("Required track hash missing: "+key);}if(!j.TryGetProperty("music",out _)||!j.TryGetProperty("dance",out _)&&!j.TryGetProperty("cameraSamples",out _))throw new InvalidDataException("Package track missing");foreach(var pair in hashes.EnumerateObject()){string rel=pair.Name.Replace('\\','/');if(rel.Equals("mt_idle.hkx",StringComparison.OrdinalIgnoreCase))continue;if(Path.IsPathRooted(rel)||rel.Split('/').Any(x=>x is ".." or "."||x.Contains(':')))throw new InvalidDataException("Unsafe package hash path");string file=Path.Combine(folder,rel);if(Hash(file)!=pair.Value.GetString()?.ToLowerInvariant())throw new InvalidDataException("Package integrity failure: "+rel);}
  bool dance=j.TryGetProperty("dance",out _);uint token=j.GetProperty("token").GetUInt32();if(dance){if(token==0||token>16777215||j.GetProperty("oarSubmod").GetString()!="DS_"+token)throw new InvalidDataException("OAR token/submod mismatch");using var c=JsonDocument.Parse(File.ReadAllText(Path.Combine(folder,"config.json")));var config=c.RootElement;if(config.GetProperty("name").GetString()!="DS_"+token||config.GetProperty("conditions")[1].GetProperty("Value B").GetProperty("value").GetUInt32()!=token)throw new InvalidDataException("OAR selector mismatch");foreach(string name in new[]{"male/mt_idle.hkx","female/mt_idle.hkx"})if(!hashes.TryGetProperty(name,out _))throw new InvalidDataException("Dance hash missing");}else if(token!=0||File.Exists(Path.Combine(folder,"config.json")))throw new InvalidDataException("Camera-only package contains dance selection");
 }
 // Identity is the saved package ID + project ID + track kind, never the title.
 public static PreviousOutput? Find(string parent,string id,string projectId,string kind,List<string> notes){
  var candidates=new List<(string Path,long Time,string Revision)>();int count=0;
  foreach(string folder in Directory.EnumerateDirectories(parent)){
   if(++count>8192)throw new IOException("Output directory scan limit reached");
   if(Path.GetFileName(folder).StartsWith('.'))continue;
   string manifest=Path.Combine(folder,"song.json");
   if(!File.Exists(manifest)||new FileInfo(manifest).Length>1024*1024)continue;
   try{using var d=JsonDocument.Parse(File.ReadAllText(manifest));var j=d.RootElement;
    if(j.ValueKind!=JsonValueKind.Object||!j.TryGetProperty("id",out var a)||a.ValueKind!=JsonValueKind.String||a.GetString()!=id||!j.TryGetProperty("projectId",out var b)||b.ValueKind!=JsonValueKind.String||b.GetString()!=projectId)continue;
    string actual=SongProject.PackageKind(j.TryGetProperty("dance",out _),j.TryGetProperty("cameraSamples",out _));if(actual!=kind)continue;
    if(j.TryGetProperty("packageKind",out var declared)&&declared.GetString()!=kind)throw new InvalidDataException("Package kind mismatch");
    long stamp=j.TryGetProperty("exportedAt",out var time)&&time.TryGetInt64(out long t)?t:0;
    string revision=j.GetProperty("exportId").GetString()??"";
    candidates.Add((Path.GetFullPath(folder),stamp,revision));
   }catch(JsonException){/* An unreadable unrelated manifest cannot establish identity. */}
  }
  if(candidates.Count==0)return null;
  var ordered=candidates.OrderByDescending(x=>x.Time).ThenByDescending(x=>x.Revision,StringComparer.Ordinal).ThenBy(x=>x.Path,StringComparer.OrdinalIgnoreCase).ToArray();
  var target=ordered[0];if(ordered.Length>1)notes.Add(UiText.F("releaseExistingDuplicates",ordered.Length-1,target.Path));
  SafeTree(target.Path,parent);Validate(target.Path);
  string manifestPath=Path.Combine(target.Path,"song.json");string manifestHash=Hash(manifestPath);
  using var doc=JsonDocument.Parse(File.ReadAllText(manifestPath));var j2=doc.RootElement;
  if(j2.GetProperty("id").GetString()!=id||j2.GetProperty("projectId").GetString()!=projectId||j2.GetProperty("exportId").GetString()!=target.Revision||SongProject.PackageKind(j2.TryGetProperty("dance",out _),j2.TryGetProperty("cameraSamples",out _))!=kind)throw new IOException(UiText.T("releaseOutputChanged"));
  var files=Files(target.Path);
  var expected=j2.GetProperty("hashes").EnumerateObject().Select(p=>p.Name).Where(name=>!name.Equals("mt_idle.hkx",StringComparison.OrdinalIgnoreCase)||File.Exists(Path.Combine(target.Path,name))).Append("song.json").Concat(j2.TryGetProperty("dance",out _)?new[]{"config.json"}:[]).ToHashSet(StringComparer.OrdinalIgnoreCase);
  if(!expected.SetEquals(files.Keys))throw new IOException(UiText.T("releaseExtraFiles")+target.Path);
  if(files["song.json"]!=manifestHash)throw new IOException(UiText.T("releaseOutputChanged"));
  foreach(var entry in j2.GetProperty("hashes").EnumerateObject())if(!entry.Name.Equals("mt_idle.hkx",StringComparison.OrdinalIgnoreCase)&&(!files.TryGetValue(entry.Name,out var digest)||digest!=entry.Value.GetString()?.ToLowerInvariant()))throw new IOException(UiText.T("releaseOutputChanged"));
  return new(target.Path,j2.GetProperty("token").GetUInt32(),target.Revision,files);
 }
 static bool Unchanged(PreviousOutput old,string parent){SafeTree(old.Path,parent);var files=Files(old.Path);return files.Count==old.Files.Count&&files.All(p=>old.Files.TryGetValue(p.Key,out var h)&&h==p.Value);}
 public static ExportReceipt Commit(string parent,string staged,string destination,PreviousOutput? old,List<string> notes){
  LastReceipt=null;parent=Path.GetFullPath(parent);SafeTree(staged,parent);SafeTree(destination,parent);Validate(staged);RequireGameClosed();
  if(old==null){Directory.Move(staged,destination);return LastReceipt=new(destination,notes);}
  if(!Path.GetFullPath(destination).Equals(old.Path,StringComparison.OrdinalIgnoreCase)||!Unchanged(old,parent))throw new IOException(UiText.T("releaseOutputChanged"));
  // Temporary rollback only, never a permanent ZIP. Keep it outside the stage so a failed restore cannot be deleted by its finally block.
  string work=Path.Combine(parent,".LDA-R-update-"+Guid.NewGuid().ToString("N"));string rollback=Path.Combine(work,"previous");
  SafeTree(work,parent);Directory.CreateDirectory(work);
  try{
   RequireGameClosed();Directory.Move(destination,rollback);
   try{RequireGameClosed();Directory.Move(staged,destination);}
   catch(Exception publishError){
    try{Directory.Move(rollback,destination);}
    catch(Exception restoreError){throw new IOException(UiText.T("releaseRestoreFailed")+rollback+"\n"+publishError.Message+"\n"+restoreError.Message);}
    throw;
   }
   // Publication succeeded. No further throwing operation should turn a committed update into an apparent failure.
   if(!FileCleanup.DeleteDirectory(work))notes.Add(UiText.T("releaseTempCleanup")+work);
   return LastReceipt=new(destination,notes);
  }finally{if(Directory.Exists(work)&&!Directory.Exists(rollback))FileCleanup.DeleteDirectory(work);}
 }
}
