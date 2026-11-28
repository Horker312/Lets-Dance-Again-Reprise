using System.IO;
using System.Numerics;
using System.Runtime.InteropServices;
using System.Text;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using FaceAssets;

namespace FacialStudio.OpenGl;

internal sealed unsafe class FaceRenderer : IDisposable
{
    const uint ArrayBuffer = 0x8892, ElementBuffer = 0x8893, Texture2D = 0x0DE1;
    const uint TextureCube = 0x8513, CubePositiveX = 0x8515, MaxCubeSize = 0x851C;
    const uint Float = 0x1406, Triangles = 4, UnsignedInt = 0x1405;
    const uint DepthTest = 0x0B71, Blend = 0x0BE2, Cull = 0x0B44;
    // Actual OpenGL device texture limit; no artificial cumulative budget.
    const uint MaxTextureSize = 0x0D33;
    static Matrix4x4 ToDisplay => RenderCamera.ToDisplay;
    readonly Gl gl = new();
    readonly Dictionary<string, int> uniforms = new();
    readonly Dictionary<BitmapSource, uint> textures = new(ReferenceEqualityComparer.Instance);
    readonly Dictionary<string,uint> authoredTextures=new(StringComparer.OrdinalIgnoreCase);
    readonly Dictionary<string,uint> cubeTextures=new(StringComparer.OrdinalIgnoreCase);
    readonly List<Part> parts = [];
    readonly List<Guide> guides = [];
    IReadOnlyList<GuideMesh>? currentGuides;
    internal FacePart? IsolatedPart;
    internal bool Wireframe, Axes, IncludeAuxiliary;
    internal FaceInspectionMode InspectionMode;
    bool InspectOpaque=>InspectionMode is FaceInspectionMode.Geometry or FaceInspectionMode.UV or FaceInspectionMode.Alpha;
    string cameraClip="World/stage camera projection";
    static readonly WorldFrame headAxes=new([
        Axis(Vector3.UnitX,Vector3.UnitZ,new(1,.18f,.17f)),
        Axis(Vector3.UnitY,Vector3.UnitX,new(.2f,1,.32f)),
        Axis(Vector3.UnitZ,Vector3.UnitY,new(.24f,.55f,1))
    ],new Dictionary<FacePart,FaceDrawPose>(),true);
    static GuideMesh Axis(Vector3 along,Vector3 across,Vector3 color)
    {
        var mesh=new GuideMesh(color,[0,1,2,0,2,3,4,5,6,4,6,7],8);
        var perpendicular=Vector3.Cross(along,across);
        foreach(var (normal,offset) in new[]{(across,0),(perpendicular,4)})
        {
            mesh.Positions[offset]=normal*.16f;
            mesh.Positions[offset+1]=along*8+normal*.16f;
            mesh.Positions[offset+2]=along*8-normal*.16f;
            mesh.Positions[offset+3]=-normal*.16f;
        }
        return mesh;
    }
    public long GuideAllocations { get; private set; }
    sealed class Guide(GuideMesh source,uint vao,uint positions,uint indices)
    {
        public GuideMesh Source { get; } = source;
        public uint Vao { get; } = vao;
        public uint Positions { get; } = positions;
        public uint Indices { get; } = indices;
        public int Revision = -1;
    }
    readonly HashSet<string> issues = [];
    readonly uint program;
    int maxTextureSize;
    IReadOnlyList<FacePart>? current;
    public string Driver { get; }
    public IReadOnlyCollection<string> Issues => issues;
    internal IEnumerable<string> DescribeMaterials(IReadOnlyList<FacePart> scene)
    {
        if(!ReferenceEquals(scene,current))return ["Current face has not been rendered."];
        var rows=parts.SelectMany(part=>part.SlotReport).Where(r=>r.Declared).ToArray();
        int uploaded=rows.Count(r=>r.State.StartsWith("GPU uploaded",StringComparison.Ordinal));
        int inactive=rows.Count(r=>r.State.StartsWith("GPU skipped: inactive",StringComparison.Ordinal));
        return new[]{ $"Inspection mode: {InspectionMode}; {cameraClip}", $"Declared material inputs: {rows.Length} · GPU uploaded={uploaded} · inactive={inactive} · missing/rejected/blocked={rows.Length-uploaded-inactive} (input roles, not unique textures)" }
            .Concat(parts.SelectMany(part=>part.MaterialReport));
    }
    public long PositionUploads { get; private set; }
    public long GeometryAllocations { get; private set; }

    sealed class Part(FacePart source)
    {
        public FacePart Source { get; } = source;
        public uint Vao, Dynamic, Static, Index;
        public Vector3[]? Uploaded;
        public int Revision;
        public Vector3[]? RestNormals;
        public Vector3[]? RestReference;
        public bool RestExported;
        public Vector3 SortCenter = MeshCenter(source.Positions);
        public static Vector3 MeshCenter(Vector3[] vertices){
            if(vertices.Length==0)return default;
            Vector3 min=vertices[0],max=min;
            foreach(var point in vertices){min=Vector3.Min(min,point);max=Vector3.Max(max,point);}
            return (min+max)*.5f;
        }
        public readonly uint[] Textures = new uint[11];
        public uint EyeCube;
        public readonly List<string> MaterialReport=[];
        public readonly List<(bool Declared,string State)> SlotReport=[];
        public bool Transparent => PreviewOrdering.IsTransparent(Source);
        public Part? HairCore;
        public Vector3[]? SortedPositions;
        public int SortedRevision;
        public Vector3 SortedAxis;
        public bool HasSortedIndices;
        public int[]? SortedIndices;
        public (float depth,int index)[]? SortOrder;
        public float[]? VertexDepth;
        public Vector3[]? VertexUpload;
    }

