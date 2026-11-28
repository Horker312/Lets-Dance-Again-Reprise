using System.IO;
using System.Windows;
using System.Windows.Threading;
using FaceAssets;
using FacialStudio;

internal static partial class Program
{
    static async Task CheckCompositeExport(string[] args)
    {
        string output=Path.GetFullPath(args[0]);
        Directory.CreateDirectory(output);
        string nif=Path.Combine(output,"ORCA.nif");
        File.Copy(args[1],nif,true);
        File.Copy(Path.ChangeExtension(args[1],".dds"),Path.ChangeExtension(nif,".dds"),true);
        var scene=GameFaceCapture.Load(nif,args[2]);
        var collider=scene.Parts.Single(p=>p.Name=="VirtualHead");
        var hair=scene.Parts.Where(p=>p.EmbeddedSmpHair).ToArray();
        if(collider.Visibility!=FacePartVisibility.PhysicsAuxiliary||!collider.HasPrimitives||
            scene.Parts.Count(p=>p.Visibility==FacePartVisibility.PhysicsAuxiliary)!=3||hair.Length!=2||
            !scene.Parts.Any(p=>p.Name=="HPBodyChangeFace5"&&p.VisibleInPreview) ||
            !scene.Parts.Any(p=>p.Name=="00EL_EOE_Brown"&&p.VisibleInPreview))
            throw new InvalidOperationException("Composite export roles did not preserve the visible HeadParts.");
        if(scene.Warnings.Any(s=>s.StartsWith("VirtualHead: diffuse texture not found")))
            throw new InvalidOperationException("An auxiliary shape was reported as a missing display texture.");
        if(scene.Parts.Single(p=>p.Name=="HPBodyChangeFace5").Diffuse==null)
            throw new InvalidOperationException("Base-game diffuse did not resolve through the actual Data resolver.");
        Console.WriteLine($"PASS ORCA exact export: {scene.Parts.Count} retained parts, 3 collision proxies, 2 SMP hair shapes");
        var overview=ImportOverview.Describe(scene,scene.Warnings);
        if(overview.First(item=>item.Label=="얼굴").State=="실패"||
            overview.First(item=>item.Label=="눈").State=="누락")
            throw new InvalidOperationException("A direct NIF was incorrectly reported as missing face/eye geometry.");
        Console.WriteLine("PASS direct NIF reports face and eye geometry independently of missing DDS");

        var preview=new FacePreview();
        var window=new Window{Width=680,Height=720,Content=preview,ShowActivated=false,ShowInTaskbar=false};
        window.Show();
        try
        {
            await Dispatcher.Yield(DispatcherPriority.ApplicationIdle);
            preview.Assets.AdoptImportedScene(scene);
            preview.Update(null,null);
            await Dispatcher.Yield(DispatcherPriority.ApplicationIdle);
            var surface=preview.RenderSurface;
            surface.CapturePng(Path.Combine(output,"orca-corrected.png"));
            var clean=surface.ReadDepth().Samples;
            // Isolate the original occluder from the two unrelated body/ground proxies
            // and missing cutout textures at exactly the same camera.
            var suppressed=scene.Parts.Where(p=>p!=collider&&(!p.VisibleInPreview||p.HairCutoutNeedsDiffuse)).ToArray();
            foreach(var part in suppressed)part.Hidden=true;
            surface.Diagnose(null,includeNonvisual:true);
            surface.CapturePng(Path.Combine(output,"orca-collider-enabled.png"));
            var blocked=surface.ReadDepth().Samples;
            int changed=blocked.Zip(clean).Count(d=>d.First+1e-6<d.Second&&d.Second<1);
            if(changed<=0)throw new InvalidOperationException("ORCA collision mesh did not reproduce the blocked depth.");
            Console.WriteLine($"PASS ORCA VirtualHead depth: covers {changed} face pixels");
            surface.Diagnose(collider);
            surface.CapturePng(Path.Combine(output,"orca-collider-only.png"));
            File.WriteAllLines(Path.Combine(output,"orca-headparts.txt"),scene.Parts.Select(FacePartDiagnostics.Describe));
        }
        finally { window.Close(); }
    }
}
