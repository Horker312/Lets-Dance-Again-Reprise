using System.Numerics;
using System.Text.Json;

namespace FaceAssets;

// NiOverride's saved keys and types are defined by skee64/OverrideVariant.h.
internal static class RaceMenuMaterialOverrides
{
    const int EmissiveColor=0, EmissiveMultiplier=1, Glossiness = 2, SpecularStrength = 3, TintColor = 7, Alpha = 8, Texture = 9;
    const int StringType = 2, IntType = 3, FloatType = 4;

    public static void Apply(JsonElement preset, FaceScene scene, GameResources resources, List<string> notes)
    {
        if (!preset.TryGetProperty("overrides", out var rows) || rows.ValueKind == JsonValueKind.Null) return;
        if (rows.ValueKind != JsonValueKind.Array || rows.GetArrayLength() > 2048)
        {
            notes.Add("Preset material override table rejected.");
            return;
        }

        foreach (var row in rows.EnumerateArray())
        {
            resources.Context.Cancellation.ThrowIfCancellationRequested();
            if (row.ValueKind != JsonValueKind.Object || !row.TryGetProperty("node", out var name) ||
                name.ValueKind != JsonValueKind.String || name.GetString() is not { Length: > 0 and <= 512 } node ||
                !row.TryGetProperty("values", out var values) || values.ValueKind != JsonValueKind.Array ||
                values.GetArrayLength() > 64) continue;
            // Runtime overlays are a separate surface and have their own importer.
            if (node.Contains(" [Ovl", StringComparison.Ordinal) ||
                node.Contains(" [SOvl", StringComparison.Ordinal)) continue;
            var matches = scene.Parts.Where(p => p.VisibleInPreview &&
                p.Name.Equals(node, StringComparison.Ordinal)).Take(2).ToArray();
            if(matches.Length==0)
            {
                // Only an unambiguous case-folded shape name; never guess a renamed NIF by type alone.
                matches=scene.Parts.Where(p=>p.VisibleInPreview&&p.Name.Equals(node,StringComparison.OrdinalIgnoreCase)).Take(2).ToArray();
                if(matches.Length==1)notes.Add("Preset override case-insensitive unique shape match: "+node+" -> "+matches[0].Name);
            }
            if (matches.Length != 1)
            {
                notes.Add("Preset material overrides skipped: missing or ambiguous mesh node / " + node);
                continue;
            }
            var part = matches[0];
            if(part.HeadPartOwnershipUnresolved)
            {
                notes.Add("Preset material overrides deferred: unresolved shared HeadPart ownership / "+node);
                continue;
            }
            bool emissiveMultiplierSaved=false;
            foreach (var entry in values.EnumerateArray())
            {
                if (entry.ValueKind != JsonValueKind.Object ||
                    !ReadInt(entry, "key", out int key) || !ReadInt(entry, "index", out int index) ||
                    !ReadInt(entry, "type", out int type) || !entry.TryGetProperty("data", out var data))
                {
                    notes.Add("Preset material override entry rejected: " + node);
                    continue;
                }
                if(key==Texture&&index==6&&part.Lighting.Type==4&&part.ExportedGeometry&&part.ExportedMaterial&&
                   part.AuxiliaryTextures.ElementAtOrDefault(6) is {Length:>0})
                {
                    notes.Add($"Preset FaceTint override deferred: {node} / verified Export tint retained pending precedence validation.");
                    continue;
                }
                try
                {
                    if (key==EmissiveMultiplier)emissiveMultiplierSaved=true;
                    if (ApplyValue(key, index, type, data, part, scene, resources))
                        notes.Add($"Preset material override applied: {node} / {key}:{index}");
                    else
                        notes.Add($"Preset material override unsupported or unavailable: {node} / {key}:{index}");
                }
                catch (Exception error) when (ImportFiles.Expected(error))
                {
                    notes.Add($"Preset material override rejected: {node} / {key}:{index} / {error.Message}");
                }
            }
            if(emissiveMultiplierSaved&&!part.Lighting.HasPresetEmissiveColor&&part.Lighting.PresetEmissiveMultiplier!=0)
                notes.Add("Preset material override incomplete: emissive multiplier without a saved color / "+node);
        }
    }

    static bool ApplyValue(int key, int index, int type, JsonElement data, FacePart part,
        FaceScene scene, GameResources resources)
    {
        if (key == Texture && type == StringType && data.ValueKind == JsonValueKind.String &&
            data.GetString() is { Length: > 0 and <= 1024 } reference &&
            (index is >=0 and <=7))
        {
            var logical = reference.Replace('\\', '/');
            if (logical.StartsWith("Data/", StringComparison.OrdinalIgnoreCase)) logical = logical[5..];
            var path = index == 6 && logical.StartsWith("SKSE/", StringComparison.OrdinalIgnoreCase)
                ? resources.Find(logical) : resources.Texture(logical);
            if (path == null) return false;
            if (index == 0)
            {
                scene.SetTexture(part, path);
                part.TextureReference = logical;
            }
            else if(index==4&&DdsTexture.IsCube(path))
                DdsTexture.ReadCube(path,int.MaxValue,long.MaxValue);
            else
                DdsTexture.Load(path, true);
            Array.Resize(ref part.TextureReferences, Math.Max(9, part.TextureReferences.Length));
            Array.Resize(ref part.AuxiliaryTextures, Math.Max(9, part.AuxiliaryTextures.Length));
            part.TextureReferences[index] = logical;
            if (index != 0) part.AuxiliaryTextures[index] = path;
            part.TextureOrigins[index]="RaceMenu node override: "+part.Name+" / "+logical;
            return true;
        }
        if (index != -1 || data.ValueKind != JsonValueKind.Number) return false;
        if(key==EmissiveColor&&type==IntType&&data.TryGetInt32(out int emission))
        {
            part.Lighting=part.Lighting with {HasPresetEmissiveColor=true,PresetEmissiveColor=new((emission>>16&255)/255f,(emission>>8&255)/255f,(emission&255)/255f)};
            return true;
        }
        if (key == TintColor && type == IntType && data.TryGetInt32(out int packed) &&
            part.Lighting.Type is 5 or 6)
        {
            part.PresetMaterialTint = new((packed >> 16 & 255) / 255f,
                (packed >> 8 & 255) / 255f, (packed & 255) / 255f);
            return true;
        }
        if (type != FloatType || !data.TryGetSingle(out float value) || !float.IsFinite(value) || value < 0)
            return false;
        switch (key)
        {
            case EmissiveMultiplier: part.Lighting=part.Lighting with {PresetEmissiveMultiplier=value}; return true;
            case Alpha: part.Opacity = Math.Min(1, value); return true;
            case SpecularStrength: part.Lighting = part.Lighting with { SpecularStrength = value }; return true;
            case Glossiness: part.Lighting = part.Lighting with { Glossiness = value }; return true;
            default: return false;
        }
    }

    static bool ReadInt(JsonElement row, string name, out int value)
    {
        value = 0;
        return row.TryGetProperty(name, out var field) && field.ValueKind == JsonValueKind.Number &&
            field.TryGetInt32(out value);
    }
}
