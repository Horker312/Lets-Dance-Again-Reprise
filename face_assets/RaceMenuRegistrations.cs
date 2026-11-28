using System.IO;
using System.Globalization;

namespace FaceAssets;

// RaceMenu skee64 FaceMorphInterface::ReadRaces/ReadSliders/ReadMorphs.
// This index belongs to one import and its current Data view.
internal sealed class RaceMenuRegistrations
{
    const string Root = "meshes/actors/character/facegenmorphs/";
    readonly GameResources resources;
    readonly List<string> notes;
    readonly Dictionary<string, List<string>> extensions = new(StringComparer.OrdinalIgnoreCase);
    readonly Dictionary<string, string[]?> files = new(StringComparer.OrdinalIgnoreCase);
    long remaining = 32L * 1024 * 1024;

    public sealed record Slider(bool Preset, string Lower, string Upper, int Count)
    {
        public string? Target(double value)
        {
            if (!Preset) return value < 0 ? Lower : Upper;
            return value >= 0 && value == Math.Truncate(value) && value <= Count
                ? Lower + ((int)value).ToString(CultureInfo.InvariantCulture) : null;
        }
    }

    public RaceMenuRegistrations(GameResources resources, List<string> notes)
    {
        this.resources = resources;
        this.notes = notes;
    }

    public Dictionary<string, Slider> LoadForCandidates(IEnumerable<string> contributingPlugins,
        IEnumerable<string> savedPlugins,string gender,IReadOnlyDictionary<string,double> values,
        IReadOnlyList<string> raceEditorIds)
    {
        var names=values.Keys.ToHashSet(StringComparer.OrdinalIgnoreCase);
        var races=raceEditorIds.Distinct(StringComparer.OrdinalIgnoreCase).ToArray();
        if(races.Length<=1)return Load(contributingPlugins,savedPlugins,gender,names,races.FirstOrDefault(),values);
        var candidates=races.Select(race=>Load(contributingPlugins,savedPlugins,gender,names,race,values)).ToArray();
        var result=new Dictionary<string,Slider>(StringComparer.OrdinalIgnoreCase);
        foreach(var (name,value) in values)
        {
            if(!double.IsFinite(value)||value==0)continue;
            if(!candidates[0].TryGetValue(name,out var first))
            {if(candidates.Skip(1).Any(map=>map.ContainsKey(name)))notes.Add("Race-specific slider mapping missing for a remaining candidate: "+name);continue;}
            string? target=first.Target(value);
            if(candidates.All(map=>map.TryGetValue(name,out var other)&&other.Preset==first.Preset&&
                string.Equals(other.Target(value),target,StringComparison.OrdinalIgnoreCase)))result[name]=first;
            else notes.Add("Race-specific slider mapping differs between remaining candidates: "+name);
        }
        return result;
    }

