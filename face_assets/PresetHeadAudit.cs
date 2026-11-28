using System.Text.Json;
using System.IO;

namespace FaceAssets;

// Inventory, not a claim of successful evaluation. Keep scope exclusions distinct
// from unknown fields and runtime-only data; the actual import reports failures.
internal static class PresetHeadAudit
{
    static readonly Dictionary<string,HashSet<string>> Known=new(StringComparer.Ordinal)
    {
        [""]=new(["actor","bodyMorphs","faceTextures","headParts","modNames","mods","morphs","overrides","skinOverrides","tintInfo","transforms","version"],StringComparer.Ordinal),
        ["actor"]=new(["hairColor","headTexture","weight"],StringComparer.Ordinal),
        ["mods[]"]=new(["index","name"],StringComparer.Ordinal),
        ["faceTextures[]"]=new(["index","texture"],StringComparer.Ordinal),
        ["tintInfo[]"]=new(["color","index","texture"],StringComparer.Ordinal),
        ["headParts[]"]=new(["formId","formIdentifier","type"],StringComparer.Ordinal),
        ["bodyMorphs[]"]=new(["name","keys"],StringComparer.Ordinal),
        ["bodyMorphs[].keys[]"]=new(["key","value"],StringComparer.Ordinal),
        ["morphs"]=new(["custom","default","sculpt","sculptDivisor"],StringComparer.Ordinal),
        ["morphs.custom[]"]=new(["name","value"],StringComparer.Ordinal),
        ["morphs.default"]=new(["morphs","presets"],StringComparer.Ordinal),
        ["morphs.sculpt[]"]=new(["host","vertices","data"],StringComparer.Ordinal),
        ["transforms[]"]=new(["node","firstPerson","keys"],StringComparer.Ordinal),
        ["transforms[].keys[]"]=new(["name","values"],StringComparer.Ordinal),
        ["transforms[].keys[].values[]"]=new(["key","index","type","data"],StringComparer.Ordinal),
        ["overrides[]"]=new(["node","values"],StringComparer.Ordinal),
        ["overrides[].values[]"]=new(["key","index","type","data"],StringComparer.Ordinal),
        ["skinOverrides[]"]=new(["firstPerson","slotMask","values"],StringComparer.Ordinal),
        ["skinOverrides[].values[]"]=new(["key","index","type","data"],StringComparer.Ordinal),
        ["version"]=new(["formatVersion","signature","runtimeVersion","skseVersion"],StringComparer.Ordinal)
    };
    internal static string[] UnknownFields(JsonElement root)
    {
        var unknown=new HashSet<string>(StringComparer.Ordinal);
        void Visit(JsonElement value,string path)
        {
            if(value.ValueKind==JsonValueKind.Array)
            { if(Known.ContainsKey(path+"[]"))foreach(var item in value.EnumerateArray())Visit(item,path+"[]");return; }
            if(value.ValueKind!=JsonValueKind.Object||!Known.TryGetValue(path,out var fields))return;
            foreach(var field in value.EnumerateObject())
            {
                string child=path.Length==0?field.Name:path+"."+field.Name;
                if(!fields.Contains(field.Name)){unknown.Add(child);continue;}
                Visit(field.Value,child);
            }
        }
        Visit(root,"");return unknown.Order(StringComparer.Ordinal).ToArray();
    }
    internal static string[] StructureIssues(JsonElement root)
    {
        var issues=new HashSet<string>(StringComparer.Ordinal);
        var scalarArrays=new HashSet<string>(["modNames","morphs.default.morphs","morphs.default.presets","morphs.sculpt[].data"],StringComparer.Ordinal);
        void Visit(JsonElement value,string path)
        {
            if(value.ValueKind==JsonValueKind.Null)return; // optional nullable JSlot tables exist
            if(Known.ContainsKey(path+"[]"))
            {
                if(value.ValueKind!=JsonValueKind.Array){issues.Add(path+": expected array");return;}
                foreach(var item in value.EnumerateArray())Visit(item,path+"[]");return;
            }
            if(Known.TryGetValue(path,out var fields))
            {
                if(value.ValueKind!=JsonValueKind.Object){issues.Add(path+": expected object");return;}
                foreach(var field in value.EnumerateObject().Where(f=>fields.Contains(f.Name)))
                    Visit(field.Value,path.Length==0?field.Name:path+"."+field.Name);
                return;
            }
            if(scalarArrays.Contains(path))
            {if(value.ValueKind!=JsonValueKind.Array)issues.Add(path+": expected array");return;}
            if(value.ValueKind is JsonValueKind.Object or JsonValueKind.Array)issues.Add(path+": unexpected structured value");
        }
        Visit(root,"");return issues.Order(StringComparer.Ordinal).ToArray();
    }
    internal static string[] NumericKeyIssues(JsonElement root)
    {
        var issues=new HashSet<string>(StringComparer.Ordinal);
        void Visit(JsonElement value,string path)
        {
            if(value.ValueKind==JsonValueKind.Array){foreach(var item in value.EnumerateArray())Visit(item,path+"[]");return;}
            if(value.ValueKind!=JsonValueKind.Object)return;
            if(path is "transforms[].keys[].values[]" or "overrides[].values[]")
            {
                if(!value.TryGetProperty("key",out var key)||key.ValueKind!=JsonValueKind.Number||!key.TryGetInt32(out int code))
                    issues.Add(path+": missing or malformed numeric key");
                else if(path.StartsWith("transforms",StringComparison.Ordinal)?code is not (30 or 31 or 32 or 33 or 40):code is not (0 or 1 or 2 or 3 or 7 or 8 or 9))
                    issues.Add(path+": unrecognized numeric key "+code);
            }
            foreach(var field in value.EnumerateObject())
                if(field.Value.ValueKind is JsonValueKind.Array or JsonValueKind.Object)
                {
                    string child=path.Length==0?field.Name:path+"."+field.Name;
                    if(child.StartsWith("overrides",StringComparison.Ordinal)||child.StartsWith("transforms",StringComparison.Ordinal))Visit(field.Value,child);
                }
        }
        Visit(root,"");return issues.Order(StringComparer.Ordinal).ToArray();
    }
    internal static void Report(JsonElement root,FaceScene scene,GameResources resources,List<string> notes,bool erin,string slot)
    {
        foreach(string key in UnknownFields(root))notes.Add("Preset head compatibility: unrecognized JSON field / "+key);
        foreach(string issue in StructureIssues(root).Concat(NumericKeyIssues(root)))notes.Add("Preset head compatibility inventory (scope/applicability separate): "+issue);
        var body=new Dictionary<string,(int total,int active)>(StringComparer.Ordinal);
        if(root.TryGetProperty("bodyMorphs",out var rows)&&rows.ValueKind==JsonValueKind.Array)
            foreach(var row in rows.EnumerateArray())
            {
                resources.Context.Cancellation.ThrowIfCancellationRequested();
                if(row.ValueKind!=JsonValueKind.Object||!row.TryGetProperty("keys",out var keys)||keys.ValueKind!=JsonValueKind.Array)continue;
                foreach(var key in keys.EnumerateArray())
                {
                    if(key.ValueKind!=JsonValueKind.Object||!key.TryGetProperty("key",out var owner)||owner.ValueKind!=JsonValueKind.String)continue;
                    string name=owner.GetString()!;var count=body.GetValueOrDefault(name);
                    count.total++;if(key.TryGetProperty("value",out var value)&&value.ValueKind==JsonValueKind.Number&&value.TryGetDouble(out double f)&&double.IsFinite(f)&&f!=0)count.active++;
                    body[name]=count;
                }
            }
        foreach(var (owner,count) in body.OrderBy(k=>k.Key,StringComparer.Ordinal))
            notes.Add($"Preset head compatibility: BodyMorph owner={owner}; records={count.total}; nonzero={count.active}; "+
                (owner=="HairPositioner"?"HPOS handler evaluated separately":"not evaluated (no established head BodyTRI binding)"));
        foreach(var group in scene.Parts.Where(p=>p.BodyTriDeclarations.Length>0).GroupBy(p=>p.Source,StringComparer.OrdinalIgnoreCase))
            foreach(string path in group.SelectMany(p=>p.BodyTriDeclarations).Distinct(StringComparer.OrdinalIgnoreCase))
                notes.Add("Preset head compatibility: BODYTRI declaration in head NIF; morph binding requires shape-level verification / "+path+" / "+group.Key);
        if(erin)
        {
            try{
                if(resources.Find($"SKSE/Plugins/ErinRace/Preset/{Path.GetFileNameWithoutExtension(slot)}.ini")==null)
                    notes.Add("Erin companion INI unavailable: runtime-generated selections, complexion and expression state may differ.");
            }catch(Exception error)when(ImportFiles.Expected(error)){notes.Add("Erin companion INI lookup failed: "+error.Message);}
            foreach(var part in scene.Parts.Where(PreviewPartRoles.IsErinExpressionCandidate))
                notes.Add($"Erin runtime expression visibility unresolved: {part.Name}; authored visibility preserved ({part.Visibility}).");
        }
        if(root.TryGetProperty("version",out var version)&&version.ValueKind==JsonValueKind.Object)
            notes.Add("Preset head compatibility: saved version metadata / "+version.GetRawText());
    }
}
