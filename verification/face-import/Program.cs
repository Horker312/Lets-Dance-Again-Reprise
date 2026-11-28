using System.IO;
using System.Text;
using System.Text.Json;
using System.Windows;
using System.Windows.Threading;
using FaceAssets;
using FacialStudio;

internal static partial class Program
{
    [STAThread]
    static int Main(string[] args)
    {
        if (args.Length == 2 && args[0] == "--amb-nif-audit") return CheckAmbNifFixture(args[1]);
        if (args.Length == 2 && args[0] == "--shared-preview-regression") return CheckSharedPreviewRegression(args[1]);
        if (args.Length > 0 && args[0] == "--resource-compat") return CheckResourceCompatibility(args[1..]);
        if (args.Length == 3 && args[0] == "--probe") return Probe(args[1], args[2]);
        var app = new Application { ShutdownMode = ShutdownMode.OnExplicitShutdown };
        SynchronizationContext.SetSynchronizationContext(new DispatcherSynchronizationContext(Dispatcher.CurrentDispatcher));
        var task = args[0] switch {
            "--preset-render" => CheckPresetRender(args[1],args[2],args[3],args.ElementAtOrDefault(4)),
            "--preset-compare" => ComparePresetExport(args[1],args[2],args[3],args[4]),
            "--generated-eye-export" => CheckGeneratedEyeExport(args[1],args[2],args[3],args[4]),
            "--eye-material" => CheckEyeMaterial(args[1],args[2],args[3],args[4]),
            "--race-defaults" => CheckActualRaceDefaults(args[1],args[2]),
            "--erin-extra-tint" => CheckSavedErinTint(args[1],args[2]),
            "--erin-slider-case" => CheckErinSliderCase(args[1],args[2]),
            "--erin-placement" => CheckErinPlacement(args[1],args[2],args[3]),
            "--erin-set" => CheckSavedErinSet(args[1],args[2],args[3]),
            "--kumaly" => CheckErinComplexion(args[1],args[2]),
            "--orca" => CheckCompositeExport(args[1..]),
            "--assembly-smoke" => CheckFaceAssembly(args[1..]),
            "--gpu" => RunGpu(args[1..]),
            "--gpu-8k" => CheckHighResolutionGpu(args[1],args[2],args[3]),
            "--amb-gpu-audit" => CheckAmbGpuAudit(args[1],args[2],args[3]),
            _ => Run(Path.GetFullPath(args[0]), Path.GetFullPath(args[1]), args.Length > 2 ? args[2] : null)
        };
        var frame = new DispatcherFrame();
        task.GetAwaiter().OnCompleted(() => frame.Continue = false);
        Dispatcher.PushFrame(frame);
        try { task.GetAwaiter().GetResult(); return 0; }
        catch (Exception error) { Console.Error.WriteLine(error); return 1; }
        finally { app.Shutdown(); }
    }

    static int Probe(string slot, string data)
    {
        var result = RaceMenuImport.Load(slot, data, context: new ImportContext {
            AcceptDeclaredTopology = true, AllowUnprovenGeneratedIds = false
        });
        var scene = result.Scene;
        var geometry = JsonSerializer.SerializeToUtf8Bytes(scene.Parts.Select(p => new {
            p.Name, p.HeadPartType, vertices = p.Reference.Select(v => new[] {v.X,v.Y,v.Z}), p.Indices
        }));
        Console.WriteLine($"PARTS={scene.Parts.Count} HEAD={scene.Parts.Count(p=>p.HeadPartType==1)} CUSTOM={result.MorphsApplied} SCULPT={result.SculptVertices} SHA256={Convert.ToHexString(System.Security.Cryptography.SHA256.HashData(geometry))}");
        return scene.Parts.Any(p=>p.HeadPartType==1) ? 0 : 1;
    }