    public Dictionary<string, Slider> Load(IEnumerable<string> contributingPlugins, IEnumerable<string> savedPlugins, string gender,
        IReadOnlySet<string> names,string? raceEditorId=null,IReadOnlyDictionary<string,double>? savedValues=null)
    {
        // SKEEFixedString compares slider identifiers without regard to case.
        var maps = new Dictionary<string, Slider>(StringComparer.OrdinalIgnoreCase);
        bool readSliders=gender != "unknown" && names.Count != 0;
        var ambiguous = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        var sliderFiles = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        var contributors = contributingPlugins.ToHashSet(StringComparer.OrdinalIgnoreCase);
        var plugins = (resources.PluginOrderVerified ? resources.ActivePlugins : contributors.Concat(savedPlugins))
            .Where(GameResources.ValidPlugin).Distinct(StringComparer.OrdinalIgnoreCase);
        if (!resources.PluginOrderVerified)
            notes.Add("Slider registration uses referenced and saved visible plugins; the active runtime order was not observed.");
        foreach (string plugin in plugins)
        {
            resources.Context.Cancellation.ThrowIfCancellationRequested();
            try
            {
                if (!contributors.Contains(plugin) && !File.Exists(resources.PathFor(plugin))) continue;
            }
            catch (Exception error) when (ImportFiles.Expected(error))
            {
                notes.Add(plugin + ": " + error.Message);
                continue;
            }
            string directory = Root + plugin + "/";
            string registration = directory + "races.ini";
            var raceRows = Read(registration, out bool exists);
            if (raceRows != null)
            {
                foreach (string row in raceRows)
                {
                    if (!Declaration(row, out var race, out var value) ||
                        raceEditorId!=null&&!race.Equals(raceEditorId,StringComparison.OrdinalIgnoreCase)) continue;
                    foreach (string entry in value.Split(',', StringSplitOptions.TrimEntries | StringSplitOptions.RemoveEmptyEntries))
                    {
                        try
                        {
                            // A leading colon uses the shared FaceGenMorphs directory.
                            string relative = entry[0] == ':' ? PathName(entry[1..], ".ini") : PathName(entry, ".ini");
                            sliderFiles.Add(entry[0] == ':' ? Root + relative : directory + relative);
                        }
                        catch (InvalidDataException error) { notes.Add(registration + ": " + error.Message); }
                    }
                }
            }
            else if (!exists && !resources.PluginOrderVerified && contributors.Contains(plugin))
            {
                // Keep existing direct / staged imports for HeadPart-owned slider sets
                // where the active registration cannot be observed.
                try { sliderFiles.UnionWith(resources.EnumerateResources(directory + "sliders", ".ini", false)); }
                catch (Exception error) when (ImportFiles.Expected(error)) { notes.Add(directory + ": " + error.Message); }
            }

            foreach (string row in Read(directory + "morphs.ini", out _) ?? [])
            {
                if (!Declaration(row, out var key, out var value) ||
                    !key.StartsWith("extension", StringComparison.OrdinalIgnoreCase)) continue;
                var paths = value.Split(',', StringSplitOptions.TrimEntries);
                if (paths.Length < 2) continue;
                try
                {
                    string basis = MeshName(paths[0]);
                    if (!extensions.TryGetValue(basis, out var targets)) extensions.Add(basis, targets = []);
                    foreach (string path in paths.Skip(1))
                    {
                        try
                        {
                            string clean = PathName(path, ".tri");
                            string logical = clean.StartsWith("meshes/", StringComparison.OrdinalIgnoreCase) ||
                                clean.StartsWith("actors/", StringComparison.OrdinalIgnoreCase)
                                ? "meshes/" + MeshName(clean) : Root + "morphs/" + clean;
                            if (!targets.Contains(logical, StringComparer.OrdinalIgnoreCase)) targets.Add(logical);
                        }
                        catch (InvalidDataException error) { notes.Add(directory + "morphs.ini: " + error.Message); }
                    }
                }
                catch (InvalidDataException error) { notes.Add(directory + "morphs.ini: " + error.Message); }
            }
        }

        if(!readSliders)return maps;
        foreach (string path in sliderFiles)
        {
            var rows = Read(path, out bool exists);
            if (!exists) notes.Add("Registered slider INI missing: " + path);
            if (rows == null) continue;
            var section = "male"; // RaceMenu's default until the first gender section.
            var inFile = new Dictionary<string, Slider>(StringComparer.OrdinalIgnoreCase);
            foreach (string row in rows)
            {
                var line = row.Trim();
                if (line.StartsWith('['))
                {
                    section = line.Trim('[', ']').Trim().ToLowerInvariant();
                    continue;
                }
                if (section != gender || !Declaration(line, out var name, out var value) || !names.Contains(name))
                    continue;
                var fields = value.Split(',', StringSplitOptions.TrimEntries);
                if (fields.Length >= 4 && fields[1].Equals("Slider", StringComparison.OrdinalIgnoreCase) &&
                    fields[2].Length > 0 && fields[3].Length > 0)
                    inFile[name] = new(false, fields[2], fields[3], 0);
                else if (fields.Length >= 4 && fields[1].Equals("Preset", StringComparison.OrdinalIgnoreCase) &&
                    fields[2].Length > 0 && int.TryParse(fields[3], CultureInfo.InvariantCulture, out int count) && count >= 0)
                    inFile[name] = new(true, fields[2], "", Math.Min(255, count));
                else notes.Add($"Invalid slider declaration: {name} / {path}");
            }
            // The last valid definition in a single file wins in skee64. Across
            // registered maps, the exact actor race/runtime order isn't proven by jslot.
            foreach (var (name, slider) in inFile)
            {
                if (ambiguous.Contains(name)) continue;
                if (maps.TryGetValue(name, out var old) && !Equivalent(old,slider) &&
                    !(savedValues!=null&&savedValues.TryGetValue(name,out double saved)&&SameTarget(old,slider,saved)))
                {
                    ambiguous.Add(name);
                    maps.Remove(name);
                    notes.Add($"Conflicting slider registrations; skipped: {name} / {path}");
                }
                else maps[name] = slider;
            }
        }
        return maps;
    }

