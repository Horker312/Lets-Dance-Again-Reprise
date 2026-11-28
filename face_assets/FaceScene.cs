using System.IO;
using System.Numerics;
using System.Windows.Media.Imaging;
using NiflySharp;
using NiflySharp.Blocks;
using NiflySharp.Structs;
using FacialPresets;
namespace FaceAssets;

public sealed class FacePart {
 public uint HeadPartType=uint.MaxValue;public string AutoTexturePath="";public string HeadPartId="",LogicalModel="",DeclaredEditorId="";public bool ConfiguredExtra,Hidden,UserPreviewHidden;
 // Shared NIF geometry may be shown with authored material while ownership is unresolved.
 public bool HeadPartOwnershipUnresolved {get;internal set;}
 internal string[] UnresolvedHeadPartIds=[];
 // Recovery can be safe for face-only preview without proving skeletal placement.
 public bool ExportRecoveryBindingUnverified {get;internal set;}
 public BitmapSource? Diffuse, PresetOverlay;
 public HashSet<string> AutoTriPaths=new(StringComparer.OrdinalIgnoreCase);public string? ManualTexturePath;public string ExpressionTriReference="";public string Name="",Source="",TexturePath="",TextureReference="";public string[] TextureReferences=[];
 internal Vector3[]? IdentityReference;public Vector3[] Reference=[];public int[] Indices=[];public Matrix4x4 ToHead=Matrix4x4.Identity;
 internal Matrix4x4 OriginalWorld=Matrix4x4.Identity;internal bool HasOwnHeadBind;public TriFace? Tri;internal string? LastWeights;public bool SculptConfirmed,Alpha;public float Opacity=1;
 // All SkinData binds use NifSpace; the same matrix is used for rigid preview and skinning.
 public sealed record SkinBinding(string Name,Matrix4x4 Bind,(int Index,float Weight)[] Weights);public List<SkinBinding> SkinBindings=[];
 public FacePartVisibility Visibility {get;internal set;}
 public string VisibilityEvidence {get;internal set;}="";
 public bool VisibleInPreview=>Visibility==FacePartVisibility.Visible;
 public bool DeclaredHair { get; internal set; }
 internal string GeneratedExportStem="";
 internal bool UnshadedSkin;
 internal bool PreservePresetDiffuse;
 internal int ModelTextureIndex=-1;
 public int SourceShapeIndex {get;internal set;}=-1;
 public bool EmbeddedSmpHair {get;internal set;}
 public bool IsPreviewHair=>DeclaredHair||HeadPartType==3||EmbeddedSmpHair||((HeadPartType is 0 or uint.MaxValue)&&Lighting.Type==6&&!IsBrowOrLash(Name)&&!IsBrowOrLash(TextureReference)&&!IsBrowOrLash(DeclaredEditorId)&&!IsBrowOrLash(LogicalModel));
 static bool IsBrowOrLash(string name)=>name.Contains("brow",StringComparison.OrdinalIgnoreCase)||name.Contains("lash",StringComparison.OrdinalIgnoreCase);
 public bool HairCutoutNeedsDiffuse=>Lighting.Type==6&&(AlphaFlags&513)!=0&&Diffuse==null&&TextureReference.Length>0;
 internal string[] PhysicsConfigurations=[];
 internal string[] BodyTriDeclarations=[];
 internal string[] OwnerAncestorNames=[];
 internal string[] HeadPartRootIds=[];
 public bool RigidHeadCompatible;public string HeadBindingIssue="";
 public string HeadBindSource {get;internal set;}="unresolved";
 internal List<string> GeometryStages=[];
 public IReadOnlyList<string> GeometryDiagnostics=>GeometryStages;
 internal Dictionary<int,string> TextureOrigins=new();
 public IReadOnlyDictionary<int,string> TextureProvenance=>TextureOrigins;
 public PreviewPartRole PreviewRole=>PreviewPartRoles.Classify(this);
 // Geometry and material inputs shared by the editors. Evaluated vertices stay in NIF local space.
 public Vector3[] Positions=[], Normals=[], Tangents=[];
 public float[] EyeParameters=[];
 public Vector2[] UV=[];
 public Vector4[] Colors=[];
 public BitmapSource? PresetFaceTint, ErinTintedDiffuse, LegacyHairDiffuse;
 public Vector3? PresetMaterialTint;
 public PreviewMaterial Lighting = PreviewMaterial.Default;
 public ushort AlphaFlags;
 public byte AlphaReference;
 internal Vector3? PresetHair;
 public string[] AuxiliaryTextures=[];
 public bool HasPrimitives => Positions.Length>0 && Indices.Length>0;
 public bool ExportedMaterial,MaterialFromHeadPart;
 public Matrix4x4? ExportPreviewBind;
 public bool ExportedGeometry {get;internal set;}
 internal RaceMenuNodeTransforms.Node[] PlacementNodes=[];
 internal Matrix4x4? PlacementBone;
 internal Matrix4x4 HairPositionerPlacement=Matrix4x4.Identity;
 internal Matrix4x4 PresetPlacement=Matrix4x4.Identity;
 internal Matrix4x4 PresetHeadPlacement=Matrix4x4.Identity;
 internal Matrix4x4 ErinPlacement=Matrix4x4.Identity;
 internal string AppliedPlacementNodes="";
 public bool HasEvaluatedPlacement=>PresetPlacement!=Matrix4x4.Identity||PresetHeadPlacement!=Matrix4x4.Identity||ErinPlacement!=Matrix4x4.Identity;
 public Matrix4x4 SkinLocalPlacement=>HairPositionerPlacement*PresetPlacement;
 public Matrix4x4 SkinHeadPlacement=>ErinPlacement*PresetHeadPlacement;
 public Matrix4x4 PreviewTransform => SkinLocalPlacement * (ExportedMaterial && ExportPreviewBind is { } bind ? bind : ToHead) * ErinPlacement * PresetHeadPlacement;
 internal List<(string Path,TriFace Data)> ManualTris=[];
 internal bool ManualMorphsOnly;
 public IEnumerable<string> MorphNames=>(ManualMorphsOnly?[]:Tri?.Morphs.Keys.AsEnumerable()??[])
  .Concat(ManualTris.SelectMany(t=>t.Data.Morphs.Keys)).Distinct(StringComparer.OrdinalIgnoreCase);
 public bool HasMorph(string name)=>TryGetMorph(name,out _);
 bool TryManualMorph(string name,out System.Windows.Media.Media3D.Vector3D[] deltas){
  for(int i=ManualTris.Count-1;i>=0;i--)
   if(ManualTris[i].Data.Morphs.TryGetValue(name,out var values)){deltas=values;return true;}
  deltas=[];return false;
 }
 internal bool TryGetMorph(string name,out System.Windows.Media.Media3D.Vector3D[] deltas){
  if(TryManualMorph(name,out deltas))return true;
  if(!ManualMorphsOnly&&Tri?.Morphs.TryGetValue(name,out var values)==true){deltas=values;return true;}
  return false;
 }
 public FacePart CopyForResources(){var copy=(FacePart)MemberwiseClone();copy.Positions=(Vector3[])Positions.Clone();copy.AuxiliaryTextures=(string[])AuxiliaryTextures.Clone();copy.AutoTriPaths=new(AutoTriPaths,StringComparer.OrdinalIgnoreCase);copy.SkinBindings=new(SkinBindings);copy.ManualTris=new(ManualTris);copy.Tri=Tri?.Clone(copyGeometry:false);copy.Reference=(Vector3[])Reference.Clone();copy.Indices=(int[])Indices.Clone();copy.GeometryStages=new(GeometryStages);copy.TextureOrigins=new(TextureOrigins);copy.LastWeights=null;return copy;}
 public override string ToString()=>Name;
}
public sealed class FaceScene {
 internal HairPositionerPreset.Data? PresetHairPositioner;
 internal List<HeadPartOffsetSetting> HeadPartOffsets=[];
 internal List<HeadPartOffsetSetting> DeferredHeadPartOffsets=[];
 internal List<HeadPartVisibilitySetting> DeferredHeadPartVisibility=[];
 internal Dictionary<uint,string[]> DeclaredHeadPartRoots=new();
 internal Dictionary<string,string[]> DeclaredHeadPartMembership=new(StringComparer.OrdinalIgnoreCase);
 public FaceScene CopyForResources(){var copy=(FaceScene)MemberwiseClone();copy.Parts=Parts.Select(p=>p.CopyForResources()).ToList();copy.Warnings=new(Warnings);copy.HeadPartOffsets=HeadPartOffsets.Select(HairPositionerPreset.CopySetting).ToList();copy.DeferredHeadPartOffsets=DeferredHeadPartOffsets.Select(HairPositionerPreset.CopySetting).ToList();copy.DeferredHeadPartVisibility=new(DeferredHeadPartVisibility);copy.SourceHashes=new(SourceHashes,StringComparer.OrdinalIgnoreCase);copy.ResourcePlugins=new(ResourcePlugins);copy.AutomaticSources=new(AutomaticSources,StringComparer.OrdinalIgnoreCase);copy.signature="\0";return copy;}
 public Dictionary<string,string> SourceHashes=new(StringComparer.OrdinalIgnoreCase);public List<string> ResourcePlugins=[];public HashSet<string> AutomaticSources=new(StringComparer.OrdinalIgnoreCase);
 internal IReadOnlyList<MissingHeadPart> MissingHeadParts { get; set; } = [];
 // Inspection-only equivalence is not an applied or confirmed Export association.
 public string? GeometryEquivalentExportPath {get;internal set;}
 public string? ExportedNifPath;public bool ShowHair=true;public GameResources? Resources;
 public sealed record RaceChoice(string Id,string EditorId,bool Compatible);
 public RaceChoice[] PlayerRaces=[]; public string? SelectedRaceId,EvaluatedRaceId;
 public string? JslotHash;public bool JslotDeclaredTopology;public bool JslotReferenceConfirmed;public string? JslotPath,JslotRoot;public void InvalidateGeometry(){signature="\0";foreach(var p in Parts)p.LastWeights=null;}
 public List<FacePart> Parts{get;private set;}=[];public List<string> Warnings{get;private set;}=[];public string? TextureRoot;
 public bool CustomTriSet {get;private set;}
 public int ManualTriCount => Parts.Sum(p=>p.ManualTris.Count);
 public IEnumerable<(string Part,string Path,bool Active)> ManualSources(string morph)
 {
  foreach(var part in Parts){
   bool active=true;
   for(int i=part.ManualTris.Count-1;i>=0;i--){
    var layer=part.ManualTris[i];
    if(!layer.Data.Morphs.ContainsKey(morph))continue;
    yield return (part.Name,layer.Path,active);
    active=false;
   }
  }
 }
 internal void SetCustomTriSet(bool enabled){
  if(CustomTriSet==enabled)return;
  CustomTriSet=enabled;
  foreach(var part in Parts)part.ManualMorphsOnly=enabled;
  InvalidateGeometry();
 }
 public Matrix4x4 GlobalToHead=Matrix4x4.Identity;public bool HasHeadBind;
 string signature="";public int GeometryUpdates{get;private set;}
 public static FaceScene Load(string path,string? root=null,GameResources? resources=null){var scene=new FaceScene{TextureRoot=root,Resources=resources};scene.AddNif(path);return scene;}
 public void AddNif(string path,bool hair=false){
  path=Path.GetFullPath(path);if(Parts.Any(p=>p.Source.Equals(path,StringComparison.OrdinalIgnoreCase)))throw new InvalidDataException("This NIF is already loaded; duplicate HeadParts were not added.");
  using var snapshot=NifGuard.Open(path,out uint stream);
  string nifHash=Convert.ToHexStringLower(System.Security.Cryptography.SHA256.HashData(snapshot));
  snapshot.Position=0;
  var file=NifGuard.Read(snapshot,stream);
  // LE uses NiTriShape/NiTriStrips with separate geometry data. Convert via the
  // same decoder that reads those blocks; the original file is never rewritten.
  if(stream==83){
   NifGuard.Parents(file);
   file.OptimizeFor(new NifFileOptimizeOptions{TargetVersion=NiVersion.GetSSE(),HeadPartsOnly=true});
  }
  var parents=NifGuard.Parents(file);
  var physics=file.Blocks.OfType<NiStringExtraData>()
   .Where(data=>string.Equals(data.Name?.String,"HDT Skinned Mesh Physics Object",StringComparison.Ordinal))
   .Select(data=>(data.StringData?.String??"").Replace('\\','/'))
   .Where(path=>path.StartsWith("meshes/",StringComparison.OrdinalIgnoreCase)&&path.EndsWith(".xml",StringComparison.OrdinalIgnoreCase))
   .Distinct(StringComparer.OrdinalIgnoreCase).ToArray();
  var bodyTri=file.Blocks.OfType<NiStringExtraData>().Where(d=>string.Equals(d.Name?.String,"BODYTRI",StringComparison.OrdinalIgnoreCase)).Select(d=>d.StringData?.String??"").Where(v=>v.Length>0).Distinct(StringComparer.OrdinalIgnoreCase).ToArray();
  static bool Culled(NiAVObject item)=>((item.Flags_ui|(uint)item.Flags_us)&1)!=0;
  bool IsCulled(NiAVObject item){
   for(NiAVObject? node=item;node!=null;node=parents.GetValueOrDefault(node))if(Culled(node))return true;
   return false;
  }
  bool DescendsFromHead(NiAVObject? item){for(var at=item;at!=null;at=parents.GetValueOrDefault(at))if(at.Name.String=="NPC Head [Head]")return true;return false;}
  var namedNodes=file.Blocks.OfType<NiAVObject>().Where(n=>!string.IsNullOrEmpty(n.Name.String))
   .GroupBy(n=>n.Name.String,StringComparer.Ordinal).ToDictionary(g=>g.Key,g=>g.Count(),StringComparer.Ordinal);
  RaceMenuNodeTransforms.Node[] FaceChain(NiAVObject shape){
   var chain=new List<RaceMenuNodeTransforms.Node>();
   for(NiAVObject? node=shape;node!=null;node=parents.GetValueOrDefault(node)){
    // NPC Head is the boundary. Higher world/body rig overrides do not belong here.
    string name=node.Name.String??"";
    if(name is "NPC Neck [Neck]" or "NPC Spine2 [Spn2]")break;
    if(chain.Count>0&&!IsHeadBone(name)&&!DescendsFromHead(node)&&node is NiNode &&
       (name.Contains("NPC ",StringComparison.OrdinalIgnoreCase)||!parents.ContainsKey(node)))break;
    chain.Add(new(namedNodes.GetValueOrDefault(name)==1?name:"",NifSpace.Transform(node.Rotation,node.Translation,node.Scale)));
    if(name=="NPC Head [Head]"||chain.Count>=128)break;
   }
   return chain.ToArray();
  }
  var staged=new List<FacePart>();var localWarnings=new List<string>();Matrix4x4? globalBind=HasHeadBind?GlobalToHead:null;Matrix4x4? fileBind=null;
  Matrix4x4 World(NiAVObject n){var seen=new HashSet<NiAVObject>();Matrix4x4 m=Matrix4x4.Identity;for(NiAVObject? at=n;at!=null;at=parents.GetValueOrDefault(at)){if(!seen.Add(at)||seen.Count>128)throw new InvalidDataException("Cyclic/deep NIF nodes.");m*=NifSpace.Transform(at.Rotation,at.Translation,at.Scale);}return CheckedTransform(m);}
  Matrix4x4 ExportWorld(NiAVObject node){
   // Export Head is composed in the file's root-local bind frame in Sky Inspector.
   // The root node's placement does not belong to the individual hair/eye binds.
   Matrix4x4 matrix=Matrix4x4.Identity;
   var seen=new HashSet<NiAVObject>();
   for(NiAVObject? at=node;at!=null&&!ReferenceEquals(at,file.Blocks[0]);at=parents.GetValueOrDefault(at)){
    if(!seen.Add(at)||seen.Count>128)throw new InvalidDataException("Cyclic/deep NIF nodes.");
    matrix*=NifSpace.Transform(at.Rotation,at.Translation,at.Scale);
   }
   return CheckedTransform(matrix);
  }
  // A rigid HeadPart parented below an explicit Head node is already in that
  // file's skeleton space. Preserve its full hierarchy, not another NIF's bind.
  Matrix4x4? nodeBind=null;var heads=file.Blocks.OfType<NiNode>().Where(n=>n.Name.String=="NPC Head [Head]").ToList();
  if(heads.Count==1&&Matrix4x4.Invert(World(heads[0]),out var inverseHead)){nodeBind=inverseHead;fileBind=nodeBind;globalBind??=nodeBind;}
  var shapes=file.Blocks.OfType<BSTriShape>().ToList();if(shapes.Count==0)throw new InvalidDataException("No head BSTriShape/BSDynamicTriShape found.");
  // For MODS, require agreement between the flat model's scene order and its
  // original shape block order. An unsupported hierarchy keeps authored materials.
  bool indexedModel=stream==100&&file.GetRootNode() is { } root&&
   root.Children.Indices.Where(index=>file.Blocks.ElementAtOrDefault(index) is BSTriShape)
    .Select(index=>file.Blocks[index]).SequenceEqual(shapes);
  string[] Bones(BSTriShape shape)=>file.GetBlock<NiSkinInstance>(shape.SkinInstanceRef) is { } skin
   ?skin.Bones.Indices.Select(index=>(file.Blocks.ElementAtOrDefault(index) as NiNode)?.Name.String??"").ToArray():[];
  var shapeBones=shapes.ToDictionary(shape=>shape,Bones);
  bool SmpHeadBone(string name)=>name.StartsWith("hdtSSEPhysics_AutoRename_Head_",StringComparison.Ordinal);
  bool SmpHair(BSTriShape shape)=>file.GetShader(shape) is BSLightingShaderProperty material && (int)material.ShaderType_SK_FO4==6 &&
   shapeBones[shape].Contains("NPC Head [Head]")&&shapeBones[shape].Any(SmpHeadBone);
  bool UnshadedSkin(BSTriShape shape)=>shapeBones[shape].Length>0&&!shape.HasAlphaProperty&&
   shape.ShaderPropertyRef?.Index is not >=0&&file.GetShader(shape)==null;
  // A composite head export may contain SMP meshes stripped of the original
  // paths and XML. Require a FaceGen surface, head-only SMP hair provenance,
  // and a cluster of unshaded skinned shapes including a body/ground proxy.
  // A lone ordinary untextured face mesh does not meet this pattern.
  var auxiliaryShapes=shapes.Where(UnshadedSkin).ToHashSet();
  bool embeddedCollision=auxiliaryShapes.Count>=2&&auxiliaryShapes.Any(shape=>shapeBones[shape].Any(name=>name.Length>0&&!IsHeadBone(name)))&&
   shapes.Any(SmpHair)&&shapes.Any(shape=>file.GetShader(shape) is BSLightingShaderProperty shader&&(int)shader.ShaderType_SK_FO4==4);
  var previewBinds=ExportBindPose.Resolve(file,shapes,ExportWorld);
  int modelShapeIndex=-1;
  foreach(var s in shapes){modelShapeIndex++;try{
   if(s.VertexCount==0||s.VertexCount>65535||s.Triangles is not {Count:>0 and <=200000})throw new InvalidDataException("Invalid NIF geometry size.");
   bool useDynamic=s is BSDynamicTriShape dynamicShape&&dynamicShape.Vertices is { } dynamicData&&dynamicData.Count==s.VertexCount;
   if(s is BSDynamicTriShape ds&&!useDynamic)localWarnings.Add($"{s.Name.String}: dynamic position count {ds.Vertices?.Count??0} differs from vertex count {s.VertexCount}; using validated regular vertex positions.");
   var raw=s is BSDynamicTriShape dynamic&&dynamic.Vertices is { } dynamicVertices&&dynamicVertices.Count==s.VertexCount?dynamicVertices.Select(v=>new Vector3(v.X,v.Y,v.Z)).ToArray():s.VertexPositions.ToArray();
   if(raw.Length!=s.VertexCount||raw.Any(v=>!Finite(v)||v.Length()>100000))throw new InvalidDataException("Invalid NIF vertex coordinates.");
   var indices=s.Triangles.SelectMany(t=>new[]{(int)t.V1,t.V2,t.V3}).ToArray();if(indices.Any(i=>i<0||i>=raw.Length))throw new InvalidDataException("Invalid NIF triangle index.");
   var skinBindings=new List<FacePart.SkinBinding>();Matrix4x4? bind=null;bool rigidHead=nodeBind!=null;string headIssue="";
   if(file.GetBlock<NiSkinInstance>(s.SkinInstanceRef) is {} skin){var data=file.GetBlock<NiSkinData>(skin.Data);var bones=skin.Bones.Indices.ToArray();rigidHead=bones.Length==1&&file.Blocks.ElementAtOrDefault(bones[0]) is NiNode onlyHead&&onlyHead.Name.String=="NPC Head [Head]";if(!rigidHead)headIssue="다중 본 얼굴 스키닝은 현재 사용자 지정 스켈레톤에서 지원하지 않습니다.";if(bones.Length>256||data==null||data.BoneList.Count!=bones.Length)throw new InvalidDataException("Invalid head skin data.");for(int i=0;i<bones.Length;i++){var bone=file.Blocks.ElementAtOrDefault(bones[i]) as NiNode;var name=bone?.Name.String??"";if(!hair&&!IsHeadBone(name)&&!DescendsFromHead(bone)&&!(embeddedCollision&&auxiliaryShapes.Contains(s))&&!(SmpHair(s)&&SmpHeadBone(name)))throw new InvalidDataException("Body/armor skinning is excluded: "+name);var skinBone=data.BoneList[i];var weights=(skinBone.VertexWeights??[]).Select(w=>((int)w.Index,w.Weight)).ToArray();if(weights.Any(w=>w.Item1>=raw.Length||!float.IsFinite(w.Weight)))throw new InvalidDataException("Invalid skin vertex weight.");
    var skinToBone=CheckedTransform(NifSpace.Transform(skinBone.SkinTransform.Rotation,skinBone.SkinTransform.Translation,skinBone.SkinTransform.Scale));
    skinBindings.Add(new(name,skinToBone,weights));
    // Do not independently reconstruct or transpose the same Head matrix.
    if(name=="NPC Head [Head]"){bind=skinToBone;if(Matrix4x4.Invert(World(s),out var inv)){fileBind??=CheckedTransform(inv*bind.Value);globalBind??=fileBind;}}}
    localWarnings.Add(s.Name.String+": neutral mesh retained; rigid head attachment, no animated jaw/eye/neck skinning.");}
   var part=new FacePart{SkinBindings=skinBindings,RigidHeadCompatible=rigidHead,HeadBindingIssue=headIssue,OriginalWorld=World(s),HasOwnHeadBind=bind!=null||nodeBind!=null,Name=s.Name.String,Source=Path.GetFullPath(path),Reference=raw,Indices=indices,ToHead=bind??(World(s)*(nodeBind??Matrix4x4.Identity)),Alpha=s.HasAlphaProperty,ManualMorphsOnly=CustomTriSet};
   part.HeadBindSource=bind!=null?"NIF skin NPC Head bind":nodeBind!=null?"NIF NPC Head hierarchy":"unresolved";
   part.SourceShapeIndex=modelShapeIndex;
   var ancestors=new List<string>();
   for(NiAVObject? node=parents.GetValueOrDefault(s);node!=null;node=parents.GetValueOrDefault(node))
      if(node is NiNode&&parents.ContainsKey(node)&&namedNodes.GetValueOrDefault(node.Name.String??"")==1)ancestors.Add(node.Name.String!);
   part.OwnerAncestorNames=ancestors.ToArray();
   if(indexedModel)part.ModelTextureIndex=modelShapeIndex;
   if(skinBindings.Count==0)part.PlacementNodes=FaceChain(s);
   else if(skinBindings.Count==1 && skinBindings[0].Weights.Length==raw.Length &&
           skinBindings[0].Weights.All(w=>Math.Abs(w.Weight-1)<.0001f) &&
           skinBindings[0].Weights.Select(w=>w.Index).Distinct().Count()==raw.Length &&
           namedNodes.GetValueOrDefault(skinBindings[0].Name)==1 &&
           file.Blocks.OfType<NiNode>().FirstOrDefault(n=>n.Name.String==skinBindings[0].Name) is { } attach)
   { part.PlacementNodes=FaceChain(attach);part.PlacementBone=skinBindings[0].Bind; }
   part.PhysicsConfigurations=physics;part.BodyTriDeclarations=bodyTri;
   part.UnshadedSkin=UnshadedSkin(s);
   part.EmbeddedSmpHair=SmpHair(s);
   if(IsCulled(s)){part.Visibility=FacePartVisibility.NifCulled;part.VisibilityEvidence="NIF application-cull flag";}
   else if(embeddedCollision&&part.UnshadedSkin){part.Visibility=FacePartVisibility.PhysicsAuxiliary;part.VisibilityEvidence="Embedded unshaded skin in a FaceGen/SMP collision group";}
   else if(part.UnshadedSkin&&FaceVisibility.CollisionAsset(GameResources.CachedLogicalPath(path)??path)){
    part.Visibility=FacePartVisibility.PhysicsAuxiliary;part.VisibilityEvidence="Separate VirtualHairCollision asset; skinned mesh without rendering shader or alpha";
   }
   if(!part.VisibleInPreview)localWarnings.Add(part.Name+": excluded from default preview / "+part.VisibilityEvidence);
   if(previewBinds.TryGetValue(s,out var previewBind))part.ExportPreviewBind=CheckedTransform(previewBind);
   if(file.GetBlock<NiAlphaProperty>(s.AlphaPropertyRef) is {} ap){
    part.AlphaFlags=ap.Flags.Value;
    part.AlphaReference=ap.Threshold;
   }
   if(file.GetShader(s) is BSLightingShaderProperty shader){
    part.Lighting=PreviewMaterial.Read(shader);
    part.Opacity=float.IsFinite(shader.Alpha)?Math.Max(0,shader.Alpha):1;
    var set=file.GetBlock<BSShaderTextureSet>(shader.TextureSetRef);
    part.TextureReferences=set?.Textures.Select(t=>t.Content??"").ToArray()??[];
    part.TextureReference=part.TextureReferences.FirstOrDefault()??"";
   }
   if(s.UVs.Count!=0&&s.UVs.Count!=raw.Length)throw new InvalidDataException("NIF UV/vertex counts differ.");
   part.UV=s.UVs.Select(uv=>{if(!float.IsFinite(uv.U)||!float.IsFinite(uv.V)||Math.Abs(uv.U)>10000||Math.Abs(uv.V)>10000)throw new InvalidDataException("Invalid NIF UV.");return new Vector2(uv.U,uv.V);}).ToArray();
   if(s.Normals.Count==raw.Length)part.Normals=s.Normals.Select(n=>{if(!Finite(n))throw new InvalidDataException("Invalid NIF normal.");return n;}).ToArray();
   PreviewMaterial.ReadVertexAttributes(s,part);
   staged.Add(part);
  }catch(InvalidDataException e){localWarnings.Add(s.Name.String+": skipped HeadPart: "+e.Message);}}
  if(staged.Count==0)throw new InvalidDataException("No supported face HeadPart was found in NIF stream "+stream+". "+string.Join(" / ",localWarnings));
  foreach(var p in staged){
   if(!p.HasOwnHeadBind && fileBind!=null){p.ToHead=CheckedTransform(p.OriginalWorld*fileBind.Value);p.HeadBindSource="same NIF inferred head frame";}
  }
  (FacePart Part,Matrix4x4 Transform)[] fallback=globalBind is { } gb?Parts.Concat(staged).Where(p=>!p.HasOwnHeadBind&&p.HeadBindSource!="same NIF inferred head frame").Select(p=>(Part:p,Transform:CheckedTransform(p.OriginalWorld*gb))).ToArray():[];
  Parts.AddRange(staged);
  FaceVisibility.ResolveCollisionParts(this,localWarnings);
  foreach(var p in staged){
   if(!p.VisibleInPreview)continue;
   try{TryTexture(p,localWarnings);}catch(Exception e)when(ImportFiles.Expected(e)){}
   LoadAuxiliaryTextures(p,localWarnings);
  }
  SourceHashes[path]=nifHash;Warnings.AddRange(localWarnings);
  foreach(var (p,matrix) in fallback){p.ToHead=matrix;p.HeadBindSource="scene fallback; cross-NIF frame unverified";p.LastWeights=null;}if(globalBind!=null){GlobalToHead=globalBind.Value;HasHeadBind=true;}else Warnings.Add("NPC Head bind unavailable: standalone NIF viewing only; Dance Studio keeps its simple head.");signature="";Apply(null);
 }
 static Matrix4x4 CheckedTransform(Matrix4x4 matrix){
  if(!Finite(new Vector3(matrix.M11,matrix.M12,matrix.M13))||
     !Finite(new Vector3(matrix.M21,matrix.M22,matrix.M23))||
     !Finite(new Vector3(matrix.M31,matrix.M32,matrix.M33))||
     !Finite(matrix.Translation))
   throw new InvalidDataException("Non-finite HeadPart transform.");
  return matrix;
 }
 public sealed record TextureResult(int Total,int Applied,List<string> Missing,List<string> Rejected){public override string ToString()=> $"{Applied}/{Total} DDS · missing {Missing.Count} · rejected {Rejected.Count}";}
 public TextureResult SetTextureRoot(string root){if(!Directory.Exists(root))throw new DirectoryNotFoundException(root);TextureRoot=Path.GetFullPath(root);return ReloadTextures();}
 public TextureResult ReloadTextures(){int applied=0;var missing=new List<string>();var rejected=new List<string>();foreach(var p in Parts.Where(p=>p.VisibleInPreview)){try{bool found=TryTexture(p,Warnings);LoadAuxiliaryTextures(p,Warnings);if(found&&(p.ManualTexturePath!=null||TextureRoot==null||ResolveInRoot(TextureRoot,p.TextureReference)!=null))applied++;else missing.Add(p.Name+": "+p.TextureReference);}catch(Exception e){rejected.Add(p.Name+": "+e.Message);Warnings.Add(p.Name+": "+e.Message);}}if(JslotPath!=null&&Resources!=null&&File.Exists(JslotPath)){try{using var j=System.Text.Json.JsonDocument.Parse(File.ReadAllText(JslotPath));var root=j.RootElement;if(root.TryGetProperty("actor",out var actor)&&actor.TryGetProperty("hairColor",out var hc))FaceTint.ApplyHair(this,hc.GetUInt32());if(root.TryGetProperty("tintInfo",out var tint))FaceTint.Apply(this,tint,Resources,Warnings);ErinExtraTint.Apply(JslotPath,this,Resources,Warnings);}catch(Exception e){Warnings.Add("Tint refresh: "+e.Message);}}return new(Parts.Count(p=>p.VisibleInPreview),applied,missing,rejected);}
 bool TryTexture(FacePart part,List<string> warnings){
  // A chosen override that exists but fails decoding must not silently fall back.
  var path=part.ManualTexturePath??(TextureRoot==null?null:ResolveInRoot(TextureRoot,part.TextureReference))??Resources?.Texture(part.TextureReference)??ResolveTexture(part.Source,part.TextureReference,null);
  if(path==null){warnings.Add(part.Name+": diffuse texture not found; specify DDS manually (tint slot is not diffuse). "+part.TextureReference);return false;}
  try{SetTexture(part,path,false);return true;}catch(Exception e){warnings.Add(part.Name+": "+e.Message);throw;}
 }
 public void SetTexture(FacePart p,string path,bool manual=false){
  // Alpha testing uses the sampled DDS alpha, material opacity and vertex alpha.
  var image=DdsTexture.Load(path,p.Alpha);
  p.Diffuse=image;p.LegacyHairDiffuse=p.ErinTintedDiffuse=null;p.TexturePath=Path.GetFullPath(path);
  if(manual)p.ManualTexturePath=p.TexturePath;
  Warnings.RemoveAll(w=>w.StartsWith(p.Name+": diffuse texture not found"));
 }
 internal void LoadAuxiliaryTextures(FacePart part,List<string> warnings){
  var slots=new string[9];
  if(part.ExportedMaterial&&part.ExportPreviewBind==null&&part.Lighting.Type==4&&part.AuxiliaryTextures.ElementAtOrDefault(6) is {Length:>0} tint&&File.Exists(tint))slots[6]=tint;
  foreach(int index in new[]{1,2,3,4,5,6,7}){
   if(index==6&&slots[6]!=null)continue;
   string? reference=part.TextureReferences.ElementAtOrDefault(index);
   if(string.IsNullOrWhiteSpace(reference))continue;
   try{
    string logical=reference.Replace('\\','/').Trim();
    if(logical.StartsWith("Data/",StringComparison.OrdinalIgnoreCase))logical=logical[5..];
    if(logical.StartsWith("SKSE/",StringComparison.OrdinalIgnoreCase)){
     slots[index]=Resources?.Find(logical)??(TextureRoot==null?null:ResolveLogical(TextureRoot,logical))??"";
     if(slots[index].Length==0&&Path.GetExtension(logical).Equals(".dds",StringComparison.OrdinalIgnoreCase)&&
        Path.GetFileNameWithoutExtension(logical).Equals(Path.GetFileNameWithoutExtension(part.Source),StringComparison.OrdinalIgnoreCase)){
      string adjacent=Path.ChangeExtension(part.Source,".dds");if(File.Exists(adjacent))slots[index]=adjacent;
     }
    }else slots[index]=Resources?.Texture(logical)??ResolveTexture(part.Source,logical,TextureRoot)??"";
    if(slots[index].Length>0)warnings.Add($"{part.Name} DDS slot {index}: {slots[index]}");
   }catch(Exception error)when(ImportFiles.Expected(error)){warnings.Add($"{part.Name} DDS slot {index}: {error.Message}");}
  }
  part.AuxiliaryTextures=slots;
 }
 static string? ResolveLogical(string root,string logical){
  if(Path.IsPathRooted(logical)||logical.Split('/').Any(piece=>piece is "." or ".."||piece.Contains(':')))return null;
  var full=Path.Combine(root,logical);return File.Exists(full)?full:null;
 }
 public void ClearManualTexture(FacePart p){p.ManualTexturePath=null;TryTexture(p,Warnings);}
 public static string? ResolveInRoot(string root,string reference){
  string rel=reference.Replace('\\','/').Trim();if(Path.IsPathRooted(rel)||rel.Split('/').Any(p=>p==".."||p.Contains(':')))return null;
  if(rel.StartsWith("Data/",StringComparison.OrdinalIgnoreCase))rel=rel[5..];if(!rel.StartsWith("textures/",StringComparison.OrdinalIgnoreCase))rel="textures/"+rel;
  string full=Path.GetFullPath(root), normalized=full.Replace('\\','/').TrimEnd('/');var targets=new HashSet<string>(StringComparer.OrdinalIgnoreCase){Path.Combine(full,rel)};
  // A selected subtree is valid only when its complete suffix matches the NIF path.
  string[] pieces=rel.Split('/');for(int i=1;i<pieces.Length;i++){string suffix=string.Join('/',pieces.Take(i));if(normalized.EndsWith("/"+suffix,StringComparison.OrdinalIgnoreCase))targets.Add(Path.Combine(full,Path.Combine(pieces.Skip(i).ToArray())));}
  var found=targets.Select(Path.GetFullPath).Where(p=>p.StartsWith(full.TrimEnd(Path.DirectorySeparatorChar)+Path.DirectorySeparatorChar,StringComparison.OrdinalIgnoreCase)&&File.Exists(p)).Distinct(StringComparer.OrdinalIgnoreCase).ToList();
  if(found.Count>1)throw new InvalidDataException("Ambiguous texture paths in selected folder: "+reference);return found.SingleOrDefault();
 }
 public static string? ResolveTexture(string nif,string reference,string? root){if(root!=null&&ResolveInRoot(root,reference) is string chosen)return chosen;for(var d=new DirectoryInfo(Path.GetDirectoryName(nif)!);d!=null;d=d.Parent)if(d.Name.Equals("meshes",StringComparison.OrdinalIgnoreCase)&&d.Parent!=null)return ResolveInRoot(d.Parent.FullName,reference);return ResolveInRoot(Path.GetDirectoryName(nif)!,reference);}
 public string Compatibility(FacePart part,TriFace tri){var reference=part.IdentityReference??part.Reference;if(reference.Length!=tri.Vertices.Length)return "Vertex count differs; morph connection rejected.";if(!SameIndexedTopology(part.Indices,tri.Indices))return "Indexed topology differs; morph connection rejected (no vertex reordering).";return reference.Where((p,i)=>Vector3.Distance(p,new Vector3((float)tri.Vertices[i].X,(float)tri.Vertices[i].Y,(float)tri.Vertices[i].Z))>.005).Any()?"SCULPT: topology matches but reference positions differ. Confirm the same HeadPart vertex correspondence; count alone is not proof.":"EXACT: indexed topology and reference positions match.";}
 public static bool SameIndexedTopology(int[] a,int[] b)=>TriFace.SameIndexBuffer(a,b);
 public void AttachTri(FacePart part,TriFace tri,bool confirmSculpt=false,bool declaredExtension=false){
  string check=Compatibility(part,tri);
  if(!check.StartsWith("EXACT")&&!(check.StartsWith("SCULPT")&&(confirmSculpt||declaredExtension)))throw new InvalidDataException(check);
  if(part.Tri is { } existing){
   if(!existing.SameTopology(tri))throw new InvalidDataException("TRI extension topology differs.");
   bool different=!existing.SameReference(tri);
   if(different&&!declaredExtension&&!confirmSculpt)throw new InvalidDataException("TRI extension reference differs from the existing TRI.");
   var merged=existing.Clone(copyGeometry:false);
   merged.AddMorphs(tri,declaredExtension||confirmSculpt);
   part.Tri=merged;
   if(different)Warnings.Add(part.Name+": TRI extension reference difference accepted; morph deltas retain their vertex indices.");
  }else part.Tri=tri.Clone(copyGeometry:false);
  Warnings.AddRange(part.Tri.Warnings.Select(w=>part.Name+": "+w));part.SculptConfirmed|=confirmSculpt;part.LastWeights=null;signature="";
 }
 public void AttachManualTri(FacePart part,string path,TriFace tri){
  if(!Parts.Contains(part))throw new InvalidDataException("Selected part is not in this face.");
  int shared=Math.Min(part.Reference.Length,tri.Vertices.Length);
  var reference=part.ManualTris.LastOrDefault().Data??part.Tri;
  string previous=reference!=null&&!reference.SameReference(tri)?"; baseline differs from the previous TRI":"";
  int overrides=tri.Morphs.Count(m=>part.TryGetMorph(m.Key,out var prior)&&!prior.AsSpan().SequenceEqual(m.Value));
  string check=Compatibility(part,tri);
  if(check.StartsWith("Vertex count"))check="Vertex counts differ. Manual attachment uses shared indices only.";
  else if(check.StartsWith("Indexed topology"))check="Indexed topology differs. Manual attachment uses the original indices without remapping.";
  part.ManualTris.RemoveAll(t=>StringComparer.OrdinalIgnoreCase.Equals(t.Path,path));
  part.ManualTris.Add((path,tri));
  Warnings.Add($"{part.Name}: manual TRI registered: {path}; matched indices={shared}; skipped TRI entries per morph={tri.Vertices.Length-shared}; untouched mesh vertices={part.Reference.Length-shared}; overrides={overrides}{previous}. {check}");
  part.LastWeights=null;signature="";
 }
 public bool DetachManualTri(FacePart part,string path){
  if(!Parts.Contains(part)||part.ManualTris.RemoveAll(t=>StringComparer.OrdinalIgnoreCase.Equals(t.Path,path))==0)return false;
  part.LastWeights=null;signature="";
  Warnings.Add($"{part.Name}: manual TRI disconnected: {path}");
  return true;
 }
 public int TriConnectionIssues{get;private set;}
 internal void ReportTriIssue(string detail){TriConnectionIssues++;Warnings.Add(detail);}
 internal void AttachVerifiedExpression(FacePart target,TriFace tri){
  AttachTriPreservingExisting(target,tri,true);
 }
 internal void AttachTriPreservingExisting(FacePart part,TriFace tri,bool confirmSculpt=false){
  if(part.Tri is { } primary){
   var probe=primary.Clone(copyGeometry:false);
   probe.AddMorphs(tri,confirmSculpt);
   if(probe.Conflicts.Count>primary.Conflicts.Count||primary.Morphs.Keys.Any(key=>!probe.Morphs.ContainsKey(key)))
    throw new InvalidDataException("Conflicting morphs would replace an existing binding.");
  }
  AttachTri(part,tri,confirmSculpt);
 }
 public void Apply(Preset? preset){var morphs=preset==null?[]:MorphSelection.Resolve(preset,true);string next=string.Join(";",morphs.Select(m=>m.Backend+":"+m.Id+":"+m.Name+"="+m.Strength.ToString("R",System.Globalization.CultureInfo.InvariantCulture)));if(signature==next&&Parts.All(p=>p.Positions.Length>0))return;signature=next;foreach(var p in Parts){var relevant=morphs.Where(m=>p.HasMorph((m.Backend=="MFG"?TriFace.MfgName(m.Id):m.Name)??"")).ToList();string state=string.Join(";",relevant.Select(m=>m.Backend+":"+m.Id+":"+m.Name+"="+m.Strength.ToString("R",System.Globalization.CultureInfo.InvariantCulture)));if(p.LastWeights==state&&p.Positions.Length>0)continue;p.LastWeights=state;var vertices=(Vector3[])p.Reference.Clone();foreach(var m in relevant){string? name=m.Backend=="MFG"?TriFace.MfgName(m.Id):m.Name;if(name==null||!p.TryGetMorph(name,out var deltas))continue;float gain=(float)(m.Strength/100);for(int i=0, count=Math.Min(vertices.Length,deltas.Length);i<count;i++)vertices[i]+=new Vector3((float)deltas[i].X,(float)deltas[i].Y,(float)deltas[i].Z)*gain;}if(vertices.Any(v=>!Finite(v))){
   string issue="Geometry diagnostic: non-finite live expression rejected for "+p.Name+"; neutral vertices retained.";
   if(!Warnings.Contains(issue))Warnings.Add(issue);
   vertices=(Vector3[])p.Reference.Clone();
  }p.Positions=vertices;}GeometryUpdates++;}
 public static bool Finite(Vector3 v)=>float.IsFinite(v.X)&&float.IsFinite(v.Y)&&float.IsFinite(v.Z);
 static bool IsHeadBone(string n)=>n is "NPC Head [Head]" or "NPC Neck [Neck]" or "NPC Spine2 [Spn2]"||n.Contains("Eye",StringComparison.OrdinalIgnoreCase)||n.Contains("Jaw",StringComparison.OrdinalIgnoreCase)||n.Contains("Hair",StringComparison.OrdinalIgnoreCase);


}


