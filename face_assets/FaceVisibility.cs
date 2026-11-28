using System.IO;
using System.Xml;
using System.Xml.Linq;

namespace FaceAssets;

public enum FacePartVisibility { Visible, NifCulled, PhysicsAuxiliary }

internal static class FaceVisibility
{
    public static bool CollisionAsset(string path)
    {
        // This asset family provides separate Physics HeadParts. The caller also
        // requires a skinned shape with no rendering shader or alpha property.
        var logical = path.Replace('\\', '/');
        return logical.StartsWith("VirtualHairCollision/", StringComparison.OrdinalIgnoreCase) ||
            logical.Contains("/meshes/VirtualHairCollision/", StringComparison.OrdinalIgnoreCase);
    }

    public static void ResolveCollisionParts(FaceScene scene, List<string> notes)
    {
        var candidates = scene.Parts.Where(p => p.Visibility == FacePartVisibility.Visible && p.UnshadedSkin)
            .GroupBy(p => p.Name, StringComparer.Ordinal).Where(g=>g.Count()==1)
            .ToDictionary(g=>g.Key,g=>g.Single(),StringComparer.Ordinal);
        if (candidates.Count==0) return;
        var configs = scene.Parts.SelectMany(p=>p.PhysicsConfigurations).Distinct(StringComparer.OrdinalIgnoreCase);
        foreach (string logical in configs)
        {
            scene.Resources?.Context.Cancellation.ThrowIfCancellationRequested();
            try
            {
                if (scene.Resources?.Find(logical) is not string file) continue;
                using var stream = File.OpenRead(file);
                using var reader = XmlReader.Create(stream,new XmlReaderSettings {
                    DtdProcessing=DtdProcessing.Prohibit, XmlResolver=null, MaxCharactersInDocument=2*1024*1024
                });
                var root=XDocument.Load(reader).Root;
                if (root?.Name!="system") continue;
                foreach (var shape in root.Elements().Where(e=>e.Name.LocalName is "per-triangle-shape" or "per-vertex-shape"))
                {
                    if (shape.Attribute("name")?.Value is not string name || !candidates.TryGetValue(name,out var part)) continue;
                    part.Visibility=FacePartVisibility.PhysicsAuxiliary;
                    part.VisibilityEvidence="SMP collision shape declaration: "+logical;
                    notes.Add(part.Name+": "+part.VisibilityEvidence);
                }
            }
            catch (Exception error) when (ImportFiles.Expected(error) || error is XmlException)
            {
                notes.Add(logical+": could not inspect SMP collision roles: "+error.Message);
            }
        }
    }
}
