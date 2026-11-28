using System.IO;
using System.Buffers.Binary;
using System.Windows.Media.Imaging;
using NiflySharp;
using NiflySharp.Blocks;
using FaceAssets;

internal static partial class Program
{
    static int CheckResourceCompatibility(string[] args)
    {
        try
        {
            string output = Path.GetFullPath(args[0]);
            Directory.CreateDirectory(output);
            void Check(bool condition, string label)
            {
                if (!condition) throw new InvalidOperationException(label);
                Console.WriteLine("PASS " + label);
            }
            void Reject(Action action, string label)
            {
                try { action(); }
                catch (Exception error) when (error is InvalidDataException or EndOfStreamException)
                {
                    Console.WriteLine("PASS " + label + ": " + error.Message);
                    return;
                }
                throw new InvalidOperationException(label);
            }

            string legacy = args[1], se = args[2];
            foreach (var (file, label) in new[] {(legacy, "LE stream 83"), (se, "SE stream 100")})
            {
                var shapes = FaceScene.Load(file).Parts;
                Check(shapes.Count > 0 && shapes.All(p => p.Reference.Length > 0 && p.Indices.Length > 0 &&
                    p.Indices.All(i => i >= 0 && i < p.Reference.Length)), label + $" real face shape(s): {shapes.Count}, file bytes {new FileInfo(file).Length}");
            }
            var large = new NifFile(NiVersion.GetSSE(), true);
            var root = large.GetRootNode();
            for (int i = 0; i < 5000; i++)
            {
                var node = new NiNode { Name = new NiStringRef("Bone " + i), Scale = 1, Rotation = new() { M11=1, M22=1, M33=1 } };
                root.Children.AddBlockRef(large.AddBlock(node));
            }
            string skeleton = Path.Combine(output, "large-skeleton.nif");
            if (large.Save(skeleton) != 0) throw new InvalidOperationException("NIF fixture save failed.");
            var nodes = NifHierarchyReader.Read(skeleton);
            Check(nodes.Length == 5001 && nodes.Skip(1).All(node => node.Parent == 0),
                $"NIF skeleton nodes={nodes.Length}, bytes={new FileInfo(skeleton).Length}");
            var extra = new NiBinaryExtraData {
                BinaryData = new NiflySharp.Structs.ByteArray { DataSize = 65 * 1024 * 1024, Data = new List<byte>(new byte[65 * 1024 * 1024]) }
            };
            root.ExtraDataList.AddBlockRef(large.AddBlock(extra));
            var wideFile = Path.Combine(output, "large-payload.nif");
            if (large.Save(wideFile, new NifFileSaveOptions { SortBlocks=false }) != 0)
                throw new InvalidOperationException("Large NIF fixture save failed.");
            Check(new FileInfo(wideFile).Length > 64*1024*1024 && NifHierarchyReader.Read(wideFile).Length==5001,
                $"NIF over former 64 MiB limit, bytes={new FileInfo(wideFile).Length}");
            var invalid = File.ReadAllBytes(skeleton);
            int blocksAt = Array.IndexOf(invalid, (byte)10) + 10;
            string bad = Path.Combine(output, "invalid.nif");
            BinaryPrimitives.WriteInt32LittleEndian(invalid.AsSpan(blocksAt, 4), int.MaxValue);
            File.WriteAllBytes(bad, invalid);
            Reject(() => NifHierarchyReader.Read(bad), "impossible declared block table safely rejected");
            BinaryPrimitives.WriteInt32LittleEndian(invalid.AsSpan(blocksAt + 4, 4), 99);
            File.WriteAllBytes(bad, invalid);
            Reject(() => NifHierarchyReader.Read(bad), "unsupported stream separately rejected");

            string Dds(string name, uint bits, uint red, uint green, uint blue, uint alpha,
                byte[] body, uint pitch, uint width = 1, uint height = 1, uint format = 0, uint flags = 0x40, uint code = 0)
            {
                string file = Path.Combine(output, name + ".dds");
                using var stream = File.Create(file);
                byte[] header = new byte[format == 0 ? 128 : 148];
                void U(int position, uint value) => BinaryPrimitives.WriteUInt32LittleEndian(header.AsSpan(position, 4), value);
                U(0,0x20534444); U(4,124); U(8,pitch == 0 ? 0x1007u : 0x100fu);
                U(12,height); U(16,width); U(20,pitch); U(76,32); U(80,flags); U(84,format != 0 ? 0x30315844 : code);
                U(88,bits); U(92,red); U(96,green); U(100,blue); U(104,alpha); U(108,0x1000);
                if (format != 0) { U(128,format); U(132,3); U(140,1); }
                stream.Write(header);
                stream.Write(body);
                return file;
            }
            byte[] ReadPixels(BitmapSource image)
            {
                byte[] pixels = new byte[image.PixelWidth * image.PixelHeight * 4];
                image.CopyPixels(pixels, image.PixelWidth * 4, 0);
                return pixels;
            }
            byte[] Pixel(string path, byte cutoff = 0) => ReadPixels(DdsTexture.Load(path, true, cutoff));
            Check(Pixel(Dds("rgb24",24,255,65280,16711680,0,[11,22,33,99,44,55,66,99],4,height:2))
                .SequenceEqual(new byte[]{33,22,11,255,66,55,44,255}), "RGB24 masks and padded rows");
            Check(Pixel(Dds("bgr24",24,16711680,65280,255,0,[33,22,11],3))
                .SequenceEqual(new byte[]{33,22,11,255}), "BGR24 tight rows with opaque alpha");
            var rgba=Dds("rgba32",32,255,65280,16711680,0xff000000,[11,22,33,44],4);
            Check(Pixel(rgba).SequenceEqual(new byte[]{33,22,11,44}) && Pixel(rgba,45)[3]==0, "RGBA32 real alpha and threshold");
            Check(Pixel(Dds("bgra32",32,16711680,65280,255,0xff000000,[33,22,11,44],4))
                .SequenceEqual(new byte[]{33,22,11,44}), "BGRA32 real alpha");
            Check(Pixel(Dds("565",16,0xF800,0x07E0,0x001F,0,[0,0xF8],2))
                .SequenceEqual(new byte[]{0,0,255,255}), "RGB565 packed masks");
            Check(Pixel(Dds("l8a8",16,255,0,0,65280,[12,34],2,flags:0x20001))
                .SequenceEqual(new byte[]{12,12,12,34}), "legacy luminance and alpha");
            foreach (var (format, bytes) in new (uint,int)[]{(28,4),(29,4),(49,2),(61,1),(87,4),(88,4),(91,4),(93,4),
                (71,8),(74,16),(77,16),(80,8),(83,16),(98,16)})
                Check(Pixel(Dds("dxgi-"+format,0,0,0,0,0,new byte[bytes],0,format:format)).Length==4,
                    $"DXGI {format} decodes 2D texture");
            foreach (var (code, bytes) in new (uint,int)[]{(0x31545844,8),(0x33545844,16),(0x35545844,16),(0x31495441,8),(0x32495441,16)})
                Check(Pixel(Dds("fourcc-"+code,0,0,0,0,0,new byte[bytes],0,code:code)).Length==4, $"legacy BC FourCC {code:X8}");
            Reject(() => Pixel(Dds("invalid-mask",24,255,255,16711680,0,[0,0,0],3)), "overlapping masks");
            Reject(() => Pixel(Dds("truncated",24,255,65280,16711680,0,[0,0],3)), "truncated DDS");
            Reject(() => Pixel(Dds("bad-pitch",24,255,65280,16711680,0,[0,0,0],2)), "invalid row pitch");
            Reject(() => Pixel(Dds("hdr",0,0,0,0,0,new byte[16],0,format:95)), "unsupported HDR");
            string eightK = Dds("8k",32,0xff0000,0xff00,0xff,0,[],32768,8192,8192);
            using (var stream=File.OpenWrite(eightK)) stream.SetLength(128+32768L*8192);
            var high = DdsTexture.Load(eightK);
            Check(high.PixelWidth==8192 && high.PixelHeight==8192, $"8K top mip decodes, bytes={new FileInfo(eightK).Length}");

            if (args.Length > 3)
            {
                var resources = new GameResources(args[3]);
                resources.Configure([]);
                var tint = resources.Texture(@"Actors\Character\Character Assets\TintMasks\SkinTone.dds");
                if (tint != null)
                {
                    byte[] header = new byte[128];
                    using (var stream=File.OpenRead(tint)) stream.ReadExactly(header);
                    uint U(int offset) => BinaryPrimitives.ReadUInt32LittleEndian(header.AsSpan(offset, 4));
                    var image = DdsTexture.Load(tint);
                    Check(image.PixelWidth > 0, $"local Skyrim BSA SkinTone.dds {image.PixelWidth}x{image.PixelHeight} flags 0x{U(80):X}, FourCC 0x{U(84):X}, bits {U(88)}");
                }
                else Console.WriteLine("NOT TESTED local Skyrim SkinTone.dds was not resolved.");
                var mouth=resources.Mesh(@"Actors\Character\Character Assets\Mouth\MouthHumanF.nif");
                if (mouth != null) Check(FaceScene.Load(mouth).Parts.Count > 0, "local Skyrim BSA MouthHumanF produces geometry");
                else Console.WriteLine("NOT TESTED local Skyrim MouthHumanF.nif was not resolved.");
            }
            CheckRegisteredSliderFixture(Path.Combine(output,"registration-"+Guid.NewGuid().ToString("N")),se,Check);
            return 0;
        }
        catch (Exception error) { Console.Error.WriteLine(error); return 1; }
    }