    static bool SameTarget(Slider a,Slider b,double value)=>a.Preset==b.Preset&&
        string.Equals(a.Target(value),b.Target(value),StringComparison.OrdinalIgnoreCase);

    static bool Equivalent(Slider a,Slider b)=>a.Preset==b.Preset&&a.Count==b.Count&&
        a.Lower.Equals(b.Lower,StringComparison.OrdinalIgnoreCase)&&a.Upper.Equals(b.Upper,StringComparison.OrdinalIgnoreCase);

    public IEnumerable<(string Logical, string? File)> Extensions(string chargen)
    {
        string basis;
        try { basis = MeshName(chargen); }
        catch (InvalidDataException error) { notes.Add(error.Message); yield break; }
        if (!extensions.TryGetValue(basis, out var targets)) yield break;
        foreach (string target in targets)
        {
            string? path = null;
            try { path = resources.Find(target); }
            catch (Exception error) when (ImportFiles.Expected(error)) { notes.Add(target + ": " + error.Message); }
            if (path == null) notes.Add($"Declared extension TRI missing: {target} / {basis}");
            yield return (target, path);
        }
    }

    string[]? Read(string logical, out bool exists)
    {
        exists = true;
        if (files.TryGetValue(logical, out var cached))
        {
            exists = cached != null;
            return cached;
        }
        try
        {
            var path = resources.Find(logical);
            if (path == null) { exists = false; return files[logical] = null; }
            long length = new FileInfo(path).Length;
            if (length > remaining)
                throw new InvalidDataException("combined RaceMenu INI read budget exhausted.");
            remaining -= length;
            var lines = new List<string>();
            foreach (string line in File.ReadLines(path))
            {
                resources.Context.Cancellation.ThrowIfCancellationRequested();
                lines.Add(line);
            }
            return files[logical] = lines.ToArray();
        }
        catch (Exception error) when (ImportFiles.Expected(error))
        {
            notes.Add(logical + ": " + error.Message);
            return null;
        }
    }

    static bool Declaration(string row, out string key, out string value)
    {
        row = row.Trim();
        int split = row.IndexOf('=');
        if (split <= 0 || row[0] is '#' or ';')
        {
            key = value = "";
            return false;
        }
        key = row[..split].Trim();
        value = row[(split + 1)..].Trim();
        return key.Length > 0 && value.Length > 0;
    }

    static string MeshName(string value)
    {
        string path = PathName(value, ".tri");
        return path.StartsWith("meshes/", StringComparison.OrdinalIgnoreCase) ? path[7..] : path;
    }

    static string PathName(string name, string extension)
    {
        string path = name.Trim().Replace('\\', '/');
        if (path.Split('/').Any(p => p.Length == 0 || p is "." or ".." ||
            p.EndsWith(' ') || p.EndsWith('.') || p.IndexOfAny(Path.GetInvalidFileNameChars()) >= 0) ||
            !path.EndsWith(extension, StringComparison.OrdinalIgnoreCase))
            throw new InvalidDataException("Unsafe or unsupported declared path: " + name);
        return path;
    }
}
