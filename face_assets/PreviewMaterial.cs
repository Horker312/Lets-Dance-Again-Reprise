using System.Numerics;
using NiflySharp.Blocks;

namespace FaceAssets;

public sealed record PreviewMaterial(int Type, uint Flags, uint Flags2, Vector3 SpecularColor,
    float SpecularStrength, float Glossiness, Vector3 HairTint, Vector2 UvOffset, Vector2 UvScale)
{
    public static readonly PreviewMaterial Default = new(0, 0, 16, Vector3.One, 0, 30, Vector3.One, Vector2.Zero, Vector2.One);
    public bool HasAuthoredDepth { get; init; }
    public bool ZBufferTest => (Flags & 0x80000000u) != 0;
    public bool ZBufferWrite => (Flags2 & 1u) != 0;
    public bool DoubleSided => (Flags2 & 16) != 0;
    public bool ModelSpaceNormals => (Flags & (1 << 12)) != 0;
    public bool UsesEyeEnvironment => Type==16&&(Flags&(1u<<17))!=0;
    public bool UsesGenericEnvironment => Type is 1 or 16 && (Flags & (1u << 7)) != 0;
    public bool UsesEnvironment => UsesEyeEnvironment || UsesGenericEnvironment;
    // Eye shader has its own serialized cubemap scale even with the generic
    // environment flag. Do not manufacture a nonzero scale or EyeData.
    public float EnvironmentReflectionScale => Type==16 ? EyeReflectionScale : 1f;
    public bool UsesSubsurface => Type is 4 or 5 || (Flags2&0x06000000u)!=0;
    public bool UsesGlow => Type==2&&(Flags2&0x40u)!=0;
    public bool UsesBacklight => !ModelSpaceNormals&&(Flags2&0x08000000u)!=0;
    public bool UsesHeight => Type is 3 or 7 || (Flags&(1u<<11))!=0;
    public bool UsesTextureSlot(int slot) => slot switch
    {
        0 or 1 => true,
        2 => UsesSubsurface||UsesGlow,
        3 => Type==4 ? (Flags&(1u<<10))!=0 : UsesHeight,
        4 or 5 => UsesEnvironment,
        6 => Type==4||!ModelSpaceNormals,
        7 => ModelSpaceNormals||UsesBacklight,
        _ => false
    };
    public bool HasPresetEmissiveColor { get; init; }
    public Vector3 PresetEmissiveColor { get; init; }
    public float PresetEmissiveMultiplier { get; init; }=1f;
    public float EyeReflectionScale { get; init; }
    public Vector3 LeftEyeCenter { get; init; }
    public Vector3 RightEyeCenter { get; init; }

    internal static PreviewMaterial Read(BSLightingShaderProperty shader)
    {
        var specular = shader.SpecularColor;
        var hair = shader.HairTintColor;
        Vector3 rgb = new(specular.R, specular.G, specular.B);
        Vector3 tint = new(hair.R, hair.G, hair.B);
        Vector2 offset = new(shader.UVOffset.U, shader.UVOffset.V), scale = new(shader.UVScale.U, shader.UVScale.V);
        return new((int)shader.ShaderType_SK_FO4, (uint)shader.ShaderFlags_SSPF1, (uint)shader.ShaderFlags_SSPF2,
            FaceScene.Finite(rgb) ? rgb : Vector3.One,
            float.IsFinite(shader.SpecularStrength) ? Math.Max(0, shader.SpecularStrength) : 0,
            float.IsFinite(shader.Glossiness) ? Math.Max(1, shader.Glossiness) : 30,
            FaceScene.Finite(tint) && Vector3.Min(tint, Vector3.Zero) == Vector3.Zero ? tint : Vector3.One,
            float.IsFinite(offset.X) && float.IsFinite(offset.Y) ? offset : Vector2.Zero,
            float.IsFinite(scale.X) && float.IsFinite(scale.Y) ? scale : Vector2.One)
        {
            HasAuthoredDepth=true,
            EyeReflectionScale=float.IsFinite(shader.EyeCubemapScale)?Math.Max(0,shader.EyeCubemapScale):0,
            LeftEyeCenter=FaceScene.Finite(shader.LeftEyeReflectionCenter)?shader.LeftEyeReflectionCenter:Vector3.Zero,
            RightEyeCenter=FaceScene.Finite(shader.RightEyeReflectionCenter)?shader.RightEyeReflectionCenter:Vector3.Zero
        };
    }

    internal static void ReadVertexAttributes(BSTriShape shape, FacePart part)
    {
        if (shape.Tangents.Count == part.Reference.Length)
            part.Tangents = shape.Tangents.ToArray();
        if (shape.VertexColors.Count == part.Reference.Length)
            part.Colors = shape.VertexColors.Select(c => new Vector4(c.R, c.G, c.B, c.A)).ToArray();
        if(part.Lighting.UsesEyeEnvironment&&shape.EyeData is { } data&&data.Count==part.Reference.Length&&data.All(float.IsFinite))
            part.EyeParameters=data.ToArray();
    }
}