    public FaceRenderer()
    {
        Driver = $"{Marshal.PtrToStringAnsi(gl.GetString(0x1F02))} · {Marshal.PtrToStringAnsi(gl.GetString(0x1F01))}";
        uint vertex = 0, fragment = 0, link = 0;
        try
        {
            vertex = Compile(0x8B31, "vert");
            fragment = Compile(0x8B30, "frag");
            link = gl.CreateProgram();
            gl.AttachShader(link, vertex);
            gl.AttachShader(link, fragment);
            gl.LinkProgram(link);
            int success;
            gl.GetProgramiv(link, 0x8B82, &success);
            if (success == 0) throw new InvalidOperationException(ShaderLog(link, true));
            program = link;
        }
        catch { if (link != 0) gl.DeleteProgram(link); throw; }
        finally
        {
            if (vertex != 0) gl.DeleteShader(vertex);
            if (fragment != 0) gl.DeleteShader(fragment);
        }
    }

    uint Compile(uint type, string extension)
    {
        using var stream = typeof(FaceRenderer).Assembly.GetManifestResourceStream($"FacialStudio.OpenGl.Face.{extension}.glsl")
            ?? throw new InvalidOperationException("Face shader is missing.");
        var source = Encoding.UTF8.GetBytes(new StreamReader(stream).ReadToEnd() + "\0");
        uint shader = gl.CreateShader(type);
        fixed (byte* p = source) { byte* ptr = p; gl.ShaderSource(shader, 1, &ptr, null); }
        gl.CompileShader(shader);
        int success;
        gl.GetShaderiv(shader, 0x8B81, &success);
        if (success != 0) return shader;
        string error = ShaderLog(shader, false);
        gl.DeleteShader(shader);
        throw new InvalidOperationException(error);
    }

    string ShaderLog(uint id, bool link)
    {
        byte* log = stackalloc byte[4096];
        int size;
        if (link) gl.GetProgramInfoLog(id, 4096, &size, log); else gl.GetShaderInfoLog(id, 4096, &size, log);
        return size > 0 ? Encoding.UTF8.GetString(log, size) : "OpenGL shader initialization failed.";
    }

    public void Draw(IReadOnlyList<FacePart> scene, bool showHair, Vector3 target, float yaw, float pitch,
        float radius, float fieldOfView, int width, int height)
    {
        if (width<=0||height<=0) return;
        float aspect = (float)width / height;
        float distance = radius * Math.Max(1, 1 / aspect);
        var offset = new Vector3(MathF.Sin(yaw)*MathF.Cos(pitch), MathF.Sin(pitch), MathF.Cos(yaw)*MathF.Cos(pitch))*distance;
        var view = Matrix4x4.CreateLookAt(target + offset, target, Vector3.UnitY);
        float near = Math.Max(.01f,distance/1000), far = Math.Max(near+1,distance*100);
        if(!Axes) (near,far)=RenderCamera.HeadClip(scene,view,near,far);
        cameraClip=$"Head camera near={near:R}; far={far:R}";
        var camera=new RenderCamera(view,RenderCamera.Perspective(fieldOfView,aspect,near,far,false),new(.18f));
        Draw(scene,showHair,camera,width,height,null);
    }

