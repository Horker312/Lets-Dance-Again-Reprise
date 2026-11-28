using System.IO;
using System.Numerics;
using System.Runtime.InteropServices;
using System.Windows;
using System.Windows.Media.Imaging;
using System.Windows.Threading;
using FaceAssets;
using FacialPresets;
using FacialStudio.OpenGl;

namespace DanceStudio;

public sealed partial class MainWindow
{
    internal async Task CapturePreviewSmoke(string output,string[] options)
    {
        var projectBefore=System.Text.Json.JsonSerializer.Serialize(Project,SongProject.Json);
        bool raceMode=options.Length>=3&&options[0]=="face-race";
        bool faceMode=options.Length>=3&&(options[0]=="face"||raceMode);
        if(faceMode)
        {
            FaceAssociations.StorePath=Path.GetFullPath(output+".associations.json");
            var result=await ImportPreviewFace(options[1],options[2],
                selectedExport:!raceMode&&options.Length>=4?Path.GetFullPath(options[3]):null,promptForRace:false);
            if(!result||faceScene?.Parts.Count==0||stage.Frame.Faces.Count==0)
                throw new InvalidOperationException("The RaceMenu face did not reach the Dance Studio render scene.");
            string? faceNif=faceScene!.ExportedNifPath;
            if((raceMode||options.Length==3)&&(faceNif!=null||faceScene.GeometryEquivalentExportPath!=null||faceScene.Parts.Any(part=>part.ExportedGeometry)))
                throw new InvalidOperationException("Ordinary Dance Studio preset import must not consume an Export Head.");
            int parts=faceScene.Parts.Count;
            if(options.Length>=5)
            {
                var head=faceScene.Parts.Single(part=>part.HeadPartType==1);
                faceTools.ConnectTri(head,options[4]);
                if(faceScene.ManualTriCount==0||faceScene.Parts.Count!=parts||faceScene.ExportedNifPath!=faceNif)
                    throw new InvalidOperationException("Custom TRI replaced the existing face.");
            }
            if(raceMode)await TestPreviewRace(output,options);
            var previousFace=faceScene;
            var pending=ImportPreviewFace(options[1],options[2],promptForRace:false);
            faceImport?.Cancel();
            if(await pending||!ReferenceEquals(previousFace,faceScene))
                throw new InvalidOperationException("Cancelling a face import replaced the active face.");
            TestFacialTimeline(output);
        }
        if(projectBefore!=System.Text.Json.JsonSerializer.Serialize(Project,SongProject.Json))
            throw new InvalidOperationException("Face import changed the authored project.");

        await Dispatcher.Yield(DispatcherPriority.ApplicationIdle);
        if(!stage.CanCapture||stage.RenderSurface.Driver==null)
            throw new InvalidOperationException("No OpenGL stage frame.");
        stage.RenderSurface.CapturePng(output+".stage.png");
        if(faceMode)File.WriteAllText(output+".face.txt",BuildPreviewFaceDiagnostics());
        byte[] frame=File.ReadAllBytes(output+".stage.png");
        if(camera.CanCapture)
        {
            if(camera.RenderSurface.Driver==null)throw new InvalidOperationException("No OpenGL camera frame.");
            camera.RenderSurface.CapturePng(output+".camera.png");
            if(File.ReadAllBytes(output+".camera.png").SequenceEqual(frame))
                throw new InvalidOperationException("The independent camera used the stage frame.");
        }

        var poseStats=stage.RenderSurface.Statistics;
        long guides=stage.RenderSurface.GuideAllocations;
        var lensBefore=stage.ViewCamera(1.5f);
        nint handle=stage.RenderSurface.Handle;
        SendMessageW(handle,0x0201,1,80|(90<<16));
        SendMessageW(handle,0x0200,1,125|(107<<16));
        SendMessageW(handle,0x0202,0,125|(107<<16));
        SendMessageW(handle,0x020A,120<<16,0);
        if(stage.ViewCamera(1.5f).View==lensBefore.View)
            throw new InvalidOperationException("Native stage navigation did not change the view.");
        for(int point=0;point<24;point++)
        {
            Seek(Project.ExportIn+(Project.ExportOut-Project.ExportIn)*point/24);
            await Dispatcher.Yield(DispatcherPriority.Render);
        }
        stage.RenderSurface.CapturePng(output+".scrub.png");
        if(stage.RenderSurface.Statistics.Allocations!=poseStats.Allocations||stage.RenderSurface.GuideAllocations!=guides)
            throw new InvalidOperationException("Scrubbing recreated preview GPU buffers.");
        if(File.ReadAllBytes(output+".scrub.png").SequenceEqual(frame))
            throw new InvalidOperationException("The stage framebuffer did not change while navigating/scrubbing.");

        if(camera.CanCapture)
        {
            var cameraBefore=camera.ViewCamera(1.5f);
            nint cameraHandle=camera.RenderSurface.Handle;
            SendMessageW(cameraHandle,0x0201,1,60|(70<<16));
            SendMessageW(cameraHandle,0x0200,1,160|(170<<16));
            SendMessageW(cameraHandle,0x0202,0,160|(170<<16));
            SendMessageW(cameraHandle,0x020A,120<<16,0);
            if(camera.ViewCamera(1.5f)!=cameraBefore)
                throw new InvalidOperationException("Free orbit input changed the animated camera.");
        }
        var restoredWidth=Width;
        Width=Math.Max(MinWidth,Width-90);
        UpdateLayout();
        WindowState=WindowState.Minimized;
        await Dispatcher.Yield(DispatcherPriority.ApplicationIdle);
        WindowState=WindowState.Normal;
        Width=restoredWidth;
        UpdateLayout();
        await Dispatcher.Yield(DispatcherPriority.ApplicationIdle);
        stage.RenderSurface.CapturePng(output+".restored.png");
        if(camera.CanCapture)camera.RenderSurface.CapturePng(output+".camera-restored.png");

        TestMultiBoneFace();
        File.WriteAllText(output+".scene.json",System.Text.Json.JsonSerializer.Serialize(new
        {
            rig=Rig?.Names.Length,tracks=Dance?.Tracks,stage=stage.RenderStatistics,camera=camera.RenderStatistics,
            framesScrubbed=24,multiBoneFace=true
        },SongProject.Json));
    }

