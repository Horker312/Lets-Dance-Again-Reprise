using System.IO;
using System.Numerics;
using System.Security.Cryptography;
using System.Text.Json;
using System.Windows;
using System.Windows.Media;
using System.Windows.Threading;
using FaceAssets;
using FacialStudio;
using FacialPresets;

internal static partial class Program
{
    static async Task CheckHighResolutionGpu(string nif, string dds, string png)
    {
        var preview = new FacePreview();
        var window = new Window { Width=640, Height=640, Content=preview, ShowInTaskbar=false, ShowActivated=false };
        window.Show();
        try
        {
            await Dispatcher.Yield(DispatcherPriority.ApplicationIdle);
            var scene = FaceScene.Load(nif);
            var head = scene.Parts.Single(p=>p.Lighting.Type==4);
            scene.SetTexture(head,dds,true);
            if (head.Diffuse is not { PixelWidth:8192, PixelHeight:8192 })
                throw new InvalidOperationException("8K fixture did not reach the face material.");
            preview.Assets.AdoptImportedScene(scene);
            preview.Update(null,null);
            await Dispatcher.Yield(DispatcherPriority.ApplicationIdle);
            var surface=preview.RenderSurface;
            surface.CapturePng(png);
            if (surface.Driver==null || surface.Diagnostics.Contains("8192") ||
                surface.Diagnostics.Contains("GPU texture budget"))
                throw new InvalidOperationException(surface.Diagnostics);
            var original=File.ReadAllBytes(png);
            head.Diffuse=null;
            head.TexturePath="";
            surface.SetScene(scene.Parts.ToArray(),true);
            string untextured=Path.ChangeExtension(png,"plain.png");
            surface.CapturePng(untextured);
            if (original.SequenceEqual(File.ReadAllBytes(untextured)))
                throw new InvalidOperationException("8K texture did not change the framebuffer.");
            Console.WriteLine("PASS GPU 8192 × 8192 DDS changes the face framebuffer: "+surface.Driver);
        }
        finally { window.Close(); }
    }