    public void Draw(IReadOnlyList<FacePart> scene,bool showHair,RenderCamera camera,int width,int height,WorldFrame? world)
    {
        if(world!=null)cameraClip="World/stage camera projection (unchanged)";
        if (!ReferenceEquals(scene, current))
        {
            ClearResources();
            current = scene;
            foreach (var face in scene)
                if (face.HasPrimitives) Add(face);
            foreach(var blend in parts.Where(p=>p.Transparent&&p.Source.IsPreviewHair)){
                var cores=parts.Where(p=>PreviewOrdering.ComplementaryHair(blend.Source,p.Source)&&blend.Textures[0]!=0&&p.Textures[0]==blend.Textures[0]).Take(2).ToArray();
                if(cores.Length==1){blend.HairCore=cores[0];blend.MaterialReport.Add($"{blend.Source.Name} · complementary hair core candidate: {cores[0].Source.Name}; pose agreement required at draw.");}
            }
        }
        gl.Viewport(0, 0, width, height);
        gl.DepthMask(1);
        gl.DepthFunc(0x0201); // GL_LESS: opaque depth and unrelated transparent geometry
        gl.Enable(DepthTest);
        gl.Disable(Blend);
        gl.ClearColor(camera.Background.X,camera.Background.Y,camera.Background.Z,1);
        gl.Clear(0x4100);
        gl.UseProgram(program);
        var view=camera.View;
        Matrix("projection",camera.Projection);
        Matrix4x4.Invert(ToDisplay*view,out var cubeFromView);
        Matrix("cubeFromView",cubeFromView);
        Int("eyeCube",7);
        if(world!=null)DrawGuides(world,view);else if(Axes)DrawGuides(headAxes,view);
        var ordered = parts.Where(p => p.Source.Opacity>0 && (IsolatedPart!=null?ReferenceEquals(p.Source,IsolatedPart):
            (IncludeAuxiliary||p.Source.VisibleInPreview&&!p.Source.HairCutoutNeedsDiffuse) && !p.Source.Hidden && !p.Source.UserPreviewHidden && (showHair || !IsHair(p.Source))) &&
            (world==null || world.Faces.ContainsKey(p.Source))).ToArray();
        if(Wireframe)gl.PolygonMode(0x0408,0x1B01);
        foreach (var part in ordered.Where(p => InspectOpaque || !p.Transparent)) DrawPart(part,view,Pose(part));
        gl.Enable(Blend);
        // Each material sets its own Z test and write state in DrawPart.
        // Preserve No Sorter as an input-order anchor; sort ordinary runs.
        var blended=ordered.Where(p=>!InspectOpaque&&p.Transparent).ToArray();
        foreach (var part in PreviewOrdering.Blended(blended,p=>
        {
            var pose=Pose(p);
            var center=ReferenceEquals(p.Uploaded,pose.Positions)&&p.Revision==pose.Revision
                ?p.SortCenter:Part.MeshCenter(pose.Positions);
            return Vector3.Transform(center,pose.Model*ToDisplay*view).Z;
        },p=>(p.Source.AlphaFlags&PreviewOrdering.NoSorter)!=0)) {
            var pose=Pose(part);
            Part? core=part.HairCore;
            bool paired=false;
            if(core!=null&&ordered.Contains(core)){
                var corePose=Pose(core);
                paired=pose.Model==corePose.Model&&pose.Positions.AsSpan().SequenceEqual(corePose.Positions);
            }
            DrawPart(part,view,pose,paired?core:null);
        }
        gl.DepthMask(1);
        gl.DepthFunc(0x0201);
        gl.Enable(DepthTest);
        gl.Disable(Blend);
        gl.Disable(Cull);
        gl.FrontFace(0x0901);
        if(Wireframe)gl.PolygonMode(0x0408,0x1B02);
        gl.BindVertexArray(0);

        FaceDrawPose Pose(Part part) => world!=null && world.Faces.TryGetValue(part.Source,out var posed)
            ? posed : new(part.Source.Positions,part.Source.PreviewTransform);
    }

    void DrawGuides(WorldFrame frame,Matrix4x4 view)
    {
        if(!ReferenceEquals(frame.Guides,currentGuides))
        {
            ClearGuides();
            currentGuides=frame.Guides;
            foreach(var source in frame.Guides)
            {
                if(source.Indices.Length==0)continue;
                uint vao;
                gl.GenVertexArrays(1,&vao);
                gl.BindVertexArray(vao);
                uint positions=Buffer(ArrayBuffer);
                gl.BufferData(ArrayBuffer,source.Positions.Length*12,null,0x88E8);
                Attribute(0,3,12,0);
                uint indices=Buffer(ElementBuffer);
                fixed(int* data=source.Indices)gl.BufferData(ElementBuffer,source.Indices.Length*4,data,0x88E4);
                guides.Add(new(source,vao,positions,indices));
                GuideAllocations++;
            }
        }
        gl.Disable(Cull);
        Int("materialType",-1);
        foreach(var guide in guides)
        {
            var source=guide.Source;
            if(!source.Visible || source.Body&&!frame.ShowBody)continue;
            gl.BindVertexArray(guide.Vao);
            if(source.Version!=guide.Revision)
            {
                gl.BindBuffer(ArrayBuffer,guide.Positions);
                fixed(Vector3* data=source.Positions)gl.BufferSubData(ArrayBuffer,0,source.Positions.Length*12,data);
                guide.Revision=source.Version;
            }
            Matrix("modelView",source.Model*ToDisplay*view);
            Vec("guideColor",source.Color);
            Int("guideLighting",source.Body?1:0);
            gl.DrawElements(Triangles,source.Indices.Length,UnsignedInt,0);
        }
    }

    void ClearGuides()
    {
        foreach(var guide in guides)
        {
            uint vao=guide.Vao, positions=guide.Positions, indices=guide.Indices;
            gl.DeleteVertexArrays(1,&vao);
            gl.DeleteBuffers(1,&positions);
            gl.DeleteBuffers(1,&indices);
        }
        guides.Clear();
    }

    internal static bool IsHair(FacePart face) => face.IsPreviewHair;

    public void InvalidateScene() => current = null;

