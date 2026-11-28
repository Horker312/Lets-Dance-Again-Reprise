using System.IO;
using System.Numerics;
using System.Text.Json;

namespace FaceAssets;

public static class ExportMaterialResources
{
    public static void Connect(FaceScene scene, string nif, CancellationToken cancellation, bool connectExpression = false)
    {
        string dir = Path.GetDirectoryName(nif)!;
        string name = Path.GetFileNameWithoutExtension(nif) + ".jslot";
        var candidates = new[] { Path.Combine(dir, "Presets", name), Path.Combine(dir, name) }
            .Where(File.Exists).Distinct(StringComparer.OrdinalIgnoreCase).ToList();
        if (candidates.Count != 1)
        {
            if (scene.Parts.Any(p => p.Lighting.Type == 4 && p.Diffuse == null))
                scene.Warnings.Add("Missing or ambiguous paired RaceMenu preset for FaceGen material. Choose the corresponding preset and NIF together, or connect a DDS manually.");
            return;
        }
        try
        {
            cancellation.ThrowIfCancellationRequested();
            string slot = candidates[0];
            if (new FileInfo(slot).Length > 16*1024*1024) throw new InvalidDataException("RaceMenu preset is too large.");
            using var preset = JsonDocument.Parse(File.ReadAllBytes(slot));
            JslotSchema.Validate(preset.RootElement);
            if (scene.Resources == null || (!connectExpression && !scene.Parts.Any(p=>p.Lighting.Type==4&&p.Diffuse==null))) return;
            var declarations = RaceMenuImport.Load(slot,scene.Resources.Root,context:new ImportContext
            {
                AcceptDeclaredTopology=true, AllowUnprovenGeneratedIds=false, LoadExpressionExtensions=connectExpression, Cancellation=cancellation
            });
            declarations.Scene.Resources!.VerifyCurrent();
            if (connectExpression)
            {
                foreach (var source in declarations.Scene.Parts.Where(p=>p.Tri!=null))
                {
                    cancellation.ThrowIfCancellationRequested();
                    var matches=scene.Parts.Where(p=>SamePart(p,source)&&MatchTopologyAndUv(p,source)).Take(2).ToList();
                    if(matches.Count==0&&source.HeadPartType==1&&source.Lighting.Type==4)
                        matches=scene.Parts.Where(p=>p.Lighting.Type==4&&MatchTopologyAndUv(p,source)).Take(2).ToList();
                    if(matches.Count!=1)
                    {
                        scene.ReportTriIssue(source.Name+": no unique Export Head part with the declared topology and UV.");
                        continue;
                    }
                    var target=matches[0];
                    if(target.HeadPartId.Length>0&&!target.HeadPartId.Equals(source.HeadPartId,StringComparison.OrdinalIgnoreCase))
                    {
                        scene.ReportTriIssue(target.Name+": multiple declared HeadParts match this export.");
                        continue;
                    }
                    try
                    {
                        scene.AttachVerifiedExpression(target,source.Tri!);
                        target.HeadPartId=source.HeadPartId;
                        target.ExpressionTriReference=source.ExpressionTriReference;
                        scene.Warnings.Add($"{target.Name}: expression TRI connected from declared HeadPart {source.HeadPartId}.");
                    }
                    catch(Exception e) when(ImportFiles.Expected(e)){scene.ReportTriIssue(target.Name+": "+e.Message);}
                }
            }
            foreach (var part in scene.Parts.Where(p=>p.Lighting.Type==4&&p.Diffuse==null))
            {
                var matches = declarations.Scene.Parts.Where(p=>p.HeadPartType==1&&p.Diffuse!=null&&p.Lighting.Type==4&&
                    MatchTopologyAndUv(part,p)).ToList();
                if (matches.Count!=1)
                {
                    scene.Warnings.Add($"{part.Name}: no unique preset HeadPart material with matching topology and UV.");
                    continue;
                }
                var source=matches[0];
                scene.SetTexture(part,source.TexturePath);
                part.MaterialFromHeadPart=true;
                Array.Resize(ref part.AuxiliaryTextures,Math.Max(9,part.AuxiliaryTextures.Length));
                Array.Resize(ref part.TextureReferences,Math.Max(9,part.TextureReferences.Length));
                foreach(int i in new[]{1,2,3,4,5,7})
                    if (string.IsNullOrWhiteSpace(part.AuxiliaryTextures.ElementAtOrDefault(i)) && source.AuxiliaryTextures.ElementAtOrDefault(i) is { Length:>0 } path)
                    {
                        part.AuxiliaryTextures[i]=path;
                        part.TextureReferences[i]=source.TextureReferences.ElementAtOrDefault(i)??"";
                    }
                scene.Warnings.Add($"{part.Name} base DDS: {source.TexturePath} · HeadPart {source.HeadPartId} ({source.Source})");
            }
        }
        catch(Exception e) when(ImportFiles.Expected(e)) { scene.Warnings.Add("Optional FaceGen material: "+e.Message); }
    }

    internal static bool SamePart(FacePart target, FacePart source) =>
        target.Name.Equals(source.Name,StringComparison.OrdinalIgnoreCase) ||
        target.Name.Equals(source.DeclaredEditorId,StringComparison.OrdinalIgnoreCase);

    internal static bool MatchTopologyAndUv(FacePart a,FacePart b) =>
        a.Reference.Length==b.Reference.Length && a.UV.Length==a.Reference.Length && b.UV.Length==a.UV.Length &&
        FaceScene.SameIndexedTopology(a.Indices,b.Indices) &&
        a.UV.Select((uv,i)=>Vector2.Distance(uv,b.UV[i])).All(distance=>distance<=.0001f);
}
