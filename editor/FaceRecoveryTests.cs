using System.IO;
using System.Numerics;
using System.Text.Json;
using FaceAssets;

namespace DanceStudio;

// Run after --assembly-smoke creates the isolated missing-principal fixture.
internal static class FaceRecoveryTests
{
    public static void Run(string fixture)
    {
        using var json=JsonDocument.Parse(File.ReadAllText(fixture));
        string Read(string key)=>json.RootElement.GetProperty(key).GetString()!;
        var slot=Read("slot");var root=Read("root");
        var missing=RaceMenuImport.Load(slot,root).Scene;
        var restored=RaceMenuImport.Load(slot,root,true,Read("export")).Scene;
        var unbound=RaceMenuImport.Load(slot,root,true,Read("unbound")).Scene;
        var head=restored.Parts.Single(p=>p.HeadPartType==1);
        var mixed=RaceMenuImport.Load(Read("mixedSlot"),root,true,Read("unbound")).Scene;
        var mixedBound=RaceMenuImport.Load(Read("mixedSlot"),root,true,Read("export")).Scene;
        void Check(bool success,string label)
        {
            if(!success)throw new InvalidOperationException(label);
            Console.WriteLine("PASS "+label);
        }
        Check(!missing.HasHeadBind&&restored.HasHeadBind&&!unbound.HasHeadBind,
            "Only the verified Export restores the common head bind");
        var render=new DanceRenderScene();
        var custom=new Rig{SkeletonOnly=true,Names=["NPC Root [Root]","NPC Head [Head]"],Parents=[-1,0],
            Reference=[new(Vector3.Zero,Quaternion.Identity,Vector3.One),new(new(0,0,20),Quaternion.Identity,Vector3.One)]};
        foreach(var rig in new[]{Rig.Load(Rig.BuiltinId),custom})
        {
            render.SetRig(rig);
            render.SetFace(missing);
            Check(render.Faces.Count==0,"Missing principal is not attached to the rig");
            render.SetFace(restored);
            var frame=render.Frame(true);
            Check(render.Faces.Contains(head)&&frame.Faces.TryGetValue(head,out var pose)&&pose.Positions.Length>0&&
                pose.Positions.Select(p=>Vector3.Transform(p,pose.Model)).All(FaceScene.Finite),
                "Restored principal reaches Dance Studio draw poses ("+(rig.SkeletonOnly?"custom":"default")+")");
            int headIndex=Array.IndexOf(rig.Names,"NPC Head [Head]");
            var world=rig.World(rig.Reference);
            var initial=frame.Faces[head];
            var before=Vector3.Transform(initial.Positions[0],initial.Model);
            world[headIndex]=world[headIndex] with{T=world[headIndex].T+new Vector3(2,3,4)};
            render.Update(world,false);
            var moved=render.Frame(true).Faces[head];
            Check(Vector3.Distance(Vector3.Transform(moved.Positions[0],moved.Model),before+new Vector3(2,3,4))<.001f,
                "Recovered head follows the current head-bone translation");
            render.SetFace(unbound);
            Check(render.Faces.Count==0&&render.Frame(true).Faces.Count==0,"Unbound export is not attached to the rig");
            render.SetFace(mixed);
            var mixedHead=mixed.Parts.Single(p=>p.HeadPartType==1);
            var mixedEye=mixed.Parts.Single(p=>p.HeadPartType==2);
            Check(mixed.HasHeadBind&&mixedHead.HasPrimitives&&mixedHead.ExportRecoveryBindingUnverified&&
                !render.Faces.Contains(mixedHead)&&!render.Frame(true).Faces.ContainsKey(mixedHead)&&render.Faces.Contains(mixedEye),
                "Bound eye remains visible but cannot authorize unbound recovered principal ("+(rig.SkeletonOnly?"custom":"default")+")");
            render.SetFace(mixedBound);
            Check(render.Faces.Contains(mixedBound.Parts.Single(p=>p.HeadPartType==1)),"Own verified principal bind works alongside a bound eye");
        }
        // Same reference transforms with two quantized skin weights. The
        // accepted 0.99 total must not shrink geometry or bone translations.
        var weightedRig=new Rig{SkeletonOnly=true,Names=["NPC Root [Root]","NPC Head [Head]","NPC Jaw [Jaw]"],Parents=[-1,0,1],
            Reference=[new(Vector3.Zero,Quaternion.Identity,Vector3.One),new(new(0,0,20),Quaternion.Identity,Vector3.One),
                new(Vector3.Zero,Quaternion.Identity,Vector3.One)]};
        var weightedScene=new FaceScene{HasHeadBind=true};
        var weighted=new FacePart{Name="Weighted",HeadPartType=1,Reference=[Vector3.Zero,Vector3.UnitX,Vector3.UnitY],
            Indices=[0,1,2],Normals=[Vector3.UnitZ,Vector3.UnitZ,Vector3.UnitZ]};
        weighted.SkinBindings.Add(new("NPC Head [Head]",Matrix4x4.Identity,[(0,.495f),(1,.495f),(2,.495f)]));
        weighted.SkinBindings.Add(new("NPC Jaw [Jaw]",Matrix4x4.Identity,[(0,.495f),(1,.495f),(2,.495f)]));
        weightedScene.Parts.Add(weighted);weightedScene.Apply(null);
        render.SetRig(weightedRig);render.SetFace(weightedScene);
        var current=weightedRig.World(weightedRig.Reference);render.Update(current,false);
        var neutral=render.Frame(true).Faces[weighted];
        Check(neutral.Positions.Zip(weighted.Reference).All(p=>Vector3.Distance(p.First,p.Second)<.0001f),"Accepted quantized weights preserve neutral geometry");
        current=current.ToArray();current[2]=current[2] with{T=current[2].T+new Vector3(4,0,0)};
        render.Update(current,false);
        Check(render.Frame(true).Faces[weighted].Positions.Zip(weighted.Reference).All(p=>Vector3.Distance(p.First,p.Second+new Vector3(2,0,0))<.0001f),
            "Accepted quantized weights preserve jaw translation");
        // Rest geometry can be replaced without replacing the current pose array.
        // Normals must be transported from the new basis, not the old cache.
        weighted.Reference=[Vector3.Zero,Vector3.UnitX,Vector3.UnitZ];
        var expected=PreviewNormals.Evaluate(weighted,weighted.Positions);
        render.Update(current,false);
        var actual=render.Frame(true).Faces[weighted].Normals!;
        Check(actual.Zip(expected).All(p=>Vector3.Distance(p.First,p.Second)<.0001f),"Skin normal cache refreshes when rest geometry changes");
    }
}
