using System.IO;using System.Diagnostics;using System.Runtime.InteropServices;using System.Text;using Microsoft.Win32.SafeHandles;
namespace FaceAssets;
public sealed class GameResources {
 [DllImport("kernel32.dll",CharSet=CharSet.Unicode,SetLastError=true)]static extern uint GetFinalPathNameByHandleW(SafeFileHandle file,StringBuilder path,uint length,uint flags);
 public static string BackingPath(string path){try{using var f=File.Open(path,FileMode.Open,FileAccess.Read,FileShare.ReadWrite|FileShare.Delete);var b=new StringBuilder(32768);uint n=GetFinalPathNameByHandleW(f.SafeFileHandle,b,(uint)b.Capacity,0);return n>0&&n<b.Capacity?b.ToString():"unavailable";}catch(Exception e){return "unavailable: "+e.GetType().Name;}}
 public ImportContext Context{get;}
 readonly Dictionary<string,string> environmentFiles=new(StringComparer.OrdinalIgnoreCase);
 public string EnvironmentKey{get;private set;}="";public string PluginListSource{get;private set;}="";public string? EnginePath{get;private set;}
 readonly Dictionary<string,ResourceOrigin> origins=new(StringComparer.OrdinalIgnoreCase);public IEnumerable<ResourceOrigin> Origins=>origins.Values;
 public string Root{get;}public List<string> Notes{get;}=[];public bool UsvfsObserved{get;}
 public List<string> ActivePlugins{get;}=[];public bool PluginOrderVerified{get;private set;}
 readonly Dictionary<string,string> dependencyPaths=new(StringComparer.OrdinalIgnoreCase);
 public Dictionary<string,string> Fingerprints()=>dependencyPaths.Where(kv=>Path.GetExtension(kv.Key).ToLowerInvariant() is ".nif" or ".tri" or ".dds" or ".ini" or ".log").ToDictionary(kv=>kv.Key,kv=>ImportFiles.Digest(kv.Value),StringComparer.OrdinalIgnoreCase);
 readonly Dictionary<string,uint> archiveTypes=new(StringComparer.OrdinalIgnoreCase);
 // Third-party BSA content flags are advisory. For example RaceMenu.bsa
 // advertises neither meshes nor textures while shipping both TRI and DDS.
 bool CouldContain(string archive,string logical){if(!Path.GetFileName(archive).StartsWith("Skyrim - ",StringComparison.OrdinalIgnoreCase))return true;if(!archiveTypes.TryGetValue(archive,out uint flags)){try{flags=BsaArchive.ReadContentTypes(archive);}catch(IOException){flags=0;}archiveTypes[archive]=flags;}uint kind=logical.StartsWith("meshes/",StringComparison.OrdinalIgnoreCase)?1u:logical.StartsWith("textures/",StringComparison.OrdinalIgnoreCase)?2u:0u;return kind==0||flags==0||(flags&kind)!=0;}
 readonly List<string> archives=[];readonly Dictionary<string,BsaArchive?> indexes=new(StringComparer.OrdinalIgnoreCase);readonly Dictionary<string,string> extracted=new(StringComparer.OrdinalIgnoreCase);static readonly object cacheLock=new();long indexedNames;int indexedEntries;
 static readonly string cacheRoot=Path.Combine(Path.GetTempPath(),"FacialStudio-Resources-"+Guid.NewGuid().ToString("N"));
 static GameResources(){AppDomain.CurrentDomain.ProcessExit+=(_,_)=>{try{if(Directory.Exists(cacheRoot))Directory.Delete(cacheRoot,true);}catch{}};}
 public static string? CachedLogicalPath(string path){string absolute=Path.GetFullPath(path);if(!absolute.StartsWith(cacheRoot+Path.DirectorySeparatorChar,StringComparison.OrdinalIgnoreCase))return null;string relative=Path.GetRelativePath(cacheRoot,absolute);int slash=relative.IndexOf(Path.DirectorySeparatorChar);return slash<0?null:relative[(slash+1)..].Replace('\\','/');}
 public GameResources(string root,ImportContext? context=null){Context=context??new();Root=Path.GetFullPath(root);if(!Directory.Exists(Root))throw new DirectoryNotFoundException(Root);try{UsvfsObserved=Process.GetCurrentProcess().Modules.Cast<ProcessModule>().Any(m=>m.ModuleName.StartsWith("usvfs",StringComparison.OrdinalIgnoreCase));}catch{}Notes.Add("Resource root: "+Root+" / USVFS module observed: "+UsvfsObserved+" (not proof of active profile)");}
 public string PathFor(string rel){Context.Cancellation.ThrowIfCancellationRequested();rel=rel.Replace('\\',Path.DirectorySeparatorChar).Replace('/',Path.DirectorySeparatorChar);if(Path.IsPathRooted(rel)||rel.Split(Path.DirectorySeparatorChar).Any(x=>x==".."||x.Contains(':')||x.Contains('\0')||x.EndsWith(' ')||x.EndsWith('.')))throw new InvalidDataException("Unsafe resource path: "+rel);string path=Path.GetFullPath(Path.Combine(Root,rel));string walked=Root;foreach(string part in rel.Split(Path.DirectorySeparatorChar)){walked=Path.Combine(walked,part);if((File.Exists(walked)||Directory.Exists(walked))&&(File.GetAttributes(walked)&FileAttributes.ReparsePoint)!=0)throw new InvalidDataException("Resource reparse point rejected: "+rel);}if(!path.StartsWith(Root.TrimEnd(Path.DirectorySeparatorChar)+Path.DirectorySeparatorChar,StringComparison.OrdinalIgnoreCase))throw new InvalidDataException("Resource escapes root");return path;}
 public string? Find(string rel){rel=BsaArchive.Normalize(rel);var p=PathFor(rel);if(File.Exists(p)){Track(rel,p,null,"Visible loose file (current process Data view)");return p;}if(rel.StartsWith("skse/",StringComparison.OrdinalIgnoreCase))return null;foreach(string archive in archives.AsEnumerable().Reverse()){
  if(!CouldContain(archive,rel))continue;var index=Index(archive);
  if(index==null||!index.Entries.TryGetValue(rel,out var entry))continue;
  string key=archive+"|"+rel;if(extracted.TryGetValue(key,out string? existing)&&File.Exists(existing)){Track(rel,existing,archive,"Selected archive entry (last configured archive wins)");return existing;}
  try{byte[] bytes=index.Read(entry);string id=Convert.ToHexString(System.Security.Cryptography.SHA256.HashData(Encoding.UTF8.GetBytes(EnvironmentKey+"|"+archive+"|"+Convert.ToHexString(System.Security.Cryptography.SHA256.HashData(bytes)))))[..24];string target=Path.Combine(cacheRoot,id,rel.Replace('/',Path.DirectorySeparatorChar));lock(cacheLock){
   // Session cache uses available disk space, not an arbitrary cumulative quota.
   // Publish a complete entry only; a failed write must never become a cache hit.
   Directory.CreateDirectory(Path.GetDirectoryName(target)!);
   string hash=Convert.ToHexString(System.Security.Cryptography.SHA256.HashData(bytes));
   if(!File.Exists(target)||ImportFiles.Digest(target)!=hash){
    string temporary=target+"."+Guid.NewGuid().ToString("N")+".tmp";
    try{File.WriteAllBytes(temporary,bytes);Context.Cancellation.ThrowIfCancellationRequested();File.Move(temporary,target,true);}
    finally{try{File.Delete(temporary);}catch(IOException){}catch(UnauthorizedAccessException){}}
   }
  }extracted[key]=target;Track(rel,target,archive,"Selected archive entry (last configured archive wins)");Notes.Add("BSA resource: "+Path.GetFileName(archive)+" -> "+rel);return target;}catch(OperationCanceledException){throw;}catch(Exception e){Notes.Add("BSA resource rejected (no older replacement): "+archive+" / "+rel+": "+e.Message);return null;}
 }return null;}
 BsaArchive? Index(string archive){
  if(!indexes.TryGetValue(archive,out var index)){try{index=new BsaArchive(archive,Context.Cancellation);long nextNames=indexedNames+index.Entries.Keys.Sum(k=>(long)k.Length);int nextEntries=indexedEntries+index.Entries.Count;if(nextEntries>1000000||nextNames>64L*1024*1024)throw new InvalidDataException("Combined BSA index budget exceeded");indexedNames=nextNames;indexedEntries=nextEntries;}catch(OperationCanceledException){throw;}catch(Exception e){Notes.Add("BSA index rejected: "+Path.GetFileName(archive)+": "+e.Message);index=null;}indexes[archive]=index;}
  return index;
 }
 public IEnumerable<string> EnumerateResources(string folder,string extension,bool recursive){
  string directory=PathFor(folder);string prefix=BsaArchive.Normalize(folder).TrimEnd('/')+"/";var names=new HashSet<string>(StringComparer.OrdinalIgnoreCase);
  if(Directory.Exists(directory))foreach(string file in Directory.EnumerateFiles(directory,"*"+extension,new EnumerationOptions{RecurseSubdirectories=recursive,MaxRecursionDepth=16,AttributesToSkip=FileAttributes.ReparsePoint,IgnoreInaccessible=false})){names.Add(Path.GetRelativePath(Root,file).Replace('\\','/'));if(names.Count>10000)throw new InvalidDataException("Resource enumeration budget");}
  foreach(string archive in archives){if(prefix.StartsWith("skse/",StringComparison.OrdinalIgnoreCase)||!CouldContain(archive,prefix))continue;var index=Index(archive);if(index==null)continue;foreach(string name in index.Entries.Keys)if(name.StartsWith(prefix,StringComparison.OrdinalIgnoreCase)&&name.EndsWith(extension,StringComparison.OrdinalIgnoreCase)&&(recursive||!name[prefix.Length..].Contains('/'))){names.Add(name);if(names.Count>10000)throw new InvalidDataException("Resource enumeration budget");}}
  return names.OrderBy(n=>n,StringComparer.OrdinalIgnoreCase).ToList();
 }
 public IEnumerable<string> EnumerateBounded(string folder,string extension,int depth,int limit){
  var found=new HashSet<string>(StringComparer.OrdinalIgnoreCase);string prefix=BsaArchive.Normalize(folder).TrimEnd('/')+"/";
  var pending=new Queue<(string Dir,int Depth)>();pending.Enqueue((PathFor(folder),0));int visited=0;
  while(pending.TryDequeue(out var item)&&visited++<128&&found.Count<limit){Context.Cancellation.ThrowIfCancellationRequested();if(!Directory.Exists(item.Dir))continue;foreach(string f in Directory.EnumerateFiles(item.Dir,"*"+extension).Take(limit-found.Count))found.Add(Path.GetRelativePath(Root,f).Replace('\\','/'));if(item.Depth<depth)foreach(string d in Directory.EnumerateDirectories(item.Dir).Take(128))if((File.GetAttributes(d)&FileAttributes.ReparsePoint)==0)pending.Enqueue((d,item.Depth+1));}
  foreach(string archive in archives){if(prefix.StartsWith("skse/",StringComparison.OrdinalIgnoreCase)||!CouldContain(archive,prefix))continue;var index=Index(archive);if(index==null)continue;foreach(string name in index.Entries.Keys)if(name.StartsWith(prefix,StringComparison.OrdinalIgnoreCase)&&name.EndsWith(extension,StringComparison.OrdinalIgnoreCase)&&name[prefix.Length..].Count(c=>c=='/')<=depth){found.Add(name);if(found.Count>=limit)break;}if(found.Count>=limit)break;}
  return found.OrderBy(x=>x,StringComparer.OrdinalIgnoreCase).Take(limit).ToList();
 }
 readonly Dictionary<string,(long Size,long Time)> pluginMetadata=new(StringComparer.OrdinalIgnoreCase);
 void Track(string rel,string selected,string? archive,string reason){rel=rel.Replace('\\','/');dependencyPaths[rel]=selected;if(!origins.ContainsKey(rel)){bool plugin=ValidPlugin(Path.GetFileName(rel));var info=new FileInfo(selected);bool streamed=Path.GetExtension(rel).ToLowerInvariant() is ".nif" or ".dds";if(!streamed&&info.Length>(plugin?2L*1024*1024*1024:128L*1024*1024))throw new InvalidDataException("Resource size budget: "+rel);if(plugin)pluginMetadata[rel]=(info.Length,info.LastWriteTimeUtc.Ticks);origins[rel]=new(rel,selected,BackingPath(archive??selected),archive,reason+(plugin?"; plugin metadata only until selected by an effective record":""),plugin?"":ImportFiles.Digest(selected));}}
 public void BindHeadPartEvidence(IEnumerable<HeadPartRecords.Record> records){var material=new StringBuilder(EnvironmentKey);foreach(var record in records.Where(r=>!r.Generated).OrderBy(r=>r.Id,StringComparer.OrdinalIgnoreCase)){material.Append('|').Append(record.Id).Append(':').Append(record.Source);foreach(var field in record.Fields){material.Append(field.type).Append(Convert.ToHexString(System.Security.Cryptography.SHA256.HashData(field.data)));}if(origins.TryGetValue(record.Source,out var source)&&source.Sha256.Length==0)origins[record.Source]=source with{Sha256=ImportFiles.Digest(source.Selected),Reason="Effective HeadPart source plugin (content verified)"};}EnvironmentKey=Convert.ToHexString(System.Security.Cryptography.SHA256.HashData(Encoding.UTF8.GetBytes(material.ToString())));}
 public void VerifyCurrent(){Context.Cancellation.ThrowIfCancellationRequested();foreach(var item in environmentFiles)if(!File.Exists(item.Key)||ImportFiles.Digest(item.Key)!=item.Value)throw new IOException("Active resource environment changed during loading; retry required.");var archiveChecks=new Dictionary<string,BsaArchive>(StringComparer.OrdinalIgnoreCase);foreach(var item in origins.Values.ToList()){Context.Cancellation.ThrowIfCancellationRequested();string actual;if(item.Sha256.Length==0){if(!File.Exists(item.Selected)||!pluginMetadata.TryGetValue(item.Logical,out var proof)||new FileInfo(item.Selected).Length!=proof.Size||File.GetLastWriteTimeUtc(item.Selected).Ticks!=proof.Time)throw new IOException("Plugin environment changed during loading");continue;}if(item.Archive==null)actual=ImportFiles.Digest(item.Selected);else{if(!archiveChecks.TryGetValue(item.Archive,out var archive))archiveChecks[item.Archive]=archive=new BsaArchive(item.Archive,Context.Cancellation);if(!archive.Entries.TryGetValue(BsaArchive.Normalize(item.Logical),out var entry))throw new IOException("Archive entry changed during loading");actual=Convert.ToHexString(System.Security.Cryptography.SHA256.HashData(archive.Read(entry)));}if(actual!=item.Sha256)throw new IOException("Resource changed during loading: "+item.Logical);}}
 public bool AllowsPlugin(string plugin)=>!PluginOrderVerified||ActivePlugins.Contains(plugin,StringComparer.OrdinalIgnoreCase);
 public void Configure(IEnumerable<string> referencedPlugins){Context.Stage("environment");
  archives.Clear();ActivePlugins.Clear();PluginOrderVerified=false;string list=Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),"Skyrim Special Edition","plugins.txt");
  string ccc=Path.Combine(Path.GetDirectoryName(Root)!,"Skyrim.ccc");
  if(UsvfsObserved&&File.Exists(list)&&new FileInfo(list).Length<1024*1024){
   var order=ReadActivePluginList(list,ccc,name=>File.Exists(PathFor(name)));
   ActivePlugins.AddRange(order.Active);
   PluginOrderVerified=order.Usable;
   string backing=BackingPath(list);
   PluginListSource=list+" -> "+backing;
   Notes.Add("Observed plugin list: "+PluginListSource+"; usable active list: "+PluginOrderVerified+
    "; visible implicit plugins: "+order.ImplicitCount+". Plugin availability and dependencies are checked individually.");
  }
  if(ActivePlugins.Count==0)Notes.Add("Active MO2 plugin order unavailable; referenced plugins/masters only. Archive/record override order is not proven.");
  void Archive(string name){if(Path.GetFileName(name)!=name||!name.EndsWith(".bsa",StringComparison.OrdinalIgnoreCase))return;string path=PathFor(name);if(File.Exists(path)){archives.RemoveAll(p=>p.Equals(path,StringComparison.OrdinalIgnoreCase));archives.Add(path);}}
  string game=Path.GetDirectoryName(Root)!;EnginePath=File.Exists(Path.Combine(game,"SkyrimSE.exe"))?Path.Combine(game,"SkyrimSE.exe"):null;var inis=new[]{Path.Combine(game,"Skyrim.ini"),Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.MyDocuments),"My Games","Skyrim Special Edition","Skyrim.ini")};
  foreach(string ini in inis)if(File.Exists(ini)&&new FileInfo(ini).Length<1024*1024){string section="";foreach(string line in File.ReadLines(ini)){string text=line.Trim();if(text.StartsWith('['))section=text.Trim('[',']');int at=text.IndexOf('=');if(section.Equals("Archive",StringComparison.OrdinalIgnoreCase)&&at>0&&text[..at].StartsWith("sResourceArchiveList",StringComparison.OrdinalIgnoreCase))foreach(string name in text[(at+1)..].Split(','))Archive(name.Trim());}}
  // Explicit base-game defaults, used only when visible in this Data tree.
  if(archives.Count==0)foreach(string name in new[]{"Skyrim - Meshes0.bsa","Skyrim - Meshes1.bsa","Skyrim - Textures0.bsa","Skyrim - Textures1.bsa","Skyrim - Textures2.bsa","Skyrim - Textures3.bsa","Skyrim - Textures4.bsa","Skyrim - Textures5.bsa","Skyrim - Textures6.bsa","Skyrim - Textures7.bsa","Skyrim - Textures8.bsa"})Archive(name);
  foreach(string plugin in (ActivePlugins.Count>0?ActivePlugins:referencedPlugins).Where(ValidPlugin).Where(plugin=>File.Exists(PathFor(plugin))).Distinct(StringComparer.OrdinalIgnoreCase)){string stem=Path.GetFileNameWithoutExtension(plugin);Archive(stem+".bsa");Archive(stem+" - Main.bsa");Archive(stem+" - Textures.bsa");}
  if(archives.Count>2048)throw new InvalidDataException("Archive count budget");
  environmentFiles.Clear();foreach(var critical in new[]{list,ccc}.Concat(inis).Where(File.Exists))environmentFiles[critical]=ImportFiles.Digest(critical);var identity=new StringBuilder(Root+"|"+UsvfsObserved+"|"+PluginListSource);foreach(string file in new[]{list,ccc}.Concat(inis).Where(File.Exists))identity.Append('|').Append(BackingPath(file)).Append(':').Append(ImportFiles.Digest(file));foreach(var plugin in ActivePlugins){var file=PathFor(plugin);if(File.Exists(file)){var info=new FileInfo(file);identity.Append('|').Append(plugin).Append(':').Append(info.Length).Append(':').Append(info.LastWriteTimeUtc.Ticks);}}if(EnginePath!=null){environmentFiles[EnginePath]=ImportFiles.Digest(EnginePath);identity.Append('|').Append(environmentFiles[EnginePath]);}EnvironmentKey=Convert.ToHexString(System.Security.Cryptography.SHA256.HashData(Encoding.UTF8.GetBytes(identity.ToString())));Notes.Add("Observed environment key: "+EnvironmentKey+"; plugin order source: "+PluginListSource);
 }
 internal static (bool Usable,string[] Active,int ImplicitCount) ReadActivePluginList(string list,string ccc,Func<string,bool> visible){
  var rows=File.ReadLines(list).Select(line=>line.Trim()).Where(line=>line.Length>0&&!line.StartsWith('#'))
   .Select(line=>(Name:line.TrimStart('*').Trim(),Enabled:line.StartsWith('*'))).Where(row=>ValidPlugin(row.Name)).ToArray();
  if(rows.Length==0)return (false,[],0);
  var explicitNames=rows.GroupBy(row=>row.Name,StringComparer.OrdinalIgnoreCase)
   .ToDictionary(group=>group.Key,group=>group.All(row=>row.Enabled),StringComparer.OrdinalIgnoreCase);
  var implicitNames=new List<string>{"Skyrim.esm","Update.esm","Dawnguard.esm","HearthFires.esm","Dragonborn.esm"};
  if(File.Exists(ccc)&&new FileInfo(ccc).Length<1024*1024)
   implicitNames.AddRange(File.ReadLines(ccc).Select(line=>line.Trim()).Where(name=>ValidPlugin(name)&&explicitNames.GetValueOrDefault(name,true)));
  var forced=implicitNames.Where(visible).Distinct(StringComparer.OrdinalIgnoreCase).ToArray();
  return (true,forced.Concat(rows.Where(row=>explicitNames[row.Name]).Select(row=>row.Name))
   .Distinct(StringComparer.OrdinalIgnoreCase).ToArray(),forced.Length);
 }
 internal static bool ValidPlugin(string name)=>name.Length is >0 and <=260&&name.IndexOfAny(Path.GetInvalidFileNameChars())<0&&Path.GetFileName(name)==name&&Path.GetExtension(name).ToLowerInvariant() is ".esm" or ".esp" or ".esl";
 public string? Mesh(string rel)=>Find(rel.Replace('\\','/').StartsWith("meshes/",StringComparison.OrdinalIgnoreCase)?rel:"meshes/"+rel);
 public string? Texture(string rel)=>Find(rel.Replace('\\','/').StartsWith("textures/",StringComparison.OrdinalIgnoreCase)?rel:"textures/"+rel);
 public static string? Detect(){foreach(var start in new[]{Environment.CurrentDirectory,AppContext.BaseDirectory}){for(var d=new DirectoryInfo(start);d!=null;d=d.Parent){if(File.Exists(Path.Combine(d.FullName,"Skyrim.esm")))return d.FullName;if(File.Exists(Path.Combine(d.FullName,"Data","Skyrim.esm")))return Path.Combine(d.FullName,"Data");string ini=Path.Combine(d.FullName,"ModOrganizer.ini");if(File.Exists(ini)&&new FileInfo(ini).Length<1024*1024){foreach(var l in File.ReadLines(ini))if(l.StartsWith("gamePath=",StringComparison.OrdinalIgnoreCase)){string path=l[9..].Trim();if(path.StartsWith("@ByteArray(")&&path.EndsWith(')'))path=path[11..^1];path=path.Replace("\\\\","\\");if(Directory.Exists(Path.Combine(path,"Data")))return Path.Combine(path,"Data");}}}}return null;}
 public void Missing(string rel){Notes.Add("Resource unavailable: "+rel+". Not visible as loose data or in the configured BSA order; check the current profile/plugin resource or connect it manually.");}
}
