using System.IO;
using System.Numerics;
using System.Text.Json;

namespace FaceAssets;

// skee64 PresetInterface and NiTransformInterface. Engine matrices operate on
// column vectors; System.Numerics uses row vectors, so rotations transpose and
// base * override becomes override * base here.
internal sealed class RaceMenuNodeTransforms
{
    internal sealed record Node(string Name, Matrix4x4 Local);
    const string HeadNode="NPC Head [Head]";
    readonly Dictionary<string, Matrix4x4> nodes = new(StringComparer.Ordinal);

    public static RaceMenuNodeTransforms Read(JsonElement preset, GameResources resources, List<string> notes)
    {
        var result = new RaceMenuNodeTransforms();
        if (!preset.TryGetProperty("transforms",out var rows) || rows.ValueKind == JsonValueKind.Null) return result;
        if (rows.ValueKind != JsonValueKind.Array || rows.GetArrayLength()>2048)
        { notes.Add("RaceMenu node transforms: invalid or excessive data omitted."); return result; }

        int defaultScaleMode=ScaleMode(resources,notes);
        var duplicates = new HashSet<string>(StringComparer.Ordinal);
        foreach (var row in rows.EnumerateArray())
        {
            string? diagnosticNode=null;
            try
            {
                if (row.GetProperty("firstPerson").GetBoolean()) continue;
                var name=row.GetProperty("node").GetString();diagnosticNode=name;
                if (string.IsNullOrWhiteSpace(name) || name.Length>512) throw new InvalidDataException("invalid node name");
                if (!duplicates.Add(name))
                {
                    result.nodes.Remove(name);
                    notes.Add("Duplicate RaceMenu node transform omitted: "+name);
                    continue;
                }
                var keys=row.GetProperty("keys");
                if (keys.ValueKind!=JsonValueKind.Array || keys.GetArrayLength() is <1 or >64)
                    throw new InvalidDataException("invalid transform groups");
                Matrix4x4 combined=Matrix4x4.Identity;
                var prior=new List<Matrix4x4>();
                foreach (var key in keys.EnumerateArray())
                {
                    var value=ReadKey(key,defaultScaleMode);
                    // For multiple keys, require additive translations or multiplicative scales alone.
                    // Commutativity alone cannot establish native scale/rotation aggregation.
                    if (keys.GetArrayLength()>1 && prior.Any(p=>!CompatibleGroupComposition(p,value)))
                        throw new InvalidDataException("multi-key rotation/scale requires game transform registration");
                    combined*=value;prior.Add(value);
                }
                if(!HairPositionerPreset.SameFrame(combined,combined)||!Matrix4x4.Invert(combined,out var inverse)||!HairPositionerPreset.SameFrame(inverse,inverse))
                    throw new InvalidDataException("combined node transform is nonfinite or singular");
                if(combined!=Matrix4x4.Identity)result.nodes.Add(name,combined);
            }
            catch (Exception error) when (ImportFiles.Expected(error))
            { notes.Add("RaceMenu node transform omitted: "+(diagnosticNode??"unknown node")+" / "+error.Message); }
        }
        return result;
    }

    static bool CompatibleGroupComposition(Matrix4x4 a,Matrix4x4 b)
    {
        // Commutativity is not proof of the native NiOverride aggregation rules.
        // Keep independently additive translations and the existing verified
        // multiplicative scale-only subset (ReadKey rejects other scale modes).
        static bool TranslationOnly(Matrix4x4 m){m.Translation=Vector3.Zero;return m==Matrix4x4.Identity;}
        static bool ScaleOnly(Matrix4x4 m)=>m.M11>0&&m==Matrix4x4.CreateScale(m.M11);
        return a==Matrix4x4.Identity||b==Matrix4x4.Identity||
            TranslationOnly(a)&&TranslationOnly(b)||ScaleOnly(a)&&ScaleOnly(b);
    }

