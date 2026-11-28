using System.IO;
using System.Windows;
using System.Windows.Threading;
using FaceAssets;
using FacialStudio;

internal static partial class Program
{
    static async Task CheckErinComplexion(string root,string output)
    {
        Directory.CreateDirectory(output);
        string slot=Path.Combine(root,"[Kumaly].jslot");
        string nif=Path.ChangeExtension(slot,".nif");
        string data=Path.Combine(root,"Data");
        string companion=Path.Combine(data,"SKSE","Plugins","ErinRace","Preset","[Kumaly].ini");
        var context=new ImportContext{AcceptDeclaredTopology=true,AllowUnprovenGeneratedIds=false};
        RaceMenuImport.Result Load()=>RaceMenuImport.Load(slot,data,true,nif,context);
        var after=Load();
        // Ordinary import must reconstruct directly from the preset and active data.
        var presetOnly=AutomaticFaceImport.Prepare(slot,data,context);
        string expectedEyePath=Path.Combine(data,"textures","actors","Erin","New3DEyeColors","Kumaly.dds");
        var directEye=presetOnly.Result.Scene.Parts.Single(p=>p.HeadPartType==2&&p.Name=="EyeBalls");
        if(presetOnly.Result.Scene.ExportedNifPath!=null||directEye.ExportedGeometry||
           ImportFiles.Digest(directEye.TexturePath)!=ImportFiles.Digest(expectedEyePath))
            throw new InvalidOperationException("The preset-only import did not bind the authored eye.");
        Console.WriteLine("PASS real jslot + active companion resolves the original eye without Export Head");
        var looseHead=presetOnly.Result.Scene.Parts.Single(p=>p.HeadPartType==1&&p.Lighting.Type==4);
        var bakedHead=after.Scene.Parts.Single(p=>p.HeadPartType==1&&p.Lighting.Type==4);
        if(!System.Numerics.Matrix4x4.Invert(looseHead.PreviewTransform,out var looseInverse) ||
           !System.Numerics.Matrix4x4.Invert(bakedHead.PreviewTransform,out var bakedInverse) ||
           Math.Abs(looseHead.PreviewTransform.GetDeterminant()/bakedHead.PreviewTransform.GetDeterminant()-3.375f)>.01f)
            throw new InvalidOperationException("The actual saved whole-head 1.5× scale did not reach the multi-bone face.");
        foreach (string label in new[]{"Brows","EyeBalls","Eyelash_Kumaly"})
        {
            var loose=presetOnly.Result.Scene.Parts.Single(x=>x.Name==label);
            var baked=after.Scene.Parts.Single(x=>x.Name==label);
            System.Numerics.Vector3 Centroid(FacePart part,System.Numerics.Matrix4x4 inverse)=>
                part.Reference.Select(v=>System.Numerics.Vector3.Transform(v,part.PreviewTransform*inverse))
                    .Aggregate(System.Numerics.Vector3.Zero,(a,v)=>a+v)/part.Reference.Length;
            if(System.Numerics.Vector3.Distance(Centroid(loose,looseInverse),Centroid(baked,bakedInverse))>.02f ||
               Math.Abs(loose.PreviewTransform.GetDeterminant()/looseHead.PreviewTransform.GetDeterminant()-
                        baked.PreviewTransform.GetDeterminant()/bakedHead.PreviewTransform.GetDeterminant())>.01f)
                throw new InvalidOperationException("Loose Eye/Brow/Lash bind differs from verified Export Head: "+label);
        }
        Console.WriteLine("PASS real saved 1.5× head scale applies once to the assembly; relative eye/brow/lash placement matches Export Head");
        RaceMenuImport.Result before;
        string inactive=companion+".disabled";
        File.Move(companion,inactive);
        try{before=Load();}
        finally{File.Move(inactive,companion);}
        FacePart Head(RaceMenuImport.Result result)=>result.Scene.Parts.Single(p=>p.HeadPartType==1&&p.Lighting.Type==4);
        var head=Head(after);
        var eye=after.Scene.Parts.Single(part=>part.HeadPartType==2&&part.Name=="EyeBalls");
        var expectedEye=Path.Combine(data,"textures","actors","Erin","New3DEyeColors","Kumaly.dds");
        if(!File.Exists(eye.TexturePath)||ImportFiles.Digest(eye.TexturePath)!=ImportFiles.Digest(expectedEye)||
            !after.Messages.Any(note=>note.StartsWith("Erin preset eye DDS:"))||!eye.ExportedGeometry)
            throw new InvalidOperationException("The actual prepared eye DDS is not bound to the verified Export Head geometry.");
        Console.WriteLine("PASS exact installed Kumaly eye DDS bound to paired Export Head geometry");
        bool Ends(string? path,string name)=>path!=null&&Path.GetFileName(path).Equals(name,StringComparison.OrdinalIgnoreCase);
        if(!Ends(Head(before).TexturePath,"face1.dds")||!Ends(head.TexturePath,"face2.dds")||
           !Ends(head.AuxiliaryTextures.ElementAtOrDefault(1),"face2_msn.dds")||
           !Ends(head.AuxiliaryTextures.ElementAtOrDefault(7),"face2_s.dds")||
           !Head(before).Reference.SequenceEqual(head.Reference))
            throw new InvalidOperationException("Declared complexion trio or stable baked geometry failed. "+string.Join("\n",after.Messages.Where(m=>m.Contains("complexion"))));
        var materials=ImportOverview.Describe(after.Scene,after.Messages).Single(i=>i.Label=="텍스처");
        if(materials.State!="부분 적용"||!materials.Detail.Contains("Export FaceTint"))
            throw new InvalidOperationException("Unresolved authored FaceTint must be reported as partial even with a diffuse texture.");
        Console.WriteLine("PASS reports partial material when the declared Export FaceTint file is missing");
        Console.WriteLine("PASS installed Kumaly fixture loads face2 DDS, normal and specular; baked vertices stay identical");
        var preview=new FacePreview();
        var window=new Window{Width=680,Height=720,Content=preview,ShowActivated=false,ShowInTaskbar=false};
        window.Show();
        try
        {
            await Dispatcher.Yield(DispatcherPriority.ApplicationIdle);
            preview.Assets.AdoptImportedScene(before.Scene);preview.Update(null,null);
            var surface=preview.RenderSurface;
            await Dispatcher.Yield(DispatcherPriority.ApplicationIdle);
            var camera=(surface.Target,surface.Yaw,surface.Pitch,surface.Radius);
            string first=Path.Combine(output,"kumaly-face1.png"), second=Path.Combine(output,"kumaly-face2.png");
            surface.CapturePng(first);
            preview.Assets.AdoptImportedScene(after.Scene);preview.Update(null,null);
            (surface.Target,surface.Yaw,surface.Pitch,surface.Radius)=camera;
            surface.CapturePng(second);
            if(File.ReadAllBytes(first).SequenceEqual(File.ReadAllBytes(second)))throw new InvalidOperationException("Face material replacement did not affect the rendered frame.");
            Console.WriteLine("PASS same-camera GPU comparison uses the authored complexion");
            preview.Assets.AdoptImportedScene(presetOnly.Result.Scene);
            preview.Update(null,null);
            surface.CapturePng(Path.Combine(output,"kumaly-jslot-only.png"));
            preview.Assets.AdoptImportedScene(after.Scene);
            preview.Update(null,null);
            var lash=after.Scene.Parts.Single(p=>p.Name=="Eyelash_Kumaly");
            lash.Hidden=true;surface.CapturePng(Path.Combine(output,"kumaly-no-eyelash.png"));lash.Hidden=false;
        }
        finally{window.Close();}
    }

