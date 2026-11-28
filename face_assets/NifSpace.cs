using System.IO;
using System.Numerics;
using NiflySharp.Structs;

namespace FaceAssets;

// One boundary for Nifly 1.1.0 Matrix33 -> System.Numerics row-vector matrices.
// NIF native rotation acts on column vectors. The decoder's named Matrix33
// fields, as verified against the serialized amb.nif skin matrices, already
// give the row-vector representation when placed in M11,M12,... order.
// Do not transpose this again. Translation is in M41..M43, not transposed.
// Same Matrix33 representation is used by NiAVObject and NiSkinData.
// See docs/SHARED-HEAD-BIND-R4.4-KO.md for independent bind closure evidence.
internal static class NifSpace
{
    internal static Matrix4x4 Rotation(Matrix33 r)
    {
        if(new[]{r.M11,r.M12,r.M13,r.M21,r.M22,r.M23,r.M31,r.M32,r.M33}.Any(x=>!float.IsFinite(x)))
            throw new InvalidDataException("Non-finite NIF rotation.");
        var m=new Matrix4x4(r.M11,r.M12,r.M13,0,r.M21,r.M22,r.M23,0,r.M31,r.M32,r.M33,0,0,0,0,1);
        if(!Matrix4x4.Invert(m,out _))throw new InvalidDataException("Singular NIF rotation.");
        return m;
    }

    internal static Matrix4x4 Transform(Matrix33 rotation,Vector3 translation,float scale)
    {
        if(!FaceScene.Finite(translation)||!float.IsFinite(scale)||Math.Abs(scale)<.00001||Math.Abs(scale)>1000)
            throw new InvalidDataException("Invalid NIF transform.");
        return Matrix4x4.CreateScale(scale)*Rotation(rotation)*Matrix4x4.CreateTranslation(translation);
    }
}
