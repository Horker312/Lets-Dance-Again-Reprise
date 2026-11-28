using System.Numerics;
using System.Runtime.InteropServices;
using System.Security.Cryptography;

namespace FaceAssets;

public static class FacePartDiagnostics
{
    static string Hash<T>(T[] values) where T:unmanaged=>Convert.ToHexString(SHA256.HashData(MemoryMarshal.AsBytes(values.AsSpan())));

    // This relation is independent of the local mesh origin: head -> mesh -> other bone.
    // Compare only unique, named Head and Spine2 binds. Custom bind pose differences
    // are evidence for inspection, not an instruction to move or hide a shape.
    internal static bool TryHeadToSpine(FacePart part,out Matrix4x4 relative)
    {
        relative=Matrix4x4.Identity;
        var heads=part.SkinBindings.Where(b=>b.Name=="NPC Head [Head]").Take(2).ToArray();
        var spines=part.SkinBindings.Where(b=>b.Name=="NPC Spine2 [Spn2]").Take(2).ToArray();
        if(heads.Length!=1||spines.Length!=1||!Matrix4x4.Invert(heads[0].Bind,out var inv))return false;
        relative=inv*spines[0].Bind;
        return FaceScene.Finite(relative.Translation)&&float.IsFinite(relative.GetDeterminant())&&
            Matrix4x4.Invert(relative,out _);
    }
    internal static float LinearDifference(Matrix4x4 a,Matrix4x4 b)=>new[]{
        Math.Abs(a.M11-b.M11),Math.Abs(a.M12-b.M12),Math.Abs(a.M13-b.M13),
        Math.Abs(a.M21-b.M21),Math.Abs(a.M22-b.M22),Math.Abs(a.M23-b.M23),
        Math.Abs(a.M31-b.M31),Math.Abs(a.M32-b.M32),Math.Abs(a.M33-b.M33)}.Max();
    public static string DescribeAssembly(IEnumerable<FacePart>? parts)
    {
        if(parts==null)return "";
        var candidates=parts.Where(p=>p.VisibleInPreview&&!p.ExportedGeometry).ToArray();
        var anchor=candidates.Where(p=>p.PreviewRole==PreviewPartRole.Face&&TryHeadToSpine(p,out _))
            .MaxBy(p=>p.Reference.Length);
        if(anchor==null||!TryHeadToSpine(anchor,out var basis))return "Shared bind closure: no principal face with unique Head/Spine2 binds; not evaluated.";
        var rows=new List<string>{"Shared bind closure: reference="+anchor.Name+"; Head -> Spine2; diagnostic only."};
        foreach(var p in candidates.Where(p=>p!=anchor))
        {
            if(!TryHeadToSpine(p,out var other))continue;
            rows.Add(FormattableString.Invariant($"Shared bind closure: {p.Name}; translation difference={Vector3.Distance(basis.Translation,other.Translation):R}; linear max difference={LinearDifference(basis,other):R}; no automatic offset."));
        }
        if(rows.Count==1)rows.Add("Shared bind closure: no comparable attachment with both unique bones.");
        return string.Join("\n",rows);
    }

