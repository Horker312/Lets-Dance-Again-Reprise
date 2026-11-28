using System.IO;
using System.Text.Json;
using System.Windows;
using Microsoft.Win32;

namespace FaceAssets;

public sealed partial class FaceAssetPanel
{
    static Dictionary<string,string>? SavedAssetHashes(FaceScene scene,Func<string,string> relative)
    {
        var hashes = new Dictionary<string,string>(StringComparer.OrdinalIgnoreCase);
        foreach (var part in scene.Parts)
        {
            if (!scene.AutomaticSources.Contains(part.Source) && scene.SourceHashes.TryGetValue(part.Source,out string? digest))
                hashes.TryAdd(relative(part.Source),digest);
            if (part.ManualTexturePath is string dds && System.IO.File.Exists(dds) &&
                GameResources.CachedLogicalPath(dds) == null)
                { string textureDigest=OptionalHash(dds); if(textureDigest.Length>0)hashes.TryAdd(relative(dds),textureDigest); }
        }
        return hashes.Count == 0 ? null : hashes;
    }

    void OpenProfilePicker()
    {
        string? path = File("Face preview|*.facepreview.json;*.json",RecentDialogPaths.Groups.FaceProfile);
        if (path == null) return;
        ImportDroppedProfile(path);
    }

    public void ImportDroppedProfile(string path)
    {
        if(importingSelection)return;
        if (themeDialog == null) { LoadProfile(path); return; }
        RunImportPicker(()=>OpenProfileAsync(path));
    }

    async Task OpenProfileAsync(string path)
    {
        var window = Window.GetWindow(this);
        var prior = Scene;
        bool enabled = Enabled;
        var (settings,paths,missing) = await Task.Run(() =>
        {
            var data = ReadProfile(path);
            var locations = new ProfilePaths(path,data);
            return (data,locations,locations.HasMissingAssets());
        });
        if (!IsCurrent(window,prior)) return;
        if (missing)
        {
            var dialog = new OpenFolderDialog
            {
                Title = tr("옮긴 얼굴 리소스가 있는 폴더를 선택하세요 · 취소하면 찾은 파일만 사용합니다")
            };
            if (RecentDialogPaths.Folder(dialog,window,"facial-profile-assets",Path.GetDirectoryName(path)))
                paths = new ProfilePaths(path,settings,dialog.FolderName);
        }
        if (!IsCurrent(window,prior)) return;
        var snapshot = await Task.Run(()=>BuildProfile(settings,paths,enabled));
        if (IsCurrent(window,prior)) RestoreState(snapshot);
    }

    public void LoadProfile(string path,string? relocatedFolder=null)
    {
        var settings = ReadProfile(path);
        RestoreState(BuildProfile(settings,new ProfilePaths(path,settings,relocatedFolder),Enabled));
    }

    static Settings ReadProfile(string path)
    {
        if (new FileInfo(path).Length > 256*1024) throw new InvalidDataException("Face profile exceeds 256 KiB.");
        var s = JsonSerializer.Deserialize<Settings>(System.IO.File.ReadAllText(path))
            ?? throw new InvalidDataException("Invalid face profile.");
        if (s.SchemaVersion != 1 || s.Nifs == null || s.Bindings == null || s.Textures == null ||
            s.Nifs.Count > 32 || s.Bindings.Count > 128 || s.Textures.Count > 32 ||
            s.Bindings.Any(b=>b==null) || s.Textures.Any(t=>t==null))
            throw new InvalidDataException("Unsupported face profile.");
        return s;
    }