    void Add(FacePart face)
    {
        var part = new Part(face);
        uint vao;
        gl.GenVertexArrays(1, &vao);
        part.Vao = vao;
        parts.Add(part);
        GeometryAllocations++;
        gl.BindVertexArray(vao);
        part.Dynamic = Buffer(ArrayBuffer);
        gl.BufferData(ArrayBuffer, face.Reference.Length * 24, null, 0x88E8);
        Attribute(0,3,24,0);
        Attribute(1,3,24,12);
        part.Static = Buffer(ArrayBuffer);
        var data = PreviewVertexPayload.PackStatic(face);
        bool hasColors=face.Colors.Length==face.Reference.Length;
        bool vertexColor = (face.Lighting.Flags2 & (1u<<5)) != 0 && hasColors;
        fixed (float* p = data) gl.BufferData(ArrayBuffer, data.Length*4, p, 0x88E4);
        Attribute(2,2,28,0);
        Attribute(3,4,28,8);
        Attribute(4,1,28,24);
        part.Index = Buffer(ElementBuffer);
        fixed (int* p = face.Indices) gl.BufferData(ElementBuffer, face.Indices.Length*4, p, 0x88E8);

        part.MaterialReport.Add($"{face.Name} [{face.HeadPartId}] · shader={face.Lighting.Type} · flags=0x{face.Lighting.Flags:X8}/0x{face.Lighting.Flags2:X8} · alpha=0x{face.AlphaFlags:X4}/{face.AlphaReference} · noSorter={(face.AlphaFlags&PreviewOrdering.NoSorter)!=0} · opacity={face.Opacity:R}");
        part.MaterialReport.Add($"{face.Name} [{face.HeadPartId}] · NIF={face.Source} · original shape block ordinal={face.SourceShapeIndex} · role={face.PreviewRole} · normal source={(face.Normals.Length==face.Reference.Length?"authored / transported":"geometric fallback")} · normal map mode={(face.Lighting.ModelSpaceNormals?"model space":"tangent space")}");
        var depth=PreviewOrdering.DepthState(face);
        part.MaterialReport.Add($"{face.Name} · CPU static upload SHA256={PreviewVertexPayload.Hash(data)}; stride=28; zero coverage depth guard={PreviewOrdering.DiscardInvisibleDepth(face)} (not GPU readback)");
        part.MaterialReport.Add($"{face.Name} · depth test={depth.Test}; write={depth.Write}; source={(face.Lighting.HasAuthoredDepth?"NIF":"preview fallback")}; triangle sort={PreviewOrdering.SortTranslucentTriangles(face)}; UV scale={face.Lighting.UvScale}; offset={face.Lighting.UvOffset}; vertex RGB={vertexColor}; vertex alpha={(face.Lighting.Flags&8)!=0&&hasColors}");
        if((face.AlphaFlags&PreviewOrdering.NoSorter)!=0)
        {
            string note=$"{face.Name} · No Sorter: authored triangle order and input-order anchor retained; inter-pass order remains approximate.";
            part.MaterialReport.Add(note);issues.Add(note);
        }
        if(!face.VisibleInPreview){part.MaterialReport.Add($"{face.Name} · nonvisual {face.Visibility}; materials not uploaded (inspection geometry only).");return;}
        string Ref(int slot)=>face.TextureReferences.ElementAtOrDefault(slot)??"";
        string PathFor(int slot)=>slot==0?face.TexturePath:face.AuxiliaryTextures.ElementAtOrDefault(slot)??"";
        void Record(string role,int slot,string actual,string state)
        {
            string requested=slot==0?face.TextureReference:slot<0?"":Ref(slot);
            part.SlotReport.Add((!string.IsNullOrWhiteSpace(requested)||!string.IsNullOrWhiteSpace(actual),state));
            part.MaterialReport.Add($"{face.Name} [{face.HeadPartId}] · {role}" +
                (slot>=0?$" (NIF {slot})":"")+$" · requested={requested} · resolved={actual} · {state}");
        }
        void Load(int unit,string role,int slot,BitmapSource? fallback=null,string fallbackName="",bool enabled=true,bool preferFallback=false)
        {
            string path=PathFor(slot);
            if(!enabled){Record(role,slot,path,face.Lighting.UsesTextureSlot(slot)?"GPU skipped: dependency missing or rejected":"GPU skipped: inactive material input");return;}
            string decodeProblem="";
            if(!preferFallback&&path.Length>0)
            {
                part.Textures[unit]=AuthoredTexture(path,out decodeProblem);
                if(part.Textures[unit]!=0){Record(role,slot,path,"GPU uploaded (authored DDS mip chain)");return;}
            }
            string mipProblem=decodeProblem;
            BitmapSource? image=preferFallback?fallback:DecodePath(path,out decodeProblem);
            if(preferFallback)path=fallbackName;
            else if(image==null&&fallback!=null){image=fallback;path=fallbackName;}
            part.Textures[unit]=Texture(image,out string uploadProblem);
            string state=part.Textures[unit]!=0?"GPU uploaded":image!=null?"GPU rejected: "+uploadProblem:
                decodeProblem.Length>0?"DDS rejected: "+decodeProblem:"GPU skipped: resource not resolved";
            if(part.Textures[unit]!=0)state+=" (generated mip chain: "+(mipProblem.Length>0?mipProblem:"composed or fallback image")+")";
            if(part.Textures[unit]!=0&&decodeProblem.Length>0)state+=" (original DDS rejected: "+decodeProblem+")";
            Record(role,slot,path,state);
        }
        bool faceGen=face.Lighting.Type==4;
        Load(0,"Diffuse",0,face.ErinTintedDiffuse??face.Diffuse,
            face.ErinTintedDiffuse!=null?"Erin composed diffuse ("+face.TexturePath+")":face.TexturePath,
            preferFallback:face.ErinTintedDiffuse!=null);
        Load(1,"Normal",1);
        if(faceGen)
        {
            Load(2,"Face tint",6,face.PresetFaceTint,"RaceMenu composed tint",enabled:part.Textures[0]!=0);
            if((face.Lighting.Flags&(1<<10))!=0||Ref(3).Length>0)
                Load(3,"Face detail",3,enabled:(face.Lighting.Flags&(1<<10))!=0);
        }
        int specularSlot=face.Lighting.ModelSpaceNormals?7:faceGen?-1:6;
        if(specularSlot>=0)Load(4,"Specular",specularSlot);
        if(face.PresetOverlay!=null)Load(5,"Face overlay",-1,face.PresetOverlay,"RaceMenu composed overlay",preferFallback:true);
        if(face.Lighting.UsesSubsurface||face.Lighting.UsesGlow)
            Load(8,face.Lighting.UsesGlow?"Glow (preview approximation)":"Subsurface tint (preview approximation)",2);
        if(!faceGen&&face.Lighting.UsesHeight)Load(9,"Height",3);
        if(face.Lighting.UsesBacklight)Load(10,"Backlight",7);
        if(face.Lighting.UsesEnvironment)
        {
            part.MaterialReport.Add($"{face.Name} · reflection mode: {(face.Lighting.UsesEyeEnvironment?"dedicated eye":"generic environment")} · scale={face.Lighting.EnvironmentReflectionScale:R} · eye data={face.EyeParameters.Length}");
            string path=PathFor(4);
            string problem="";
            if(path.Length>0)part.EyeCube=EyeCubeTexture(face.Name,path,out problem);
            Record(face.Lighting.UsesEyeEnvironment?"Eye environment":face.Lighting.Type==16?"Eye generic environment":"Environment cubemap",4,path,part.EyeCube!=0?"GPU uploaded":path.Length==0?
                "GPU skipped: resource not resolved":problem);
            if(Ref(5).Length>0||PathFor(5).Length>0)
                Load(6,face.Lighting.UsesEyeEnvironment?"Eye environment mask":face.Lighting.Type==16?"Eye generic environment mask":"Environment mask",5,enabled:part.EyeCube!=0);
        }
        for(int slot=0;slot<face.TextureReferences.Length;slot++)
        {
            bool consumed=slot is 0 or 1||faceGen&&(slot is 3 or 6)||slot==specularSlot||
                face.Lighting.UsesEnvironment&&(slot is 4 or 5)||
                slot==2&&(face.Lighting.UsesSubsurface||face.Lighting.UsesGlow)||
                slot==3&&face.Lighting.UsesHeight||slot==7&&face.Lighting.UsesBacklight;
            if(!consumed&&Ref(slot).Length>0)Record("DDS",slot,PathFor(slot),"GPU skipped: inactive or not implemented for this material feature");
        }
    }