    static async Task Run(string fixture, string workspace, string? incompatible)
    {
        void Check(bool success, string label)
        {
            if (!success) throw new InvalidOperationException(label);
            Console.WriteLine("PASS " + label);
        }
        string root = Path.Combine(workspace, Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(Path.Combine(root, "meshes"));
        FaceAssociations.StorePath = Path.Combine(root, "face-associations.json");
        L.SettingsPath = Path.Combine(root, "language.json");
        string mesh = Path.Combine(root, "meshes", "head.nif");
        File.Copy(fixture, mesh);
        string slot = Path.Combine(root, "test.jslot");
        string incomplete = Path.Combine(root, "bad.facecapture");
        string manifest = Path.Combine(root, "meshes", "head.facecapture");
        string tri = Path.Combine(root, "single.tri");

        using (var plugin = File.Create(Path.Combine(root, "TestRace.esp")))
        using (var writer = new BinaryWriter(plugin))
        {
            void Record(string tag, uint id, params (string, byte[])[] fields)
            {
                writer.Write(Encoding.ASCII.GetBytes(tag));
                writer.Write(fields.Sum(f => f.Item2.Length + 6));
                writer.Write(0); writer.Write(id); writer.Write(0L);
                foreach (var (name, bytes) in fields)
                {
                    writer.Write(Encoding.ASCII.GetBytes(name));
                    writer.Write((ushort)bytes.Length);
                    writer.Write(bytes);
                }
            }
            Record("TES4", 0);
            Record("HDPT", 0x800, ("PNAM", BitConverter.GetBytes(1)), ("MODL", Encoding.ASCII.GetBytes("head.nif\0")),
                ("NAM0", BitConverter.GetBytes(1)), ("NAM1", Encoding.ASCII.GetBytes("head.tri\0")),
                ("NAM0", BitConverter.GetBytes(2)), ("NAM1", Encoding.ASCII.GetBytes("head.tri\0")));
            Record("HDPT", 0x801, ("PNAM", BitConverter.GetBytes(2)), ("MODL", Encoding.ASCII.GetBytes("head.nif\0")));
        }

        void Slot(params string[] ids) => File.WriteAllText(slot, JsonSerializer.Serialize(new {
            version = new { formatVersion = 3, signature = 1163086675u },
            headParts = ids.Select(id => new { formIdentifier = id })
        }));

        var panel = new FacePreview();
        Slot("TestRace.esp|800");
        var normal = await panel.ImportRaceMenuAsync(slot, root);
        Check(normal && panel.Assets.Scene!.Parts.Any(p => p.HeadPartType == 1), "1,7: valid jslot imports usable face geometry without a capture");
        Slot("TestRace.esp|801", "TestRace.esp|802");
        Check(await panel.ImportRaceMenuAsync(slot, root) && panel.Assets.Scene!.Parts.All(p => p.HeadPartType == 2),
            "2,5: declared custom-plugin part survives missing face HDPT and missing DDS");
        var old = panel.Assets.Scene;
        Slot("TestRace.esp|802");
        Check(!await panel.ImportRaceMenuAsync(slot, root) && ReferenceEquals(old, panel.Assets.Scene),
            "3,6: no usable meshes leaves previous scene intact");
        panel.Assets.LoadNif(mesh);
        Check(panel.Assets.Scene!.Parts.Count > 0, "3: manual NIF still loads after automatic failure");
        old = panel.Assets.Scene;
        File.WriteAllText(incomplete, "{\"Version\":1}");
        Check(!await panel.ImportGameFaceAsync(incomplete) && ReferenceEquals(old, panel.Assets.Scene),
            "4,6: incomplete capture fails without replacing the preview");
        File.WriteAllText(slot, "{");
        Check(!await panel.ImportRaceMenuAsync(slot, root) && ReferenceEquals(old, panel.Assets.Scene),
            "6: corrupt jslot leaves the previous scene intact");

        GameFaceCapture.Seal(mesh, manifest);
        Check(await panel.ImportGameFaceAsync(manifest) && panel.Assets.Scene!.ExportedNifPath == mesh &&
            panel.Assets.Scene.Parts.All(p => p.Tri == null), "game export handoff preserves geometry without reapplying TRI or Sculpt");
        old = panel.Assets.Scene;
        var editedManifest=System.Text.Json.Nodes.JsonNode.Parse(File.ReadAllText(manifest))!.AsObject();
        editedManifest["Sha256"]=new string('0',64);
        File.WriteAllText(manifest,editedManifest.ToJsonString());
        Check(await panel.ImportGameFaceAsync(manifest) && panel.Assets.Scene!.Warnings.Any(w=>w.Contains("differs from saved manifest")),
            "valid capture with stale manifest hash loads with a warning");
        old=panel.Assets.Scene;

        using (var stream = File.Create(tri))
        using (var writer = new BinaryWriter(stream))
        {
            writer.Write(Encoding.ASCII.GetBytes("FRTRI003"));
            foreach (int count in new[] {3,1,0,0,0,0,0,0,0,0}) writer.Write(count);
            writer.Write(new byte[16]);
            for (int i = 0; i < 9; i++) writer.Write((float)i);
            writer.Write(0); writer.Write(1); writer.Write(2);
        }
        var parsed = TriFace.Read(tri);
        var scene = new FaceScene();
        var part = new FacePart { Reference = [new(1,1,1),new(2,2,2),new(3,3,3)], Indices = [0,1,2] };
        scene.AttachTri(part, parsed, confirmSculpt:true);
        Check(part.Tri != null, "manual TRI with explicitly confirmed indexed correspondence binds");
        part.Indices = [0,1,1];
        try { scene.AttachTri(part, parsed, confirmSculpt:true); throw new Exception("Invalid topology accepted"); }
        catch (InvalidDataException) { Console.WriteLine("PASS wrong indexed topology rejected even with confirmation"); }

        Slot("TestRace.esp|800");
        var pending = panel.ImportRaceMenuAsync(slot, root);
        panel.CancelImport();
        Check(!await pending && ReferenceEquals(old, panel.Assets.Scene), "cancelled preparation leaves previous preview intact");
        Check(await panel.ImportRaceMenuAsync(slot, root), "retry after cancellation opens the normal preset");
        var expression = new FacialPresets.Preset { Name="Test expression" };
        var clip = new FacialPresets.FacialClip { Keys=[new() { State=expression }] };
        string presetPath=Path.Combine(root,"test.fac"), clipPath=Path.Combine(root,"clip.json");
        FacialPresets.PresetFile.Save(presetPath,expression);
        FacialPresets.FacialClipFile.Save(clipPath,clip);
        Check(FacialPresets.PresetFile.Load(presetPath).Id==expression.Id &&
            FacialPresets.FacialClipFile.Load(clipPath).Evaluate(0).Name==expression.Name, "preset and clip save/load works without a capture");
        File.Copy(fixture, mesh, true);
        var originalFace = FaceScene.Load(mesh);
        var reference = originalFace.Parts.MaxBy(p => p.Reference.Length)!;
        byte[] expressionTri = WriteTri(reference, reference.Indices, ("DialogueAnger", 25), ("TestExpression", 50));
        string archive = Path.Combine(root, "Skyrim - Meshes0.bsa");
        WriteBsa(archive, "meshes/head.tri", expressionTri, 1);
        var texturedPart = originalFace.Parts.First(p => p.TextureReference.EndsWith(".dds",StringComparison.OrdinalIgnoreCase));
        string texture = texturedPart.TextureReference.Replace('\\','/').ToLowerInvariant();
        if(!texture.StartsWith("textures/")) texture = "textures/" + texture;
        string textureArchive = Path.Combine(root,"Skyrim - Textures0.bsa");
        byte[] textureData = WriteDds();
        WriteBsa(textureArchive, texture, textureData, 2);
        var archived = GameFaceCapture.Load(mesh, root);
        Check(archived.Parts.Any(p => p.Tri?.Morphs.ContainsKey("TestExpression")==true) &&
            archived.Resources!.Origins.Any(o => o.Archive == archive && o.Logical == "meshes/head.tri"),
            "1,3: a BSA-only TRI is found with its source recorded and attached");
        var archivedHead = archived.Parts.Single(p=>p.Name==texturedPart.Name);
        Check(archivedHead.Diffuse is { PixelWidth: 1, PixelHeight: 1 } &&
            archived.Resources!.Origins.Any(o=>o.Archive==textureArchive && o.Logical.Equals(texture,StringComparison.OrdinalIgnoreCase)),
            "1: BSA-only DDS is decoded and its origin is reported");
        string profile = Path.Combine(root,"archived.facepreview.json");
        var savedAssets = new FaceAssetPanel(_=>{});
        savedAssets.AdoptImportedScene(archived);
        savedAssets.SaveProfile(profile);
        var reloadedAssets = new FaceAssetPanel(_=>{});
        reloadedAssets.LoadProfile(profile);
        Check(reloadedAssets.Scene?.Resources?.Origins.Any(o=>o.Logical=="meshes/head.tri"&&o.Archive==archive)==true,
            "1,3: re-opening a saved NIF face setup resolves archived resources again");
        CheckMorphs(reloadedAssets.Scene!, "reopened NIF face setup");
        string looseTexture = Path.Combine(root,texture.Replace('/',Path.DirectorySeparatorChar));
        Directory.CreateDirectory(Path.GetDirectoryName(looseTexture)!);
        File.WriteAllBytes(looseTexture,textureData);

        string declared = Path.Combine(root, "meshes", "head.tri");
        File.WriteAllBytes(declared, expressionTri);
        string extension = Path.Combine(root, "meshes", "head_Extra.tri");
        File.WriteAllBytes(extension, WriteTri(reference, reference.Indices, ("DialogueAnger", 13)));
        var loose = GameFaceCapture.Load(mesh, root);
        Check(loose.Resources!.Origins.Any(o => o.Selected == declared && o.Archive == null),
            "1: the visible loose TRI wins over the identical BSA path");
        Check(loose.Resources!.Origins.Any(o => o.Selected.Equals(looseTexture,StringComparison.OrdinalIgnoreCase) && o.Archive == null),
            "1: the visible loose DDS wins over the identical BSA path");
        Check(loose.Warnings.Any(w=>w.Contains("TRI rejected:")&&w.Contains("head_Extra.tri")),
            "3: a conflicting extension does not replace the valid base TRI");
        CheckMorphs(loose, "standalone NIF");
        var wrongIndices = (int[])reference.Indices.Clone();
        wrongIndices[0] = (wrongIndices[0] + 1) % reference.Reference.Length;
        File.WriteAllBytes(extension, WriteTri(reference, wrongIndices, ("NotCompatible", 30)));
        var wrongTri = GameFaceCapture.Load(mesh, root);
        Check(wrongTri.Warnings.Any(w=>w.Contains("no unique indexed/reference match")&&w.Contains("head_Extra.tri")),
            "3: equal vertex count with different indexed topology is rejected");
        File.Delete(extension);

        string chosen = Path.Combine(root, "chosen.nif");
        File.Copy(mesh, chosen);
        File.WriteAllText(slot,JsonSerializer.Serialize(new {
            version = new { formatVersion = 3, signature = 1163086675u },
            headParts = new[] { new { formIdentifier = "TestRace.esp|800" } },
            morphs = new { sculptDivisor = 10000, sculpt = new[] { new {
                host = "head.tri", vertices = reference.Reference.Length, data = new[] { new[] { 0, 10000, 0, 0 } }
            }}}
        }));
        var sculpted = RaceMenuImport.Load(slot,root);
        Check(sculpted.SculptVertices==1 &&
            System.Numerics.Vector3.Distance(sculpted.Scene.Parts.Single(p=>p.Name==reference.Name).Reference[0],
                reference.Reference[0]) > .99, "3: the base jslot fixture actually applies a Sculpt offset");
        Check(await panel.ImportRaceMenuAsync(slot,root,selectedExport:chosen) && panel.Assets.Scene!.ExportedNifPath == chosen,
            "2: the explicitly selected compatible NIF becomes the preview");
        var paired = panel.Assets.Scene!;
        Check((WorldPoint(paired.Parts.Single(p=>p.Name==reference.Name)) -
            WorldPoint(reference)).Length() < .0001, "3: paired geometry is the baked NIF surface without another Sculpt offset");
        CheckMorphs(paired, "paired jslot and NIF");
        string association = File.ReadAllText(FaceAssociations.StorePath);
        string manualTri = Path.Combine(root,"manual-expression.tri");
        File.WriteAllBytes(manualTri,WriteTri(reference,reference.Indices,("ManualCustomExpression",45)));
        panel.Assets.ConnectTri(paired.Parts.Single(p=>p.Name==reference.Name),manualTri);
        Check(await panel.ImportGameFaceAsync(chosen)&&panel.AvailableNames.Contains("ManualCustomExpression"),
            "same RaceMenu export carries a verified manual TRI");
        string carriedSetup=Path.Combine(root,"carried.facepreview.json");
        panel.Assets.SaveProfile(carriedSetup);
        var reloadedSetup=new FaceAssetPanel(_=>{});
        reloadedSetup.LoadProfile(carriedSetup);
        Check(reloadedSetup.Scene!.Parts.Any(p=>p.HasMorph("ManualCustomExpression")),
            "verified manual binding survives saving and reopening the game-face setup");
        File.WriteAllBytes(manualTri,WriteTri(reference,reference.Indices,("ChangedManualExpression",50)));
        Check(await panel.ImportGameFaceAsync(chosen)&&panel.Scene!.Parts.Count>0&&
              !panel.AvailableNames.Contains("ManualCustomExpression")&&panel.AvailableNames.Contains("ChangedManualExpression")&&
              panel.Scene.Warnings.Any(w=>w.Contains("attached TRI changed")),
            "edited manual TRI is reloaded without losing the face");
        async Task CheckFallback(string candidate, string label)
        {
            var previous=panel.Assets.Scene;
            Check(!await panel.ImportRaceMenuAsync(slot,root,selectedExport:candidate) &&
                ReferenceEquals(previous,panel.Assets.Scene) &&
                File.ReadAllText(FaceAssociations.StorePath) == association, label);
        }
        await CheckFallback(Path.Combine(root,"missing.nif"), "2: unavailable selected NIF preserves the previous preview");
        if(incompatible != null)
            await CheckFallback(incompatible, "2: different real export topology preserves the previous preview");
        string damaged = Path.Combine(root,"damaged.nif");
        File.WriteAllText(damaged,"invalid NIF");
        await CheckFallback(damaged, "2: damaged selected NIF preserves the previous preview");
        using (File.Open(chosen,FileMode.Open,FileAccess.Read,FileShare.None))
            await CheckFallback(chosen, "2: locked selected NIF preserves the previous preview");

        // Ordinary import must ignore a remembered Export even if the NIF
        // is nearby, previously selected, or has become unreadable.
        using (File.Open(chosen,FileMode.Open,FileAccess.Read,FileShare.None))
        {
            Check(await panel.ImportRaceMenuAsync(slot,root)&&panel.Assets.Scene!.ExportedNifPath==null&&
                panel.Assets.Scene.GeometryEquivalentExportPath==null&&
                File.ReadAllText(FaceAssociations.StorePath)==association,
                "Ordinary import ignores a locked remembered Export and does not rewrite associations");
        }
        // Fresh preset imports reset previous manual connections, even for the same file.
        string manualFolder=Path.Combine(root,"manual-reset-textures");
        Directory.CreateDirectory(manualFolder);
        string manualDds=Path.Combine(manualFolder,"manual.dds");
        File.WriteAllBytes(manualDds,textureData);
        void SetManualConnections()
        {
            var active=panel.Assets.Scene!;
            var resetPart=active.Parts.Single(p=>p.Name==reference.Name);
            panel.Assets.SetTextureFolder(manualFolder);
            active.SetTexture(resetPart,manualDds,true);
            panel.Assets.ConnectTri(resetPart,manualTri);
            Check(active.ManualTriCount>0 && resetPart.ManualTexturePath==manualDds &&
                panel.Assets.CaptureState().TextureRoot==manualFolder,"Manual reset fixture connected");
        }
        bool FreshConnections()
        {
            var state=panel.Assets.CaptureState();
            return state.Scene is {ManualTriCount:0,CustomTriSet:false} fresh &&
                fresh.Parts.All(p=>p.ManualTexturePath==null) && state.TextureRoot==null &&
                state.Bindings.Length==0 && (state.PendingBindings?.Length??0)==0 &&
                (state.PendingTextures?.Length??0)==0;
        }
        SetManualConnections();
        Check(await panel.ImportRaceMenuAsync(slot,root)&&FreshConnections(),
            "Reopening the same jslot resets manual TRI, DDS and texture folder");
        SetManualConnections();
        string otherSlot=Path.Combine(root,"another-reset.jslot");
        File.Copy(slot,otherSlot);
        Check(await panel.ImportRaceMenuAsync(otherSlot,root)&&FreshConnections(),
            "Opening another jslot does not carry the previous texture folder or manual bindings");
        SetManualConnections();
        var beforeSelection = panel.Assets.Scene;
        var beforeCancel=panel.Assets.CaptureState();
        Check(!await panel.ImportRaceMenuAsync(Path.Combine(root,"missing-reset.jslot"),root)&&
            ReferenceEquals(panel.Assets.Scene,beforeSelection)&&panel.Assets.CaptureState().TextureRoot==manualFolder&&
            beforeSelection!.ManualTriCount>0,"Failed fresh import retains manual connections");
        var cancelled=panel.ImportRaceMenuAsync(slot,root);
        panel.CancelImport();
        Check(!await cancelled&&ReferenceEquals(panel.Assets.Scene,beforeSelection)&&
            panel.Assets.CaptureState().TextureRoot==beforeCancel.TextureRoot&&
            beforeSelection!.ManualTriCount>0&&beforeSelection.Parts.Any(p=>p.ManualTexturePath==manualDds),
            "Cancellation preserves the preview and manual connections without a candidate selection dialog");
        var replaced=panel.ImportRaceMenuAsync(slot,root);
        var newRequest=panel.ImportGameFaceAsync(mesh);
        Check(!await replaced&&await newRequest&&panel.Assets.Scene!.ExportedNifPath==mesh,
            "A new explicit NIF request prevents a pending preset import from committing");

        File.Delete(declared);
        File.WriteAllText(archive,"bad archive");
        var badArchive = GameFaceCapture.Load(mesh, root);
        Check(badArchive.Parts.Count > 0 && badArchive.Warnings.Any(w => w.Contains("BSA index rejected")),
            "1: corrupt BSA is reported separately and valid geometry survives");
        File.Delete(archive);
        var missingTri = GameFaceCapture.Load(mesh, root);
        Check(missingTri.Parts.Count > 0 && missingTri.Parts.All(p=>p.Tri==null) &&
            missingTri.Warnings.All(w=>!w.Contains("BSA index rejected")),
            "1,3: absent TRI is optional and distinct from archive corruption");
        var failedRoot = GameFaceCapture.Load(mesh,Path.Combine(root,"missing-root"));
        Check(failedRoot.Parts.Count > 0 && failedRoot.Warnings.Any(w=>w.Contains("resource initialization failed")),
            "1: failed resource initialization leaves the NIF usable");
        var manualAssets=new FaceAssetPanel(_=>{});
        manualAssets.LoadNif(mesh);
        var manual=manualAssets.Scene!;
        var target=manual.Parts.Single(p=>p.Name==reference.Name);
        var rest=target.Reference.ToArray();
        string manualBase=Path.Combine(root,"manual-base.tri");
        string reordered=Path.Combine(root,"manual-reordered.tri");
        string changedShape=Path.Combine(root,"manual-shape.tri");
        string shorter=Path.Combine(root,"manual-shorter.tri");
        string longer=Path.Combine(root,"manual-longer.tri");
        string malformed=Path.Combine(root,"manual-invalid.tri");
        var reorderedIndices=reference.Indices.Chunk(3).Reverse().SelectMany(x=>x).ToArray();
        var shorterPart=new FacePart{Reference=reference.Reference.Take(3).ToArray()};
        var longerPart=new FacePart{Reference=[..reference.Reference,new(1,2,3)]};
        File.WriteAllBytes(manualBase,WriteTri(reference,reference.Indices,("ManualLayer",10)));
        File.WriteAllBytes(reordered,WriteTri(reference,reorderedIndices,("ManualLayer",10)));
        var modified=new FacePart{Reference=reference.Reference.Select(v=>v+new System.Numerics.Vector3(1,0,0)).ToArray()};
        File.WriteAllBytes(changedShape,WriteTri(modified,wrongIndices,("ManualLayer",20)));
        File.WriteAllBytes(shorter,WriteTri(shorterPart,[0,1,2],("ManualLayer",30)));
        File.WriteAllBytes(longer,WriteTri(longerPart,[0,1,2],("ManualLayer",40)));
        File.WriteAllText(malformed,"invalid");
        var manualPose=new FacialPresets.Preset();
        manualPose.Channels["emotion"].Morphs.Add(new(){Backend="MFEE",Name="ManualLayer",Id="manuallayer",Strength=100});
        float Sweep(FaceScene scene,FacePart part){scene.Apply(manualPose);return part.Positions[0].X-part.Reference[0].X;}
        manualAssets.ConnectTri(target,manualBase);
        Check(Math.Abs(Sweep(manual,target)-.2)<.0001,"manual standard TRI connects");
        manualAssets.ConnectTri(target,reordered);
        Check(Math.Abs(Sweep(manual,target)-.2)<.0001,"triangle array order accepted; identical morph applied once");
        manualAssets.ConnectTri(target,changedShape);
        Check(Math.Abs(Sweep(manual,target)-.4)<.0001,"different topology and reference accepted; newest named morph wins");
        manualAssets.ConnectTri(target,shorter);
        Check(Math.Abs(Sweep(manual,target)-.6)<.0001&&target.Positions.AsSpan(3).SequenceEqual(rest.AsSpan(3)),
            "shorter TRI applies shared indices only");
        manualAssets.ConnectTri(target,longer);
        Check(Math.Abs(Sweep(manual,target)-.8)<.0001&&target.Reference.SequenceEqual(rest)&&target.Indices.SequenceEqual(reference.Indices),
            "longer TRI skips excess indices and preserves mesh geometry");
        try{manualAssets.ConnectTri(target,malformed);throw new Exception("Malformed manual TRI was accepted");}
        catch(InvalidDataException){Check(Math.Abs(Sweep(manual,target)-.8)<.0001,"malformed manual TRI preserves current layer");}
        string profileLayers=Path.Combine(root,"layers.facepreview.json");
        manualAssets.SaveProfile(profileLayers);
        manualAssets.LoadProfile(profileLayers);
        manual=manualAssets.Scene!;
        target=manual.Parts.Single(p=>p.Name==reference.Name);
        Check(Math.Abs(Sweep(manual,target)-.8)<.0001,"manual TRI layers and priority survive save/reopen");
        var rebound=FaceAssetPanel.PrepareReconnection(FaceScene.Load(mesh),manualAssets.CaptureState(),new ImportContext());
        Check(Math.Abs(Sweep(rebound.Scene!,rebound.Scene!.Parts.Single(p=>p.Name==reference.Name))-.8)<.0001,
            "manual TRI restores through resource reconnection");
        Check(manualAssets.DisconnectTri(target,longer)&&Math.Abs(Sweep(manual,target)-.6)<.0001,
            "disconnect restores the previous named morph");

        string setFolder=Path.Combine(root,"manual-tri-set");
        string extraFolder=Path.Combine(setFolder,"nested");
        Directory.CreateDirectory(extraFolder);
        string setBase=Path.Combine(setFolder,"custom.tri");
        string setExtra=Path.Combine(extraFolder,"custom_Extra.tri");
        string setSs=Path.Combine(setFolder,"custom_SS.tri");
        File.WriteAllBytes(setBase,WriteTri(reference,reference.Indices,("ManualLayer",10)));
        File.WriteAllBytes(setExtra,WriteTri(reference,reorderedIndices,("ManualLayer",20)));
        File.WriteAllBytes(setSs,WriteTri(reference,reference.Indices,("ManualLayer",30)));
        File.WriteAllBytes(Path.Combine(setFolder,"wrong.tri"),WriteTri(reference,wrongIndices,("ManualLayer",40)));
        File.WriteAllText(Path.Combine(setFolder,"broken.tri"),"invalid");
        var setAssets=new FaceAssetPanel(_=>{});
        setAssets.LoadNif(mesh);
        var setScene=setAssets.Scene!;
        var setTarget=setScene.Parts.Single(p=>p.Name==reference.Name);
        setScene.AttachTri(setTarget,TriFace.Read(manualBase));
        var setResult=await setAssets.ConnectTriSetAsync(setFolder);
        Check(setResult.Connected==3&&setResult.Skipped==2&&setScene.CustomTriSet&&
            setTarget.Reference.SequenceEqual(rest)&&Math.Abs(Sweep(setScene,setTarget)-.6)<.0001,
            "direct NIF TRI folder: indexed topology, nested Extra, deterministic SS priority and safe skips");
        string setProfile=Path.Combine(root,"custom-set.facepreview.json");
        setAssets.SaveProfile(setProfile);
        setAssets.LoadProfile(setProfile);
        var reloadedSet=setAssets.Scene!;
        var reloadedPart=reloadedSet.Parts.Single(p=>p.Name==reference.Name);
        Check(reloadedSet.CustomTriSet&&Math.Abs(Sweep(reloadedSet,reloadedPart)-.6)<.0001,
            "optional face settings preserve custom TRI set mode");

        string relocation=Path.Combine(root,"relocation-"+Guid.NewGuid().ToString("N"));
        string originalAssets=Path.Combine(relocation,"original");
        string profileFolder=Path.Combine(relocation,"profiles");
        Directory.CreateDirectory(originalAssets);
        Directory.CreateDirectory(profileFolder);
        string savedNif=Path.Combine(originalAssets,"face.nif");
        string savedTri=Path.Combine(originalAssets,"expression.tri");
        string savedDds=Path.Combine(originalAssets,"face.dds");
        File.Copy(mesh,savedNif);
        File.Copy(setSs,savedTri);
        File.WriteAllBytes(savedDds,WriteDds());
        var relocatedAssets=new FaceAssetPanel(_=>{});
        relocatedAssets.LoadNif(savedNif);
        var savedScene=relocatedAssets.Scene!;
        var savedPart=savedScene.Parts.Single(p=>p.Name==reference.Name);
        relocatedAssets.ConnectTri(savedPart,savedTri);
        savedScene.SetTexture(savedPart,savedDds,true);
        string relocatedProfile=Path.Combine(profileFolder,"moved.facepreview.json");
        relocatedAssets.SaveProfile(relocatedProfile);
        byte[] profileBytes=File.ReadAllBytes(relocatedProfile);
        string nearby=Path.Combine(profileFolder,"moved-assets");
        Directory.Move(originalAssets,nearby);
        File.WriteAllText(Path.Combine(profileFolder,"face.nif"),"wrong file with the same name");
        relocatedAssets.LoadProfile(relocatedProfile);
        var reopened=relocatedAssets.Scene!.Parts.Single(p=>p.Name==reference.Name);
        Check(reopened.Source==Path.Combine(nearby,"face.nif")&&reopened.ManualTexturePath==Path.Combine(nearby,"face.dds")&&
            reopened.HasMorph("ManualLayer")&&File.ReadAllBytes(relocatedProfile).SequenceEqual(profileBytes),
            "moved NIF/TRI/DDS reconnect by hash near the profile and ignore a false filename match");
        string elsewhere=Path.Combine(relocation,"elsewhere");
        Directory.Move(nearby,elsewhere);
        string oldProfile=Path.Combine(profileFolder,"legacy.facepreview.json");
        var legacy=System.Text.Json.Nodes.JsonNode.Parse(profileBytes)!.AsObject();
        legacy.Remove("AssetHashes");
        File.WriteAllText(oldProfile,legacy.ToJsonString());
        relocatedAssets.LoadProfile(oldProfile,elsewhere);
        reopened=relocatedAssets.Scene!.Parts.Single(p=>p.Name==reference.Name);
        Check(reopened.Source==Path.Combine(elsewhere,"face.nif")&&reopened.ManualTexturePath==Path.Combine(elsewhere,"face.dds")&&
            reopened.HasMorph("ManualLayer"),"legacy face settings recover moved files from an explicitly selected folder");
        File.Move(Path.Combine(elsewhere,"expression.tri"),Path.Combine(elsewhere,"expression.bak"));
        relocatedAssets.LoadProfile(relocatedProfile,elsewhere);
        Check(relocatedAssets.Scene!.Parts.Count>0&&relocatedAssets.CaptureState().Bindings.Length==0,
            "missing TRI leaves the relocated NIF available");

        string sculptRoot=Path.Combine(root,"sculpt");
        Directory.CreateDirectory(Path.Combine(sculptRoot,"meshes"));
        string sculptSlot=Path.Combine(sculptRoot,"sculpt.jslot");
        Directory.CreateDirectory(Path.Combine(sculptRoot,"meshes","FaceParts"));
        var browRef=incompatible==null?null:FaceScene.Load(incompatible).Parts.MaxBy(p=>p.Reference.Length);
        File.Copy(mesh,Path.Combine(sculptRoot,"meshes","main.nif"));
        File.WriteAllBytes(Path.Combine(sculptRoot,"meshes","FaceParts","main.tri"),expressionTri);
        if(browRef!=null){
            File.Copy(incompatible!,Path.Combine(sculptRoot,"meshes","brows.nif"));
            File.WriteAllBytes(Path.Combine(sculptRoot,"meshes","FaceParts","brows.tri"),WriteTri(browRef,browRef.Indices));
        }
        using(var file=File.Create(Path.Combine(sculptRoot,"SculptFixture.esp")))
        using(var binary=new BinaryWriter(file)){
            WriteRecord("TES4",0);
            WriteRecord("HDPT",0x800,("PNAM",BitConverter.GetBytes(1)),("DATA",new byte[]{4}),("RNAM",BitConverter.GetBytes(0x802)),("MODL",Encoding.ASCII.GetBytes("main.nif\0")),
                ("NAM0",BitConverter.GetBytes(2)),("NAM1",Encoding.ASCII.GetBytes("FaceParts\\main.tri\0")),
                ("NAM0",BitConverter.GetBytes(0)),("NAM1",Encoding.ASCII.GetBytes("FaceParts\\race.tri\0")));
            WriteRecord("HDPT",0x801,("PNAM",BitConverter.GetBytes(6)),("MODL",Encoding.ASCII.GetBytes("brows.nif\0")),
                ("NAM0",BitConverter.GetBytes(1)),("NAM1",Encoding.ASCII.GetBytes("FaceParts\\brows.tri\0")));
            WriteRecord("FLST",0x802,("LNAM",BitConverter.GetBytes(0x803)),("LNAM",BitConverter.GetBytes(0x804)));
            var raceData=new byte[164];raceData[32]=1;
            WriteRecord("RACE",0x803,("EDID",Encoding.ASCII.GetBytes("TestDeclaredRace\0")),("DATA",raceData));
            WriteRecord("RACE",0x804,("EDID",Encoding.ASCII.GetBytes("QuestOnlyRace\0")),("DATA",new byte[164]),("NAM8",BitConverter.GetBytes(0x803)));
            WriteRecord("RACE",0x805,("EDID",Encoding.ASCII.GetBytes("OtherRace\0")),("DATA",raceData));
            void WriteRecord(string tag,uint id,params (string Tag,byte[] Bytes)[] fields){
                binary.Write(Encoding.ASCII.GetBytes(tag));binary.Write(fields.Sum(f=>f.Bytes.Length+6));
                binary.Write(0);binary.Write(id);binary.Write(0L);
                foreach(var (field,bytes) in fields){binary.Write(Encoding.ASCII.GetBytes(field));binary.Write((ushort)bytes.Length);binary.Write(bytes);}
            }
        }
        var sculptFile=new {version=new {formatVersion=3,signature=1163086675u},
            headParts=new[]{new {formIdentifier="SculptFixture.esp|800"},new {formIdentifier="SculptFixture.esp|801"}},
            morphs=new { sculptDivisor=10000, sculpt=new object[]{
                new {host="FACEPARTS\\MAIN.TRI",vertices=reference.Reference.Length,data=new int[][]{[0,10000,0,0],[3,10000,0,0],[3,20000,0,0]}},
                new {host="faceparts/main.tri",vertices=reference.Reference.Length,data=new int[][]{[0,10000,0,0],[1,20000,0,0]}},
                new {host="faceparts/main.tri",vertices=reference.Reference.Length,data=new int[][]{[0,90000,0,0],[-1,10000,0,0],[2,10000,0,0],[5,10000]}},
                new {host="faceparts/brows.tri",vertices=0,data=new int[][]{[0,30000,0,0]}},
                new {host="faceparts/main.tri",vertices=1,data=new int[][]{[0,50000,0,0]}}
            } }};
        File.WriteAllText(sculptSlot,JsonSerializer.Serialize(sculptFile));
        var recovered=RaceMenuImport.Load(sculptSlot,sculptRoot);
        Check(recovered.Messages.Any(m=>m.EndsWith("sole valid race: TestDeclaredRace")),
            "HeadPart FLST resolves the sole real RACE registration context");
        var first=recovered.Scene.Parts.Single(p=>p.HeadPartType==1&&p.Name==reference.Name);
        var second=browRef==null?null:recovered.Scene.Parts.Single(p=>p.HeadPartType==6&&p.Name==browRef.Name);
        bool Delta(FacePart p,int i,float value)=>Math.Abs(p.Reference[i].X-reference.Reference[i].X-value)<.0001;
        Check(Delta(first,0,1)&&Delta(first,1,2)&&Delta(first,2,1)&&Delta(first,3,2)&&Delta(first,5,0)&&recovered.SculptVertices==(second==null?4:5),
            "Sculpt merges normalized repeated hosts, preserves distinct vertices and separates other HeadParts");
        if(second!=null)Check(Math.Abs(second.Reference[0].X-browRef!.Reference[0].X-3)<.0001&&second.Reference[1]==browRef.Reference[1],"Sculpt uses the declared expression TRI when chargen and saved host count are absent");
        Check(recovered.Messages.Any(m=>m.Contains($"records=5; logical hosts=2; applied vertices={recovered.SculptVertices}; identical rows skipped=1; conflicts=2; invalid blocks/rows skipped=2")),
            "Sculpt conflicts, duplicates and invalid rows are counted");
        var legacySculpt=System.Text.Json.Nodes.JsonNode.Parse(JsonSerializer.Serialize(sculptFile))!;
        legacySculpt["morphs"]!.AsObject().Remove("sculptDivisor");
        legacySculpt["morphs"]!["sculpt"]=System.Text.Json.Nodes.JsonNode.Parse(
            JsonSerializer.Serialize(new[]{new{host="faceparts/main.tri",vertices=reference.Reference.Length,data=new[]{new[]{0,.625,0,0}}}}));
        legacySculpt["tintInfo"]=System.Text.Json.Nodes.JsonNode.Parse("""[{"index":"bad","color":0}]""");
        legacySculpt["actor"]=System.Text.Json.Nodes.JsonNode.Parse("""{"hairColor":"bad"}""");
        File.WriteAllText(sculptSlot,legacySculpt.ToJsonString());
        var legacyResult=RaceMenuImport.Load(sculptSlot,sculptRoot);
        Check(legacyResult.SculptVertices==1&&Delta(legacyResult.Scene.Parts.Single(p=>p.HeadPartType==1&&p.Name==reference.Name),0,.625f)&&
            legacyResult.Messages.Any(m=>m.StartsWith("Preset tint layer rejected:"))&&
            legacyResult.Messages.Any(m=>m.StartsWith("Preset hair color rejected:")),
            "RaceMenu raw float Sculpt survives unrelated invalid material fields");
        var registrations=Path.Combine(sculptRoot,"meshes","actors","character","facegenmorphs","SculptFixture.esp");
        Directory.CreateDirectory(registrations);
        File.WriteAllText(Path.Combine(registrations,"races.ini"),
            "OtherRace = wrong.ini\nTestDeclaredRace = correct.ini\n");
        File.WriteAllText(Path.Combine(registrations,"wrong.ini"),
            "[Female]\nTestSlider = 0, Slider, None, DialogueAnger\n");
        File.WriteAllText(Path.Combine(registrations,"correct.ini"),
            "[Female]\nTestSlider = 0, Slider, None, TestExpression\n");
        legacySculpt["morphs"]=System.Text.Json.Nodes.JsonNode.Parse(
            """{"custom":[{"name":"testSLIDER","value":1}]}""");
        File.WriteAllText(sculptSlot,legacySculpt.ToJsonString());
        var registered=RaceMenuImport.Load(sculptSlot,sculptRoot);
        Check(registered.Scene.EvaluatedRaceId=="SculptFixture.esp|000803"&&registered.Scene.PlayerRaces.Length==2&&
            registered.Messages.Any(m=>m.Contains("Non-playable or unverified race excluded")&&m.Contains("QuestOnlyRace")),
            "Automatic inference drops the quest race but exposes playable alternatives");
        var explicitRace=RaceMenuImport.Load(sculptSlot,sculptRoot,context:new ImportContext{SelectedRaceId="SculptFixture.esp|000805"});
        Check(explicitRace.Scene.SelectedRaceId=="SculptFixture.esp|000805"&&explicitRace.Scene.EvaluatedRaceId==explicitRace.Scene.SelectedRaceId&&
            explicitRace.Scene.Parts.Single(p=>p.HeadPartType==1&&p.Name==reference.Name).Reference[0]!=registered.Scene.Parts.Single(p=>p.HeadPartType==1&&p.Name==reference.Name).Reference[0],
            "Explicit playable race re-evaluates the selected registration");
        var raceProfile=Path.Combine(sculptRoot,"race.facepreview.json");
        var racePanel=new FaceAssetPanel(_=>{});racePanel.AdoptPresetScene(explicitRace.Scene);racePanel.SaveProfile(raceProfile);racePanel.LoadProfile(raceProfile);
        Check(racePanel.Scene?.SelectedRaceId==explicitRace.Scene.SelectedRaceId,"Explicit race survives face profile round trip");
        var registeredPart=registered.Scene.Parts.Single(p=>p.HeadPartType==1&&p.Name==reference.Name);
        var originalDelta=TriFace.Read(Path.Combine(sculptRoot,"meshes","FaceParts","main.tri")).Morphs["TestExpression"][0];
        var expectedVertex=reference.Reference[0]+new System.Numerics.Vector3((float)originalDelta.X,(float)originalDelta.Y,(float)originalDelta.Z);
        Check(registered.MorphsApplied==1&&registeredPart.Reference[0]==expectedVertex,
            "Slider names ignore case and only the resolved race's registration is applied");
        string extensions=Path.Combine(registrations,"..","morphs");
        Directory.CreateDirectory(extensions);
        File.WriteAllBytes(Path.Combine(extensions,"chargen-extra.tri"),WriteTri(reference,reference.Indices,("TestExpression",15)));
        File.WriteAllBytes(Path.Combine(extensions,"race-extra.tri"),WriteTri(reference,reference.Indices,("TestDeclaredRace",7)));
        File.WriteAllBytes(Path.Combine(sculptRoot,"meshes","FaceParts","race.tri"),WriteTri(reference,reference.Indices,("TestDeclaredRace",11)));
        File.WriteAllText(Path.Combine(registrations,"morphs.ini"),
            "extension = FaceParts\\main.tri, chargen-extra.tri, chargen-extra.tri\nextension = FaceParts\\race.tri, race-extra.tri\n");
        var stacked=RaceMenuImport.Load(sculptSlot,sculptRoot).Scene.Parts.Single(p=>p.HeadPartType==1&&p.Name==reference.Name);
        Check(Delta(stacked,0,1.66f),"Registered Race and Chargen TRI deltas add to their bases and each distinct extension loads once");
        legacySculpt["morphs"]=System.Text.Json.Nodes.JsonNode.Parse(
            """{"custom":[{"name":"TestSlider","value":1},{"name":"testSLIDER","value":0}]}""");
        File.WriteAllText(sculptSlot,legacySculpt.ToJsonString());
        var reset=RaceMenuImport.Load(sculptSlot,sculptRoot).Scene.Parts.Single(p=>p.HeadPartType==1&&p.Name==reference.Name);
        Check(Delta(reset,0,.36f),"A later saved value for the same case-insensitive slider replaces the previous value");
        panel.CloseImporter();

        void CheckMorphs(FaceScene source, string label)
        {
            source.Apply(null);
            var target = source.Parts.Single(p=>p.Tri?.Morphs.ContainsKey("TestExpression")==true);
            var rest = WorldPoint(target);
            foreach (var (backend, id, name, delta) in new[] {
                ("MFG","expression:0","DialogueAnger",.25), ("MFEE","test","TestExpression",.5)
            })
            {
                var pose = new FacialPresets.Preset();
                pose.Channels["emotion"].Morphs.Add(new() { Backend=backend, Id=id, Name=name, Strength=50 });
                source.Apply(pose);
                Check(Math.Abs((WorldPoint(target)-rest).Length() -
                    System.Numerics.Vector3.TransformNormal(new((float)delta,0,0),target.ToHead).Length()) < .0001,
                    $"3: {label} moves face vertices using {backend} at 50%");
                source.Apply(null);
            }
        }
    }

    static System.Numerics.Vector3 WorldPoint(FacePart p) => System.Numerics.Vector3.Transform(p.Positions[0],p.ToHead);

    static byte[] WriteTri(FacePart part, int[] indices, params (string Name, short Delta)[] morphs)
    {
        using var stream = new MemoryStream();
        using var writer = new BinaryWriter(stream);
        writer.Write(Encoding.ASCII.GetBytes("FRTRI003"));
        foreach (int count in new[] { part.Reference.Length,indices.Length/3,0,0,0,0,0,morphs.Length,0,0 }) writer.Write(count);
        writer.Write(new byte[16]);
        foreach(var v in part.Reference) { writer.Write(v.X); writer.Write(v.Y); writer.Write(v.Z); }
        foreach(int index in indices) writer.Write(index);
        foreach(var (name,delta) in morphs)
        {
            byte[] bytes = Encoding.ASCII.GetBytes(name);
            writer.Write(bytes.Length); writer.Write(bytes); writer.Write(.02f);
            for(int i=0; i<part.Reference.Length; i++) {
                writer.Write(i == 0 ? delta : (short)0);
                writer.Write((short)0); writer.Write((short)0);
            }
        }
        return stream.ToArray();
    }

    static byte[] WriteDds()
    {
        byte[] bytes = new byte[132];
        foreach (var (offset,value) in new (int,uint)[] {
            (0,0x20534444),(4,124),(8,0x100f),(12,1),(16,1),(20,4),
            (76,32),(80,0x41),(88,32),(92,0x00ff0000),(96,0x0000ff00),(100,0xff),(104,0xff000000),
            (108,0x1000),(128,0xffe7c08a)
        })
            System.Buffers.Binary.BinaryPrimitives.WriteUInt32LittleEndian(bytes.AsSpan(offset,4),value);
        return bytes;
    }

    static void WriteBsa(string path, string logical, byte[] payload, int type)
    {
        int slash = logical.LastIndexOf('/');
        byte[] folder = Encoding.ASCII.GetBytes(logical[..slash] + "\0");
        byte[] file = Encoding.ASCII.GetBytes(logical[(slash+1)..] + "\0");
        using var writer = new BinaryWriter(File.Create(path));
        foreach (int field in new[] { 0x00415342,105,36,3,1,1,folder.Length,file.Length,type }) writer.Write(field);
        writer.Write(0L); writer.Write(1); writer.Write(0); writer.Write(60L + file.Length);
        writer.Write((byte)folder.Length); writer.Write(folder);
        writer.Write(0L); writer.Write(payload.Length); writer.Write(60+1+folder.Length+16+file.Length);
        writer.Write(file); writer.Write(payload);
    }
}
