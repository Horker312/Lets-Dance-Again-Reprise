using System.IO;
using System.Text;
using System.Text.RegularExpressions;
namespace FaceAssets;

// Erin controller creates HDPT records at runtime: these records do not exist in ErinRace.esm.
// Resolve ONLY a literal creation-log ID + declared INI mesh + unique existing texture.
// Enumeration indexes are never reverse engineered. A historical preset may use another generation.
public static class GeneratedHeadParts {
 public static List<HeadPartRecords.Record> Resolve(string id,GameResources r,List<string> notes,string? exportedUnique=null,string? presetEye=null)
 {
  if(!id.StartsWith("ErinRace.esm|",StringComparison.OrdinalIgnoreCase))return [];
  return ResolveCore(id,r,notes,exportedUnique,presetEye,false);
 }

 internal static List<HeadPartRecords.Record> ResolvePresetChoice(uint type,string choice,string gender,GameResources resources,List<string> notes)
 {
  string? sex=gender switch {"female"=>"F","male"=>"M",_=>null};
  string? label=type switch{2=>"Eyes",6=>"Eyebrows",_=>null};
  if(sex==null||label==null||!choice.StartsWith("Erin"+label+sex+"_",StringComparison.OrdinalIgnoreCase))return [];
  return ResolveCore(null,resources,notes,choice,type==2?choice:null,true,type);
 }

