using System.Globalization;
using System.Numerics;
using System.Text.Json;

namespace FaceAssets;

// Independent implementation of the public HPOS RaceMenu storage convention.
// https://github.com/Iwillbewarlock/HairPositioner (HairOffset/Pivot)
// https://github.com/wugualua/HairPostionerUI (HPUIBridge storage names)
public sealed record HeadPartOffsetSetting(string Target,float[] Channels,int Pivot,string[]? OwnerIds=null,string? ResourceFingerprint=null,string? PresetHash=null);

internal static class HairPositionerPreset
{
    internal sealed class Offset
    {
        internal readonly float[] Channels=[0,0,0,0,0,0,1,1,1];
        internal int Pivot;
        internal bool Invalid;
        internal bool Identity=>Channels.Take(6).All(v=>v==0)&&Channels.Skip(6).All(v=>v==1);
    }
    internal sealed class Data
    {
        internal Dictionary<string,Offset> Groups=new(StringComparer.Ordinal);
        internal int Count;
        internal bool Worn;
        internal bool Present;
    }
    internal static Data Read(JsonElement root,List<string> notes,CancellationToken cancellation=default)
    {
        var result=new Data();
        if(!root.TryGetProperty("bodyMorphs",out var rows)||rows.ValueKind!=JsonValueKind.Array)return result;
        var seen=new Dictionary<string,float>(StringComparer.Ordinal);
        foreach(var row in rows.EnumerateArray())
        {
            cancellation.ThrowIfCancellationRequested();
            if(row.ValueKind!=JsonValueKind.Object||!row.TryGetProperty("name",out var name)||name.ValueKind!=JsonValueKind.String||
               !row.TryGetProperty("keys",out var keys)||keys.ValueKind!=JsonValueKind.Array)continue;
            string n=name.GetString()!;
            // Accept the actual RaceMenu export spelling HPOS_pivot/HPOS_B_pivot.
            // Canonicalize before duplicate detection so aliases cannot override
            // conflicting values depending on JSON order.
            if(n.StartsWith("HPOS_",StringComparison.Ordinal)&&n.EndsWith("_pivot",StringComparison.OrdinalIgnoreCase))
                n=n[..(n.Length-5)]+"Pivot";
            foreach(var key in keys.EnumerateArray())
            {
                if(key.ValueKind!=JsonValueKind.Object||!key.TryGetProperty("key",out var owner)||owner.ValueKind!=JsonValueKind.String||owner.GetString()!="HairPositioner")continue;
                result.Count++;
                if(!key.TryGetProperty("value",out var v)||v.ValueKind!=JsonValueKind.Number||!v.TryGetSingle(out float f)||!float.IsFinite(f))
                    f=float.NaN;
                if(seen.TryGetValue(n,out float old)&&old!=f)seen[n]=float.NaN;
                else seen.TryAdd(n,f);
            }
        }
        foreach(var (name,value) in seen)
        {
            cancellation.ThrowIfCancellationRequested();
            if(name is "HPOS_Present" or "HPOS_Worn")
            {
                if(value is not (0 or 1))notes.Add("HairPositioner invalid marker: "+name);
                if(name=="HPOS_Worn")result.Worn=value==1;
                if(name=="HPOS_Present")result.Present=value==1;
                continue;
            }
            if(!name.StartsWith("HPOS_",StringComparison.Ordinal)){notes.Add("HairPositioner unknown key: "+name);continue;}
            int last=name.LastIndexOf('_');
            string group=name[..last], channel=name[(last+1)..];
            bool validGroup=group is "HPOS" or "HPOS_B"||
                (group.StartsWith("HPOS_X",StringComparison.Ordinal)&&uint.TryParse(group.AsSpan(6),NumberStyles.None,CultureInfo.InvariantCulture,out _))||
                (group.StartsWith("HPOS_G_",StringComparison.Ordinal)&&group.Length==15&&uint.TryParse(group.AsSpan(7),NumberStyles.HexNumber,CultureInfo.InvariantCulture,out _));
            if(!validGroup){notes.Add("HairPositioner unknown target: "+name);continue;}
            if(!result.Groups.TryGetValue(group,out var offset))result.Groups.Add(group,offset=new());
            if(channel=="Pivot"&&value is 0 or 1 or 2){offset.Pivot=(int)value;continue;}
            if(channel.Length==2&&channel[0]=='C'&&channel[1] is >= '0' and <= '8')
            {
                int i=channel[1]-'0';
                // Same editing ranges as published bridge; reject malformed saved values, never clamp silently.
                float lo=i>=6?.5f:i>=3?-90:group=="HPOS_B"?-10:-15;
                float hi=i>=6?2:i>=3?90:group=="HPOS_B"?10:15;
                if(float.IsFinite(value)&&value>=lo&&value<=hi){offset.Channels[i]=value;continue;}
            }
            offset.Invalid=true;notes.Add("HairPositioner invalid/conflicting channel: "+name);
        }
        return result;
    }