    Snapshot BuildProfile(Settings s,ProfilePaths paths,bool enabled)
    {
        FaceScene? next = null;
        var warnings = new List<string>();
        string? textureRoot = paths.LocateDirectory(s.TextureRoot);
        if (s.TextureRoot != null && textureRoot == null) warnings.Add("Saved texture folder was not found: "+s.TextureRoot);
        if (s.RaceMenuPreset is string savedSlot)
        {
            try
            {
            string slot = paths.RequiredFile(savedSlot);
            string root = paths.LocateDirectory(s.RaceMenuRoot,gameData:true)
                ?? throw new InvalidDataException("RaceMenu resource root missing");
            bool confirmed = s.RaceMenuReferenceConfirmed;
            if (!SameHash(s.RaceMenuPresetHash,Hash(slot))) warnings.Add("Saved preset changed; using current file.");
            string? export = s.ExportedFaceNif == null ? null : paths.LocateFile(s.ExportedFaceNif);
            if (export != null && !SameHash(s.ExportedFaceHash,Hash(export))) warnings.Add("Saved Export Head changed; using current file and remembered selection.");
            if (s.ExportedFaceNif != null && export == null) warnings.Add("Saved Export Head NIF was not found: "+s.ExportedFaceNif);
            RaceMenuImport.Result imported;
            try { imported = RaceMenuImport.Load(slot,root,confirmed,export,new ImportContext { SelectedRaceId=s.RaceMenuSelectedRace, AcceptDeclaredTopology=s.RaceMenuDeclaredTopology }); }
            catch (Exception error) when (export != null && ImportFiles.Expected(error))
            {
                warnings.Add("Saved Export could not be merged; loading preset without it: "+error.Message);
                imported = RaceMenuImport.Load(slot,root,confirmed,null,new ImportContext { SelectedRaceId=s.RaceMenuSelectedRace, AcceptDeclaredTopology=s.RaceMenuDeclaredTopology });
            }
            next = imported.Scene;
            warnings.AddRange(imported.Messages);
            }
            catch (Exception error) when (ImportFiles.Expected(error))
            { warnings.Add("Preset could not be restored; trying saved NIFs: "+error.Message); }
        }

        foreach (string nif in s.Nifs)
        {
            try
            {
                string full = paths.RequiredFile(nif);
                if (next?.Parts.Any(p=>p.Source.Equals(full,StringComparison.OrdinalIgnoreCase)) == true) continue;
                if (next != null) { next.AddNif(full); continue; }
                var savedExport = s.ExportedFaceNif == null ? null : paths.LocateFile(s.ExportedFaceNif);
                next = full.Equals(savedExport,StringComparison.OrdinalIgnoreCase)
                    ? GameFaceCapture.Load(full,textureRoot) : FaceScene.Load(full,textureRoot);
            }
            catch (Exception error) when (ImportFiles.Expected(error)) { warnings.Add(nif+": "+error.Message); }
        }
        if (next == null || next.Parts.Count == 0)
            throw new InvalidDataException(tr("설정의 얼굴 NIF를 찾거나 읽을 수 없습니다. 편집 데이터는 유지됩니다."));

        var scene = next;
        string Asset(string saved,string? logical) =>
            (logical == null ? null : scene.Resources?.Find(logical)) ?? paths.RequiredFile(saved);
        var accepted = new List<Binding>();
        var deferred = new List<Binding>();
        var deferredTextures = new List<Texture>();
        foreach (var binding in s.Bindings)
        {
            try
            {
                string nif = Asset(binding.Nif,binding.LogicalNif);
                string tri = Asset(binding.Tri,binding.LogicalTri);
                var part = scene.Parts.Single(p=>p.Source.Equals(nif,StringComparison.OrdinalIgnoreCase)&&p.Name==binding.Part);
                bool confirmed = binding.Confirmed;
                if (!SameHash(binding.NifHash,Hash(nif)) || !SameHash(binding.TriHash,Hash(tri))) warnings.Add("TRI or NIF changed; checking current correspondence: "+binding.Part);
                RestoreTri(scene,part,binding,tri,confirmed);
                accepted.Add(binding with { Nif=nif,Tri=tri,Confirmed=confirmed,NifHash=Hash(nif),TriHash=Hash(tri) });
            }
            catch (Exception error) when (ImportFiles.Expected(error)||error is InvalidOperationException) { deferred.Add(binding with { Nif=paths.AbsoluteSaved(binding.Nif),Tri=paths.AbsoluteSaved(binding.Tri) }); warnings.Add("TRI: "+error.Message); }
        }
        foreach (var texture in s.Textures)
        {
            try
            {
                string nif = Asset(texture.Nif,texture.LogicalNif);
                var part = scene.Parts.Single(p=>p.Source.Equals(nif,StringComparison.OrdinalIgnoreCase)&&p.Name==texture.Part);
                scene.SetTexture(part,Asset(texture.Dds,texture.LogicalDds),true);
            }
            catch (Exception error) when (ImportFiles.Expected(error)||error is InvalidOperationException) { deferredTextures.Add(texture with { Nif=paths.AbsoluteSaved(texture.Nif),Dds=paths.AbsoluteSaved(texture.Dds) }); warnings.Add("DDS: "+error.Message); }
        }
        if (textureRoot != null) scene.SetTextureRoot(textureRoot);
        scene.ShowHair = s.ShowHair;
        if(s.HeadPartOffsets is {Count:>0} adjustments)
        {
            foreach(var group in adjustments.Where(x=>x!=null).GroupBy(x=>x.Target,StringComparer.Ordinal))
            {
                if(group.Count()!=1){warnings.Add("Duplicate saved HeadPart adjustment rejected: "+group.Key);continue;}
                HairPositionerPreset.Restore(scene,group.First(),s.RaceMenuPresetHash);
            }
        }
        scene.SetCustomTriSet(s.CustomTriSet && accepted.Any(b=>b.Manual==true));
        scene.Warnings.AddRange(warnings);
        return new(scene,accepted.ToArray(),scene.TextureRoot,enabled,deferred.ToArray(),deferredTextures.ToArray());
    }