    static Matrix4x4 ReadKey(JsonElement key,int scaleMode)
    {
        var values=key.GetProperty("values");
        if(values.ValueKind!=JsonValueKind.Array || values.GetArrayLength()>32)
            throw new InvalidDataException("invalid node transform values");
        float scale=1;
        var translation=new float[3];
        float[] rotation=[1,0,0,0,1,0,0,0,1];
        var seen=new HashSet<(int,int)>();
        foreach (var row in values.EnumerateArray())
        {
            int code=row.GetProperty("key").GetInt32(), index=row.GetProperty("index").GetInt32(), type=row.GetProperty("type").GetInt32();
            if (!seen.Add((code,index))) throw new InvalidDataException("duplicate node transform component");
            var value=row.GetProperty("data");
            if(code==40)throw new InvalidDataException("NodeDestination requires verified runtime reparenting (key 40)");
            if(code==33)
            {
                if(type!=3 || index!=0 || !value.TryGetInt32(out scaleMode))
                    throw new InvalidDataException("invalid node scale mode");
                continue;
            }
            if(type!=4 || !value.TryGetSingle(out float number) || !float.IsFinite(number))
                throw new InvalidDataException("invalid node transform component");
            switch(code)
            {
                case 30 when index==0 && number>0 && number<=100: scale=number; break;
                case 31 when index is >=0 and <3 && Math.Abs(number)<=100000: translation[index]=number; break;
                case 32 when index is >=0 and <9 && Math.Abs(number)<=1.001f: rotation[index]=number; break;
                default: throw new InvalidDataException("node override requires runtime context or has an unsupported component");
            }
        }
        if(scale!=1&&scaleMode!=0)throw new InvalidDataException("nonmultiplicative scale requires runtime transform keys");
        var matrix=new Matrix4x4(rotation[0],rotation[3],rotation[6],0,
            rotation[1],rotation[4],rotation[7],0,rotation[2],rotation[5],rotation[8],0,0,0,0,1);
        var x=new Vector3(matrix.M11,matrix.M12,matrix.M13);
        var y=new Vector3(matrix.M21,matrix.M22,matrix.M23);
        var z=new Vector3(matrix.M31,matrix.M32,matrix.M33);
        if (Math.Abs(x.LengthSquared()-1)>.003f || Math.Abs(y.LengthSquared()-1)>.003f ||
            Math.Abs(z.LengthSquared()-1)>.003f || Math.Abs(Vector3.Dot(x,y))>.003f ||
            Math.Abs(Vector3.Dot(x,z))>.003f || Math.Abs(Vector3.Dot(y,z))>.003f ||
            Math.Abs(matrix.GetDeterminant()-1)>.004f) throw new InvalidDataException("node rotation is not orthonormal");
        return Matrix4x4.CreateScale(scale)*matrix*Matrix4x4.CreateTranslation(translation[0],translation[1],translation[2]);
    }

    static int ScaleMode(GameResources resources,List<string> notes)
    {
        // skee64 defaults to multiplicative scale (General/iScaleMode=0).
        try
        {
            if(resources.Find("SKSE/Plugins/skee64.ini") is not string path)return 0;
            if(new FileInfo(path).Length>1024*1024)return -1;
            bool general=false;
            foreach(var raw in File.ReadLines(path))
            {
                string line=raw.Trim();
                if(line.StartsWith('['))general=line.Equals("[General]",StringComparison.OrdinalIgnoreCase);
                else if(general&&line.Split('=',2,StringSplitOptions.TrimEntries) is [var key,var value]&&
                    key.Equals("iScaleMode",StringComparison.OrdinalIgnoreCase))
                    return int.TryParse(value.Split(';',2)[0],out int mode)?mode:-1;
            }
            return 0;
        }
        catch(Exception error)when(ImportFiles.Expected(error))
        {notes.Add("RaceMenu scale mode unavailable: "+error.Message);return -1;}
    }

    public void Apply(FaceScene scene,List<string> notes)
    {
        if(nodes.Count==0)return;
        var applied=new HashSet<string>(StringComparer.Ordinal);
        // This is a skeleton node override shared by the assembled face.
        // Applying it only to rigid parts scales the eyes/brows away from
        // multi-bone skin. Apply once after conversion to head-local space.
        if(nodes.TryGetValue(HeadNode,out var headPlacement)&&scene.HasHeadBind&&
           scene.Parts.Any(p=>p.VisibleInPreview&&p.HeadPartType==1)&&
           !scene.Parts.Any(p=>p.ExportedGeometry))
        {
            foreach(var part in scene.Parts)part.PresetHeadPlacement=headPlacement;
            applied.Add(HeadNode);
            notes.Add("RaceMenu head node transform applied to assembled face: "+HeadNode);
        }
        foreach (var part in scene.Parts.Where(p=>p.VisibleInPreview && !p.HeadPartOwnershipUnresolved && (p.HeadPartType is 1 or 2 or 3 or 4 or 5 or 6 || p.HeadPartId.Length>0)))
        {
            if(part.ExportedGeometry)continue;
            var chain=part.PlacementNodes;
            if(!chain.Any(node=>node.Name!=HeadNode&&nodes.ContainsKey(node.Name)))continue;
            if(part.SkinBindings.Count>0 && part.PlacementBone==null)continue;
            Matrix4x4 original=Matrix4x4.Identity,evaluated=Matrix4x4.Identity;
            var names=new List<string>();
            foreach (var node in chain)
            {
                original*=node.Local;
                if(node.Name!=HeadNode&&nodes.TryGetValue(node.Name,out var change))
                { evaluated*=change*node.Local; names.Add(node.Name); }
                else evaluated*=node.Local;
            }
            if(!Matrix4x4.Invert(original,out var inverse))continue;
            var correction=evaluated*inverse;
            if(part.PlacementBone is { } bind)
            {
                if(!Matrix4x4.Invert(bind,out var inverseBind))continue;
                correction=bind*correction*inverseBind;
            }
            if(!float.IsFinite(correction.GetDeterminant()) || !Matrix4x4.Invert(correction,out _) || !FaceScene.Finite(correction.Translation))continue;
            part.PresetPlacement=correction;
            part.AppliedPlacementNodes=string.Join(", ",names);
            applied.UnionWith(names);
            notes.Add($"{part.Name}: RaceMenu local node transform applied ({part.AppliedPlacementNodes}).");
        }
        foreach(string name in nodes.Keys.Where(name=>!applied.Contains(name)))
            notes.Add("RaceMenu node left unchanged (baked Export Head or no proven third-person face attachment): "+name);
    }
}