    public static string Describe(FacePart part)
    {
        var min=new Vector3(float.PositiveInfinity);
        var max=new Vector3(float.NegativeInfinity);
        foreach(var point in part.Positions)
        {
            var moved=Vector3.Transform(point,part.PreviewTransform);
            min=Vector3.Min(min,moved);
            max=Vector3.Max(max,moved);
        }
        var basis=part.IdentityReference??part.Reference;
        return $"{part.Name} | {part.HeadPartId} | {part.DeclaredEditorId} | {part.LogicalModel}\n"+
            $"{part.Visibility} / hidden {part.Hidden} / user hidden {part.UserPreviewHidden} / {part.VisibilityEvidence} / HeadPart type {part.HeadPartType} / declared hair {part.DeclaredHair} / SMP hair {part.EmbeddedSmpHair} / preview hair {part.IsPreviewHair}"+
            (part.HeadPartOwnershipUnresolved?" / shared HeadPart ownership unresolved":"")+
            (part.HairCutoutNeedsDiffuse?" / withheld until cutout DDS resolves":"")+"\n"+
            $"NIF {part.Source} · source shape block ordinal {part.SourceShapeIndex}\n"+
            $"Vertices {part.Reference.Length} · triangles {part.Indices.Length/3} · bounds in head space {min} / {max}\n"+
            $"Source vertices {Hash(basis)}\nNeutral vertices {Hash(part.Reference)}\nCurrent vertices {Hash(part.Positions)}\n"+
            $"Indexed attributes: UV {part.UV.Length} SHA256={Hash(part.UV)}; indices {part.Indices.Length} SHA256={Hash(part.Indices)}; colors {part.Colors.Length} SHA256={Hash(part.Colors)}; normals SHA256={Hash(part.Normals)}\n"+
            $"UV scale {part.Lighting.UvScale}; offset {part.Lighting.UvOffset}; vertex RGB={(part.Lighting.Flags2&32)!=0}; vertex alpha={(part.Lighting.Flags&8)!=0}; material alpha={part.Opacity:R}\n"+
            DescribeEyeSides(part)+
            DescribeEyeMorphState(part)+
            $"NIF world {part.OriginalWorld}\nPreview {part.PreviewTransform}\nHead bind source: {part.HeadBindSource} · head bind determinant {part.ToHead.GetDeterminant():R} · anatomy {PreviewPartRoles.Anatomy(part)} · render role {part.PreviewRole} · roots {string.Join(", ",part.HeadPartRootIds)}\n"+
            string.Join("\n",part.GeometryDiagnostics)+"\n"+
            $"Node transforms {part.AppliedPlacementNodes} · baked geometry {part.ExportedGeometry}\n"+
            (part.ExportRecoveryBindingUnverified?"Export skeletal attachment deferred: "+part.HeadBindingIssue+"\n":"")+
            $"Skin bones: {string.Join(", ",part.SkinBindings.Select(b=>b.Name))} · authored normals {part.Normals.Length} · tangents {part.Tangents.Length}\n"+
            DescribeSkinFrames(part)+
            $"Shader {part.Lighting.Type} · flags 0x{part.Lighting.Flags:X8}/0x{part.Lighting.Flags2:X8} · No Sorter {(part.AlphaFlags&PreviewOrdering.NoSorter)!=0}\n"+
            $"Environment: generic={part.Lighting.UsesGenericEnvironment} / dedicated eye={part.Lighting.UsesEyeEnvironment} / scale={part.Lighting.EnvironmentReflectionScale:R} / eye data={part.EyeParameters.Length}\n"+
            string.Join("\n",Enumerable.Range(0,Math.Max(1,Math.Max(part.TextureReferences.Length,part.AuxiliaryTextures.Length)))
                .Select(slot=>(slot,reference:slot==0?part.TextureReference:part.TextureReferences.ElementAtOrDefault(slot)??"",
                    resolved:slot==0?part.TexturePath:part.AuxiliaryTextures.ElementAtOrDefault(slot)??""))
                .Where(x=>!string.IsNullOrWhiteSpace(x.reference)||!string.IsNullOrWhiteSpace(x.resolved))
                .Select(x=>$"NIF slot {x.slot}: {x.reference} -> {x.resolved} · last preset origin {part.TextureProvenance.GetValueOrDefault(x.slot,"authored NIF or later explicit connection")}"))+"\n"+
            $"Declared expression TRI: {part.ExpressionTriReference}\n"+
            $"Automatic extension TRI: {string.Join(", ",part.AutoTriPaths.OrderBy(p=>p,StringComparer.OrdinalIgnoreCase))}\n"+
            $"Manual TRI: {string.Join(", ",part.ManualTris.Select(t=>t.Path))}\n"+
            $"DDS {part.TexturePath} · Alpha 0x{part.AlphaFlags:X4}/{part.AlphaReference} · Depth: test {PreviewOrdering.DepthState(part).Test}, write {PreviewOrdering.DepthState(part).Write} ({(part.Lighting.HasAuthoredDepth?"NIF":"preview fallback")}) · TRI {part.MorphNames.Count()}";
    }
    static string DescribeSkinFrames(FacePart part)
    {
        if(part.SkinBindings.Count==0)return "";
        var sums=new double[part.Positions.Length];
        var rows=new List<string>();
        foreach(var bone in part.SkinBindings){
            foreach(var (i,w) in bone.Weights)if(i>=0&&i<sums.Length)sums[i]+=w;
            rows.Add($"Skin frame {bone.Name}: weighted rows={bone.Weights.Length}; bind={bone.Bind}");
        }
        int missing=sums.Count(w=>w==0), unnormalized=sums.Count(w=>Math.Abs(w-1)>.02);
        rows.Add($"Skin weight audit: uncovered={missing}; outside normalized tolerance={unnormalized}; static preview is rigid, not runtime bone pose.");
        var heads=part.SkinBindings.Where(b=>b.Name=="NPC Head [Head]").Take(2).ToArray();
        if(heads.Length==1&&part.HasOwnHeadBind&&part.Positions.Length>0){
            double max=0;int vertex=-1;
            for(int i=0;i<part.Positions.Length;i++){
                var p=part.Positions[i];double d=Vector3.Distance(Vector3.Transform(p,part.ToHead),Vector3.Transform(p,heads[0].Bind));
                if(d>max){max=d;vertex=i;}
            }
            rows.Add($"Head bind convention comparison (ToHead vs SkinBinding.Bind): max local-point difference={max:R}; vertex={vertex}; {(part.ToHead==heads[0].Bind?"shared NIF matrix":"distinct frame; inspect explicit recovery or invalid placement")}; not a game pose comparison.");
        }
        return string.Join("\n",rows)+"\n";
    }
    // Split by head-space X, not by texture or assumed iris direction. The
    // report is a geometric diagnostic, not a gaze estimate or corrective transform.
    static string DescribeEyeSides(FacePart part)
    {
        if(part.PreviewRole!=PreviewPartRole.Eye||part.Positions.Length==0||part.Positions.Length!=part.Reference.Length)return "";
        var positions=part.Positions.Select(v=>Vector3.Transform(v,part.PreviewTransform)).ToArray();
        float split=(positions.Min(v=>v.X)+positions.Max(v=>v.X))*.5f;
        var rows=new List<string>();
        for(int side=0;side<2;side++)
        {
            var ids=Enumerable.Range(0,positions.Length).Where(i=>(positions[i].X<split)==(side==0)).ToArray();
            if(ids.Length==0)continue;
            var lo=ids.Select(i=>positions[i]).Aggregate(Vector3.Min);var hi=ids.Select(i=>positions[i]).Aggregate(Vector3.Max);
            string uv=part.UV.Length==positions.Length?$"; UV bounds {ids.Select(i=>part.UV[i]).Aggregate(Vector2.Min)} / {ids.Select(i=>part.UV[i]).Aggregate(Vector2.Max)}":"; UV unavailable";
            var currentCenter=ids.Aggregate(Vector3.Zero,(sum,i)=>sum+positions[i])/ids.Length;
            var neutralCenter=ids.Aggregate(Vector3.Zero,(sum,i)=>sum+Vector3.Transform(part.Reference[i],part.PreviewTransform))/ids.Length;
            rows.Add($"Eye X half {side}: {ids.Length} vertices; bounds {lo} / {hi}{uv}; current centroid={currentCenter}; neutral centroid={neutralCenter}; delta={currentCenter-neutralCenter} (X-half geometric centroid, not anatomical pivot or gaze)");
        }
        return string.Join("\n",rows)+"\n";
    }
    // Report actual evaluated expression movement separately from the baked
    // neutral face. The shader's reflection centers are not skeletal pivots.
    static string DescribeEyeMorphState(FacePart part)
    {
        if(part.PreviewRole is not (PreviewPartRole.Eye or PreviewPartRole.EyeLens or PreviewPartRole.EyeShadow or PreviewPartRole.Lash or PreviewPartRole.Face))return "";
        var rows=new List<string>();
        if(part.PreviewRole==PreviewPartRole.Eye)
            rows.Add($"Eye shader reflection centers: left={part.Lighting.LeftEyeCenter}; right={part.Lighting.RightEyeCenter}; dedicated={part.Lighting.UsesEyeEnvironment}; reflection-only, not gaze/pivot.");
        if(part.Reference.Length==part.Positions.Length){
            int changed=0,maxIndex=-1;float maximum=0;
            for(int i=0;i<part.Reference.Length;i++){
                float d=Vector3.Distance(part.Reference[i],part.Positions[i]);
                if(d>0)changed++;
                if(d>maximum){maximum=d;maxIndex=i;}
            }
            rows.Add($"Live expression delta from neutral: changed={changed}/{part.Reference.Length}; max local displacement={maximum:R}; vertex={maxIndex}; active={part.LastWeights??""}");
        }
        var names=part.MorphNames.OrderBy(n=>n,StringComparer.OrdinalIgnoreCase).ToArray();
        var invalid=names.Where(n=>part.TryGetMorph(n,out var d)&&d.Length!=part.Reference.Length).ToArray();
        rows.Add($"Expression TRI audit: available={names.Length}; mismatched delta lengths={invalid.Length}; names={string.Join(", ",names)}"+(invalid.Length>0?$"; mismatched={string.Join(", ",invalid)}":""));
        return string.Join("\n",rows)+"\n";
    }
}
