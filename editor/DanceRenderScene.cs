using System.Numerics;
using FaceAssets;
using FacialStudio.OpenGl;
using V=System.Numerics.Vector3;

namespace DanceStudio;

// Both previews consume the same evaluated game-space poses and CPU-skinned face.
internal sealed class DanceRenderScene
{
    static readonly string[] BodyBones=["NPC Pelvis [Pelv]","NPC Spine [Spn0]","NPC Spine1 [Spn1]","NPC Spine2 [Spn2]","NPC Neck [Neck]","NPC Head [Head]",
       "NPC L Clavicle [LClv]","NPC R Clavicle [RClv]","NPC L UpperArm [LUar]","NPC R UpperArm [RUar]","NPC L Forearm [LLar]","NPC R Forearm [RLar]","NPC L Hand [LHnd]","NPC R Hand [RHnd]",
       "NPC L Thigh [LThg]","NPC R Thigh [RThg]","NPC L Calf [LClf]","NPC R Calf [RClf]","NPC L Foot [Lft ]","NPC R Foot [Rft ]","NPC L Toe0 [LToe]","NPC R Toe0 [RToe]"];

    sealed record BoneBinding(int Index, Matrix4x4 Bind, (int Index,float Weight)[] Weights);
    sealed class Skin(FacePart part,BoneBinding[] bindings)
    {
        public FacePart Part { get; } = part;
        public BoneBinding[] Bones { get; } = bindings;
        public V[] Output { get; } = new V[part.Reference.Length];
        public V[] OutputNormals { get; } = new V[part.Reference.Length];
        public V[] RestNormals = PreviewNormals.Rest(part);
        public V[] RestReference = part.Reference;
        public bool RestExported = part.ExportedGeometry;
        public V[]? LocalNormals;
        public V[]? PreviousVertices;
        public int Revision;
        public bool Valid;
    }

    readonly List<(int Parent,int Child,GuideMesh Mesh,float Radius)> bones=[];
    readonly Dictionary<FacePart,FaceDrawPose> facePoses=[];
    readonly List<Skin> skins=[];
    readonly GuideMesh[] floor=BuildFloor();
    SkeletonVisual? skeleton;
    GuideMesh? headGuide;
    FaceScene? source;
    int faceHead=-1, pelvis=-1;
    bool poseDirty=true, previousMirror;
    double? floorYaw;

    public DanceRenderScene()=>Guides=floor;
    public Rig? Rig { get; private set; }
    public Pose[]? World { get; private set; }
    public IReadOnlyList<GuideMesh> Guides { get; private set; }
    public IReadOnlyList<FacePart> Faces { get; private set; }=[];
    public bool ShowHair => source?.ShowHair??true;
    public string FaceIssue { get; private set; }="";
    public string Mode=>Faces.Count>0?UiText.T(Rig?.SkeletonOnly==true?"skeletonModeHybrid":"skeletonModeFace"):
        UiText.T(Rig?.SkeletonOnly==true?"skeletonModeBones":"skeletonModeDefault");
    public V Target { get; private set; }=new(0,0,85);
    V? faceCenter;
    bool measureFace=true;
    public V? FaceCenter
    {
        get
        {
            if(measureFace){faceCenter=MeasureFace();measureFace=false;}
            return faceCenter;
        }
    }

    public WorldFrame Frame(bool showBody)=>new(Guides,facePoses,showBody);

    public void SetRig(Rig? rig)
    {
        if(ReferenceEquals(rig,Rig))return;
        Rig=rig;
        World=null;
        Target=new(0,0,85);
        skeleton=null;
        headGuide=null;
        bones.Clear();
        var reference=rig?.World(rig.Reference);
        if(rig?.SkeletonOnly==true)
        {
            skeleton=new(rig,reference!);
            Guides=[..floor,..skeleton.Meshes];
        }
        else if(rig!=null)
        {
            foreach(string name in BodyBones)
            {
                int child=Array.IndexOf(rig.Names,name);
                if(child<0||rig.Parents[child]<0)continue;
                float radius=name.Contains("Thigh")?5:name.Contains("Calf")?3.5f:name.Contains("Spine")?8:
                    name.Contains("UpperArm")?3:name.Contains("Forearm")?2.3f:2;
                V color=name.Contains(" L ")?new(101,200,221):name.Contains(" R ")?new(164,149,238):new(175,188,211);
                bones.Add((rig.Parents[child],child,GuideGeometry.NewTube(color/255f,true),radius));
            }
            headGuide=GuideGeometry.NewTube(new V(211,200,191)/255f,true);
            Guides=[..floor,..bones.Select(bone=>bone.Mesh),headGuide];
        }
        else Guides=floor;
        pelvis=rig==null?-1:Array.IndexOf(rig.Names,"NPC Pelvis [Pelv]");
        SelectFace();
        if(reference!=null)Update(reference,previousMirror);
    }