    void TestFacialTimeline(string output)
    {
        var scene=faceScene!;
        var head=scene.Parts.Single(part=>part.HeadPartType==1);
        if(!head.HasMorph("Aah"))throw new InvalidOperationException("Expression TRI is missing.");
        var tracks=Project.FacialTracks;
        var oldTime=cursor;
        var surface=stage.RenderSurface;
        var previousCamera=surface.ViewCamera;
        var previousFrame=surface.ViewFrame;
        var preset=new Preset();
        preset.Channels["mouth"].Morphs.Add(new Morph{Backend="MFG",Id="phoneme:0",Name="Aah",Strength=100});
        try
        {
            Project.FacialTracks=[];
            Seek(Project.ExportIn+.25);
            var start=head.Positions.ToArray();
            var geometry=stage.Frame.Faces[head];
            var points=geometry.Positions.Select(point=>Vector3.Transform(point,geometry.Model)).ToArray();
            var center=(points.Aggregate(Vector3.Min)+points.Aggregate(Vector3.Max))*.5f;
            var radius=points.Max(point=>Vector3.Distance(center,point));
            var basis=geometry.NormalMapModel??geometry.Model;
            // The native face looks along +Y. Freeze the camera from the neutral
            // model so camera movement cannot satisfy the expression assertion.
            var forward=Vector3.Normalize(Vector3.TransformNormal(Vector3.UnitY,basis));
            var up=Vector3.Normalize(Vector3.TransformNormal(Vector3.UnitZ,basis));
            surface.ViewCamera=aspect=>
            {
                float distance=radius*4/Math.Min(1,aspect);
                return new(Matrix4x4.CreateLookAt(RenderCamera.Display(center+forward*distance),
                    RenderCamera.Display(center),RenderCamera.Display(up)),
                    RenderCamera.Perspective(32,aspect,.1f,20000,true),Vector3.Zero);
            };
            surface.ViewFrame=()=>stage.Frame with { Guides=[] };
            surface.CapturePng(output+".neutral.png");
            var uploads=surface.Statistics.Uploads;
            Project.FacialTracks=[new FacialSegment{Start=Project.ExportIn,End=Project.ExportIn+1,Channel="mouth",Preset=preset}];
            Seek(Project.ExportIn+.25);
            if(head.Positions.SequenceEqual(start))throw new InvalidOperationException("Dance timeline expression did not reach the face.");
            surface.CapturePng(output+".expression.png");
            if(surface.Statistics.Uploads<=uploads)throw new InvalidOperationException("The facial pose did not upload changed vertex data.");
            if(File.ReadAllBytes(output+".expression.png").SequenceEqual(File.ReadAllBytes(output+".neutral.png")))
                throw new InvalidOperationException("Expression changed CPU geometry without changing the OpenGL frame.");
            surface.ViewCamera=previousCamera;
            surface.ViewFrame=previousFrame;
            faceZoom.IsChecked=true;
            UpdatePreview();
            if(stage.FieldOfView!=36)throw new InvalidOperationException("The left preview did not focus on the face.");
            stage.RenderSurface.CapturePng(output+".face-focus.png");
        }
        finally
        {
            surface.ViewCamera=previousCamera;
            surface.ViewFrame=previousFrame;
            faceZoom.IsChecked=false;
            Project.FacialTracks=tracks;
            Seek(oldTime);
        }
    }

