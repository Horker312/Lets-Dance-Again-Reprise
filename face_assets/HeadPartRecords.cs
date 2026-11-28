using System.Globalization;
using System.IO;
using System.IO.Compression;
using System.Text;

namespace FaceAssets;

// Bounded TES5 reader. File FormIDs index the file's MAST table, even for ESLs.
public sealed class HeadPartRecords(GameResources resources)
{
    const uint EslFlag=0x200, DeletedFlag=0x20, LocalMask=0xffffff, LightMask=0xfff;

    internal Dictionary<string,string[]> PartRoots(IReadOnlyList<Record> records)
    {
        var byId=records.ToLookup(record=>record.Id,StringComparer.OrdinalIgnoreCase);
        // HNAM stores a file-local reference to a declared extra HeadPart.
        HashSet<string> Reachable(IEnumerable<Record> roots)
        {
            var seen=new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            var pending=new Stack<Record>(roots);
            while(pending.TryPop(out var record))
            {
                resources.Context.Cancellation.ThrowIfCancellationRequested();
                if(!seen.Add(record.Id))continue;
                foreach(var field in record.Fields.Where(field=>field.type=="HNAM"&&field.data.Length==4))
                {
                    uint reference=BitConverter.ToUInt32(field.data);
                    if(reference==0)continue;
                    try
                    {
                        foreach(var child in byId[Reference(record.Source,reference)].Where(child=>child.IsExtraPart))pending.Push(child);
                    }
                    catch(Exception error)when(ImportFiles.Expected(error)) { }
                }
            }
            return seen;
        }

        var owners=new Dictionary<string,List<string>>(StringComparer.OrdinalIgnoreCase);
        foreach(var root in records.Where(record=>!record.IsExtraPart))
            foreach(var id in Reachable([root]))
            {
                if(!owners.TryGetValue(id,out var list))owners.Add(id,list=[]);
                if(!list.Contains(root.Id,StringComparer.OrdinalIgnoreCase))list.Add(root.Id);
            }
        return owners.ToDictionary(x=>x.Key,x=>x.Value.ToArray(),StringComparer.OrdinalIgnoreCase);
    }

    internal HashSet<string> HairRecords(IReadOnlyList<Record> records,Dictionary<string,string[]>? membership=null)
    {
        var roots=membership??PartRoots(records);
        var hairRoots=records.Where(r=>!r.IsExtraPart&&r.Number("PNAM")==3).Select(r=>r.Id).ToHashSet(StringComparer.OrdinalIgnoreCase);
        return roots.Where(x=>x.Value.Length>0&&x.Value.All(hairRoots.Contains)).Select(x=>x.Key).ToHashSet(StringComparer.OrdinalIgnoreCase);
    }

    enum LoadStatus { Loading, Loaded, Inactive, Missing, MasterUnavailable, ReadFailed }
    sealed class Plugin
    {
        public required string Name;
        public string? Path;
        public bool? Light;
        public string[] Masters=[];
        public LoadStatus Status;
        public string? Error;
        public List<Record> Records=[];
        public HashSet<uint> InvalidOwnedIds=[];
    }

