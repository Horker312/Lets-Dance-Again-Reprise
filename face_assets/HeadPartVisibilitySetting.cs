namespace FaceAssets;

internal sealed record HeadPartVisibilitySetting(string Owner,string Name,string Model,int Shape,string? SourceHash)
{
    internal static HeadPartVisibilitySetting From(FaceScene scene,FacePart part)=>new(part.HeadPartId,part.Name,
        part.LogicalModel,part.SourceShapeIndex,scene.SourceHashes.GetValueOrDefault(part.Source));
    internal static void Restore(FaceScene scene,IEnumerable<HeadPartVisibilitySetting> settings)
    {
        foreach(var setting in settings.Distinct())
        {
            var candidates=scene.Parts.Where(p=>p.VisibleInPreview&&!p.HeadPartOwnershipUnresolved&&
                p.HeadPartId.Length>0&&p.HeadPartId.Equals(setting.Owner,StringComparison.OrdinalIgnoreCase)&&
                p.Name==setting.Name&&p.LogicalModel.Equals(setting.Model,StringComparison.OrdinalIgnoreCase)&&
                p.SourceShapeIndex==setting.Shape&&setting.SourceHash!=null&&
                scene.SourceHashes.GetValueOrDefault(p.Source)==setting.SourceHash).Take(2).ToArray();
            if(candidates.Length==1)candidates[0].UserPreviewHidden=true;
            else {scene.DeferredHeadPartVisibility.Add(setting);scene.Warnings.Add("HeadPart visibility reconnect deferred: "+setting.Name);}
        }
    }
}
