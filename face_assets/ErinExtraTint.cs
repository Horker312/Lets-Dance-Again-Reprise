using System.Globalization;
using System.IO;
using System.Numerics;
using System.Windows.Media;
using System.Windows.Media.Imaging;

namespace FaceAssets;

internal static class ErinExtraTint
{
    const string Root = "SKSE/Plugins/ErinRace/";
    static readonly string[] Channels = ["Alpha", "Red", "Green", "Blue"];
    // The installed HLSL obtains luminance weights from the host. Use the
    // standard Rec.709 weights for the preview; the runtime buffer is unavailable.
    static readonly Vector3 Luma = new(.2126f, .7152f, .0722f);

    public static void Apply(string slot, FaceScene scene, GameResources resources, List<string> notes)
    {
        foreach (var part in scene.Parts) part.ErinTintedDiffuse = null;
        if (!scene.Parts.Any(p => p.HeadPartType == 1 &&
            p.HeadPartId.StartsWith("ErinRace.esm|", StringComparison.OrdinalIgnoreCase))) return;
        try
        {
            if (resources.Find(Root + $"Preset/{Path.GetFileNameWithoutExtension(slot)}.ini") is not string path) return;
            var values = ReadIni(path, extraLayersOnly:true);
            var layers = new SortedDictionary<(uint Part, uint Layer), uint?[]>();
            foreach (var (key, value) in values)
            {
                var fields = key.Split('|');
                if (fields.Length != 4 || !fields[0].Equals("ExtraTint", StringComparison.OrdinalIgnoreCase)) continue;
                if (!uint.TryParse(fields[1], NumberStyles.None, CultureInfo.InvariantCulture, out uint part) ||
                    !uint.TryParse(fields[2], NumberStyles.None, CultureInfo.InvariantCulture, out uint layer) ||
                    !uint.TryParse(fields[3], NumberStyles.None, CultureInfo.InvariantCulture, out uint channel) ||
                    part>255 || layer>31 || channel>3 || !ParseColor(value, out uint color))
                {
                    notes.Add("Erin extra tint value rejected: " + key);
                    continue;
                }
                if (!layers.TryGetValue((part, layer), out var colors)) layers[(part, layer)] = colors = new uint?[4];
                colors[channel] = color;
            }
            foreach (var (layer, colors) in layers)
            {
                resources.Context.Cancellation.ThrowIfCancellationRequested();
                // Body/tail and unmounted parts are outside this scene.
                var parts = scene.Parts.Where(p => p.VisibleInPreview && p.HeadPartType == layer.Part &&
                    p.Diffuse != null && !p.ExportedMaterial).ToArray();
                if (parts.Length == 0) continue;
                try
                {
                    string name = FormattableString.Invariant($"{layer.Part}_{layer.Layer}");
                    string? file = resources.Find(Root + "Tint/" + name + ".ini");
                    if (file == null)
                    {
                        if(colors.Any(c=>c.GetValueOrDefault()>>24!=0))notes.Add("Erin extra tint definition unavailable: " + name);
                        continue;
                    }
                    var ini = ReadIni(file);
                    var colorsToApply = new Vector4[4];
                    for (int c = 0; c < 4; c++)
                    {
                        if (colors[c] is uint saved) colorsToApply[c] = Unpack(saved);
                        else if (ini.TryGetValue($"InitialColor_{Channels[c]}", out var initial) && ParseColor(initial, out uint initialArgb))
                            colorsToApply[c] = Unpack(initialArgb);
                    }
                    if (colorsToApply.All(c => c.W == 0)) continue;
                    string? mask = ini.GetValueOrDefault("TintMask");
                    string? shader = ini.GetValueOrDefault("ShaderType")?.ToUpperInvariant();
                    if (string.IsNullOrWhiteSpace(mask) || shader is not ("NORMAL" or "EYES" or "STATIC" or "VANILLATINT"))
                    {
                        notes.Add("Erin extra tint definition unsupported: " + name);
                        continue;
                    }

                    string[] white = Names(ini, "Whitelist"), black = Names(ini, "Blacklist");
                    var targets = parts.Where(p => p.DeclaredEditorId.Length>0 &&
                        (white.Length==0 || white.Any(token => p.DeclaredEditorId.Contains(token,StringComparison.OrdinalIgnoreCase))) &&
                        !black.Any(token => p.DeclaredEditorId.Contains(token,StringComparison.OrdinalIgnoreCase))).ToArray();
                    if (targets.Length==0)
                    {
                        notes.Add("Erin extra tint has no matching HeadPart: " + name);
                        continue;
                    }
                    if (resources.Texture(mask) is not string maskFile)
                    {
                        notes.Add($"Erin extra tint mask unavailable: {name} / {mask}");
                        continue;
                    }
                    var maskImage = DdsTexture.Load(maskFile,true);
                    var maskPixels = Pixels(maskImage);
                    foreach (var part in targets)
                    {
                        var source=part.ErinTintedDiffuse ?? DdsTexture.Load(part.TexturePath,true);
                        part.ErinTintedDiffuse = Compose(source,maskImage,maskPixels,colorsToApply,shader,resources.Context.Cancellation);
                        notes.Add($"Erin extra tint applied: {part.Name} / {name} / {mask} / {shader}");
                    }
                }
                catch (Exception error) when (ImportFiles.Expected(error))
                { notes.Add($"Erin extra tint rejected: {layer.Part}/{layer.Layer} / {error.Message}"); }
            }
        }
        catch (Exception error) when (ImportFiles.Expected(error))
        { notes.Add("Erin extra tint preset rejected: " + error.Message); }
    }