    public enum LookupStatus { Found, Inactive, PluginMissing, ReadFailed, MasterUnavailable, Missing, WrongType, Deleted }
    public sealed record Lookup(LookupStatus Status, Record? Record, string Detail);
    public sealed class Record
    {
        public bool Generated;
        public string Id="",Source="",Kind="";
        internal string GeneratedExportStem="";
        public uint Flags;
        public List<(string type,byte[] data)> Fields=[];
        // TES5 HDPT DATA: bit 3 Is Extra Part, bit 4 Use Solid Tint (xEdit wbDefinitionsTES5).
        internal bool IsExtraPart=>(Fields.FirstOrDefault(entry=>entry.type=="DATA").data?.FirstOrDefault()&0x08)==0x08;
        public string Text(string tag)=>Encoding.UTF8.GetString(Fields.FirstOrDefault(f=>f.type==tag).data??[]).TrimEnd('\0');
        public bool IsPlayableRace=>Kind=="RACE"&&(Flags&DeletedFlag)==0&&Fields.FirstOrDefault(f=>f.type=="DATA").data is {Length:>=36} data&&(BitConverter.ToUInt32(data,32)&1u)!=0;
        internal bool IsPlayerCreationRace=>IsPlayableRace&&!Id.Equals("Skyrim.esm|000019",StringComparison.OrdinalIgnoreCase);
        public uint Number(string tag)=>Fields.FirstOrDefault(f=>f.type==tag).data is {Length:>=4} b?BitConverter.ToUInt32(b):0;
        public Dictionary<int,string> Tris()
        {
            var result=new Dictionary<int,string>();
            int key=-1;
            foreach(var (type,bytes) in Fields)
                if(type=="NAM0"&&bytes.Length==4)key=(int)BitConverter.ToUInt32(bytes);
                else if(type=="NAM1"&&key>=0)result[key]=Encoding.UTF8.GetString(bytes).TrimEnd('\0');
            return result;
        }
    }

    readonly Dictionary<string,Plugin> plugins=new(StringComparer.OrdinalIgnoreCase);
    readonly Dictionary<string,Record> records=new(StringComparer.OrdinalIgnoreCase);
    readonly Dictionary<string,string?> otherKinds=new(StringComparer.OrdinalIgnoreCase);
    public IEnumerable<string> LoadedPlugins=>plugins.Values.Where(p=>p.Status==LoadStatus.Loaded).Select(p=>p.Name);
    public IEnumerable<Record> Records=>records.Values;

    static string Key(string plugin,uint id)=>$"{plugin}|{id:X6}";
    static (string Plugin,uint Id) Parse(string id)
    {
        var items=id.Split('|');
        if(items.Length!=2||!GameResources.ValidPlugin(items[0])||
           !uint.TryParse(items[1],NumberStyles.AllowHexSpecifier,CultureInfo.InvariantCulture,out uint local)||local>LocalMask)
            throw new InvalidDataException("Invalid formIdentifier: "+id);
        return (items[0],local);
    }

    public static string Canonical(string id)
    {
        var (plugin,local)=Parse(id);
        return Key(plugin,local);
    }

    // RaceMenu FileUtils stores the lower 24 runtime bits in a named identifier.
    // Only the owning plugin's TES4 flag determines which bits are its local ID.
    internal string ResolvePresetIdentifier(string id,bool? savedLight,List<string> notes)
    {
        var (plugin,value)=Parse(id);
        Load(plugin);
        var header=plugins[plugin];
        if(savedLight.HasValue&&header.Light.HasValue&&savedLight!=header.Light)
            throw new InvalidDataException($"Saved runtime FormID disagrees with the TES4 ESL flag: {id}");
        if(header.InvalidOwnedIds.Contains(value))
            throw new InvalidDataException("Preset ID also identifies an invalid on-disk ESL record: "+id);
        uint local=header.Light==true?value&LightMask:value;
        string stable=Key(plugin,local);
        if(local!=value)notes.Add($"Preset FormID normalized: {id} -> {stable}; TES4 ESL=true.");
        return stable;
    }

    public string Reference(string plugin,uint id)
    {
        if(!plugins.TryGetValue(plugin,out var context)||context.Status is not (LoadStatus.Loaded or LoadStatus.Loading))
            throw new InvalidDataException("Plugin header not loaded: "+plugin);
        return FileKey(context,id);
    }