    uint EyeCubeTexture(string part,string path,out string problem)
    {
        problem="";
        if(cubeTextures.TryGetValue(path,out uint cached))return cached;
        uint texture=0;
        bool uploading=false;
        try
        {
            int limit;
            gl.GetIntegerv(MaxCubeSize,&limit);
            var faces=DdsTexture.ReadCube(path,limit,long.MaxValue);
            uploading=true;
            gl.GenTextures(1,&texture);
            gl.BindTexture(TextureCube,texture);
            for(int i=0;i<faces.Count;i++)
                for(int level=0;level<faces[i].Length;level++)
                {
                    var mip=faces[i][level];
                    fixed(byte* data=mip.Rgba)
                        gl.TexImage2D(CubePositiveX+(uint)i,level,0x8058,mip.Side,mip.Side,0,0x1908,0x1401,data);
                }
            gl.TexParameteri(TextureCube,0x813D,faces[0].Length-1);
            gl.TexParameteri(TextureCube,0x2801,faces[0].Length>1?0x2703:0x2601);
            gl.TexParameteri(TextureCube,0x2800,0x2601);
            foreach(uint axis in new uint[]{0x2802,0x2803,0x8072})gl.TexParameteri(TextureCube,axis,0x812F);
            uint error=gl.GetError();
            if(error!=0)throw new InvalidDataException($"OpenGL cube upload failed (0x{error:X}).");
        }
        catch(Exception error)when(ImportFiles.Expected(error)||error is OutOfMemoryException)
        {
            if(texture!=0)gl.DeleteTextures(1,&texture);
            texture=0;
            problem=(uploading?"GPU rejected: ":"DDS rejected: ")+error.Message;
            issues.Add($"{part} · Eye environment {Path.GetFileName(path)}: {problem}");
        }
        if(texture!=0)cubeTextures.Add(path,texture);
        return texture;
    }

    uint AuthoredTexture(string path,out string problem)
    {
        problem="";
        uint texture=0;
        try
        {
            var info=new FileInfo(path);
            string key=Path.GetFullPath(path)+"|"+info.Length+"|"+info.LastWriteTimeUtc.Ticks;
            if(authoredTextures.TryGetValue(key,out uint cached))return cached;
            if(maxTextureSize==0){int limit;gl.GetIntegerv(MaxTextureSize,&limit);maxTextureSize=limit;}
            var levels=DdsTexture.ReadMipChain(path,maxTextureSize,long.MaxValue);
            if(levels.Count==1)
            {
                problem="DDS stores only the top level; regenerate mipmaps from it.";
                return 0;
            }
            gl.GenTextures(1,&texture);
            gl.BindTexture(Texture2D,texture);
            for(int level=0;level<levels.Count;level++)
            {
                var mip=levels[level];
                fixed(byte* pixels=mip.Bgra)
                    gl.TexImage2D(Texture2D,level,0x8058,mip.Width,mip.Height,0,0x80E1,0x1401,pixels);
            }
            gl.TexParameteri(Texture2D,0x813D,levels.Count-1);
            gl.TexParameteri(Texture2D,0x2801,0x2703);
            gl.TexParameteri(Texture2D,0x2800,0x2601);
            uint error=gl.GetError();
            if(error!=0)throw new InvalidDataException($"OpenGL authored mip upload failed (0x{error:X}).");
            authoredTextures.Add(key,texture);
            return texture;
        }
        catch(Exception error)when(ImportFiles.Expected(error)||error is OutOfMemoryException)
        {
            if(texture!=0)gl.DeleteTextures(1,&texture);
            problem=error.Message;
            issues.Add($"{Path.GetFileName(path)} · authored mips unavailable: {problem}");
            return 0;
        }
    }

