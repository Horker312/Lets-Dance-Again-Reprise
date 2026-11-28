using System.IO;
using System.Security.Cryptography;
using System.Text.Json;

namespace FaceAssets;

/// <summary>An optional handoff for a RaceMenu engine-exported NIF.</summary>
public static class GameFaceCapture
{
    public const string Extension = ".facecapture";
    const int MaxManifestBytes = 16 * 1024;

    public static void Seal(string nifPath, string manifestPath)
    {
        nifPath = Path.GetFullPath(nifPath);
        manifestPath = Path.GetFullPath(manifestPath);
        if (!Path.GetDirectoryName(nifPath)!.Equals(Path.GetDirectoryName(manifestPath), StringComparison.OrdinalIgnoreCase))
            throw new InvalidDataException("Keep the manifest next to the exported NIF.");
        using var snapshot = NifGuard.Open(nifPath, out _);
        // Verify that the selected export has at least one usable shape before publishing.
        var scene = FaceScene.Load(nifPath);
        string hash = Convert.ToHexString(SHA256.HashData(snapshot));
        if (!scene.SourceHashes.TryGetValue(nifPath, out var readHash) ||
            !hash.Equals(readHash, StringComparison.OrdinalIgnoreCase) ||
            !hash.Equals(ImportFiles.Digest(nifPath), StringComparison.OrdinalIgnoreCase))
            throw new IOException("Export changed during sealing.");
        var data = JsonSerializer.SerializeToUtf8Bytes(new Manifest(1, "RaceMenuExport", Path.GetFileName(nifPath), hash, "unverified"));
        string temporary = manifestPath + "." + Guid.NewGuid().ToString("N") + ".tmp";
        try
        {
            File.WriteAllBytes(temporary, data);
            File.Move(temporary, manifestPath, true);
        }
        finally { File.Delete(temporary); }
    }

    public static FaceScene Load(string path, string? dataRoot, CancellationToken cancellation = default)
    {
        cancellation.ThrowIfCancellationRequested();
        string nifPath = Path.GetFullPath(path);
        string? hash = null;
        if (Path.GetExtension(path).Equals(Extension, StringComparison.OrdinalIgnoreCase))
        {
            using var stream = File.OpenRead(path);
            if (stream.Length is <= 0 or > MaxManifestBytes)
                throw new InvalidDataException("Capture manifest size is invalid.");
            byte[] content = new byte[(int)stream.Length];
            stream.ReadExactly(content);
            if (stream.ReadByte() != -1)
                throw new IOException("Capture manifest changed while reading.");
            var manifest = JsonSerializer.Deserialize<Manifest>(content);
            if (manifest is not { Version: 1, Source: "RaceMenuExport", Neutral: "unverified", Sha256.Length: 64 } ||
                string.IsNullOrEmpty(manifest.Nif) || manifest.Nif != Path.GetFileName(manifest.Nif) ||
                manifest.Nif.IndexOfAny(Path.GetInvalidFileNameChars()) >= 0 ||
                !Path.GetExtension(manifest.Nif).Equals(".nif", StringComparison.OrdinalIgnoreCase) ||
                !manifest.Sha256.All(Uri.IsHexDigit))
                throw new InvalidDataException("Unsupported or incomplete capture manifest.");
            nifPath = Path.Combine(Path.GetDirectoryName(nifPath)!, manifest.Nif);
            hash = manifest.Sha256;
        }
        else if (!Path.GetExtension(path).Equals(".nif", StringComparison.OrdinalIgnoreCase))
            throw new InvalidDataException("Select a RaceMenu NIF or a capture manifest.");

        GameResources? resources = null;
        string? resourceWarning = null;
        if (dataRoot != null)
        {
            try
            {
                var configured = new GameResources(dataRoot, new ImportContext { Cancellation = cancellation });
                configured.Configure([]);
                resources = configured;
            }
            catch (Exception error) when (ImportFiles.Expected(error))
            {
                resourceWarning = "Game resource initialization failed; using the NIF and its local resources: " + error.Message;
            }
        }
        // Use the configured resolver for both loose and archived textures.
        var scene = FaceScene.Load(nifPath, resources: resources);
        scene.TextureRoot = resources?.Root;
        if (resourceWarning != null) scene.Warnings.Add(resourceWarning);
        cancellation.ThrowIfCancellationRequested();
        if (!scene.SourceHashes.TryGetValue(nifPath, out var actual) ||
            !actual.Equals(ImportFiles.Digest(nifPath), StringComparison.OrdinalIgnoreCase))
            throw new InvalidDataException("Capture NIF is incomplete or changed during loading.");
        if (hash != null && !hash.Equals(actual,StringComparison.OrdinalIgnoreCase))
            scene.Warnings.Add("Capture NIF differs from saved manifest; current file loaded.");
        scene.ExportedNifPath = nifPath;
        foreach (var part in scene.Parts) part.ExportedMaterial = true;

        scene.Warnings.Add("RaceMenu engine export. Neutral expression was not verified. No preset or Sculpt offsets were reapplied.");
        ConnectExpressionTris(scene, nifPath, cancellation);
        ExportMaterialResources.Connect(scene, nifPath, cancellation, connectExpression:true);
        if (scene.Parts.All(p => p.Tri == null))
            scene.Warnings.Add("No verified expression TRI. Select the matching jslot together with its NIF, or connect a TRI manually.");
        if (resources != null)
        {
            scene.Warnings.AddRange(resources.Notes);
            foreach (var origin in resources.Origins)
                scene.Warnings.Add($"Resource: {origin.Logical} -> {origin.Backing} ({origin.Reason})");
        }
        return scene;
    }

