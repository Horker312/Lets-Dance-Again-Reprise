
using System.IO;
using System.Numerics;
using System.Text.Json;

namespace FaceAssets;

internal sealed class RaceMenuSculpt
{
    readonly Dictionary<string,Dictionary<int,Dictionary<int,Vector3>>> groups = new(StringComparer.Ordinal);
    readonly HashSet<string> applied = new(StringComparer.Ordinal);
    readonly List<string> notes;
    int records, identical, conflicts, invalid;

    public RaceMenuSculpt(JsonElement morphs,List<string> notes,CancellationToken cancellation)
    {
        this.notes=notes;
        if(morphs.ValueKind!=JsonValueKind.Object||!morphs.TryGetProperty("sculpt",out var hosts)||hosts.ValueKind!=JsonValueKind.Array)return;
        records=hosts.GetArrayLength();
        // RaceMenu PresetInterface::LoadJsonPreset uses raw float deltas
        // when the saved quantization multiplier is absent or nonpositive.
        double divisor=1;
        if(morphs.TryGetProperty("sculptDivisor",out var scale) &&
           (!Numeric(scale,out divisor)||divisor!=Math.Truncate(divisor)||divisor>int.MaxValue))
        {
            notes.Add("Sculpt not applied: invalid divisor.");
            return;
        }

        if(divisor<=0)divisor=1;

        foreach(var host in hosts.EnumerateArray())
        {
            cancellation.ThrowIfCancellationRequested();
            if(!ReadHost(host,out string name,out int vertices)){invalid++;continue;}
            if(!host.TryGetProperty("data",out var rows)||rows.ValueKind==JsonValueKind.Null)continue;
            if(rows.ValueKind!=JsonValueKind.Array){invalid++;continue;}

            var block=new Dictionary<int,Vector3>();
            int rowNumber=0;
            foreach(var row in rows.EnumerateArray())
            {
                if((rowNumber++&1023)==0)cancellation.ThrowIfCancellationRequested();
                if(!TryDelta(row,vertices,divisor,out int index,out var delta)){invalid++;continue;}
                if(block.TryGetValue(index,out var old))
                {
                    if(old==delta){identical++;continue;}
                    conflicts++;
                }
                // RaceMenu MappedSculptData::force_insert assigns the later row within one block.
                block[index]=delta;
            }
            if(block.Count==0)continue;
            if(!groups.TryGetValue(name,out var sizes))groups.Add(name,sizes=new());
            if(!sizes.TryGetValue(vertices,out var values))sizes.Add(vertices,values=new());
            foreach(var (index,delta) in block)
            {
                // RaceMenu inserts the first whole block for a host. Preserve that priority
                // for overlaps, while also rescuing non-overlapping vertices from later blocks.
                if(values.TryAdd(index,delta))continue;
                if(values[index]==delta)identical++;else conflicts++;
            }
        }
    }

    static string Normalize(string name)=>name.Replace('\\','/').TrimStart('/').ToLowerInvariant();

    static bool ReadHost(JsonElement host,out string name,out int vertices)
    {
        name="";vertices=0;
        if(host.ValueKind!=JsonValueKind.Object||!host.TryGetProperty("host",out var path)||path.ValueKind!=JsonValueKind.String||
           !host.TryGetProperty("vertices",out var size)||size.ValueKind!=JsonValueKind.Number||!size.TryGetInt32(out vertices)||
           vertices<0||vertices>200000)return false;
        var raw=path.GetString();
        if(string.IsNullOrWhiteSpace(raw))return false;
        try{BsaArchive.Normalize(raw);}
        catch(InvalidDataException){return false;}
        name=Normalize(raw);
        return true;
    }

    static bool Numeric(JsonElement value,out double number)
    {
        number=0;
        return value.ValueKind==JsonValueKind.Number&&value.TryGetDouble(out number)&&double.IsFinite(number);
    }

    static bool TryDelta(JsonElement row,int vertices,double divisor,out int index,out Vector3 delta)
    {
        index=-1;delta=default;
        if(row.ValueKind!=JsonValueKind.Array||row.GetArrayLength()!=4||
           row[0].ValueKind!=JsonValueKind.Number||!row[0].TryGetInt32(out index)||index<0||index>ushort.MaxValue||vertices>0&&index>=vertices||
           !Numeric(row[1],out double x)||!Numeric(row[2],out double y)||!Numeric(row[3],out double z))return false;
        delta=new((float)(x/divisor),(float)(y/divisor),(float)(z/divisor));
        return FaceScene.Finite(delta)&&delta.LengthSquared()<=1_000_000;
    }

    public bool Contains(string path)=>groups.ContainsKey(Normalize(path));

    public int Apply(string path,Vector3[] neutral)
    {
        string host=Normalize(path);
        if(!groups.TryGetValue(host,out var sizes))return 0;
        if(!sizes.TryGetValue(neutral.Length,out var values)&&!sizes.TryGetValue(0,out values))
        {
            notes.Add("Sculpt vertex count rejected: "+host);
            return 0;
        }
        if(values.Keys.Any(index=>index>=neutral.Length))
        {
            notes.Add("Sculpt index outside verified host TRI: "+host);
            return 0;
        }
        applied.Add(host);
        int count=0;
        foreach(var (index,delta) in values)
        {
            if(delta.LengthSquared()<=1e-16f)continue;
            var vertex=neutral[index]+delta;
            if(!FaceScene.Finite(vertex))continue;
            neutral[index]=vertex;
            count++;
        }
        return count;
    }

    public void Report(int vertices)
    {
        if(records==0)return;
        foreach(string host in groups.Keys.Where(h=>!applied.Contains(h)&&groups[h].Values.Any(rows=>rows.Values.Any(v=>v.LengthSquared()>1e-16f))))notes.Add("Sculpt not applied: "+host);
        notes.Add($"Sculpt: records={records}; logical hosts={groups.Count}; applied vertices={vertices}; identical rows skipped={identical}; conflicts={conflicts}; invalid blocks/rows skipped={invalid}.");
        if(conflicts>0)notes.Add("Sculpt conflict policy: last valid row within a block; first valid block wins overlapping vertices across blocks; later non-overlapping vertices retained.");
    }
}

