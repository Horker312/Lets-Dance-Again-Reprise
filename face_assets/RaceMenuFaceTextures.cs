using System.Text.Json;

namespace FaceAssets;

// PresetInterface serializes GetTextureSetForPart() by BSTextureSet index.
// CommonLib BSTextureSet::Textures + RaceMenu's FaceGen tint override (slot 6).
internal static class RaceMenuFaceTextures
{
    public static Dictionary<int,string> Read(JsonElement preset,List<string> notes)
    {
        var result=new Dictionary<int,string>();
        if(!preset.TryGetProperty("faceTextures",out var rows)||rows.ValueKind==JsonValueKind.Null)return result;
        if(rows.ValueKind!=JsonValueKind.Array||rows.GetArrayLength()>64)
        {notes.Add("Invalid RaceMenu face texture array ignored.");return result;}
        foreach(var row in rows.EnumerateArray())
        {
            if(row.ValueKind!=JsonValueKind.Object||!row.TryGetProperty("index",out var index)||
               !index.TryGetInt32(out int slot)||!row.TryGetProperty("texture",out var value)||
               value.ValueKind!=JsonValueKind.String)
            {notes.Add("Invalid RaceMenu face texture entry ignored.");continue;}
            string path=value.GetString()!.Trim();
            if(path.Length==0)continue;
            if(slot is <0 or >7 || path.Length>1024)
            {notes.Add($"RaceMenu face texture slot {slot} is outside supported BSShaderTextureSet indices or invalid path.");continue;}
            result[slot]=path;
        }
        return result;
    }
}
