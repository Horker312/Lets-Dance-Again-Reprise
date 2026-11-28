using System.Numerics;
using System.Text.Json;
using System.Windows;
using System.Windows.Media;
using System.Windows.Media.Imaging;
namespace FaceAssets;

// FaceGen tint-map composition. The original diffuse is a separate input.
public static class FaceTint {
 // Only Hair Tint materials opt into the actor color. Exported head parts
 // already contain their own material RGB; DDS-colored parts use their texture.
 public static Vector3 HairColor(FacePart part) =>
  part.PresetMaterialTint ?? (!part.ExportedMaterial && part.PresetHair is { } preset ? preset : part.Lighting.HairTint);

 public static void ApplyHair(FaceScene scene,uint color)
 {
  var preset=new Vector3((color>>16&255)/255f,(color>>8&255)/255f,(color&255)/255f);
  foreach(var part in scene.Parts.Where(p=>p.Lighting.Type==6&&!p.HeadPartOwnershipUnresolved)){
   part.PresetHair=preset;
   if(part.Diffuse is not { } image || (!part.DeclaredHair && part.HeadPartType is not (3 or 6)))continue;
   var rgb=Vector3.Clamp(HairColor(part),Vector3.Zero,Vector3.One);
   var pixels=Pixels(image);
   for(int i=0;i<pixels.Length;i+=4){
    pixels[i]=(byte)(pixels[i]*rgb.Z);
    pixels[i+1]=(byte)(pixels[i+1]*rgb.Y);
    pixels[i+2]=(byte)(pixels[i+2]*rgb.X);
   }
   var tinted=BitmapSource.Create(image.PixelWidth,image.PixelHeight,96,96,PixelFormats.Bgra32,null,pixels,image.PixelWidth*4);
   tinted.Freeze();
   part.LegacyHairDiffuse=tinted;
  }
 }
 public static int Apply(FaceScene scene,JsonElement layers,GameResources resources,List<string> notes){
  if(layers.ValueKind==JsonValueKind.Null)return 0;
  if(layers.ValueKind!=JsonValueKind.Array||layers.GetArrayLength()>128){
   notes.Add("Preset tint layers rejected: invalid layer table.");
   return 0;
  }
  var saved=new Dictionary<int,(uint Color,string Texture)>();
  foreach(var layer in layers.EnumerateArray()){
   if(layer.ValueKind!=JsonValueKind.Object||!layer.TryGetProperty("index",out var index)||
      index.ValueKind!=JsonValueKind.Number||!index.TryGetInt32(out int slot)||slot is <0 or >255||
      !layer.TryGetProperty("color",out var value)||value.ValueKind!=JsonValueKind.Number||!value.TryGetUInt32(out uint color)){
    notes.Add("Preset tint layer rejected: invalid index or ARGB value.");
    continue;
   }
   if((color>>24)==0){saved.Remove(slot);continue;}
   if(!layer.TryGetProperty("texture",out var texture)||texture.ValueKind!=JsonValueKind.String||
      texture.GetString() is not {Length:>0 and <=1024} path){
    notes.Add("Preset tint layer rejected: missing mask path at index "+slot);
    continue;
   }
   saved[slot]=(color,path);
  }
  var targets=scene.Parts.Where(part=>part.VisibleInPreview&&part.HeadPartType==1&&
      part.Lighting.Type==4&&part.Diffuse!=null).ToArray();
  foreach(var part in targets)part.PresetFaceTint=null;
  var reconstructed=targets.Where(part=>!HasBakedTint(part,notes)).ToArray();
  if(saved.Count==0 || reconstructed.Length==0)return 0;

  // Skyrim's FaceGen alpha blend starts at neutral grey and lerps the
  // saved RGB over it, using opacity multiplied by the DDS red channel.
  // Reference: community-shaders/package/Shaders/ISAlphaBlend.hlsl.
  var masks=new List<(string Path,uint Color,int Width,int Height)>();
  foreach(var (color,name) in saved.OrderBy(layer=>layer.Key).Select(layer=>layer.Value))
  {
   resources.Context.Cancellation.ThrowIfCancellationRequested();
   try
   {
    var path=resources.Texture(name);
    if(path==null){resources.Missing("textures/"+name);notes.Add("Preset tint mask unavailable: "+name);continue;}
    var image=DdsTexture.Load(path,true);
    masks.Add((path,color,image.PixelWidth,image.PixelHeight));
   }
   catch(Exception e)when(ImportFiles.Expected(e)){notes.Add("Preset tint mask rejected: "+name+": "+e.Message);}
  }
  if(masks.Count==0)return 0;

  // Match the highest authored source resolution without policy resizing.
  var largest=masks.MaxBy(layer=>(long)layer.Width*layer.Height);
  int width=largest.Width,height=largest.Height;
  var tint=new Vector3[checked(width*height)];
  Array.Fill(tint,new Vector3(.5f));
  foreach(var (path,color,_,_) in masks)
  {
   resources.Context.Cancellation.ThrowIfCancellationRequested();
   var image=DdsTexture.Load(path,true);
   var bytes=Pixels(image);
   int stride=image.PixelWidth;
   var rgb=new Vector3((color>>16&255)/255f,(color>>8&255)/255f,(color&255)/255f);
   float opacity=(color>>24)/255f;
   for(int y=0;y<height;y++)
   {
    resources.Context.Cancellation.ThrowIfCancellationRequested();
    for(int x=0;x<width;x++)
    {
     int sample=((int)((long)y*image.PixelHeight/height)*stride+(int)((long)x*stride/width))*4;
     int index=y*width+x;
     tint[index]=Vector3.Lerp(tint[index],rgb,opacity*bytes[sample+2]/255f);
    }
   }
  }
  var output=new byte[checked(tint.Length*4)];
  for(int i=0;i<tint.Length;i++)
  {
   output[i*4]=Quantize(tint[i].Z);output[i*4+1]=Quantize(tint[i].Y);
   output[i*4+2]=Quantize(tint[i].X);output[i*4+3]=255;
  }
  var composed=BitmapSource.Create(width,height,96,96,PixelFormats.Bgra32,null,output,width*4);
  composed.Freeze();
  foreach(var part in reconstructed)part.PresetFaceTint=composed;
  notes.Add($"Tint masks applied in index order: {masks.Count} (FaceGen tint map).");
  return masks.Count;
 }
 static byte Quantize(float value)=>(byte)Math.Clamp(MathF.Round(value*255),0,255);
 static bool HasBakedTint(FacePart part,List<string>? notes)
 {
  if(part.AuxiliaryTextures.ElementAtOrDefault(6) is not {Length:>0} path)return false;
  try{DdsTexture.Load(path,true);return true;}
  catch(Exception error)when(ImportFiles.Expected(error))
  {
   notes?.Add("Preset tint texture rejected: "+path+" / "+error.Message);
   return false;
  }
 }
 static byte[] Pixels(BitmapSource image){if(image.Format!=PixelFormats.Bgra32)image=new FormatConvertedBitmap(image,PixelFormats.Bgra32,null,0);var b=new byte[checked(image.PixelWidth*image.PixelHeight*4)];image.CopyPixels(b,image.PixelWidth*4,0);return b;}
}
