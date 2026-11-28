using System.IO;
using System.Numerics;
namespace FaceAssets;

internal sealed record MissingHeadPart(string Id,string EditorId,uint Type,string Model,string Expression);

public static class ExportedFace {
 internal static IEnumerable<(FacePart Part,FacePart Source)> MatchExisting(FaceScene scene,FaceScene exported)
 {
  bool Name(string a,string b)=>a.Length>0&&a.Equals(b,StringComparison.OrdinalIgnoreCase);

  var pairs=new List<(FacePart Part,FacePart Source)>();
  foreach(var part in scene.Parts.Where(p=>p.VisibleInPreview&&!p.HeadPartOwnershipUnresolved)){
   var available=exported.Parts.Where(p=>p.VisibleInPreview&&!p.HeadPartOwnershipUnresolved);
   var named=part.GeneratedExportStem.Length>0
    ? available.Where(p=>MatchesGeneratedStem(part.GeneratedExportStem,p.Name)).ToArray()
    : available.Where(p=>Name(part.DeclaredEditorId,p.Name)||Name(part.Name,p.Name)).ToArray();
   var candidates=(named.Length==0&&part.ConfiguredExtra&&part.GeneratedExportStem.Length==0?available:named)
    .Where(p=>Compatible(part,p)).Take(2).ToArray();
   if(candidates.Length==1)pairs.Add((part,candidates[0]));
  }
  return pairs.GroupBy(pair=>pair.Source).Where(group=>group.Count()==1).Select(group=>group.Single());
 }
 static bool Compatible(FacePart part,FacePart source)=>
  (!source.UnshadedSkin||part.UnshadedSkin) &&
  (part.Lighting.Type!=4||source.Lighting.Type==4) &&
  part.Reference.Length==source.Reference.Length && FaceScene.SameIndexedTopology(part.Indices,source.Indices) &&
  part.UV.Length==source.UV.Length && part.UV.Select((uv,i)=>Vector2.Distance(uv,source.UV[i])).All(d=>d<=.0001f);
 static bool MatchesGeneratedStem(string stem,string name)
 {
  if(name.Length<=stem.Length+1||name[stem.Length]!='*'||!name.StartsWith(stem,StringComparison.OrdinalIgnoreCase))return false;
  return name.AsSpan(stem.Length+1).IndexOfAnyExceptInRange('0','9')<0;
 }
 public static FaceScene Inspect(string path,GameResources resources)=>FaceScene.Load(path,resources.Root,resources);
 // Put all verified export parts in a single frame relative to the principal head.
 // The export's solved bind (also used for standalone FaceGen preview) differs
 // from the legacy per-file head bind on skinned attachments.
 static Matrix4x4 ExportPlacement(FacePart source)=>source.ExportPreviewBind??source.ToHead;
 internal static Matrix4x4 ExportToScene(FacePart head,FacePart exportedHead)
 {
  if(!Matrix4x4.Invert(ExportPlacement(exportedHead),out var inverse))
   throw new InvalidDataException("Exported face anchor transform is singular.");
  return inverse*head.ToHead;
 }
 internal static Vector3[] InPartFrame(FacePart part,FacePart source,Matrix4x4 exportToScene,out Matrix4x4 local)
 {
  if(!Matrix4x4.Invert(part.ToHead,out var inverse))
   throw new InvalidDataException("Exported face target transform is singular.");
  local=ExportPlacement(source)*exportToScene*inverse;
  var transform=local;
  var neutral=source.Reference.Select(v=>Vector3.Transform(v,transform)).ToArray();
  if(neutral.Any(v=>!FaceScene.Finite(v)))throw new InvalidDataException("Exported face coordinates invalid.");
  return neutral;
 }
 // Exported shape names preserve the HeadPart editor ID when RaceMenu can
 // resolve it. Require a one-to-one match with a declared, missing record.
 static IEnumerable<(MissingHeadPart Part,FacePart Shape,FacePart? Replace)> MatchMissing(FaceScene scene,FaceScene exported,List<string>? notes=null)
 {
  var names=StringComparer.OrdinalIgnoreCase;
  foreach(var group in scene.MissingHeadParts.Where(part=>part.EditorId.Length>0).GroupBy(part=>part.EditorId,names)){
   var requested=group.Take(2).ToArray();
   var existing=scene.Parts.Where(part=>names.Equals(part.Name,group.Key)||names.Equals(part.DeclaredEditorId,group.Key)).ToArray();
   var shapes=exported.Parts.Where(part=>part.VisibleInPreview&&!part.HeadPartOwnershipUnresolved&&names.Equals(part.Name,group.Key)).Take(2).ToArray();
   if(requested.Length!=1||shapes.Length!=1){
    if(existing.Any(p=>p.HeadPartOwnershipUnresolved))notes?.Add("Export replacement deferred: ambiguous declared owner or exported shape / "+group.Key);
    continue;
   }
   var part=requested[0];var source=shapes[0];
   if(existing.Length==0){yield return (part,source,null);continue;}
   // A resolved part with this name must never be replaced by a missing record.
   if(existing.Any(p=>!p.HeadPartOwnershipUnresolved)){
    notes?.Add("Export replacement deferred: a resolved shape already uses this name / "+group.Key);continue;
   }
   // Name alone is insufficient. The shape must originate in the declared
   // shared group, have a unique pending owner and retain indexed UV correspondence.
   var candidates=existing.Where(p=>p.VisibleInPreview&&p.UnresolvedHeadPartIds.Contains(part.Id,names)&&
    Compatible(p,source)&&ExportMaterialResources.MatchTopologyAndUv(p,source)).Take(2).ToArray();
   if(candidates.Length==1)yield return (part,source,candidates[0]);
   else notes?.Add("Export replacement deferred: no unique shared HeadPart topology/UV correspondence / "+group.Key);
  }
 }
 internal static (MissingHeadPart Part,FacePart Shape)? MissingPrincipalHead(FaceScene scene,FaceScene exported)
 {
  if(scene.Parts.Any(p=>p.HeadPartType==1) || scene.MissingHeadParts.Count(part=>part.Type==1)!=1)return null;
  var heads=MatchMissing(scene,exported).Where(match=>match.Part.Type==1&&match.Shape.Lighting.Type==4).ToArray();
  return heads.Length==1?(heads[0].Part,heads[0].Shape):null;
 }
 internal static List<FacePart> Apply(FaceScene scene,string path,List<string> notes,bool confirmed,FaceScene? inspected=null){
  var exported=inspected??Inspect(path,scene.Resources??new GameResources(scene.TextureRoot!));
  // Explicit comparison without confirmation cannot restore
  // a missing part or consume unproven generated geometry by name alone.
  if(!confirmed){
   if(!AutomaticFaceImport.InspectScenes(scene,exported,path).Equivalent)
    throw new InvalidDataException("Export Head requires explicit user confirmation: complete geometry equivalence was not established.");
   // Equivalence only proves that the neutral geometry is already present.
   // Retain the full preset scene (including materials, surface directions,
   // placement and expression bindings); do not treat this as identity evidence.
   string inspectedPath=Path.GetFullPath(path);
   scene.GeometryEquivalentExportPath=inspectedPath;
   scene.SourceHashes[inspectedPath]=exported.SourceHashes[inspectedPath];
   notes.Add("Geometry-equivalent Export inspected; preset geometry, materials and placement retained. Export materials require explicit user confirmation.");
   return [];
  }
  var matches=MatchExisting(scene,exported).ToList();
  foreach(var part in scene.Parts.Where(p=>p.VisibleInPreview&&!matches.Any(pair=>pair.Part==p)))
   notes.Add("Exported NIF part has no unique one-to-one shape, topology and UV match: "+part.Name+" / "+part.DeclaredEditorId);
  var heads=matches.Where(p=>p.Part.HeadPartType==1).ToArray();
  Matrix4x4 exportToScene;
  Matrix4x4? recoveredHeadBasis=null;
  var rebased=new Dictionary<FacePart,Matrix4x4>();
  bool partialWithoutHead=false;
  if(heads.Length>0){
   // Multi-shape source NIFs can share one HDPT. Prefer the Face Tint shape.
   var head=heads.OrderByDescending(p=>p.Source.Lighting.Type==4)
    .ThenByDescending(p=>p.Part.Reference.Length).First();
   exportToScene=ExportToScene(head.Part,head.Source);
  }else if(confirmed&&MissingPrincipalHead(scene,exported) is { } principal &&
           Matrix4x4.Invert(ExportPlacement(principal.Shape),out var inverse)){
   // ExportPlacement is root-local preview placement, not a head-bone bind.
   // Keep the verified NIF head-local frame when one exists; do not invent
   // a skeletal bind for an unskinned/standalone export.
   if(exported.HasHeadBind&&principal.Shape.HasOwnHeadBind&&ValidBind(exported.GlobalToHead)&&ValidBind(principal.Shape.ToHead)){
    exportToScene=inverse*principal.Shape.ToHead;
    if(!scene.HasHeadBind){
     recoveredHeadBasis=exported.GlobalToHead;
     foreach(var part in scene.Parts.Where(p=>!p.HasOwnHeadBind)){
      var placement=part.OriginalWorld*recoveredHeadBasis.Value;
      if(!ValidBind(placement))throw new InvalidDataException("Invalid existing HeadPart transform in recovered head frame: "+part.Name);
      rebased.Add(part,placement);
     }
    }
   }else{
    exportToScene=inverse;
    notes.Add("Recovered principal head has no verified NPC Head bind; skeletal attachment remains unavailable.");
   }
  }else if(confirmed&&scene.HasHeadBind&&exported.HasHeadBind){
   // The two NIFs independently identify NPC Head. Only merge individual
   // correspondences whose own local bind agrees; do not infer an anchor.
   matches=matches.Where(m=>m.Part.HasOwnHeadBind&&m.Source.HasOwnHeadBind&&
    ValidBind(m.Part.ToHead)&&ValidBind(m.Source.ToHead)&&SameBind(m.Part.ToHead,m.Source.ToHead)&&
    SameBind(ExportPlacement(m.Source),m.Source.ToHead)).ToList();
   if(matches.Count==0)throw new InvalidDataException("No verified partial Export correspondence; open the NIF independently instead.");
   exportToScene=Matrix4x4.Identity;partialWithoutHead=true;
   notes.Add("Principal head unmatched; applying only independently verified part matches. Other geometry and missing parts retained.");
  }else throw new InvalidDataException("Exported face rejected: face HDPT name, indexed topology and UV correspondence are not verified. Open the NIF independently or retain the preset.");
  foreach(var (part,placement) in rebased)part.ToHead=placement;
  var staged=matches.Select(match=>{
   var vertices=InPartFrame(match.Part,match.Source,exportToScene,out var local);
   return (match.Part,match.Source,Vertices:vertices,Local:local);
  }).ToArray();
  foreach(var (part,source,neutral,local) in staged){
   part.IdentityReference??=(Vector3[])part.Reference.Clone();part.Reference=neutral;part.LastWeights=null;part.ExportedGeometry=true;
   // Keep declared TRI data and the part's local evaluation frame. The neutral
   // NIF, surface directions and material belong to the verified export.
   if(Matrix4x4.Invert(local,out var localInverse)){
    var normalTransform=Matrix4x4.Transpose(localInverse);
    part.Normals=TransformDirections(source.Normals,normalTransform);
    part.Tangents=TransformDirections(source.Tangents,local);
   }
   part.ExportPreviewBind=null;
   // Opacity belongs to the matched export shape even when its DDS reference
   // is blank or cannot be resolved in the current Data view.
   part.Opacity=source.Opacity;
   part.Alpha=source.Alpha;part.AlphaFlags=source.AlphaFlags;part.AlphaReference=source.AlphaReference;
   if(source.Lighting.Type==4&&source.AuxiliaryTextures.ElementAtOrDefault(6) is {Length:>0} tint){
    var auxiliary=new string[9];
    for(int i=0;i<auxiliary.Length;i++)auxiliary[i]=part.AuxiliaryTextures.ElementAtOrDefault(i)??"";
    auxiliary[6]=tint;part.AuxiliaryTextures=auxiliary;part.Lighting=source.Lighting;part.ExportedMaterial=true;
    if(source.TextureReferences.ElementAtOrDefault(6) is {Length:>0} tintReference){
     var references=new string[Math.Max(9,part.TextureReferences.Length)];
     part.TextureReferences.CopyTo(references,0);references[6]=tintReference;part.TextureReferences=references;
    }
    notes.Add($"{part.Name} export FaceTint: {tint}");
   }
   else if(source.Lighting.Type==4&&source.TextureReferences.ElementAtOrDefault(6) is {Length:>0} missingTint)
    notes.Add($"{part.Name}: Export FaceTint was referenced but could not be resolved: {missingTint}");
   if(source.Lighting.Type!=4&&source.Diffuse!=null){
    bool sameMaterialLayout=part.Lighting.Type==source.Lighting.Type&&
     part.Lighting.ModelSpaceNormals==source.Lighting.ModelSpaceNormals&&
     part.Lighting.UsesEyeEnvironment==source.Lighting.UsesEyeEnvironment;
    part.Lighting=source.Lighting;
    if(source.Lighting.UsesEyeEnvironment)
    {
     part.Lighting=part.Lighting with {
      LeftEyeCenter=Vector3.Transform(source.Lighting.LeftEyeCenter,local),
      RightEyeCenter=Vector3.Transform(source.Lighting.RightEyeCenter,local)
     };
     part.EyeParameters=source.EyeParameters;
    }
    if(!part.PreservePresetDiffuse){
     part.Diffuse=source.Diffuse;part.PresetFaceTint=source.PresetFaceTint;
     part.LegacyHairDiffuse=source.LegacyHairDiffuse;part.ErinTintedDiffuse=source.ErinTintedDiffuse;
     part.TexturePath=source.TexturePath;part.TextureReference=source.TextureReference;
    }
    // Keep slot metadata and GPU paths in sync. Preserve the preset's
    // diffuse override, and keep a usable fallback only for a referenced
    // but unresolved Export DDS (an intentionally empty slot stays empty).
    MergeExportTextureSlots(part,source,notes,sameMaterialLayout);
    part.Colors=source.Colors;part.ExportedMaterial=true;
   }
   else if(source.Lighting.Type!=4&&source.TextureReference.Length>0)
    notes.Add($"{part.Name}: Export diffuse ({source.TextureReference}) unavailable; retaining preset texture inputs.");
  }
  var recovered=new List<FacePart>();
  var matchedShapes=matches.Select(match=>match.Source).ToHashSet();
  var replacements=new List<(FacePart Previous,FacePart Next)>();
  foreach(var (part,source,replace) in MatchMissing(scene,exported,notes).Where(_=>!partialWithoutHead).OrderBy(match=>match.Part.Type==1?0:1)){
   scene.Resources?.Context.Cancellation.ThrowIfCancellationRequested();
   if(matchedShapes.Contains(source)||replace!=null&&replacements.Any(r=>r.Previous==replace)){
    notes.Add("Export Head recovery deferred: source or target already matched / "+part.EditorId);continue;
   }
   var bind=ExportPlacement(source)*exportToScene;
   if(!ValidBind(bind) ||
      source.Reference.Any(v=>!FaceScene.Finite(Vector3.Transform(v,bind)))){
    notes.Add("Export Head recovery has an invalid shared head transform: "+part.EditorId);
    continue;
   }
   var added=source.CopyForResources();
   added.ToHead=bind;
   // A common scene basis is not evidence for this particular mesh. Require
   // its own NIF head bind and agreement with the recovered local placement.
   // The face-only preview can still show the recovered geometry otherwise.
   added.HasOwnHeadBind=exported.HasHeadBind&&source.HasOwnHeadBind&&ValidBind(source.ToHead)&&SameBind(bind,source.ToHead);
   added.ExportRecoveryBindingUnverified=!added.HasOwnHeadBind;
   if(added.ExportRecoveryBindingUnverified){
    added.RigidHeadCompatible=false;
    added.HeadBindingIssue="Recovered Export shape has no verified local NPC Head bind in the assembled frame.";
    notes.Add(part.EditorId+": "+added.HeadBindingIssue+" Dance Studio attachment deferred.");
   }
   added.ExportPreviewBind=null;
   added.ExportedMaterial=true;
   added.ExportedGeometry=true;
   added.HeadPartType=part.Type;
   added.HeadPartId=part.Id;
   added.DeclaredEditorId=part.EditorId;
   added.LogicalModel=part.Model;
   if(added.UnshadedSkin&&FaceVisibility.CollisionAsset(part.Model)){
    added.Visibility=FacePartVisibility.PhysicsAuxiliary;
    added.VisibilityEvidence="Recovered collision HeadPart without a rendering shader";
   }
   added.ExpressionTriReference=part.Expression;
   matchedShapes.Add(source);
   recovered.Add(added);
   if(replace!=null)replacements.Add((replace,added));
   notes.Add(replace==null?$"Export Head recovered missing HeadPart: {part.Id} / {source.Name}":
    $"Export Head replaced unresolved shared Shape: {part.Id} / {source.Name} (unique topology/UV/owner correspondence)");
  }
  if(!partialWithoutHead&&heads.Length==0&&!recovered.Any(part=>part.HeadPartType==1))
   throw new InvalidDataException("Exported face could not restore the principal head.");
  if(recoveredHeadBasis is { } headBasis){
   scene.GlobalToHead=headBasis;
   scene.HasHeadBind=true;
   scene.Warnings.RemoveAll(w=>w.StartsWith("NPC Head bind unavailable:",StringComparison.Ordinal));
   notes.Add("Export Head restored verified common NPC Head bind with the principal HeadPart.");
  }
  foreach(var (previous,next) in replacements)scene.Parts[scene.Parts.IndexOf(previous)]=next;
  scene.Parts.AddRange(recovered.Where(p=>!replacements.Any(r=>r.Next==p)));
  FaceVisibility.ResolveCollisionParts(scene,notes);
  scene.MissingHeadParts=scene.MissingHeadParts.Where(part=>!recovered.Any(p=>p.HeadPartId==part.Id)).ToArray();
  scene.ExportedNifPath=Path.GetFullPath(path);scene.SourceHashes[scene.ExportedNifPath]=exported.SourceHashes[scene.ExportedNifPath];notes.Add((confirmed?"Confirmed":"Geometry-equivalent")+" exported face NIF supplies final neutral geometry in a shared head frame for "+staged.Length+" parts. Computed slider/Sculpt geometry is replaced, not added again. File name alone does not prove preset identity.");scene.InvalidateGeometry();scene.Apply(null);
  return recovered;
 }
 internal static void MergeExportTextureSlots(FacePart part,FacePart source,List<string> notes,bool sameMaterialLayout)
 {
  var previousRefs=part.TextureReferences;
  var previousPaths=part.AuxiliaryTextures;
  int count=Math.Max(9,Math.Max(source.TextureReferences.Length,source.AuxiliaryTextures.Length));
  var references=new string[count];var paths=new string[count];
  for(int i=0;i<count;i++){
   references[i]=source.TextureReferences.ElementAtOrDefault(i)??"";
   paths[i]=source.AuxiliaryTextures.ElementAtOrDefault(i)??"";
   if(i==0){references[i]=part.TextureReference;continue;}
   if(references[i].Length>0&&paths[i].Length==0&&
      sameMaterialLayout&&previousPaths.ElementAtOrDefault(i) is {Length:>0} fallback){
    notes.Add($"{part.Name}: Export slot {i} ({references[i]}) unresolved; retaining available preset DDS {fallback}.");
    references[i]=previousRefs.ElementAtOrDefault(i)??"";
    paths[i]=fallback;
   }
  }
  part.TextureReferences=references;part.AuxiliaryTextures=paths;
 }
 // Compare the affine placement on origin and basis points. ValidBind also
 // checks finiteness and invertibility before these comparisons.
 static bool SameBind(Matrix4x4 a,Matrix4x4 b)=>
  new[]{Vector3.Zero,Vector3.UnitX,Vector3.UnitY,Vector3.UnitZ}.All(v=>
   Vector3.Distance(Vector3.Transform(v,a),Vector3.Transform(v,b))<=.001f);
 static bool ValidBind(Matrix4x4 matrix)=>
  FaceScene.Finite(new(matrix.M11,matrix.M12,matrix.M13))&&FaceScene.Finite(new(matrix.M21,matrix.M22,matrix.M23))&&
  FaceScene.Finite(new(matrix.M31,matrix.M32,matrix.M33))&&FaceScene.Finite(matrix.Translation)&&
  float.IsFinite(matrix.M14)&&float.IsFinite(matrix.M24)&&float.IsFinite(matrix.M34)&&float.IsFinite(matrix.M44)&&
  float.IsFinite(matrix.GetDeterminant())&&Matrix4x4.Invert(matrix,out var inverse)&&FaceScene.Finite(inverse.Translation)&&
  float.IsFinite(inverse.M14)&&float.IsFinite(inverse.M24)&&float.IsFinite(inverse.M34)&&float.IsFinite(inverse.M44)&&
  FaceScene.Finite(new(inverse.M11,inverse.M12,inverse.M13))&&FaceScene.Finite(new(inverse.M21,inverse.M22,inverse.M23))&&
  FaceScene.Finite(new(inverse.M31,inverse.M32,inverse.M33));
 static Vector3[] TransformDirections(Vector3[] directions,Matrix4x4 transform)=>directions.Select(direction=>{
  var value=Vector3.TransformNormal(direction,transform);
  return value.LengthSquared()>1e-12f?Vector3.Normalize(value):Vector3.Zero;
 }).ToArray();
}