    static bool SameHash(string? left,string? right) =>
        left != null && right != null && left.Equals(right,StringComparison.OrdinalIgnoreCase);

    sealed class ProfilePaths
    {
        const int ScanLimit = 4096;
        readonly string profileFolder;
        readonly string? chosenFolder;
        readonly Settings settings;
        readonly Dictionary<string,string> expected = new(StringComparer.OrdinalIgnoreCase);
        readonly Dictionary<string,string?> resolved = new(StringComparer.OrdinalIgnoreCase);
        readonly Dictionary<string,string?> computed = new(StringComparer.OrdinalIgnoreCase);
        readonly Dictionary<string,ILookup<string,string>> indexes = new(StringComparer.OrdinalIgnoreCase);

        public ProfilePaths(string profile,Settings settings,string? chosenFolder=null)
        {
            profileFolder = Path.GetDirectoryName(Path.GetFullPath(profile))!;
            this.chosenFolder = chosenFolder == null ? null : Path.GetFullPath(chosenFolder);
            this.settings = settings;
            foreach (var pair in settings.AssetHashes ?? []) Remember(pair.Key,pair.Value);
            foreach (var pair in settings.RaceMenuNifHashes ?? []) Remember(pair.Key,pair.Value);
            foreach (var binding in settings.Bindings)
            {
                Remember(binding.Nif,binding.NifHash);
                Remember(binding.Tri,binding.TriHash);
            }
            Remember(settings.RaceMenuPreset,settings.RaceMenuPresetHash);
            Remember(settings.ExportedFaceNif,settings.ExportedFaceHash);
        }

        void Remember(string? name,string? hash)
        {
            if (!string.IsNullOrWhiteSpace(name) && !string.IsNullOrWhiteSpace(hash))
                expected.TryAdd(Absolute(name),hash);
        }

        public string AbsoluteSaved(string name)=>Absolute(name);
        string Absolute(string name)
        {
            if (string.IsNullOrWhiteSpace(name) || name.Length > 4096) throw new InvalidDataException("Invalid asset path.");
            return Path.GetFullPath(name,profileFolder);
        }