    static async Task CheckPresetRender(string slot,string data,string output,string? gameData)
    {
        Directory.CreateDirectory(output);
        L.SettingsPath=Path.Combine(output,"language.json");
        var context=new ImportContext{AcceptDeclaredTopology=true,AllowUnprovenGeneratedIds=false};
        if(gameData!=null)
        {
            // The staged Data tree carries the selected mod resources. Mount only
            // the actual referenced vanilla masks missing from this fixture.
            var vanilla=new GameResources(gameData,context);
            vanilla.Configure(["Skyrim.esm"]);
            using var doc=System.Text.Json.JsonDocument.Parse(File.ReadAllBytes(slot));
            var staging=new GameResources(data,context);
            foreach(var row in doc.RootElement.GetProperty("tintInfo").EnumerateArray())
            {
                if((row.GetProperty("color").GetUInt32()>>24)==0)continue;
                var name=row.GetProperty("texture").GetString()!;
                string destination=staging.PathFor("textures/"+name);
                if(File.Exists(destination)||vanilla.Texture(name) is not string source)continue;
                Directory.CreateDirectory(Path.GetDirectoryName(destination)!);
                File.Copy(source,destination);
            }
        }
        var prepared=AutomaticFaceImport.Prepare(slot,data,context);
        var result=prepared.Result;
        var scene=result.Scene;
        File.WriteAllLines(Path.Combine(output,"diagnostics.txt"),result.Messages);
        foreach(var p in scene.Parts.Where(p=>p.VisibleInPreview))
            Console.WriteLine($"{p.HeadPartType} {p.Name}: {p.Reference.Length} vertices / {p.TextureReference}");
        Console.WriteLine($"Default/custom TRI applications={result.MorphsApplied}; sculpt vertices={result.SculptVertices}");
        if(prepared.Result.Scene.ExportedNifPath!=null||scene.Parts.Any(p=>p.ExportedGeometry)||
            !scene.Parts.Any(p=>p.VisibleInPreview&&p.HeadPartType==1&&p.Diffuse!=null)||
            !scene.Parts.Any(p=>p.VisibleInPreview&&p.HeadPartType==2&&p.Diffuse!=null)||
            result.SculptVertices==0)
            throw new InvalidOperationException("Expected preset-only face, eyes and Sculpt.");
        if(gameData!=null&&(!scene.Parts.Any(p=>p.VisibleInPreview&&p.HeadPartType==6&&p.Diffuse!=null)||
            !scene.Parts.Any(p=>p.VisibleInPreview&&p.HeadPartType==3&&p.Diffuse!=null)||
            !scene.Parts.Any(p=>p.HeadPartType==1&&p.PresetFaceTint!=null)||
            !result.Messages.Any(m=>m.StartsWith("Tint masks applied in index order:"))))
            throw new InvalidOperationException("Expected Nord brow, hair and applied tint.");
        FaceScene? overlayScene=null;
        if(gameData!=null)
        {
            // Hold actual preset/resources constant and remove just the saved
            // iris slider. Only the eye should move when the saved value is used.
            var control=System.Text.Json.Nodes.JsonNode.Parse(File.ReadAllText(slot))!;
            var custom=control["morphs"]!["custom"]!.AsArray();
            var iris=custom.Single(row=>row!["name"]!.GetValue<string>()=="CME_EyeballSize");
            custom.Remove(iris);
            string controlSlot=Path.Combine(output,"nord-no-iris-sliding.jslot");
            File.WriteAllText(controlSlot,control.ToJsonString());
            var noIris=RaceMenuImport.Load(controlSlot,data,context:context).Scene;
            var eye=scene.Parts.Single(p=>p.HeadPartType==2);
            if(eye.Reference.SequenceEqual(noIris.Parts.Single(p=>p.HeadPartType==2).Reference) ||
               !scene.Parts.Single(p=>p.HeadPartType==1).Reference.SequenceEqual(
                 noIris.Parts.Single(p=>p.HeadPartType==1).Reference))
                throw new InvalidOperationException("Installed RaceMenu iris slider was not applied to its declared eye TRI.");
            Console.WriteLine("PASS installed RaceMenu.esp/BSA slider changes actual Nord eye geometry");

            var staged=new GameResources(data,context);
            string probe="textures/preset-overlay-smoke/mark.dds";
            string dds=staged.PathFor(probe);
            Directory.CreateDirectory(Path.GetDirectoryName(dds)!);
            File.WriteAllBytes(dds,WriteDds());
            string overlaySlot=Path.Combine(output,"nord-overlay-control.jslot");
            var overlay=System.Text.Json.Nodes.JsonNode.Parse(File.ReadAllText(slot))!;
            overlay["overrides"]=System.Text.Json.Nodes.JsonNode.Parse("""
                [{"node":"Face [Ovl0]","values":[{"key":8,"type":4,"index":-1,"data":0.8},
                {"key":9,"type":2,"index":0,"data":"preset-overlay-smoke/mark.dds"}]},
                {"node":"Face [Ovl1]","values":[{"key":9,"type":2,"index":0,"data":"preset-overlay-smoke/absent.dds"}]}]
                """);
            File.WriteAllText(overlaySlot,overlay.ToJsonString());
            var withOverlay=RaceMenuImport.Load(overlaySlot,data,context:context);
            overlayScene=withOverlay.Scene;
            if(overlayScene.Parts.Single(p=>p.HeadPartType==1).PresetOverlay==null ||
               overlayScene.Parts.Any(p=>p.HeadPartType!=1&&p.PresetOverlay!=null) ||
               !withOverlay.Messages.Any(m=>m.StartsWith("Preset face overlay unavailable: Face [Ovl1]")))
                throw new InvalidOperationException("A valid decal and a missing decal must be handled independently.");
        }
        var preview=new FacePreview();
        var window=new Window{Width=680,Height=720,Content=preview,ShowActivated=false,ShowInTaskbar=false};
        window.Show();
        try
        {
            await Dispatcher.Yield(DispatcherPriority.ApplicationIdle);
            preview.Assets.AdoptImportedScene(scene);
            preview.Update(null,null);
            var surface=preview.RenderSurface;
            if(surface.Driver==null)throw new InvalidOperationException("Windows OpenGL driver unavailable.");
            surface.CapturePng(Path.Combine(output,"jslot-front.png"));
            if(overlayScene!=null)
            {
                var camera=(surface.Target,surface.Yaw,surface.Pitch,surface.Radius);
                preview.Assets.AdoptImportedScene(overlayScene);
                preview.Update(null,null);
                (surface.Target,surface.Yaw,surface.Pitch,surface.Radius)=camera;
                string capture=Path.Combine(output,"synthetic-overlay.png");
                surface.CapturePng(capture);
                if(File.ReadAllBytes(capture).SequenceEqual(File.ReadAllBytes(Path.Combine(output,"jslot-front.png"))))
                    throw new InvalidOperationException("Overlay did not change the OpenGL framebuffer.");
                preview.Assets.AdoptImportedScene(scene);
                preview.Update(null,null);
                (surface.Target,surface.Yaw,surface.Pitch,surface.Radius)=camera;
                Console.WriteLine("PASS synthetic saved face decal changes GPU pixels; missing adjacent decal stays isolated");
            }
            surface.Yaw+=MathF.PI/4;
            surface.CapturePng(Path.Combine(output,"jslot-45.png"));
        }
        finally{preview.CloseImporter();window.Close();}
        Console.WriteLine("PASS preset-only geometry, material and OpenGL smoke");
    }