    static void CheckRegisteredSliderFixture(string data, string nif, Action<bool,string> check)
    {
        var part = FaceScene.Load(nif).Parts.MaxBy(p=>p.Reference.Length)!;
        byte[] Text(string value) => System.Text.Encoding.ASCII.GetBytes(value+"\0");
        void Plugin(string name, bool head=false)
        {
            using var writer = new BinaryWriter(File.Create(Path.Combine(data,name)));
            void Record(string tag,uint id,params (string,byte[])[] fields)
            {
                writer.Write(System.Text.Encoding.ASCII.GetBytes(tag));
                writer.Write(fields.Sum(f=>f.Item2.Length+6)); writer.Write(0); writer.Write(id); writer.Write(0L);
                foreach(var field in fields){writer.Write(System.Text.Encoding.ASCII.GetBytes(field.Item1));writer.Write((ushort)field.Item2.Length);writer.Write(field.Item2);}
            }
            Record("TES4",0);
            if(head) Record("HDPT",0x800,("PNAM",BitConverter.GetBytes(1)),("DATA",new byte[]{4}),
                ("MODL",Text("head.nif")),("NAM0",BitConverter.GetBytes(2)),("NAM1",Text("base.tri")));
        }
        var mesh=Path.Combine(data,"meshes");
        var directory=Path.Combine(mesh,"actors","character","facegenmorphs");
        var extension=Path.Combine(directory,"morphs","test");
        Directory.CreateDirectory(extension);
        Directory.CreateDirectory(Path.Combine(directory,"SliderMod.esp"));
        Directory.CreateDirectory(Path.Combine(directory,"sliders"));
        File.Copy(nif,Path.Combine(mesh,"head.nif"),true);
        File.WriteAllBytes(Path.Combine(mesh,"base.tri"),WriteTri(part,part.Indices));
        var triangles=part.Indices.Chunk(3).Reverse().SelectMany(t=>new[]{t[1],t[2],t[0]}).ToArray();
        var shifted=part.CopyForResources();
        shifted.Reference[0].X+=.003f;
        File.WriteAllBytes(Path.Combine(extension,"added.tri"),WriteTri(shifted,triangles,("TurnIn",25),("Preset1",15)));
        Plugin("Face.esp",true);
        Plugin("SliderMod.esp");
        File.WriteAllText(Path.Combine(directory,"SliderMod.esp","races.ini"),"TestRace = :sliders/shared.ini");
        string sliderFile=Path.Combine(directory,"sliders","shared.ini");
        string declaration="[Male]\nEyeTune = 0, Slider, None, MaleOnly\n[Female]\nEyeTune = 0, Slider, None, NoSuchMorph\nEyeTune = 0, sLiDeR, None, TurnIn\nPresetTune = 0, Preset, Preset, 2\n";
        File.WriteAllText(sliderFile,declaration);
        File.WriteAllText(Path.Combine(directory,"SliderMod.esp","morphs.ini"),"extension = MESHES/base.tri, ../../escape.tri, test/added.tri");
        string slot=Path.Combine(data,"face.jslot");
        var preset=new { version=new {formatVersion=3,signature=1163086675u},
            headParts=new[]{new {formIdentifier="Face.esp|800"}},
            mods=new[]{new {index=1,name="SliderMod.esp"},new {index=2,name="Conflict.esp"}},
            morphs=new {custom=new[]{new {name="EyeTune",value=.5},new {name="PresetTune",value=1.0}}} };
        File.WriteAllText(slot,System.Text.Json.JsonSerializer.Serialize(preset));
        var restored=RaceMenuImport.Load(slot,data);
        var target=restored.Scene.Parts.Single(p=>p.Name==part.Name);
        check(restored.MorphsApplied==2&&target.Reference[0].X>part.Reference[0].X,
            "Registered shared INI from a non-HeadPart plugin: two custom morphs and measured deformation");
        check(restored.Messages.Any(m=>m.Contains("Unsafe or unsupported declared path")),"invalid extension entry isolated");
        Plugin("Conflict.esp");
        Directory.CreateDirectory(Path.Combine(directory,"Conflict.esp","sliders"));
        File.WriteAllText(Path.Combine(directory,"Conflict.esp","races.ini"),"OtherRace = sliders/conflict.ini");
        File.WriteAllText(Path.Combine(directory,"Conflict.esp","sliders","conflict.ini"),"[Female]\nEyeTune = 0, Slider, None, OtherRaceMorph");
        var ambiguous=RaceMenuImport.Load(slot,data);
        check(ambiguous.MorphsApplied==1&&ambiguous.Messages.Any(m=>m.Contains("Conflicting slider registrations")),
            "Cross-race ambiguous slider skipped; unambiguous preset still applied");
        File.Move(Path.Combine(extension,"added.tri"),Path.Combine(extension,"added.unavailable"),true);
        var missing=RaceMenuImport.Load(slot,data);
        check(missing.Scene.Parts.Count>0&&missing.MorphsApplied==0&&missing.Messages.Any(m=>m.Contains("Declared extension TRI missing")),
            "Missing TRI is diagnosed separately and the face remains visible");
    }
}
