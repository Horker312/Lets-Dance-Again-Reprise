using System.IO;
using System.Text.Json;
namespace DanceStudio;

public sealed class TrackEdit {
 public string Path {get;set;}="";
 public int? HkxBindingIndex {get;set;}=null;
 public string? IdentityRigProof {get;set;}
 public double In {get;set;}
 public double Out {get;set;}
 public double Start {get;set;}
 public bool HoldEnd {get;set;}=true;
 public double Speed {get;set;}=1;
 [System.Text.Json.Serialization.JsonIgnore]
 public double TimelineDuration=>(Out-In)/Speed;
 [System.Text.Json.Serialization.JsonIgnore]
 public double TimelineEnd=>Start+TimelineDuration;
 public double SourceTime(double timeline)=>In+(timeline-Start)*Speed;
 public void MoveStart(double original,double delta){Start=Math.Max(0,original+delta);}
 public void TrimStart(double originalIn,double originalOut,double originalStart,double timelineDelta,double fps){
  originalStart=Math.Max(0,originalStart);double gap=Math.Min(Math.Max(0,originalOut-originalIn),Speed/Math.Max(1,fps));double lower=Math.Max(-originalIn,-originalStart*Speed),upper=Math.Max(lower,originalOut-originalIn-gap);double sourceDelta=Math.Clamp(timelineDelta*Speed,lower,upper);In=originalIn+sourceDelta;Start=Math.Max(0,originalStart+sourceDelta/Speed);
 }
 public void TrimEnd(double originalIn,double originalOut,double timelineDelta,double sourceDuration){double upper=Math.Max(originalIn,sourceDuration),lower=Math.Min(upper,originalIn+.001);Out=Math.Clamp(originalOut+timelineDelta*Speed,lower,upper);}
 public void Validate(double sourceDuration) {
  if(!double.IsFinite(Speed)||Speed<.05||Speed>8)throw new InvalidDataException(UiText.T("t0246"));
  if(!double.IsFinite(In)||!double.IsFinite(Out)||!double.IsFinite(Start)||In<0||Out<=In||Out>sourceDuration+0.0001)
   throw new InvalidDataException(UiText.T("t0247"));
 }
}
public sealed class SongProject {
 public Dictionary<string,SourceFingerprint> SourceFingerprints {get;set;}=new();
 public List<FacialPresets.FacialSegment> FacialTracks {get;set;}=[];
 public int SchemaVersion {get;set;}=5;
 public string Id {get;set;}=Guid.NewGuid().ToString("N");
 public Dictionary<string,string> PackageIds {get;set;}=new(){["both"]=Guid.NewGuid().ToString("N"),["dance"]=Guid.NewGuid().ToString("N"),["camera"]=Guid.NewGuid().ToString("N")};
 public static string PackageKind(bool dance,bool camera)=>dance?(camera?"both":"dance"):"camera";
 public string PackageId(bool dance,bool camera){string kind=PackageKind(dance,camera);PackageIds??=new();if(!PackageIds.TryGetValue(kind,out var id)||string.IsNullOrWhiteSpace(id))PackageIds[kind]=id=Guid.NewGuid().ToString("N");return id;}
 public void RemoveTrack(int index){switch(index){case 0:Dance=new();break;case 1:Camera=new();break;case 2:Audio=new();break;default:throw new ArgumentOutOfRangeException(nameof(index));}}