 static List<HeadPartRecords.Record> ResolveCore(string? id,GameResources r,List<string> notes,string? explicitName,string? presetEye,bool companion,uint expectedType=0)
 {
  var result=new List<HeadPartRecords.Record>();
  string unique;
  if(explicitName!=null)unique=explicitName;
  else{
   if(id==null||r.Find("SKSE/Plugins/ErinRace.log") is not string log||new FileInfo(log).Length>16*1024*1024)return result;
   string trace=File.ReadAllText(log);
   int session=trace.LastIndexOf("MuErinRace ",StringComparison.Ordinal);
   if(session>=0)trace=trace[session..];
   uint local=Convert.ToUInt32(id.Split('|')[1],16);
   var found=Regex.Matches(trace,@"Created new \w+ Form : ([0-9a-fA-F]+) ([^\r\n]+)",RegexOptions.CultureInvariant,TimeSpan.FromSeconds(1))
    .Where(m=>uint.TryParse(m.Groups[1].Value,System.Globalization.NumberStyles.HexNumber,null,out uint form)&&(form&0xffffff)==local)
    .Select(m=>m.Groups[2].Value.Trim()).Distinct().Take(2).ToArray();
   if(found.Length!=1){
    if(found.Length>1)notes.Add("Conflicting runtime HeadPart log IDs: "+id);
    return result;
   }
   unique=found[0];
  }
  // Export/runtime identities carry a generated ordinal. The companion has
  // the logical choice without an ordinal. The ordinal is never interpreted.
  string pattern=companion?@"^Erin(?:Eyes|Eyebrows)([MF])_([^/\\]+\.ini)_([^*]+)$":@"^Erin\w+([MF])_([^/\\]+\.ini)_(.+)\*([0-9]+)$";
  var parsed=Regex.Match(unique,pattern,RegexOptions.IgnoreCase|RegexOptions.CultureInvariant,TimeSpan.FromSeconds(1));
  if(!parsed.Success)return result;
  string iniName=parsed.Groups[2].Value;if(Path.GetFileName(iniName)!=iniName)return result;string? ini=r.Find("SKSE/Plugins/ErinRace/Headpart/"+iniName);if(ini==null||new FileInfo(ini).Length>1024*1024)return result;
  var fields=new Dictionary<string,List<string>>(StringComparer.OrdinalIgnoreCase);string section="";foreach(string line in File.ReadLines(ini)){string t=line.Split('#')[0].Trim();if(t.StartsWith('[')){section=t.Trim('[',']');continue;}int at=t.IndexOf('=');if(at<0)continue;string key=section+"/"+t[..at].Trim();if(!fields.TryGetValue(key,out var values))fields[key]=values=[];values.Add(t[(at+1)..].Trim());}
  string Get(string key)=>fields.GetValueOrDefault(key)?.FirstOrDefault()??"";
  uint type=Get("/Type").ToLowerInvariant() switch {"misc"=>0,"face"=>1,"eyes"=>2,"hair"=>3,"facialhair"=>4,"scar"=>5,"eyebrows"=>6,_=>uint.MaxValue};if(type==uint.MaxValue||companion&&type!=expectedType)return result;
  string sex=parsed.Groups[1].Value.ToUpperInvariant(),root=sex=="F"?"actors/Erin/":"actors/Erin/Male/";
  string? Texture(string folder,string token){if(folder.Length==0)return null;string rel="textures/actors/"+folder;bool sub=Get("Textures/SubFolder").Equals("true",StringComparison.OrdinalIgnoreCase);var candidates=r.EnumerateResources(rel,".dds",sub).ToList();var matches=candidates.Where(p=>(Path.GetFileName(Path.GetDirectoryName(p.Replace('/',Path.DirectorySeparatorChar))!)+"_"+Path.GetFileNameWithoutExtension(p.Replace('/',Path.DirectorySeparatorChar))).Equals(token,StringComparison.OrdinalIgnoreCase)).ToList();return matches.Count==1?matches[0]:null;}
  HeadPartRecords.Record Build(string section,int index,string recordId,uint partType){string Value(string suffix)=>fields.GetValueOrDefault(section+"/"+sex+"_"+suffix)?.ElementAtOrDefault(index)??"";var rec=new HeadPartRecords.Record{Generated=true,Id=recordId,Source="ErinRace.esm",Kind="HDPT"};void S(string tag,string value)=>rec.Fields.Add((tag,Encoding.UTF8.GetBytes(value+"\0")));S("EDID",unique);S("MODL",root+Value("Meshes"));rec.Fields.Add(("PNAM",BitConverter.GetBytes(partType)));rec.Fields.Add(("DATA",[(byte)(sex=="F"?4:2)]));foreach(var (n,key) in new[]{(0,"Races"),(1,"Expression"),(2,"Chargen")})if(Value(key).Length>0){rec.Fields.Add(("NAM0",BitConverter.GetBytes(n)));S("NAM1",root+Value(key));}return rec;}
  if(Get("Meshes/"+sex+"_Meshes").Length==0)return result;string identity=companion?"preset:"+unique:explicitName==null?id!:"exported:"+unique;var main=Build("Meshes",0,identity,type);
  string explicitTexture=Get("Textures/"+(sex=="F"?"Female":"Male")+"_Diffuse");string? texture=explicitTexture.Length>0?"textures/actors/"+explicitTexture:Texture(Get("Textures/Folder"),parsed.Groups[3].Value);
  if(type==2&&explicitName!=null&&presetEye is {Length:>0})
  {
   string family=unique[..parsed.Groups[3].Index];
   if(texture!=null&&!presetEye.Equals(family+parsed.Groups[3].Value,StringComparison.OrdinalIgnoreCase))
    notes.Add("Erin preset eye choice differs from the resolved Export Head eye; retained the export: "+unique);
   else if(presetEye.StartsWith(family,StringComparison.OrdinalIgnoreCase))
   {
    string token=presetEye[family.Length..];
    string folder=Get("Textures/Folder");
    string? chosen=null;
    try{chosen=Texture(folder,token)??RelocatedPresetEye(r,folder,family,token,companion);}
    catch(Exception error)when(ImportFiles.Expected(error)||error is RegexMatchTimeoutException)
    {notes.Add("Erin preset eye DDS lookup failed: "+error.Message);}
    if(chosen!=null)
    {
     texture=chosen;
     main.Fields.Add(("DSET",[1]));
     notes.Add("Erin preset eye DDS: "+presetEye+" -> "+chosen);
    }
    else notes.Add("Erin preset eye DDS unresolved: "+presetEye);
   }
  }
  if(companion&&texture==null)return result;
  if(companion&&type==6)main.Fields.Add(("DSET",[1]));
  if(texture==null)notes.Add("Runtime HeadPart texture cannot be uniquely resolved: "+unique);main.Fields.Add(("DSGN",[1]));if(texture!=null)main.Fields.Add(("DSDF",Encoding.UTF8.GetBytes(texture+"\0")));result.Add(main);
  int extra=fields.GetValueOrDefault("ExtraMeshes/"+sex+"_Meshes")?.Count??0;
  if(extra>16)throw new InvalidDataException("Generated HeadPart extras budget");
  for(int i=0;i<extra;i++)
  {
   var rec=Build("ExtraMeshes",i,identity+"#"+i,0);
   string extraDiffuse=fields.GetValueOrDefault("ExtraTextures/"+(sex=="F"?"Female":"Male")+"_Diffuse")?.ElementAtOrDefault(i)??"";
   if(extraDiffuse.Length>0)
   {
    rec.Fields.Add(("DSDF",Encoding.UTF8.GetBytes("textures/actors/"+extraDiffuse+"\0")));
    // Exported extras use their own INI and texture identity, distinct from the main HDPT.
    string relative=extraDiffuse.Replace('\\','/');
    string file=Path.GetFileNameWithoutExtension(relative);
    string folder=Path.GetFileName(Path.GetDirectoryName(relative))??"";
    if(folder.Length>0&&file.Length>0)rec.GeneratedExportStem=$"ErinExtra_{iniName}_{folder}_{file}";
   }
   result.Add(rec);
  }
  notes.Add((companion?"Erin companion preset HeadPart: ":explicitName==null?"Runtime HeadPart resolved from visible Erin controller log + INI (saved-generation identity is NOT proven): ":"Exported HeadPart unique name + INI: ")+identity+" -> "+unique+" / "+texture);return result;
 }
 // An older companion can name a previous subfolder. Consult the observed
 // generated identity, and only accept a uniquely matching DDS in the declared
 // texture root. Never use the generation number or a global basename search.
 static string? RelocatedPresetEye(GameResources resources,string folder,string family,string token,bool companion=false)
 {
  if(folder.Length==0)return null;
  string root="textures/actors/"+folder.Replace('\\','/').TrimEnd('/');
  // Companion is a saved logical identity, not a runtime FormID. A unique
  // suffix within its declared texture root may survive an old subfolder name.
  // Other callers retain the controller-log evidence requirement.
  int separator=token.IndexOf('_');
  if(companion&&separator>0&&separator==token.LastIndexOf('_')&&separator<token.Length-1)
  {
   string stem=token[(separator+1)..];
   var choices=resources.EnumerateResources(root,".dds",true)
    .Where(p=>stem.Equals(Path.GetFileNameWithoutExtension(p),StringComparison.OrdinalIgnoreCase))
    .Distinct(StringComparer.OrdinalIgnoreCase).Take(2).ToArray();
   if(choices.Length==1)return choices[0];
   if(choices.Length>1)return null;
  }
  if(resources.Find("SKSE/Plugins/ErinRace.log") is not string log||new FileInfo(log).Length>16*1024*1024)return null;
  string trace=File.ReadAllText(log);
  int session=trace.LastIndexOf("MuErinRace ",StringComparison.Ordinal);
  if(session>=0)trace=trace[session..];
  var generated=Regex.Matches(trace,@"Created new Eyes[FM] Form : [0-9a-fA-F]+ ([^\r\n]+?)\*[0-9]+(?=\s|$)",
    RegexOptions.CultureInvariant,TimeSpan.FromSeconds(1)).Select(match=>match.Groups[1].Value)
   .ToHashSet(StringComparer.OrdinalIgnoreCase);
  string rootName=root[(root.LastIndexOf('/')+1)..];
  var matches=resources.EnumerateResources(root,".dds",false)
   .Where(path=> {
    string stem=Path.GetFileNameWithoutExtension(path);
    return token.EndsWith("_"+stem,StringComparison.OrdinalIgnoreCase)&&generated.Contains(family+rootName+"_"+stem);
   }).Take(2).ToArray();
  return matches.Length==1?matches[0]:null;
 }
 public static Dictionary<uint,string> PresetChoices(string slot,GameResources resources,List<string> notes)
 {
  var stem=Path.GetFileNameWithoutExtension(slot);
  if(resources.Find($"SKSE/Plugins/ErinRace/Preset/{stem}.ini") is not string file||new FileInfo(file).Length>256*1024)return [];
  var entries=File.ReadLines(file).Select(line=>line.Split(';',2)[0].Split('=',2,StringSplitOptions.TrimEntries))
   .Where(row=>row.Length==2&&row[0].Equals("HeadPartUniqueID",StringComparison.OrdinalIgnoreCase))
   .SelectMany(row=>Regex.Split(row[1],@",\s*(?=\d+\|)",RegexOptions.CultureInvariant,TimeSpan.FromSeconds(1)));
  var choices=new Dictionary<uint,string>();
  var ambiguous=new HashSet<uint>();
  foreach(var entry in entries)
  {
   var pair=entry.Split('|',2,StringSplitOptions.TrimEntries);
   if(pair.Length!=2||!uint.TryParse(pair[0],out uint type)||pair[1].Length is <1 or >=512||ambiguous.Contains(type))continue;
   if(!choices.TryAdd(type,pair[1])&&!choices[type].Equals(pair[1],StringComparison.OrdinalIgnoreCase))
   {
    ambiguous.Add(type);
    choices.Remove(type);
    notes.Add("Erin preset HeadPart selection is ambiguous for slot "+type);
   }
  }
  return choices;
 }
}