    string FileKey(Plugin context,uint id)
    {
        uint index=id>>24;
        if(index>context.Masters.Length)
            throw new InvalidDataException($"Invalid file master index {index:X2}: {context.Name} / {id:X8}");
        string owner=index==context.Masters.Length?context.Name:context.Masters[(int)index];
        uint local=id&LocalMask;
        if(plugins.TryGetValue(owner,out var metadata)&&metadata.Light==true&&local>LightMask)
            throw new InvalidDataException($"Out-of-range on-disk ESL FormID: {context.Name} / {id:X8} -> {Key(owner,local)}");
        return Key(owner,local);
    }

    public Record? Get(string id)
    {
        var (plugin,local)=Parse(id);
        Load(plugin);
        return records.GetValueOrDefault(Key(plugin,local));
    }

    internal Record[] ResolveFaceRaces(Record head)
    {
        uint raceList=head.Number("RNAM");
        if(raceList==0)return [];
        var list=Get(Reference(head.Source,raceList));
        if(list==null||list.Kind!="FLST"||(list.Flags&DeletedFlag)!=0)return [];
        var entries=list.Fields.Where(field=>field.type=="LNAM").Select(field=>field.data).ToArray();
        if(entries.Length is <1 or >64||entries.Any(bytes=>bytes.Length!=4))return [];

        var result=new List<Record>();
        foreach(uint id in entries.Select(bytes=>BitConverter.ToUInt32(bytes)).Distinct())
        {
            try
            {
                if(id==0||Get(Reference(list.Source,id)) is not {Kind:"RACE"} race||
                   (race.Flags&DeletedFlag)!=0||race.Text("EDID").Length==0)
                {resources.Notes.Add($"Invalid race list member: {list.Id} / {id:X8}");continue;}
                result.Add(race);
            }
            catch(Exception error)when(ImportFiles.Expected(error))
            {resources.Notes.Add($"Race list member unavailable: {list.Id} / {id:X8}: {error.Message}");}
        }
        return result.ToArray();
    }

    internal Record[] PlayerRaceCandidates(Record[] candidates,List<string> notes)
    {
        foreach(var race in candidates.Where(r=>!r.IsPlayerCreationRace))
            notes.Add((race.IsPlayableRace?"Engine fallback race excluded from player inference: ":"Non-playable or unverified race excluded from player inference: ")+race.Id+" ("+race.Text("EDID")+")");
        return PreferBaseRaces(candidates.Where(r=>r.IsPlayerCreationRace).ToArray(),notes);
    }

