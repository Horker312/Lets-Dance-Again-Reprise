using System.Numerics;

namespace FaceAssets;

public static class PreviewOrdering
{
    public static bool IsTransparent(FacePart p)=>(p.AlphaFlags&1)!=0||p.Opacity<.999f;
    // A synthetic/unshaded material has no serialized Z state. Keep the old
    // preview defaults for it, not for authored lighting shaders.
    public static (bool Test,bool Write) DepthState(FacePart p) => p.Lighting.HasAuthoredDepth
        ? (p.Lighting.ZBufferTest,p.Lighting.ZBufferWrite) : (true,!IsTransparent(p));
    public static bool SortTranslucentTriangles(FacePart p) => IsTransparent(p) &&
        (p.AlphaFlags&NoSorter)==0 && (p.IsPreviewHair || p.PreviewRole is
            PreviewPartRole.Eye or PreviewPartRole.EyeLens or PreviewPartRole.EyeShadow or PreviewPartRole.Lash or PreviewPartRole.Brow);
    // Only the ordinary straight-alpha blend has provably no color effect at
    // zero coverage. Additive, destination-dependent and invalid authored
    // modes are not silently treated as cutouts. This is a preview policy,
    // not a claim about Skyrim's undocumented transparent depth pass.
    public static bool DiscardInvisibleDepth(FacePart p) => DepthState(p).Write && IsTransparent(p) &&
        ((p.AlphaFlags&1)==0 || (((p.AlphaFlags>>1)&15)==6 && ((p.AlphaFlags>>5)&15)==7));
    public static int AlphaTest(FacePart p)=>(p.AlphaFlags&512)!=0?(p.AlphaFlags>>10)&7:0;
    // Only pair exact shared geometry, identical alpha input and a stricter
    // opaque threshold. A similarly named or merely overlapping shape is not proof.
    public static bool ComplementaryHair(FacePart blend,FacePart core)
    {
        if(!DepthState(blend).Test||!DepthState(core).Test||!DepthState(core).Write||
           !blend.IsPreviewHair||!core.IsPreviewHair||!IsTransparent(blend)||IsTransparent(core)||
           (blend.AlphaFlags&1)==0||(blend.AlphaFlags&NoSorter)!=0||(core.AlphaFlags&NoSorter)!=0||
           ((blend.AlphaFlags>>1)&15)!=6||((blend.AlphaFlags>>5)&15)!=7||blend.Opacity!=core.Opacity||blend.Opacity<=0||
           AlphaTest(blend) is not (4 or 6)||AlphaTest(core) is not (4 or 6)||
           core.AlphaReference<=blend.AlphaReference||blend.Lighting.Type!=core.Lighting.Type||
           blend.Lighting.UvOffset!=core.Lighting.UvOffset||blend.Lighting.UvScale!=core.Lighting.UvScale||
           blend.Lighting.DoubleSided!=core.Lighting.DoubleSided||
           (blend.Lighting.Flags&8)!=(core.Lighting.Flags&8)||
           string.IsNullOrEmpty(blend.TexturePath)||!blend.TexturePath.Equals(core.TexturePath,StringComparison.OrdinalIgnoreCase)||
           blend.ErinTintedDiffuse!=null||core.ErinTintedDiffuse!=null||
           blend.Reference.Length==0||!blend.Reference.AsSpan().SequenceEqual(core.Reference)||
           !blend.Indices.AsSpan().SequenceEqual(core.Indices)||!blend.UV.AsSpan().SequenceEqual(core.UV))return false;
        if((blend.Lighting.Flags&8)==0)return true;
        return blend.Colors.Length==core.Colors.Length&&blend.Colors.Select(v=>v.W).SequenceEqual(core.Colors.Select(v=>v.W));
    }
    // View-space Z increases toward the camera. Stable tie-break by authored
    // triangle index; positions and original index buffer are never rewritten.
    public static int[] SortTriangles(int[] indices,Vector3[] positions,Vector3 depthAxis)
    {
        var sorted=new int[indices.Length];
        SortTriangles(indices,positions,depthAxis,sorted,new (float depth,int index)[indices.Length/3],new float[positions.Length]);
        return sorted;
    }
    // Renderer keeps these workspaces per part, so a moving camera does not
    // allocate two large arrays per sort. Never alias authored indices.
    public static void SortTriangles(int[] indices,Vector3[] positions,Vector3 depthAxis,int[] sorted,
        (float depth,int index)[] order,float[] vertexDepth)
    {
        int count=indices.Length/3;
        if(indices.Length%3!=0||ReferenceEquals(indices,sorted)||sorted.Length!=indices.Length||
            order.Length!=count||vertexDepth.Length!=positions.Length)throw new ArgumentException("Invalid triangle sort workspace.");
        for(int i=0;i<positions.Length;i++)vertexDepth[i]=Vector3.Dot(positions[i],depthAxis);
        for(int i=0;i<count;i++){
            int k=i*3;
            float depth=(vertexDepth[indices[k]]+vertexDepth[indices[k+1]]+vertexDepth[indices[k+2]])/3;
            order[i]=(float.IsFinite(depth)?depth:0,i);
        }
        Array.Sort(order,static (a,b)=>{int d=a.depth.CompareTo(b.depth);return d!=0?d:a.index.CompareTo(b.index);});
        for(int i=0;i<count;i++)Array.Copy(indices,order[i].index*3,sorted,i*3,3);
    }
    public const ushort NoSorter = 1 << 13;
    public static IEnumerable<T> Blended<T>(IReadOnlyList<T> parts, Func<T,float> depth)
        =>parts.OrderBy(depth);
    // No Sorter shapes are fixed anchors in the existing input order. Sort
    // only the contiguous ordinary runs, with stable ties. This deliberately
    // does not guess Skyrim's cross-pass submission order or solve intersecting
    // transparent geometry; it prevents a declared no-sort shape being moved.
    public static IEnumerable<T> Blended<T>(IReadOnlyList<T> parts,Func<T,float> depth,Func<T,bool> noSorter)
    {
        int start=0;
        for(int i=0;i<=parts.Count;i++){
            if(i<parts.Count&&!noSorter(parts[i]))continue;
            // OrderBy is stable and enumerates each depth once.
            foreach(var part in parts.Skip(start).Take(i-start).OrderBy(depth))yield return part;
            if(i<parts.Count)yield return parts[i];
            start=i+1;
        }
    }
}