    BitmapSource? DecodePath(string path,out string problem)
    {
        problem="";
        if (path.Length==0) return null;
        try { return DdsTexture.Load(path, true, 0); }
        catch (Exception e) when (ImportFiles.Expected(e)||e is OutOfMemoryException) { problem=e.Message; issues.Add($"{Path.GetFileName(path)} · {problem}"); return null; }
    }

    uint Texture(BitmapSource? image,out string problem)
    {
        problem="";
        if (image == null) return 0;
        if (textures.TryGetValue(image, out uint texture)) return texture;
        if (maxTextureSize == 0)
        {
            int maximum;
            gl.GetIntegerv(MaxTextureSize,&maximum);
            maxTextureSize = maximum;
        }
        if (image.PixelWidth>maxTextureSize || image.PixelHeight>maxTextureSize)
        {
            problem=$"DDS {image.PixelWidth} × {image.PixelHeight} exceeds this OpenGL device's texture limit ({maxTextureSize}).";
            issues.Add(problem);
            return 0;
        }
        int stride = image.PixelWidth*4;
        long size = (long)stride * image.PixelHeight;
        if (size > Array.MaxLength)
        {
            problem=$"DDS {image.PixelWidth} × {image.PixelHeight} exceeds the available texture upload memory.";
            issues.Add(problem);
            return 0;
        }
        byte[] pixels;
        try { pixels=new byte[(int)size]; image.CopyPixels(pixels,stride,0); }
        catch(OutOfMemoryException error){problem="Actual texture upload allocation failed: "+error.Message;issues.Add(problem);return 0;}
        gl.GenTextures(1,&texture);
        gl.BindTexture(Texture2D,texture);
        gl.TexParameteri(Texture2D,0x2801,0x2703);
        gl.TexParameteri(Texture2D,0x2800,0x2601);
        // Preserve encoded color RGB so FaceGen tint composition is applied before linear lighting.
        fixed (byte* p = pixels) gl.TexImage2D(Texture2D,0,0x8058,image.PixelWidth,image.PixelHeight,0,0x80E1,0x1401,p);
        gl.GenerateMipmap(Texture2D);
        uint error = gl.GetError();
        if (error != 0)
        {
            gl.DeleteTextures(1,&texture);
            problem=$"DDS {image.PixelWidth} × {image.PixelHeight} OpenGL upload failed (0x{error:X}).";
            issues.Add(problem);
            return 0;
        }
        textures.Add(image,texture);
        return texture;
    }

