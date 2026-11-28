using System.IO;
using System.Numerics;
using System.Text;
using System.Text.Json.Nodes;
using System.Windows;
using System.Windows.Threading;
using FaceAssets;
using FacialStudio;
using NiflySharp;
using NiflySharp.Blocks;

internal static partial class Program
{
    static async Task CheckFaceAssembly(string[] args)
    {
        string output=Path.GetFullPath(args[0]);
        Directory.CreateDirectory(output);
        string data=Path.Combine(output,Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(Path.Combine(data,"meshes"));
        Directory.CreateDirectory(Path.Combine(data,"textures"));
        var version=NiVersion.GetSSE();
        const string name="FixtureHeadShape", eyeName="FixtureRightEye", browName="FixtureBrow";
        var sourceFile=new NifFile();
        if(sourceFile.Load(args[1])!=0)throw new InvalidOperationException("Fixture head NIF could not be loaded.");
        var skinShader=sourceFile.Blocks.OfType<BSLightingShaderProperty>().First(sh=>(int)sh.ShaderType_SK_FO4==4);
        string CreateShape(string fileName,string shapeName,bool faceShader,Vector3 position,string? sibling=null,bool headBind=false,Vector3? siblingPosition=null,float siblingUvOffset=0)
        {
            var file=new NifFile(version,true);
            var shape=new BSTriShape {
                Name=new NiStringRef(shapeName), Scale=1, Translation=position,
                Rotation=new(){M11=1,M22=1,M33=1}
            };
            shape.Create(version,[new(-3,0,2),new(3,0,2),new(0,0,9)],
                [new(){V1=0,V2=1,V3=2}],[new(){U=0,V=0},new(){U=1,V=0},new(){U=.5f,V=1}],
                [new(0,-1,0),new(0,-1,0),new(0,-1,0)]);
            shape.IsSkinned=false;
            shape.CalcDataSizes(version);
            if(faceShader)shape.ShaderPropertyRef=new(file.AddBlock(new BSLightingShaderProperty{ShaderType_SK_FO4=skinShader.ShaderType_SK_FO4}));
            var parent=file.GetRootNode();
            if(headBind)
            {
                var node=new NiNode{Name=new NiStringRef("NPC Head [Head]"),Scale=1,Translation=new(0,0,20),
                    Rotation=new(){M11=1,M22=1,M33=1}};
                parent.Children.AddBlockRef(file.AddBlock(node));
                parent=node;
            }
            parent.Children.AddBlockRef(file.AddBlock(shape));
            if(sibling!=null)
            {
                var second=new BSTriShape{Name=new NiStringRef(sibling),Scale=1,Translation=siblingPosition??(position+new Vector3(8,0,0)),
                    Rotation=new(){M11=1,M22=1,M33=1}};
                second.Create(version,[new(-3,0,2),new(3,0,2),new(0,0,9)],
                    [new(){V1=0,V2=1,V3=2}],[new(){U=siblingUvOffset,V=0},new(){U=1,V=0},new(){U=.5f,V=1}],
                    [new(0,-1,0),new(0,-1,0),new(0,-1,0)]);
                second.IsSkinned=false;
                second.CalcDataSizes(version);
                parent.Children.AddBlockRef(file.AddBlock(second));
            }
            string target=Path.Combine(data,"meshes",fileName);
            if(file.Save(target,new NifFileSaveOptions{SortBlocks=false,RemoveUnreferencedBlocks=false})!=0)
                throw new InvalidOperationException("Fixture NIF could not be saved.");
            return target;
        }
        string nif=CreateShape("head.nif",name,true,Vector3.Zero);
        CreateShape("right-eye.nif",eyeName,false,new(2,-1,3));
        CreateShape("brow.nif",browName,false,new(2,-1,5));
        CreateShape("alternate.nif","FirstShape",false,Vector3.Zero,"SecondShape");
        CreateShape("broken.nif","BrokenShape",false,Vector3.Zero);
        CreateShape("bound-eye.nif",eyeName,false,new(2,-1,3),headBind:true);
        CreateShape("duplicate-shapes.nif","DuplicateShape",false,Vector3.Zero,"DuplicateShape",siblingUvOffset:.25f);
        CreateShape("same-uv-shapes.nif","DuplicateShape",false,Vector3.Zero,"DuplicateShape");
        using(var writer=new BinaryWriter(File.Create(Path.Combine(data,"FaceFixture.esp"))))
        {
            Record("TES4",0);
            HeadPart(0x800,1,name,"head.nif");
            HeadPart(0x801,2,eyeName,"right-eye.nif");
            HeadPart(0x802,6,browName,"brow.nif");
            HeadPart(0x803,3,"FixtureHair","alternate.nif",("TNAM",BitConverter.GetBytes(0x806)),
                ("MODS",TextureSwaps(("SecondShape",0x807u,1),("FirstShape",0x807u,1),("FirstShape",0x808u,0))));
            HeadPart(0x804,0,"FixtureBroken","broken.nif",("TNAM",BitConverter.GetBytes(0x806)),
                ("MODS",BitConverter.GetBytes(14)));
            HeadPart(0x809,3,"FirstShape","alternate.nif",("TNAM",BitConverter.GetBytes(0x806)));
            HeadPart(0x80A,6,"SecondShape","alternate.nif",("TNAM",BitConverter.GetBytes(0x807)));
            HeadPart(0x80B,6,"UnknownOwner","alternate.nif");
            HeadPart(0x80C,2,eyeName,"missing-eye-a.nif");
            HeadPart(0x80D,2,eyeName,"missing-eye-b.nif");
            HeadPart(0x80E,3,"FirstShape","alternate.nif");
            HeadPart(0x80F,6,"SecondShape","alternate.nif");
            HeadPart(0x810,1,name,"missing-head.nif");
            HeadPart(0x811,2,eyeName,"bound-eye.nif");
            HeadPart(0x812,6,"DuplicateShape","duplicate-shapes.nif");
            HeadPart(0x813,3,"OtherOwner","duplicate-shapes.nif");
            HeadPart(0x814,6,"DuplicateShape","same-uv-shapes.nif");
            HeadPart(0x815,3,"OtherOwner","same-uv-shapes.nif");
            HeadPart(0x816,2,eyeName,"right-eye.nif",("TNAM",BitConverter.GetBytes(0x806)));
            HeadPart(0x817,2,eyeName,"right-eye.nif",("TNAM",BitConverter.GetBytes(0x818)));
            Record("TXST",0x806,("TX00",Encoding.ASCII.GetBytes("diffuse.dds\0")));
            Record("TXST",0x807,("TX00",Encoding.ASCII.GetBytes("detail.dds\0")));
            Record("TXST",0x808,("TX00",Encoding.ASCII.GetBytes("nonexistent.dds\0")));
            Record("TXST",0x818,("TX00",Encoding.ASCII.GetBytes("iris-b.dds\0")));
            static byte[] TextureSwaps(params (string Name,uint Texture,int Index)[] entries)
            {
                using var bytes=new MemoryStream();
                using var writer=new BinaryWriter(bytes);
                writer.Write(entries.Length);
                foreach(var (name,texture,index) in entries)
                {
                    byte[] nameBytes=Encoding.UTF8.GetBytes(name);
                    writer.Write(nameBytes.Length);
                    writer.Write(nameBytes);
                    writer.Write(texture);
                    writer.Write(index);
                }
                return bytes.ToArray();
            }
            void HeadPart(uint id,int type,string shape,string file,params (string Tag,byte[] Value)[] extra)=>Record("HDPT",id,[
                ("PNAM",BitConverter.GetBytes(type)),("DATA",new byte[]{4}),("EDID",Encoding.ASCII.GetBytes(shape+"\0")),
                ("MODL",Encoding.ASCII.GetBytes(file+"\0")),..extra]);
            void Record(string tag,uint id,params (string Tag,byte[] Value)[] fields)
            {
                writer.Write(Encoding.ASCII.GetBytes(tag));writer.Write(fields.Sum(f=>f.Value.Length+6));writer.Write(0);writer.Write(id);writer.Write(0L);
                foreach(var field in fields){writer.Write(Encoding.ASCII.GetBytes(field.Tag));writer.Write((ushort)field.Value.Length);writer.Write(field.Value);}
            }
        }
        string slot=Path.Combine(data,"avatar.jslot");
        var source=JsonNode.Parse("""{"version":{"formatVersion":3,"signature":1163086675},"headParts":[{"formIdentifier":"FaceFixture.esp|800"},{"formIdentifier":"FaceFixture.esp|801"},{"formIdentifier":"FaceFixture.esp|802"}]}""")!.AsObject();
        File.WriteAllText(slot,source.ToJsonString());
        var baseline=RaceMenuImport.Load(slot,data).Scene;
        var original=baseline.Parts.Single(p=>p.Name==name);
        source["transforms"]=System.Text.Json.JsonSerializer.SerializeToNode(new[]{
            new{firstPerson=false,node=name,keys=new[]{new{name="FixtureAuthor",values=new[]{
                new{key=30,type=4,index=0,data=1.5},new{key=31,type=4,index=0,data=2.0},
                new{key=32,type=4,index=0,data=0.0},new{key=32,type=4,index=1,data=-1.0},
                new{key=32,type=4,index=3,data=1.0},new{key=32,type=4,index=4,data=0.0}
            }}}},
            new{firstPerson=false,node=eyeName,keys=new[]{new{name="EyeOffset",values=new[]{new{key=31,type=4,index=0,data=.5}}}}},
            new{firstPerson=false,node=browName,keys=new[]{new{name="BrowOffset",values=new[]{new{key=31,type=4,index=2,data=-.25}}}}},
            new{firstPerson=true,node=name,keys=new[]{new{name="FirstPerson",values=new[]{new{key=31,type=4,index=0,data=99.0}}}}},
            new{firstPerson=false,node="NPC Root [Root]",keys=new[]{new{name="Body",values=new[]{new{key=31,type=4,index=0,data=99.0}}}}}
        });
        byte[] dds=WriteDds();
        foreach(string item in new[]{"diffuse","normal","detail","tint","specular"})
            File.WriteAllBytes(Path.Combine(data,"textures",item+".dds"),dds);
        var alternateIris=(byte[])dds.Clone();alternateIris[128]^=255;
        File.WriteAllBytes(Path.Combine(data,"textures","iris-b.dds"),alternateIris);
        string alternateSlot=Path.Combine(data,"alternate.jslot");
        File.WriteAllText(alternateSlot,"""{"version":{"formatVersion":3,"signature":1163086675},"headParts":[{"formIdentifier":"FaceFixture.esp|800"},{"formIdentifier":"FaceFixture.esp|803"},{"formIdentifier":"FaceFixture.esp|804"}]}""");
        var alternate=RaceMenuImport.Load(alternateSlot,data);
        Check(alternate.Scene.Parts.Single(p=>p.Name=="SecondShape").TexturePath.EndsWith("detail.dds")&&
            alternate.Scene.Parts.Single(p=>p.Name=="FirstShape").TexturePath.EndsWith("diffuse.dds")&&
            alternate.Scene.Parts.Single(p=>p.Name=="BrokenShape").TexturePath.EndsWith("diffuse.dds")&&
            alternate.Messages.Any(message=>message.Contains("MODS [1] FirstShape has no verified shape"))&&
            alternate.Messages.Any(message=>message.Contains("MODS rejected: Invalid MODS texture count")),
            "HDPT MODS changes only the matching shape and preserves defaults for missing, mismatched and malformed overrides");
        string sharedSlot=Path.Combine(data,"shared.jslot");
        File.WriteAllText(sharedSlot,"""{"version":{"formatVersion":3,"signature":1163086675},"headParts":[{"formIdentifier":"FaceFixture.esp|800"},{"formIdentifier":"FaceFixture.esp|809"},{"formIdentifier":"FaceFixture.esp|80A"}]}""");
        var shared=RaceMenuImport.Load(sharedSlot,data);
        Check(shared.Scene.Parts.Single(p=>p.Name=="FirstShape").TexturePath.EndsWith("diffuse.dds")&&
            shared.Scene.Parts.Single(p=>p.Name=="SecondShape").TexturePath.EndsWith("detail.dds"),
            "Unique shared-NIF shapes retain their own HDPT materials");
        File.WriteAllText(sharedSlot,"""{"version":{"formatVersion":3,"signature":1163086675},"headParts":[{"formIdentifier":"FaceFixture.esp|800"},{"formIdentifier":"FaceFixture.esp|809"},{"formIdentifier":"FaceFixture.esp|80B"}]}""");
        var ambiguous=RaceMenuImport.Load(sharedSlot,data);
        var retained=ambiguous.Scene.Parts.Single(p=>p.Name=="FirstShape");
        var unresolved=ambiguous.Scene.Parts.Single(p=>p.Name=="SecondShape");
        Check(ambiguous.Scene.Parts.Any(p=>p.Name==name)&&retained.HeadPartId.Equals(HeadPartRecords.Canonical("FaceFixture.esp|809"),StringComparison.OrdinalIgnoreCase)&&
            retained.TexturePath.EndsWith("diffuse.dds")&&!retained.HeadPartOwnershipUnresolved&&
            unresolved.HeadPartOwnershipUnresolved&&unresolved.HeadPartId.Length==0&&unresolved.Diffuse==null&&unresolved.Tri==null&&
            ambiguous.Messages.Any(m=>m.Contains("Shared HeadPart NIF deferred")),
            "Independent shared-NIF owner and original unresolved geometry survive partial mapping");
        File.WriteAllText(sharedSlot,"""{"version":{"formatVersion":3,"signature":1163086675},"headParts":[{"formIdentifier":"FaceFixture.esp|800"},{"formIdentifier":"FaceFixture.esp|809"},{"formIdentifier":"FaceFixture.esp|80A"},{"formIdentifier":"FaceFixture.esp|80E"},{"formIdentifier":"FaceFixture.esp|80F"}],"overrides":[{"node":"FirstShape","values":[{"key":9,"index":0,"type":2,"data":"detail.dds"}]}]}""");
        var allAmbiguous=RaceMenuImport.Load(sharedSlot,data);
        Check(allAmbiguous.Scene.Parts.Any(p=>p.Name==name)&&allAmbiguous.Scene.Parts.Where(p=>p.Name is "FirstShape" or "SecondShape").Count()==2&&
            allAmbiguous.Scene.Parts.Where(p=>p.Name is "FirstShape" or "SecondShape").All(p=>p.HeadPartOwnershipUnresolved&&p.HeadPartId.Length==0&&p.Diffuse==null&&p.Tri==null),
            "Conflicting owners do not receive another record's texture, TRI or node override");

        string duplicateSlot=Path.Combine(data,"duplicate.jslot");
        string duplicateExport=CreateShape("duplicate-export.nif",name,true,Vector3.Zero,"DuplicateShape");
        void DuplicateSlot(string first,string second)=>File.WriteAllText(duplicateSlot,System.Text.Json.JsonSerializer.Serialize(new{
            version=new{formatVersion=3,signature=1163086675u},headParts=new[]{"FaceFixture.esp|800",first,second}.Select(form=>new{formIdentifier=form})}));
        DuplicateSlot("FaceFixture.esp|812","FaceFixture.esp|813");
        var pending=RaceMenuImport.Load(duplicateSlot,data).Scene;
        Check(pending.Parts.Count(p=>p.Name=="DuplicateShape"&&p.HeadPartOwnershipUnresolved)==2,"Fixture: duplicate names defer shared ownership");
        var resolved=RaceMenuImport.Load(duplicateSlot,data,true,duplicateExport);
        Check(resolved.Scene.Parts.Count(p=>p.Name=="DuplicateShape")==2&&
            resolved.Scene.Parts.Count(p=>p.Name=="DuplicateShape"&&!p.HeadPartOwnershipUnresolved&&p.HeadPartType==6&&p.ExportedGeometry)==1&&
            resolved.Scene.Parts.Count(p=>p.Name=="DuplicateShape"&&p.HeadPartOwnershipUnresolved)==1&&
            resolved.Messages.Any(m=>m.Contains("replaced unresolved shared Shape")),"Confirmed Export replaces only the uniquely UV-matched unresolved shape");
        DuplicateSlot("FaceFixture.esp|814","FaceFixture.esp|815");
        var ambiguousReplacement=RaceMenuImport.Load(duplicateSlot,data,true,duplicateExport);
        Check(ambiguousReplacement.Scene.Parts.Count(p=>p.Name=="DuplicateShape"&&p.HeadPartOwnershipUnresolved)==2&&
            ambiguousReplacement.Messages.Any(m=>m.Contains("no unique shared HeadPart topology/UV")),"Ambiguous UV matches retain both original shapes and report the reason");

        string materialPairs=Path.Combine(data,"material-pairs");Directory.CreateDirectory(materialPairs);
        string materialA=Path.Combine(materialPairs,"a.jslot"),materialB=Path.Combine(materialPairs,"b.jslot");
        void MaterialSlot(string target,string id)=>File.WriteAllText(target,System.Text.Json.JsonSerializer.Serialize(new{
            version=new{formatVersion=3,signature=1163086675u},headParts=new[]{"FaceFixture.esp|800",id}.Select(form=>new{formIdentifier=form})}));
        MaterialSlot(materialA,"FaceFixture.esp|816");MaterialSlot(materialB,"FaceFixture.esp|817");
        string sameGeometry=Path.Combine(materialPairs,"candidate.nif");
        File.Copy(CreateShape("equivalent-export.nif",name,true,Vector3.Zero,eyeName,siblingPosition:new(2,-1,3)),sameGeometry);
        string oldMaterialAssociations=FaceAssociations.StorePath;
        FaceAssociations.StorePath=Path.Combine(materialPairs,"associations.json");
        try{
            foreach(var (preset,texture) in new[]{(materialA,"diffuse.dds"),(materialB,"iris-b.dds")}){
                var equivalent=AutomaticFaceImport.Prepare(preset,data,new());
                var equivalentEye=equivalent.Result.Scene.Parts.Single(p=>p.HeadPartType==2);
                Check(equivalent.Result.Scene.GeometryEquivalentExportPath==null&&
                    equivalent.Result.Scene.ExportedNifPath==null&&!equivalent.Result.Scene.JslotReferenceConfirmed&&
                    equivalentEye.TexturePath.EndsWith(texture,StringComparison.OrdinalIgnoreCase)&&
                    !equivalent.Result.Scene.SourceHashes.ContainsKey(sameGeometry)&&!File.Exists(FaceAssociations.StorePath),
                    "Ordinary preset ignores equal-geometry export and preserves "+texture+" without recording confirmation");
                var panel=new FaceAssetPanel(_=>{});panel.AdoptImportedScene(equivalent.Result.Scene);
                string profile=Path.Combine(materialPairs,Path.GetFileNameWithoutExtension(preset)+".facepreview.json");
                panel.SaveProfile(profile);var reopened=new FaceAssetPanel(_=>{});reopened.LoadProfile(profile);
                Check(reopened.Scene!.ExportedNifPath==null&&reopened.Scene.Parts.Single(p=>p.HeadPartType==2).TexturePath.EndsWith(texture,StringComparison.OrdinalIgnoreCase),
                    "Profile reopen remains preset-only");
            }
            var chosen=RaceMenuImport.Load(materialA,data,true,sameGeometry).Scene;
            FaceAssociations.Remember(materialA,sameGeometry,chosen.Resources!,chosen.JslotHash,chosen.SourceHashes[sameGeometry]);
            var trustedMaterial=AutomaticFaceImport.Prepare(materialA,data,new());
            var otherMaterial=AutomaticFaceImport.Prepare(materialB,data,new());
            Check(trustedMaterial.Result.Scene.ExportedNifPath==null&&trustedMaterial.Result.Scene.GeometryEquivalentExportPath==null&&
                otherMaterial.Result.Scene.ExportedNifPath==null&&otherMaterial.Result.Scene.GeometryEquivalentExportPath==null&&
                trustedMaterial.Result.Scene.Parts.Single(p=>p.HeadPartType==2).TexturePath.EndsWith("diffuse.dds",StringComparison.OrdinalIgnoreCase)&&
                otherMaterial.Result.Scene.Parts.Single(p=>p.HeadPartType==2).TexturePath.EndsWith("iris-b.dds",StringComparison.OrdinalIgnoreCase),
                "Ordinary import ignores remembered export associations and preserves each preset material");
            var explicitPair=AutomaticFaceImport.Prepare(materialA,data,new(),sameGeometry,true).Result.Scene;
            Check(explicitPair.ExportedNifPath==sameGeometry,"Explicit NIF path still supports intentional pairing");
        }finally{FaceAssociations.StorePath=oldMaterialAssociations;}

        // Two distinct preset identities use the same face and eye EDID, but
        // their eye resources are missing and their exports place that eye differently.
        string pairs=Path.Combine(data,"pairs");Directory.CreateDirectory(pairs);
        string slotA=Path.Combine(pairs,"a.jslot"),slotB=Path.Combine(pairs,"b.jslot");
        void PairSlot(string target,string id)=>File.WriteAllText(target,System.Text.Json.JsonSerializer.Serialize(new{
            version=new{formatVersion=3,signature=1163086675u},headParts=new[]{"FaceFixture.esp|800",id}.Select(form=>new{formIdentifier=form})}));
        PairSlot(slotA,"FaceFixture.esp|80C");PairSlot(slotB,"FaceFixture.esp|80D");
        string exportA=Path.Combine(pairs,"a.nif"),exportB=Path.Combine(pairs,"b.nif");
        File.Copy(CreateShape("pair-a.nif",name,true,Vector3.Zero,eyeName,siblingPosition:new(2,0,3)),exportA);
        string previousAssociations=FaceAssociations.StorePath;
        FaceAssociations.StorePath=Path.Combine(pairs,"associations.json");
        try
        {
            var wrong=AutomaticFaceImport.Prepare(slotB,data,new());
            Check(wrong.Result.Scene.ExportedNifPath==null&&wrong.Result.Scene.GeometryEquivalentExportPath==null&&
                wrong.Result.Scene.Parts.All(p=>p.HeadPartType!=2)&&!wrong.Result.Scene.SourceHashes.ContainsKey(exportA),
                "A nearby Export is not loaded to fill another preset's missing eye");
            bool rejected=false;
            try{RaceMenuImport.Load(slotB,data,false,exportA);}catch(InvalidDataException){rejected=true;}
            Check(rejected,"Direct unconfirmed load cannot bypass missing-part identity gate");
            var selectedA=RaceMenuImport.Load(slotA,data,true,exportA).Scene;
            Check(selectedA.Parts.Any(p=>p.HeadPartType==2),"Explicit confirmation still restores a missing eye");
            FaceAssociations.Remember(slotA,exportA,selectedA.Resources!,selectedA.JslotHash,selectedA.SourceHashes[exportA]);
            Check(AutomaticFaceImport.Prepare(slotA,data,new()).Result.Scene.ExportedNifPath==null&&
                AutomaticFaceImport.Prepare(slotB,data,new()).Result.Scene.ExportedNifPath==null,"Neither ordinary preset consumes a remembered pairing");
            File.Copy(CreateShape("pair-b.nif",name,true,Vector3.Zero,eyeName,siblingPosition:new(-2,0,3)),exportB);
            var both=AutomaticFaceImport.Prepare(slotB,data,new());
            Check(both.Result.Scene.ExportedNifPath==null&&both.Result.Scene.Parts.All(p=>p.HeadPartType!=2)&&!both.Result.Scene.SourceHashes.ContainsKey(exportB),"Multiple nearby exports are ignored");
            var selectedB=RaceMenuImport.Load(slotB,data,true,exportB).Scene;
            FaceAssociations.Remember(slotB,exportB,selectedB.Resources!,selectedB.JslotHash,selectedB.SourceHashes[exportB]);
            var restoredB=AutomaticFaceImport.Prepare(slotB,data,new(),exportB,true);
            Check(restoredB.Result.Scene.ExportedNifPath==exportB&&Vector3.Distance(restoredB.Result.Scene.Parts.Single(p=>p.HeadPartType==2).ToHead.Translation,
                selectedA.Parts.Single(p=>p.HeadPartType==2).ToHead.Translation)>1,"Explicit pairing restores its own eye placement");
            File.Copy(exportA,exportB,true);
            Check(AutomaticFaceImport.Prepare(slotB,data,new()).Result.Scene.ExportedNifPath==null,"Changed NIF is not auto-loaded");
            File.AppendAllText(slotB,"\n");
            Check(AutomaticFaceImport.Prepare(slotB,data,new()).Result.Scene.ExportedNifPath==null,"Edited preset does not auto-load the previous Export");
        }
        finally{FaceAssociations.StorePath=previousAssociations;}

        // A real NPC Head node in the Export supplies a nonidentity head basis.
        // No principal NIF is installed for this record.
        string recoverySlot=Path.Combine(pairs,"headless.jslot");
        File.WriteAllText(recoverySlot,"""{"version":{"formatVersion":3,"signature":1163086675},"headParts":[{"formIdentifier":"FaceFixture.esp|810"}]}""");
        string recoveryExport=Path.Combine(pairs,"headless.nif");
        File.Copy(CreateShape("bound-export.nif",name,true,new(1,2,3),headBind:true),recoveryExport);
        var headless=RaceMenuImport.Load(recoverySlot,data).Scene;
        var actualExport=FaceScene.Load(recoveryExport,data);
        var recovered=RaceMenuImport.Load(recoverySlot,data,true,recoveryExport).Scene;
        var restoredHead=recovered.Parts.Single(p=>p.HeadPartType==1);
        Check(!headless.HasHeadBind&&headless.Parts.Count==0&&actualExport.HasHeadBind&&recovered.HasHeadBind&&
            recovered.GlobalToHead==actualExport.GlobalToHead&&restoredHead.ToHead==actualExport.Parts.Single().ToHead&&
            restoredHead.RigidHeadCompatible&&restoredHead.HasPrimitives,
            "Confirmed missing principal restores scene-wide head bind and part-local placement");
        var standaloneRecovery=RaceMenuImport.Load(recoverySlot,data,true,nif).Scene;
        Check(!standaloneRecovery.HasHeadBind&&standaloneRecovery.Parts.Single(p=>p.HeadPartType==1).HasPrimitives,
            "Unbound export remains a standalone face; does not fabricate a skeleton bind");
        string mixedSlot=Path.Combine(pairs,"bound-eye-headless.jslot");
        File.WriteAllText(mixedSlot,"""{"version":{"formatVersion":3,"signature":1163086675},"headParts":[{"formIdentifier":"FaceFixture.esp|810"},{"formIdentifier":"FaceFixture.esp|811"}]}""");
        var mixed=RaceMenuImport.Load(mixedSlot,data,true,nif).Scene;
        Check(mixed.HasHeadBind&&mixed.Parts.Single(p=>p.HeadPartType==1).ExportRecoveryBindingUnverified&&
            !mixed.Parts.Single(p=>p.HeadPartType==2).ExportRecoveryBindingUnverified,
            "Existing bound eye does not confer a bind on a recovered unbound principal");
        var mixedBound=RaceMenuImport.Load(mixedSlot,data,true,recoveryExport).Scene;
        Check(mixedBound.HasHeadBind&&!mixedBound.Parts.Single(p=>p.HeadPartType==1).ExportRecoveryBindingUnverified,
            "Principal with its own verified bind can recover alongside a bound eye");
        File.WriteAllText(Path.Combine(output,"head-recovery-fixture.json"),System.Text.Json.JsonSerializer.Serialize(new{
            slot=recoverySlot,root=data,export=recoveryExport,unbound=nif,mixedSlot}));
        source["faceTextures"]=JsonNode.Parse("""[{"index":0,"texture":"diffuse.dds"},{"index":1,"texture":"normal.dds"},{"index":2,"texture":"normal.dds"},{"index":3,"texture":"detail.dds"},{"index":4,"texture":"detail.dds"},{"index":5,"texture":"normal.dds"},{"index":6,"texture":"tint.dds"},{"index":7,"texture":"specular.dds"}]""");
        File.WriteAllText(slot,source.ToJsonString());
        var previewed=RaceMenuImport.Load(slot,data);
        var part=previewed.Scene.Parts.Single(p=>p.Name==name);
        var point=new Vector3(3,4,5);
        var expected=Vector3.Transform(new Vector3(-4,4.5f,7.5f),original.PreviewTransform);
        // Column rotation about +Z turns (3,4,5) into (-4,3,5) before scaling and translation.
        Check(Vector3.Distance(Vector3.Transform(point,part.PreviewTransform),expected)<.001f &&
            part.Reference.SequenceEqual(original.Reference),"SKEE translation/rotation/scale apply in the local frame without changing indexed geometry");
        var eye=previewed.Scene.Parts.Single(p=>p.Name==eyeName);
        var brow=previewed.Scene.Parts.Single(p=>p.Name==browName);
        Check(Vector3.Distance(eye.PreviewTransform.Translation,new Vector3(2.5f,-1,3))<.001f &&
            Vector3.Distance(brow.PreviewTransform.Translation,new Vector3(2,-1,4.75f))<.001f &&
            eye.Diffuse==null&&brow.Diffuse==null,"Independent eye and brow offsets preserve their authored asymmetric placement and materials");
        Check(part.TexturePath.EndsWith("diffuse.dds") && Enumerable.Range(1,7).All(i=>File.Exists(part.AuxiliaryTextures[i])),
            "RaceMenu DDS slots 0 through 7 reach the principal face only");
        Check(previewed.Messages.Any(m=>m.Contains("RaceMenu faceTextures slot 2 ->")) && previewed.Messages.Any(m=>m.Contains("NPC Root")),
            "Runtime/body node and connected slot 2 are diagnosed");
        var exported=RaceMenuImport.Load(slot,data,true,nif).Scene.Parts.Single(p=>p.Name==name);
        Check(exported.ExportedGeometry && !exported.HasEvaluatedPlacement && exported.Reference.SequenceEqual(original.Reference),
            "Confirmed Export Head replaces neutral vertices without replaying the stored transform");
        for(int i=0;i<45;i++)File.WriteAllBytes(Path.Combine(data,$"decoy-{i:D2}.nif"),[0]);
        string exact=Path.Combine(data,"avatar.nif");
        File.Copy(nif,exact);
        var noSearch=AutomaticFaceImport.Prepare(slot,data,new()).Result.Scene;
        Check(noSearch.ExportedNifPath==null&&noSearch.GeometryEquivalentExportPath==null&&!noSearch.SourceHashes.ContainsKey(exact),
            "Matching basename and malformed nearby NIFs do not enter ordinary preset import");
        string elsewhere=Path.Combine(output,"confirmed-external.nif");
        File.Copy(nif,elsewhere,true);
        FaceAssociations.StorePath=Path.Combine(output,"assembly-associations.json");
        FaceAssociations.Remember(slot,elsewhere,previewed.Scene.Resources!);
        var ignoredExternal=AutomaticFaceImport.Prepare(slot,data,new()).Result.Scene;
        Check(ignoredExternal.ExportedNifPath==null&&!ignoredExternal.SourceHashes.ContainsKey(elsewhere),"Remembered external Export is not opened during ordinary import");
        Check(AutomaticFaceImport.Prepare(slot,data,new(),elsewhere,true).Result.Scene.ExportedNifPath==elsewhere,"Explicit external Export remains supported");

        var render=new FacePreview();
        // Verify the same operation used by the game tint shader: the DDS
        // red channel controls the mask even if its alpha byte is zero.
        var mask=WriteDds();
        mask[128]=mask[129]=mask[131]=0;
        mask[130]=255;
        File.WriteAllBytes(Path.Combine(data,"textures","red-only-mask.dds"),mask);
        source["faceTextures"]=JsonNode.Parse("""[{"index":0,"texture":"diffuse.dds"}]""");
        source["tintInfo"]=JsonNode.Parse("""
            [{"index":9,"color":2147483903,"texture":"red-only-mask.dds"},
             {"index":3,"color":4294901760,"texture":"red-only-mask.dds"}]
            """);
        File.WriteAllText(slot,source.ToJsonString());
        var tintPart=RaceMenuImport.Load(slot,data).Scene.Parts.Single(p=>p.Name==name);
        var rgba=new byte[4];
        tintPart.PresetFaceTint!.CopyPixels(rgba,4,0);
        Check(rgba.SequenceEqual(new byte[]{128,0,127,255})&&tintPart.TexturePath.EndsWith("diffuse.dds"),
            "FaceGen tints use red coverage, sorted saved layers and separate diffuse");
        Directory.CreateDirectory(Path.Combine(data,"SKSE","Plugins","CharGen"));
        File.WriteAllBytes(Path.Combine(data,"SKSE","Plugins","CharGen","authored.dds"),dds);
        source["faceTextures"]=JsonNode.Parse("""
            [{"index":0,"texture":"diffuse.dds"},{"index":6,"texture":"Data/SKSE/Plugins/CharGen/authored.dds"}]
            """);
        File.WriteAllText(slot,source.ToJsonString());
        var savedTint=RaceMenuImport.Load(slot,data).Scene.Parts.Single(p=>p.Name==name);
        Check(savedTint.PresetFaceTint==null&&savedTint.AuxiliaryTextures[6].EndsWith("authored.dds"),
            "An explicitly saved baked tint takes precedence over reconstructed layers");
        var materialOverride=JsonNode.Parse("""
            [{"node":"placeholder","values":[
             {"key":9,"index":0,"type":2,"data":"normal.dds"},
             {"key":9,"index":0,"type":2,"data":"missing.dds"},
             {"key":9,"index":1,"type":2,"data":"specular.dds"},
             {"key":8,"index":-1,"type":4,"data":0.5},
             {"key":2,"index":-1,"type":4,"data":24},
             {"key":3,"index":-1,"type":4,"data":0.25}]}]
            """)!;
        materialOverride[0]!["node"]=name;
        source["overrides"]=materialOverride;
        File.WriteAllText(slot,source.ToJsonString());
        var overridden=RaceMenuImport.Load(slot,data);
        var changed=overridden.Scene.Parts.Single(p=>p.Name==name);
        Check(changed.TexturePath.EndsWith("normal.dds")&&changed.AuxiliaryTextures[1].EndsWith("specular.dds")&&
            changed.Opacity==.5f&&changed.Lighting.Glossiness==24&&changed.Lighting.SpecularStrength==.25f&&
            overridden.Scene.Parts.Where(p=>p.Name!=name).All(p=>p.Opacity==1)&&
            overridden.Messages.Any(m=>m.Contains("override unsupported or unavailable")),
            "Saved NiOverride applies to its exact shape and an unavailable DDS preserves valid settings");
        var window=new Window{Width=680,Height=720,Content=render,ShowActivated=false,ShowInTaskbar=false};
        window.Show();
        try
        {
            await Dispatcher.Yield(DispatcherPriority.ApplicationIdle);
            string collisionFolder=Path.Combine(data,"meshes","VirtualHairCollision");
            Directory.CreateDirectory(collisionFolder);
            string collision=Path.Combine(collisionFolder,"SeparateCollision.nif");
            File.Copy(args[2],collision);
            string diagnosticDisplayMesh=Path.Combine(collisionFolder,"normal-shaded.nif");
            File.Copy(nif,diagnosticDisplayMesh);
            Check(FaceScene.Load(diagnosticDisplayMesh).Parts.Single().VisibleInPreview,
                "A renderable shaded part is not suppressed merely because of its directory");
            var scene=FaceScene.Load(args[1],args[3]);
            scene.AddNif(collision);
            var collider=scene.Parts.Single(p=>p.Source==collision);
            Check(collider.Visibility==FacePartVisibility.PhysicsAuxiliary && collider.HasPrimitives &&
                collider.Diffuse==null,"Installed SMP collision shape isolated by asset role, not basename");
            render.Assets.AdoptImportedScene(scene);
            render.Update(null,null);
            await Dispatcher.Yield(DispatcherPriority.ApplicationIdle);
            var surface=render.RenderSurface;
            string Capture(string label)
            {
                string result=Path.Combine(output,label+".png");
                surface.CapturePng(result);
                return result;
            }
            // Verify the actual shared renderer, not just the restored part list.
            render.Assets.AdoptImportedScene(recovered);
            render.Update(null,null);
            await Dispatcher.Yield(DispatcherPriority.ApplicationIdle);
            // The synthetic triangle faces NIF -Y, i.e. display +Z.
            // View its front for the recovery assertion, not the game-head default.
            var recoveryCamera=(surface.Yaw,surface.Pitch);
            surface.Yaw=0;surface.Pitch=0;
            var visibleRecovery=Capture("recovered-principal-visible");
            restoredHead.Hidden=true;
            var hiddenRecovery=Capture("recovered-principal-hidden");
            restoredHead.Hidden=false;
            (surface.Yaw,surface.Pitch)=recoveryCamera;
            Check(!File.ReadAllBytes(visibleRecovery).SequenceEqual(File.ReadAllBytes(hiddenRecovery)),
                "Recovered principal reaches Facial Studio GPU preview");
            render.Assets.AdoptImportedScene(scene);
            render.Update(null,null);
            await Dispatcher.Yield(DispatcherPriority.ApplicationIdle);
            var fixedCamera=(surface.Target,surface.Yaw,surface.Pitch,surface.Radius);
            var clean=Capture("default-no-collider");
            var depthWithout=surface.ReadDepth().Samples;
            render.SaveDepth(Path.Combine(output,"depth-without-collider.png"));
            surface.Diagnose(null,includeNonvisual:true);
            var all=Capture("before-all-shapes");
            var depthWith=surface.ReadDepth().Samples;
            render.SaveDepth(Path.Combine(output,"depth-with-collider.png"));
            surface.Diagnose(collider);
            var only=Capture("collider-only");
            int occluded=depthWith.Zip(depthWithout).Count(p=>p.First+1e-6<p.Second && p.Second<1);
            Check(fixedCamera==(surface.Target,surface.Yaw,surface.Pitch,surface.Radius)&&
                !File.ReadAllBytes(clean).SequenceEqual(File.ReadAllBytes(all))&&occluded>0,
                $"Same-camera real local SMP geometry occludes {occluded} existing face pixels when enabled");
            Check(File.Exists(only)&&surface.ReadDepth().Samples.Any(d=>d<1),"Auxiliary geometry remains independently diagnosable");
            surface.Diagnose(collider,wire:true,showAxes:true);
            Capture("collision-wireframe-axes");
            foreach(var shape in scene.Parts.Where(p=>p.Lighting.Type is 6 or 16).Take(4))
            {
                surface.Diagnose(shape);
                Capture("part-"+scene.Parts.IndexOf(shape));
            }
            surface.Diagnose(null);
            File.WriteAllLines(Path.Combine(output,"headparts.txt"),scene.Parts.Select(FacePartDiagnostics.Describe));
            var cutout=scene.Parts.First(p=>p.Lighting.Type==4&&p.VisibleInPreview);
            cutout.Lighting=PreviewMaterial.Default with { Type=6 };
            cutout.Colors=[];
            cutout.Opacity=1;
            cutout.Alpha=true;
            cutout.AlphaFlags=0x1200; // NiAlphaProperty: test enabled, TEST_GREATER.
            cutout.AlphaReference=250;
            string alphaDds=Path.Combine(data,"textures","cutout-alpha.dds");
            byte[] alphaDdsBytes=WriteDds();
            alphaDdsBytes[131]=96;
            File.WriteAllBytes(alphaDds,alphaDdsBytes);
            scene.SetTexture(cutout,alphaDds);
            byte[] pixel=new byte[4];
            cutout.Diffuse!.CopyPixels(pixel,4,0);
            Check(pixel[3]==96,"Diffuse DDS retains its saved alpha below the NIF threshold");
            surface.SetScene([cutout],true);
            int CoveredPixels(string label)
            {
                Capture(label);
                return surface.ReadDepth().Samples.Count(depth=>depth<1);
            }
            int high=CoveredPixels("hair-test-greater-250");
            cutout.AlphaReference=0;
            int zero=CoveredPixels("hair-test-greater-0");
            cutout.AlphaReference=128;
            int middle=CoveredPixels("hair-test-greater-128");
            cutout.AlphaFlags=0x0600; // Test enabled, TEST_LESS.
            int less=CoveredPixels("hair-test-less-128");
            cutout.AlphaFlags=0;
            int disabled=CoveredPixels("hair-test-disabled");
            Check(zero>0&&high==0&&middle==0&&less==zero&&disabled==zero,
                $"GPU hair cutout uses authored threshold and comparison on {zero} covered pixels");
        }
        finally { window.Close(); }

        static void Check(bool value,string message)
        {
            if(!value)throw new InvalidOperationException(message);
            Console.WriteLine("PASS "+message);
        }
    }

    static async Task CheckActualRaceDefaults(string data,string output)
    {
        Directory.CreateDirectory(output);
        var context=new ImportContext{AcceptDeclaredTopology=true,AllowUnprovenGeneratedIds=false};
        foreach(var (sex,id) in new[]{("male","Skyrim.esm|05162F"),("female","Skyrim.esm|051623")})
        {
            string slot=Path.Combine(output,sex+".jslot");
            void Write(float weight,params string[] ids)=>File.WriteAllText(slot,System.Text.Json.JsonSerializer.Serialize(new{
                version=new{formatVersion=3,signature=1163086675u},actor=new{weight},
                headParts=ids.Select(form=>new{formIdentifier=form})
            }));
            Write(100,id);
            var result=RaceMenuImport.Load(slot,data,context:context);
            File.WriteAllLines(Path.Combine(output,sex+".txt"),result.Messages);
            var fallback=result.Messages.Where(m=>m.StartsWith("Race default HeadPart applied:")).ToArray();
            if(!result.Scene.Parts.Any(p=>p.HeadPartType==1&&p.HeadPartId.Equals(id,StringComparison.OrdinalIgnoreCase))||
               fallback.Length==0)
                throw new InvalidOperationException($"No confirmed shared Skyrim.esm defaults for {sex}. {string.Join(" / ",fallback)}");
            Console.WriteLine($"PASS actual Skyrim.esm {sex} Nord candidate defaults: {string.Join(" / ",fallback)}");

            var head=result.Scene.Parts.Single(p=>p.HeadPartType==1&&p.HeadPartId.Equals(id,StringComparison.OrdinalIgnoreCase));
            // A manually selected head-only NIF exercises the paired path.
            // It must not remove independently resolved race default parts.
            var paired=RaceMenuImport.Load(slot,data,true,head.Source,context);
            var defaults=result.Scene.Parts.Where(p=>p.HeadPartType!=1&&p.HeadPartId.Length>0)
                .Select(p=>p.HeadPartId).Distinct(StringComparer.OrdinalIgnoreCase).ToArray();
            if(defaults.Length==0||!defaults.All(partId=>paired.Scene.Parts.Any(p=>p.HeadPartId.Equals(partId,StringComparison.OrdinalIgnoreCase))))
                throw new InvalidOperationException("Selecting a head NIF discarded resolved RACE default HeadParts: "+sex);
            Console.WriteLine("PASS paired head preserves independently resolved "+sex+" RACE defaults");
            var plain=FaceScene.Load(head.Source).Parts.Single(p=>p.Name==head.Name);
            var delta=head.Tri?.Morphs.GetValueOrDefault("SkinnyMorph")??throw new InvalidOperationException("Vanilla SkinnyMorph unavailable.");
            var raceNote=result.Messages.SingleOrDefault(m=>m.StartsWith($"Race base morph applied: {head.Name} / NordRace"));
            if(raceNote==null||plain.Reference.SequenceEqual(head.Reference))
                throw new InvalidOperationException("No geometry change from the common Nord race morph: "+sex);
            Write(50,id);
            var mid=RaceMenuImport.Load(slot,data,context:context).Scene.Parts.Single(p=>p.HeadPartType==1);
            Write(0,id);
            var light=RaceMenuImport.Load(slot,data,context:context).Scene.Parts.Single(p=>p.HeadPartType==1);
            Write(101,id);
            var invalid=RaceMenuImport.Load(slot,data,context:context);
            if(light.Reference.SequenceEqual(head.Reference)||!invalid.Scene.Parts.Single(p=>p.HeadPartType==1).Reference.SequenceEqual(head.Reference)||
               !invalid.Messages.Any(m=>m.StartsWith("Preset actor weight rejected:")))
                throw new InvalidOperationException("Weight extremes or invalid-weight recovery failed: "+sex);
            for(int index=0;index<head.Reference.Length;index++)
            {
                var expected=new Vector3((float)delta[index].X,(float)delta[index].Y,(float)delta[index].Z);
                if(Vector3.Distance(light.Reference[index]-head.Reference[index],expected)>.0001f||
                   Vector3.Distance(mid.Reference[index]-head.Reference[index],expected*.5f)>.0001f)
                    throw new InvalidOperationException("Stored weight does not drive the authored SkinnyMorph: "+sex);
            }
            Console.WriteLine("PASS real "+sex+" Nord race baseline and exact SkinnyMorph interpolation at 0/50/100");
            Write(100,id,"Skyrim.esm|FFFFFF");
            var unresolved=RaceMenuImport.Load(slot,data,context:context);
            if(unresolved.Messages.Any(m=>m.StartsWith("Race default HeadPart applied:")))
                throw new InvalidOperationException("Unresolved saved choice was replaced by a RACE default.");
        }
        Console.WriteLine("PASS unresolved saved HeadPart prevents default substitution");
        await Dispatcher.Yield(DispatcherPriority.ApplicationIdle);
    }
}
