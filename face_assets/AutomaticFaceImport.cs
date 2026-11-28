using System.IO;
using System.Numerics;
using System.Text.Json;
namespace FaceAssets;
public enum ImportSeverity {Information,Warning,NeedsConfirmation,Error}
public sealed record ImportNotice(ImportSeverity Severity,string Area,string Code,string Detail);
public sealed record FaceCandidate(string Path,bool Compatible,bool Equivalent,string Detail)
{
 public string? InspectedHash {get;init;}
}
public sealed record PreparedFace(RaceMenuImport.Result Result,List<ImportNotice> Notices,MorphResources MorphResources);
public static class AutomaticFaceImport {
 // A preset import is always computed from its declared resources. Only an
 // explicitly supplied NIF may enter the optional Export merge path.
 public static PreparedFace Prepare(string slot,string root,ImportContext context,string? selectedExport=null,bool confirmed=false,IReadOnlyList<FacialPresets.Morph>? previewMorphs=null){
  context.Stage("preset");
  var result=RaceMenuImport.Load(slot,root,confirmed,selectedExport,context);
  var resources=result.Scene.Resources!;
  var notices=new List<ImportNotice>{new(ImportSeverity.Information,"face","connected","HeadParts connected: "+result.Scene.Parts.Count)};
  foreach(var diagnostic in result.Messages.Where(m=>m.StartsWith("HeadPart lookup failed: ",StringComparison.Ordinal)||
   m.StartsWith("HeadPart master reference rejected: ",StringComparison.Ordinal)||
   m.StartsWith("Preset HeadPart rejected: ",StringComparison.Ordinal)||m.StartsWith("Preset identifier rejected: ",StringComparison.Ordinal)))
   notices.Add(new(ImportSeverity.Warning,"face","headpart-lookup",diagnostic));
  foreach(var part in result.Scene.Parts.Where(p=>p.HeadPartOwnershipUnresolved))
   notices.Add(new(ImportSeverity.Warning,"face","shared-owner-unresolved",part.Name+" / "+part.Source+"; authored material retained, automatic HeadPart bindings deferred."));
  foreach(var missing in result.Scene.MissingHeadParts)
   notices.Add(new(ImportSeverity.Warning,Part(missing.Type),"headpart-missing",missing.Id+" / "+missing.EditorId));
  foreach(var missing in result.Scene.Parts.Where(p=>p.VisibleInPreview&&p.Opacity>0&&p.Diffuse==null))notices.Add(new(ImportSeverity.Warning,Part(missing.HeadPartType),"texture-missing",missing.TextureReference));
  foreach(var missing in result.Scene.Parts.Where(p=>p.VisibleInPreview&&p.Opacity>0&&p.Tri==null&&(p.PreviewRole==PreviewPartRole.Face||((p.PreviewRole is PreviewPartRole.Eye or PreviewPartRole.Lash or PreviewPartRole.Brow or PreviewPartRole.Mouth or PreviewPartRole.EyeLens or PreviewPartRole.EyeShadow)&&p.ExpressionTriReference.Length>0))))notices.Add(new(ImportSeverity.Warning,Part(missing.HeadPartType),"tri-missing",missing.Name));
  if(!result.Scene.Parts.Any(p=>p.HeadPartType==1))notices.Add(new(ImportSeverity.Warning,"face","face-unresolved","The principal face was not resolved. Safe parts remain available."));
  if(result.Scene.ExportedNifPath==null&&result.Messages.Any(m=>m.Contains("generation evidence")))notices.Add(new(ImportSeverity.NeedsConfirmation,"generated","generated-identity","Saved runtime IDs cannot establish the current generation."));
  if(result.Scene.ExportedNifPath==null&&result.Messages.Any(m=>m.Contains("Default face sliders/presets not reconstructed")||m.Contains("Default TRI morph unavailable")||m.Contains("Slider mapping unavailable")||m.Contains("Sculpt not applied")))notices.Add(new(ImportSeverity.Warning,"shape","partial-shape","Some source geometry could not be reconstructed."));
  foreach(var diagnostic in result.Messages.Where(m=>m.StartsWith("Geometry diagnostic:",StringComparison.Ordinal)))
   notices.Add(new(ImportSeverity.Warning,"shape","geometry-audit",diagnostic));
  context.Stage("morphs");var morphResources=new MorphResources(resources);foreach(var morph in previewMorphs??[]){context.Cancellation.ThrowIfCancellationRequested();if(morph.Backend=="MFEE")morphResources.Connect(result.Scene,morph.Name);}context.Stage("validation");resources.VerifyCurrent();if(ImportFiles.Digest(slot)!=result.Scene.JslotHash)throw new IOException("Preset changed while preparing preview");return new(result,notices,morphResources);
 }
 public static string Part(uint type)=>type switch{1=>"face",2=>"eyes",3=>"hair",6=>"brows",_=>"part"};
 public static FaceCandidate Inspect(FaceScene scene,string path){
  var exported=ExportedFace.Inspect(path,scene.Resources!);
  return InspectScenes(scene,exported,path) with{InspectedHash=exported.SourceHashes[Path.GetFullPath(path)]};
 }
 public static FaceCandidate InspectScenes(FaceScene scene,FaceScene exported,string path)
 {
  var matches=ExportedFace.MatchExisting(scene,exported).ToArray();
  var head=matches.Where(pair=>pair.Part.HeadPartType==1).OrderByDescending(pair=>pair.Source.Lighting.Type==4)
   .ThenByDescending(pair=>pair.Part.Reference.Length).FirstOrDefault();
  if(head.Part==null)
   return ExportedFace.MissingPrincipalHead(scene,exported)!=null
    ? new(path,true,false,"Principal face unavailable; declared Export Head name found. Confirmation required.")
    : new(path,false,false,"Face does not have a unique name, topology and UV match.");
  var anchor=ExportedFace.ExportToScene(head.Part,head.Source);
  // A matching principal head alone cannot prove a separate eye, brow or hair.
  // A partial view cannot authorize recovery. Also reject unmatched export
  // shapes (including runtime-generated ones) from automatic equivalence.
  bool complete=scene.MissingHeadParts.Count==0&&
   scene.Parts.Where(p=>p.VisibleInPreview).All(p=>!p.HeadPartOwnershipUnresolved&&matches.Any(pair=>pair.Part==p))&&
   exported.Parts.Where(p=>p.VisibleInPreview).All(p=>matches.Any(pair=>pair.Source==p));
  bool equivalent=complete &&
   matches.All(pair=>!ExportedFace.InPartFrame(pair.Part,pair.Source,anchor,out _)
    .Where((point,i)=>Vector3.Distance(point,pair.Part.Reference[i])>.0001f).Any());
  return new(path,true,equivalent,"Matched parts: "+matches.Length+"; equivalent evaluated parts: "+equivalent+(complete?"":"; incomplete coverage, confirmation required"));
 }
}
// Records explicit user choice by path; hashes are change diagnostics and legacy lookup evidence.
// A matching record never claims that topology alone proves character identity.
public static class FaceAssociations {
 public static string StorePath{get;set;}=Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),"FacialStudio","face-associations.json");
 sealed record Entry(string Slot,string Environment,string Nif,string NifHash,Dictionary<string,string> Dependencies,string? SlotPath=null);
 static readonly object gate=new();
 static List<Entry> Read(){try{if(!File.Exists(StorePath)||new FileInfo(StorePath).Length>1024*1024)return [];return JsonSerializer.Deserialize<List<Entry>>(File.ReadAllText(StorePath))?.Where(e=>e!=null&&e.Slot?.Length==64&&e.Environment?.Length==64&&e.Nif!=null&&e.NifHash?.Length==64&&e.Dependencies!=null&&e.Dependencies.Count<=1024&&e.Dependencies.All(k=>k.Key!=null&&k.Value?.Length==64)).Take(128).ToList()??[];}catch(Exception e)when(ImportFiles.Expected(e)){return [];}}
 internal static List<string> Preferred(string slot,GameResources resources){
  try{string hash=ImportFiles.Digest(slot);lock(gate)return Read()
   .Where(e=>File.Exists(e.Nif)&&(e.SlotPath!=null?e.SlotPath.Equals(Path.GetFullPath(slot),StringComparison.OrdinalIgnoreCase):e.Slot==hash&&e.Environment==resources.EnvironmentKey&&IsTrusted(slot,e.Nif,resources)))
   .Select(e=>e.Nif).Distinct(StringComparer.OrdinalIgnoreCase).ToList();}
  catch(Exception error)when(ImportFiles.Expected(error)){return [];}
 }
 public static void Forget(string slot){lock(gate){
  string full=Path.GetFullPath(slot);var rows=Read();string? digest=null;
  if(rows.Any(e=>e.SlotPath==null)&&File.Exists(full))try{digest=ImportFiles.Digest(full);}catch(Exception e)when(ImportFiles.Expected(e)){}
  if(rows.RemoveAll(e=>e.SlotPath!=null?e.SlotPath.Equals(full,StringComparison.OrdinalIgnoreCase):e.Slot==digest)==0)return;
  string temp=StorePath+Guid.NewGuid()+".tmp";try{File.WriteAllText(temp,JsonSerializer.Serialize(rows));File.Move(temp,StorePath,true);}finally{if(File.Exists(temp))File.Delete(temp);}
 }}
 public static bool IsTrusted(string slot,string nif,GameResources resources){try{lock(gate){string hash=ImportFiles.Digest(slot);var entry=Read().FirstOrDefault(e=>e.Slot==hash&&e.Environment==resources.EnvironmentKey&&e.Nif.Equals(Path.GetFullPath(nif),StringComparison.OrdinalIgnoreCase)&&e.NifHash==ImportFiles.Digest(nif));if(entry==null)return false;return entry.Dependencies.All(kv=>resources.Find(kv.Key) is string file&&ImportFiles.Digest(file)==kv.Value);}}catch(Exception e)when(ImportFiles.Expected(e)){return false;}}
 public static void Remember(string slot,string nif,GameResources resources,string? expectedSlot=null,string? expectedNif=null){lock(gate){var slotHash=ImportFiles.Digest(slot);var nifHash=ImportFiles.Digest(nif);if(expectedSlot!=null&&!slotHash.Equals(expectedSlot,StringComparison.OrdinalIgnoreCase)||expectedNif!=null&&!nifHash.Equals(expectedNif,StringComparison.OrdinalIgnoreCase))throw new IOException("Selected face association changed before saving.");var entry=new Entry(slotHash,resources.EnvironmentKey,Path.GetFullPath(nif),nifHash,resources.Origins.Where(o=>o.Sha256.Length==64).Take(1024).ToDictionary(o=>o.Logical,o=>o.Sha256,StringComparer.OrdinalIgnoreCase),Path.GetFullPath(slot));var rows=Read();rows.RemoveAll(e=>e.SlotPath!=null?e.SlotPath.Equals(entry.SlotPath,StringComparison.OrdinalIgnoreCase):e.Slot==entry.Slot&&e.Environment==entry.Environment);rows.Insert(0,entry);Directory.CreateDirectory(Path.GetDirectoryName(StorePath)!);string temp=StorePath+Guid.NewGuid()+".tmp";try{var selected=rows.Take(128).ToList();string json=JsonSerializer.Serialize(selected);while(System.Text.Encoding.UTF8.GetByteCount(json)>1024*1024&&selected.Count>1){selected.RemoveAt(selected.Count-1);json=JsonSerializer.Serialize(selected);}if(System.Text.Encoding.UTF8.GetByteCount(json)>1024*1024){ selected[0]=selected[0] with { Dependencies=new Dictionary<string,string>() };json=JsonSerializer.Serialize(selected); }File.WriteAllText(temp,json);File.Move(temp,StorePath,true);}finally{try{File.Delete(temp);}catch(IOException){}catch(UnauthorizedAccessException){}}}}
}