    // Opt-in Windows smoke: --smoke <project> <output.png> face-race <jslot> <Data> [race-id] [manual-tri]
    async Task TestPreviewRace(string output,string[] options)
    {
        var initial=faceTools.Scene??throw new InvalidOperationException("Missing initial face.");
        var race=options.Length>=4?initial.PlayerRaces.Single(r=>r.Id.Equals(options[3],StringComparison.OrdinalIgnoreCase))
            :initial.PlayerRaces.FirstOrDefault(r=>r.Id.Equals(initial.EvaluatedRaceId,StringComparison.OrdinalIgnoreCase))
             ??initial.PlayerRaces.FirstOrDefault(r=>r.Compatible)
             ??throw new InvalidOperationException("A compatible playable race fixture is required.");
        if(faceRacePicker.Visibility!=System.Windows.Visibility.Visible||!faceRacePicker.IsEnabled)
            throw new InvalidOperationException("Race picker is unavailable for a loaded preset.");
        var initialManual=initial.ManualTriCount;
        if(!await ImportPreviewFace(options[1],options[2],reconnect:true,selectedRace:race.Id)||
           faceScene?.SelectedRaceId!=race.Id||faceScene.EvaluatedRaceId!=race.Id||ReferenceEquals(initial,faceScene)||stage.Frame.Faces.Count==0)
            throw new InvalidOperationException("Explicit race did not re-evaluate the stage face.");
        if(initialManual>0&&race.Compatible&&faceScene.ManualTriCount!=initialManual)
            throw new InvalidOperationException("Compatible manual TRI connection was not retained.");
        if(!faceRaceStatus.Text.Contains(race.EditorId,StringComparison.Ordinal))
            throw new InvalidOperationException("Race status did not refresh.");
        var profile=output+".race.facepreview.json";
        faceTools.SaveProfile(profile);
        var settings=System.Text.Json.JsonSerializer.Deserialize<FaceAssetPanel.Settings>(File.ReadAllText(profile));
        if(settings?.RaceMenuSelectedRace!=race.Id)throw new InvalidOperationException("Explicit race was not saved.");
        faceTools.LoadProfile(profile);
        if(faceScene?.SelectedRaceId!=race.Id||faceScene.EvaluatedRaceId!=race.Id||stage.Frame.Faces.Count==0)
            throw new InvalidOperationException("Explicit race was not restored from the shared profile.");
        var beforeCancel=faceScene;
        var pending=ImportPreviewFace(options[1],options[2],reconnect:true,selectedRace:"");
        faceImport?.Cancel();
        if(await pending||!ReferenceEquals(beforeCancel,faceScene)||!faceRacePicker.IsEnabled)
            throw new InvalidOperationException("Cancelled race change did not retain the previous face and picker state.");
        if(!await ImportPreviewFace(options[1],options[2],reconnect:true,selectedRace:"")||
           faceScene==null||faceScene.SelectedRaceId!=null||stage.Frame.Faces.Count==0)
            throw new InvalidOperationException("Automatic race detection was not restored.");
    }

