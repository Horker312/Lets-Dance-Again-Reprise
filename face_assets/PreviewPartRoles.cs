namespace FaceAssets;

public enum PreviewPartRole { Face, Eye, Lash, Brow, Hair, Mouth, Other, Auxiliary, EyeLens, EyeShadow, ExpressionAuxiliary }

public static class PreviewPartRoles
{
    // Rendering/diagnostic role is not a replacement for TES5 HDPT ownership.
    // Prefer evidence from the actual shape; an HDPT may contain eye and lash shapes.
    internal static bool IsErinExpressionCandidate(FacePart p)
    {
        bool Has(string value,string word)=>value.Contains(word,StringComparison.OrdinalIgnoreCase);
        bool erin=p.HeadPartId.StartsWith("ErinRace.esm|",StringComparison.OrdinalIgnoreCase)||Has(p.LogicalModel,"Erin");
        return erin&&(Has(p.Name,"EmoEyes")||Has(p.Name,"Erinicon")||Has(p.Name,"MaskFullFace"));
    }
    public static bool IsEyeAssemblyPart(FacePart p)=>Classify(p) is PreviewPartRole.Eye or PreviewPartRole.EyeLens or PreviewPartRole.EyeShadow;
    public static PreviewPartRole Anatomy(FacePart p)=>Classify(p) switch
    {
        PreviewPartRole.EyeLens or PreviewPartRole.EyeShadow=>PreviewPartRole.Eye,
        PreviewPartRole.ExpressionAuxiliary=>PreviewPartRole.Other,
        var role=>role
    };
    public static PreviewPartRole Classify(FacePart p)
    {
        if(!p.VisibleInPreview)return PreviewPartRole.Auxiliary;
        bool Has(string value,string word)=>value.Contains(word,StringComparison.OrdinalIgnoreCase);
        // Shape roles are presentation hints only; never change the HDPT owner,
        // shader, authored visibility or skin binding based on a filename.
        if(IsErinExpressionCandidate(p))return PreviewPartRole.ExpressionAuxiliary;
        if(Has(p.Name,"lash"))return PreviewPartRole.Lash;
        if(Has(p.Name,"EyesFemaleShadows")||Has(p.Name,"EyeShadow"))return PreviewPartRole.EyeShadow;
        if(Has(p.Name,"LensFemale")||Has(p.Name,"EyesFemaleOuter")||Has(p.Name,"EyeLens"))return PreviewPartRole.EyeLens;
        if(p.HeadPartType==1||p.Lighting.Type==4)return PreviewPartRole.Face;
        if(Has(p.Name,"brow"))return PreviewPartRole.Brow;
        if(p.HeadPartType==6)return PreviewPartRole.Brow;
        if(p.HeadPartType==2||p.Lighting.Type==16||
            (p.HeadPartType==uint.MaxValue && p.Lighting.Type==1 &&
             (p.Name.StartsWith("EyesMale",StringComparison.OrdinalIgnoreCase)||
              p.Name.StartsWith("EyesFemale",StringComparison.OrdinalIgnoreCase)||
              p.Name.StartsWith("MaleEyes",StringComparison.OrdinalIgnoreCase)||
              p.Name.StartsWith("FemaleEyes",StringComparison.OrdinalIgnoreCase))))
        {
            // "EyesFemaleV2" with an eyelash HDPT is still ambiguous; do not
            // silently change its diffuse or ownership based on the HDPT name.
            return PreviewPartRole.Eye;
        }
        if(!p.IsPreviewHair&&(Has(p.DeclaredEditorId,"lash")||Has(p.LogicalModel,"eyelash")))return PreviewPartRole.Lash;
        if(!p.IsPreviewHair&&(Has(p.DeclaredEditorId,"brow")||Has(p.LogicalModel,"brow")))return PreviewPartRole.Brow;
        if(p.IsPreviewHair)return PreviewPartRole.Hair;
        if(Has(p.Name,"mouth"))return PreviewPartRole.Mouth;
        return PreviewPartRole.Other;
    }
}