    static async Task RunGpu(string[] args)
    {
        string outputDirectory = Path.GetFullPath(args[0]);
        Directory.CreateDirectory(outputDirectory);
        L.SettingsPath = Path.Combine(outputDirectory, "isolated", "language.json");
        FaceAssociations.StorePath = Path.Combine(outputDirectory, "isolated", "associations.json");
        var preview = new FacePreview();
        var window = new Window
        {
            Width=660, Height=790, Content=preview,
            WindowStartupLocation=WindowStartupLocation.CenterScreen,
            ShowInTaskbar=false, ShowActivated=false, Background=Brushes.Black
        };
        window.Show();
        try
        {
            await Dispatcher.Yield(DispatcherPriority.ApplicationIdle);
            var dpi=VisualTreeHelper.GetDpi(window);
            preview.RenderSurface.Width=640/dpi.DpiScaleX;
            preview.RenderSurface.Height=640/dpi.DpiScaleY;
            await Dispatcher.Yield(DispatcherPriority.ApplicationIdle);
            var inputs = new[] { (Name:"nord", Nif:args[1], Root:args[2], Count:5),
                                 (Name:"erin", Nif:args[3], Root:args[4], Count:21) };
            foreach (var input in inputs)
            {
                var scene = GameFaceCapture.Load(input.Nif,input.Root);
                if (scene.Parts.Count != input.Count) throw new InvalidOperationException("Part count: "+input.Name);
                preview.Assets.AdoptImportedScene(scene);
                await Dispatcher.Yield(DispatcherPriority.ApplicationIdle);
                var surface=preview.RenderSurface;
                var head=scene.Parts.Single(p=>p.Lighting.Type==4);
                if (head.Diffuse==null||string.IsNullOrEmpty(head.AuxiliaryTextures.ElementAtOrDefault(6)))
                    throw new InvalidOperationException(input.Name+": skin material unresolved. "+string.Join("\n",scene.Warnings));
                Capture(input.Name+"-front");
                if (surface.Driver==null) throw new InvalidOperationException("The OpenGL driver is unavailable.");
                surface.Yaw+=MathF.PI/4;
                Capture(input.Name+"-45");
                surface.Yaw+=MathF.PI/4;
                Capture(input.Name+"-side");
                surface.Radius*=.85f;
                Capture(input.Name+"-zoom");
                surface.Radius/=.85f;
                surface.Yaw=MathF.PI;
                if (input.Name=="nord")
                {
                    float radius=surface.Radius;
                    SendMessageW(surface.Handle,0x0201,1,100|(100<<16));
                    SendMessageW(surface.Handle,0x0200,1,145|(115<<16));
                    SendMessageW(surface.Handle,0x0202,0,145|(115<<16));
                    SendMessageW(surface.Handle,0x020A,120<<16,0);
                    if(surface.Yaw==MathF.PI||surface.Pitch==0||surface.Radius>=radius)
                        throw new InvalidOperationException("Native drag or wheel input was not delivered.");
                    surface.Pitch=0;
                    surface.Yaw=MathF.PI;
                    surface.Radius=radius;
                    surface.FieldOfView=53;
                    Capture("nord-fov");
                    surface.FieldOfView=40;
                    surface.SetHair(false);
                    Capture("nord-no-hair");
                    surface.SetHair(true);
                }
                else
                {
                    var expected=TriFace.Read(args[5]).Morphs.Keys.Concat(TriFace.Read(args[6]).Morphs.Keys).Distinct(StringComparer.OrdinalIgnoreCase);
                    if(head.Tri==null||expected.Any(name=>!head.Tri.Morphs.ContainsKey(name)))
                        throw new InvalidOperationException("Erin Export Head lost declared TRI morphs. "+string.Join("\n",scene.Warnings.Where(w=>w.Contains("TRI"))));
                    Console.WriteLine($"PASS Erin Export Head automatic TRI ({head.Tri.Morphs.Count} morphs)");
                    var before=surface.Statistics;
                    var basePositions=head.Reference;
                    var morphReport=new List<object>();
                    int expectedUploads=0;
                    string? previousName=null;
                    foreach(var (backend,id,name,value) in new[] {
                        ("MFG","phoneme:0","Aah",.715478f),
                        ("MFEE","HeadEarsForward","HeadEarsForward",1.462645f)
                    })
                    foreach(int strength in new[]{0,50,100})
                    {
                        var preset=new Preset();
                        preset.Channels["mouth"].Morphs.Add(new(){Backend=backend,Id=id,Name=name,Strength=strength});
                        var previousPositions=scene.Parts.Select(p=>p.Positions).ToArray();
                        preview.Update(preset,null);
                        for(int i=0;i<scene.Parts.Count;i++)
                        {
                            var part=scene.Parts[i];
                            if(ReferenceEquals(previousPositions[i],part.Positions))continue;
                            if(part.Tri?.Morphs.ContainsKey(name)!=true&&
                               (previousName==null||part.Tri?.Morphs.ContainsKey(previousName)!=true))
                                throw new InvalidOperationException("An unrelated part recomputed its pose.");
                            expectedUploads++;
                        }
                        previousName=name;
                        Capture($"{backend}-{strength}");
                        float movement=head.Positions.Zip(basePositions,Vector3.Distance).Max();
                        if (Math.Abs(movement-value*strength/100)>.0002f)
                            throw new InvalidOperationException($"{name} {strength}%: moved {movement}");
                        morphReport.Add(new{backend,name,strength,movement});
                    }
                    var after=surface.Statistics;
                    if(after.Allocations!=before.Allocations||after.Uploads-before.Uploads!=expectedUploads||expectedUploads<4)
                        throw new InvalidOperationException("Pose edits rebuilt GPU buffers or uploaded unrelated parts.");
                    File.WriteAllText(Path.Combine(outputDirectory,"morphs.json"),JsonSerializer.Serialize(morphReport));
                    Console.WriteLine($"GPU pose uploads {after.Uploads-before.Uploads}; topology allocations {after.Allocations-before.Allocations}");
                    Preset Pose(double strength)
                    {
                        var p=new Preset();
                        p.Channels["mouth"].Morphs.Add(new(){Backend="MFG",Id="phoneme:0",Name="Aah",Strength=strength});
                        p.Channels["eyes"].Morphs.Add(new(){Backend="MFEE",Id="HeadEarsForward",Name="HeadEarsForward",Strength=strength});
                        return p;
                    }
                    var clipPath=Path.Combine(outputDirectory,"playback.facialclip.json");
                    var clip = new FacialClip {Duration=.24, Keys=[new(){Time=0,State=Pose(0)},new(){Time=.24,State=Pose(100)}]};
                    FacialClipFile.Save(clipPath,clip);
                    int mixedFrames=0;
                    var panel=new ClipPanel(pose=>{
                        preview.Update(pose,null);
                        if(pose!=null && pose.Channels.Values.Sum(c=>c.Morphs.Count(m=>m.Strength>0))==2)mixedFrames++;
                        Capture("clip-last");
                    },()=>Pose(100));
                    panel.SetClip(FacialClipFile.Load(clipPath));
                    panel.TogglePlayback();
                    await Task.Delay(450);
                    if (panel.Playing || panel.Position!=clip.Duration || mixedFrames<2)
                        throw new InvalidOperationException("Mixed morph clip did not play to the end.");
                    Console.WriteLine("PASS GPU: clip round-trip and simultaneous MFG/MFEE timeline playback");
                    preview.Update(null,null);
                }
                var geometry=scene.Parts.Select(p=>new{p.Name,p.Reference.Length,vertices=p.Reference.Select(v=>new[]{v.X,v.Y,v.Z}),p.Indices});
                var hash=Convert.ToHexString(SHA256.HashData(JsonSerializer.SerializeToUtf8Bytes(geometry)));
                var placement=scene.Parts.Select(p=>new{p.Name,M11=p.PreviewTransform.M11,M12=p.PreviewTransform.M12,
                    M21=p.PreviewTransform.M21,M22=p.PreviewTransform.M22,translation=p.PreviewTransform.Translation,
                    headTranslation=p.ToHead.Translation,vertex=p.Reference[0],uv=p.UV.FirstOrDefault(),
                    flags=p.AlphaFlags,p.AlphaReference,determinant=p.PreviewTransform.GetDeterminant(),
                    VertexHash=HashArray(p.Reference),IndexHash=HashArray(p.Indices),UvHash=HashArray(p.UV)});
                File.WriteAllText(Path.Combine(outputDirectory,input.Name+".json"),
                    JsonSerializer.Serialize(new{surface.Driver,shapeCount=scene.Parts.Count,hash,
                        warnings=scene.Warnings,head.TexturePath,head.AuxiliaryTextures,surface.Diagnostics,placement},
                        new JsonSerializerOptions{IncludeFields=true}));
                Console.WriteLine($"PASS {input.Name}: {scene.Parts.Count} parts · {surface.Driver} · {hash}");
                void Capture(string name)=>surface.CapturePng(Path.Combine(outputDirectory,name+".png"));
            }
            if (args.Length>8)
            {
                string slot=args[8], root=args[4];
                if(!await preview.ImportRaceMenuAsync(slot,root,selectedExport:Path.GetFullPath(args[3])))
                    throw new InvalidOperationException("Matching Erin jslot could not be opened through the RaceMenu importer.");
                var erinScene=preview.Scene??throw new InvalidOperationException("RaceMenu preview is empty.");
                var eye=erinScene.Parts.Single(p=>p.HeadPartType==2&&p.ExpressionTriReference.EndsWith("3DEyes.tri",StringComparison.OrdinalIgnoreCase));
                var brow=erinScene.Parts.Single(p=>p.HeadPartType==6&&p.ExpressionTriReference.EndsWith("BrowsHighpoly.tri",StringComparison.OrdinalIgnoreCase));
                string baseline=Path.Combine(outputDirectory,"erin-072-neutral.png");
                preview.RenderSurface.CapturePng(baseline);
                foreach(var (name,index,part,expected) in new[]{("LookLeft",9,eye,.569446f),("BrowDownLeft",2,brow,.528378f)})
                {
                    var pose=new Preset();
                    for(int strength=50;strength<=100;strength+=50)
                    {
                        pose.Channels["eyes"].Morphs.Clear();
                        pose.Channels["eyes"].Morphs.Add(new(){Backend="MFG",Id="modifier:"+index,Name=name,Strength=strength});
                        preview.Update(pose,null);
                        float displacement=part.Positions.Zip(part.Reference,Vector3.Distance).Max();
                        if(Math.Abs(displacement-expected*strength/100)>.0002f)
                            throw new InvalidOperationException($"{name} {strength}% failed after automatic RaceMenu import: {displacement}");
                        Console.WriteLine($"PASS {name} {strength}%: {displacement:F6} NIF units");
                    }
                    string path=Path.Combine(outputDirectory,name+"-072.png");
                    preview.RenderSurface.CapturePng(path);
                    if(File.ReadAllBytes(baseline).SequenceEqual(File.ReadAllBytes(path)))
                        throw new InvalidOperationException("No OpenGL frame change: "+name);
                }
                preview.Update(null,null);
                var empty = new FacePreview();
                var customTriButton=empty.Children.OfType<System.Windows.Controls.WrapPanel>().Single().Children
                    .OfType<System.Windows.Controls.Button>().Single(b=>Equals(b.Content,"사용자 TRI 추가"));
                customTriButton.RaiseEvent(new RoutedEventArgs(System.Windows.Controls.Primitives.ButtonBase.ClickEvent));
                if(empty.Scene!=null||empty.HasFace||!empty.Children.OfType<System.Windows.Controls.TextBlock>()
                    .Any(t=>t.Text=="TRI를 적용할 얼굴이 없습니다. RaceMenu 프리셋 또는 얼굴 NIF를 먼저 불러오세요."))
                    throw new InvalidOperationException("TRI attachment with no face did not show guidance or created a scene.");
                Console.WriteLine("PASS GPU editor: no-face TRI connection gives guidance without creating a face");

                var savedDisplay=preview.Assets.CaptureState();
                preview.Assets.RestoreState(savedDisplay with { Enabled=false });
                if(preview.Scene!=erinScene||!preview.Assets.Enabled)
                    throw new InvalidOperationException("An older disabled preview preference hid the loaded face.");
                var partsBefore=erinScene.Parts.ToArray();
                var geometryBefore=partsBefore.Select(p=>(HashArray(p.Reference),HashArray(p.Indices),HashArray(p.UV),
                    p.PreviewTransform,p.Diffuse,p.PresetFaceTint,p.TexturePath,p.Lighting)).ToArray();
                var main=preview.RenderSurface;
                var cameraBefore=(main.Target,main.Yaw,main.Pitch,main.Radius,main.FieldOfView,erinScene.ShowHair);
                var visibleBefore=partsBefore.Count(p=>p.Diffuse!=null);
                main.CapturePng(Path.Combine(outputDirectory,"erin-main-neutral.png"));
                long allocationsBefore=main.Statistics.Allocations;
                var userFile=Path.Combine(outputDirectory,"user-only.tri");
                File.WriteAllBytes(userFile,WriteTri(eye,eye.Indices,("StudioUserOnly",45)));
                var initialAuto=preview.AvailableNames.ToHashSet(StringComparer.OrdinalIgnoreCase);
                preview.Assets.ConnectTri(brow,userFile);
                var addManual=typeof(FaceAssetPanel).GetMethod("AddManualTrisAsync",
                    System.Reflection.BindingFlags.Instance|System.Reflection.BindingFlags.NonPublic)!;
                Task ImportUserTri()=> (Task)addManual.Invoke(preview.Assets,[erinScene,window,
                    (Func<string[]>)(()=>[userFile]),false,(Action<string>)(message=>throw new Exception(message))])!;
                await ImportUserTri();
                await ImportUserTri();
                if(preview.Scene!=erinScene||erinScene.CustomTriSet||erinScene.ManualTriCount!=1||
                   !eye.HasMorph("StudioUserOnly")||brow.HasMorph("StudioUserOnly")||!initialAuto.IsSubsetOf(preview.AvailableNames))
                    throw new InvalidOperationException("Direct user TRI did not stay on the verified part or removed automatic morphs.");
                var catalog=MfeeCatalog.Documented();
                var catalogBefore=MainWindow.BuildAvailableMorphs(catalog,[("Eyes","eyessurprise")],preview.AvailableNames);
                if(catalogBefore.Count(m=>m.Name.Equals("EyesSurprise",StringComparison.OrdinalIgnoreCase))!=1||
                   !catalogBefore.Any(m=>m.Name=="StudioUserOnly"))
                    throw new InvalidOperationException("Connected TRI names did not enter the normal catalog exactly once.");
                preview.Assets.DisconnectTri(eye,userFile);
                if(MainWindow.BuildAvailableMorphs(catalog,[],preview.AvailableNames).Any(m=>m.Name=="StudioUserOnly"))
                    throw new InvalidOperationException("A detached custom name stayed in the catalog.");
                Console.WriteLine("PASS user TRI on current RaceMenu face: auto candidate, duplicate path, catalog merge and detach");
                var manualPath=Path.Combine(outputDirectory,"manual-preview.tri");
                var shortPart=new FacePart{Reference=eye.Reference.Take(3).ToArray()};
                File.WriteAllBytes(manualPath,WriteTri(shortPart,[0,1,2],("ManualPreview",30),("K",25)));
                preview.Assets.ConnectTri(eye,manualPath);
                var manualPose=new Preset();
                manualPose.Channels["eyes"].Morphs.Add(new(){Backend="MFEE",Id="manualpreview",Name="ManualPreview",Strength=50});
                manualPose.Channels["mouth"].Morphs.Add(new(){Backend="MFG",Id="phoneme:9",Name="K",Strength=61.2});
                const double kDisplacement=.5*.61; // The shared preview evaluator rounds 61.2% to 61%.
                preview.RenderSurface.CapturePng(Path.Combine(outputDirectory,"manual-reference.png"));
                var stats=preview.RenderSurface.Statistics;
                preview.Update(manualPose,null);
                preview.RenderSurface.CapturePng(Path.Combine(outputDirectory,"manual-preview.png"));
                if(!preview.IsMorphConnected(manualPose.Channels["eyes"].Morphs[0])||
                   Math.Abs(Vector3.Distance(eye.Positions[0],eye.Reference[0])-(.3+kDisplacement))>0.0002||
                   !eye.Positions.AsSpan(3).SequenceEqual(eye.Reference.AsSpan(3))||
                   stats.Allocations!=allocationsBefore||
                   (main.Statistics.Allocations!=stats.Allocations||main.Statistics.Uploads<=stats.Uploads))
                    throw new InvalidOperationException("Manual TRI preview did not update the shared vertex range.");
                var overridePath=Path.Combine(outputDirectory,"manual-override.tri");
                File.WriteAllBytes(overridePath,WriteTri(shortPart,[0,1,2],("ManualPreview",60)));
                preview.Assets.ConnectTri(eye,overridePath);
                if(Math.Abs(Vector3.Distance(eye.Positions[0],eye.Reference[0])-(.6+kDisplacement))>0.0002||
                   !preview.Assets.DisconnectTri(eye,overridePath)||
                   Math.Abs(Vector3.Distance(eye.Positions[0],eye.Reference[0])-(.3+kDisplacement))>0.0002)
                    throw new InvalidOperationException("Manual override or removal did not re-evaluate the current pose.");
                var invalidPath=Path.Combine(outputDirectory,"invalid.tri");
                File.WriteAllText(invalidPath,"not a TRI");
                try
                {
                    preview.Assets.ConnectTri(eye,invalidPath);
                    throw new InvalidOperationException("Invalid manual TRI was accepted.");
                }
                catch (InvalidDataException) { }
                if(preview.Scene!=erinScene||preview.Assets.Scene!=erinScene||!erinScene.Parts.SequenceEqual(partsBefore)||
                   !geometryBefore.SequenceEqual(partsBefore.Select(p=>(HashArray(p.Reference),HashArray(p.Indices),
                       HashArray(p.UV),p.PreviewTransform,p.Diffuse,p.PresetFaceTint,p.TexturePath,p.Lighting)))||
                   (main.Target,main.Yaw,main.Pitch,main.Radius,main.FieldOfView,erinScene.ShowHair)!=cameraBefore||
                   visibleBefore<=0||visibleBefore!=partsBefore.Count(p=>p.Diffuse!=null))
                    throw new InvalidOperationException("Manual TRI changed the displayed face, its materials or its camera.");
                var activePath=Path.Combine(outputDirectory,"erin-main-before-inspection.png");
                main.CapturePng(activePath);
                var bindingsBefore=preview.Assets.CaptureState().Bindings;
                var inspector=preview.ShowTriInspector();
                try
                {
                    inspector.LoadFile(args[5]);
                    await Dispatcher.Yield(DispatcherPriority.ApplicationIdle);
                    var inspectSurface=inspector.RenderSurface;
                    inspector.SelectMorph("Aah",0);
                    var inspectStart=Path.Combine(outputDirectory,"tri-inspection-0.png");
                    var inspectEnd=Path.Combine(outputDirectory,"tri-inspection-100.png");
                    inspectSurface.CapturePng(inspectStart);
                    inspector.SelectMorph("Aah",100);
                    inspectSurface.CapturePng(inspectEnd);
                    if(inspectSurface.Driver==null||File.ReadAllBytes(inspectStart).SequenceEqual(File.ReadAllBytes(inspectEnd)))
                        throw new InvalidOperationException("Standalone TRI morph did not change the OpenGL frame.");
                }
                finally { inspector.Close(); }
                var afterInspector=Path.Combine(outputDirectory,"erin-main-after-inspection.png");
                main.CapturePng(afterInspector);
                if(inspector.RenderSurface.Driver!=null||preview.Scene!=erinScene||
                   !bindingsBefore.SequenceEqual(preview.Assets.CaptureState().Bindings)||
                   (main.Target,main.Yaw,main.Pitch,main.Radius,main.FieldOfView,erinScene.ShowHair)!=cameraBefore||
                   !File.ReadAllBytes(activePath).SequenceEqual(File.ReadAllBytes(afterInspector)))
                    throw new InvalidOperationException("Standalone inspection changed the main preview or retained GPU resources.");
                Console.WriteLine("PASS GPU standalone TRI: independent surface, morph renders, close releases resources and leaves main frame byte-identical");
                Console.WriteLine("PASS GPU manual TRI: preserves RaceMenu Sculpt, UV, HeadParts, textures and camera; K and MFEE combine; override detaches");
                if(!await preview.ReconnectRoot(root)||!preview.IsMorphConnected(manualPose.Channels["eyes"].Morphs[0]))
                    throw new InvalidOperationException("Manual TRI was lost when reconnecting the RaceMenu preset.");
                string? currentExport=preview.Scene!.ExportedNifPath;
                if(!await preview.ImportRaceMenuAsync(slot,root,selectedExport:currentExport)||
                   !preview.IsMorphConnected(manualPose.Channels["eyes"].Morphs[0]))
                    throw new InvalidOperationException("The same jslot and export did not preserve the verified manual TRI: "+
                        currentExport+" -> "+preview.Scene?.ExportedNifPath+" / "+
                        string.Join(" / ",preview.Scene?.Warnings.Where(w=>w.Contains("TRI reconnect"))??[]));
                var reconnectedEye=preview.Scene!.Parts.Single(p=>p.HeadPartId==eye.HeadPartId&&p.Name==eye.Name);
                preview.Assets.ConnectTri(reconnectedEye,overridePath);
                string savedProfile=Path.Combine(outputDirectory,"erin-manual-layers.facepreview.json");
                preview.Assets.SaveProfile(savedProfile);
                var reopened=new FaceAssetPanel(_=>{});
                reopened.LoadProfile(savedProfile);
                var restoredEye=reopened.Scene!.Parts.Single(p=>p.Name==reconnectedEye.Name);
                reopened.Scene.Apply(manualPose);
                if(reopened.Scene.CustomTriSet||reopened.Scene.ManualTriCount!=2||
                   Math.Abs(Vector3.Distance(restoredEye.Positions[0],restoredEye.Reference[0])-(.6+kDisplacement))>0.0002)
                    throw new InvalidOperationException("The RaceMenu face settings did not restore manual TRI priority.");
                reopened.DisconnectTri(restoredEye,overridePath);
                reopened.SaveProfile(savedProfile);
                reopened.LoadProfile(savedProfile);
                restoredEye=reopened.Scene!.Parts.Single(p=>p.Name==reconnectedEye.Name);
                reopened.Scene.Apply(manualPose);
                if(reopened.Scene.ManualTriCount!=1||
                   Math.Abs(Vector3.Distance(restoredEye.Positions[0],restoredEye.Reference[0])-(.3+kDisplacement))>0.0002)
                    throw new InvalidOperationException("The detached TRI reappeared in the saved RaceMenu face settings.");
                preview.Assets.DisconnectTri(reconnectedEye,overridePath);
                preview.Assets.DisconnectTri(reconnectedEye,manualPath);
                preview.Update(null,null);
                Console.WriteLine("PASS GPU manual TRI: shorter source, 50% strength, preserved topology");
                var extensionMorph=new Morph{Backend="MFEE",Id="HeadEarsForward",Name="HeadEarsForward"};
                if(preview.IsMorphConnected(extensionMorph)||!preview.EnsureMorph(extensionMorph)||!preview.IsMorphConnected(extensionMorph))
                    throw new InvalidOperationException("MFEE extension failed to load on demand.");
                var toolbar=preview.Children.OfType<System.Windows.Controls.WrapPanel>().First();
                var assetPanel=(System.Windows.Controls.StackPanel)preview.Assets.Content;
                var assetTabs=assetPanel.Children.OfType<System.Windows.Controls.TabControl>().Single();
                bool AssetTabHasButton(string tab,string button)=> assetTabs.Items.OfType<System.Windows.Controls.TabItem>()
                    .Where(t=>Equals(t.Header,tab)).SelectMany(t=>((System.Windows.Controls.WrapPanel)t.Content).Children.OfType<System.Windows.Controls.Button>())
                    .Any(b=>Equals(b.Content,button));
                if(toolbar.Children.OfType<System.Windows.Controls.Button>().Any(b=>b.Content is "게임 얼굴 가져오기" or "얼굴 NIF 열기" or "TRI 세트 연결")||
                   assetPanel.Children.OfType<System.Windows.Controls.WrapPanel>()
                    .SelectMany(p=>p.Children.OfType<System.Windows.Controls.ComboBox>()).Any()||
                   assetTabs.Items.OfType<System.Windows.Controls.TabItem>().Any(t=>Equals(t.Header,"표정 TRI"))||
                   !AssetTabHasButton("얼굴","얼굴 열기")||!AssetTabHasButton("얼굴","HeadPart 추가")||
                   !AssetTabHasButton("재질 DDS","텍스처 폴더")||AssetTabHasButton("재질 DDS","텍스처 폴더 연결 해제")||
                   AssetTabHasButton("재질 DDS","선택 부위 DDS")||AssetTabHasButton("재질 DDS","수동 DDS 연결 해제")||
                   !toolbar.Children.OfType<System.Windows.Controls.Button>().Any(b=>Equals(b.Content,"RaceMenu 프리셋 불러오기")))
                    throw new InvalidOperationException("Face import controls are not in their expected toolbar or asset tab.");
                Console.WriteLine("PASS RaceMenu toolbar and on-demand MFEE extension");
                var mfg=new Morph{Backend="MFG",Id="phoneme:0",Name="Aah"};
                var mfee=new Morph{Backend="MFEE",Id="HeadEarsForward",Name="HeadEarsForward"};
                var absent=new Morph{Backend="MFEE",Id="not_a_real_morph",Name="not_a_real_morph"};
                if(!preview.IsMorphConnected(mfg)||!preview.IsMorphConnected(mfee))
                    throw new InvalidOperationException("Expected expression resources missing in Erin jslot.");
                if(!await preview.ImportGameFaceAsync(args[3])||!preview.IsMorphConnected(mfg)||!preview.IsMorphConnected(mfee)||preview.IsMorphConnected(absent))
                    throw new InvalidOperationException("The corresponding game export did not preserve MFG/MFEE availability.");
                var advanced=preview.Children.OfType<System.Windows.Controls.Expander>().Single();
                if(advanced.IsExpanded||preview.PreviewState(mfg)!="연결됨"||preview.PreviewState(absent)!="연결 안됨")
                    throw new InvalidOperationException("The initial resource panel or connection labels are incorrect.");
                advanced.IsExpanded=true;
                await Dispatcher.Yield(DispatcherPriority.ApplicationIdle);
                if(preview.RenderSurface.ActualHeight<preview.RenderSurface.MinHeight)
                    throw new InvalidOperationException("Advanced options displaced the render surface.");
                preview.SetClipEditing(true);
                if(advanced.Visibility!=Visibility.Collapsed)throw new InvalidOperationException("Advanced options visible in clip editing.");
                preview.SetClipEditing(false);
                if(!advanced.IsExpanded||advanced.Visibility!=Visibility.Visible)
                    throw new InvalidOperationException("The open state of advanced options was not restored.");
                if(MainWindow.ChannelFor("MFG","modifier:0",null)!="eyes"||MainWindow.ChannelFor("MFG","expression:0",null)!="emotion"||
                   MainWindow.ChannelFor("MFG","phoneme:0",null)!="mouth"||MainWindow.ChannelFor("MFEE","m","Eyes")!="eyes"||
                   MainWindow.ChannelFor("MFEE","m","Mouth")!="mouth"||MainWindow.ChannelFor("MFEE","m",null)!="emotion")
                    throw new InvalidOperationException("Default morph routing changed.");
                var viewControls=preview.Children.OfType<System.Windows.Controls.WrapPanel>().Single();
                var align=viewControls.Children.OfType<System.Windows.Controls.Button>().Single(b=>Equals(b.Content,"정렬하기"));
                var fov=viewControls.Children.OfType<System.Windows.Controls.StackPanel>()
                    .SelectMany(panel=>panel.Children.OfType<System.Windows.Controls.Slider>()).Single();
                if(!viewControls.Children.OfType<System.Windows.Controls.CheckBox>().Any(b=>Equals(b.Content,"머리카락 표시"))||
                   !viewControls.Children.OfType<System.Windows.Controls.Button>().Any(b=>Equals(b.Content,"RaceMenu 프리셋 불러오기")))
                    throw new InvalidOperationException("Preview controls and preset import must share the same toolbar.");
                float rest=preview.RenderSurface.Radius;
                preview.RenderSurface.Yaw=1;preview.RenderSurface.Pitch=.3f;
                preview.RenderSurface.Radius=rest*.6f;
                fov.Value=52;
                align.RaiseEvent(new RoutedEventArgs(System.Windows.Controls.Primitives.ButtonBase.ClickEvent));
                if(preview.RenderSurface.Yaw!=MathF.PI||preview.RenderSurface.Pitch!=0||
                   preview.RenderSurface.Radius!=rest||preview.RenderSurface.FieldOfView!=52)
                    throw new InvalidOperationException("Align did not restore front framing with the selected FOV.");
                L.Set("en");
                preview.RefreshImportLanguage();
                L.Apply(preview);
                if(preview.PreviewState(mfg)!="Connected"||preview.PreviewState(absent)!="Disconnected"||
                   !Equals(advanced.Header,"Advanced options")||!Equals(align.Content,"Align view"))
                    throw new InvalidOperationException("English labels were not applied.");
                L.Set("ko");
                preview.RefreshImportLanguage();
                L.Apply(preview);
                preview.RenderSurface.CapturePng(Path.Combine(outputDirectory,"erin-export-retained.png"));
                if(!await preview.ImportGameFaceAsync(args[1])||preview.IsMorphConnected(mfee)||preview.Scene?.Parts.Count!=5)
                    throw new InvalidOperationException("An unrelated export took on the previous Erin TRI.");
                Console.WriteLine("PASS real Erin jslot → game export, unrelated Nord export, connection labels, automatic routing, advanced panel and view controls");
            }
            if (args.Length>7)
            {
                string slot=args[7], root=args[4];
                if(!await preview.ImportRaceMenuAsync(slot,root) || preview.Scene?.JslotPath==null)
                    throw new InvalidOperationException("Real RaceMenu preset could not be connected.");
                preview.RenderSurface.CapturePng(Path.Combine(outputDirectory,"erin-jslot.png"));
                if(!await preview.ReconnectRoot(root)||preview.Scene==null)
                    throw new InvalidOperationException("RaceMenu resource reconnect failed.");
                var previous=preview.Scene;
                var pending=preview.ImportRaceMenuAsync(slot,root);
                preview.CancelImport();
                if(await pending || !ReferenceEquals(previous,preview.Scene))
                    throw new InvalidOperationException("Cancellation did not preserve the current preview.");
                Console.WriteLine("PASS GPU: real preset import, resource reconnect and cancellation preserve the active preview");
            }
            if (args.Length>10)
            {
                string slot=args[9], root=args[10], nif=args[1];
                if(!await preview.ImportRaceMenuAsync(slot,root,selectedExport:nif)||
                  preview.Scene?.ExportedNifPath!=Path.GetFullPath(nif))
                    throw new InvalidOperationException("The verified Nord export did not pair with its RaceMenu preset.");
                var paired=preview.Scene!;
                var exported=GameFaceCapture.Load(nif,root);
                var pairedHead=paired.Parts.Single(p=>p.Lighting.Type==4);
                var exportedHead=exported.Parts.Single(p=>p.Lighting.Type==4);
                if(!Matrix4x4.Invert(pairedHead.PreviewTransform,out var pairedInverse)||
                   !Matrix4x4.Invert(exportedHead.PreviewTransform,out var exportedInverse))
                    throw new InvalidOperationException("Invalid head frame.");
                foreach(uint kind in new uint[]{2,3,6})
                {
                    var target=paired.Parts.Single(p=>p.HeadPartType==kind);
                    var source=exported.Parts.Single(p=>p.Name==target.DeclaredEditorId||p.Name==target.Name);
                    float max=target.Reference.Zip(source.Reference,(a,b)=>Vector3.Distance(
                        Vector3.Transform(a,target.PreviewTransform*pairedInverse),
                        Vector3.Transform(b,source.PreviewTransform*exportedInverse))).Max();
                    if(max>.002f||target.Lighting.Type!=source.Lighting.Type||target.Diffuse==null||target.AlphaFlags!=source.AlphaFlags)
                        throw new InvalidOperationException($"Nord exported HeadPart {target.Name} no longer matches standalone placement/material ({max}).");
                }
                var pose=new Preset();
                pose.Channels["emotion"].Morphs.Add(new(){Backend="MFG",Id="expression:2",Name="DialogueHappy",Strength=100});
                pose.Channels["mouth"].Morphs.Add(new(){Backend="MFG",Id="phoneme:13",Name="R",Strength=100});
                preview.Update(null,null);
                string neutral=Path.Combine(outputDirectory,"nord-jslot-export-neutral.png");
                string active=Path.Combine(outputDirectory,"nord-jslot-export-happy-r.png");
                preview.RenderSurface.CapturePng(neutral);
                preview.Update(pose,null);
                preview.RenderSurface.CapturePng(active);
                if(File.ReadAllBytes(neutral).SequenceEqual(File.ReadAllBytes(active)))
                    throw new InvalidOperationException("The paired Nord export did not retain expression playback.");
                Console.WriteLine("PASS GPU Nord jslot and verified export: eyes, hair and brows match standalone NIF relative placement and material; Happy + R animate");
                CheckAppearanceColors(preview, outputDirectory, slot, root, nif, args[3], args[4], paired);
                if(args.Length>11)CheckHeadPartRecovery(preview,outputDirectory,slot,args[11],nif,paired);
            }
        }
        finally { preview.CloseImporter(); window.Close(); }
    }