    public void SetFace(FaceScene? next)
    {
        source=next;
        SelectFace();
        if(World!=null)Update(World,previousMirror);
    }

    void SelectFace()
    {
        FaceIssue="";
        facePoses.Clear();
        skins.Clear();
        Faces=[];
        poseDirty=true;
        measureFace=true;
        var rig=Rig;
        if(source==null||rig==null)return;
        faceHead=Array.IndexOf(rig.Names,"NPC Head [Head]");
        if(faceHead<0){FaceIssue=UiText.T("faceNoHead");return;}
        if(!source.HasHeadBind){FaceIssue=UiText.T("faceNoBind");return;}
        if(rig.SkeletonOnly)
            for(int i=faceHead;i>=0;i=rig.Parents[i])
            {
                var scale=rig.Reference[i].S;
                if(Math.Abs(scale.X-scale.Y)>.0001||Math.Abs(scale.Y-scale.Z)>.0001)
                {FaceIssue=UiText.T("faceNonuniform");return;}
            }
        var valid=new List<FacePart>();
        foreach(var part in source.Parts.Where(p=>p.HasPrimitives&&p.VisibleInPreview))
        {
            if(part.ExportRecoveryBindingUnverified)
            {ReportFaceIssue(part,part.HeadBindingIssue);continue;}
            if(!ValidMatrix(part.ToHead))
            {ReportFaceIssue(part,UiText.T("faceNoBind"));continue;}
            if(rig.SkeletonOnly&&part.SkinBindings.Count>0&&part.ExportPreviewBind==null)
            {
                var mapped=MapSkin(part,rig);
                if(mapped!=null)skins.Add(new(part,mapped));
                else continue; // An evaluated placement is not proof of a valid skin bind.
            }
            else if(rig.SkeletonOnly&&!part.RigidHeadCompatible&&!part.HasEvaluatedPlacement&&part.ExportPreviewBind==null)
            {ReportFaceIssue(part,UiText.T("faceNoBind"));continue;}
            valid.Add(part);
        }
        Faces=valid;
    }

    void ReportFaceIssue(FacePart part,string reason)
    {
        string detail=$"{part.Name} [{part.HeadPartId}]: {reason}";
        if(!FaceIssue.Split('\n').Contains(detail))FaceIssue=FaceIssue.Length==0?detail:FaceIssue+"\n"+detail;
    }

    BoneBinding[]? MapSkin(FacePart part,Rig rig)
    {
        var mapped=new List<BoneBinding>();
        var sums=new float[part.Reference.Length];
        var usedBones=new HashSet<int>();
        BoneBinding[]? Reject(string reason)
        {
            ReportFaceIssue(part,reason);
            return null;
        }
        foreach(var binding in part.SkinBindings)
        {
            int index=Array.IndexOf(rig.Names,binding.Name);
            if(index<0||string.IsNullOrEmpty(binding.Name))return Reject(UiText.T("faceMissingBone")+binding.Name);
            if(Array.LastIndexOf(rig.Names,binding.Name)!=index||!usedBones.Add(index))
                return Reject("Ambiguous or duplicate skin bone: "+binding.Name);
            if(!ValidMatrix(binding.Bind))return Reject("Invalid skin bind: "+binding.Name);
            // Check the mapped hierarchy, including malformed parent cycles.
            var ancestors=new HashSet<int>();
            for(int at=index;at!=-1;at=rig.Parents[at])
                if(at<0||at>=rig.Parents.Length||at>=rig.Names.Length||!ancestors.Add(at))
                    return Reject("Invalid skin bone hierarchy: "+binding.Name);
            var seenVertices=new HashSet<int>();
            foreach(var weight in binding.Weights)
            {
                if(weight.Index<0||weight.Index>=sums.Length||!float.IsFinite(weight.Weight)||weight.Weight<0||weight.Weight>1||!seenVertices.Add(weight.Index))
                    return Reject("Invalid or duplicate skin weight: "+binding.Name);
                sums[weight.Index]+=weight.Weight;
            }
            mapped.Add(new(index,binding.Bind,binding.Weights));
        }
        if(sums.Any(sum=>!float.IsFinite(sum)||Math.Abs(sum-1)>.02f))
            return Reject("Skin weights do not sum to one.");
        if(!ValidMatrix(part.SkinLocalPlacement)||!ValidMatrix(part.SkinHeadPlacement))
            return Reject("Invalid evaluated skin placement.");
        // Quantized NIF weights can sum to slightly less/more than one.
        // The existing tolerance already accepts these; normalize only the
        // accepted preview copy so moving a bone cannot scale its translation.
        return mapped.Select(b=>b with{Weights=b.Weights.Select(w=>
            (w.Index,Weight:w.Weight/sums[w.Index])).ToArray()}).ToArray();
    }

