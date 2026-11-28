using System.Buffers.Binary;
using System.IO;
using System.Numerics;
using System.Runtime.InteropServices;
using System.Security.Cryptography;
using System.Text.Json;
using FaceAssets;
using FacialStudio.OpenGl;

internal static partial class Program
{
    static void CheckRenderFidelity(string folder,Action<bool,string> check)
    {
        FacePart Part(string name,int type,uint flags,uint flags2,ushort alpha)=>new(){Name=name,AlphaFlags=alpha,
            Lighting=PreviewMaterial.Default with{Type=type,Flags=flags,Flags2=flags2,HasAuthoredDepth=true}};
        var eye=Part("MaleEyesHumanOcean",1,0x82400383,0x02008191,0x10ED);
        var hair=Part("HairMaleRedguard2",6,0x8E44030B,0x000081A1,0x12ED);
        var brow=Part("00KLH_BrowsMaleHumanoid01",6,0x8E440303,0x00008180,0x10ED);
        check(eye.PreviewRole==PreviewPartRole.Eye&&PreviewOrdering.SortTranslucentTriangles(eye)&&
            PreviewOrdering.DepthState(eye)==(true,true),"standalone amb-style eye has authored depth write and triangle ordering");
        check(hair.IsPreviewHair&&PreviewOrdering.DepthState(hair)==(true,true)&&
            PreviewOrdering.SortTranslucentTriangles(hair),"authored blended hair retains depth write");
        check(brow.PreviewRole==PreviewPartRole.Brow&&PreviewOrdering.DepthState(brow)==(true,false)&&
            PreviewOrdering.SortTranslucentTriangles(brow),"brow retains separate depth and triangle ordering");
        eye.AlphaFlags|=PreviewOrdering.NoSorter;
        check(!PreviewOrdering.SortTranslucentTriangles(eye),"No Sorter retains authored triangle order");
        check(PreviewOrdering.DiscardInvisibleDepth(eye)&&PreviewOrdering.DiscardInvisibleDepth(hair)&&
            !PreviewOrdering.DiscardInvisibleDepth(brow),"zero coverage guard applies only to depth-writing straight-alpha shapes");
        var additive=Part("additive",1,0x80000000,1,(ushort)(1|(6<<1)|(0<<5)));
        var unusual=Part("dest-color",1,0x80000000,1,(ushort)(1|(4<<1)|(7<<5)));
        check(!PreviewOrdering.DiscardInvisibleDepth(additive)&&!PreviewOrdering.DiscardInvisibleDepth(unusual),
            "do not discard zero alpha for authored non-source-over modes");
        var anchors=new[]{(Id:0,Depth:5f,Anchor:false),(Id:1,Depth:1f,Anchor:false),(Id:2,Depth:0f,Anchor:true),
            (Id:3,Depth:7f,Anchor:false),(Id:4,Depth:2f,Anchor:false),(Id:5,Depth:-1f,Anchor:true)};
        check(PreviewOrdering.Blended(anchors,p=>p.Depth,p=>p.Anchor).Select(p=>p.Id).SequenceEqual(new[]{1,0,2,4,3,5}),
            "no-sort anchors remain fixed; ordinary runs stable by depth");
        check(PreviewOrdering.Blended(anchors,p=>p.Depth,p=>false).SequenceEqual(anchors.OrderBy(p=>p.Depth)),"without anchors retain existing order policy");
        var payloadPart=new FacePart{Reference=[Vector3.Zero,Vector3.One],UV=[new(-.25f,1.75f),new(.5f,-.5f)],
            Colors=[new(.2f,.3f,.4f,0),new(.5f,.6f,.7f,.8f)],EyeParameters=[0,1],
            Lighting=PreviewMaterial.Default with{Flags=8,Flags2=32}};
        check(PreviewVertexPayload.PackStatic(payloadPart).SequenceEqual(new float[]{-.25f,1.75f,.2f,.3f,.4f,0,0,.5f,-.5f,.5f,.6f,.7f,.8f,1}),
            "indexed payload preserves UV and RGBA without flipping, limiting or permuting");
        payloadPart.Lighting=PreviewMaterial.Default;
        check(PreviewVertexPayload.PackStatic(payloadPart).SequenceEqual(new float[]{-.25f,1.75f,1,1,1,1,0,.5f,-.5f,1,1,1,1,1}),"unused colors do not affect GPU input");
        var synthetic=new FacePart{AlphaFlags=1};
        check(PreviewOrdering.DepthState(synthetic)==(true,false),"unshaded synthetic fallback retains R4.1 state");
        check(PreviewOrdering.DepthState(Part("write-only",0,0,1,0))==(false,true)&&
            PreviewOrdering.DepthState(Part("no-depth",0,0,0,0))==(false,false),"authored depth test and write are independent");
        var mesh=new FacePart{Reference=[new(-1,0,-1),new(1,0,1),new(0,1,0)],
            Positions=[new(-1,0,-1),new(1,0,1),new(0,1,0)],Indices=[0,1,2]};
        var scratch=new int[mesh.Indices.Length];var order=new (float depth,int index)[1];var depths=new float[mesh.Positions.Length];
        PreviewOrdering.SortTriangles(mesh.Indices,mesh.Positions,Vector3.UnitZ,scratch,order,depths);
        check(scratch.SequenceEqual(mesh.Indices),"reused sorting workspace preserves topology");
        int[] original=[0,1,2,3,4,5];
        Vector3[] layers=[new(0,0,2),new(1,0,2),new(0,1,2),new(0,0,-2),new(1,0,-2),new(0,1,-2)];
        int[] sorted=new int[6];var workspace=new (float depth,int index)[2];var vertexDepth=new float[6];
        PreviewOrdering.SortTriangles(original,layers,Vector3.UnitZ,sorted,workspace,vertexDepth);
        check(sorted.SequenceEqual(new[]{3,4,5,0,1,2}),"back to front sorted, winding preserved");
        PreviewOrdering.SortTriangles(original,layers,-Vector3.UnitZ,sorted,workspace,vertexDepth);
        check(sorted.SequenceEqual(original)&&original.SequenceEqual(new[]{0,1,2,3,4,5}),"reused workspace handles camera reversal without modifying source");
        var view=Matrix4x4.CreateLookAt(new(0,0,10),Vector3.Zero,Vector3.UnitY);
        var clip=RenderCamera.HeadClip([mesh],view,.01f,1000);
        check(clip.Near>1&&clip.Near<10&&clip.Far>11&&clip.Far<1000,"head-only camera bounds retain all geometry and improve clip range");
        using var aliases=JsonDocument.Parse("""{"bodyMorphs":[{"name":"HPOS_pivot","keys":[{"key":"HairPositioner","value":0}]},{"name":"HPOS_B_pivot","keys":[{"key":"HairPositioner","value":2}]}]}""");
        var parsed=HairPositionerPreset.Read(aliases.RootElement,[]);
        check(!parsed.Groups["HPOS"].Invalid&&!parsed.Groups["HPOS_B"].Invalid&&parsed.Groups["HPOS_B"].Pivot==2,"actual lowercase pivot spelling accepted");
        using var conflict=JsonDocument.Parse("""{"bodyMorphs":[{"name":"HPOS_Pivot","keys":[{"key":"HairPositioner","value":0}]},{"name":"HPOS_pivot","keys":[{"key":"HairPositioner","value":2}]}]}""");
        check(HairPositionerPreset.Read(conflict.RootElement,[]).Groups["HPOS"].Invalid,"case aliases cannot hide conflicting saved values");
        string Cube(string name,bool declaredDepth=false,bool truncated=false)
        {
            var header=new byte[128];void U(int i,uint v)=>BinaryPrimitives.WriteUInt32LittleEndian(header.AsSpan(i),v);
            U(0,0x20534444);U(4,124);U(8,0x2100fu|(declaredDepth?0x800000u:0));U(12,2);U(16,2);U(20,8);U(24,7);U(28,2);
            U(76,32);U(80,0x41);U(88,32);U(92,0xff0000);U(96,0xff00);U(100,0xff);U(104,0xff000000);U(108,0x401008);U(112,0xfe00);
            byte[] pixels=Enumerable.Range(0,6).SelectMany(i=>Enumerable.Repeat(new byte[]{(byte)(i+1),2,3,255},4).SelectMany(x=>x).Concat(new byte[]{4,5,(byte)(i+10),255})).ToArray();
            string path=Path.Combine(folder,name+".dds");File.WriteAllBytes(path,header.Concat(truncated?pixels[..^1]:pixels).ToArray());return path;
        }
        var cube=DdsTexture.ReadCube(Cube("r42-raw-cube"),128,120);
        check(cube.Count==6&&cube.Select((m,i)=>m.Length==2&&m[0].Side==2&&m[0].Rgba.Take(4).SequenceEqual(new byte[]{3,2,(byte)(i+1),255})&&
            m[1].Side==1&&m[1].Rgba.SequenceEqual(new byte[]{(byte)(i+10),5,4,255})).All(x=>x),"six raw cube faces, authored mips, RGBA order and reserved depth preserved");
        void Reject(string path,string label){try{DdsTexture.ReadCube(path,128,120);}catch(InvalidDataException){check(true,label);return;}check(false,label);}
        Reject(Cube("r42-volume",declaredDepth:true),"declared volume depth not accepted as cube");
        Reject(Cube("r42-truncated",truncated:true),"truncated cube still rejected");
    }

