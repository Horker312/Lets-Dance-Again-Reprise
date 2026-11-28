using System.IO;
using System.Windows;
using System.Windows.Threading;
using FaceAssets;
using FacialStudio.OpenGl;

internal static partial class Program
{
    static async Task CheckAmbGpuAudit(string nif,string dataRoot,string output)
    {
        if(CheckAmbNifFixture(nif)!=0)throw new InvalidDataException("amb NIF baseline differs; stop before GPU comparison.");
        Directory.CreateDirectory(output);
        var scene=FaceScene.Load(nif,dataRoot);
        var surface=new FaceSurface();
        var window=new Window{Width=720,Height=720,Content=surface,ShowInTaskbar=false,ShowActivated=false};
        window.Show();
        try{
            await Dispatcher.Yield(DispatcherPriority.ApplicationIdle);
            surface.Fit(scene.Parts);
            surface.SetScene(scene.Parts,true);
            var lines=new List<string>();
            foreach(var angle in new[]{0,45}){
                surface.Yaw=MathF.PI+angle*MathF.PI/180;
                foreach(var mode in new[]{FaceInspectionMode.Material,FaceInspectionMode.Diffuse,FaceInspectionMode.Geometry,FaceInspectionMode.UV,FaceInspectionMode.Alpha}){
                    surface.Diagnose(null,mode:mode);
                    surface.CapturePng(Path.Combine(output,$"amb-{angle}-{mode}.png"));
                    var audit=surface.ReadGeometryAudit();
                    if(audit.Length!=scene.Parts.Count||audit.Any(row=>!row.Static||!row.Dynamic||!row.Indices))
                        throw new InvalidDataException("GPU upload differs or part was not drawn: "+string.Join("; ",audit));
                    lines.AddRange(audit.Select(row=>$"{angle} {mode}: {row}"));
                }
            }
            var eye=scene.Parts.Single(p=>p.PreviewRole==PreviewPartRole.Eye);
            surface.Diagnose(eye,mode:FaceInspectionMode.Diffuse);
            surface.CapturePng(Path.Combine(output,"amb-eye-isolated.png"));
            lines.Add(surface.MaterialDiagnostics);
            File.WriteAllLines(Path.Combine(output,"amb-gpu-audit.txt"),lines);
            Console.WriteLine("PASS CPU / GPU buffer transfer (not proof of game likeness)");
        }finally{window.Close();}
    }
}
