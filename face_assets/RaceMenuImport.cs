using System.IO;using System.Text.Json;using System.Numerics;using System.Globalization;
namespace FaceAssets;
public static class RaceMenuImport {
 public sealed record RaceSelection(string PresetPath,string PresetHash,string Gender,FaceScene.RaceChoice[] Choices,string? SuggestedRaceId);
 // Only a committed scene with the same preset identity and still-valid playable race may be reused.
 public static bool TryReuseRace(FaceScene? scene,RaceSelection request,out string? choice){
  choice=null;
  if(scene?.JslotPath is not string path||!path.Equals(request.PresetPath,StringComparison.OrdinalIgnoreCase)||
     !string.Equals(scene.JslotHash,request.PresetHash,StringComparison.OrdinalIgnoreCase))return false;
  string id=scene.SelectedRaceId??"";
  if(id.Length>0&&!request.Choices.Any(r=>r.Id.Equals(id,StringComparison.OrdinalIgnoreCase)))return false;
  // A previously automatic selection can remain automatic only if it still resolves unambiguously.
  if(id.Length==0&&(request.SuggestedRaceId==null||!string.Equals(scene.EvaluatedRaceId,request.SuggestedRaceId,StringComparison.OrdinalIgnoreCase)))return false;
  choice=id;return true;
 }
 public sealed record Result(FaceScene Scene,List<string> Messages,int MorphsApplied,int SculptVertices){public string Status=>Messages.Count==0?"Loaded":"Partial";public int DefaultMorphApplications{get;init;} public int CustomMorphApplications=>MorphsApplied-DefaultMorphApplications;public string Summary=>Status+" · default morph applications: "+DefaultMorphApplications+" · custom morph applications: "+CustomMorphApplications+" · sculpt vertices: "+SculptVertices+"\n"+string.Join("\n",Messages);}
 public static Result Load(string path,string dataRoot,bool allowDeclaredReferenceDifference=false,string? exportedNif=null,ImportContext? context=null){context??=new();context.Stage("preset");if(new FileInfo(path).Length>16*1024*1024)throw new InvalidDataException("jslot exceeds 16 MiB");byte[] snapshot=File.ReadAllBytes(path);if(snapshot.Length>16*1024*1024)throw new InvalidDataException("jslot exceeds 16 MiB");string snapshotHash=Convert.ToHexString(System.Security.Cryptography.SHA256.HashData(snapshot));using var document=JsonDocument.Parse(snapshot,new JsonDocumentOptions{MaxDepth=48});var j=document.RootElement;if(j.ValueKind!=JsonValueKind.Object||!j.TryGetProperty("version",out var version)||version.GetProperty("formatVersion").GetInt32()!=3||version.GetProperty("signature").GetUInt32()!=1163086675||!j.TryGetProperty("headParts",out var headParts)||headParts.ValueKind!=JsonValueKind.Array||headParts.GetArrayLength()>128)throw new InvalidDataException("Unsupported/damaged RaceMenu jslot schema (expected SKSE format 3)");
 JslotSchema.Validate(j);var resources=new GameResources(dataRoot,context);var notes=new List<string>();var presetTextures=RaceMenuFaceTextures.Read(j,notes);var expressions=new Dictionary<string,TriFace>(StringComparer.OrdinalIgnoreCase);
 TriFace ReadTri(string file,IReadOnlySet<string>? selected=null){
  context.Cancellation.ThrowIfCancellationRequested();
  if(selected!=null)return TriFace.Read(file,selected,context.Cancellation);
  if(!expressions.TryGetValue(file,out var tri))expressions[file]=tri=TriFace.Read(file,cancellation:context.Cancellation);
  return tri;
 }
 string? Mesh(string name){try{return resources.Mesh(name);}catch(OperationCanceledException){throw;}catch(Exception e)when(ImportFiles.Expected(e)){notes.Add("Mesh resource rejected: "+name+" / "+e.Message);return null;}}string? Texture(string name){try{return resources.Texture(name);}catch(OperationCanceledException){throw;}catch(Exception e)when(ImportFiles.Expected(e)){notes.Add("Texture resource rejected: "+name+" / "+e.Message);return null;}}var db=new HeadPartRecords(resources);
 var references=new List<(string Original,string Key,bool? SavedLight)>();
 var savedMods=j.TryGetProperty("mods",out var modList)&&modList.ValueKind==JsonValueKind.Array
  ?modList.EnumerateArray().ToDictionary(m=>m.GetProperty("index").GetUInt32(),m=>m.GetProperty("name").GetString()!)
  :new Dictionary<uint,string>();
 foreach(var part in headParts.EnumerateArray()){
  try{
   if(part.TryGetProperty("formIdentifier",out var identifier)){
    if(identifier.ValueKind!=JsonValueKind.String)throw new InvalidDataException("Invalid named HeadPart identifier.");
    string original=identifier.GetString()!;
    references.Add((original,HeadPartRecords.Canonical(original),null));
   }else if(part.TryGetProperty("formId",out var raw)&&raw.TryGetUInt32(out uint value)){
    bool compact=(value>>24)==0xfe;
    uint partial=compact?value>>12:value>>24;
    if(partial==0xff||!savedMods.TryGetValue(partial,out var plugin))
     throw new InvalidDataException($"Saved mod index {partial:X} missing for {value:X8}.");
    string named=$"{plugin}|{value&0xffffff:X6}";
    references.Add(($"{value:X8} in {plugin}",HeadPartRecords.Canonical(named),compact));
   }else throw new InvalidDataException("HeadPart identifier unavailable.");
  }catch(Exception error)when(ImportFiles.Expected(error)){notes.Add("Preset identifier rejected: "+error.Message);}
 }
 j.TryGetProperty("actor",out var actor);
 string? headTexture=null;
 bool explicitHeadTexture=false;
 if(actor.ValueKind==JsonValueKind.Object&&actor.TryGetProperty("headTexture",out var textureId)&&textureId.ValueKind==JsonValueKind.String){
  explicitHeadTexture=true;
  try{headTexture=HeadPartRecords.Canonical(textureId.GetString()!);}
  catch(Exception error)when(ImportFiles.Expected(error)){notes.Add("Head texture identifier rejected: "+error.Message);}
 }
 string[] requested=references.Select(row=>row.Key.Split('|')[0])
  .Concat(headTexture==null?[]:new[]{headTexture.Split('|')[0]}).Distinct(StringComparer.OrdinalIgnoreCase).ToArray();
 var savedPlugins=SavedPluginNames(j,savedMods.Values,notes);
 // RaceMenu's own morph registration normally comes from RaceMenu.bsa, even
 // when no saved HeadPart comes from RaceMenu. Active MO2 order takes priority.
 var registrationPlugins=savedPlugins.Append("RaceMenu.esp");
 resources.Configure(requested.Concat(registrationPlugins));context.Stage("plugins");
 foreach(string plugin in requested)db.Load(plugin);
 resources.Configure(db.LoadedPlugins.Concat(registrationPlugins));
 if(resources.ActivePlugins.Count>0)db.Overrides(resources.ActivePlugins);
 if(headTexture!=null)headTexture=db.ResolvePresetIdentifier(headTexture,null,notes);

 var ids=new List<string>();
 var all=new List<HeadPartRecords.Record>();
 var seen=new HashSet<string>(StringComparer.OrdinalIgnoreCase);
 var recoveredRoots=new HashSet<string>(StringComparer.OrdinalIgnoreCase);
 var pendingGenerated=new List<(string Id,string Detail,int Position)>();bool raceConfirmed=false;
 void Add(string id,string original,int depth){
  if(depth>16||all.Count>=128)throw new InvalidDataException("HeadPart extra/cycle budget");
  if(!seen.Add(id))return;
  var lookup=db.LookupHeadPart(id,original);
  if(lookup.Status is HeadPartRecords.LookupStatus.Missing or HeadPartRecords.LookupStatus.PluginMissing){
   if(!raceConfirmed){pendingGenerated.Add((id,lookup.Detail,all.Count));return;}
   var generated=HeadPartAdapters.Resolve(id,resources,notes);
   if(generated.Count>0){all.AddRange(generated);return;}
  }
  if(lookup.Status!=HeadPartRecords.LookupStatus.Found){notes.Add("HeadPart lookup failed: "+lookup.Detail);return;}
  var record=lookup.Record!;
  all.Add(record);
  foreach(var field in record.Fields.Where(f=>f.type=="HNAM"&&f.data.Length==4)){
   uint fileId=BitConverter.ToUInt32(field.data);
   if(fileId==0)continue;
   try{Add(db.Reference(record.Source,fileId),$"{record.Id} HNAM {fileId:X8}",depth+1);}
   catch(Exception error)when(ImportFiles.Expected(error)){notes.Add("HeadPart master reference rejected: "+error.Message);}
  }
 }
 foreach(var reference in references){
  try{
   string id=db.ResolvePresetIdentifier(reference.Key,reference.SavedLight,notes);
   ids.Add(id);
   Add(id,reference.Original,0);
  }catch(Exception error)when(ImportFiles.Expected(error)){notes.Add($"Preset HeadPart rejected: {reference.Original}; {error.Message}");}
 }
 context.Stage("headparts");
 HeadPartRecords.Record? Principal(){var heads=all.Where(r=>r.Number("PNAM")==1&&r.Text("MODL").Length>0).Take(2).ToArray();return heads.Length==1?heads[0]:null;}
 string Sex(HeadPartRecords.Record? head){
  int flags=(head?.Fields.FirstOrDefault(f=>f.type=="DATA").data?.FirstOrDefault()??0)&6;
  if(flags is 0 or 6){
   var authored=all.Where(record=>!record.Generated&&record.Number("PNAM") is 1 or 2 or 3 or 4 or 6)
    .Select(record=>(record.Fields.FirstOrDefault(f=>f.type=="DATA").data?.FirstOrDefault()??0)&6)
    .Where(value=>value is 2 or 4).Distinct().Take(2).ToArray();
   if(authored.Length==1)flags=authored[0];
  }
  return flags==4?"female":flags==2?"male":"unknown";
 }
 var faceRecord=Principal();string gender=Sex(faceRecord);
 HeadPartRecords.Record[] compatibleRaces=[];
 if(faceRecord!=null)
  try{compatibleRaces=db.ResolveFaceRaces(faceRecord);}
  catch(Exception error)when(ImportFiles.Expected(error)){notes.Add("Race registration context unavailable: "+error.Message);}
 var compatibleIds=compatibleRaces.Select(r=>r.Id).ToHashSet(StringComparer.OrdinalIgnoreCase);
 var playerRaces=db.Records.Where(r=>r.IsPlayerCreationRace&&r.Text("EDID").Length>0)
  .OrderByDescending(r=>compatibleIds.Contains(r.Id)).ThenBy(r=>r.Text("EDID"),StringComparer.OrdinalIgnoreCase).ThenBy(r=>r.Id,StringComparer.OrdinalIgnoreCase).ToArray();
 var raceCandidates=db.PlayerRaceCandidates(compatibleRaces,notes);
 var playerChoices=playerRaces.Select(r=>new FaceScene.RaceChoice(r.Id,r.Text("EDID"),compatibleIds.Contains(r.Id))).ToArray();
 string? selectedRaceId=context.SelectedRaceId;
 // New jslot imports pause here, using the same parsed preset and plugin database.
 // Explicit saved choices and noninteractive callers never open a dialog.
 if(context.SelectRace!=null&&selectedRaceId==null){
  context.Stage("race");
  selectedRaceId=context.SelectRace(new(Path.GetFullPath(path),snapshotHash,gender,playerChoices,raceCandidates.Length==1?raceCandidates[0].Id:null));
  if(selectedRaceId==null)throw new OperationCanceledException("Race selection cancelled.",context.Cancellation);
  context.Cancellation.ThrowIfCancellationRequested();
  if(ImportFiles.Digest(path)!=snapshotHash)throw new IOException("Preset changed during race selection; retry required.");
  resources.VerifyCurrent();
 }
 if(selectedRaceId is {Length:>0} selectedRace){
  var chosen=playerRaces.SingleOrDefault(r=>r.Id.Equals(selectedRace,StringComparison.OrdinalIgnoreCase));
  if(chosen==null)throw new InvalidDataException("Selected player race is not available or not playable: "+selectedRace);
  raceCandidates=[chosen];
  notes.Add("Explicit player race selected: "+chosen.Id+" ("+chosen.Text("EDID")+")");
 
 }

 context.Stage("parts");raceConfirmed=true;
 var nodeTransforms=RaceMenuNodeTransforms.Read(j,resources,notes);
 int generatedInserted=0;
 foreach(var pending in pendingGenerated){
  context.Cancellation.ThrowIfCancellationRequested();
  try{
   var generated=HeadPartAdapters.Resolve(pending.Id,resources,notes);
   if(generated.Count>0){all.InsertRange(pending.Position+generatedInserted,generated);generatedInserted+=generated.Count;}else notes.Add("HeadPart lookup failed: "+pending.Detail);
  }catch(Exception error)when(ImportFiles.Expected(error)||error is System.Text.RegularExpressions.RegexMatchTimeoutException){notes.Add("Preset HeadPart rejected: "+pending.Id+"; "+error.Message);}
 }
 Dictionary<uint,string> erinChoices=[];
 if(all.Any(record=>record.Number("PNAM")==1&&record.Id.StartsWith("ErinRace.esm|",StringComparison.OrdinalIgnoreCase)))
  try{erinChoices=GeneratedHeadParts.PresetChoices(path,resources,notes);}
  catch(Exception error)when(ImportFiles.Expected(error)||error is System.Text.RegularExpressions.RegexMatchTimeoutException){notes.Add("Erin HeadPart choices could not be read: "+error.Message);}
 string? declaredEye=erinChoices.GetValueOrDefault(2u);
 FaceScene? inspectedExport=null;
 // Runtime-generated records must not be inferred from an unconfirmed export.
 if(exportedNif!=null&&allowDeclaredReferenceDifference){var exported=inspectedExport=ExportedFace.Inspect(exportedNif,resources);foreach(var shape in exported.Parts){var records=HeadPartAdapters.FromExport(ids,shape.Name,resources,notes,declaredEye);if(records.Count==0)continue;uint type=records[0].Number("PNAM");var oldIds=all.Where(r=>r.Fields.Any(f=>f.type=="DSGN")&&r.Number("PNAM")==type).Select(r=>r.Id).ToList();all.RemoveAll(r=>oldIds.Any(id=>r.Id==id||r.Id.StartsWith(id+"#",StringComparison.Ordinal)));records[0].Id="exported:"+shape.Name;all.AddRange(records);}}
 // Generated HDPT can contain a principal face. The dialog uses authored metadata;
 // finalize the actual head/sex after resolving generated records, without overriding a manual choice.
 var finalHead=Principal();
 if(!ReferenceEquals(finalHead,faceRecord)){
  faceRecord=finalHead;
  compatibleRaces=[];
  if(faceRecord!=null)try{compatibleRaces=db.ResolveFaceRaces(faceRecord);}catch(Exception error)when(ImportFiles.Expected(error)){notes.Add("Race registration context unavailable: "+error.Message);}
  compatibleIds=compatibleRaces.Select(r=>r.Id).ToHashSet(StringComparer.OrdinalIgnoreCase);
  if(string.IsNullOrEmpty(selectedRaceId))raceCandidates=db.PlayerRaceCandidates(compatibleRaces,notes);
  playerChoices=playerRaces.Select(r=>new FaceScene.RaceChoice(r.Id,r.Text("EDID"),compatibleIds.Contains(r.Id))).ToArray();
 }
 gender=Sex(faceRecord);
 if(faceRecord==null)notes.Add("Face HeadPart unresolved or ambiguous; remaining parts were loaded independently.");
 if(gender=="unknown")notes.Add("HeadPart sex flags are ambiguous; sex-specific custom slider mappings were not guessed.");
 if(selectedRaceId is {Length:>0}&&!compatibleIds.Contains(selectedRaceId))notes.Add("Selected race is not declared compatible with the saved face HeadPart; geometry may differ.");
 if(raceCandidates.Length==0)notes.Add("No playable compatible race inferred; select a player race explicitly.");
 string? raceEditorId=raceCandidates.Length==1?raceCandidates[0].Text("EDID"):null;
 if(raceEditorId!=null)notes.Add("Race registration resolved for sole valid race: "+raceEditorId);
 if(faceRecord?.Id.StartsWith("ErinRace.esm|",StringComparison.OrdinalIgnoreCase)==true)
  foreach(var (slotType,choice) in erinChoices.Where(kv=>kv.Key is 2 or 6))
  {
   if(all.Any(record=>record.Number("PNAM")==slotType&&(!record.Generated||record.Id.StartsWith("exported:",StringComparison.OrdinalIgnoreCase))))continue;
   string label=slotType==2?"eye":"brow";
   try{
    var authored=GeneratedHeadParts.ResolvePresetChoice(slotType,choice,gender,resources,notes);
    if(authored.Count==0){notes.Add($"Erin preset {label} DDS unresolved: {choice}");continue;}
    var superseded=all.Where(record=>record.Generated&&record.Number("PNAM")==slotType).Select(record=>record.Id).ToArray();
    all.RemoveAll(record=>superseded.Any(id=>record.Id==id||record.Id.StartsWith(id+"#",StringComparison.Ordinal)));
    all.AddRange(authored);
    // A saved logical slot replaces the same previously resolved generated slot.
    // A wholly unknown FormID has no proven type: do not use it as evidence
    // to substitute unrelated race default parts (e.g. an absent hair).
    foreach(string prior in superseded.Where(id=>ids.Contains(id,StringComparer.OrdinalIgnoreCase)))
     recoveredRoots.Add(prior);
   }catch(Exception error)when(ImportFiles.Expected(error)||error is System.Text.RegularExpressions.RegexMatchTimeoutException){
    notes.Add($"Erin preset {label} DDS unresolved: {choice} / {error.Message}");
   }
  }
 var defaults=EngineFaceMappings.Load(resources);
 var raceMorphs=new HashSet<string>(StringComparer.OrdinalIgnoreCase);
 try{
  var names=raceCandidates.Select(db.ResolveMorphRace).ToArray();
  for(int i=0;i<raceCandidates.Length;i++)
   notes.Add($"Race candidate: {raceCandidates[i].Id} ({raceCandidates[i].Text("EDID")}) / inferred sex={gender} / morph race={names[i]??"unresolved"}; actor race and face-data inheritance require runtime confirmation.");
  if(names.All(name=>name!=null))raceMorphs.UnionWith(names.OfType<string>());
  else notes.Add("Race base morph deferred: at least one candidate's morph-race inheritance is unresolved.");
 }catch(Exception error)when(ImportFiles.Expected(error)){notes.Add("Race morph context unavailable: "+error.Message);}
 float? actorWeight=null;
 if(actor.ValueKind==JsonValueKind.Object&&actor.TryGetProperty("weight",out var weight))
 {
  if(weight.ValueKind==JsonValueKind.Number&&weight.TryGetSingle(out float number)&&float.IsFinite(number)&&number is >=0 and <=100)
   actorWeight=number;
  else notes.Add("Preset actor weight rejected: expected 0–100.");
 }

 // RaceMenu starts with the race/sex defaults. Only fill a missing type when
 // every candidate race agrees and every explicitly saved root is resolved.
 // A paired Export changes the final geometry, not the race/sex defaults.
 // Keep the same unanimous defaults in both paths; skin is independent of missing parts.
 bool allRootsResolved=ids.Count==headParts.GetArrayLength()&&
    ids.All(id=>recoveredRoots.Contains(id)||all.Any(part=>part.Id.Equals(id,StringComparison.OrdinalIgnoreCase)));
 if(raceCandidates.Length>0&&gender!="unknown")
  try{
   var defaultsByRace=raceCandidates.Select(race=>db.ReadRaceDefaultHead(race,gender)).ToArray();
   try{
    string? defaultTexture=defaultsByRace[0].FaceTexture;
    if(!explicitHeadTexture&&faceRecord?.Fields.Any(f=>f.type=="TNAM"&&f.data.Length==4&&BitConverter.ToUInt32(f.data)!=0)!=true&&
       defaultTexture!=null&&defaultsByRace.All(row=>string.Equals(row.FaceTexture,defaultTexture,StringComparison.OrdinalIgnoreCase))&&
       db.Get(defaultTexture) is {Kind:"TXST"} tx&&(tx.Flags&0x20)==0)
    {
     headTexture=defaultTexture;
     notes.Add("Race default face texture applied: "+defaultTexture);
    }
   }catch(Exception error)when(ImportFiles.Expected(error)){notes.Add("Race default face texture unavailable: "+error.Message);}
   if(!allRootsResolved)notes.Add("Race default HeadParts not substituted for unresolved saved roots; independent face texture can still be applied.");
   else{
    var availableTypes=all.Where(part=>!part.IsExtraPart)
     .Select(part=>part.Number("PNAM")).ToHashSet();
    int sexBit=gender=="male"?2:4;
    var defaultRecords=defaultsByRace.Select(row=>row.HeadParts.Select(db.Get)
     .OfType<HeadPartRecords.Record>().Where(r=>r.Kind=="HDPT"&&(r.Flags&0x20)==0&&!r.IsExtraPart&&
      r.Number("PNAM")!=1&&r.Number("PNAM")<=6&&r.Text("MODL").Length>0&&
      ((r.Fields.FirstOrDefault(f=>f.type=="DATA").data?.FirstOrDefault()??0)&sexBit)!=0).ToArray()).ToArray();
    foreach(uint type in defaultRecords.SelectMany(row=>row.Select(r=>r.Number("PNAM"))).Distinct().Order())
    {
     if(availableTypes.Contains(type))continue;
     var choices=defaultRecords.Select(row=>row.Where(r=>r.Number("PNAM")==type).ToArray()).ToArray();
     if(choices.Any(row=>row.Length!=1)||!choices.All(row=>row[0].Id.Equals(choices[0][0].Id,StringComparison.OrdinalIgnoreCase)))
     {notes.Add($"Race default HeadPart ambiguous for slot {type}; no default guessed.");continue;}
     var record=choices[0][0];
     Add(record.Id,"RACE default "+record.Id,0);
     availableTypes.Add(type);
     notes.Add("Race default HeadPart applied: "+record.Id+" / "+record.Text("EDID"));
    }
   }
  }catch(Exception error)when(ImportFiles.Expected(error)){notes.Add("Race default HeadPart or texture unavailable: "+error.Message);}
 resources.BindHeadPartEvidence(all.Concat(raceCandidates));
 var partRoots=db.PartRoots(all);
 var hairIds=db.HairRecords(all,partRoots);
 bool erin=faceRecord?.Id.StartsWith("ErinRace.esm|",StringComparison.OrdinalIgnoreCase)==true;
 var complexion=erin?ErinComplexion.Read(path,gender,resources,notes):[];
 var expressionSuffix=erin?ErinExpressionSet.ReadSuffix(path,resources,notes):null;
 string? facePath=faceRecord==null?null:Mesh(faceRecord.Text("MODL"));
 var scene=new FaceScene{DeclaredHeadPartRoots=all.Where(r=>!r.IsExtraPart).GroupBy(r=>r.Number("PNAM")).ToDictionary(g=>g.Key,g=>g.Select(r=>r.Id).Distinct(StringComparer.OrdinalIgnoreCase).ToArray()),DeclaredHeadPartMembership=partRoots,Resources=resources,TextureRoot=resources.Root,SelectedRaceId=string.IsNullOrEmpty(selectedRaceId)?null:selectedRaceId,EvaluatedRaceId=raceCandidates.Length==1?raceCandidates[0].Id:null,PlayerRaces=playerChoices};
 if(facePath!=null)try{scene.AddNif(facePath);notes.Add("Face backing file: "+GameResources.BackingPath(facePath));}
 catch(Exception e)when(ImportFiles.Expected(e)){notes.Add("Base face resource rejected: "+e.Message);facePath=null;}
 if(facePath==null&&faceRecord!=null)notes.Add("Base face resource unavailable: "+faceRecord.Text("MODL"));
 scene.JslotPath=Path.GetFullPath(path);scene.JslotHash=snapshotHash;scene.JslotRoot=resources.Root;scene.JslotReferenceConfirmed=allowDeclaredReferenceDifference;scene.JslotDeclaredTopology=context.AcceptDeclaredTopology;int morphsApplied=0,defaultMorphApplications=0,sculptVertices=0;
 var customByName=new Dictionary<string,JsonElement>(StringComparer.OrdinalIgnoreCase);
 if(j.TryGetProperty("morphs",out var morphs)&&morphs.TryGetProperty("custom",out var cm)&&cm.ValueKind==JsonValueKind.Array)
 {
  foreach(var entry in cm.EnumerateArray())
  {
   string? name=entry.GetProperty("name").GetString();
   if(string.IsNullOrWhiteSpace(name)||name.Length>512||name.Contains('\0'))throw new InvalidDataException("Invalid custom morph name");
   customByName[name]=entry;
  }
 }
 var custom=customByName.Values;
 var sculpt=new RaceMenuSculpt(morphs,notes,context.Cancellation);
 var plugins=all.Select(r=>r.Source).Concat(ids.Select(id=>id.Split('|')[0])).Distinct(StringComparer.OrdinalIgnoreCase).ToList();var registration=new RaceMenuRegistrations(resources,notes);var maps=registration.LoadForCandidates(plugins,registrationPlugins,gender,customByName.ToDictionary(kv=>kv.Key,kv=>kv.Value.GetProperty("value").GetDouble(),StringComparer.OrdinalIgnoreCase),raceCandidates.Select(race=>race.Text("EDID")).ToArray());var processed=new HashSet<string>(StringComparer.OrdinalIgnoreCase);
 var resolvedCustom=new HashSet<string>(StringComparer.Ordinal);
 var missingCustom=new Dictionary<string,string>(StringComparer.Ordinal);
 var requiredMorphs=DefaultFaceMorphs.RequiredNames(morphs,defaults);
 foreach(var entry in custom){
  double value=entry.GetProperty("value").GetDouble();
  if(!double.IsFinite(value)||Math.Abs(value)>20||value==0||!maps.TryGetValue(entry.GetProperty("name").GetString()??"",out var map))continue;
  if(map.Target(value) is {Length:>0} target&&!target.Equals("None",StringComparison.OrdinalIgnoreCase))requiredMorphs.Add(target);
 }
  var orderedRecords=all.OrderBy(r=>r==faceRecord?0:r.Number("PNAM") is 2 or 6?1:2).ToArray();
  var modelFiles=new Dictionary<HeadPartRecords.Record,string>();
  foreach(var record in orderedRecords){
   context.Cancellation.ThrowIfCancellationRequested();
   if(record.Number("PNAM")==1&&(record!=faceRecord||facePath==null))continue;
   string model=record.Text("MODL");if(model.Length==0)continue;
   string? file=record==faceRecord?facePath:Mesh(model);
   if(file==null){resources.Missing("meshes/"+model);continue;}
   modelFiles[record]=Path.GetFullPath(file);
  }
  var groups=modelFiles.ToLookup(kv=>kv.Value,kv=>kv.Key,StringComparer.OrdinalIgnoreCase);
  var sharedMappings=new Dictionary<string,Dictionary<string,FacePart[]>>(StringComparer.OrdinalIgnoreCase);
  foreach(var record in orderedRecords){
   context.Cancellation.ThrowIfCancellationRequested();context.Progress?.Report("parts");
   uint type=record.Number("PNAM");string model=record.Text("MODL");
   if(!modelFiles.TryGetValue(record,out string? file))continue;
   bool first=processed.Add(file);
   if(first){
    if(!file.Equals(facePath,StringComparison.OrdinalIgnoreCase)){
     try{scene.AddNif(file,type==3||hairIds.Contains(record.Id));}catch(OperationCanceledException){throw;}catch(Exception e)when(ImportFiles.Expected(e)){notes.Add("NIF "+model+": "+e.Message);continue;}
    }
    var loaded=scene.Parts.Where(p=>p.Source.Equals(file,StringComparison.OrdinalIgnoreCase)).ToArray();
    var group=groups[file].ToArray();
    if(group.Length>1){
     var mapping=HeadPartShapeMapping.ProvenGroups(group.Select(r=>(r.Id,r.Text("EDID"))).ToArray(),loaded);
     sharedMappings[file]=mapping;
     var resolved=mapping.Values.SelectMany(p=>p).ToHashSet();
     foreach(var part in loaded.Where(p=>!resolved.Contains(p))){
      part.HeadPartOwnershipUnresolved=true;
      part.UnresolvedHeadPartIds=group.Where(r=>!mapping.ContainsKey(r.Id)).Select(r=>r.Id).ToArray();
     }
     if(mapping.Count>0)notes.Add($"Shared HeadPart NIF: {mapping.Count}/{group.Length} verified independent EditorID/shape or unique NIF ancestor matches: {model}");
     if(mapping.Count!=group.Length||resolved.Count!=loaded.Length)
      notes.Add($"Shared HeadPart NIF deferred ownership: {model}; unmatched owners={string.Join(", ",group.Where(r=>!mapping.ContainsKey(r.Id)).Select(r=>r.Id+" ("+r.Text("EDID")+")"))}; unmatched shapes={string.Join(", ",loaded.Where(p=>!resolved.Contains(p)).Select(p=>p.Name))}. Authored geometry/material retained; per-HeadPart texture and TRI not assigned.");
    }
   }
   List<FacePart> parts;
   if(sharedMappings.TryGetValue(file,out var mappingForFile)){
    if(!mappingForFile.TryGetValue(record.Id,out var mappedPart))continue;
    parts=mappedPart.ToList();
   }else if(first)parts=scene.Parts.Where(p=>p.Source.Equals(file,StringComparison.OrdinalIgnoreCase)).ToList();
   else{
    var owners=scene.Parts.Where(p=>p.Source.Equals(file,StringComparison.OrdinalIgnoreCase)).Select(p=>p.HeadPartId).Distinct(StringComparer.OrdinalIgnoreCase);
    notes.Add($"Shared HeadPart NIF: {record.Id} ({record.Text("EDID")}) / {model}; already owned by {string.Join(", ",owners)}. Additional shape ownership is unproven; use a paired Export Head.");
    continue;
   }
   var tris=record.Tris();
 var textureSwaps=ResolveModelTextureSwaps(record,parts);
 foreach(var part in parts){
  part.HeadPartId=record.Id;part.HeadPartRootIds=partRoots.GetValueOrDefault(record.Id)??[];part.ConfiguredExtra=record.Id.Contains('#');part.DeclaredEditorId=record.Text("EDID");part.HeadPartType=type;part.LogicalModel=model;part.DeclaredHair=hairIds.Contains(record.Id);part.GeneratedExportStem=record.GeneratedExportStem;
  if(!part.VisibleInPreview)continue; // proven auxiliary/cull: no expression TRI required
  if(!tris.TryGetValue(1,out var expression))continue;
  string? variant=ErinExpressionSet.VariantPath(expression,expressionSuffix);
  if(variant!=null&&Mesh(variant) is string variantFile)
  {
   try{
    scene.AttachTri(part,ReadTri(variantFile),allowDeclaredReferenceDifference||context.AcceptDeclaredTopology);
    expression=variant;
    notes.Add("Erin expression TRI applied: "+part.Name+" / "+variant);
   }catch(Exception error)when(ImportFiles.Expected(error)){
    notes.Add("Erin expression TRI rejected: "+part.Name+" / "+variant+" / "+error.Message);
   }
  }
  part.ExpressionTriReference=expression;
  if(part.Tri==null)
  {
   if(Mesh(expression) is not string expressionFile){resources.Missing("meshes/"+expression);continue;}
   try{scene.AttachTri(part,ReadTri(expressionFile),allowDeclaredReferenceDifference||context.AcceptDeclaredTopology);}
   catch(Exception error)when(ImportFiles.Expected(error)){notes.Add("Expression TRI "+expression+": "+error.Message);}
  }
  if(part.Tri!=null&&context.LoadExpressionExtensions&&Mesh(Path.ChangeExtension(expression,null)+"_Extra.tri") is string extension)
   try{scene.AttachTriPreservingExisting(part,ReadTri(extension),allowDeclaredReferenceDifference);}
   catch(Exception error)when(ImportFiles.Expected(error)){notes.Add("Expression extension TRI "+extension+": "+error.Message);}
 }
 if(parts.All(p=>!p.VisibleInPreview)){notes.Add("Auxiliary/cull HeadPart: automatic face morphs not required / "+model);continue;}
 TriFace? chargen=null;
 if(tris.TryGetValue(2,out var cg)){
  if(Mesh(cg) is string cp)
   try{chargen=ReadTri(cp,requiredMorphs);}catch(Exception e)when(ImportFiles.Expected(e)){notes.Add("Chargen TRI "+cg+": "+e.Message);}
  else resources.Missing("meshes/"+cg);
 }
 // RaceMenu SculptData::GetHostByPart selects the first declared
 // chargen, expression or race TRI. Resolve the same declared host.
 string sculptHost=tris.GetValueOrDefault(2)??tris.GetValueOrDefault(1)??tris.GetValueOrDefault(0)??"";
 TriFace? sculptTri=chargen;
 if(cg==null&&sculpt.Contains(sculptHost)&&Mesh(sculptHost) is string fallback)
  try{sculptTri=ReadTri(fallback,new HashSet<string>(StringComparer.Ordinal));}
  catch(Exception error)when(ImportFiles.Expected(error)){notes.Add("Sculpt host TRI rejected: "+sculptHost+" / "+error.Message);}
 TriFace? raceTri=null;
 if(raceMorphs.Count>0&&tris.GetValueOrDefault(0) is {Length:>0} racePath)
 {
  if(Mesh(racePath) is string foundRace)
   try{raceTri=ReadTri(foundRace,raceMorphs);}
   catch(Exception error)when(ImportFiles.Expected(error)){notes.Add("Race TRI rejected: "+racePath+" / "+error.Message);}
  else resources.Missing("meshes/"+racePath);
 }
 TriFace WithRegisteredExtensions(TriFace basis,string path,IReadOnlySet<string> names)
 {
  if(names.Count==0)return basis;
  TriFace? result=null;
  foreach(var (logical,extension) in registration.Extensions(path))
  {
   if(extension==null)continue;
   try{
    var tri=ReadTri(extension,names);
    if(tri.Morphs.Count==0&&tri.Conflicts.Count==0)continue;
    if(!basis.SameIndexedTriangles(tri)){
     notes.Add("Declared extension TRI has different indexed topology: "+logical);
     continue;
    }
    result??=basis.Clone(copyGeometry:false);
    result.AccumulateRegisteredMorphs(tri);
   }catch(Exception e)when(ImportFiles.Expected(e)){notes.Add("Extension TRI "+extension+": "+e.Message);}
  }
  var evaluated=result??basis;
  notes.AddRange(evaluated.Warnings.Select(w=>model+": "+w));
  return evaluated;
 }
 TriFace? combined=chargen==null?null:WithRegisteredExtensions(chargen,cg!,requiredMorphs);
 if(raceTri!=null)raceTri=WithRegisteredExtensions(raceTri,tris[0],raceMorphs);
 foreach(var part in parts){
  if(!part.VisibleInPreview)continue;
  string match=chargen==null?"missing":scene.Compatibility(part,chargen);bool verified=chargen!=null&&(match.StartsWith("EXACT")||((allowDeclaredReferenceDifference||context.AcceptDeclaredTopology)&&match.StartsWith("SCULPT")));if(verified&&match.StartsWith("SCULPT"))notes.Add("Declared HDPT NIF/TRI pair with verified indexed topology and differing reference geometry (not a count-only match): "+part.Name);if(chargen!=null&&!verified)notes.Add("Chargen vertex correspondence not proven: "+part.Name+" / "+tris.GetValueOrDefault(2));
  var neutral=(Vector3[])part.Reference.Clone();
  var audit=new GeometryAudit(part,neutral,notes);
  if(raceTri!=null)
  {
   var raceMatch=scene.Compatibility(part,raceTri);
   if(raceMatch.StartsWith("EXACT")||((allowDeclaredReferenceDifference||context.AcceptDeclaredTopology)&&raceMatch.StartsWith("SCULPT")))
   {
    var targets=raceMorphs.Select(name=>raceTri.Morphs.GetValueOrDefault(name)).ToArray();
    if(targets.FirstOrDefault() is { } commonDelta&&targets.All(delta=>delta!=null&&delta.SequenceEqual(commonDelta)))
    {
     ApplyBaseDelta(neutral,commonDelta,1);
     notes.Add($"Race base morph applied: {part.Name} / {string.Join(", ",raceMorphs)}");
    }
    else notes.Add("Race base morph unresolved or differs between candidate races: "+part.Name);
   }
   else notes.Add("Race base TRI correspondence not proven: "+part.Name);
  }
  audit.Stage("race base",neutral);
  if(actorWeight is <100 and >=0&&part.Tri?.Morphs.TryGetValue("SkinnyMorph",out var skinny)==true)
  {
   ApplyBaseDelta(neutral,skinny,1-actorWeight.Value/100);
   notes.Add($"Preset actor weight applied through SkinnyMorph: {part.Name} / {actorWeight.Value:R}");
  }
  else if(actorWeight is <100 and >=0&&part.HeadPartType==1)notes.Add("Preset weight not reconstructed: SkinnyMorph unavailable for "+part.Name);
  audit.Stage("weight",neutral);
  if(verified){int defaultCount=DefaultFaceMorphs.Apply(morphs,combined==null?[]:[combined],neutral,notes,part.Name,defaults);morphsApplied+=defaultCount;defaultMorphApplications+=defaultCount;audit.Stage("default sliders",neutral);foreach(var entry in custom){string name=entry.GetProperty("name").GetString()??"";double value=entry.GetProperty("value").GetDouble();if(!double.IsFinite(value)||Math.Abs(value)>20){notes.Add("Unsupported custom value: "+name);continue;}if(value==0)continue;if(!maps.TryGetValue(name,out var map)){notes.Add("Slider mapping unavailable: "+name);continue;}if(map.Target(value) is not string target){notes.Add("Preset slider index outside declared range: "+name);continue;}if(target.Length==0||target.Equals("None",StringComparison.OrdinalIgnoreCase))continue;double gain=map.Preset?1:Math.Abs(value);bool applied=false;if(combined!=null&&combined.Morphs.TryGetValue(target,out var delta)){if(delta.Any(d=>d.LengthSquared>1e-16)){for(int i=0;i<neutral.Length;i++)neutral[i]+=new Vector3((float)delta[i].X,(float)delta[i].Y,(float)delta[i].Z)*(float)gain;morphsApplied++;notes.Add($"Custom TRI morph applied: {part.Name} / {name} -> {target} / gain={gain:R}");}applied=true;resolvedCustom.Add(name);}if(!applied)missingCustom.TryAdd(name,(combined?.Conflicts.Contains(target)==true?"Conflicting TRI morph deltas: ":"Preset slider missing from compatible TRI: ")+name+" -> "+target);}
  }
  if(!verified)audit.Stage("default sliders (unverified; skipped)",neutral);
  audit.Stage("custom sliders",neutral);
  int sculptBefore=sculptVertices;
  if(sculpt.Contains(sculptHost)&&sculptTri!=null)
  {
   var correspondence=sculptTri==chargen?match:scene.Compatibility(part,sculptTri);
   if(correspondence.StartsWith("EXACT")||
      ((allowDeclaredReferenceDifference||context.AcceptDeclaredTopology)&&correspondence.StartsWith("SCULPT")))
    sculptVertices+=sculpt.Apply(sculptHost,neutral);
  }
  audit.Stage("Sculpt",neutral);
  if(sculptVertices!=sculptBefore)part.GeometryStages.Add($"Sculpt host={sculptHost}; applied vertices={sculptVertices-sculptBefore}");
  part.IdentityReference??=(Vector3[])part.Reference.Clone();part.Reference=neutral;part.LastWeights=null;
  if(type==1)notes.Add($"Neutral evaluation order: {part.Name}: NIF -> race base -> weight -> default sliders/presets -> custom -> Sculpt; race candidates={raceCandidates.Length}; gender={gender}; chargen verified={verified}.");
  ApplyDeclaredDiffuse(record,part,textureSwaps.GetValueOrDefault(part));
 }
 }
 Dictionary<FacePart,string> ResolveModelTextureSwaps(HeadPartRecords.Record record,IReadOnlyList<FacePart> parts)
 {
  var result=new Dictionary<FacePart,string>();
  if(record.Fields.FirstOrDefault(field=>field.type=="MODS").data is not { } data)return result;
  try
  {
   foreach(var group in HeadPartTextureSwaps.Read(data).GroupBy(entry=>(entry.Name,entry.Index)))
   {
    var (name,index)=group.Key;
    var target=index<0?null:parts.FirstOrDefault(p=>p.ModelTextureIndex==index&&p.Name==name);
    var textures=group.Select(entry=>entry.Texture).Distinct().ToArray();
    if(target==null||textures.Length!=1||textures[0]==0)
    {
     notes.Add($"{record.Id}: MODS [{index}] {name} has no verified shape or has conflicting textures.");
     continue;
    }
    try
    {
     string id=db.Reference(record.Source,textures[0]);
     if(db.Get(id) is {Kind:"TXST"} tx&&(tx.Flags&0x20)==0)result.Add(target,id);
     else notes.Add($"{record.Id}: MODS [{index}] {name} references unavailable TXST {id}.");
    }
    catch(Exception error)when(ImportFiles.Expected(error)){notes.Add($"{record.Id}: MODS [{index}] {name}: {error.Message}");}
   }
  }
  catch(Exception error)when(ImportFiles.Expected(error)){notes.Add($"{record.Id}: MODS rejected: {error.Message}");}
  return result;
 }
 void ApplyDeclaredDiffuse(HeadPartRecords.Record record,FacePart part,string? alternateTexture=null)
 {
  if(!part.VisibleInPreview)return;
  string generatedDiffuse=record.Text("DSDF");if(generatedDiffuse.Length>0){string? gp=Texture(generatedDiffuse);if(gp!=null)try{scene.SetTexture(part,gp);part.TextureReference=generatedDiffuse;part.PreservePresetDiffuse=record.Fields.Any(f=>f.type=="DSET");}catch(OperationCanceledException){throw;}catch(Exception e){notes.Add("Runtime DDS: "+e.Message);}else resources.Missing(generatedDiffuse);}
  bool principal=record==faceRecord&&(part.Lighting.Type==4||
   !scene.Parts.Any(p=>p.HeadPartType==1&&p.Lighting.Type==4));
  try{
   string? tid=principal&&headTexture!=null?headTexture:record.Fields.Any(f=>f.type=="TNAM")?db.Reference(record.Source,record.Number("TNAM")):null;
   if(tid!=null)ConnectTextureSet(tid,"HeadPart TXST ");
  }catch(Exception error)when(ImportFiles.Expected(error)){notes.Add("HeadPart texture reference rejected: "+error.Message);}
  if(alternateTexture!=null)ConnectTextureSet(alternateTexture,"HeadPart MODS ");
  if(principal){
   foreach(var (index,tex) in complexion)Connect(index,tex,"Erin complexion");
   foreach(var (index,tex) in presetTextures)Connect(index,tex,"RaceMenu faceTextures");
  }
  void ConnectTextureSet(string id,string origin)
  {
   if(db.Get(id) is not {Kind:"TXST"} tx||(tx.Flags&0x20)!=0)return;
   // TXST indices differ from BSShaderTextureSet for environment/skin inputs.
   foreach(int index in new[]{0,1,6,7})
    if(tx.Text("TX0"+index) is {Length:>0} tex)Connect(index,tex,origin+id);
   if(tx.Text("TX03") is {Length:>0} detail)Connect(part.Lighting.Type==4?3:2,detail,origin+id+" TX03 glow/detail");
   if(part.Lighting.Type!=4&&tx.Text("TX04") is {Length:>0} height)Connect(3,height,origin+id+" TX04 height");
   if(!part.Lighting.UsesEnvironment&&(part.Lighting.Type is 4 or 5)&&tx.Text("TX02") is {Length:>0} skin)
    Connect(2,skin,origin+id+" TX02 subsurface tint");
   // BGSTextureSet TX02 is environment mask and TX05 environment.
   // Eye BSShaderTextureSet uses serialized slots 5 and 4 respectively.
   if(part.Lighting.UsesEnvironment){
    if(tx.Text("TX05") is {Length:>0} cube)Connect(4,cube,origin+id+" TX05 environment");
    if(tx.Text("TX02") is {Length:>0} mask)Connect(5,mask,origin+id+" TX02 environment mask");
   }
  }
  void Connect(int index,string tex,string origin){
   if(index==6&&part.Lighting.Type==4&&part.ExportedMaterial&&part.AuxiliaryTextures.ElementAtOrDefault(6) is {Length:>0})return;
   // The FaceGen tint can reference RaceMenu's SKSE export location.
   string logical=tex.Replace('\\','/');
   if(logical.StartsWith("Data/",StringComparison.OrdinalIgnoreCase))logical=logical[5..];
   bool exportedTint=index==6&&logical.StartsWith("SKSE/",StringComparison.OrdinalIgnoreCase);
   string? resource;
   try{resource=exportedTint?resources.Find(logical):Texture(logical);}
   catch(Exception error)when(ImportFiles.Expected(error))
   {notes.Add($"Preset texture path rejected: {tex} / {error.Message}");return;}
   if(resource==null){
    resources.Missing(exportedTint||logical.StartsWith("textures/",StringComparison.OrdinalIgnoreCase)?logical:"textures/"+logical);
    if(origin=="RaceMenu faceTextures")notes.Add($"Preset face texture unavailable: {part.Name} slot {index} / {tex}; previous resolved input retained.");
    if(origin=="Erin complexion"&&index==0)notes.Add("Erin complexion resource missing: "+tex);
    return;
   }
   try{
    string previous=index==0?part.TextureReference:part.TextureReferences.ElementAtOrDefault(index)??"";
    if(index==0){scene.SetTexture(part,resource);part.TextureReference=tex;}
    else{
     if(index==4&&part.Lighting.UsesEnvironment){
      if(!DdsTexture.IsCube(resource))throw new InvalidDataException("Active environment input is not a DDS cubemap; previous input retained.");
      DdsTexture.ReadCube(resource,int.MaxValue,long.MaxValue);
     }
     else if(index==4&&DdsTexture.IsCube(resource))DdsTexture.ReadCube(resource,int.MaxValue,long.MaxValue);
     else DdsTexture.Load(resource);
     var references=new string[Math.Max(9,part.TextureReferences.Length)];
     part.TextureReferences.CopyTo(references,0);references[index]=tex;part.TextureReferences=references;
     var auxiliary=new string[Math.Max(9,part.AuxiliaryTextures.Length)];
     part.AuxiliaryTextures.CopyTo(auxiliary,0);auxiliary[index]=resource;part.AuxiliaryTextures=auxiliary;
    }
    part.TextureOrigins[index]=origin;
    if(previous.Length>0&&!previous.Equals(tex,StringComparison.OrdinalIgnoreCase))
     notes.Add($"Texture override: {part.Name} slot {index} / {previous} -> {tex} ({origin})");
    notes.Add($"{part.Name}: {origin} slot {index} -> {tex}");
   }catch(Exception error)when(ImportFiles.Expected(error)){notes.Add($"{part.Name}: rejected {origin} slot {index}: {error.Message}");}
  }
 }
 scene.MissingHeadParts=all.Where(record=>record.Text("MODL").Length>0&&!scene.Parts.Any(part=>part.HeadPartId.Equals(record.Id,StringComparison.OrdinalIgnoreCase)))
  .Select(record=>new MissingHeadPart(record.Id,record.Text("EDID"),record.Number("PNAM"),
   record.Text("MODL"),record.Tris().GetValueOrDefault(1)??"")).ToArray();
 notes.AddRange(missingCustom.Where(kv=>!resolvedCustom.Contains(kv.Key)).Select(kv=>kv.Value));
 sculpt.Report(sculptVertices);
 context.Stage("validation");if(exportedNif!=null){
  foreach(var part in ExportedFace.Apply(scene,exportedNif,notes,allowDeclaredReferenceDifference,inspectedExport)){
   context.Cancellation.ThrowIfCancellationRequested();
   if(part.Diffuse==null&&all.FirstOrDefault(record=>record.Id==part.HeadPartId) is { } record){
    try{ApplyDeclaredDiffuse(record,part);}
    catch(Exception e)when(ImportFiles.Expected(e)){notes.Add(part.Name+": Declared diffuse not connected: "+e.Message);}
   }
   if(part.ExpressionTriReference.Length==0)continue;
   // Recovered HeadParts follow the same declared expression variant as
   // the ordinary NIF path. A failed variant must not suppress the base TRI.
   string expression=part.ExpressionTriReference;
   string? variant=ErinExpressionSet.VariantPath(expression,expressionSuffix);
   if(variant!=null&&Mesh(variant) is string variantFile)
    try{scene.AttachVerifiedExpression(part,ReadTri(variantFile));part.ExpressionTriReference=expression=variant;
     notes.Add("Export Head expression variant: "+part.Name+" / "+variant);}
    catch(Exception e)when(ImportFiles.Expected(e)){scene.ReportTriIssue(part.Name+": Export Head expression variant not connected: "+e.Message);}
   if(part.Tri==null&&Mesh(expression) is string expressionFile)
    try{scene.AttachVerifiedExpression(part,ReadTri(expressionFile));notes.Add("Export Head expression TRI: "+part.Name+" / "+expression);}
    catch(Exception e)when(ImportFiles.Expected(e)){scene.ReportTriIssue(part.Name+": Export Head expression TRI not connected: "+e.Message);}
   if(part.Tri!=null&&context.LoadExpressionExtensions&&Mesh(Path.ChangeExtension(expression,null)+"_Extra.tri") is string extension)
    try{scene.AttachVerifiedExpression(part,ReadTri(extension));notes.Add("Export Head expression extension: "+part.Name+" / "+extension);}
    catch(Exception e)when(ImportFiles.Expected(e)){scene.ReportTriIssue(part.Name+": Export Head expression extension not connected: "+e.Message);}
  }
 }
 RaceMenuMaterialOverrides.Apply(j,scene,resources,notes);
 if(erin)ErinExtraTint.Apply(path,scene,resources,notes);
 if(j.TryGetProperty("tintInfo",out var tint))FaceTint.Apply(scene,tint,resources,notes);
 RaceMenuFaceOverlays.Apply(j,scene,resources,notes);
 if(erin&&!scene.Parts.Any(p=>p.ExportedGeometry))ErinHeadPartPlacement.Apply(path,scene,resources,hairIds,notes);
 expressions.Clear(); // attached TRI clones share immutable delta buffers; release unused parsed files
 HairPositionerPreset.Apply(HairPositionerPreset.Read(j,notes,context.Cancellation),scene,notes,context.Cancellation);
 PresetHeadAudit.Report(j,scene,resources,notes,erin,path);
 nodeTransforms.Apply(scene,notes);GeometryAudit.InspectAttachments(scene,notes);if(j.TryGetProperty("skinOverrides",out var skin)&&skin.ValueKind==JsonValueKind.Array&&skin.GetArrayLength()>0)notes.Add("Preset skin slot overrides are not evaluated in the head-only preview.");if(actor.ValueKind==JsonValueKind.Object&&actor.TryGetProperty("hairColor",out var hc)){if(hc.ValueKind==JsonValueKind.Number&&hc.TryGetUInt32(out uint color)&&color<=0xffffff)FaceTint.ApplyHair(scene,color);else notes.Add("Preset hair color rejected: expected a packed RGB value.");}if(raceMorphs.Count==0&&scene.ExportedNifPath==null)notes.Add("Race base morph not reconstructed: the saved HeadParts do not establish a morph race.");notes.Add("jslot does not establish current actor race/sex, runtime morph registration, lighting or final game facial blending.");notes.AddRange(resources.Origins.Where(o=>o.Sha256.Length>0).Select(o=>"Resource provenance: "+System.Text.Json.JsonSerializer.Serialize(o)));notes.AddRange(resources.Notes);notes.AddRange(scene.Warnings);scene.Warnings.AddRange(notes.Distinct());scene.AutomaticSources.UnionWith(scene.Parts.Select(p=>p.Source));scene.ResourcePlugins=db.LoadedPlugins.ToList();foreach(var p in scene.Parts)p.AutoTexturePath=p.TexturePath;if(ImportFiles.Digest(path)!=snapshotHash)throw new IOException("Preset changed while loading; retry required.");if((scene.ExportedNifPath??scene.GeometryEquivalentExportPath) is string appliedExport&&!ImportFiles.Digest(appliedExport).Equals(scene.SourceHashes[appliedExport],StringComparison.OrdinalIgnoreCase))throw new IOException("Exported NIF changed while loading; retry required.");scene.InvalidateGeometry();scene.Apply(null);return new(scene,notes.Distinct().ToList(),morphsApplied,sculptVertices){DefaultMorphApplications=defaultMorphApplications};
 }
 static void ApplyBaseDelta(Vector3[] neutral,IReadOnlyList<System.Windows.Media.Media3D.Vector3D> deltas,float gain)
 {
  for(int i=0;i<neutral.Length;i++)
  {
   var delta=deltas[i];
   neutral[i]+=new Vector3((float)delta.X,(float)delta.Y,(float)delta.Z)*gain;
  }
 }

 // RaceMenu writes the complete plugin names separately from the legacy
 // numeric table. Keep numeric indexes for resolving old saved FormIDs.
 static IEnumerable<string> SavedPluginNames(JsonElement preset,IEnumerable<string> legacy,List<string> notes)
 {
  if(!preset.TryGetProperty("modNames",out var rows)||rows.ValueKind==JsonValueKind.Null)return legacy;
  if(rows.ValueKind!=JsonValueKind.Array||rows.GetArrayLength()>8192){
   notes.Add("Invalid RaceMenu modNames table ignored.");
   return legacy;
  }
  return legacy.Concat(rows.EnumerateArray().Where(row=>row.ValueKind==JsonValueKind.String)
   .Select(row=>row.GetString()!).Where(GameResources.ValidPlugin)).Distinct(StringComparer.OrdinalIgnoreCase).ToArray();
 }

}