    static async Task CheckSavedErinSet(string slot,string data,string output)
    {
        Directory.CreateDirectory(output);
        L.SettingsPath=Path.Combine(output,"language.json");
        var context=new ImportContext{AcceptDeclaredTopology=true,AllowUnprovenGeneratedIds=false};
        var result=AutomaticFaceImport.Prepare(slot,data,context).Result;
        var part=result.Scene.Parts.Single(p=>p.HeadPartType==1);
        if(!part.ExpressionTriReference.EndsWith("_BigEyes.tri",StringComparison.OrdinalIgnoreCase) ||
           !result.Scene.Parts.Any(p=>p.HeadPartType==2&&p.TexturePath.EndsWith("eye color (21).dds",StringComparison.OrdinalIgnoreCase)) ||
           !result.Scene.Parts.Any(p=>p.HeadPartType==6&&p.TexturePath.EndsWith("brow02.dds",StringComparison.OrdinalIgnoreCase)) ||
           part.Tri==null)
            throw new InvalidOperationException(string.Join("\n",result.Messages.Where(m=>m.StartsWith("Erin"))));
        var control=TriFace.Read(Path.Combine(data,"meshes","actors","Erin","FemaleHead.tri"));
        var variant=part.Tri;
        string key=variant.Morphs.Keys.First(name=>control.Morphs.TryGetValue(name,out var old)&&
            !old.SequenceEqual(variant.Morphs[name])&&variant.Morphs[name].Any(d=>d.LengthSquared>1e-12));
        var preview=new FacePreview();
        var window=new Window{Width=680,Height=720,Content=preview,ShowActivated=false,ShowInTaskbar=false};
        window.Show();
        try
        {
            await Dispatcher.Yield(DispatcherPriority.ApplicationIdle);
            preview.Assets.AdoptImportedScene(result.Scene);
            preview.Update(null,null);
            var surface=preview.RenderSurface;
            string neutral=Path.Combine(output,"neutral.png"), active=Path.Combine(output,"morph.png");
            surface.CapturePng(neutral);
            var preset=new FacialPresets.Preset();
            preset.Channels["emotion"].Morphs.Add(new(){Backend="MFEE",Name=key,Strength=100});
            preview.Update(preset,null);
            surface.CapturePng(active);
            if (part.Positions.SequenceEqual(part.Reference) || File.ReadAllBytes(neutral).SequenceEqual(File.ReadAllBytes(active)))
                throw new InvalidOperationException("Installed saved variant did not reach the GPU.");
        }
        finally {preview.CloseImporter();window.Close();}
        Console.WriteLine("PASS installed Peony sidecar keeps both eye and brow choices and renders a different BigEyes TRI delta: "+key);
        File.WriteAllLines(Path.Combine(output,"diagnostics.txt"),result.Messages);

        // Simulate a missing mod resource inside the staged fixture only.
        string variantPath=Path.Combine(data,"meshes","actors","Erin","FemaleHead_BigEyes.tri");
        string disabled=variantPath+".disabled";
        File.Move(variantPath,disabled);
        try
        {
            var fallback=AutomaticFaceImport.Prepare(slot,data,context).Result.Scene.Parts.Single(p=>p.HeadPartType==1);
            if(fallback.Tri==null||!fallback.ExpressionTriReference.EndsWith("FemaleHead.tri",StringComparison.OrdinalIgnoreCase))
                throw new InvalidOperationException("Missing variant blocked the base expression TRI.");
        }
        finally {File.Move(disabled,variantPath);}
        Console.WriteLine("PASS missing installed variant retains the declared base expression TRI");
    }

