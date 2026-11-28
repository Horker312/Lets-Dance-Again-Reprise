using System.IO;

namespace FaceAssets;

// Erin's companion preset stores a complexion filename; its [Head] paths are
// relative to textures/actors/Erin. Resolve both files through the current Data view.
internal static class ErinComplexion
{
    public static Dictionary<int,string> Read(string slot,string gender,GameResources resources,List<string> notes)
    {
        var result=new Dictionary<int,string>();
        if(gender is not ("female" or "male"))return result;
        try
        {
            var stem=Path.GetFileNameWithoutExtension(slot);
            var preset=resources.Find($"SKSE/Plugins/ErinRace/Preset/{stem}.ini");
            if(preset==null)return result;
            var ids=Lines(preset).Select(Pair).Where(pair=>pair.Key.Equals("SkinID",StringComparison.OrdinalIgnoreCase))
                .Select(pair=>pair.Value).Distinct(StringComparer.OrdinalIgnoreCase).Take(2).ToArray();
            if(ids.Length!=1||ids[0].Equals("Default",StringComparison.OrdinalIgnoreCase))return result;
            var id=ids[0];
            if(Path.GetFileName(id)!=id||!id.EndsWith(".ec",StringComparison.OrdinalIgnoreCase))
                throw new InvalidDataException("Invalid Erin SkinID.");
            var file=resources.Find($"SKSE/Plugins/ErinRace/Complexion/{gender}/{id}");
            if(file==null){notes.Add("Erin complexion definition missing: "+id);return result;}
            bool head=false;
            foreach(var line in Lines(file))
            {
                if(line.StartsWith('[')){head=line.Equals("[Head]",StringComparison.OrdinalIgnoreCase);continue;}
                if(!head)continue;
                var (key,value)=Pair(line);
                int index=key.ToLowerInvariant() switch {"diffuse"=>0,"normal"=>1,"detail"=>3,"specular"=>7,_=>-1};
                if(index<0||!value.EndsWith(".dds",StringComparison.OrdinalIgnoreCase))continue;
                string path=value.Replace('\\','/');
                if(!path.StartsWith("textures/",StringComparison.OrdinalIgnoreCase)&&
                   !path.StartsWith("actors/Erin/",StringComparison.OrdinalIgnoreCase))
                    path="actors/Erin/"+path;
                resources.PathFor(path.StartsWith("textures/",StringComparison.OrdinalIgnoreCase)?path:"textures/"+path);
                result[index]=path;
            }
            notes.Add("Erin complexion: "+id+" from "+preset);
        }
        catch(Exception error)when(ImportFiles.Expected(error)){notes.Add("Erin complexion skipped: "+error.Message);result.Clear();}
        return result;
    }

    static IEnumerable<string> Lines(string path)
    {
        if(new FileInfo(path).Length>256*1024)throw new InvalidDataException("Erin configuration exceeds read budget.");
        return File.ReadLines(path).Select(line=>line.Split(';',2)[0].Trim());
    }
    static (string Key,string Value) Pair(string line)
    {
        int at=line.IndexOf('=');
        return at>0?(line[..at].Trim(),line[(at+1)..].Trim()):("","");
    }
}
