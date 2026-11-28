using System.Numerics;
using System.Windows.Media;
using FacialStudio.OpenGl;

namespace DanceStudio;

internal sealed class SkeletonVisual
{
    static readonly Vector3[] Axes=[Vector3.UnitX,Vector3.UnitY,Vector3.UnitZ];
    static readonly Vector3[] JointOffsets=[Vector3.UnitX,-Vector3.UnitX,Vector3.UnitY,-Vector3.UnitY,Vector3.UnitZ,-Vector3.UnitZ];
    static readonly int[] JointTriangles=[0,2,4,2,1,4,1,3,4,3,0,4,2,0,5,1,2,5,3,1,5,0,3,5];
    readonly GuideMesh[] groups=new GuideMesh[4];
    readonly int[][] members=new int[4][];
    readonly GuideMesh? headMesh,headDirection;
    readonly GuideMesh[] axes;
    readonly Rig rig;
    readonly int head,root;
    readonly float radius,headRadius,axisLength;
    public IReadOnlyList<GuideMesh> Meshes { get; }

    public SkeletonVisual(Rig rig,Pose[] world)
    {
        this.rig=rig;
        head=BoneGuide.HeadIndex(rig);
        root=BoneGuide.RootIndex(rig);
        float span=(world.Select(p=>p.T).Aggregate(Vector3.Max)-world.Select(p=>p.T).Aggregate(Vector3.Min)).Length();
        radius=Math.Clamp(span*.0025f,.15f,2f);
        headRadius=Math.Clamp(span*.022f,radius*2,radius*18);
        axisLength=Math.Max(radius*10,span*.12f);
        Color[] colors=[BoneGuide.Neutral,BoneGuide.Left,BoneGuide.Right,BoneGuide.Head];
        for(int g=0;g<4;g++)
        {
            members[g]=Enumerable.Range(0,rig.Names.Length).Where(i=>Group(i)==g).ToArray();
            var indices=new List<int>();
            int offset=0;
            foreach(int i in members[g])
            {
                if(rig.Parents[i]>=0){GuideGeometry.AddTubeIndices(indices,offset,3);offset+=6;}
                foreach(int index in JointTriangles)indices.Add(offset+index);
                offset+=6;
            }
            groups[g]=new(GuideGeometry.Rgb(colors[g]),indices.ToArray(),offset){Body=true};
        }
        if(head>=0)
        {
            var indices=new List<int>();
            for(int row=0;row<8;row++)
                for(int col=0;col<12;col++)
                {
                    int a=row*13+col;
                    indices.AddRange([a,a+1,a+13,a+1,a+14,a+13]);
                }
            headMesh=new(GuideGeometry.Rgb(BoneGuide.Head),indices.ToArray(),117){Body=true};
            headDirection=GuideGeometry.NewArrow(new(1,207/255f,83/255f));
        }
        axes=root<0?[]:
        [
            GuideGeometry.NewArrow(new(235/255f,90/255f,90/255f)),
            GuideGeometry.NewArrow(new(90/255f,220/255f,130/255f)),
            GuideGeometry.NewArrow(new(100/255f,155/255f,1))
        ];
        Meshes=headMesh==null? [..groups,..axes] : [..groups,headMesh,headDirection!,..axes];
    }

    int Group(int bone)=>bone==head?3:BoneGuide.Side(rig.Names[bone]) switch{BoneSide.Left=>1,BoneSide.Right=>2,_=>0};

    public void Update(Pose[] world,bool showHead)
    {
        for(int g=0;g<4;g++)
        {
            var mesh=groups[g];
            int offset=0;
            foreach(int i in members[g])
            {
                var point=world[i].T;
                if(rig.Parents[i]>=0)
                {
                    GuideGeometry.Tube(mesh.Positions,offset,world[rig.Parents[i]].T,point,radius*.6f,3);
                    offset+=6;
                }
                foreach(var delta in JointOffsets)mesh.Positions[offset++]=point+delta*radius;
            }
            mesh.Changed();
        }
        if(headMesh!=null)
        {
            headMesh.Visible=showHead;
            var pose=world[head];
            var center=pose.T+Vector3.Transform(Vector3.UnitZ*headRadius*.6f,pose.R);
            int i=0;
            for(int row=0;row<=8;row++)
            {
                float latitude=MathF.PI*row/8;
                for(int col=0;col<=12;col++)
                {
                    float longitude=2*MathF.PI*col/12;
                    var v=new Vector3(MathF.Sin(latitude)*MathF.Cos(longitude),MathF.Sin(latitude)*MathF.Sin(longitude)*.8f,MathF.Cos(latitude)*1.2f);
                    headMesh.Positions[i++]=center+Vector3.Transform(v*headRadius,pose.R);
                }
            }
            headMesh.Changed();
            GuideGeometry.Arrow(headDirection!,center,Vector3.Transform(Vector3.UnitY,pose.R),headRadius*2.2f,radius*.7f);
        }
        if(root>=0)
        {
            var pose=world[root];
            for(int i=0;i<3;i++)
                GuideGeometry.Arrow(axes[i],pose.T,Vector3.Transform(Axes[i],pose.R),axisLength,radius*.8f);
        }
    }
}

internal static class GuideGeometry
{
    internal static Vector3 Rgb(Color c)=>new(c.R/255f,c.G/255f,c.B/255f);

    internal static void AddTubeIndices(List<int> indices,int offset,int sides)
    {
        for(int i=0;i<sides;i++)
        {
            int j=(i+1)%sides;
            indices.AddRange([offset+i,offset+j,offset+sides+i,offset+j,offset+sides+j,offset+sides+i]);
        }
    }

    static (Vector3 Side,Vector3 Up) Basis(Vector3 axis)
    {
        var side=Vector3.Normalize(Vector3.Cross(axis,Math.Abs(axis.Z)>.95f?Vector3.UnitX:Vector3.UnitZ));
        return (side,Vector3.Cross(axis,side));
    }

    internal static void Tube(Vector3[] points,int offset,Vector3 a,Vector3 b,float width,int sides)
    {
        var d=b-a;
        var axis=d.LengthSquared()>1e-10f?Vector3.Normalize(d):Vector3.UnitZ;
        var (side,up)=Basis(axis);
        for(int i=0;i<sides;i++)
        {
            float angle=i*(2*MathF.PI/sides);
            var radial=(side*MathF.Cos(angle)+up*MathF.Sin(angle))*width;
            points[offset+i]=a+radial;
            points[offset+sides+i]=b+radial;
        }
    }

    internal static GuideMesh NewTube(Vector3 color,bool body)
    {
        var indices=new List<int>();
        AddTubeIndices(indices,0,8);
        return new(color,indices.ToArray(),16){Body=body};
    }

    internal static GuideMesh NewArrow(Vector3 color)
    {
        var indices=new List<int>();
        AddTubeIndices(indices,0,3);
        indices.AddRange([6,7,9,7,8,9,8,6,9,6,8,7]);
        return new(color,indices.ToArray(),10){Body=true};
    }

    internal static void Arrow(GuideMesh mesh,Vector3 start,Vector3 direction,float length,float width)
    {
        var axis=Vector3.Normalize(direction);
        var end=start+axis*length;
        Tube(mesh.Positions,0,start,end-axis*length*.25f,width,3);
        var (side,up)=Basis(axis);
        for(int i=0;i<3;i++)
        {
            float angle=i*(2*MathF.PI/3);
            mesh.Positions[6+i]=end-axis*length*.3f+(side*MathF.Cos(angle)+up*MathF.Sin(angle))*width*3;
        }
        mesh.Positions[9]=end;
        mesh.Changed();
    }
}
