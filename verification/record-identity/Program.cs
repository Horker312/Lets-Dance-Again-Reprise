using System.IO;
using System.Reflection;
using System.Text;
using System.Text.Json;
using FaceAssets;
using Mutagen.Bethesda.Skyrim;

static class Program
{
    static int checks;

    static void Check(bool condition,string detail)
    {
        if(!condition)throw new InvalidOperationException(detail);
        checks++;
        Console.WriteLine("PASS "+detail);
    }

    static uint HeaderFlags(string path)
    {
        using var stream=File.OpenRead(path);
        using var reader=new BinaryReader(stream);
        stream.Position=8;
        return reader.ReadUInt32();
    }

    [STAThread]
    static void Main(string[] args)
    {
        string root=Path.GetFullPath(args[0]);
        string data=Path.Combine(root,"Data");
        string model="face.nif";
        Directory.CreateDirectory(Path.Combine(data,"meshes"));
        File.Copy(args[1],Path.Combine(data,"meshes",model),true);
        const string full="Regular.esp",light="Light.esp",other="Other.esp",patch="Override.esp";
        const string inactive="Inactive.esp",broken="Broken.esp",requires="Requires.esp";
        WritePlugin(data,full,0,[],[
            Hdpt(0x0a6800,"Full1",model),Hdpt(0x0a7800,"Full2",model),
            Hdpt(0x802,"DeletedFull",model,0x20),("WEAP",0x804,0,[])
        ]);
        WritePlugin(data,light,0x200,[full],[Hdpt(0x01000800,"LightEye",model),Hdpt(0x01000801,"LightBrow",model)]);
        WritePlugin(data,other,0x200,[],[Hdpt(0x800,"OtherEye",model),Hdpt(0x0a6800,"InvalidLight",model)]);
        WritePlugin(data,patch,0,[full,light],[
            Hdpt(0x000a6800,"WinnerFull",model,extra:0x01000801),Hdpt(0x01000800,"WinnerLight",model),
            Hdpt(0x01000801,"WinnerDeleted",model,0x20)
        ]);
        const string brokenPatch="BrokenPatch.esp";
        WritePlugin(data,brokenPatch,0,[full],[Hdpt(0x000a6800,"Unpublished",model)]);
        using(var damaged=File.Open(Path.Combine(data,brokenPatch),FileMode.Append))damaged.WriteByte(0x42);
        WritePlugin(data,inactive,0,[],[Hdpt(0x800,"Inactive",model)]);
        WritePlugin(data,requires,0,["MissingMaster.esm"],[Hdpt(0x01000800,"NeedsMaster",model)]);
        File.WriteAllText(Path.Combine(data,broken),"broken");
        string list=Path.Combine(root,"plugins.txt"),ccc=Path.Combine(root,"Skyrim.ccc");
        WritePlugin(data,"ccTest.esl",0x201,[],[Hdpt(0x800,"CC",model)]);
        File.WriteAllText(list,$"# fixture\n*{full}\n*{light}\n*{other}\n*{patch}\n*{brokenPatch}\n{inactive}\n*{requires}\n*{broken}\n");
        File.WriteAllText(ccc,"ccTest.esl\nccAbsent.esl\nInactive.esp\n");

        // Exercise the active-list parser on a fixture independently of process injection.
        var readOrder=typeof(GameResources).GetMethod("ReadActivePluginList",BindingFlags.NonPublic|BindingFlags.Static)!;
        var order=((bool Usable,string[] Active,int ImplicitCount))readOrder.Invoke(null,
            [list,ccc,(Func<string,bool>)(name=>File.Exists(Path.Combine(data,name)))])!;
        Check(order.Usable&&order.ImplicitCount==1&&order.Active[0]=="ccTest.esl"&&
              !order.Active.Contains(inactive)&&!order.Active.Contains("ccAbsent.esl"),"CCC, explicit inactive, and visibility");
        var resources=new GameResources(data);
        resources.ActivePlugins.AddRange(order.Active);
        typeof(GameResources).GetProperty(nameof(GameResources.PluginOrderVerified))!.SetValue(resources,true);
        var db=new HeadPartRecords(resources);
        db.Overrides(order.Active);
        string Resolve(string id,bool? savedLight=null)=>ResolvePreset(db,id,savedLight);
        Check(Resolve(full+"|0A6800")!=Resolve(full+"|0A7800"),"full plugin preserves both 24-bit records");
        Check(Resolve(light+"|0A6800")==light+"|000800"&&Resolve(light+"|0A7800")==light+"|000800","two saved ESL slots normalize to one owner and local ID");
        Check(Resolve(light+"|000801")==light+"|000801"&&Resolve(other+"|000800")!=Resolve(light+"|000800"),"already-local IDs and different ESL owners");
        Check(db.Reference(patch,0x000a6800)==full+"|0A6800"&&db.Reference(patch,0x01000800)==light+"|000800","file master indexes preserve full and light owners");
        Check(db.Get(full+"|0A6800")?.Text("EDID")=="WinnerFull"&&db.Get(light+"|000800")?.Source==patch&&
              db.Get(other+"|000800")?.Text("EDID")=="OtherEye","last override wins without aliasing an invalid on-disk ESL ID");
        Check(db.LookupHeadPart(brokenPatch+"|000800","fixture").Status==HeadPartRecords.LookupStatus.ReadFailed &&
              db.Get(full+"|0A6800")?.Text("EDID")=="WinnerFull","broken later override leaves the prior winning record intact");
        bool invalidCollision=false;
        try{Resolve(other+"|0A6800");}
        catch(TargetInvocationException error)when(error.InnerException is InvalidDataException){invalidCollision=true;}
        Check(invalidCollision,"invalid on-disk ESL ID never substitutes a valid compact record");
        Check(db.Reference(patch,db.Get(full+"|0A6800")!.Number("HNAM"))==light+"|000801","embedded HNAM resolves its ESL master");
        Check(db.LookupHeadPart(light+"|000801","fixture").Status==HeadPartRecords.LookupStatus.Deleted&&
              db.LookupHeadPart(full+"|000900","fixture").Status==HeadPartRecords.LookupStatus.Missing&&
              db.LookupHeadPart(full+"|000804","fixture").Status==HeadPartRecords.LookupStatus.WrongType,"deleted, absent and wrong record type");
        Check(db.LookupHeadPart(inactive+"|000800","fixture").Status==HeadPartRecords.LookupStatus.Inactive&&
              db.LookupHeadPart("Missing.esp|000800","fixture").Status==HeadPartRecords.LookupStatus.PluginMissing&&
              db.LookupHeadPart(requires+"|000800","fixture").Status==HeadPartRecords.LookupStatus.MasterUnavailable&&
              db.LookupHeadPart(broken+"|000800","fixture").Status==HeadPartRecords.LookupStatus.ReadFailed,"inactive, absent, broken and unavailable master");
        using(var overlay=SkyrimMod.CreateFromBinaryOverlay(Path.Combine(data,patch),SkyrimRelease.SkyrimSE))
            foreach(var part in overlay.HeadParts)
            {
                string key=$"{part.FormKey.ModKey.FileName}|{part.FormKey.ID:X6}";
                var own=db.Get(key);
                Check(own!=null&&own.Text("EDID")==part.EditorID&&(own.Flags&0x20)==((uint)part.MajorRecordFlagsRaw&0x20),"Mutagen override "+key);
            }

        var slot=Path.Combine(root,"legacy.jslot");
        void Save(object[] parts)=>File.WriteAllText(slot,JsonSerializer.Serialize(new
        {
            version=new{formatVersion=3,signature=1163086675u},
            mods=new[]{new{index=0xfe0a6,name=light},new{index=7,name=full}},
            headParts=parts
        }));
        Save([new{formId=0xfe0a6800u}]);
        var legacy=RaceMenuImport.Load(slot,data);
        Check(legacy.Scene.Parts.Any(part=>part.HeadPartId==light+"|000800"),"legacy FE formId together with saved mods table imports mesh");
        Save([new{formIdentifier=light+"|0A7800",formId=0x070a6800u}]);
        Check(RaceMenuImport.Load(slot,data).Scene.Parts.Any(part=>part.HeadPartId==light+"|000800"),"named ID takes precedence over conflicting runtime ID");
        Save([new{formIdentifier=light+"|0A68FF",formId=0xfe0a6800u}]);
        Check(RaceMenuImport.Load(slot,data).Scene.Parts.Count==0,"unresolved named ID does not fall back to formId");
        Save([new{formIdentifier=full+"|0A7800"}]);
        Check(RaceMenuImport.Load(slot,data).Scene.Parts.Any(part=>part.HeadPartId==full+"|0A7800"),"ordinary ESP named ID imports exact mesh");

        if(args.Length>=4)
        {
            string actual=args[2],game=args[3];
            string realRoot=Path.Combine(root,"real");
            Directory.CreateDirectory(realRoot);
            string name=Path.GetFileName(actual);
            File.Copy(actual,Path.Combine(realRoot,name),true);
            foreach(var folder in new[]{game,Path.GetDirectoryName(actual)!})
                foreach(string file in Directory.EnumerateFiles(folder).Where(path=>Path.GetExtension(path).ToLowerInvariant() is ".esm" or ".esl"))
                    File.Copy(file,Path.Combine(realRoot,Path.GetFileName(file)),true);
            var realDb=new HeadPartRecords(new GameResources(realRoot));
            realDb.Load(name);
            using var overlay=SkyrimMod.CreateFromBinaryOverlay(actual,SkyrimRelease.SkyrimSE);
            Check((HeaderFlags(actual)&0x200)!=0&&((uint)overlay.ModHeader.Flags&0x200)!=0,"real ESL flag agrees with Mutagen: "+name);
            var sample=overlay.HeadParts.Where(part=>part.FormKey.ModKey.FileName.ToString().Equals(name,StringComparison.OrdinalIgnoreCase)).Take(16).ToArray();
            Check(sample.Length>0,"real fixture contains owned HDPT");
            foreach(var part in sample)
            {
                string key=$"{name}|{part.FormKey.ID:X6}";
                string packed=$"{name}|{0x0a6000|part.FormKey.ID:X6}";
                var record=realDb.Get(key);
                Check(ResolvePreset(realDb,packed,null)==key&&record!=null&&record.Text("EDID")==part.EditorID&&
                      record.Text("MODL")==part.Model?.File.GivenPath.ToString()&&
                      (record.Flags&0x20)==((uint)part.MajorRecordFlagsRaw&0x20)&&
                      record.Tris().OrderBy(entry=>entry.Key).SequenceEqual(part.Parts
                          .Select(tri=>new KeyValuePair<int,string>((int)tri.PartType.GetValueOrDefault(),tri.FileName?.GivenPath.ToString()??""))
                          .OrderBy(entry=>entry.Key))&&
                      record.Fields.Where(field=>field.type=="HNAM"&&field.data.Length==4)
                          .Select(field=>realDb.Reference(record.Source,BitConverter.ToUInt32(field.data)))
                          .SequenceEqual(part.ExtraParts.Select(extra=>$"{extra.FormKey.ModKey.FileName}|{extra.FormKey.ID:X6}"),StringComparer.OrdinalIgnoreCase),
                      $"real Mutagen HDPT {key} ({part.EditorID}) / {record?.Text("MODL")}");
            }
            string realKey=$"{name}|{sample[0].FormKey.ID:X6}";
            string rawA=$"{name}|{0x0a6000|sample[0].FormKey.ID:X6}";
            string rawB=$"{name}|{0x0a7000|sample[0].FormKey.ID:X6}";
            Check(realDb.Get(rawA)==null&&realDb.Get(rawB)==null&&realDb.Get(realKey)!=null,"real plugin reproduces the pre-fix literal-key miss");
            foreach(string packed in new[]{rawA,rawB})
            {
                Save([new{formIdentifier=packed}]);
                var result=RaceMenuImport.Load(slot,Path.GetDirectoryName(actual)!);
                Check(result.Scene.Parts.Any(part=>part.HeadPartId==realKey&&part.Diffuse!=null),
                    "real mod resolves packed ID and loads NIF/DDS input "+packed);
            }
            using var vanilla=SkyrimMod.CreateFromBinaryOverlay(Path.Combine(game,"Skyrim.esm"),SkyrimRelease.SkyrimSE);
            var stock=new HeadPartRecords(new GameResources(game));
            stock.Load("Skyrim.esm");
            var stockParts=vanilla.HeadParts.Take(8).ToArray();
            Check(stockParts.Length==8&&stockParts.All(part=>stock.Get($"{part.FormKey.ModKey.FileName}|{part.FormKey.ID:X6}")?.Text("EDID")==part.EditorID),
                "vanilla Skyrim.esm HeadParts agree with Mutagen");
        }
        Console.WriteLine($"{checks} checks passed");
    }

