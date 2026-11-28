using System.IO;
using System.Numerics;
using FaceAssets;
using NiflySharp;
using NiflySharp.Blocks;
using NiflySharp.Structs;

internal static partial class Program
{
    // A 90-degree rotation (as represented by Nifly's Matrix33 fields) must
    // not silently become -90 degrees when crossing into System.Numerics.
    static void CheckNifBindConvention(string folder,Action<bool,string> check)
    {
        static bool Near(Vector3 a,Vector3 b)=>Vector3.Distance(a,b)<.0001f;
        var z=new Matrix33{M11=0,M12=1,M13=0,M21=-1,M22=0,M23=0,M31=0,M32=0,M33=1};
        var x=new Matrix33{M11=1,M12=0,M13=0,M21=0,M22=0,M23=1,M31=0,M32=-1,M33=0};
        var translate=new Vector3(2,3,4);
        var head=NifSpace.Transform(z,translate,2);
        check(Near(Vector3.Transform(Vector3.UnitX,head),new(2,5,4)),"NIF row-vector rotation direction, scale and translation");
        check(Near(Vector3.Transform(Vector3.Zero,head),translate),"translation remains in destination coordinates");
        var local=NifSpace.Transform(x,new(1,0,0),1);
        check(Near(Vector3.Transform(Vector3.UnitY,local*head),new(2,5,6)),"NIF hierarchy applies noncommuting local then parent rotations");
        bool rejected=false;
        try{NifSpace.Transform(z,Vector3.Zero,0);}catch(InvalidDataException){rejected=true;}
        check(rejected,"invalid NIF scale guard retained");
        rejected=false;
        try{NifSpace.Rotation(new Matrix33{M11=1,M22=1,M33=0});}catch(InvalidDataException){rejected=true;}
        check(rejected,"singular NIF rotation guard retained");

        // Round-trip a rotated NIF node and attached unskinned shape through
        // both consumers. Unlike an identity rotation this catches sign errors.
        var version=NiVersion.GetSSE();var file=new NifFile(version,true);
        var root=file.GetRootNode();root.Rotation=new(){M11=1,M22=1,M33=1};root.Scale=1;root.Translation=Vector3.Zero;
        var bone=new NiNode{Name=new NiStringRef("NPC Head [Head]"),Rotation=z,Translation=translate,Scale=2};
        root.Children.AddBlockRef(file.AddBlock(bone));
        var shape=new BSTriShape{Name=new NiStringRef("Rotated attachment"),Rotation=x,Translation=new(1,0,0),Scale=1};
        shape.Create(version,[Vector3.Zero,Vector3.UnitX,Vector3.UnitY],
            [new(){V1=0,V2=1,V3=2}],[new(){U=0,V=0},new(){U=1,V=0},new(){U=0,V=1}],
            [Vector3.UnitZ,Vector3.UnitZ,Vector3.UnitZ]);
        shape.IsSkinned=false;shape.CalcDataSizes(version);bone.Children.AddBlockRef(file.AddBlock(shape));
        string path=Path.Combine(folder,"r44-rotated-node.nif");
        if(file.Save(path,new NifFileSaveOptions{SortBlocks=false,RemoveUnreferencedBlocks=false})!=0)
            throw new InvalidDataException("Could not save NIF bind fixture.");
        var node=NifHierarchyReader.Read(path).Single(n=>n.Name=="NPC Head [Head]");
        var nodeTransform=Matrix4x4.CreateScale(node.Scale)*Matrix4x4.CreateFromQuaternion(node.Rotation)*Matrix4x4.CreateTranslation(node.Translation);
        check(Near(Vector3.Transform(Vector3.UnitX,nodeTransform),new(2,5,4)),"NIF skeleton reader uses same forward rotation as face importer");
        var part=FaceScene.Load(path).Parts.Single();
        check(Near(Vector3.Transform(Vector3.UnitY,part.OriginalWorld),new(2,5,6))&&
            Near(Vector3.Transform(Vector3.UnitY,part.PreviewTransform),new(1,0,1)),"hierarchical attachment is placed in the unique head frame");
        // HairPositioner, exported material and weighted skin paths must not
        // need independent rotation conventions. Existing HeadFidelityChecks
        // cover genuine mismatched frames and stale resource fingerprints.
    }

    // Values extracted independently from the exact user-supplied amb.nif
    // (raw SkinData rotation rows, native column-vector point evaluation).
    // The fixture is not bundled with the source; no test is run during packaging.
    static bool CheckAmbBindFrames(FaceScene scene)
    {
        var expected=new (int Count,Vector3 First)[]{
            (141,new(-1.63771811f,8.90383332f,.18334790f)),
            (3598,new(3.73598486f,-2.17508709f,-5.05971881f)),
            (205,new(4.27564556f,5.88678259f,7.30199115f)),
            (186,new(-2.54976557f,8.33086524f,4.56653799f)),
            (318,new(4.12512262f,7.80247263f,4.96186399f))};
        bool ok=true;
        foreach(var (count,first) in expected)
        {
            var part=scene.Parts.Single(p=>p.Reference.Length==count);
            var head=part.SkinBindings.Single(b=>b.Name=="NPC Head [Head]");
            var transformed=Vector3.Transform(part.Reference[0],part.PreviewTransform);
            float error=Vector3.Distance(transformed,first);
            // This would have failed in R4.3 even though the raw-geometry hashes passed.
            bool agrees=part.ToHead==head.Bind&&error<.0001f;
            ok&=agrees;
            Console.WriteLine($"{part.Name}: canonical head bind={agrees}; independent vertex[0] error={error:R}");
        }
        var face=scene.Parts.Single(p=>p.Reference.Length==3598);
        var hair=scene.Parts.Single(p=>p.Reference.Length==205);
        if(!FacePartDiagnostics.TryHeadToSpine(face,out var a)||!FacePartDiagnostics.TryHeadToSpine(hair,out var b))return false;
        float translation=Vector3.Distance(a.Translation,b.Translation),rotation=FacePartDiagnostics.LinearDifference(a,b);
        ok&=translation<.0001f&&rotation<.00001f;
        Console.WriteLine($"amb face/hair shared Head -> Spine2: translation difference={translation:R}; linear max difference={rotation:R}");
        return ok;
    }
}