    static async Task CheckErinSliderCase(string root,string output)
    {
        await Dispatcher.Yield(DispatcherPriority.ApplicationIdle);
        const string name="[Kumaly].jslot";
        string data=Path.Combine(root,"Data");
        var preset=System.Text.Json.Nodes.JsonNode.Parse(File.ReadAllText(Path.Combine(root,name)))!;
        var slider=preset["morphs"]!["custom"]!.AsArray().Single(row=>row?["name"]?.GetValue<string>()=="ErinRM_EyeLine")!;
        FaceAssets.RaceMenuImport.Result Load(string test)
        {
            string directory=Path.Combine(output,test);
            Directory.CreateDirectory(directory);
            string slot=Path.Combine(directory,name);
            File.WriteAllText(slot,preset.ToJsonString());
            return RaceMenuImport.Load(slot,data,context:new ImportContext{AcceptDeclaredTopology=true,AllowUnprovenGeneratedIds=false});
        }
        var saved=Load("saved");
        slider["name"]="ErinRM_Eyeline";
        var alternate=Load("alternate");
        slider["value"]=0;
        var neutral=Load("neutral");
        static IEnumerable<System.Numerics.Vector3> Positions(RaceMenuImport.Result result)=>
            result.Scene.Parts.SelectMany(part=>part.Reference);
        if(saved.Messages.Any(message=>message=="Slider mapping unavailable: ErinRM_EyeLine")||
           !Positions(saved).SequenceEqual(Positions(alternate))||Positions(saved).SequenceEqual(Positions(neutral)))
            throw new InvalidOperationException("The saved Erin eyeline spelling did not produce the registered facial deformation.");
        Console.WriteLine("PASS installed Erin EyeLine changes face geometry across case variants and differs from the zero-weight control");
    }