    static bool ValidMatrix(Matrix4x4 matrix)=>
        float.IsFinite(matrix.GetDeterminant())&&Matrix4x4.Invert(matrix,out var inverse)&&
        new[]{matrix.M11,matrix.M12,matrix.M13,matrix.M14,matrix.M21,matrix.M22,matrix.M23,matrix.M24,
            matrix.M31,matrix.M32,matrix.M33,matrix.M34,matrix.M41,matrix.M42,matrix.M43,matrix.M44,
            inverse.M11,inverse.M12,inverse.M13,inverse.M14,inverse.M21,inverse.M22,inverse.M23,inverse.M24,
            inverse.M31,inverse.M32,inverse.M33,inverse.M34,inverse.M41,inverse.M42,inverse.M43,inverse.M44}.All(float.IsFinite);

    public void Update(Pose[] world,bool mirror)
    {
        bool moved=!ReferenceEquals(World,world);
        World=world;
        if(moved||poseDirty)
        {
            skeleton?.Update(world,Faces.Count==0);
            foreach(var bone in bones)
            {
                GuideGeometry.Tube(bone.Mesh.Positions,0,world[bone.Parent].T,world[bone.Child].T,bone.Radius,8);
                bone.Mesh.Changed();
            }
            int head=Rig==null?-1:BoneGuide.HeadIndex(Rig);
            if(headGuide!=null)
            {
                headGuide.Visible=head>=0&&Faces.Count==0;
                if(headGuide.Visible)
                {
                    var pose=world[head];
                    GuideGeometry.Tube(headGuide.Positions,0,pose.T,pose.T+V.Transform(new V(0,0,13),pose.R),6,8);
                    headGuide.Changed();
                }
            }
            if(Rig?.SkeletonOnly==true)
                Target=(world.Select(p=>p.T).Aggregate(V.Min)+world.Select(p=>p.T).Aggregate(V.Max))/2;
            else if(pelvis>=0)Target=new(world[pelvis].T.X,world[pelvis].T.Y,85);
        }
        UpdateFace(world,mirror,moved||poseDirty||previousMirror!=mirror);
        poseDirty=false;
        previousMirror=mirror;
    }

    static Matrix4x4 PoseMatrix(Pose pose,V reflection)=>
        Matrix4x4.CreateScale(pose.S*reflection)*Matrix4x4.CreateFromQuaternion(pose.R)*Matrix4x4.CreateTranslation(pose.T);

