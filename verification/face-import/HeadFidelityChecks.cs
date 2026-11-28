using System.Numerics;
using System.Text.Json;
using FaceAssets;

internal static partial class Program
{
    static void CheckHeadFidelity(Action<bool,string> check)
    {
        static bool Near(Vector3 a,Vector3 b)=>Vector3.Distance(a,b)<.0001f;
        var notes=new List<string>();
        using var json=JsonDocument.Parse("""
          {"bodyMorphs":[
          {"name":"HPOS_C6","keys":[{"key":"HairPositioner","value":2}]},
          {"name":"HPOS_Pivot","keys":[{"key":"HairPositioner","value":1}]},
          {"name":"HPOS_C2","keys":[{"key":"NotHairPositioner","value":9}]},
          {"name":"HPOS_B_C1","keys":[{"key":"HairPositioner","value":-0.05}]},
          {"name":"HPOS_G_FE44280D_C0","keys":[{"key":"HairPositioner","value":0}]}
          ]}
          """);
        var parsed=HairPositionerPreset.Read(json.RootElement,notes);
        check(parsed.Count==4&&parsed.Groups["HPOS"].Channels[2]==0&&parsed.Groups["HPOS"].Channels[7]==1,
            "HPOS owner isolation and missing channel defaults");
        FacePart Piece(string name,float x,uint type,string id)=>new(){Name=name,HeadPartId=id,HeadPartType=type,
            HeadPartRootIds=[id],HasOwnHeadBind=true,Reference=[Vector3.Zero,Vector3.UnitX],ToHead=Matrix4x4.CreateTranslation(x,0,0),
            SkinBindings=[new("NPC Head [Head]",Matrix4x4.CreateTranslation(x,0,0),[(0,1f),(1,1f)])]};
        var a=Piece("Hair",2,3,"Test.esp|000800");var b=Piece("Hairline",4,0,"Test.esp|000801");b.DeclaredHair=true;b.HeadPartRootIds=[a.HeadPartId];
        var face=Piece("Face",0,1,"Test.esp|000802");var beard=Piece("Beard",0,4,"Test.esp|000803");
        var scene=new FaceScene{JslotHash="test-preset"};scene.Parts.AddRange([a,b,face,beard]);
        HairPositionerPreset.Apply(parsed,scene,notes);
        check(Near(Vector3.Transform(Vector3.Zero,a.PreviewTransform),new(.5f,0,0))&&
            Near(Vector3.Transform(Vector3.Zero,b.PreviewTransform),new(4.5f,0,0)),"common vertex-weighted head-space HPOS pivot across pieces");
        check(Near(Vector3.Transform(Vector3.Zero,a.SkinLocalPlacement*a.SkinBindings[0].Bind),new(.5f,0,0)),"HPOS is before skinning");
        check(face.SkinLocalPlacement==Matrix4x4.Identity&&a.Reference[0]==Vector3.Zero&&Near(Vector3.Transform(Vector3.Zero,beard.PreviewTransform),new(0,-.05f,0)),"HPOS isolates hair/beard and preserves reference");
        var prior=a.HairPositionerPlacement;HairPositionerPreset.Apply(parsed,scene,notes);
        check(a.HairPositionerPlacement==prior,"HPOS repeated evaluation is not cumulative");
        var rotation=new HairPositionerPreset.Offset();rotation.Channels[5]=90;rotation.Channels[0]=1;rotation.Channels[6]=2;
        check(Near(Vector3.Transform(Vector3.UnitX,HairPositionerPreset.Transform(rotation,Vector3.Zero)),new(2,1,0)),"HPOS rotate then translate then nonuniform scale");
        using var conflict=JsonDocument.Parse("""{"bodyMorphs":[{"name":"HPOS_C0","keys":[{"key":"HairPositioner","value":1},{"key":"HairPositioner","value":2}]}]}""");
        check(HairPositionerPreset.Read(conflict.RootElement,notes).Groups["HPOS"].Invalid,"conflicting saved channel rejected");
        var wrong=new HeadPartOffsetSetting("HPOS",[1,0,0,0,0,0,1,1,1],0,["wrong"]);
        check(!HairPositionerPreset.TrySet(scene,wrong,out _)&&a.HairPositionerPlacement==prior,"changed owner rejected without replacing adjustment");
        var manual=new HeadPartOffsetSetting("HPOS",[1,0,0,0,0,0,1,1,1],0);
        check(HairPositionerPreset.TrySet(scene,manual,out _)&&Near(Vector3.Transform(Vector3.Zero,a.PreviewTransform),new(3,0,0)),"studio group adjustment replaces imported HPOS rather than accumulates");
        var saved=JsonSerializer.Deserialize<HeadPartOffsetSetting>(JsonSerializer.Serialize(scene.HeadPartOffsets.Single()))!;
        check(saved.OwnerIds?.Length==2&&saved.Channels[0]==1,"manual offset serialization retains group ownership");
        check(!ReferenceEquals(scene.CopyForResources().HeadPartOffsets[0].Channels,scene.HeadPartOffsets[0].Channels),"resource copy isolates editable offsets");
        a.ExportedGeometry=true;prior=a.HairPositionerPlacement;
        check(!HairPositionerPreset.TrySet(scene,manual,out _)&&a.HairPositionerPlacement==prior,"baked export adjustment deferred");
        a.ExportedGeometry=false;
        scene.GeometryEquivalentExportPath="inspection-only.nif";
        check(HairPositionerPreset.TrySet(scene,manual,out _),"inspection-only Export equivalence does not suppress original-mesh HPOS");
        scene.GeometryEquivalentExportPath=null;
        var rotated=Piece("Rotated",2,3,"Test.esp|000804");
        var frame=Matrix4x4.CreateRotationZ(.4f)*Matrix4x4.CreateTranslation(2,3,4);
        rotated.ToHead=frame;rotated.SkinBindings=[new("NPC Head [Head]",frame,[(0,1f),(1,1f)])];
        var other=new FaceScene{JslotHash="test-preset"};other.Parts.Add(rotated);
        var nonuniform=new HeadPartOffsetSetting("HPOS",[1,2,3,10,20,30,1.2f,.9f,1],1);
        check(HairPositionerPreset.TrySet(other,nonuniform,out _)&&Near(Vector3.Transform(Vector3.UnitX,rotated.PreviewTransform),
            Vector3.Transform(Vector3.UnitX,rotated.SkinLocalPlacement*frame)),"nonidentity bind and rotated nonuniform HPOS agree in both paths");
        var unchanged=rotated.HairPositionerPlacement;
        rotated.ToHead=Matrix4x4.CreateRotationZ(-.4f)*Matrix4x4.CreateTranslation(2,3,4);
        check(!HairPositionerPreset.TrySet(other,nonuniform,out _)&&rotated.HairPositionerPlacement==unchanged,"different bind conventions reject divergent requested map atomically");
        check(HairPositionerPreset.TrySet(other,new("HPOS",[0,0,1,0,0,0,1,1,1],0),out _),"different bind conventions can agree on a pure Z translation");
        rotated.SkinBindings=[new("SMP Hair Bone",frame,[(0,1f),(1,1f)])];
        check(!HairPositionerPreset.TrySet(other,nonuniform,out _),"unrelated fallback skin bone not pooled as head");
        var additional=Piece("Second hair",0,3,"Test.esp|000805");scene.Parts.Add(additional);
        check(HairPositionerPreset.Targets(scene,"HPOS").Length==0,"multiple independent roots in one slot are not merged");scene.Parts.Remove(additional);
        var before=a.HairPositionerPlacement;
        check(!HairPositionerPreset.TrySetMany(scene,[manual with{Channels=[2,0,0,0,0,0,1,1,1]},new("HPOS_B",[100,0,0,0,0,0,1,1,1],0)],out _)&&a.HairPositionerPlacement==before,"multi-target adjustment rejects invalid group before commit");
        var resourceSaved=scene.HeadPartOffsets.Single();
        scene.SourceHashes[a.Source]="changed-nif";
        check(!HairPositionerPreset.TrySet(scene,resourceSaved,out _),"changed resource fingerprint prevents automatic restoration");
        var reconnect=new FaceScene{JslotHash="test-preset"};reconnect.Parts.AddRange([a.CopyForResources(),b.CopyForResources()]);
        reconnect.SourceHashes[a.Source]="changed-nif";
        HairPositionerPreset.Restore(reconnect,resourceSaved,"test-preset");
        check(reconnect.DeferredHeadPartOffsets.Count==1&&reconnect.DeferredHeadPartOffsets[0].Channels.SequenceEqual(resourceSaved.Channels),"deferred adjustment retains exact saved values");
        var visibility=HeadPartVisibilitySetting.From(scene,a);
        HeadPartVisibilitySetting.Restore(reconnect,[visibility]);
        check(reconnect.Parts[0].UserPreviewHidden&& !reconnect.Parts[1].UserPreviewHidden,"session visibility restores verified shape only");
        reconnect.SourceHashes[a.Source]="other-nif";reconnect.Parts[0].UserPreviewHidden=false;
        HeadPartVisibilitySetting.Restore(reconnect,[visibility]);
        check(!reconnect.Parts[0].UserPreviewHidden&&reconnect.DeferredHeadPartVisibility.Count==1,"changed shape visibility deferred");
        using var cancelled=new CancellationTokenSource();cancelled.Cancel();bool cancelledRead=false;
        try{TriFace.Read("not-opened.tri",cancellation:cancelled.Token);}catch(OperationCanceledException){cancelledRead=true;}
        check(cancelledRead,"TRI parser honors cancelled token before accessing path");
        using var fields=JsonDocument.Parse("""{"actor":{"hairColor":0,"futureField":1},"unknownRoot":{},"morphs":{"sculpt":[]}}""");
        check(PresetHeadAudit.UnknownFields(fields.RootElement).SequenceEqual(new[]{"actor.futureField","unknownRoot"}),"unknown field diagnostic includes nested path");
        using var shape=JsonDocument.Parse("""{"headParts":{},"transforms":[{"node":"Head","keys":[{"values":[{"key":999,"data":0}]}]}]}""");
        check(PresetHeadAudit.StructureIssues(shape.RootElement).Contains("headParts: expected array")&&PresetHeadAudit.NumericKeyIssues(shape.RootElement).Any(v=>v.EndsWith("999")),"known path type mismatch and unknown numeric key are inventoried");
        check(!ImportOverview.IsIncompleteMaterial("Face overlay informational (inactive/default-like property): Face [Ovl0] / 1:-1 / 0"),"informational inactive material does not count as failure");
        using var sculpt=JsonDocument.Parse("""{"sculpt":[{"host":"empty.tri","vertices":3,"data":[]},{"host":"zero.tri","vertices":3,"data":[[0,0,0,0]]},{"host":"real.tri","vertices":3,"data":[[1,0,0,1]]}]}""");
        var sculptNotes=new List<string>();new RaceMenuSculpt(sculpt.RootElement,sculptNotes,default).Report(0);
        check(sculptNotes.Count(n=>n.StartsWith("Sculpt not applied:"))==1&&sculptNotes.Any(n=>n.EndsWith("real.tri")),"empty and zero sculpt hosts do not report missing deformation");
        var ownerEye=new FacePart{Name="Eyes"};var lens=new FacePart{Name="Lens",OwnerAncestorNames=["Eyes"]};var lash=new FacePart{Name="Lashes"};
        var groups=HeadPartShapeMapping.ProvenGroups([("eyes","Eyes"),("lashes","Lashes")],[ownerEye,lens,lash]);
        check(groups["eyes"].Length==2&&groups["lashes"].Single()==lash,"unique owner ancestor supports multiple shapes");
        lens.OwnerAncestorNames=["Eyes","Lashes"];
        groups=HeadPartShapeMapping.ProvenGroups([("eyes","Eyes"),("lashes","Lashes")],[ownerEye,lens,lash]);
        check(groups["eyes"].Length==1&&groups["lashes"].Length==1,"conflicting ancestor ownership not guessed");
        check(new FacePart{Name="LensFemaleRight",HeadPartType=2}.PreviewRole==PreviewPartRole.EyeLens&&
            new FacePart{Name="EyesFemaleShadows",HeadPartType=2}.PreviewRole==PreviewPartRole.EyeShadow&&
            new FacePart{Name="EmoEyesSad",HeadPartId="ErinRace.esm|001234"}.PreviewRole==PreviewPartRole.ExpressionAuxiliary,"compound head-part render roles kept distinct");
    }
}