    // Baseline from direct independent inspection of the user's original fixture,
    // not from the Studio loader. No asset is bundled in the source distribution.
    static int CheckAmbNifFixture(string path)
    {
        static string Hash<T>(T[] a) where T:unmanaged=>Convert.ToHexStringLower(SHA256.HashData(MemoryMarshal.AsBytes(a.AsSpan())));
        if(Convert.ToHexStringLower(SHA256.HashData(File.ReadAllBytes(path)))!="80bee2fd398e39028e35926ffcf7ce7c9a6362f9256e78892a5dacefafa2ea7d")
            throw new InvalidDataException("Expected exact supplied amb.nif fixture.");
        var scene=FaceScene.Load(path);
        var expected=new (int Vertices,int Triangles,string Position,string UV,string Topology)[]{
            (141,188,"e353dadb3635ae8f34a22a0f8588be6cc8918095e2685b376459c291b7144aae","e8908572fa37addf426c328a9fbcda645e280936a83bd90caa7236a1fe5d3e67","adaee316ef6e1eb3e8580db883a50da7494964f3a590484ce69edfa57b8d8866"),
            (3598,6992,"f3be04f2c2c186e8af58222433b39f7e45e20eee3a15ae56025f253548f6d362","fe8bf9af6f9b685313e7520640c786b31b2dee1faeb9c7c698a0c379c205a79f","49eb94d9c35d078c599280c6a758bc3531f322eaa2987e539bfd577e8ebe5e97"),
            (205,336,"1f1f0e78e48b6130438e5e3b5a8b1c7cd4878f50c5274ca20c171a1c68479621","73d9500cc73c7f91e8133b4aeb4f141b4460e107b261138c1253e3f4c94cd064","f7668ee30d827623279abda372142423df2181f35eb9922d04347638115f19c9"),
            (186,214,"aadb487fdcffa1e9d88d85783daf2a5fc8df9a2c9a9fd3c7eb97e52bc32da08e","06bc8331a44246b46b76d5708cef43231ee225fd28198d725f36b070203c31a3","aa7faca7300824f26facf411c14deae1ba0319543c8d9b384537aeb159d7153c"),
            (318,536,"8cffd64da42c547f524f9a3c79dc3712b997bc02fd8d79ef93c1672de84dae58","36f921ab65786bc590800e9d28673f66a51ea32ea81c1cb8c1155590ba3f9292","d8c55b4df515513034269699faa6d9dc0324f893585eb67fc6640d772903fbb8")};
        bool ok=scene.Parts.Count==expected.Length;
        foreach(var e in expected)
        {
            var p=scene.Parts.Single(x=>x.Reference.Length==e.Vertices);
            var triples=p.Indices.Chunk(3).Select(t=>{int k=Array.IndexOf(t,t.Min());return (A:t[k],B:t[(k+1)%3],C:t[(k+2)%3]);}).OrderBy(t=>t).SelectMany(t=>new[]{t.A,t.B,t.C}).ToArray();
            bool pos=Hash(p.Reference)==e.Position,uv=Hash(p.UV)==e.UV,tri=p.Indices.Length==e.Triangles*3&&Hash(triples)==e.Topology;
            ok&=pos&&uv&&tri;
            Console.WriteLine($"{p.Name}: position={pos}; UV={uv}; oriented indexed topology={tri}; role={p.PreviewRole}");
            Console.WriteLine(FacePartDiagnostics.Describe(p));
        }
        ok&=CheckAmbBindFrames(scene);
        return ok?0:1;
    }
}
