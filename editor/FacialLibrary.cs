using System.IO;using System.Security.Cryptography;using System.Text.Json;using System.Text.Json.Serialization;
using FacialPresets;
namespace DanceStudio;
public sealed class FacialLibrary {
 public string Root{get;}public List<string> Warnings{get;}=[];
 readonly object gate=new();
 readonly Dictionary<string,(long Size,DateTime Stamp,Item Item,string Hash)> cache=new(StringComparer.OrdinalIgnoreCase);
 public sealed record Item(string Path,Preset? Preset,FacialClip? Clip){public string Name=>Clip?.Name??Preset!.Name;public override string ToString()=>Name+"\n"+(Clip==null?"Preset":$"Clip · {Clip.Duration:0.###} s")+" · "+string.Join(" / ",Clip==null?Preset!.Channels.Where(c=>c.Value.Morphs.Count>0).Select(c=>c.Key):Clip.Keys.SelectMany(k=>k.State.Channels.Where(c=>c.Value.Morphs.Count>0).Select(c=>c.Key)).Distinct());}
 public FacialLibrary(string? root=null){Root=System.IO.Path.GetFullPath(root??System.IO.Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),"DanceStudio","FacialLibrary"));}
 // Normalize JSON formatting and dictionary order without changing key IDs, names or authored list order.
 sealed class ChannelOrder:JsonConverter<Dictionary<string,Channel>> {
  public override Dictionary<string,Channel> Read(ref Utf8JsonReader reader,Type type,JsonSerializerOptions options)=>throw new NotSupportedException();
  public override void Write(Utf8JsonWriter writer,Dictionary<string,Channel> value,JsonSerializerOptions options){writer.WriteStartObject();foreach(var pair in value.OrderBy(p=>p.Key,StringComparer.Ordinal)){writer.WritePropertyName(pair.Key);JsonSerializer.Serialize(writer,pair.Value,options);}writer.WriteEndObject();}
 }
 static readonly JsonSerializerOptions Canonical=new(){Converters={new ChannelOrder()}};
 static string Hash(Item item){using var sha=SHA256.Create();using(var stream=new CryptoStream(Stream.Null,sha,CryptoStreamMode.Write,true)){if(item.Clip!=null)JsonSerializer.Serialize(stream,item.Clip,Canonical);else JsonSerializer.Serialize(stream,item.Preset!,Canonical);stream.FlushFinalBlock();}return Convert.ToHexString(sha.Hash!);}
 void RefreshIndex(){Warnings.Clear();var files=Directory.Exists(Root)?Directory.EnumerateFiles(Root,"*.json").ToArray():Array.Empty<string>();var present=files.ToHashSet(StringComparer.OrdinalIgnoreCase);foreach(var old in cache.Keys.Where(p=>!present.Contains(p)).ToArray())cache.Remove(old);foreach(var f in files)try{var info=new FileInfo(f);if(cache.TryGetValue(f,out var old)&&old.Size==info.Length&&old.Stamp==info.LastWriteTimeUtc)continue;var item=Load(f);cache[f]=(info.Length,info.LastWriteTimeUtc,item,Hash(item));}catch(Exception e){cache.Remove(f);Warnings.Add(System.IO.Path.GetFileName(f)+": "+e.Message);}}
 public List<Item> Read(){lock(gate){RefreshIndex();return cache.Values.Select(v=>v.Item).OrderBy(i=>i.Name,StringComparer.CurrentCultureIgnoreCase).ToList();}}
 public static bool IsSupported(string path)=>path.EndsWith(".facialclip.json",StringComparison.OrdinalIgnoreCase)||path.EndsWith(".facialpreset.json",StringComparison.OrdinalIgnoreCase);
 public static Item ReadExternal(string path)=>IsSupported(path)?Load(path):throw new InvalidDataException(UiText.T("dropUnsupported"));
 static Item Load(string f)=>f.EndsWith(".facialclip.json",StringComparison.OrdinalIgnoreCase)?new(f,null,FacialClipFile.Load(f)):new(f,PresetFile.Load(f),null);
 public Item Import(string path,bool clip)=>Import(clip?new Item(path,null,FacialClipFile.Load(path)):new Item(path,PresetFile.Load(path),null));
 public Item Import(Item input){lock(gate){bool clip=input.Clip!=null;if(clip)FacialClipFile.Validate(input.Clip!);else PresetFile.Validate(input.Preset!);Directory.CreateDirectory(Root);RefreshIndex();string hash=Hash(input);foreach(var existing in cache.Values)if(existing.Hash==hash&&(existing.Item.Clip!=null)==clip)return existing.Item;
  string target=System.IO.Path.Combine(Root,hash+(clip?".facialclip.json":".facialpreset.json"));if(File.Exists(target))target=System.IO.Path.Combine(Root,hash+"-"+Guid.NewGuid().ToString("N")+(clip?".facialclip.json":".facialpreset.json"));
  if(clip)FacialClipFile.Save(target,input.Clip!);else PresetFile.Save(target,input.Preset!);var result=input with{Path=target};var info=new FileInfo(target);cache[target]=(info.Length,info.LastWriteTimeUtc,result,hash);return result;
 }}
 public void Remove(Item i){lock(gate){if(!System.IO.Path.GetFullPath(i.Path).StartsWith(System.IO.Path.GetFullPath(Root).TrimEnd(System.IO.Path.DirectorySeparatorChar)+System.IO.Path.DirectorySeparatorChar,StringComparison.OrdinalIgnoreCase))throw new IOException("Not a library item");File.Delete(i.Path);cache.Remove(i.Path);}}
}
