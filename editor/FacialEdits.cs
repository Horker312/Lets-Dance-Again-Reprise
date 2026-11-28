using FacialPresets;
using System.Text.Json;
namespace DanceStudio;
public static class FacialEdits {
 public static FacialSegment Copy(FacialSegment c)=>JsonSerializer.Deserialize<FacialSegment>(JsonSerializer.Serialize(c))!;
 public static FacialSegment TimingSnapshot(FacialSegment c)=>new(){Id=c.Id,Channel=c.Channel,Start=c.Start,End=c.End,Gain=c.Gain,FadeIn=c.FadeIn,FadeOut=c.FadeOut,PlaybackSpeed=c.PlaybackSpeed,SourceOffset=c.SourceOffset,EnvelopeOffset=c.EnvelopeOffset,EnvelopeDuration=c.EnvelopeDuration,Clip=c.Clip,Preset=c.Preset,StrengthCurve=c.StrengthCurve?.Select(p=>new StrengthPoint{Id=p.Id,Time=p.Time,Value=p.Value,Interpolation=p.Interpolation}).ToList()};
 public static void Timing(FacialSegment to,FacialSegment from){to.Start=from.Start;to.End=from.End;to.SourceOffset=from.SourceOffset;to.EnvelopeOffset=from.EnvelopeOffset;to.EnvelopeDuration=from.EnvelopeDuration;to.StrengthCurve=from.StrengthCurve?.Select(p=>new StrengthPoint{Id=p.Id,Time=p.Time,Value=p.Value,Interpolation=p.Interpolation}).ToList();}
 public static FacialSegment Resize(FacialSegment original,int edge,double delta,IReadOnlyList<FacialSegment>? all=null){var c=TimingSnapshot(original);double a=original.Start,b=original.End;if(edge<0){double min=c.Clip==null?0:Math.Max(0,a-c.SourceOffset/c.PlaybackSpeed);if(all!=null)min=Math.Max(min,all.Where(t=>t.Id!=original.Id&&t.Channel==original.Channel&&t.End<=a).Select(t=>t.End).DefaultIfEmpty(0).Max());c.Start=Math.Clamp(a+delta,Math.Min(min,a),Math.Max(a,b-.001));if(c.Clip!=null)c.SourceOffset+=(c.Start-a)*c.PlaybackSpeed;}else{double max=c.Clip==null?ProjectRules.MaxProjectTime:Math.Min(ProjectRules.MaxProjectTime,a+(c.Clip.Duration-c.SourceOffset)/c.PlaybackSpeed);if(all!=null)max=Math.Min(max,all.Where(t=>t.Id!=original.Id&&t.Channel==original.Channel&&t.Start>=b).Select(t=>t.Start).DefaultIfEmpty(ProjectRules.MaxProjectTime).Min());c.End=Math.Clamp(b+delta,Math.Min(b,a+.001),Math.Max(b,max));}double origin=a-original.EnvelopeOffset,finish=origin+(original.EnvelopeDuration??b-a);origin=Math.Min(origin,c.Start);finish=Math.Max(finish,c.End);if(c.StrengthCurve!=null){double shift=a-original.EnvelopeOffset-origin;foreach(var point in c.StrengthCurve)point.Time+=shift;}c.EnvelopeOffset=c.Start-origin;c.EnvelopeDuration=finish-origin;return c;}
 // A translation does not change source offsets, clip data, curves or gains.
 public static FacialSegment MoveSnapshot(FacialSegment c)=>new(){Id=c.Id,Channel=c.Channel,Start=c.Start,End=c.End,EnvelopeOffset=c.EnvelopeOffset,EnvelopeDuration=c.EnvelopeDuration};
 // Each stationary interval excludes an OPEN range of group translations.
 // End == Start is legal: do not merge ranges which only touch.
 // Bound arithmetic error at the maximum project time, not a frame-sized tolerance.
 const double ContactRoundoff=4*2.220446049250313e-16*ProjectRules.MaxProjectTime;
 public sealed class CollisionPlan {
  readonly double lo,hi;readonly (double Low,double High)[] forbidden=[];readonly bool valid;
  internal CollisionPlan(List<FacialSegment> stationary,IReadOnlyList<FacialSegment> moving){
   if(moving.Count==0||moving.Any(c=>!double.IsFinite(c.Start)||!double.IsFinite(c.End)||c.End<=c.Start))return;
   lo=-moving.Min(c=>c.Start);hi=ProjectRules.MaxProjectTime-moving.Max(c=>c.End);if(lo>hi)return;
   var lanes=stationary.GroupBy(c=>c.Channel).ToDictionary(g=>g.Key,g=>g.OrderBy(c=>c.Start).ToArray());
   // Merge sorted interval streams as they are generated; avoid a quadratic-sized temporary list.
   var queue=new PriorityQueue<(FacialSegment Old,FacialSegment[] Lane,int Index),(double Low,int Sequence)>();int sequence=0;
   foreach(var old in moving)if(lanes.TryGetValue(old.Channel,out var lane)&&lane.Length>0)queue.Enqueue((old,lane,0),(lane[0].Start-old.End,sequence++));
   var ranges=new List<(double Low,double High)>();
   while(queue.TryDequeue(out var entry,out var priority)){
    var other=entry.Lane[entry.Index];double a=priority.Low,b=other.End-entry.Old.Start;
    if(a<hi&&b>lo){if(ranges.Count>0&&a<ranges[^1].High){var last=ranges[^1];if(last.High-a<=ContactRoundoff&&b>last.High)ranges.Add((last.High,b));else ranges[^1]=(last.Low,Math.Max(last.High,b));}else ranges.Add((a,b));}
    int next=entry.Index+1;if(next<entry.Lane.Length&&entry.Lane[next].Start-entry.Old.End<hi)queue.Enqueue((entry.Old,entry.Lane,next),(entry.Lane[next].Start-entry.Old.End,sequence++));
   }
   forbidden=ranges.ToArray();valid=true;
  }
  bool Resolve(double want,out double value){value=0;if(!valid||!double.IsFinite(want))return false;value=Math.Clamp(want,lo,hi);
   int left=0,right=forbidden.Length;while(left<right){int mid=left+(right-left)/2;if(forbidden[mid].Low<value)left=mid+1;else right=mid;}
   if(left==0)return true;var (a,b)=forbidden[left-1];if(value>=b)return true;
   bool canLeft=a>=lo,canRight=b<=hi;if(!canLeft&&!canRight)return false;value=canLeft&&(!canRight||value-a<=b-value)?a:b;return true;
  }
  internal bool Nearest(double requested,out double delta,double? unsnapped){delta=0;if(!valid||!double.IsFinite(requested))return false;
   if(unsnapped is double raw&&double.IsFinite(raw)&&Resolve(raw,out double rawDelta)&&rawDelta!=Math.Clamp(raw,lo,hi)){delta=rawDelta;return true;}return Resolve(requested,out delta);
  }
 }
 public static CollisionPlan PrepareMove(List<FacialSegment> all,IReadOnlyList<FacialSegment> originals){var ids=originals.Select(c=>c.Id).ToHashSet();return new CollisionPlan(all.Where(c=>!ids.Contains(c.Id)).ToList(),originals);}

