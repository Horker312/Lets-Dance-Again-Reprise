using System.Numerics;
using System.Runtime.InteropServices;
using System.Security.Cryptography;

namespace FaceAssets;

// The static vertex stream is shared between the renderer and regression
// fixtures. Preserve authored UV (including tiled/negative values), index
// correspondence and material-gated colors. No gaze adjustment or UV flip.
public static class PreviewVertexPayload
{
    public static float[] PackStatic(FacePart face)
    {
        int n=face.Reference.Length;
        var data=new float[checked(n*7)];
        bool colors=face.Colors.Length==n;
        bool rgb=(face.Lighting.Flags2&32)!=0&&colors;
        bool alpha=(face.Lighting.Flags&8)!=0&&colors;
        bool eye=face.EyeParameters.Length==n;
        for(int i=0;i<n;i++)
        {
            var uv=face.UV.Length>i?face.UV[i]:Vector2.Zero;
            var c=rgb?face.Colors[i]:Vector4.One;
            int j=i*7;
            data[j]=uv.X;data[j+1]=uv.Y;data[j+2]=c.X;data[j+3]=c.Y;data[j+4]=c.Z;
            data[j+5]=alpha?face.Colors[i].W:1;
            data[j+6]=eye?face.EyeParameters[i]:0;
        }
        return data;
    }
    public static string Hash<T>(T[] values) where T:unmanaged => Convert.ToHexString(SHA256.HashData(MemoryMarshal.AsBytes(values.AsSpan())));
}
