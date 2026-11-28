using System.IO;
using System.Windows;
using System.Windows.Threading;
using FaceAssets;
using FacialStudio;

internal static partial class Program
{
    static async Task CheckEyeMaterial(string mesh,string data,string rectangular,string output)
    {
        Directory.CreateDirectory(output);
        var face=FaceScene.Load(mesh,data);
        var eye=face.Parts.Single(part=>part.Lighting.UsesEyeEnvironment);
        if(eye.Lighting.EyeReflectionScale<=0||eye.EyeParameters.Length!=eye.Reference.Length)
            throw new InvalidOperationException("Expected a Skyrim Eye material with left/right eye data.");
        string cube=eye.AuxiliaryTextures[4];
        var faces=DdsTexture.ReadCube(cube,2048,4*1024*1024);
        if(faces.Count!=6||faces.Any(mips=>mips.Length<2||mips[^1].Side!=1))
            throw new InvalidOperationException("The Skyrim DDS should have six complete authored mip chains.");
        string maskPath=Path.Combine(output,"control-mask.dds");
        var maskBytes=WriteDds();
        maskBytes[130]=0;
        File.WriteAllBytes(maskPath,maskBytes);
        var material=eye.Lighting;
        string[] slots=(string[])eye.AuxiliaryTextures.Clone();
        string[] references=(string[])eye.TextureReferences.Clone();
        if(references.Length<6)Array.Resize(ref references,6);
        references[5]="control-mask.dds";
        eye.TextureReferences=references;
        eye.AuxiliaryTextures[5]=maskPath;
        var preview=new FacePreview();
        var window=new Window{Width=680,Height=600,Content=preview,ShowActivated=false,ShowInTaskbar=false};
        window.Show();
        try
        {
            await Dispatcher.Yield(DispatcherPriority.ApplicationIdle);
            preview.Assets.AdoptImportedScene(face);
            preview.Update(null,null);
            var surface=preview.RenderSurface;
            byte[] Capture(string name)
            {
                surface.SetScene(new[]{eye},true);
                string path=Path.Combine(output,name+".png");
                surface.CapturePng(path);
                return File.ReadAllBytes(path);
            }
            var masked=Capture("eye-black-mask");
            eye.Lighting=material with { EyeReflectionScale=0 };
            var zero=Capture("eye-zero-scale");
            maskBytes[130]=255;
            string unmaskedPath=Path.Combine(output,"control-mask-white.dds");
            File.WriteAllBytes(unmaskedPath,maskBytes);
            eye.AuxiliaryTextures[5]=unmaskedPath;
            eye.Lighting=material;
            var reflected=Capture("eye-white-mask");
            if(!zero.SequenceEqual(masked)||reflected.SequenceEqual(zero))
                throw new InvalidOperationException("Eye reflection was not controlled by the material scale and red mask on the GPU.");
            string uploaded=preview.BuildFaceDiagnostics();
            if(!uploaded.Contains($"Eye environment (NIF 4) · requested={eye.TextureReferences[4]} · resolved={cube} · GPU uploaded")||
               !uploaded.Contains("Eye environment mask (NIF 5) · requested=control-mask.dds"))
                throw new InvalidOperationException("The saved report omitted the resolved eye textures and their GPU status.");
            eye.AuxiliaryTextures[4]=rectangular;
            if(!Capture("eye-rectangular-dds").SequenceEqual(zero)||
               !preview.OpenGlDiagnostics.Contains("DDS cube requires square faces",StringComparison.Ordinal))
                throw new InvalidOperationException("A non-cube DDS changed the normal eye preview or lacked a diagnostic.");
            string rejected=preview.BuildFaceDiagnostics();
            if(!rejected.Contains($"resolved={rectangular} · DDS rejected: DDS cube requires square faces")||
               !rejected.Contains("GPU skipped: dependency missing or rejected"))
                throw new InvalidOperationException("The report conflated DDS rejection with texture upload or omitted the skipped mask.");
            File.WriteAllText(Path.Combine(output,"materials-uploaded.txt"),uploaded);
            File.WriteAllText(Path.Combine(output,"materials-rejected.txt"),rejected);
        }
        finally
        {
            eye.AuxiliaryTextures=slots;
            preview.CloseImporter();
            window.Close();
        }
        Console.WriteLine("PASS original Skyrim eye cube and authored mipmaps affect GPU pixels; mask and scale gate reflection; non-cube retains diffuse.");
    }
}