    // A valid-race list is compatibility, not actor identity. Prefer the ordinary
    // race only for inference; never ban a standalone custom or transformed race.
    internal Record[] PreferBaseRaces(Record[] candidates,List<string> notes)
    {
        bool Equal(string a,string b)=>a.Equals(b,StringComparison.OrdinalIgnoreCase);
        bool KnownBeast(string name)=>Equal(name,"WerewolfBeastRace")||Equal(name,"DLC1VampireBeastRace");
        bool HasTransformKeyword(Record race)
        {
            foreach(var field in race.Fields.Where(f=>f.type=="KWDA"))
            {
                if(field.data.Length%4!=0||field.data.Length>4096)continue;
                for(int offset=0;offset<field.data.Length;offset+=4)
                {
                    uint id=BitConverter.ToUInt32(field.data,offset);
                    if(id==0)continue;
                    try
                    {
                        if(Get(Reference(race.Source,id)) is {Kind:"KYWD"} keyword&&(keyword.Flags&DeletedFlag)==0&&
                           (Equal(keyword.Text("EDID"),"Vampire")||Equal(keyword.Text("EDID"),"ActorTypeWerewolf")))return true;
                    }
                    catch(Exception error)when(ImportFiles.Expected(error))
                    {notes.Add($"Race keyword unavailable: {race.Id} / {id:X8}: {error.Message}");}
                }
            }
            return false;
        }
        var marked=candidates.ToDictionary(r=>r,r=>HasTransformKeyword(r));
        bool NamedVariant(string name,string basis)=>
            new[]{"Vampire","Werewolf","VampireLord"}.Any(suffix=>Equal(name,basis+suffix)||
                (basis.EndsWith("Race",StringComparison.OrdinalIgnoreCase)&&Equal(name,basis[..^4]+suffix+"Race")));
        bool IsNamedPair(Record candidate,Record basis)
        {
            if(candidate==basis||!NamedVariant(candidate.Text("EDID"),basis.Text("EDID"))||
               marked[basis]||KnownBeast(basis.Text("EDID")))return false;
            if(Equal(candidate.Id.Split('|')[0],basis.Id.Split('|')[0])||marked[candidate])return true;
            try
            {
                uint morph=candidate.Number("NAM8");
                return morph!=0&&Equal(Reference(candidate.Source,morph),basis.Id);
            }
            catch(Exception error)when(ImportFiles.Expected(error))
            {notes.Add("Race variant relationship unavailable: "+candidate.Id+" / "+error.Message);return false;}
        }
        var excluded=candidates.Where(r=>KnownBeast(r.Text("EDID"))||
            candidates.Any(b=>IsNamedPair(r,b))).ToHashSet();
        // A nonstandard transformation name can be inferred with both an actual
        // transformation keyword and a direct link to a normal race in this list.
        foreach(var race in candidates.Where(r=>marked[r]&&!excluded.Contains(r)))
        {
            try
            {
                uint morph=race.Number("NAM8");
                if(morph!=0&&candidates.Any(b=>b!=race&&!marked[b]&&!excluded.Contains(b)&&
                    Equal(b.Id,Reference(race.Source,morph))&&Equal(b.Id.Split('|')[0],race.Id.Split('|')[0])))
                    excluded.Add(race);
            }
            catch(Exception error)when(ImportFiles.Expected(error))
            {notes.Add("Race variant relationship unavailable: "+race.Id+" / "+error.Message);}
        }
        var ordinary=candidates.Where(r=>!excluded.Contains(r)).ToArray();
        if(ordinary.Length==0)return candidates;
        foreach(var race in excluded)notes.Add("Race transformation variant excluded from base-race inference: "+race.Id+" ("+race.Text("EDID")+")");
        return ordinary;
    }

    internal string? ResolveMorphRace(Record race)
    {
        var visited=new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        while(visited.Count<16&&visited.Add(race.Id))
        {
            uint source=race.Number("NAM8");
            if(source==0)return race.Text("EDID") is {Length:>0} name?name:null;
            if(Get(Reference(race.Source,source)) is not {Kind:"RACE"} next||(next.Flags&DeletedFlag)!=0)return null;
            race=next;
        }
        return null;
    }

    // TES5 RACE head data uses NAM0 + MNAM/FNAM followed by indexed HEAD entries.
    // RACE also contains earlier MNAM/FNAM blocks for skeleton and body models.
    internal (string[] HeadParts,string? FaceTexture) ReadRaceDefaultHead(Record race,string gender)
    {
        string marker=gender=="male"?"MNAM":"FNAM";
        string textureTag=gender=="male"?"DFTM":"DFTF";
        var ids=new List<string>();
        string? texture=null;
        bool headMarker=false, current=false, seen=false;
        foreach(var (tag,data) in race.Fields)
        {
            if(tag=="NAM0"&&data.Length==0){headMarker=true;current=false;continue;}
            if(tag is "MNAM" or "FNAM")
            {
                current=headMarker&&tag==marker&&data.Length==0;
                headMarker=false;
                if(current&&seen)return ([],null);
                seen|=current;
                continue;
            }
            headMarker=false;
            if(!current||data.Length!=4||tag!="HEAD"&&tag!=textureTag)continue;
            uint id=BitConverter.ToUInt32(data);
            if(id==0)continue;
            var stable=Reference(race.Source,id);
            if(tag=="HEAD")
            {
                if(ids.Count>=64)throw new InvalidDataException("Race default HeadPart budget.");
                ids.Add(stable);
            }
            else texture=stable;
        }
        return (ids.Distinct(StringComparer.OrdinalIgnoreCase).ToArray(),texture);
    }

