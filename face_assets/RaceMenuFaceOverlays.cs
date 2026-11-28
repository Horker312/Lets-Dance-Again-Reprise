using System.Globalization;
using System.Text.Json;
using System.Windows.Media;
using System.Windows.Media.Imaging;

namespace FaceAssets;

internal static class RaceMenuFaceOverlays
{
    // RaceMenu OverlayInterface relinks Face [OvlN] to the evaluated head
    // geometry. Use that surface's UV for diffuse/alpha decals in the preview.
    // Keys and types are defined in skee64/OverrideVariant.h.
    const string Prefix = "Face [Ovl";
    const string SpellPrefix = "Face [SOvl";
    const int ShaderAlpha = 8, ShaderTexture = 9, StringType = 2, FloatType = 4;

    public static void Apply(JsonElement preset, FaceScene scene, GameResources resources, List<string> notes)
    {
        if (!preset.TryGetProperty("overrides", out var rows) || rows.ValueKind == JsonValueKind.Null) return;
        if (rows.ValueKind != JsonValueKind.Array || rows.GetArrayLength() > 2048)
        {
            notes.Add("Preset face overlay table rejected.");
            return;
        }
        var layers = new SortedDictionary<(bool Spell, int Slot), (string Node, string Texture, float Opacity)>();
        foreach (var row in rows.EnumerateArray())
        {
            if (row.ValueKind != JsonValueKind.Object || !row.TryGetProperty("node", out var name) ||
                name.ValueKind != JsonValueKind.String || name.GetString() is not { } node ||
                !TrySlot(node, out bool spell, out int slot) || !row.TryGetProperty("values", out var values) ||
                values.ValueKind != JsonValueKind.Array || values.GetArrayLength() > 64) continue;
            string? texture = null;
            float opacity = 1;
            foreach (var value in values.EnumerateArray())
            {
                if (value.ValueKind != JsonValueKind.Object || !Number(value, "key", out int key) ||
                    !Number(value, "index", out int index) || !Number(value, "type", out int type) ||
                    !value.TryGetProperty("data", out var data)) continue;
                if (key == ShaderTexture && index == 0 && type == StringType && data.ValueKind == JsonValueKind.String)
                    texture = data.GetString();
                else if (key == ShaderAlpha && index == -1 && type == FloatType &&
                    data.ValueKind == JsonValueKind.Number && data.TryGetSingle(out float alpha) && float.IsFinite(alpha))
                    opacity = Math.Clamp(alpha, 0, 1);
            }
            if(opacity>0 && texture is {Length:>0})
            {
                // This remains a decal compositor, not a separate lighting-shader surface.
                foreach(var value in values.EnumerateArray())
                {
                    if(value.ValueKind!=JsonValueKind.Object||!Number(value,"key",out int key)||!Number(value,"index",out int index)||!value.TryGetProperty("data",out var data))continue;
                    if(key==ShaderAlpha||key==ShaderTexture&&index==0)continue;
                    bool neutral=key==1&&data.ValueKind==JsonValueKind.Number&&data.TryGetDouble(out double multiplier)&&multiplier==0;
                    if(key==ShaderTexture&&data.ValueKind==JsonValueKind.String&&string.IsNullOrEmpty(data.GetString()))neutral=true;
                    notes.Add($"{(neutral?"Face overlay informational (inactive/default-like property)":"Preset face overlay material not evaluated")}: {node} / {key}:{index} / {data.GetRawText()}");
                }
            }
            if (opacity > 0 && texture is { Length: > 0 and <= 1024 })
                layers[(spell, slot)] = (node, texture, opacity);
        }
        if (layers.Count == 0) return;

        var heads = scene.Parts.Where(part => part.VisibleInPreview && part.HeadPartType == 1 &&
            part.Lighting.Type == 4 && part.UV.Length == part.Reference.Length).Take(2).ToArray();
        if (heads.Length != 1)
        {
            notes.Add("Preset face overlay skipped: unique FaceGen surface unavailable.");
            return;
        }

        var masks = new List<(BitmapSource Image, float Opacity)>();
        foreach (var (node, texture, opacity) in layers.Values)
        {
            resources.Context.Cancellation.ThrowIfCancellationRequested();
            try
            {
                if (resources.Texture(texture) is not string path)
                {
                    resources.Missing(texture.StartsWith("textures", StringComparison.OrdinalIgnoreCase) ? texture : "textures/"+texture);
                    notes.Add($"Preset face overlay unavailable: {node} / {texture}");
                    continue;
                }
                var image = DdsTexture.Load(path, true);
                masks.Add((image, opacity));
                notes.Add($"Preset face overlay diffuse/alpha applied: {node} / {texture}");
            }
            catch (Exception error) when (ImportFiles.Expected(error))
            {
                notes.Add($"Preset face overlay rejected: {node} / {error.Message}");
            }
        }
        if (masks.Count == 0) return;
        heads[0].PresetOverlay = Compose(masks, resources.Context.Cancellation);
    }

    static bool Number(JsonElement row, string name, out int number)
    {
        number = 0;
        return row.TryGetProperty(name, out var value) && value.ValueKind == JsonValueKind.Number && value.TryGetInt32(out number);
    }

    static bool TrySlot(string node, out bool spell, out int slot)
    {
        spell = node.StartsWith(SpellPrefix, StringComparison.Ordinal);
        string prefix = spell ? SpellPrefix : Prefix;
        slot = 0;
        return node.StartsWith(prefix, StringComparison.Ordinal) && node.EndsWith(']') &&
            int.TryParse(node.AsSpan(prefix.Length, node.Length - prefix.Length - 1),
                NumberStyles.None, CultureInfo.InvariantCulture, out slot) && slot < 32;
    }

    static BitmapSource Compose(List<(BitmapSource Image, float Opacity)> layers, CancellationToken cancellation)
    {
        // Largest original surface determines resolution and aspect. All
        // overlays share normalized face UVs.
        var canvas = layers.MaxBy(layer => (long)layer.Image.PixelWidth * layer.Image.PixelHeight).Image;
        int width = canvas.PixelWidth, height = canvas.PixelHeight;
        var output = new byte[checked(width * height * 4)];
        foreach (var (image, opacity) in layers)
        {
            int sw = image.PixelWidth, sh = image.PixelHeight;
            var input = new byte[checked(sw * sh * 4)];
            image.CopyPixels(input, sw * 4, 0);
            for (int y = 0; y < height; y++)
            {
                cancellation.ThrowIfCancellationRequested();
                for (int x = 0; x < width; x++)
                {
                    int source = checked((int)(((long)y * sh / height * sw + (long)x * sw / width) * 4));
                    int target = (y * width + x) * 4;
                    float topAlpha = input[source + 3] / 255f * opacity;
                    if (topAlpha <= 0) continue;
                    float prior = output[target + 3] / 255f * (1 - topAlpha);
                    float total = topAlpha + prior;
                    for (int channel = 0; channel < 3; channel++)
                        output[target + channel] = (byte)Math.Clamp(MathF.Round(
                            (input[source + channel] * topAlpha + output[target + channel] * prior) / total), 0, 255);
                    output[target + 3] = (byte)Math.Clamp(MathF.Round(total * 255), 0, 255);
                }
            }
        }
        var bitmap = BitmapSource.Create(width, height, 96, 96, PixelFormats.Bgra32, null, output, width * 4);
        bitmap.Freeze();
        return bitmap;
    }
}