 public string Title {get;set;}=UiText.T("t0150");
 public string Skeleton {get;set;}=Rig.BuiltinId;
 public TrackEdit Dance {get;set;}=new();
 public TrackEdit Camera {get;set;}=new();
 public TrackEdit Audio {get;set;}=new();
 public double ExportIn {get;set;}
 public double ExportOut {get;set;}=10;
 public OutputRate DanceOutputFps {get;set;}=new();
 public OutputRate CameraSampleFps {get;set;}=new();
 [System.Text.Json.Serialization.JsonIgnore]
 public int Fps {get=>24;set{DanceOutputFps=new(){Mode="Manual",Value=value};CameraSampleFps=new(){Mode="Manual",Value=value};}}
 public double Fov {get;set;}=45;
 public double CameraHeightOffset {get;set;}
 public string FovMode {get;set;}="Manual";
 public double PreviewAspectRatio {get;set;}=16.0/9;
 public double PreviewVolume {get;set;}=.7;
 public bool ApplyVolumeInGame {get;set;}
 public bool MirrorPlayer {get;set;}
 public bool MirrorCamera {get;set;}
 public double PlayerYaw {get;set;}
 public double CameraYaw {get;set;}
 public string CameraForward {get;set;}="+Y";
 public int CameraBone {get;set;}=-1;
 public bool CameraBoneManual {get;set;}
 public bool CameraForwardManual {get;set;}
 public MotionCheckOptions Verification {get;set;}=new();
 public const long MaxProjectBytes=96L*1024*1024;
 public static JsonSerializerOptions Json {get;}=new(){WriteIndented=true,PropertyNameCaseInsensitive=true};
 internal static JsonSerializerOptions CompactJson {get;}=new(){WriteIndented=false,PropertyNameCaseInsensitive=true};
 public void Save(string path) {
  FacialPresets.FacialTimeline.Validate(FacialTracks);
  ProjectRules.Validate(this);
  string destination=System.IO.Path.GetFullPath(path);
  if(new[]{Dance.Path,Camera.Path,Audio.Path,Skeleton}.Where(x=>!string.IsNullOrEmpty(x)&&!Rig.IsBuiltin(x)).Any(x=>string.Equals(System.IO.Path.GetFullPath(x),destination,StringComparison.OrdinalIgnoreCase)))throw new IOException(UiText.T("t0248"));
  var copy=(SongProject)MemberwiseClone();copy.Dance=CopyTrack(Dance);copy.Camera=CopyTrack(Camera);copy.Audio=CopyTrack(Audio);copy.SourceFingerprints=new(SourceFingerprints);copy.SchemaVersion=5;foreach(var source in ProjectRelink.Paths(this))if(source.Value.Length>0&&!Rig.IsBuiltin(source.Value)&&File.Exists(source.Value))copy.SourceFingerprints[source.Key]=ProjectRelink.Fingerprint(source.Value);
  string folder=System.IO.Path.GetDirectoryName(System.IO.Path.GetFullPath(path))!;
  foreach(var t in new[]{copy.Dance,copy.Camera,copy.Audio})
   if(t.Path.Length>0)t.Path=System.IO.Path.GetRelativePath(folder,t.Path);
  copy.Skeleton=Rig.IsBuiltin(copy.Skeleton)?Rig.BuiltinId:copy.Skeleton;if(!Rig.IsBuiltin(copy.Skeleton))copy.Skeleton=System.IO.Path.GetRelativePath(folder,copy.Skeleton);
  var temp=path+".tmp-"+Guid.NewGuid().ToString("N");try{using(var output=File.Create(temp)){JsonSerializer.Serialize(output,copy,CompactJson);if(output.Length>MaxProjectBytes)throw new InvalidDataException("프로젝트가 너무 큽니다.");}File.Move(temp,path,true);}finally{FileCleanup.DeleteFile(temp);}
 }
 static TrackEdit CopyTrack(TrackEdit track)=>new(){Path=track.Path,HkxBindingIndex=track.HkxBindingIndex,IdentityRigProof=track.IdentityRigProof,In=track.In,Out=track.Out,Start=track.Start,HoldEnd=track.HoldEnd,Speed=track.Speed};
 // Source assets are immutable in Dance Studio; only copy editable placements and settings.
 internal SongProject SnapshotForSave(){var copy=(SongProject)MemberwiseClone();copy.Dance=CopyTrack(Dance);copy.Camera=CopyTrack(Camera);copy.Audio=CopyTrack(Audio);copy.SourceFingerprints=new(SourceFingerprints);copy.PackageIds=new(PackageIds);copy.FacialTracks=FacialTracks.Select(FacialEdits.TimingSnapshot).ToList();copy.DanceOutputFps=new(){Mode=DanceOutputFps.Mode,Value=DanceOutputFps.Value};copy.CameraSampleFps=new(){Mode=CameraSampleFps.Mode,Value=CameraSampleFps.Value};copy.Verification=new(){PositionWarning=Verification.PositionWarning,RotationWarningDegrees=Verification.RotationWarningDegrees,ScaleWarning=Verification.ScaleWarning,FloatWarning=Verification.FloatWarning,Subdivisions=Verification.Subdivisions};return copy;}
 static JsonDocument ReadProjectJson(FileStream file){Span<byte> bom=stackalloc byte[4];int length=file.Read(bom);file.Position=0;
  if(length>=3&&bom[0]==0xef&&bom[1]==0xbb&&bom[2]==0xbf){file.Position=3;return JsonDocument.Parse(file);}
  if(length>=2&&((bom[0]==0xff&&bom[1]==0xfe)||(bom[0]==0xfe&&bom[1]==0xff)||(length==4&&bom[0]==0&&bom[1]==0&&bom[2]==0xfe&&bom[3]==0xff))){using var reader=new StreamReader(file);var text=reader.ReadToEnd();if(System.Text.Encoding.UTF8.GetByteCount(text)>MaxProjectBytes)throw new InvalidDataException(UiText.T("t0249"));return JsonDocument.Parse(text);}
  return JsonDocument.Parse(file);
 }
 public static SongProject Load(string path) {
  // Validate and read via the same handle to avoid an unchecked second open.
  using var file=new FileStream(path,FileMode.Open,FileAccess.Read,FileShare.Read);
  if(file.Length>MaxProjectBytes)throw new InvalidDataException(UiText.T("t0249"));
  using var raw=ReadProjectJson(file);
  var p=raw.RootElement.Deserialize<SongProject>(Json)??throw new InvalidDataException(UiText.T("t0250"));
  if(p.SchemaVersion!=5)throw new InvalidDataException(UiText.T("t0251"));
  FacialPresets.JsonShape.ProjectFacials(raw.RootElement);bool Has(string n)=>raw.RootElement.EnumerateObject().Any(x=>x.Name.Equals(n,StringComparison.OrdinalIgnoreCase));if(!Has("CameraBoneManual"))p.CameraBoneManual=p.CameraBone>=0;if(!Has("CameraForwardManual"))p.CameraForwardManual=Has("CameraForward");
  if(p.SchemaVersion<4)p.FovMode="Manual";
  if(p.FovMode=="Auto")throw new InvalidDataException(UiText.T("t0252"));
  FacialPresets.FacialTimeline.Validate(p.FacialTracks);
  ProjectRules.Validate(p);
  string folder=System.IO.Path.GetDirectoryName(System.IO.Path.GetFullPath(path))!;
  foreach(var t in new[]{p.Dance,p.Camera,p.Audio})
   if(t.Path.Length>0)t.Path=System.IO.Path.GetFullPath(t.Path,folder);
  if(!Rig.IsBuiltin(p.Skeleton)){var requested=System.IO.Path.GetFullPath(p.Skeleton,folder);p.Skeleton=requested;}else p.Skeleton=Rig.BuiltinId;
  return p;
 }
 public static void AtomicWrite(string path,string content) {
  var temp=path+".tmp-"+Guid.NewGuid().ToString("N");
  try{File.WriteAllText(temp,content);File.Move(temp,path,true);}finally{FileCleanup.DeleteFile(temp);}
 }
}
