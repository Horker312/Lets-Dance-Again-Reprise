using System.IO;
using System.Numerics;

namespace FaceAssets;

// Inspection of local coordinates and the actual per-part head transform.
// Large finite deltas are diagnostic only: mods may intentionally hide vertices.
internal sealed class GeometryAudit
{
    readonly FacePart part;
    readonly List<string> notes;
    Vector3[] previous;
    public GeometryAudit(FacePart part,Vector3[] source,List<string> notes)
    {
        this.part=part;this.notes=notes;previous=(Vector3[])source.Clone();
        part.GeometryStages.Clear();
        Stage("NIF source",source);
    }
    public void Stage(string name,Vector3[] vertices)
    {
        if(vertices.Length!=previous.Length||vertices.Any(v=>!FaceScene.Finite(v)))
            throw new InvalidDataException($"Invalid evaluated geometry: {part.Name} / {name}; import rejected before publication.");
        var min=new Vector3(float.PositiveInfinity);var max=new Vector3(float.NegativeInfinity);
        var headMin=min;var headMax=max;
        double maxDelta=0;int index=-1,changed=0;
        for(int i=0;i<vertices.Length;i++)
        {
            var v=vertices[i];var head=Vector3.Transform(v,part.ToHead);
            if(!FaceScene.Finite(head))throw new InvalidDataException($"Non-finite head-space geometry: {part.Name} / {name} / {i}");
            min=Vector3.Min(min,v);max=Vector3.Max(max,v);
            headMin=Vector3.Min(headMin,head);headMax=Vector3.Max(headMax,head);
            // Double arithmetic avoids overflow in the squared delta.
            double dx=(double)v.X-previous[i].X,dy=(double)v.Y-previous[i].Y,dz=(double)v.Z-previous[i].Z;
            double distance=Math.Sqrt(dx*dx+dy*dy+dz*dz);
            if(distance>1e-6)changed++;
            if(distance>maxDelta){maxDelta=distance;index=i;}
        }
        part.GeometryStages.Add(FormattableString.Invariant($"Geometry stage {name}: local {min} / {max}; pre-placement head {headMin} / {headMax}; changed={changed}; max delta={maxDelta:R}; vertex={index}"));
        // A large delta is not proof of corruption, and the original NIF is untouched.
        if(maxDelta>20&&(part.PreviewRole is PreviewPartRole.Eye or PreviewPartRole.Lash or PreviewPartRole.Brow or PreviewPartRole.EyeLens or PreviewPartRole.EyeShadow))
            notes.Add(FormattableString.Invariant($"Geometry diagnostic: {part.Name} / {name} moved vertex {index} by {maxDelta:R}; retained pending source validation."));
        previous=(Vector3[])vertices.Clone();
    }

    internal static void InspectAttachments(FaceScene scene,List<string> notes)
    {
        var head=scene.Parts.Where(p=>p.VisibleInPreview&&p.PreviewRole==PreviewPartRole.Face).MaxBy(p=>p.Reference.Length);
        if(head==null||head.Reference.Length==0)return;
        var min=new Vector3(float.PositiveInfinity);var max=new Vector3(float.NegativeInfinity);
        foreach(var v in head.Reference){var q=Vector3.Transform(v,head.PreviewTransform);min=Vector3.Min(min,q);max=Vector3.Max(max,q);}
        if(!FaceScene.Finite(min)||!FaceScene.Finite(max))return;
        // Generous head-sized margin; never alters authored geometry or hides a part.
        var margin=new Vector3(Math.Max(1,Vector3.Distance(min,max)));
        foreach(var p in scene.Parts.Where(p=>p.VisibleInPreview&&(p.PreviewRole is PreviewPartRole.Eye or PreviewPartRole.Lash or PreviewPartRole.Brow or PreviewPartRole.EyeLens or PreviewPartRole.EyeShadow)))
        {
            var lo=min-margin;var hi=max+margin;
            bool Outside(Vector3 v)=>v.X<lo.X||v.Y<lo.Y||v.Z<lo.Z||v.X>hi.X||v.Y>hi.Y||v.Z>hi.Z;
            var baseline=p.IdentityReference??p.Reference;
            int original=0,evaluated=0,added=0,first=-1;
            for(int i=0;i<p.Reference.Length;i++)
            {
                var q=Vector3.Transform(p.Reference[i],p.PreviewTransform);
                if(!FaceScene.Finite(q))throw new InvalidDataException($"Invalid final head-space geometry: {p.Name} / {i}");
                bool outside=Outside(q),wasOutside=i<baseline.Length&&Outside(Vector3.Transform(baseline[i],p.PreviewTransform));
                if(wasOutside)original++;
                if(outside){evaluated++;if(first<0)first=i;if(!wasOutside)added++;}
            }
            string message=$"Attachment bounds: {p.Name} ({p.PreviewRole}) / original outside={original}, neutral outside={evaluated}, newly outside={added}, first={first}; source-relative diagnostic only.";
            p.GeometryStages.Add(message);
            if(evaluated>0)notes.Add("Geometry diagnostic: "+message);
            if(p.HeadBindSource.Contains("unverified",StringComparison.Ordinal))notes.Add($"Geometry diagnostic: {p.Name} uses {p.HeadBindSource}; verify attachment against a paired Export Head.");
        }
    }
}
