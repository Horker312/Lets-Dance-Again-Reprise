// SPDX-License-Identifier: GPL-3.0-only
// Adapted from Sky Inspector's FaceGen bind-table algorithm. See HOTMAP-NOTICE.md.
using System.IO;
using System.Numerics;
using NiflySharp;
using NiflySharp.Blocks;

namespace FaceAssets;

internal static class ExportBindPose
{
    internal sealed record Skin(Matrix4x4 SkinTransform, int[] Bones, Matrix4x4[] Binds, double[] Weights);
    static bool Informative(Matrix4x4 m) => m.Translation.Length()>1 ||
        Math.Max(Math.Max(Math.Abs(m.M11-1),Math.Abs(m.M22-1)),Math.Abs(m.M33-1))>.02f ||
        Math.Max(Math.Max(Math.Abs(m.M12)+Math.Abs(m.M13),Math.Abs(m.M21)+Math.Abs(m.M23)),
            Math.Abs(m.M31)+Math.Abs(m.M32))>.02f;

    public static Dictionary<BSTriShape,Matrix4x4> Resolve(NifFile file,IEnumerable<BSTriShape> shapes,
        Func<NiAVObject,Matrix4x4> world)
    {
        var skins=new Dictionary<BSTriShape,Skin>();
        var table=new Dictionary<int,(Matrix4x4 Matrix,int Rank)>();
        foreach (var shape in shapes)
        {
            try
            {
                if(file.GetBlock<NiSkinInstance>(shape.SkinInstanceRef) is not { } instance ||
                   file.GetBlock<NiSkinData>(instance.Data) is not { } skin) continue;
                int[] bones=instance.Bones.Indices.ToArray();
                if(bones.Length==0||bones.Length>256||skin.BoneList.Count!=bones.Length)continue;
                var local=skin.SkinTransform;
                var matrix=NifSpace.Transform(local.Rotation,local.Translation,local.Scale);
                if(!Matrix4x4.Invert(matrix,out var inverse))continue;
                var binds=skin.BoneList.Select(b=>NifSpace.Transform(b.SkinTransform.Rotation,b.SkinTransform.Translation,b.SkinTransform.Scale)).ToArray();
                var weights=skin.BoneList.Select(b=>b.VertexWeights is {Count:>0} entries?entries.Sum(w=>(double)w.Weight):(double)b.NumVertices).ToArray();
                skins.Add(shape,new(matrix,bones,binds,weights));
                int rank=Informative(matrix)?2:1;
                for(int i=0;i<bones.Length;i++)
                {
                    int bone=bones[i]; if(bone<0||bone>=file.Blocks.Count)continue;
                    int existing=table.TryGetValue(bone,out var prior)?prior.Rank:0;
                    if(existing==3)continue;
                    if(file.Blocks[bone] is NiNode node)
                    {
                        var placement=world(node);
                        if(Informative(placement)){table[bone]=(placement,3);continue;}
                    }
                    if(existing<rank && Matrix4x4.Invert(binds[i],out var inverseBind))
                    {
                        var estimate=inverseBind*inverse;
                        if(Informative(estimate))table[bone]=(estimate,rank);
                    }
                }
            }
            catch(InvalidDataException) { /* Optional preview transform; existing bind remains valid. */ }
        }
        var result=new Dictionary<BSTriShape,Matrix4x4>();
        foreach(var (shape,skin) in skins)
        {
            int dominant=0;
            for(int i=1;i<skin.Weights.Length;i++)if(skin.Weights[i]>skin.Weights[dominant])dominant=i;
            if(table.TryGetValue(skin.Bones[dominant],out var target))
                result[shape]=skin.Binds[dominant]*target.Matrix;
            else if(Matrix4x4.Invert(skin.SkinTransform,out var fallback))
                result[shape]=fallback;
        }
        return result;
    }
}
