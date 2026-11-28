using System.IO;
using FacialPresets;
using System.Security.Cryptography;
using System.Text.Json;
namespace DanceStudio;

// No user/game resources are required. DanceStudio.exe --stability-test <scratch-folder>
public static class StabilityTests {
 public static void Run(string output) {
  Directory.CreateDirectory(output);
  string root=Path.Combine(Path.GetFullPath(output),"stability-"+Guid.NewGuid().ToString("N"));
  Directory.CreateDirectory(root);
  int checks=0;
  void Check(bool valid,string description){checks++;if(!valid)throw new Exception("Stability test failed: "+description);}
  void Reject(Action operation,string description){bool rejected=false;try{operation();}catch(Exception ex)when(ex is IOException or UnauthorizedAccessException or JsonException or ArgumentException){rejected=true;}Check(rejected,description);}
  try {
   FacialSegment Row(double a,double b,string channel="mouth")=>new(){Channel=channel,Start=a,End=b};
   var fixedRow=Row(10,12);var moving=Row(2,4);var rows=new List<FacialSegment>{fixedRow,moving};var originalMove=FacialEdits.MoveSnapshot(moving);
   Check(FacialEdits.Move(rows,new[]{originalMove},7.75)&&moving.End==fixedRow.Start,"Collision snaps to nearer left edge, exact contact");
   Check(FacialEdits.Move(rows,new[]{originalMove},9.75)&&moving.Start==fixedRow.End,"Collision snaps to nearer right edge, exact contact");
   Check(FacialEdits.Move(rows,new[]{originalMove},9.75)&&moving.Start==fixedRow.End,"Snap does not depend on previous mouse position");
   Check(FacialEdits.Move(rows,new[]{originalMove},8)&&moving.End==fixedRow.Start,"Tie chooses earlier legal position");
   FacialTimeline.Validate(rows);Check(fixedRow.Start==10&&fixedRow.End==12,"Stationary segment unchanged");
   var plan=FacialEdits.PrepareMove(rows,new[]{originalMove});
   Check(FacialEdits.Move(rows,new[]{originalMove},7.75,null,plan)&&moving.End==fixedRow.Start,"Cached plan moves left to exact edge");
   Check(FacialEdits.Move(rows,new[]{originalMove},9.75,null,plan)&&moving.Start==fixedRow.End,"Cached plan moves right to exact edge");
   var history=new FacialEditHistory();var source=new FacialClip{Duration=3};var historyRow=Row(0,2);historyRow.Clip=source;historyRow.StrengthCurve=[new StrengthPoint{Time=0,Value=1}];var historyRows=new List<FacialSegment>{historyRow};
   history.Begin(historyRows);historyRow.Start=1;historyRow.End=3;historyRow.StrengthCurve[0].Value=.5;Check(history.Commit(historyRows),"Timing/curve edit recorded");
   var undone=history.Undo(historyRows)!;Check(undone[0].Start==0&&undone[0].StrengthCurve![0].Value==1&&ReferenceEquals(undone[0].Clip,source),"Undo restores timing and independent curve without duplicating source");
   var redone=history.Redo(undone)!;Check(redone[0].Start==1&&redone[0].StrengthCurve![0].Value==.5,"Redo restores edits");history.Begin(redone);redone.Clear();history.Commit(redone);Check(history.Undo(redone)!.Count==1,"Undo restores deleted clip");
   var lib=new FacialLibrary(Path.Combine(root,"canonical-library"));Directory.CreateDirectory(lib.Root);var libClip=new FacialClip{Duration=2};string external=Path.Combine(root,"canonical.facialclip.json");FacialClipFile.Save(external,libClip);
   using(var rawClip=JsonDocument.Parse(File.ReadAllBytes(external)))File.WriteAllText(Path.Combine(lib.Root,"legacy.facialclip.json"),JsonSerializer.Serialize(rawClip.RootElement,new JsonSerializerOptions{WriteIndented=true}));
   Check(lib.Import(external,true).Path==Path.Combine(lib.Root,"legacy.facialclip.json")&&lib.Read().Count==1,"Legacy pretty JSON and compact clip deduplicate");
   libClip.Id=Guid.NewGuid();FacialClipFile.Save(external,libClip);Check(lib.Import(external,true).Path!=Path.Combine(lib.Root,"legacy.facialclip.json")&&lib.Read().Count==2,"Different authored identity remains separate");

   var chain=new List<FacialSegment>{Row(4,8),Row(8,12)};var add=new List<FacialSegment>{Row(0,2)};
   Check(FacialEdits.PreviewPlacement(chain,new[]{"mouth"},2,9,out double ghost)&&ghost==12,"Preview skips entire conflicting chain");
   Check(FacialEdits.FitPlacement(chain,add,9)&&add[0].Start==ghost,"Drop uses the same snapped position as preview");
   FacialTimeline.Validate(chain.Concat(add).ToList());
   var decimalGap=new List<FacialSegment>{Row(0,.1),Row(.3,.6)};var decimalFit=new List<FacialSegment>{Row(0,.2)};
   Check(FacialEdits.FitPlacement(decimalGap,decimalFit,.09)&&decimalFit[0].Start==.1&&decimalFit[0].End==.3,"Decimal exact-fit gap retains both contacts");
   FacialTimeline.Validate(decimalGap.Concat(decimalFit).ToList());
   var group=new List<FacialSegment>{Row(0,1,"mouth"),Row(0,1,"eyes")};var blockers=new List<FacialSegment>{Row(3,5,"mouth"),Row(5,7,"eyes")};
   Check(FacialEdits.FitPlacement(blockers,group,4.9)&&group.All(c=>c.Start==7&&c.End==8),"Multiple channels retain shared translation and avoid all collisions");
   FacialTimeline.Validate(blockers.Concat(group).ToList());
   var noFit=new List<FacialSegment>{Row(0,ProjectRules.MaxProjectTime)};var fresh=new List<FacialSegment>{Row(0,1)};
   Check(!FacialEdits.FitPlacement(noFit,fresh,1)&&fresh[0].Start==0&&fresh[0].End==1,"No free space leaves new placement unchanged");
   var offGrid=Row(10.01,12);var beforeGrid=Row(0,2);var gridRows=new List<FacialSegment>{offGrid,beforeGrid};
   Check(FacialEdits.Move(gridRows,new[]{FacialEdits.MoveSnapshot(beforeGrid)},8,8.015)&&beforeGrid.End==offGrid.Start,"Pointer collision snaps to exact off-grid edge");
   FacialTimeline.Validate(gridRows);
   var trimTarget=Row(2,4);var trimRows=new List<FacialSegment>{Row(0,1),trimTarget,Row(5,6)};
   var trimLeft=FacialEdits.Resize(trimTarget,-1,-5,trimRows);var trimRight=FacialEdits.Resize(trimTarget,1,5,trimRows);
   Check(trimLeft.Start==1&&trimLeft.End==4&&trimRight.Start==2&&trimRight.End==5,"Trim edges clamp to neighbours without shifting opposite edge");
   string project=Path.Combine(root,"project.danceproj");var original=new SongProject();
   original.Save(project);var loaded=SongProject.Load(project);
   Check(loaded.Id==original.Id&&loaded.Title==original.Title,"Project round trip");
   Check(!File.ReadAllText(project).Contains('\n'),"Project saves compact JSON");
   string bomProject=Path.Combine(root,"bom.danceproj");File.WriteAllText(bomProject,File.ReadAllText(project),new System.Text.UTF8Encoding(true));Check(SongProject.Load(bomProject).Id==original.Id,"Legacy UTF-8 BOM project loads");

   byte[] before=File.ReadAllBytes(project);
   loaded.ExportOut=double.NaN;
   Reject(()=>loaded.Save(project),"Nonfinite project values rejected");
   Check(before.SequenceEqual(File.ReadAllBytes(project)),"Invalid save leaves original bytes intact");
   loaded.ExportOut=12;loaded.Title="Recovery test";loaded.Save(project);
   Check(SongProject.Load(project).Title=="Recovery test","Existing project safely replaced");
   string invalid=Path.Combine(root,"invalid.danceproj");File.WriteAllText(invalid,"{");
   Reject(()=>SongProject.Load(invalid),"Malformed JSON rejected");
   string oversized=Path.Combine(root,"oversized.danceproj");
   using(var f=new FileStream(oversized,FileMode.CreateNew,FileAccess.Write,FileShare.None))f.SetLength(SongProject.MaxProjectBytes+1);
   Reject(()=>SongProject.Load(oversized),"Oversized project rejected before parsing");
   string folder=Path.Combine(root,"package");Directory.CreateDirectory(folder);
   string music=Path.Combine(folder,"music.wav"),camera=Path.Combine(folder,"camera.samples.json");
   File.WriteAllBytes(music,[1,2,3]);File.WriteAllText(camera,"{}");
   string Hash(string file)=>Convert.ToHexStringLower(SHA256.HashData(File.ReadAllBytes(file)));
   var hashes=new Dictionary<string,string>{{"music.wav",Hash(music)},{"camera.samples.json",Hash(camera)}};
   object Manifest(Dictionary<string,string> values)=>new {schemaVersion=4,id=Guid.NewGuid().ToString("N"),projectId=original.Id,exportId=Guid.NewGuid().ToString("N"),packageKind="camera",duration=1.0,token=0,oarSubmod="",music="music.wav",cameraSamples="camera.samples.json",hashes=values};
   string manifest=Path.Combine(folder,"song.json");
   File.WriteAllText(manifest,JsonSerializer.Serialize(Manifest(hashes),SongProject.Json));
   PackageUpdates.Validate(folder);Check(true,"Valid camera-only package accepted");
   var traversal=new Dictionary<string,string>(hashes){{"../escape.wav","00"}};
   File.WriteAllText(manifest,JsonSerializer.Serialize(Manifest(traversal),SongProject.Json));
   Reject(()=>PackageUpdates.Validate(folder),"Package hash traversal rejected");
   File.WriteAllText(manifest,JsonSerializer.Serialize(Manifest(hashes),SongProject.Json));
   File.AppendAllText(music,"corruption");
   Reject(()=>PackageUpdates.Validate(folder),"Package hash corruption rejected");
   Reject(()=>PackageUpdates.SafeTree(Path.Combine(root,"..","outside"),root),"Output directory traversal rejected");
   PackageUpdates.SafeTree(folder,root);Check(true,"Contained output directory accepted");
  } finally {FileCleanup.DeleteDirectory(root);}
  File.WriteAllText(Path.Combine(output,"stability-validation.json"),JsonSerializer.Serialize(new {passed=true,checks,gameTested=false,uiTested=false},SongProject.Json));
 }
}