    public Lookup LookupHeadPart(string stable,string original)
    {
        var (name,local)=Parse(stable);
        Load(name);
        var plugin=plugins[name];
        string context=$"Preset identifier: {original}; resolved ID: {local:X6}; plugin: {name}; TES4 ESL: {plugin.Light?.ToString()??"unknown"}";
        var fault=plugin.Status switch
        {
            LoadStatus.Inactive=>LookupStatus.Inactive, LoadStatus.Missing=>LookupStatus.PluginMissing,
            LoadStatus.MasterUnavailable=>LookupStatus.MasterUnavailable,
            LoadStatus.ReadFailed or LoadStatus.Loading=>LookupStatus.ReadFailed, _=>LookupStatus.Found
        };
        if(fault!=LookupStatus.Found)return new(fault,null,$"{context}; {fault}: {plugin.Error}");
        if(records.TryGetValue(stable,out var record))
        {
            var status=record.Kind!="HDPT"?LookupStatus.WrongType:
                (record.Flags&DeletedFlag)!=0?LookupStatus.Deleted:LookupStatus.Found;
            return new(status,record,$"{context}; {status}; winning record: {record.Source} / {record.Kind}");
        }
        if(!otherKinds.TryGetValue(stable,out var kind))
        {
            kind=ProbeOtherKind(plugin,stable);
            otherKinds.Add(stable,kind);
        }
        return kind==null?new(LookupStatus.Missing,null,context+"; no HDPT record in the resolved load order"):
            new(LookupStatus.WrongType,null,$"{context}; record type: {kind}");
    }

    public void Load(string plugin)
    {
        if(plugins.TryGetValue(plugin,out var prior))
        {
            if(prior.Status==LoadStatus.Loading)throw new InvalidDataException("Cyclic plugin master dependency: "+plugin);
            return;
        }
        var item=new Plugin{Name=plugin};
        plugins.Add(plugin,item);
        try{LoadCore(item);}
        catch(OperationCanceledException){plugins.Remove(plugin);throw;}
        catch(Exception error) when(ImportFiles.Expected(error))
        {
            item.Status=LoadStatus.ReadFailed;
            item.Error=error.Message;
        }
        if(item.Status!=LoadStatus.Loaded)resources.Notes.Add($"Plugin record scan: {plugin}: {item.Status}: {item.Error}");
    }

