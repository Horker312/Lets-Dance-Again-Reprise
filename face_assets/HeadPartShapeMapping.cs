namespace FaceAssets;

public static class HeadPartShapeMapping
{
    // Resolve each independent exact-name edge, not an all-or-nothing group.
    // A duplicate record ID, EditorID or shape name is never assigned by order.
    public static Dictionary<string,FacePart> ExactNames(IReadOnlyList<(string Id,string EditorId)> records,IReadOnlyList<FacePart> parts)
    {
        var comparer=StringComparer.OrdinalIgnoreCase;
        var result=new Dictionary<string,FacePart>(comparer);
        foreach(var record in records)
        {
            if(string.IsNullOrWhiteSpace(record.Id)||string.IsNullOrWhiteSpace(record.EditorId)||
               records.Count(r=>comparer.Equals(r.Id,record.Id))!=1||
               records.Count(r=>comparer.Equals(r.EditorId,record.EditorId))!=1)continue;
            var candidates=parts.Where(p=>comparer.Equals(p.Name,record.EditorId)).Take(2).ToArray();
            if(candidates.Length==1)result.Add(record.Id,candidates[0]);
        }
        return result;
    }
    // Exact unique ancestor names are independent ownership evidence for a
    // multi-shape HeadPart. Never resolve conflicting shape/ancestor evidence by order.
    internal static Dictionary<string,FacePart[]> ProvenGroups(IReadOnlyList<(string Id,string EditorId)> records,IReadOnlyList<FacePart> parts)
    {
        var comparer=StringComparer.OrdinalIgnoreCase;
        var eligible=records.Where(r=>!string.IsNullOrWhiteSpace(r.Id)&&!string.IsNullOrWhiteSpace(r.EditorId)&&
            records.Count(x=>comparer.Equals(x.Id,r.Id))==1&&records.Count(x=>comparer.Equals(x.EditorId,r.EditorId))==1).ToArray();
        var exact=ExactNames(records,parts);
        var result=new Dictionary<string,List<FacePart>>(comparer);
        foreach(var part in parts)
        {
            var candidates=eligible.Where(r=>(exact.TryGetValue(r.Id,out var shape)&&ReferenceEquals(shape,part))||
                part.OwnerAncestorNames.Contains(r.EditorId,StringComparer.Ordinal)).ToArray();
            if(candidates.Length!=1)continue;
            if(!result.TryGetValue(candidates[0].Id,out var group))result.Add(candidates[0].Id,group=[]);
            group.Add(part);
        }
        return result.ToDictionary(kv=>kv.Key,kv=>kv.Value.ToArray(),comparer);
    }
}
