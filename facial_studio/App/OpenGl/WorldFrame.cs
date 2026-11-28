using System.Numerics;
using System.Runtime.CompilerServices;
using FaceAssets;

namespace FacialStudio.OpenGl;

internal enum FaceInspectionMode { Material, Diffuse, Geometry, UV, Alpha }

internal readonly record struct RenderCamera(Matrix4x4 View, Matrix4x4 Projection, Vector3 Background)
{
    public static readonly Matrix4x4 ToDisplay = new(1,0,0,0, 0,0,-1,0, 0,1,0,0, 0,0,0,1);
    public static Vector3 Display(Vector3 v) => new(v.X,v.Z,-v.Y);

    // Head-only orbit camera: compute conservative clipping from current local
    // geometry. If the camera crosses the mesh, keep the old near plane.
    // Dance Studio's world/stage camera projection is not changed.
    sealed record LocalBounds(Vector3 Min,Vector3 Max);
    static readonly ConditionalWeakTable<Vector3[],LocalBounds> headBounds=new();
    static LocalBounds Measure(Vector3[] vertices)
    {
        Vector3 min=vertices[0],max=min;
        foreach(var vertex in vertices){min=Vector3.Min(min,vertex);max=Vector3.Max(max,vertex);}
        return new(min,max);
    }
    internal static (float Near,float Far) HeadClip(IReadOnlyList<FacePart> parts,Matrix4x4 view,float fallbackNear,float fallbackFar)
    {
        float closest=float.PositiveInfinity,farthest=float.NegativeInfinity;
        foreach(var part in parts)
        {
            if(!part.HasPrimitives)continue;
            var mv=part.PreviewTransform*ToDisplay*view;
            var bounds=headBounds.GetValue(part.Positions,Measure);
            // Extremal projection of an AABB is a conservative bound on every vertex.
            var axis=new Vector3(-mv.M13,-mv.M23,-mv.M33);
            var minCorner=new Vector3(axis.X>=0?bounds.Min.X:bounds.Max.X,axis.Y>=0?bounds.Min.Y:bounds.Max.Y,axis.Z>=0?bounds.Min.Z:bounds.Max.Z);
            var maxCorner=new Vector3(axis.X>=0?bounds.Max.X:bounds.Min.X,axis.Y>=0?bounds.Max.Y:bounds.Min.Y,axis.Z>=0?bounds.Max.Z:bounds.Min.Z);
            float lo=Vector3.Dot(axis,minCorner)-mv.M43,hi=Vector3.Dot(axis,maxCorner)-mv.M43;
            if(!float.IsFinite(lo)||!float.IsFinite(hi))return (fallbackNear,fallbackFar);
            closest=Math.Min(closest,lo);farthest=Math.Max(farthest,hi);
        }
        if(!float.IsFinite(closest)||farthest<=0)return (fallbackNear,fallbackFar);
        float near=closest>0?Math.Max(.001f,closest*.5f):fallbackNear;
        // Do not make near larger than the closest visible geometry, even at extreme zoom.
        if(closest>0&&near>=closest)near=closest*.5f;
        float far=Math.Max(near+1,farthest+Math.Max(1,farthest*.1f));
        return float.IsFinite(far)&&near>0?(near,far):(fallbackNear,fallbackFar);
    }

    public static Matrix4x4 Perspective(float fov, float aspect, float near, float far, bool horizontal)
    {
        float scale=1/MathF.Tan(fov*MathF.PI/360);
        float x=horizontal?scale:scale/aspect;
        float y=horizontal?scale*aspect:scale;
        return new(x,0,0,0, 0,y,0,0, 0,0,-(far+near)/(far-near),-1, 0,0,-2*near*far/(far-near),0);
    }
}

internal sealed class GuideMesh(Vector3 color, int[] indices, int vertexCount)
{
    public Vector3 Color { get; } = color;
    public int[] Indices { get; } = indices;
    public Vector3[] Positions { get; } = new Vector3[vertexCount];
    public Matrix4x4 Model { get; set; } = Matrix4x4.Identity;
    public int Version { get; private set; }
    public bool Visible { get; set; } = true;
    public bool Body { get; init; }
    public void Changed() => Version++;
}

internal readonly record struct FaceDrawPose(Vector3[] Positions, Matrix4x4 Model, Matrix4x4? NormalMapModel = null, int Revision = 0, Vector3[]? Normals = null);

internal sealed record WorldFrame(IReadOnlyList<GuideMesh> Guides, IReadOnlyDictionary<FacePart,FaceDrawPose> Faces, bool ShowBody);