    static void ConnectExpressionTris(FaceScene scene, string nif, CancellationToken cancellation)
    {
        string directory = Path.GetDirectoryName(nif)!;
        string sourceStem = Path.GetFileNameWithoutExtension(nif);
        string? relativeDirectory = null;
        if (scene.Resources is { } resources)
        {
            string relative = Path.GetRelativePath(resources.Root, nif).Replace('\\', '/');
            if (relative.StartsWith("meshes/", StringComparison.OrdinalIgnoreCase))
                relativeDirectory = relative[..(relative.LastIndexOf('/') + 1)];
        }

        var paths = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        foreach (string stem in scene.Parts.Select(p => p.Name).Prepend(sourceStem).Distinct(StringComparer.OrdinalIgnoreCase))
        {
            cancellation.ThrowIfCancellationRequested();
            if (string.IsNullOrWhiteSpace(stem) || stem.IndexOfAny(Path.GetInvalidFileNameChars()) >= 0)
                continue;
            foreach (string suffix in new[] { ".tri", "_Extra.tri" })
            {
                string local = Path.Combine(directory, stem + suffix);
                if (relativeDirectory != null)
                    try
                    {
                        if (scene.Resources!.Mesh(relativeDirectory + stem + suffix) is { } installed)
                            paths.Add(installed);
                    }
                    catch (Exception error) when (ImportFiles.Expected(error))
                    {
                        scene.Warnings.Add($"TRI lookup rejected for {stem}: {error.Message}");
                    }
                else if (File.Exists(local))
                {
                    paths.Add(local);
                }
            }
        }

        var matches = new Dictionary<FacePart,List<(string Path,TriFace Tri)>>();
        long retainedCells = 0;
        foreach (string candidate in paths)
        {
            cancellation.ThrowIfCancellationRequested();
            try
            {
                var tri = TriFace.Read(candidate);
                if (tri.Morphs.Count == 0) continue;
                var parts = scene.Parts.Where(p => p.Tri == null &&
                    scene.Compatibility(p,tri).StartsWith("EXACT", StringComparison.Ordinal)).ToArray();
                if (parts.Length != 1)
                {
                    scene.Warnings.Add("TRI skipped, no unique indexed/reference match: " + candidate);
                    continue;
                }
                long cells = (long)tri.Vertices.Length * tri.Morphs.Count;
                if (retainedCells + cells > 4_000_000)
                {
                    scene.Warnings.Add("Additional TRI exceeds the combined morph budget: " + candidate);
                    continue;
                }
                retainedCells += cells;
                if (!matches.TryGetValue(parts[0], out var list)) matches.Add(parts[0], list = []);
                list.Add((candidate, tri));
            }
            catch (Exception error) when (ImportFiles.Expected(error))
            {
                scene.Warnings.Add($"TRI rejected: {candidate}: {error.Message}");
            }
        }

        foreach (var (part, candidates) in matches)
        {
            // Keep a valid base binding when a later extension is conflicting.
            foreach (var (path, tri) in candidates.OrderBy(c => Path.GetFileNameWithoutExtension(c.Path).EndsWith("_Extra", StringComparison.OrdinalIgnoreCase)))
            {
                try
                {
                    scene.AttachTriPreservingExisting(part,tri);
                    part.AutoTriPaths.Add(path);
                    scene.Warnings.Add("Expression TRI connected: " + path);
                }
                catch (Exception error) when (ImportFiles.Expected(error))
                {
                    scene.Warnings.Add($"TRI rejected: {path}: {error.Message}");
                }
            }
        }

    }

    sealed record Manifest(int Version, string Source, string Nif, string Sha256, string Neutral);
}