 sealed class Position(FacialSegment row,double start,double end,bool moving){public FacialSegment Row=row;public double Start=start,End=end;public bool Moving=moving;}
 static bool Fit(List<FacialSegment> stationary,IReadOnlyList<FacialSegment> moving,double requested,out List<Position> result,double? unsnapped=null,CollisionPlan? plan=null){
  result=[];
  if(!(plan??new CollisionPlan(stationary,moving)).Nearest(requested,out double delta,unsnapped))return false;
  const double roundoff=ContactRoundoff;
  var positions=moving.Select(c=>new Position(c,c.Start+delta,c.End+delta,true)).ToList();
  foreach(var p in positions){if(Math.Abs(p.Start)<=roundoff)p.Start=0;if(Math.Abs(p.End-ProjectRules.MaxProjectTime)<=roundoff)p.End=ProjectRules.MaxProjectTime;}
  // Canonicalize floating-point contact to the existing edge, not a frame grid
  // or an overlap tolerance. The shared validator still rejects all overlaps.
  var affected=moving.Select(c=>c.Channel).ToHashSet();
  foreach(var lane in positions.Concat(stationary.Where(c=>affected.Contains(c.Channel)).Select(c=>new Position(c,c.Start,c.End,false))).GroupBy(p=>p.Row.Channel)){
   Position? previous=null;
   foreach(var p in lane.OrderBy(p=>p.Start).ThenBy(p=>p.End)){
    if(previous!=null){double gap=p.Start-previous.End;
     if(Math.Abs(gap)<=roundoff&&(p.Moving||previous.Moving)){if(p.Moving)p.Start=previous.End;else previous.End=p.Start;}
     else if(gap<0)return false;
    }
    previous=p;
   }
  }
  if(positions.Any(p=>p.Start<0||p.End>ProjectRules.MaxProjectTime||p.End<=p.Start))return false;
  result=positions;return true;
 }
 public static bool Move(List<FacialSegment> all,IReadOnlyList<FacialSegment> originals,double delta,double? unsnapped=null,CollisionPlan? plan=null){
  if(originals.Count==0)return false;var byId=all.ToDictionary(c=>c.Id);if(originals.Any(c=>!byId.ContainsKey(c.Id)))return false;
  var ids=originals.Select(c=>c.Id).ToHashSet();if(!Fit(all.Where(c=>!ids.Contains(c.Id)).ToList(),originals,delta,out var positions,unsnapped,plan))return false;
  foreach(var p in positions){var target=byId[p.Row.Id];target.Start=p.Start;target.End=p.End;}return true;
 }
 // New placements use the same nearest-free calculation as existing blocks.
 public static bool FitPlacement(List<FacialSegment> all,List<FacialSegment> additions,double time){
  if(additions.Count==0||all.Count+additions.Count>FacialLimits.TimelineSegments||!Fit(all,additions,time,out var positions))return false;
  foreach(var p in positions){p.Row.Start=p.Start;p.Row.End=p.End;}return true;
 }
 public static bool PreviewPlacement(List<FacialSegment> all,string[] channels,double length,double time,out double at){
  at=time;var bounds=channels.Select(ch=>new FacialSegment{Channel=ch,Start=0,End=length}).ToList();
  if(!FitPlacement(all,bounds,time))return false;at=bounds[0].Start;return true;
 }
 public static void RestoreMove(FacialSegment to,FacialSegment from){to.Start=from.Start;to.End=from.End;}

 public static string[] Channels(Preset? p,FacialClip? clip)=>(clip==null?p!.Channels.Where(c=>c.Value.Morphs.Count>0).Select(c=>c.Key):clip.Keys.SelectMany(k=>k.State.Channels.Where(c=>c.Value.Morphs.Count>0).Select(c=>c.Key))).Distinct().ToArray();
 public static List<FacialSegment> Placement(Preset? p,FacialClip? clip,double time){if(!double.IsFinite(time)||time<0)throw new System.IO.InvalidDataException("Invalid placement time");var sourcePreset=p==null?new Preset():FacialTimeline.Copy(p);var sourceClip=clip==null?null:JsonSerializer.Deserialize<FacialClip>(JsonSerializer.SerializeToUtf8Bytes(clip));var result=Channels(p,clip).Select(ch=>new FacialSegment{Start=time,End=time+(clip?.Duration??1),Channel=ch,Preset=sourcePreset,Clip=sourceClip}).ToList();if(result.Count==0)throw new System.IO.InvalidDataException(UiText.T("libNoChannels"));return result;}
}