    static async Task CheckErinPlacement(string root,string gameData,string output)
    {
        await Dispatcher.Yield(DispatcherPriority.ApplicationIdle);
        var installed=new GameResources(gameData);
        installed.Configure(["Skyrim.esm"]);
        var records=new HeadPartRecords(installed);
        var hair=records.Get("Skyrim.esm|051176");
        if(hair?.Number("PNAM")!=3)throw new InvalidOperationException("Expected a Skyrim hair record: "+hair?.Text("EDID"));
        string data=Path.Combine(root,"Data");
        var extras=hair.Fields.Where(field=>field.type=="HNAM"&&field.data.Length==4)
            .Select(field=>records.Get(records.Reference(hair.Source,BitConverter.ToUInt32(field.data))))
            .OfType<HeadPartRecords.Record>().Where(record=>record.Text("MODL").Length>0).ToArray();
        if(extras.Length==0)throw new InvalidOperationException("Expected a Skyrim hair with an Extra Part.");
        var hairIds=extras.Select(record=>record.Id).Append(hair.Id).ToHashSet(StringComparer.OrdinalIgnoreCase);
        foreach(var record in extras.Append(hair))
        {
            string mesh=record.Text("MODL");
            string stagedMesh=Path.Combine(data,"meshes",mesh);
            Directory.CreateDirectory(Path.GetDirectoryName(stagedMesh)!);
            File.Copy(installed.Mesh(mesh)??throw new InvalidOperationException("Hair NIF absent: "+mesh),stagedMesh,true);
        }

        string slot=Path.Combine(root,"[Kumaly].jslot");
        var preset=System.Text.Json.Nodes.JsonNode.Parse(File.ReadAllText(slot))!;
        preset.AsObject().Remove("transforms");
        var parts=preset["headParts"]!.AsArray();
        if(!parts.Any(p=>p?["formIdentifier"]?.GetValue<string>()==hair.Id))
            parts.Add(new System.Text.Json.Nodes.JsonObject{["formIdentifier"]=hair.Id});
        File.WriteAllText(slot,preset.ToJsonString());
        string ini=Path.Combine(data,"SKSE","Plugins","ErinRace","Preset","[Kumaly].ini");
        string[] rows=File.ReadAllLines(ini).Where(row=>!row.TrimStart().StartsWith("HeadPartAdjust",StringComparison.OrdinalIgnoreCase)).ToArray();
        File.WriteAllLines(ini,rows);
        var context=new ImportContext{AcceptDeclaredTopology=true,AllowUnprovenGeneratedIds=false};
        var neutral=AutomaticFaceImport.Prepare(slot,data,context).Result;
        const string adjustment="HeadPartAdjust = 3:1.25|-0.5|0.75|0|0|0|1|1|1|2|False";
        File.WriteAllLines(ini,[..rows,adjustment]);
        var moved=AutomaticFaceImport.Prepare(slot,data,context).Result;
        var before=neutral.Scene.Parts.Where(p=>hairIds.Contains(p.HeadPartId)&&p.VisibleInPreview).ToArray();
        var after=moved.Scene.Parts.Where(p=>hairIds.Contains(p.HeadPartId)&&p.VisibleInPreview).ToArray();
        var local=new System.Numerics.Vector3(1.25f,-0.5f,0.75f);
        if(before.Select(p=>p.HeadPartId).Distinct().Count()!=hairIds.Count||before.Any(p=>!p.DeclaredHair)||before.Length!=after.Length||
            !moved.Messages.Any(m=>m.StartsWith("Erin HeadPartAdjust hair translation applied:"))||
            before.Zip(after).Any(pair=>pair.First.HeadPartId!=pair.Second.HeadPartId||
                !pair.First.Reference.SequenceEqual(pair.Second.Reference)||!pair.First.Indices.SequenceEqual(pair.Second.Indices)||
                System.Numerics.Vector3.Distance(pair.Second.PreviewTransform.Translation-pair.First.PreviewTransform.Translation,local)>1e-5f)||
            !neutral.Scene.Parts.Where(p=>!hairIds.Contains(p.HeadPartId)).Select(p=>p.PreviewTransform)
                .SequenceEqual(moved.Scene.Parts.Where(p=>!hairIds.Contains(p.HeadPartId)).Select(p=>p.PreviewTransform)))
            throw new InvalidOperationException(string.Join("\n",before.Zip(after).Select(pair=>
                $"{pair.First.HeadPartId} {pair.First.Name}: {pair.Second.PreviewTransform.Translation-pair.First.PreviewTransform.Translation}")
                .Concat(extras.Select(record=>$"Expected {record.Id}: {record.Text("MODL")}"))
                .Concat(moved.Scene.Parts.Select(p=>$"Scene {p.HeadPartId}: {p.Name} ({p.Visibility})"))
                .Concat(moved.Messages.Where(m=>m.Contains("HeadPartAdjust")||m.Contains("hair",StringComparison.OrdinalIgnoreCase)).Where(m=>!m.StartsWith("Resource provenance")))));

        File.WriteAllLines(ini,[..rows,adjustment.Replace("|1|1|1|","|1.25|1|1|")]);
        var unsupported=AutomaticFaceImport.Prepare(slot,data,context).Result;
        if(!unsupported.Messages.Any(m=>m.StartsWith("Erin HeadPartAdjust limited:"))||
            !unsupported.Scene.Parts.Where(p=>hairIds.Contains(p.HeadPartId)&&p.VisibleInPreview).Select(p=>p.PreviewTransform)
                .SequenceEqual(before.Select(p=>p.PreviewTransform)))
            throw new InvalidOperationException("Unknown pivot scale changed the preview.");
        Directory.CreateDirectory(output);
        File.WriteAllLines(Path.Combine(output,"diagnostics.txt"),moved.Messages.Concat(unsupported.Messages));
        Console.WriteLine("PASS Erin jslot with installed Skyrim hair and HNAM extras moves every hair shape together, preserves face and mesh data, and skips unknown pivot scale");
    }

