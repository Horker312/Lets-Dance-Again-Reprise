using System.IO;
using System.Numerics;

namespace FaceAssets;

public sealed partial class FaceAssetPanel
{
    const int TriSetFileLimit = 128;
    bool readingTriSet;

    public sealed record TriSetResult(int Connected, int Skipped, IReadOnlyList<string> Details);
    sealed record SetEntry(FacePart Part, string Path, TriFace Tri, string NifHash, string TriHash, int Layer);

    public async Task<TriSetResult> ConnectTriSetAsync(string folder, CancellationToken cancellation = default)
    {
        var scene = RequireTriTarget();
        if (readingTriSet) throw new InvalidOperationException(tr("TRI 세트를 이미 읽고 있습니다."));
        var targets = scene.Parts.ToArray();
        readingTriSet = true;
        try
        {
            folder = Path.GetFullPath(folder);
            var (entries, rejected, files) = await Task.Run(() => ReadTriSet(folder, targets, cancellation), cancellation);
            cancellation.ThrowIfCancellationRequested();
            if (!ReferenceEquals(Scene, scene) || !scene.Parts.SequenceEqual(targets))
                throw new InvalidOperationException(tr("얼굴 구성이 바뀌었습니다. TRI 세트를 다시 연결하세요."));

            if (entries.Count > 0)
            {
                // Only replace successfully resolved files; skipped files retain their existing manual attachments.
                var acceptedPaths=entries.Select(e=>e.Path).ToHashSet(StringComparer.OrdinalIgnoreCase);
                foreach (var part in targets)
                    foreach (var path in part.ManualTris.Select(t => t.Path).Where(acceptedPaths.Contains).ToArray())
                        scene.DetachManualTri(part,path);
                bindings.RemoveAll(b => b.Manual == true && acceptedPaths.Contains(b.Tri));
                foreach (var entry in entries)
                    AttachManual(scene,entry.Part,entry.Path,entry.Tri,entry.NifHash,entry.TriHash);
                if (scene.JslotPath == null) scene.SetCustomTriSet(true);
                NotifyMorphChange();
            }
            var details = entries.Select(e => Path.GetRelativePath(folder,e.Path) + " → " + e.Part.Name)
                .Concat(rejected).ToArray();
            return new(entries.Count,rejected.Count,details);
        }
        finally { readingTriSet = false; }
    }

    static (List<SetEntry> Entries, List<string> Rejected, HashSet<string> Files) ReadTriSet(
        string folder, FacePart[] targets, CancellationToken cancellation)
    {
        var entries = new List<SetEntry>();
        var rejected = new List<string>();
        var files = EnumerateTriSetFiles(folder);
        cancellation.ThrowIfCancellationRequested();
        var nifHashes = new Dictionary<string,string>(StringComparer.OrdinalIgnoreCase);
        foreach (string file in files.Order(StringComparer.OrdinalIgnoreCase))
        {
            cancellation.ThrowIfCancellationRequested();
            string path = Path.GetFullPath(file);
            string label = Path.GetRelativePath(folder,path);
            try
            {
                string digest = Hash(path);
                var tri = TriFace.Read(path);
                if (Hash(path) != digest) throw new IOException("TRI changed while reading.");
                if (tri.Morphs.Count == 0) throw new InvalidDataException("TRI에 연결할 모프가 없습니다.");
                var matches = IndexedTriMatches(targets,tri);
                var part = matches.Length == 1 ? matches[0] : UniqueReferenceMatch(matches,tri);
                if (part == null) throw new InvalidDataException(matches.Length > 1
                    ? "토폴로지가 같은 후보가 여러 개입니다." : "같은 정점 수와 토폴로지의 얼굴 부위가 없습니다.");
                if (!nifHashes.TryGetValue(part.Source,out string? nifHash))
                    nifHashes.Add(part.Source,nifHash = Hash(part.Source));
                entries.Add(new(part,path,tri,nifHash,digest,TriLayer(path)));
            }
            catch (Exception error) when (ImportFiles.Expected(error))
            {
                rejected.Add(label + " · " + error.Message);
            }
        }
        // Choosing a directory cannot disambiguate competing variants of the same layer.
        var competing = new HashSet<SetEntry>();
        foreach (var group in entries.GroupBy(e => (e.Part,e.Layer)))
        {
            var owners = new Dictionary<string,List<SetEntry>>(StringComparer.OrdinalIgnoreCase);
            foreach (var entry in group)
            foreach (string morph in entry.Tri.Morphs.Keys)
            {
                if (!owners.TryGetValue(morph,out var list)) owners.Add(morph,list = []);
                list.Add(entry);
            }
            foreach (var (morph,list) in owners)
                if (list.Skip(1).Any(e => !e.Tri.Morphs[morph].AsSpan().SequenceEqual(list[0].Tri.Morphs[morph])))
                    competing.UnionWith(list);
        }
        rejected.AddRange(competing.Select(e => Path.GetRelativePath(folder,e.Path) + " · 같은 부위의 같은 단계에서 모프가 충돌합니다."));
        return (entries.Where(e => !competing.Contains(e)).OrderBy(e => e.Layer).ToList(),rejected,
            files.ToHashSet(StringComparer.OrdinalIgnoreCase));
    }

    static string[] EnumerateTriSetFiles(string folder)
    {
        var options = new EnumerationOptions
        {
            RecurseSubdirectories = true, MaxRecursionDepth = 8, MatchCasing = MatchCasing.CaseInsensitive,
            AttributesToSkip = FileAttributes.ReparsePoint, IgnoreInaccessible = true
        };
        var files = Directory.EnumerateFiles(folder,"*.tri",options).Take(TriSetFileLimit+1)
            .Order(StringComparer.OrdinalIgnoreCase).ToArray();
        if (files.Length > TriSetFileLimit)
            throw new InvalidDataException("선택한 폴더에 TRI 파일이 너무 많습니다. 표정 세트 폴더를 선택하세요.");
        return files;
    }

    static FacePart[] IndexedTriMatches(FacePart[] targets, TriFace tri) =>
        targets.Where(part => part.Reference.Length == tri.Vertices.Length &&
            tri.Indices.Length > 0 && part.Indices.Length == tri.Indices.Length &&
            FaceScene.SameIndexedTopology(part.Indices,tri.Indices)).ToArray();

    static int TriLayer(string path)
    {
        string stem = Path.GetFileNameWithoutExtension(path);
        return stem.EndsWith("_SS",StringComparison.OrdinalIgnoreCase) ? 2 :
            stem.EndsWith("_Extra",StringComparison.OrdinalIgnoreCase) ? 1 : 0;
    }

    static FacePart? UniqueReferenceMatch(FacePart[] matches, TriFace tri)
    {
        var exact = matches.Where(part => !(part.IdentityReference ?? part.Reference).Where((vertex,index) =>
            Vector3.Distance(vertex,new((float)tri.Vertices[index].X,(float)tri.Vertices[index].Y,
                (float)tri.Vertices[index].Z)) > .005f).Any()).Take(2).ToArray();
        return exact.Length == 1 ? exact[0] : null;
    }
}