    // System.Numerics row vectors: Rx * Rz * Ry is column-vector Ry * Rz * Rx.
    internal static Matrix4x4 Transform(Offset offset,Vector3 pivot)
    {
        var c=offset.Channels;const float radians=MathF.PI/180;
        return Matrix4x4.CreateTranslation(-pivot)*Matrix4x4.CreateRotationX(c[3]*radians)*
            Matrix4x4.CreateRotationZ(c[5]*radians)*Matrix4x4.CreateRotationY(c[4]*radians)*
            Matrix4x4.CreateTranslation(c[0],c[1],c[2])*Matrix4x4.CreateScale(c[6],c[7],c[8])*Matrix4x4.CreateTranslation(pivot);
    }
    // The legacy preview and export bind paths have different rotation conventions.
    // A local offset is shared by both renderers only when the evaluated local maps agree.
    // Do not reinterpret an arbitrary SMP bone as the head or mutate existing binds.
    internal static bool SameFrame(Matrix4x4 a,Matrix4x4 b)
    {
        static bool Close(float x,float y)=>float.IsFinite(x)&&float.IsFinite(y)&&MathF.Abs(x-y)<=1e-5f*MathF.Max(1,MathF.Max(MathF.Abs(x),MathF.Abs(y)));
        return Close(a.M11,b.M11)&&Close(a.M12,b.M12)&&Close(a.M13,b.M13)&&Close(a.M14,b.M14)&&
            Close(a.M21,b.M21)&&Close(a.M22,b.M22)&&Close(a.M23,b.M23)&&Close(a.M24,b.M24)&&
            Close(a.M31,b.M31)&&Close(a.M32,b.M32)&&Close(a.M33,b.M33)&&Close(a.M34,b.M34)&&
            Close(a.M41,b.M41)&&Close(a.M42,b.M42)&&Close(a.M43,b.M43)&&Close(a.M44,b.M44);
    }
    static bool Frame(FacePart part,out Matrix4x4 native,out Matrix4x4 preview)
    {
        preview=part.ToHead;native=Matrix4x4.Identity;
        if(!SameFrame(preview,preview)||!Matrix4x4.Invert(preview,out var inverse)||!SameFrame(inverse,inverse))return false;
        if(part.SkinBindings.Count==0)
            return part.HasOwnHeadBind||part.HeadBindSource=="same NIF inferred head frame";
        var heads=part.SkinBindings.Where(b=>b.Name=="NPC Head [Head]").Take(2).ToArray();
        if(heads.Length!=1)return false;
        native=heads[0].Bind;
        return SameFrame(native,native)&&Matrix4x4.Invert(native,out inverse)&&SameFrame(inverse,inverse);
    }
    internal static bool TryType(string group,out uint type)
    {
        type=0;
        if(group=="HPOS"){type=3;return true;}
        if(group=="HPOS_B"){type=4;return true;}
        return group.StartsWith("HPOS_X",StringComparison.Ordinal)&&uint.TryParse(group.AsSpan(6),NumberStyles.None,CultureInfo.InvariantCulture,out type)&&type>=7&&type!=uint.MaxValue;
    }
    internal static FacePart[] Targets(FaceScene scene,string group)
    {
        if(!TryType(group,out uint type))return [];
        var roots=scene.Parts.Where(p=>p.VisibleInPreview&&!p.HeadPartOwnershipUnresolved&&p.HeadPartType==type&&
            p.HeadPartRootIds.Length==1&&p.HeadPartId.Equals(p.HeadPartRootIds[0],StringComparison.OrdinalIgnoreCase))
            .Select(p=>p.HeadPartId).Distinct(StringComparer.OrdinalIgnoreCase).Take(2).ToArray();
        // Real imports keep declared roots even if their meshes failed to load.
        // Synthetic/standalone scenes can only use their explicitly mapped roots.
        if(scene.DeclaredHeadPartRoots.TryGetValue(type,out var declared))roots=declared;
        if(roots.Length!=1)return [];
        string root=roots[0];
        if(scene.MissingHeadParts.Any(m=>scene.DeclaredHeadPartMembership.TryGetValue(m.Id,out var owners)&&owners.Contains(root,StringComparer.OrdinalIgnoreCase)))return [];
        // Keep only members of the chosen root; an extra using another slot
        // does not constitute a separate adjustment target.
        var members=scene.Parts.Where(p=>p.VisibleInPreview&&p.HeadPartRootIds.Contains(root,StringComparer.OrdinalIgnoreCase)).ToArray();
        if(members.Any(p=>p.HeadPartOwnershipUnresolved||p.HeadPartRootIds.Length!=1||p.HeadPartId.Length==0)||
            scene.Parts.Any(p=>p.VisibleInPreview&&p.HeadPartOwnershipUnresolved&&p.UnresolvedHeadPartIds.Any(id=>members.Any(m=>m.HeadPartId.Equals(id,StringComparison.OrdinalIgnoreCase)))))return [];
        return members;
    }
    internal static bool Valid(HeadPartOffsetSetting setting)
    {
        if(setting==null||setting.Target==null||!TryType(setting.Target,out _)||setting.Channels is not {Length:9}||setting.Pivot is <0 or >2)return false;
        for(int i=0;i<9;i++)
        {
            float lo=i>=6?.5f:i>=3?-90:setting.Target=="HPOS_B"?-10:-15;
            float hi=i>=6?2:i>=3?90:setting.Target=="HPOS_B"?10:15;
            if(!float.IsFinite(setting.Channels[i])||setting.Channels[i]<lo||setting.Channels[i]>hi)return false;
        }
        return true;
    }
    static bool TryPlan(FaceScene scene,string group,Offset offset,out Dictionary<FacePart,Matrix4x4> staged,out string error,CancellationToken cancellation)
    {
        staged=new();error="";
        var parts=Targets(scene,group);
        if(parts.Length==0){error="target missing, multiple roots or ownership unproven";return false;}
        if(parts.Any(p=>p.ExportedGeometry)||scene.ExportedNifPath!=null)
        {error="Export Head may already contain the deformation";return false;}
        if(offset.Identity){foreach(var p in parts)staged.Add(p,Matrix4x4.Identity);return true;}
        var frames=new Dictionary<FacePart,(Matrix4x4 Native,Matrix4x4 Preview)>();
        foreach(var p in parts)if(Frame(p,out var native,out var preview))frames.Add(p,(native,preview));
        if(frames.Count!=parts.Length){error="head bind unavailable; an unrelated dominant bone is not a common head frame";return false;}
        // Unskinned geometry has an identity native frame. Only pool it with
        // skinned geometry if the common head attachment is independently verified.
        if(parts.Any(p=>p.SkinBindings.Count>0)&&parts.Any(p=>p.SkinBindings.Count==0&&!SameFrame(frames[p].Preview,Matrix4x4.Identity)))
        {error="mixed skinned/unskinned head frame unverified";return false;}
        double nx=0,ny=0,nz=0,px=0,py=0,pz=0;long count=0;
        if(offset.Pivot==1)foreach(var p in parts)foreach(var v in p.Reference)
        {
            if((count&4095)==0)cancellation.ThrowIfCancellationRequested();
            var n=Vector3.Transform(v,frames[p].Native);var q=Vector3.Transform(v,frames[p].Preview);
            if(!FaceScene.Finite(n)||!FaceScene.Finite(q)){error="invalid centroid coordinate";return false;}
            nx+=n.X;ny+=n.Y;nz+=n.Z;px+=q.X;py+=q.Y;pz+=q.Z;count++;
        }
        Vector3 nativeCenter=count==0?Vector3.Zero:new((float)(nx/count),(float)(ny/count),(float)(nz/count));
        Vector3 previewCenter=count==0?Vector3.Zero:new((float)(px/count),(float)(py/count),(float)(pz/count));
        Matrix4x4 Local(Matrix4x4 frame,Vector3 center)
        {
            Matrix4x4.Invert(frame,out var inverse);
            var pivot=offset.Pivot==2?frame.Translation:offset.Pivot==1?center:Vector3.Zero;
            return frame*Transform(offset,pivot)*inverse;
        }
        foreach(var p in parts)
        {
            cancellation.ThrowIfCancellationRequested();
            var local=Local(frames[p].Native,nativeCenter);
            var visual=Local(frames[p].Preview,previewCenter);
            if(!Matrix4x4.Invert(local,out _)||!SameFrame(local,visual))
            {staged.Clear();error="requested offset differs between native/animation and face preview bind conventions";return false;}
            bool valid=true;
            for(int i=0;i<p.Reference.Length;i++)
            {
                if((i&4095)==0)cancellation.ThrowIfCancellationRequested();
                var n=Vector3.Transform(p.Reference[i],local);var q=Vector3.Transform(p.Reference[i],visual);
                if(!FaceScene.Finite(n)||!FaceScene.Finite(q)||Vector3.Distance(n,q)>1e-4f)
                {valid=false;break;}
            }
            if(!valid)break;
            staged.Add(p,local);
        }
        if(staged.Count!=parts.Length){staged.Clear();error="invalid transform";return false;}
        return true;
    }
    static void Commit(Dictionary<FacePart,Matrix4x4> staged,string group,int pivot)
    {
        foreach(var (p,matrix) in staged)
        {
            p.HairPositionerPlacement=matrix;
            p.GeometryStages.RemoveAll(s=>s.StartsWith("HairPositioner ",StringComparison.Ordinal));
            p.GeometryStages.Add($"HairPositioner {group}: pivot={pivot}; local={matrix}");
        }
    }
    internal static void Apply(Data data,FaceScene scene,List<string> notes,CancellationToken cancellation=default)
    {
        scene.PresetHairPositioner=data;
        if(data.Count==0)return;
        notes.Add($"HairPositioner: {data.Count} stored values; {data.Groups.Count} targets.");
        if(!data.Present)notes.Add("HairPositioner presence marker unavailable: explicit stored channels used; absent values use neutral defaults, not native co-save state.");
        if(data.Worn)notes.Add("HairPositioner worn-follow deferred: head equipment is not loaded from a JSlot.");
        foreach(var p in scene.Parts)p.HairPositionerPlacement=Matrix4x4.Identity;
        foreach(var (group,offset) in data.Groups.OrderBy(g=>g.Key,StringComparer.Ordinal))
        {
            cancellation.ThrowIfCancellationRequested();
            if(offset.Invalid){notes.Add("HairPositioner target rejected: "+group);continue;}
            if(offset.Identity){notes.Add("HairPositioner identity target: "+group);continue;}
            if(group.StartsWith("HPOS_G_",StringComparison.Ordinal)){notes.Add("HairPositioner gear target deferred (saved runtime FormID): "+group);continue;}
            if(!TryPlan(scene,group,offset,out var staged,out string error,cancellation))
            {notes.Add("HairPositioner target deferred: "+group+" / "+error);continue;}
            Commit(staged,group,offset.Pivot);
            if(staged.Keys.Any(p=>p.ErinPlacement!=Matrix4x4.Identity))notes.Add("HairPositioner and Erin placement both present: native ordering not verified / "+group);
            notes.Add($"HairPositioner applied: {group} / {staged.Count} parts / pivot={offset.Pivot}");
        }
    }
    internal static HeadPartOffsetSetting Current(FaceScene scene,string group)
    {
        if(scene.HeadPartOffsets.FirstOrDefault(x=>x.Target==group) is { } manual)return manual with{Channels=(float[])manual.Channels.Clone()};
        if(scene.PresetHairPositioner?.Groups.GetValueOrDefault(group) is {Invalid:false} stored)
            return new(group,(float[])stored.Channels.Clone(),stored.Pivot);
        return new(group,[0,0,0,0,0,0,1,1,1],0);
    }
    internal static HeadPartOffsetSetting CopySetting(HeadPartOffsetSetting setting)=>setting with{
        Channels=(float[])setting.Channels.Clone(),OwnerIds=setting.OwnerIds?.ToArray()};
    static string Fingerprint(FaceScene scene,IEnumerable<FacePart> parts)
    {
        static int[] Matrix(Matrix4x4 m)=>new[]{m.M11,m.M12,m.M13,m.M14,m.M21,m.M22,m.M23,m.M24,m.M31,m.M32,m.M33,m.M34,m.M41,m.M42,m.M43,m.M44}.Select(BitConverter.SingleToInt32Bits).ToArray();
        var rows=parts.Select(p=>JsonSerializer.Serialize(new{p.HeadPartId,p.Name,p.LogicalModel,p.SourceShapeIndex,
            Hash=scene.SourceHashes.GetValueOrDefault(p.Source)??"",Count=p.Reference.Length,Frame=Matrix(p.ToHead),Roots=p.HeadPartRootIds,
            Neutral=Convert.ToHexString(System.Security.Cryptography.SHA256.HashData(System.Runtime.InteropServices.MemoryMarshal.AsBytes(p.Reference.AsSpan()))),
            Bind=p.SkinBindings.Where(b=>b.Name=="NPC Head [Head]").Select(b=>Matrix(b.Bind)).ToArray()})).Order(StringComparer.Ordinal);
        return Convert.ToHexString(System.Security.Cryptography.SHA256.HashData(System.Text.Encoding.UTF8.GetBytes(string.Join("\n",rows))));
    }
    internal static bool TrySet(FaceScene scene,HeadPartOffsetSetting setting,out string error,CancellationToken cancellation=default)
        =>TrySetMany(scene,[setting],out error,cancellation);
    internal static bool TrySetMany(FaceScene scene,IEnumerable<HeadPartOffsetSetting> settings,out string error,CancellationToken cancellation=default)
    {
        error="";
        var plans=new List<(HeadPartOffsetSetting Setting,Dictionary<FacePart,Matrix4x4> Parts)>();
        var claimed=new HashSet<FacePart>();var groups=new HashSet<string>(StringComparer.Ordinal);
        foreach(var setting in settings)
        {
            if(!Valid(setting)||!groups.Add(setting.Target)){error="invalid or duplicate target, channel or pivot";return false;}
            if(setting.PresetHash!=null&&setting.PresetHash!=scene.JslotHash){error="saved preset changed";return false;}
            var offset=new Offset{Pivot=setting.Pivot};Array.Copy(setting.Channels,offset.Channels,9);
            if(!TryPlan(scene,setting.Target,offset,out var staged,out error,cancellation))return false;
            if(staged.Keys.Any(p=>!claimed.Add(p))){error="overlapping adjustment targets";return false;}
            var owners=staged.Keys.Select(p=>p.HeadPartId).Distinct(StringComparer.OrdinalIgnoreCase).Order(StringComparer.OrdinalIgnoreCase).ToArray();
            if(setting.OwnerIds!=null&&!owners.SequenceEqual(setting.OwnerIds.Order(StringComparer.OrdinalIgnoreCase),StringComparer.OrdinalIgnoreCase)){error="saved target ownership changed";return false;}
            string fingerprint=Fingerprint(scene,staged.Keys);
            if(setting.ResourceFingerprint!=null&&setting.ResourceFingerprint!=fingerprint){error="saved target NIF, shape or bind changed; review adjustment manually";return false;}
            plans.Add((CopySetting(setting with{OwnerIds=owners,ResourceFingerprint=fingerprint,PresetHash=scene.JslotHash}),staged));
        }
        cancellation.ThrowIfCancellationRequested();
        foreach(var plan in plans)
        {
            var setting=plan.Setting;Commit(plan.Parts,setting.Target,setting.Pivot);
            scene.HeadPartOffsets.RemoveAll(x=>x.Target==setting.Target);
            scene.DeferredHeadPartOffsets.RemoveAll(x=>x.Target==setting.Target);
            scene.HeadPartOffsets.Add(setting);
            scene.Warnings.Add($"HairPositioner studio adjustment: {setting.Target} / {plan.Parts.Count} parts / pivot={setting.Pivot}");
        }
        return true;
    }
    internal static void Restore(FaceScene scene,HeadPartOffsetSetting setting,string? savedPresetHash,CancellationToken cancellation=default)
    {
        if(!Valid(setting)){scene.Warnings.Add("Invalid saved HeadPart adjustment omitted.");return;}
        setting=setting with{PresetHash=setting.PresetHash??savedPresetHash};
        string error="preset unavailable or changed";
        if(setting.PresetHash!=null&&setting.PresetHash==scene.JslotHash&&TrySet(scene,setting,out error,cancellation))
        {
            if(setting.ResourceFingerprint==null)scene.Warnings.Add("Legacy HeadPart adjustment restored without resource fingerprint: "+setting.Target);
            return;
        }
        scene.DeferredHeadPartOffsets.RemoveAll(x=>x.Target==setting.Target);
        scene.DeferredHeadPartOffsets.Add(CopySetting(setting));
        scene.Warnings.Add("HeadPart adjustment deferred (saved values retained): "+setting.Target+" / "+error);
    }
}
