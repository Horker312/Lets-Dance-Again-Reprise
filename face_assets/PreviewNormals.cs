using System.Numerics;

namespace FaceAssets;

public static class PreviewNormals
{
    public static Vector3 Unit(Vector3 value)
    {
        float length=value.LengthSquared();
        return float.IsFinite(length)&&length>1e-12f?value/MathF.Sqrt(length):Vector3.Zero;
    }

    public static Vector3[] Geometric(Vector3[] positions,int[] indices)
    {
        var normals=new Vector3[positions.Length];
        for(int i=0;i+2<indices.Length;i+=3)
        {
            int a=indices[i],b=indices[i+1],c=indices[i+2];
            var n=Vector3.Cross(positions[b]-positions[a],positions[c]-positions[a]);
            normals[a]+=n;normals[b]+=n;normals[c]+=n;
        }
        for(int i=0;i<normals.Length;i++)normals[i]=Unit(normals[i]);
        return normals;
    }

    // Transport the authored split normal by the rotation of its geometric
    // reference. Do not average across unrelated indices or HeadParts.
    public static Vector3 Transport(Vector3 authored,Vector3 rest,Vector3 current)
    {
        authored=Unit(authored);rest=Unit(rest);current=Unit(current);
        if(authored==Vector3.Zero)return current;
        if(rest==Vector3.Zero||current==Vector3.Zero)return authored;
        float dot=Math.Clamp(Vector3.Dot(rest,current),-1f,1f);
        if(dot>1-1e-7f)return authored;
        if(dot< -1+1e-6f)
        {
            var axis=Unit(Vector3.Cross(rest,Math.Abs(rest.X)<.8f?Vector3.UnitX:Vector3.UnitY));
            return Unit(Vector3.Transform(authored,Quaternion.CreateFromAxisAngle(axis,MathF.PI)));
        }
        var cross=Vector3.Cross(rest,current);
        var rotation=Quaternion.Normalize(new Quaternion(cross,1+dot));
        return Unit(Vector3.Transform(authored,rotation));
    }

    // Authored normals on a loose mesh precede the neutral RaceMenu morphs;
    // on a paired Export Head the normals already describe its baked neutral.
    public static Vector3[] Rest(FacePart part)=>Geometric(
        !part.ExportedGeometry&&part.IdentityReference is { } basis&&basis.Length==part.Reference.Length?basis:part.Reference,
        part.Indices);

    public static Vector3[] Evaluate(FacePart part,Vector3[] positions,Vector3[]? restNormals=null)
    {
        var normals=Geometric(positions,part.Indices);
        if(part.Normals.Length!=normals.Length)return normals;
        restNormals??=Rest(part);
        for(int i=0;i<normals.Length;i++)normals[i]=Transport(part.Normals[i],restNormals[i],normals[i]);
        return normals;
    }
}