    static void CheckAppearanceColors(FacePreview preview, string directory, string slot, string root,
        string nordNif, string erinNif, string erinRoot, FaceScene paired)
    {
        var preset = RaceMenuImport.Load(slot,root,context:new ImportContext{AcceptDeclaredTopology=true}).Scene;
        var unpaired = FaceScene.Load(nordNif,root,preset.Resources);
        using var document=JsonDocument.Parse(File.ReadAllText(slot));
        uint rgb=document.RootElement.GetProperty("actor").GetProperty("hairColor").GetUInt32();
        var color=new Vector3((rgb>>16&255)/255f,(rgb>>8&255)/255f,(rgb&255)/255f);
        foreach(uint kind in new uint[]{3,6})
        {
            var skinPart=paired.Parts.Single(p=>p.HeadPartType==kind);
            var part=unpaired.Parts.Single(p=>p.Name==skinPart.Name||p.Name==skinPart.DeclaredEditorId);
            var fromPreset=preset.Parts.Single(p=>p.HeadPartType==kind);
            if(part.Diffuse==null || fromPreset.Diffuse==null ||
               FaceTint.HairColor(part)!=part.Lighting.HairTint ||
               FaceTint.HairColor(skinPart)!=part.Lighting.HairTint ||
               Vector3.Distance(FaceTint.HairColor(fromPreset),color)>1e-5f)
                throw new InvalidOperationException("Nord color did not match the selected source's stored RGB: "+part.Name);
            preview.Assets.AdoptImportedScene(preset);
            preview.Update(null,null);
            foreach(var other in preset.Parts)other.Hidden=other!=fromPreset;
            string label=kind==3?"hair":"brow";
            var original=Capture(label+"-preset");
            FaceTint.ApplyHair(preset,0xC02070);
            var edited=Capture(label+"-alternate-tint");
            FaceTint.ApplyHair(preset,rgb);
            if(original.SequenceEqual(edited))
                throw new InvalidOperationException("Changing HairTint did not change OpenGL pixels: "+label);
        }
        preview.Assets.AdoptImportedScene(unpaired);
        preview.Update(null,null);
        Capture("nord-nif-appearance");
        preview.Assets.AdoptImportedScene(preset);
        foreach(var p in preset.Parts)p.Hidden=false;
        preview.Update(null,null);
        Capture("nord-preset-appearance");

        var erin = FaceScene.Load(erinNif,erinRoot);
        var lash=erin.Parts.Single(p=>p.Name.Contains("eyelash",StringComparison.OrdinalIgnoreCase));
        var brow=erin.Parts.Single(p=>p.Name.Contains("brow",StringComparison.OrdinalIgnoreCase));
        preview.Assets.AdoptImportedScene(erin);
        preview.Update(null,null);
        Capture("erin-nif-appearance");
        foreach(var part in new[]{lash,brow})
        {
            if(part.Lighting.Type==6||part.Diffuse==null)
                throw new InvalidOperationException("This sample should use its own textured color: "+part.Name);
            string name=part==lash?"lash":"brow";
            foreach(var other in erin.Parts)other.Hidden=other!=part;
            var original=Capture("erin-"+name+"-dds");
            FaceTint.ApplyHair(erin,0xFF0050);
            preview.RenderSurface.SetHair(false);
            var after=Capture("erin-"+name+"-dds-hair-hidden");
            part.Hidden=true;
            var empty=Capture("erin-"+name+"-hidden");
            preview.RenderSurface.SetHair(true);
            if(!original.SequenceEqual(after) || original.SequenceEqual(empty))
                throw new InvalidOperationException("The visible Erin DDS material changed with HairTint or hair visibility: "+part.Name);
        }
        Console.WriteLine("PASS GPU hair and brow tint for Nord preset, paired and standalone NIF; Erin brows and lashes preserve their own visible DDS");

        byte[] Capture(string name)
        {
            string path=Path.Combine(directory,name+".png");
            preview.RenderSurface.CapturePng(path);
            return File.ReadAllBytes(path);
        }
    }