        public bool HasMissingAssets() =>
            settings.Nifs.Any(n=>LocateFile(n)==null) ||
            settings.RaceMenuPreset is string slot && LocateFile(slot)==null ||
            settings.ExportedFaceNif is string export && LocateFile(export)==null ||
            settings.RaceMenuRoot is string game && LocateDirectory(game,gameData:true)==null ||
            settings.TextureRoot is string texture && LocateDirectory(texture)==null ||
            settings.Bindings.Any(b=>(b.LogicalNif==null && LocateFile(b.Nif)==null) ||
                (b.LogicalTri==null && LocateFile(b.Tri)==null)) ||
            settings.Textures.Any(t=>(t.LogicalNif==null && LocateFile(t.Nif)==null) ||
                (t.LogicalDds==null && LocateFile(t.Dds)==null));

        public string RequiredFile(string name) => LocateFile(name) ?? throw new FileNotFoundException("Face asset not found: "+name);

        public string? LocateFile(string name)
        {
            string original = Absolute(name);
            if (System.IO.File.Exists(original)) return original;
            if (resolved.TryGetValue(original,out string? prior)) return prior;
            expected.TryGetValue(original,out string? digest);
            string leaf = Path.GetFileName(original);
            if (digest != null)
            {
                foreach (string folder in new[]{profileFolder,chosenFolder}.OfType<string>().Distinct(StringComparer.OrdinalIgnoreCase))
                {
                    var match = Candidates(folder,original,leaf).FirstOrDefault(file=>SameHash(digest,GetHash(file)));
                    if (match != null) return resolved[original]=match;
                }
            }
            if (chosenFolder != null)
            {
                // Explicitly chosen relocation folder may contain a modified asset; never guess among duplicates.
                var matches = Candidates(chosenFolder,original,leaf).Take(2).ToArray();
                if (matches.Length == 1) return resolved[original]=matches[0];
            }
            return resolved[original]=null;
        }

        public string? LocateDirectory(string? name,bool gameData=false)
        {
            if (name == null) return null;
            string original = Absolute(name);
            if (Directory.Exists(original)) return original;
            string last = Path.GetFileName(Path.TrimEndingDirectorySeparator(original));
            string near = Path.Combine(profileFolder,last);
            if (Directory.Exists(near)) return near;
            if (chosenFolder == null || !Directory.Exists(chosenFolder)) return null;
            string nested = Path.Combine(chosenFolder,last);
            if (Directory.Exists(nested)) return nested;
            if (!gameData) return chosenFolder;
            string data = Path.Combine(chosenFolder,"Data");
            return Directory.Exists(data) ? data : chosenFolder;
        }

        IEnumerable<string> Candidates(string folder,string original,string leaf)
        {
            // Preserve matching relative tails even in projects deeper than the bounded name index.
            var tries = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            var segments = original[Path.GetPathRoot(original)!.Length..].Split(Path.DirectorySeparatorChar);
            for (int start=Math.Max(0,segments.Length-8);start<segments.Length;start++)
            {
                string candidate = Path.Combine(folder,Path.Combine(segments[start..]));
                if (System.IO.File.Exists(candidate) && tries.Add(candidate)) yield return candidate;
            }
            foreach (string file in Index(folder)[leaf])
                if (tries.Add(file)) yield return file;
        }

        ILookup<string,string> Index(string folder)
        {
            if (indexes.TryGetValue(folder,out var index)) return index;
            string[] files = [];
            if (Directory.Exists(folder))
            {
                try
                {
                    var options = new EnumerationOptions { RecurseSubdirectories=true,MaxRecursionDepth=4,
                        IgnoreInaccessible=true,AttributesToSkip=FileAttributes.ReparsePoint };
                    files = Directory.EnumerateFiles(folder,"*",options).Take(ScanLimit+1).ToArray();
                    if (files.Length > ScanLimit) files = []; // A truncated index cannot establish uniqueness.
                }
                catch (Exception error) when (ImportFiles.Expected(error)) { }
            }
            return indexes[folder]=files.Order(StringComparer.OrdinalIgnoreCase)
                .ToLookup(file=>Path.GetFileName(file),StringComparer.OrdinalIgnoreCase);
        }

        string? GetHash(string path)
        {
            if (computed.TryGetValue(path,out string? hash)) return hash;
            try { hash=Hash(path); }
            catch (Exception error) when (ImportFiles.Expected(error)) { hash=null; }
            return computed[path]=hash;
        }
    }
}