    void DrawPart(Part p, Matrix4x4 view, FaceDrawPose pose,Part? core=null)
    {
        var face = p.Source;
        gl.BindVertexArray(p.Vao);
        if (!ReferenceEquals(p.Uploaded,pose.Positions) || p.Revision!=pose.Revision ||
            !ReferenceEquals(p.RestReference,face.Reference) || p.RestExported!=face.ExportedGeometry) UploadPositions(p,pose);
        var m = face.Lighting;
        var depth=InspectOpaque?(Test:true,Write:true):PreviewOrdering.DepthState(face);
        Int("inspectionMode",(int)InspectionMode);
        // In GL disabling depth testing also disables depth writes. ALWAYS
        // is the equivalent of a disabled comparison with enabled writes.
        if(depth.Test||depth.Write)gl.Enable(DepthTest);else gl.Disable(DepthTest);
        gl.DepthFunc(depth.Test?0x0201u:0x0207u);
        gl.DepthMask(depth.Write?(byte)1:(byte)0);
        Matrix("modelView",pose.Model*ToDisplay*view);
        Matrix("normalMapView",(pose.NormalMapModel??pose.Model)*ToDisplay*view);
        gl.FrontFace(pose.Model.GetDeterminant()<0 ? 0x0900u : 0x0901u);
        Vec("uvOffset",m.UvOffset);
        Vec("uvScale",m.UvScale);
        Int("materialType",m.Type);
        Int("normalMode",m.ModelSpaceNormals ? 1 : 2);
        Int("doubleSided",m.DoubleSided ? 1 : 0);
        Int("alphaFunction",PreviewOrdering.AlphaTest(face));
        Int("coreAlphaFunction",core==null?0:PreviewOrdering.AlphaTest(core.Source));
        Number("coreAlphaThreshold",core==null?0:core.Source.AlphaReference/255f);
        Int("alphaBlend",p.Transparent ? 1 : 0);
        Int("discardInvisibleDepth",!InspectOpaque&&PreviewOrdering.DiscardInvisibleDepth(face)?1:0);
        Number("alphaThreshold",face.AlphaReference/255f);
        Number("opacity",face.Opacity);
        Number("specular",(m.Flags & 1) != 0 && (!m.ModelSpaceNormals || p.Textures[4] != 0) ? m.SpecularStrength : 0);
        Number("gloss",m.Glossiness);
        Vec("specularColor",m.SpecularColor);
        Vec("emissiveColor",m.PresetEmissiveColor);
        Number("emissiveMultiplier",m.PresetEmissiveMultiplier);
        Vec("hairColor",FaceTint.HairColor(face));
        Vec("skinMaterialTint",face.PresetMaterialTint??Vector3.One);
        for (int i=0; i<p.Textures.Length; i++)
        {
            if(i==7)continue; // unit 7 is samplerCube
            gl.ActiveTexture(0x84C0u+(uint)i);
            gl.BindTexture(Texture2D,p.Textures[i]);
        }
        Int("diffuseMap",0); Int("normalMap",1); Int("tintMap",2); Int("detailMap",3); Int("specMap",4); Int("overlayMap",5);
        Int("eyeMask",6);Int("subsurfaceMap",8);Int("heightMap",9);Int("backlightMap",10);
        Int("hasSubsurface",p.Textures[8]!=0&&m.UsesSubsurface?1:0);
        Int("hasGlow",p.Textures[8]!=0&&m.UsesGlow?1:0);
        Int("hasHeight",p.Textures[9]!=0?1:0);
        Int("hasBacklight",p.Textures[10]!=0?1:0);
        gl.ActiveTexture(0x84C7);
        gl.BindTexture(TextureCube,p.EyeCube);
        bool hasEyeMask=p.Textures[6]!=0;
        bool reflection=p.EyeCube!=0&&(hasEyeMask||string.IsNullOrWhiteSpace(face.TextureReferences.ElementAtOrDefault(5)));
        Number("eyeReflectionScale",reflection?m.EnvironmentReflectionScale:0);
        Int("hasEyeMask",hasEyeMask?1:0);
        Int("hasEyeParameters",m.UsesEyeEnvironment&&face.EyeParameters.Length>0&&face.EyeParameters.Length==face.Reference.Length?1:0);
        Vec("leftEyeCenter",m.LeftEyeCenter);
        Vec("rightEyeCenter",m.RightEyeCenter);
        Int("hasOverlay",p.Textures[5]!=0 ? 1 : 0);
        Int("hasDiffuse",p.Textures[0]!=0 ? 1 : 0); Int("hasNormal",p.Textures[1]!=0 ? 1 : 0);
        Int("hasTint",p.Textures[2]!=0 ? 1 : 0); Int("hasDetail",p.Textures[3]!=0 ? 1 : 0); Int("hasSpecMap",p.Textures[4]!=0 ? 1 : 0);
        if (m.DoubleSided) gl.Disable(Cull); else { gl.Enable(Cull); gl.CullFace(0x0405); }
        if (p.Transparent)
        {
            uint[] factors=[1,0,0x0300,0x0301,0x0306,0x0307,0x0302,0x0303,0x0304,0x0305,0x0308];
            int src=(face.AlphaFlags>>1)&15, dst=(face.AlphaFlags>>5)&15;
            gl.BlendFunc((face.AlphaFlags&1)!=0 && src<factors.Length ? factors[src] : 0x0302,
                         (face.AlphaFlags&1)!=0 && dst<factors.Length-1 ? factors[dst] : 0x0303);
        }
        // Ordinary blended eyes and brows also need stable triangle ordering.
        // Preserve authored order for No Sorter and unrelated materials.
        bool sort=!InspectOpaque&&PreviewOrdering.SortTranslucentTriangles(face);
        if(sort){
            var mv=pose.Model*ToDisplay*view;
            var axis=PreviewNormals.Unit(new Vector3(mv.M13,mv.M23,mv.M33));
            if(!p.HasSortedIndices||!ReferenceEquals(p.SortedPositions,pose.Positions)||p.SortedRevision!=pose.Revision||p.SortedAxis!=axis){
                if(p.SortedIndices?.Length!=face.Indices.Length){p.SortedIndices=new int[face.Indices.Length];p.SortOrder=new (float depth,int index)[face.Indices.Length/3];}
                if(p.VertexDepth?.Length!=pose.Positions.Length)p.VertexDepth=new float[pose.Positions.Length];
                var indices=p.SortedIndices!;
                PreviewOrdering.SortTriangles(face.Indices,pose.Positions,axis,indices,p.SortOrder!,p.VertexDepth!);
                gl.BindBuffer(ElementBuffer,p.Index);
                fixed(int* data=indices)gl.BufferSubData(ElementBuffer,0,indices.Length*4,data);
                p.SortedPositions=pose.Positions;p.SortedRevision=pose.Revision;p.SortedAxis=axis;p.HasSortedIndices=true;
            }
        }else if(p.HasSortedIndices){
            gl.BindBuffer(ElementBuffer,p.Index);
            fixed(int* data=face.Indices)gl.BufferSubData(ElementBuffer,0,face.Indices.Length*4,data);
            p.HasSortedIndices=false;
        }
        gl.DrawElements(Triangles,face.Indices.Length,UnsignedInt,0);
    }

    void UploadPositions(Part part,FaceDrawPose pose)
    {
        var face=part.Source;
        if(part.RestNormals==null||!ReferenceEquals(part.RestReference,face.Reference)||part.RestExported!=face.ExportedGeometry)
        {
            part.RestNormals=PreviewNormals.Rest(face);
            part.RestReference=face.Reference;
            part.RestExported=face.ExportedGeometry;
        }
        var normals=pose.Normals is { } supplied&&supplied.Length==pose.Positions.Length?supplied:
            pose.NormalMapModel==null?PreviewNormals.Evaluate(face,pose.Positions,part.RestNormals):
            PreviewNormals.Geometric(pose.Positions,face.Indices);
        int count=checked(pose.Positions.Length*2);
        if(part.VertexUpload?.Length!=count)part.VertexUpload=new Vector3[count];
        var vertices=part.VertexUpload!;
        for (int i=0;i<normals.Length;i++) { vertices[i*2]=pose.Positions[i]; vertices[i*2+1]=normals[i]; }
        gl.BindBuffer(ArrayBuffer,part.Dynamic);
        fixed (Vector3* data=vertices) gl.BufferSubData(ArrayBuffer,0,vertices.Length*12,data);
        part.SortCenter=Part.MeshCenter(pose.Positions);
        part.Uploaded=pose.Positions;
        part.Revision=pose.Revision;
        PositionUploads++;
    }