    static async Task CheckSavedErinTint(string root,string output)
    {
        Directory.CreateDirectory(output);
        L.SettingsPath=Path.Combine(output,"language.json");
        string slot=Path.Combine(root,"[Kumaly].jslot"), data=Path.Combine(root,"Data");
        string subset=Path.Combine(data,"SKSE","Plugins","ErinRace","Preset","[Kumaly].ini");
        var context=new ImportContext{AcceptDeclaredTopology=true,AllowUnprovenGeneratedIds=false};
        FaceScene Load()=>AutomaticFaceImport.Prepare(slot,data,context).Result.Scene;
        byte[] original=File.ReadAllBytes(subset);
        var withTint=Load();
        FaceScene without;
        try
        {
            File.WriteAllLines(subset,File.ReadAllLines(subset).Where(line=>!line.StartsWith("ExtraTint|",StringComparison.OrdinalIgnoreCase)));
            without=Load();
        }
        finally{File.WriteAllBytes(subset,original);}
        var parts=withTint.Parts.Where(p=>p.ErinTintedDiffuse!=null).Select(p=>p.HeadPartType).Order().ToArray();
        if(!parts.SequenceEqual(new uint[]{1,6})||without.Parts.Any(p=>p.ErinTintedDiffuse!=null)||
           !withTint.Parts.Select(p=>p.TexturePath).SequenceEqual(without.Parts.Select(p=>p.TexturePath)))
            throw new InvalidOperationException("Only the actual saved head and brow channels should affect the original DDS surfaces.");
        foreach(var part in withTint.Parts.Where(p=>p.ErinTintedDiffuse!=null))
        {
            var source=DdsTexture.Load(part.TexturePath,true);
            var tinted=part.ErinTintedDiffuse!;
            int stride=source.PixelWidth*4;
            var a=new byte[stride*source.PixelHeight];
            var b=new byte[a.Length];
            source.CopyPixels(a,stride,0);
            tinted.CopyPixels(b,stride,0);
            if(a.SequenceEqual(b)||Enumerable.Range(0,a.Length/4).Any(i=>a[i*4+3]!=b[i*4+3]))
                throw new InvalidOperationException("Tint must change RGB and preserve DDS alpha: "+part.Name);
        }

        var preview=new FacePreview();
        var window=new Window{Width=680,Height=720,Content=preview,ShowActivated=false,ShowInTaskbar=false};
        window.Show();
        try
        {
            await Dispatcher.Yield(DispatcherPriority.ApplicationIdle);
            preview.Assets.AdoptImportedScene(without);preview.Update(null,null);
            var surface=preview.RenderSurface;
            var camera=(surface.Target,surface.Yaw,surface.Pitch,surface.Radius);
            string baseline=Path.Combine(output,"saved-extra-tint-off.png"), tinted=Path.Combine(output,"saved-extra-tint-on.png");
            surface.CapturePng(baseline);
            preview.Assets.AdoptImportedScene(withTint);preview.Update(null,null);
            (surface.Target,surface.Yaw,surface.Pitch,surface.Radius)=camera;
            surface.CapturePng(tinted);
            if(File.ReadAllBytes(baseline).SequenceEqual(File.ReadAllBytes(tinted)))
                throw new InvalidOperationException("Extra tint changed the source bitmap but did not reach OpenGL.");
        }
        finally{preview.CloseImporter();window.Close();}
        Console.WriteLine("PASS installed Erin head and brow ExtraTint DDS/ARGB changes OpenGL and preserves DDS alpha");

        string mask=Path.Combine(data,"textures","actors","Erin","ExtraTintMask","brow.dds");
        File.Move(mask,mask+".disabled");
        try
        {
            var missing=Load();
            if(missing.Parts.Single(p=>p.HeadPartType==6).ErinTintedDiffuse!=null ||
                missing.Parts.Single(p=>p.HeadPartType==1).ErinTintedDiffuse==null ||
                !missing.Warnings.Any(w=>w.StartsWith("Erin extra tint mask unavailable:")))
                throw new InvalidOperationException("An unavailable authored mask must not affect the head or prevent import.");
        }
        finally{File.Move(mask+".disabled",mask);}
        Console.WriteLine("PASS missing brow mask keeps the saved head tint and original brow DDS");
    }
}
