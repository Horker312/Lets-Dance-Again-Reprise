namespace FaceAssets;
public static class ImportOverview {
 public sealed record Item(string Label,string State,string Detail);
 public static bool IsIncompleteMaterial(string note)=>
  note.Contains("Export FaceTint was referenced but could not be resolved:",StringComparison.Ordinal)||
  note.StartsWith("Erin complexion definition missing:",StringComparison.Ordinal)||
  note.StartsWith("Erin complexion resource missing:",StringComparison.Ordinal)||
  note.StartsWith("Erin complexion skipped:",StringComparison.Ordinal)||
  note.StartsWith("Erin preset eye DDS unresolved:",StringComparison.Ordinal)||
  (note.StartsWith("Preset face overlay ",StringComparison.Ordinal)&&!note.Contains(" applied:",StringComparison.Ordinal))||
  note.StartsWith("RaceMenu face texture slot ",StringComparison.Ordinal)||note.StartsWith("Preset texture path rejected:",StringComparison.Ordinal)||
  note.Contains(": rejected RaceMenu faceTextures slot ",StringComparison.Ordinal)||
  (note.StartsWith("Preset material override",StringComparison.Ordinal)&&!note.Contains(" applied:",StringComparison.Ordinal))||
  (note.StartsWith("Erin extra tint ",StringComparison.Ordinal)&&!note.StartsWith("Erin extra tint applied:",StringComparison.Ordinal))||
  note.StartsWith("Preset tint ",StringComparison.Ordinal)||note.StartsWith("Preset face texture unavailable:",StringComparison.Ordinal)||
  note.StartsWith("Preset hair color rejected:",StringComparison.Ordinal)||
  note.StartsWith("Runtime HeadPart texture cannot be uniquely resolved:",StringComparison.Ordinal);
 public static List<Item> Describe(FaceScene scene,IEnumerable<string> messages){
  var parts=scene.Parts.Where(p=>p.VisibleInPreview&&!p.Hidden&&p.Opacity>0).ToArray();
  var notes=messages.ToList();bool Matches(FacePart p,uint type)=>type switch{1=>p.PreviewRole==PreviewPartRole.Face,2=>PreviewPartRoles.Anatomy(p)==PreviewPartRole.Eye,3=>p.PreviewRole==PreviewPartRole.Hair,6=>p.PreviewRole==PreviewPartRole.Brow,_=>p.HeadPartType==type};
  bool Part(uint type)=>parts.Any(p=>Matches(p,type)&&(type!=2||p.PreviewRole==PreviewPartRole.Eye)&&p.Reference.Length>0&&p.HasPrimitives&&p.Opacity>0);
  bool textured(uint type)=>parts.Where(p=>Matches(p,type)).All(p=>p.Diffuse!=null);
  string Details(uint type)=>string.Join(" / ",parts.Where(p=>Matches(p,type)).Select(p=>(p.HeadPartId.Length>0?p.HeadPartId+" → "+p.LogicalModel:p.Name)+(p.UserPreviewHidden?" [user hidden]":"")));
  bool incomplete=notes.Any(n=>n.StartsWith("HairPositioner target rejected:")||n.StartsWith("HairPositioner target deferred:")||n.StartsWith("HairPositioner target missing:")||n.StartsWith("Erin runtime expression visibility unresolved:")||n.StartsWith("Geometry diagnostic:")||n.Contains("not reconstructed")||n.Contains("Sculpt not applied")||n.Contains("correspondence not proven")||n.Contains("mapping unavailable")||n.Contains("Custom TRI morph unavailable")||n.StartsWith("Preset slider missing")||n.StartsWith("Race base morph unresolved")||n.StartsWith("Preset actor weight rejected")||(n.StartsWith("Erin HeadPartAdjust")&&!n.Contains(" applied:")));
  var material=notes.Where(IsIncompleteMaterial).Concat(parts.SelectMany(p=>Enumerable.Range(1,Math.Max(0,p.TextureReferences.Length-1))
    .Where(slot=>p.Lighting.UsesTextureSlot(slot)&&!string.IsNullOrWhiteSpace(p.TextureReferences[slot])&&
      string.IsNullOrWhiteSpace(p.AuxiliaryTextures.ElementAtOrDefault(slot))&&!(slot==6&&p.Lighting.Type==4&&p.PresetFaceTint!=null))
    .Select(slot=>$"{p.Name}: active NIF slot {slot} unresolved: {p.TextureReferences[slot]}"))).Distinct().ToArray();
  var all=parts.SelectMany(p=>p.MorphNames).ToList();
  return [new("얼굴",Part(1)?"연결됨":"실패",Details(1)),new("눈",Part(2)?(textured(2)?(material.Any(n=>n.StartsWith("Runtime HeadPart texture")||n.StartsWith("Erin preset eye DDS unresolved:"))?"부분 적용":"메시·텍스처 연결됨"):"텍스처 누락"):"누락",Part(2)?Details(2):string.Join(" / ",notes.Where(n=>n.Contains("HDPT unavailable")||n.Contains("Runtime HeadPart")))),new("속눈썹",parts.Any(p=>p.PreviewRole==PreviewPartRole.Lash)?"연결됨":"프리셋에 없거나 누락",string.Join(" / ",parts.Where(p=>p.PreviewRole==PreviewPartRole.Lash).Select(p=>p.Name+" · "+p.HeadPartId))),new("눈썹",Part(6)?"연결됨":"프리셋에 없거나 누락",Details(6)),new("머리카락",Part(3)?"연결됨":"프리셋에 없거나 누락",Details(3)),new("텍스처",parts.All(p=>p.Diffuse!=null)&&material.Length==0?"연결됨 · 재질은 근사":"부분 적용",string.Join(" / ",parts.Where(p=>p.Diffuse==null).Select(p=>p.Name+": "+p.TextureReference).Concat(material))),new("얼굴형",scene.ExportedNifPath!=null?"내보낸 NIF 적용 · 부분 확인":incomplete?"일부 변형 누락":"지원 변형 적용",scene.ExportedNifPath??string.Join(" / ",notes.Where(n=>n.Contains("not reconstructed")||n.Contains("Sculpt not applied")).Take(3))),new("MFG 표정",all.Any(n=>n is "Aah" or "BlinkLeft" or "MoodHappy")?"TRI 연결됨":"제한 있음","눈동자·턱 노드 회전과 게임 내 합성은 별도 확인"),new("MFEE 표정",all.Any(n=>n.StartsWith("Mood")&&n is not ("MoodNeutral" or "MoodHappy" or "MoodSad" or "MoodAnger" or "MoodFear" or "MoodSurprise" or "MoodPuzzled" or "MoodDisgusted"))?"확장 TRI 연결됨":"제한 있음","게임 API 등록 여부는 미검증")];
 }
}
