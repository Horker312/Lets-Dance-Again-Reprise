using System.Text.Json;
namespace FacialPresets;
// Keep these bounds aligned with runtime/FacialTimeline.h. They are Studio policy, not engine limits.
public static class FacialLimits {
 public const int ClipSeconds=1800, ClipKeys=6144, CurvePoints=6144, TimelineSegments=12288, ClipPlacements=1536;
 public const int ClipBytes=24*1024*1024, TimelineBytes=6*1024*1024;
}
public sealed class FacialKey {public Guid Id{get;set;}=Guid.NewGuid();public double Time{get;set;}public string Interpolation{get;set;}="Linear";public Preset State{get;set;}=new();}
public sealed class FacialClip {
 public int SchemaVersion{get;set;}=1;public Guid Id{get;set;}=Guid.NewGuid();public string Name{get;set;}="새 클립";public string Profile{get;set;}="vanilla";public double Duration{get;set;}=2;public List<string> RequiredResources{get;set;}=[];public List<FacialKey> Keys{get;set;}=[];
 // Mutable authoring lists may be unsorted; retain the reference evaluator for direct callers.
 public Preset Evaluate(double time){FacialKey? a=null,b=null;foreach(var key in Keys){if(key.Time<=time){if(a==null||key.Time>=a.Time)a=key;}else if(b==null||key.Time<b.Time)b=key;}return EvaluatePair(time,a,b);}
 // Prepared evaluator is for stable playback sessions only. Rebuild after key add/remove/retime.
 public Func<double,Preset> PrepareEvaluation(){var ordered=Keys.OrderBy(k=>k.Time).ToArray();return time=>{int lo=0,hi=ordered.Length;while(lo<hi){int mid=lo+(hi-lo)/2;if(ordered[mid].Time<=time)lo=mid+1;else hi=mid;}return EvaluatePair(time,lo==0?null:ordered[lo-1],lo==ordered.Length?null:ordered[lo]);};}
 Preset EvaluatePair(double time,FacialKey? a,FacialKey? b){var result=new Preset{Profile=Profile,Name=Name,Channels=new(),RequiredResources=[..RequiredResources]};if(!double.IsFinite(time)||time<0||time>Duration||a==null)return result;result=b==null||a.Interpolation=="Hold"?ClipInterpolation.ActiveCopy(a.State):ClipInterpolation.Blend(a.State,b.State,(time-a.Time)/(b.Time-a.Time));result.RequiredResources=result.RequiredResources.Concat(RequiredResources).Distinct().ToList();return result;
 }
}
public static class FacialClipFile {
 static readonly JsonSerializerOptions Options=new(){PropertyNamingPolicy=JsonNamingPolicy.CamelCase,PropertyNameCaseInsensitive=true,WriteIndented=false};
 public static void Validate(FacialClip c){if(c.SchemaVersion!=1||c.Id==Guid.Empty||string.IsNullOrWhiteSpace(c.Name)||c.Name.Length>200||c.Profile is not ("vanilla" or "erin")||!double.IsFinite(c.Duration)||c.Duration<=0||c.Duration>FacialLimits.ClipSeconds||c.Keys==null||c.Keys.Count>FacialLimits.ClipKeys||c.RequiredResources==null)throw new InvalidDataException("클립 형식·길이가 잘못되었습니다.");var names=new Dictionary<string,string>();var times=new HashSet<double>();var ids=new HashSet<Guid>();foreach(var k in c.Keys){if(k==null||k.Id==Guid.Empty||!double.IsFinite(k.Time)||k.Time<0||k.Time>c.Duration||!times.Add(k.Time)||!ids.Add(k.Id)||k.Interpolation is not ("Hold" or "Linear")||k.State==null)throw new InvalidDataException("키프레임 시간·ID·보간이 잘못되었거나 중복입니다.");PresetFile.Validate(k.State);foreach(var m in k.State.Channels.Values.SelectMany(ch=>ch.Morphs).Where(m=>m.Backend=="MFEE")){if(names.TryGetValue(m.Id,out var name)&&name!=m.Name)throw new InvalidDataException("같은 MFEE 식별자에 서로 다른 모프 이름이 지정되었습니다.");names[m.Id]=m.Name;}}}
 public static FacialClip Load(string path){if(new FileInfo(path).Length>FacialLimits.ClipBytes)throw new InvalidDataException("클립 파일이 너무 큽니다.");using var stream=File.OpenRead(path);if(stream.Length>FacialLimits.ClipBytes)throw new InvalidDataException("클립 파일이 너무 큽니다.");using var reader=new StreamReader(stream);var text=reader.ReadToEnd();if(System.Text.Encoding.UTF8.GetByteCount(text)>FacialLimits.ClipBytes)throw new InvalidDataException("클립 파일이 너무 큽니다.");using var j=JsonDocument.Parse(text);foreach(var key in new[]{"schemaVersion","id","name","profile","duration","keys"})if(j.RootElement.ValueKind!=JsonValueKind.Object||!j.RootElement.TryGetProperty(key,out _))throw new InvalidDataException("클립 필수 필드가 없습니다.");JsonShape.Clip(j.RootElement);var c=j.RootElement.Deserialize<FacialClip>(Options)??throw new InvalidDataException();Validate(c);return c;}
 public static void Save(string path,FacialClip c){Validate(c);var temp=path+Guid.NewGuid()+".tmp";try{using(var stream=File.Create(temp)){JsonSerializer.Serialize(stream,c,Options);if(stream.Length>FacialLimits.ClipBytes)throw new InvalidDataException("클립이 너무 큽니다.");}File.Move(temp,path,true);}finally{if(File.Exists(temp))File.Delete(temp);}}
}