    void UpdateFace(Pose[] world,bool mirror,bool moved)
    {
        if(Faces.Count==0||faceHead<0||faceHead>=world.Length)return;
        var headMatrix=PoseMatrix(world[faceHead],mirror?new(-1,1,1):V.One);
        foreach(var part in Faces)
            facePoses[part]=new(part.Positions,part.PreviewTransform*headMatrix);
        // Skin into the current head-local frame, then apply the same head
        // placement and mirror as rigid parts. Local node correction goes
        // before skinning; the assembled head correction goes after it.
        var unmirroredHead=PoseMatrix(world[faceHead],V.One);
        bool headValid=Matrix4x4.Invert(unmirroredHead,out var inverseHead);
        foreach(var skin in skins)
        {
            var part=skin.Part;
            if(!headValid){facePoses.Remove(part);ReportFaceIssue(part,"Invalid current head transform.");continue;}
            bool restChanged=!ReferenceEquals(skin.RestReference,part.Reference)||skin.RestExported!=part.ExportedGeometry;
            if(restChanged){skin.RestNormals=PreviewNormals.Rest(part);skin.RestReference=part.Reference;skin.RestExported=part.ExportedGeometry;}
            if(moved||restChanged||!ReferenceEquals(skin.PreviousVertices,part.Positions))
            {
                if(restChanged||!ReferenceEquals(skin.PreviousVertices,part.Positions)||skin.LocalNormals==null)
                    skin.LocalNormals=PreviewNormals.Evaluate(part,part.Positions,skin.RestNormals);
                Array.Clear(skin.Output);
                Array.Clear(skin.OutputNormals);
                bool valid=true;
                foreach(var bone in skin.Bones)
                {
                    var transform=part.SkinLocalPlacement*bone.Bind*PoseMatrix(world[bone.Index],V.One)*inverseHead;
                    if(!Matrix4x4.Invert(transform,out var inverse)){valid=false;break;}
                    var normalTransform=Matrix4x4.Transpose(inverse);
                    foreach(var (i,weight) in bone.Weights)
                    {
                        skin.Output[i]+=V.Transform(part.Positions[i],transform)*weight;
                        skin.OutputNormals[i]+=V.TransformNormal(skin.LocalNormals[i],normalTransform)*weight;
                    }
                }
                for(int i=0;i<skin.OutputNormals.Length;i++)skin.OutputNormals[i]=PreviewNormals.Unit(skin.OutputNormals[i]);
                skin.Valid=valid&&skin.Output.All(FaceScene.Finite);
                skin.PreviousVertices=part.Positions;
                skin.Revision++;
            }
            if(!skin.Valid)
            {
                facePoses.Remove(part);
                ReportFaceIssue(part,"Invalid current skin pose; affected shape omitted.");
                continue;
            }
            facePoses[part]=new(skin.Output,part.SkinHeadPlacement*headMatrix,
                part.PreviewTransform*headMatrix,skin.Revision,skin.OutputNormals);
        }
        measureFace=true;
    }

    V? MeasureFace()
    {
        var min=new V(float.PositiveInfinity);
        var max=new V(float.NegativeInfinity);
        foreach(var (part,pose) in facePoses)
        {
            if(part.Hidden||!ShowHair&&FaceRenderer.IsHair(part))continue;
            foreach(var vertex in pose.Positions)
            {
                var point=V.Transform(vertex,pose.Model);
                min=V.Min(min,point);
                max=V.Max(max,point);
            }
        }
        return FaceScene.Finite(min)&&FaceScene.Finite(max)?(min+max)/2:null;
    }

    public void SetFloorYaw(double degrees)
    {
        if(floorYaw==degrees)return;
        floorYaw=degrees;
        var rotation=Matrix4x4.CreateRotationZ((float)(degrees*Math.PI/180));
        foreach(var mesh in floor)mesh.Model=rotation;
    }

    static GuideMesh[] BuildFloor()
    {
        var indices=new List<int>();
        for(int i=0;i<22;i++)GuideGeometry.AddTubeIndices(indices,i*16,8);
        var grid=new GuideMesh(new V(45,57,73)/255f,indices.ToArray(),22*16);
        int offset=0;
        for(int i=-5;i<=5;i++)
        {
            GuideGeometry.Tube(grid.Positions,offset,new(i*50,-250,0),new(i*50,250,0),.35f,8);
            GuideGeometry.Tube(grid.Positions,offset+16,new(-250,i*50,0),new(250,i*50,0),.35f,8);
            offset+=32;
        }
        var x=GuideGeometry.NewTube(new V(220,90,90)/255f,false);
        var y=GuideGeometry.NewTube(new V(90,200,120)/255f,false);
        GuideGeometry.Tube(x.Positions,0,new(0,0,.5f),new(120,0,.5f),1.1f,8);
        GuideGeometry.Tube(y.Positions,0,new(0,0,.5f),new(0,120,.5f),1.1f,8);
        return [grid,x,y];
    }
}