    static string ResolvePreset(HeadPartRecords db,string id,bool? savedLight)=>
        (string)typeof(HeadPartRecords).GetMethod("ResolvePresetIdentifier",BindingFlags.NonPublic|BindingFlags.Instance)!
            .Invoke(db,[id,savedLight,new List<string>()])!;

    static (string,uint,uint,byte[]) Hdpt(uint id,string edid,string model,uint flags=0,uint extra=0)=>
        ("HDPT",id,flags,Fields([("EDID",Utf8(edid)),("MODL",Utf8(model)),("PNAM",BitConverter.GetBytes(1)),
            ..extra==0?Array.Empty<(string,byte[])>():new[]{("HNAM",BitConverter.GetBytes(extra))}]));
    static byte[] Utf8(string text)=>Encoding.UTF8.GetBytes(text+"\0");

    static byte[] Fields(IEnumerable<(string Tag,byte[] Data)> fields)
    {
        using var stream=new MemoryStream();
        using var writer=new BinaryWriter(stream);
        foreach(var (tag,data) in fields)
        {writer.Write(Encoding.ASCII.GetBytes(tag));writer.Write((ushort)data.Length);writer.Write(data);}
        return stream.ToArray();
    }

    static void WritePlugin(string root,string file,uint flags,string[] masters,(string,uint,uint,byte[])[] records)
    {
        using var stream=File.Create(Path.Combine(root,file));
        using var writer=new BinaryWriter(stream);
        var header=new List<(string,byte[])>{("HEDR",[..BitConverter.GetBytes(1.7f),..BitConverter.GetBytes(records.Length),..BitConverter.GetBytes(0x805)])};
        foreach(string master in masters){header.Add(("MAST",Utf8(master)));header.Add(("DATA",new byte[8]));}
        void Record(BinaryWriter target,string type,uint id,uint recordFlags,byte[] data)
        {
            target.Write(Encoding.ASCII.GetBytes(type));target.Write(data.Length);target.Write(recordFlags);
            target.Write(id);target.Write(0);target.Write((ushort)44);target.Write((ushort)0);target.Write(data);
        }
        Record(writer,"TES4",0,flags,Fields(header));
        foreach(var group in records.GroupBy(record=>record.Item1))
        {
            using var memory=new MemoryStream();
            using(var groupWriter=new BinaryWriter(memory,Encoding.ASCII,true))
                foreach(var (kind,id,recordFlags,data) in group)Record(groupWriter,kind,id,recordFlags,data);
            writer.Write("GRUP"u8);writer.Write((int)memory.Length+24);writer.Write(Encoding.ASCII.GetBytes(group.Key));
            writer.Write(0L);writer.Write(0);writer.Write(memory.ToArray());
        }
    }
}