    uint Buffer(uint target) { uint value; gl.GenBuffers(1,&value); gl.BindBuffer(target,value); return value; }
    void Attribute(uint location,int count,int stride,int offset)
    { gl.VertexAttribPointer(location,count,Float,0,stride,offset); gl.EnableVertexAttribArray(location); }
    int Uniform(string name)
    {
        if (uniforms.TryGetValue(name,out int location)) return location;
        var utf8=Encoding.UTF8.GetBytes(name+"\0");
        fixed (byte* p=utf8) location=gl.GetUniformLocation(program,p);
        uniforms.Add(name,location); return location;
    }
    void Matrix(string name,Matrix4x4 matrix) => gl.UniformMatrix4fv(Uniform(name),1,0,&matrix.M11);
    void Int(string name,int value) => gl.Uniform1i(Uniform(name),value);
    void Number(string name,float value) => gl.Uniform1f(Uniform(name),value);
    void Vec(string name,Vector3 v) => gl.Uniform3f(Uniform(name),v.X,v.Y,v.Z);
    void Vec(string name,Vector2 v) => gl.Uniform2f(Uniform(name),v.X,v.Y);

    // Explicit verification only: no synchronous GPU readback in ordinary
    // preview or animation playback. Compare the three actual GL buffers to
    // their CPU payloads, including the active sorted/original index stream.
    internal (string Name,bool Static,bool Dynamic,bool Indices)[] AuditGeometryBuffers()
    {
        var read=(delegate* unmanaged<uint,nint,nint,void*,void>)Gl.Address("glGetBufferSubData");
        var result=new List<(string Name,bool Static,bool Dynamic,bool Indices)>();
        try{
            foreach(var part in parts){
                if(part.Uploaded==null||part.VertexUpload==null)continue;
                var expected=PreviewVertexPayload.PackStatic(part.Source);
                var actual=new float[expected.Length];
                var dynamicData=new Vector3[part.VertexUpload.Length];
                var indices=new int[part.Source.Indices.Length];
                gl.BindVertexArray(part.Vao);
                gl.BindBuffer(ArrayBuffer,part.Static);
                fixed(float* data=actual)read(ArrayBuffer,0,checked(actual.Length*4),data);
                gl.BindBuffer(ArrayBuffer,part.Dynamic);
                fixed(Vector3* data=dynamicData)read(ArrayBuffer,0,checked(dynamicData.Length*12),data);
                gl.BindBuffer(ElementBuffer,part.Index);
                fixed(int* data=indices)read(ElementBuffer,0,checked(indices.Length*4),data);
                uint error=gl.GetError();
                if(error!=0)throw new InvalidOperationException($"Geometry readback failed (0x{error:X}): {part.Source.Name}");
                result.Add((part.Source.Name,actual.AsSpan().SequenceEqual(expected),
                    dynamicData.AsSpan().SequenceEqual(part.VertexUpload),
                    indices.AsSpan().SequenceEqual(part.HasSortedIndices?part.SortedIndices!:part.Source.Indices)));
            }
            return result.ToArray();
        }finally{gl.BindVertexArray(0);gl.BindBuffer(ArrayBuffer,0);}
    }

    public float[] CaptureDepth(int width,int height)
    {
        var depth=new float[checked(width*height)];
        fixed(float* p=depth)gl.ReadPixels(0,0,width,height,0x1902,0x1406,p);
        if(gl.GetError()!=0)throw new InvalidOperationException("Could not read OpenGL depth.");
        return depth;
    }

    public byte[] Capture(int width,int height)
    {
        var pixels = new byte[checked(width*height*4)];
        fixed(byte* p=pixels) gl.ReadPixels(0,0,width,height,0x80E1,0x1401,p);
        if (gl.GetError()!=0) throw new InvalidOperationException("Could not read the OpenGL framebuffer.");
        return pixels;
    }

    void ClearResources()
    {
        foreach(var p in parts)
        {
            uint vao=p.Vao; gl.DeleteVertexArrays(1,&vao);
            uint[] buffers=[p.Dynamic,p.Static,p.Index];
            fixed(uint* b=buffers) gl.DeleteBuffers(3,b);
        }
        foreach(uint t in textures.Values) { uint texture=t; gl.DeleteTextures(1,&texture); }
        foreach(uint t in authoredTextures.Values){uint texture=t;gl.DeleteTextures(1,&texture);}
        authoredTextures.Clear();
        foreach(uint t in cubeTextures.Values)
            if(t!=0){uint texture=t;gl.DeleteTextures(1,&texture);}
        parts.Clear();
        textures.Clear();
        cubeTextures.Clear();
        issues.Clear();
    }

    public void Dispose() { ClearGuides(); ClearResources(); gl.DeleteProgram(program); }
}