    void LoadCore(Plugin item)
    {
        resources.Context.Cancellation.ThrowIfCancellationRequested();
        try{_ = File.GetAttributes(resources.PathFor(item.Name));}
        catch(IOException error)when(error is FileNotFoundException or DirectoryNotFoundException)
        {item.Status=LoadStatus.Missing;item.Error="Plugin file not visible in Data";return;}
        if(!resources.AllowsPlugin(item.Name))
        {item.Status=LoadStatus.Inactive;item.Error="Plugin omitted from the active list";return;}
        item.Path=resources.Find(item.Name)??throw new IOException("Plugin could not be opened");
        using var input=File.OpenRead(item.Path);
        using var reader=new BinaryReader(input);
        if(input.Length>2L*1024*1024*1024)throw new InvalidDataException("Plugin size exceeds 2 GiB");
        var header=ReadFrame(reader,input.Length);
        if(header.Kind!="TES4"||header.Id!=0)throw new InvalidDataException("Expected a TES4 header");
        var fields=ReadFields(reader,header);
        item.Light=(header.Flags&EslFlag)!=0;
        item.Masters=fields.Where(f=>f.type=="MAST").Select(f=>Encoding.UTF8.GetString(f.data).TrimEnd('\0')).ToArray();
        if(item.Masters.Length>253||item.Masters.Any(m=>!GameResources.ValidPlugin(m))||
           item.Masters.Distinct(StringComparer.OrdinalIgnoreCase).Count()!=item.Masters.Length)
            throw new InvalidDataException("Invalid plugin master list");
        foreach(string master in item.Masters)
        {
            Load(master);
            var dependency=plugins[master];
            if(dependency.Status==LoadStatus.Loaded)continue;
            string detail=$"{master} ({dependency.Status})";
            if(resources.PluginOrderVerified||dependency.Status is LoadStatus.ReadFailed or LoadStatus.MasterUnavailable)
            {item.Status=LoadStatus.MasterUnavailable;item.Error=detail;return;}
            resources.Notes.Add($"Unresolved master in standalone view: {item.Name} -> {detail}");
        }
        var staged=new Dictionary<string,Record>(StringComparer.OrdinalIgnoreCase);
        Walk(reader,input.Length,true,frame=>
        {
            if(staged.Count>=100000)throw new InvalidDataException("Plugin record budget");
            string key;
            try{key=FileKey(item,frame.Id);}
            catch(InvalidDataException error)
            {
                uint local=frame.Id&LocalMask;
                if(item.Light==true&&frame.Id>>24==item.Masters.Length&&local>LightMask)
                    item.InvalidOwnedIds.Add(local);
                resources.Notes.Add(error.Message);
                return false;
            }
            if(!staged.TryAdd(key,new Record{Id=key,Kind=frame.Kind,Flags=frame.Flags,Source=item.Name,Fields=ReadFields(reader,frame,frame.Kind=="RACE"?RaceFields:frame.Kind=="FLST"?FormListFields:frame.Kind=="KYWD"?KeywordFields:null)}))
                throw new InvalidDataException("Duplicate file record identity: "+key);
            return false;
        });
        // A failed scan never partially replaces an already loaded master.
        item.Records=staged.Values.ToList();
        item.Status=LoadStatus.Loaded;
        foreach(var record in item.Records)records[record.Id]=record;
    }

    public void Overrides(IEnumerable<string> order)
    {
        var selected=order.Distinct(StringComparer.OrdinalIgnoreCase).ToArray();
        foreach(var plugin in selected)Load(plugin);
        foreach(var plugin in selected)
            if(plugins[plugin].Status==LoadStatus.Loaded)
                foreach(var record in plugins[plugin].Records)records[record.Id]=record;
    }

    string? ProbeOtherKind(Plugin plugin,string key)
    {
        try
        {
            using var stream=File.OpenRead(plugin.Path!);
            using var reader=new BinaryReader(stream);
            stream.Position=ReadFrame(reader,stream.Length).End;
            string? kind=null;
            Walk(reader,stream.Length,false,frame=>
            {
                if(frame.Kind is "HDPT" or "TXST" or "RACE" or "FLST" or "KYWD")return false;
                try{if(!FileKey(plugin,frame.Id).Equals(key,StringComparison.OrdinalIgnoreCase))return false;}
                catch(InvalidDataException){return false;}
                kind=frame.Kind;
                return true;
            });
            return kind;
        }
        catch(Exception error) when(ImportFiles.Expected(error))
        {resources.Notes.Add($"Record kind probe: {key}: {error.Message}");return null;}
    }

    readonly record struct Frame(string Kind,uint Flags,uint Id,long End,int Bytes);
    static Frame ReadFrame(BinaryReader reader,long end)
    {
        var stream=reader.BaseStream;
        long start=stream.Position;
        if(end-start<24)throw new InvalidDataException("Truncated plugin header");
        string kind=Encoding.ASCII.GetString(reader.ReadBytes(4));
        uint size=reader.ReadUInt32(),flags=reader.ReadUInt32(),id=reader.ReadUInt32();
        stream.Position=start+24;
        long finish=kind=="GRUP"?start+size:start+24+size;
        if(finish<stream.Position||finish>end)throw new InvalidDataException("Plugin record/group bounds");
        return new(kind,flags,id,finish,checked((int)(finish-stream.Position)));
    }