    static void TestMultiBoneFace()
    {
        var rig=new Rig
        {
            Names=["NPC Head [Head]","Eye"],
            Parents=[-1,0],
            Reference=[new(Vector3.Zero,Quaternion.Identity,Vector3.One),new(Vector3.UnitX,Quaternion.Identity,Vector3.One)],
            SkeletonOnly=true
        };
        var face=new FaceScene{HasHeadBind=true};
        var vertices=new[]{Vector3.Zero,Vector3.UnitY,Vector3.UnitZ};
        var part=new FacePart
        {
            Reference=vertices,Positions=vertices,Indices=[0,1,2],
            SkinBindings=[new("NPC Head [Head]",Matrix4x4.Identity,[(0,.25f),(1,1)]),
                new("Eye",Matrix4x4.Identity,[(0,.75f),(2,1)])]
        };
        face.Parts.Add(part);
        var scene=new DanceRenderScene();
        scene.SetRig(rig);
        scene.SetFace(face);
        var world=rig.World(rig.Reference);
        scene.Update(world,false);
        var pose=scene.Frame(true).Faces[part];
        if(pose.Positions[0]!=new Vector3(.75f,0,0) || pose.Positions[2]!=new Vector3(1,0,1))
            throw new InvalidOperationException("Multi-bone weighted world positions differ from the reference.");
        world=rig.World([rig.Reference[0],rig.Reference[1] with{T=new(3,0,0)}]);
        scene.Update(world,false);
        var moved=scene.Frame(true).Faces[part];
        if(moved.Positions[0]!=new Vector3(2.25f,0,0)||!ReferenceEquals(moved.Positions,pose.Positions)||moved.Revision<=pose.Revision)
            throw new InvalidOperationException("Multi-bone update did not reuse its vertex buffer.");
        var missing=new FacePart{Name="MissingBoneFixture",Reference=vertices,Positions=vertices,Indices=[0,1,2],
            SkinBindings=[new("Missing",Matrix4x4.Identity,[(0,1),(1,1),(2,1)])]};
        var singular=new FacePart{Name="SingularBindFixture",Reference=vertices,Positions=vertices,Indices=[0,1,2],
            SkinBindings=[new("NPC Head [Head]",Matrix4x4.CreateScale(0),[(0,1),(1,1),(2,1)])]};
        face.Parts.AddRange([missing,singular]);
        scene.SetFace(face);
        var isolated=scene.Frame(true).Faces;
        if(!isolated.ContainsKey(part)||isolated.ContainsKey(missing)||isolated.ContainsKey(singular)||
           !scene.FaceIssue.Contains(missing.Name)||!scene.FaceIssue.Contains(singular.Name))
            throw new InvalidOperationException("Invalid bone/bind must isolate only the affected shapes and retain diagnostics.");
    }

    [DllImport("user32")]
    static extern nint SendMessageW(nint window,uint message,nint wParam,nint lParam);
}
