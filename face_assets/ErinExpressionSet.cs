using System.IO;

namespace FaceAssets;

internal static class ErinExpressionSet
{
    // The installed Erin CustomTris configuration documents both set identity
    // and the suffix appended to the declared expression TRI filename.
    const string Root = "SKSE/Plugins/ErinRace/";

    // Use the exact configured suffix, not a heuristic that strips a prefix
    // or invents an alternative TRI. Missing variants fall back to the declared base.
    internal static string? VariantPath(string expression,string? suffix)=>
        string.IsNullOrEmpty(expression)||string.IsNullOrEmpty(suffix)?null:Path.ChangeExtension(expression,null)+suffix+".tri";

    public static string? ReadSuffix(string slot, GameResources resources, List<string> notes)
    {
        try
        {
            var stem = Path.GetFileNameWithoutExtension(slot);
            string? preset = resources.Find(Root + $"Preset/{stem}.ini");
            if (preset==null) return null;
            string? selected = ReadValue(preset, "TriMorphType");
            if (string.IsNullOrEmpty(selected)) return null;
            if (selected.Length > 128 || selected.IndexOfAny(Path.GetInvalidFileNameChars()) >= 0)
                throw new InvalidDataException("Invalid TRI set identifier.");

            string? config = resources.Find(Root + $"CustomTris/{selected}.ini");
            if (config==null && !selected.Equals("Default",StringComparison.OrdinalIgnoreCase))
            {
                var matches=resources.EnumerateResources(Root+"CustomTris",".ini",false)
                    .Select(resources.Find).OfType<string>()
                    .Where(file=>selected.Equals(ReadValue(file,"TriSetKeyword"),StringComparison.OrdinalIgnoreCase))
                    .Take(2).ToArray();
                if(matches.Length==1)config=matches[0];
                else notes.Add(matches.Length==0?"Erin expression set unavailable: "+selected:
                    "Erin expression set keyword is ambiguous: "+selected);
            }
            if (config==null) return null;

            string? suffix = ReadValue(config, "TriSetSuffix");
            if (suffix?.Equals("empty",StringComparison.OrdinalIgnoreCase)==true) return null;
            if (string.IsNullOrEmpty(suffix) || suffix.Length > 80 ||
                suffix.Any(ch => !char.IsLetterOrDigit(ch) && ch is not ('_' or '-' or ' ')) ||
                suffix.EndsWith(' '))
                throw new InvalidDataException("Invalid TRI set suffix.");
            notes.Add("Erin expression set selected: " + selected + " / " + suffix);
            return suffix;
        }
        catch (Exception error) when (ImportFiles.Expected(error))
        {
            notes.Add("Erin expression set rejected: " + error.Message);
            return null;
        }
    }

    static string? ReadValue(string file, string key)
    {
        if (new FileInfo(file).Length>256*1024)
            throw new InvalidDataException("Erin configuration exceeds read budget.");
        var values=File.ReadLines(file).Select(line=>line.Split('#',';')[0].Split('=',2,StringSplitOptions.TrimEntries))
            .Where(parts=>parts.Length==2&&parts[0].Equals(key,StringComparison.OrdinalIgnoreCase))
            .Select(parts=>parts[1]).Distinct(StringComparer.OrdinalIgnoreCase).Take(2).ToArray();
        if(values.Length>1)throw new InvalidDataException("Conflicting "+key+" declarations.");
        return values.SingleOrDefault();
    }
}