    bool Walk(BinaryReader reader,long end,bool faceOnly,Func<Frame,bool> visit)
    {
        int frames=0;
        return Scan(reader,end,faceOnly,visit,0,ref frames);
    }

    bool Scan(BinaryReader reader,long end,bool faceOnly,Func<Frame,bool> visit,int depth,ref int frames)
    {
        if(depth>32)throw new InvalidDataException("Plugin group depth");
        var stream=reader.BaseStream;
        while(stream.Position<end)
        {
            resources.Context.Cancellation.ThrowIfCancellationRequested();
            if(++frames>2_000_000)throw new InvalidDataException("Plugin header scan budget exceeded");
            var frame=ReadFrame(reader,end);
            if(frame.Kind=="GRUP")
            {
                // GRUP flags and id are its label and group kind.
                if(!faceOnly||frame.Id!=0||frame.Flags is 0x54504448 or 0x54535854 or 0x45434152 or 0x54534C46)
                    if(Scan(reader,frame.End,faceOnly,visit,depth+1,ref frames))return true;
            }
            else if((!faceOnly||frame.Kind is "HDPT" or "TXST" or "RACE" or "FLST" or "KYWD")&&visit(frame))return true;
            stream.Position=frame.End;
        }
        return false;
    }

    static readonly HashSet<string> RaceFields=["DATA","EDID","NAM0","MNAM","FNAM","HEAD","DFTM","DFTF","NAM8","KWDA"];
    static readonly HashSet<string> KeywordFields=["EDID"];
    static readonly HashSet<string> FormListFields=["LNAM"];

    static List<(string type,byte[] data)> ReadFields(BinaryReader reader,Frame frame,HashSet<string>? keep=null)
    {
        if(frame.Bytes>8*1024*1024)throw new InvalidDataException("Plugin record budget");
        byte[] bytes=reader.ReadBytes(frame.Bytes);
        if(bytes.Length!=frame.Bytes)throw new EndOfStreamException();
        if((frame.Flags&0x40000)!=0)
        {
            if(bytes.Length<4)throw new InvalidDataException("Compressed record header");
            int size=BitConverter.ToInt32(bytes);
            if(size<0||size>16*1024*1024)throw new InvalidDataException("Expanded record budget");
            using var z=new ZLibStream(new MemoryStream(bytes,4,bytes.Length-4),CompressionMode.Decompress);
            var expanded=new byte[size];
            z.ReadExactly(expanded);
            if(z.ReadByte()!=-1)throw new InvalidDataException("Expanded record size");
            bytes=expanded;
        }
        var fields=new List<(string,byte[])>();
        using var data=new BinaryReader(new MemoryStream(bytes));
        uint extended=0;
        while(data.BaseStream.Position<data.BaseStream.Length)
        {
            if(data.BaseStream.Length-data.BaseStream.Position<6)throw new InvalidDataException("Truncated subrecord");
            string tag=Encoding.ASCII.GetString(data.ReadBytes(4));
            uint count=data.ReadUInt16();
            if(tag=="XXXX")
            {
                if(count!=4||extended!=0)throw new InvalidDataException("Invalid XXXX size");
                extended=data.ReadUInt32();
                continue;
            }
            if(extended>0){count=extended;extended=0;}
            if(count>data.BaseStream.Length-data.BaseStream.Position)throw new InvalidDataException("Subrecord bounds");
            if(keep==null||keep.Contains(tag))fields.Add((tag,data.ReadBytes((int)count)));
            else
            {
                if(frame.Kind=="RACE"&&fields.LastOrDefault().Item1=="NAM0")fields.Add(("",[]));
                data.BaseStream.Position+=count;
            }
        }
        if(extended!=0)throw new InvalidDataException("Missing extended subrecord");
        return fields;
    }
}