    static void CheckHeadPartRecovery(FacePreview preview,string directory,string slot,string root,string nif,FaceScene baseline)
    {
        var knownHead=baseline.Parts.Single(p=>p.HeadPartType==1);
        string fixture=Path.Combine(root,"meshes",knownHead.LogicalModel);
        Directory.CreateDirectory(Path.GetDirectoryName(fixture)!);
        File.Copy(knownHead.Source,fixture,true);
        var context=new ImportContext{AcceptDeclaredTopology=true};
        var partial=RaceMenuImport.Load(slot,root,context:context);
        if(partial.Scene.Parts.Any(p=>p.HeadPartType is 2 or 3 or 6) ||
           !partial.Messages.Any(line=>line.Contains("stream 99")))
            throw new InvalidOperationException("Missing-eye, hair and brow fixtures did not reproduce the partial import.");
        var exportOnly=FaceScene.Load(nif,root,partial.Scene.Resources);
        var candidate=AutomaticFaceImport.InspectScenes(partial.Scene,exportOnly,nif);
        if(!candidate.Compatible)throw new InvalidOperationException("Other missing parts prevented pairing.");
        var restored=RaceMenuImport.Load(slot,root,true,nif,context).Scene;
        var head=restored.Parts.Single(p=>p.HeadPartType==1);
        var exportHead=exportOnly.Parts.Single(p=>p.Lighting.Type==4);
        if(!Matrix4x4.Invert(head.PreviewTransform,out var headInverse) ||
           !Matrix4x4.Invert(exportHead.ExportPreviewBind??exportHead.ToHead,out var exportInverse))
            throw new InvalidOperationException("Invalid recovery anchor.");
        foreach(uint type in new uint[]{2,3,6})
        {
            var part=restored.Parts.Single(p=>p.HeadPartType==type);
            var original=exportOnly.Parts.Single(p=>p.Name==part.Name);
            var exportBind=original.ExportPreviewBind??original.ToHead;
            if(part.Diffuse==null||part.Lighting!=original.Lighting||
               !part.Reference.SequenceEqual(original.Reference)||
               part.Reference.Any(v=>Vector3.Distance(
                Vector3.Transform(v,part.PreviewTransform*headInverse),Vector3.Transform(v,exportBind*exportInverse))>.002f))
                throw new InvalidOperationException("Recovered HeadPart did not retain its Export Head mesh/material/placement: "+part.Name);
        }
        preview.Assets.AdoptImportedScene(restored);
        preview.Update(null,null);
        var surface=preview.RenderSurface;
        string complete=Path.Combine(directory,"amb-recovered-headparts.png");
        surface.CapturePng(complete);
        foreach(uint type in new uint[]{2,3,6})
        {
            var part=restored.Parts.Single(p=>p.HeadPartType==type);
            part.Hidden=true;
            string hidden=Path.Combine(directory,$"amb-hidden-{type}.png");
            surface.CapturePng(hidden);
            part.Hidden=false;
            if(File.ReadAllBytes(complete).SequenceEqual(File.ReadAllBytes(hidden)))
                throw new InvalidOperationException("Recovered HeadPart did not draw visible pixels: "+part.Name);
        }

        string headPath=partial.Scene.Parts.Single(p=>p.HeadPartType==1).Source;
        if(!headPath.StartsWith(Path.GetFullPath(root)+Path.DirectorySeparatorChar,StringComparison.OrdinalIgnoreCase))
            throw new InvalidOperationException("Principal head fixture is outside the isolated resource root.");
        string backup=headPath+".test-fixture";
        File.Move(headPath,backup);
        try
        {
            var headless=RaceMenuImport.Load(slot,root,context:context).Scene;
            var headCandidate=AutomaticFaceImport.InspectScenes(headless,exportOnly,nif);
            if(headless.Parts.Any(p=>p.HeadPartType==1) || !headCandidate.Compatible || headCandidate.Equivalent)
                throw new InvalidOperationException("Missing principal head did not require a confirmed pairing.");
            var noConsent=AutomaticFaceImport.Prepare(slot,root,context);
            if(noConsent.Result.Scene.Parts.Any(p=>p.HeadPartType==1))
                throw new InvalidOperationException("Missing principal head was guessed without a pairing.");
            var headRestored=RaceMenuImport.Load(slot,root,true,nif,context).Scene;
            if(!headRestored.Parts.Single(p=>p.HeadPartType==1).Reference.SequenceEqual(exportHead.Reference))
                throw new InvalidOperationException("Confirmed Export Head did not recover the principal mesh.");
        }
        finally{File.Move(backup,headPath);}
        Console.WriteLine("PASS GPU recovered eyes (unsupported stream fixture), hair and brows; missing principal requires confirmed Export Head");
    }

    static string HashArray<T>(T[] values) where T:unmanaged =>
        Convert.ToHexString(SHA256.HashData(System.Runtime.InteropServices.MemoryMarshal.AsBytes(values.AsSpan())));

    [System.Runtime.InteropServices.DllImport("user32")]
    static extern nint SendMessageW(nint hwnd,uint message,nint wParam,nint lParam);
}
