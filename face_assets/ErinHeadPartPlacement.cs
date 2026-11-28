using System.Globalization;
using System.IO;
using System.Numerics;

namespace FaceAssets;

internal static class ErinHeadPartPlacement
{
    // RaceMenuErinHairPositioner.psc uses Skyrim Hair HeadPart slot 3.
    // The remaining Erin slots require proven mappings to their runtime nodes.
    const uint Hair = 3;

    internal static void Apply(string slot, FaceScene scene, GameResources resources,
        IReadOnlySet<string> hairIds, List<string> notes)
    {
        if (!scene.HasHeadBind || !scene.Parts.Any(p => p.HeadPartType==1 &&
            p.HeadPartId.StartsWith("ErinRace.esm|",StringComparison.OrdinalIgnoreCase))) return;
        try
        {
            if(resources.Find($"SKSE/Plugins/ErinRace/Preset/{Path.GetFileNameWithoutExtension(slot)}.ini") is not string path||
                new FileInfo(path).Length>256*1024)return;
            var values=File.ReadLines(path).Select(line=>line.Split('#',';')[0].Split('=',2,StringSplitOptions.TrimEntries))
                .Where(row=>row.Length==2).ToLookup(row=>row[0],row=>row[1],StringComparer.OrdinalIgnoreCase);
            if(values["ApplyHeadPartAdjust"].Any(value=>value.Equals("false",StringComparison.OrdinalIgnoreCase)))return;
            var adjustments=values["HeadPartAdjust"].Distinct(StringComparer.Ordinal).Take(2).ToArray();
            if(adjustments.Length!=1)return;
            var saved=adjustments[0].Split(',',StringSplitOptions.RemoveEmptyEntries|StringSplitOptions.TrimEntries)
                .Select(entry=>entry.Split(':',2,StringSplitOptions.TrimEntries))
                .Where(entry=>entry.Length==2&&uint.TryParse(entry[0],NumberStyles.None,CultureInfo.InvariantCulture,out _))
                .GroupBy(entry=>uint.Parse(entry[0],CultureInfo.InvariantCulture),entry=>entry[1]);
            foreach(var group in saved)
            {
                resources.Context.Cancellation.ThrowIfCancellationRequested();
                var entries=group.Distinct(StringComparer.Ordinal).Take(2).ToArray();
                if(entries.Length!=1||!Read(entries[0],out var translation,out var needsPivot))
                {
                    notes.Add($"Erin HeadPartAdjust rejected: slot {group.Key}.");
                    continue;
                }
                if(translation==Vector3.Zero&&!needsPivot)continue;
                if(group.Key!=Hair||needsPivot)
                {
                    notes.Add($"Erin HeadPartAdjust limited: slot {group.Key} requires runtime slot, pivot or mirror evaluation.");
                    continue;
                }
                var parts=scene.Parts.Where(p=>p.VisibleInPreview&&hairIds.Contains(p.HeadPartId)&&!p.ExportedGeometry&&p.HasOwnHeadBind)
                    .ToArray();
                if(parts.Length==0)
                {
                    notes.Add("Erin HeadPartAdjust hair translation needs a verified loose hair attachment.");
                    continue;
                }
                foreach(var part in parts)part.ErinPlacement=Matrix4x4.CreateTranslation(translation);
                notes.Add($"Erin HeadPartAdjust hair translation applied: {translation} ({parts.Length} shapes)");
            }
        }
        catch(Exception error)when(ImportFiles.Expected(error))
        {notes.Add("Erin HeadPartAdjust rejected: "+error.Message);}
    }

    static bool Read(string text,out Vector3 translation,out bool needsPivot)
    {
        translation=default;
        needsPivot=false;
        var fields=text.Split('|',StringSplitOptions.TrimEntries);
        if(fields.Length!=11||!int.TryParse(fields[9],NumberStyles.None,CultureInfo.InvariantCulture,out _)||
           !bool.TryParse(fields[10],out bool mirror))return false;
        Span<float> values=stackalloc float[9];
        for(int i=0;i<values.Length;i++)
            if(!float.TryParse(fields[i],NumberStyles.Float,CultureInfo.InvariantCulture,out values[i])||
               !float.IsFinite(values[i])||Math.Abs(values[i])>1000)return false;
        translation=new(values[0],values[1],values[2]);
        needsPivot=mirror||new Vector3(values[3],values[4],values[5])!=Vector3.Zero||
            new Vector3(values[6],values[7],values[8])!=Vector3.One;
        return true;
    }
}
