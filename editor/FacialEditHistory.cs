using FacialPresets;
namespace DanceStudio;
// Timeline owns its imported source assets. Edits change placement/curve data only;
// source presets and clips are never edited in place by Dance Studio.
internal sealed class FacialEditHistory {
 readonly List<List<FacialSegment>> undo=[],redo=[];
 List<FacialSegment>? pending;
 public bool IsEditing=>pending!=null;
 static List<FacialSegment> Capture(List<FacialSegment> rows)=>rows.Select(c=>new FacialSegment{
  Id=c.Id,Channel=c.Channel,Start=c.Start,End=c.End,Gain=c.Gain,FadeIn=c.FadeIn,FadeOut=c.FadeOut,
  EnvelopeOffset=c.EnvelopeOffset,EnvelopeDuration=c.EnvelopeDuration,SourceOffset=c.SourceOffset,PlaybackSpeed=c.PlaybackSpeed,
  Clip=c.Clip,Preset=c.Preset,StrengthCurve=c.StrengthCurve?.Select(p=>new StrengthPoint{Id=p.Id,Time=p.Time,Value=p.Value,Interpolation=p.Interpolation}).ToList()
 }).ToList();
 static bool Same(FacialSegment a,FacialSegment b)=>a.Id==b.Id&&a.Channel==b.Channel&&a.Start==b.Start&&a.End==b.End&&a.Gain==b.Gain&&a.FadeIn==b.FadeIn&&a.FadeOut==b.FadeOut&&a.EnvelopeOffset==b.EnvelopeOffset&&a.EnvelopeDuration==b.EnvelopeDuration&&a.SourceOffset==b.SourceOffset&&a.PlaybackSpeed==b.PlaybackSpeed&&ReferenceEquals(a.Clip,b.Clip)&&ReferenceEquals(a.Preset,b.Preset)&&((a.StrengthCurve==null&&b.StrengthCurve==null)||(a.StrengthCurve!=null&&b.StrengthCurve!=null&&a.StrengthCurve.Select(p=>(p.Id,p.Time,p.Value,p.Interpolation)).SequenceEqual(b.StrengthCurve.Select(p=>(p.Id,p.Time,p.Value,p.Interpolation)))));
 // Estimate retained objects once per source, not once per placement/snapshot.
 readonly System.Runtime.CompilerServices.ConditionalWeakTable<object,Cost> costs=new();
 sealed class Cost(long bytes){public long Bytes=bytes;}
 static long PresetCost(Preset p)=>512L+2L*(p.Name.Length+p.Profile.Length+p.RequiredResources.Sum(s=>(long)(s?.Length??0)))+p.Channels.Values.Sum(c=>128L+c.Morphs.Sum(m=>128L+2L*(m.Id.Length+m.Name.Length+m.Backend.Length)));
 long AssetCost(object o)=>costs.GetValue(o,key=>new Cost(key is FacialClip c?512L+c.Keys.Sum(k=>96L+PresetCost(k.State)):PresetCost((Preset)key))).Bytes;
 void Trim(List<List<FacialSegment>> history){long bytes=0;var seen=new HashSet<object>(ReferenceEqualityComparer.Instance);int keep=0;
  for(int i=history.Count-1;i>=0;i--){foreach(var c in history[i]){bytes+=256L+128L*(c.StrengthCurve?.Count??0);if(seen.Add(c.Preset))bytes+=AssetCost(c.Preset);if(c.Clip!=null&&seen.Add(c.Clip))bytes+=AssetCost(c.Clip);}if(keep>0&&(keep>=100||bytes>96L*1024*1024))break;keep++;}if(history.Count>keep)history.RemoveRange(0,history.Count-keep);
 }
 public void Begin(List<FacialSegment> rows)=>pending??=Capture(rows);
 public bool Commit(List<FacialSegment> rows){if(pending==null)return false;var old=pending;pending=null;if(old.Count==rows.Count&&old.Zip(rows).All(pair=>Same(pair.First,pair.Second)))return false;undo.Add(old);redo.Clear();Trim(undo);return true;}
 public List<FacialSegment>? Cancel(){var old=pending;pending=null;return old;}
 static List<FacialSegment> Pop(List<List<FacialSegment>> stack){var value=stack[^1];stack.RemoveAt(stack.Count-1);return value;}
 public List<FacialSegment>? Undo(List<FacialSegment> rows){if(pending!=null)Commit(rows);if(undo.Count==0)return null;redo.Add(Capture(rows));Trim(redo);return Pop(undo);}
 public List<FacialSegment>? Redo(List<FacialSegment> rows){if(pending!=null||redo.Count==0)return null;undo.Add(Capture(rows));Trim(undo);return Pop(redo);}
}