    static BitmapSource Compose(BitmapSource source,BitmapSource mask,byte[] maskPixels,
        Vector4[] colors,string shader,CancellationToken cancellation)
    {
        int width=source.PixelWidth,height=source.PixelHeight;
        var pixels=Pixels(source);
        for (int y=0;y<height;y++)
        {
            cancellation.ThrowIfCancellationRequested();
            for(int x=0;x<width;x++)
            {
                int offset=(y*width+x)*4;
                if(pixels[offset+3]==0)continue;
                var rgb=new Vector3(pixels[offset+2],pixels[offset+1],pixels[offset])/255f;
                var channels=SampleMask(mask,maskPixels,(x+.5f)/width,(y+.5f)/height);
                float strength=0;
                var multiplier=Vector3.One;
                for(int c=0;c<4;c++)
                {
                    var color=colors[c];
                    float weight=channels[c]*color.W;
                    strength+=weight;
                    multiplier*=Vector3.Lerp(Vector3.One,new(color.X,color.Y,color.Z),weight);
                }
                strength=Math.Clamp(strength,0,1);
                float grey=Vector3.Dot(rgb,Luma);
                var mixed=Vector3.Lerp(rgb,new(grey),strength);
                var result=shader switch
                {
                    "VANILLATINT"=>rgb*Vector3.Lerp(Vector3.One,multiplier,strength),
                    "STATIC"=>mixed+(2*multiplier-Vector3.One)*strength,
                    "EYES"=>mixed*Vector3.Lerp(multiplier,Vector3.One,Math.Abs(2*grey-1)),
                    _=>mixed*multiplier
                };
                pixels[offset]=Quantize(result.Z);
                pixels[offset+1]=Quantize(result.Y);
                pixels[offset+2]=Quantize(result.X);
            }
        }
        var output=BitmapSource.Create(width,height,96,96,PixelFormats.Bgra32,null,pixels,width*4);
        output.Freeze();
        return output;
    }

    static Vector4 SampleMask(BitmapSource mask,byte[] pixels,float u,float v)
    {
        int width=mask.PixelWidth,height=mask.PixelHeight;
        float x=Math.Clamp(u*width-.5f,0,width-1), y=Math.Clamp(v*height-.5f,0,height-1);
        int x0=(int)x,y0=(int)y;
        int x1=Math.Min(x0+1,width-1),y1=Math.Min(y0+1,height-1);
        Vector4 Sample(int column,int row)
        {
            int at=(row*width+column)*4;
            return new Vector4(pixels[at+3],pixels[at+2],pixels[at+1],pixels[at])/255f;
        }
        return Vector4.Lerp(Vector4.Lerp(Sample(x0,y0),Sample(x1,y0),x-x0),
            Vector4.Lerp(Sample(x0,y1),Sample(x1,y1),x-x0),y-y0);
    }

    static Dictionary<string,string> ReadIni(string path,bool extraLayersOnly=false)
    {
        if(new FileInfo(path).Length>256*1024)throw new InvalidDataException("Erin configuration exceeds read budget.");
        var values=new Dictionary<string,string>(StringComparer.OrdinalIgnoreCase);
        foreach(var line in File.ReadLines(path))
        {
            var fields=line.Split('#',';')[0].Split('=',2,StringSplitOptions.TrimEntries);
            if(fields.Length!=2 || extraLayersOnly && !fields[0].StartsWith("ExtraTint|",StringComparison.OrdinalIgnoreCase))continue;
            if(!values.TryAdd(fields[0],fields[1])&&values[fields[0]]!=fields[1])
                throw new InvalidDataException("Conflicting Erin tint configuration key: "+fields[0]);
        }
        return values;
    }

    static string[] Names(Dictionary<string,string> ini,string key)=>ini.GetValueOrDefault(key,"")
        .Split(',',StringSplitOptions.RemoveEmptyEntries|StringSplitOptions.TrimEntries);
    static bool ParseColor(string value,out uint color)
    {
        color=0;
        return value.Length==8 && uint.TryParse(value,NumberStyles.AllowHexSpecifier,CultureInfo.InvariantCulture,out color);
    }
    static Vector4 Unpack(uint argb)=>new Vector4(argb>>16&255,argb>>8&255,argb&255,argb>>24)/255f;
    static byte Quantize(float v)=>(byte)Math.Clamp(MathF.Round(v*255),0,255);
    static byte[] Pixels(BitmapSource image)
    {
        if(image.Format!=PixelFormats.Bgra32)image=new FormatConvertedBitmap(image,PixelFormats.Bgra32,null,0);
        int stride=checked(image.PixelWidth*4);
        var pixels=new byte[checked(stride*image.PixelHeight)];
        image.CopyPixels(pixels,stride,0);
        return pixels;
    }
}
