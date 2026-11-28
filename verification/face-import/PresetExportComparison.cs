using System.IO;
using System.Numerics;
using System.Security.Cryptography;
using System.Windows.Threading;
using FaceAssets;

internal static partial class Program
{
    static async Task CheckGeneratedEyeExport(string slot,string data,string export,string output)
    {
        await Dispatcher.Yield(DispatcherPriority.ApplicationIdle);
        var context=new ImportContext{AcceptDeclaredTopology=true,AllowUnprovenGeneratedIds=false};
        var direct=RaceMenuImport.Load(slot,data,context:context).Scene.Parts.Single(part=>part.Name=="EyeBase");
        FacePart Load(string path)=>RaceMenuImport.Load(slot,data,exportedNif:path,context:context)
            .Scene.Parts.Single(part=>part.Name=="EyeBase");
        var paired=Load(export);
        if(direct.ExportedGeometry||!paired.ExportedGeometry||
           !direct.Indices.SequenceEqual(paired.Indices)||!direct.UV.SequenceEqual(paired.UV)||
           direct.Reference.SequenceEqual(paired.Reference))
            throw new InvalidOperationException("Erin EyeBase did not receive its corresponding export geometry.");

        var changed=new NiflySharp.NifFile();
        if(changed.Load(export)!=0)throw new InvalidOperationException("Could not open the export fixture.");
        var target=changed.Blocks.OfType<NiflySharp.Blocks.BSTriShape>()
            .Single(shape=>shape.Name.String.StartsWith("ErinExtra_",StringComparison.OrdinalIgnoreCase)&&
                           shape.Name.String.Contains("_EyeBase*",StringComparison.OrdinalIgnoreCase));
        target.Name=new("Other_"+target.Name.String);
        Directory.CreateDirectory(output);
        string changedPath=Path.Combine(output,"different-generated-id.nif");
        if(changed.Save(changedPath,new NiflySharp.NifFileSaveOptions{SortBlocks=false,RemoveUnreferencedBlocks=false})!=0)
            throw new InvalidOperationException("Could not write the altered export fixture.");
        var rejected=Load(changedPath);
        if(rejected.ExportedGeometry||!rejected.Reference.SequenceEqual(direct.Reference))
            throw new InvalidOperationException("An unrelated export shape replaced EyeBase or disturbed the direct preview.");
        Console.WriteLine("PASS actual Erin EyeBase export matches its INI identity and rejects a same-topology unrelated identity");
    }

    static async Task ComparePresetExport(string slot,string data,string export,string output)
    {
        await Dispatcher.Yield(DispatcherPriority.ApplicationIdle);
        var context=new ImportContext{AcceptDeclaredTopology=true,AllowUnprovenGeneratedIds=false};
        var direct=RaceMenuImport.Load(slot,data,context:context);
        var paired=RaceMenuImport.Load(slot,data,exportedNif:export,context:context);
        var raw=FaceScene.Load(export);
        var targets=paired.Scene.Parts.Where(part=>part.VisibleInPreview)
            .ToLookup(part=>(part.HeadPartId,part.Name));
        var models=paired.Scene.Parts.Where(part=>part.VisibleInPreview&&part.ExportedGeometry&&part.LogicalModel.Length>0)
            .ToLookup(part=>part.LogicalModel,StringComparer.OrdinalIgnoreCase);
        var matched=new HashSet<FacePart>();
        var lines=new List<string>{
            "# RaceMenu Export Head 비교",
            "",
            $"- 프리셋 {Path.GetFileName(slot)} / SHA-256 {Digest(slot)}",
            $"- 비교용 NIF {Path.GetFileName(export)} / SHA-256 {Digest(export)}",
            "- 입력 파일의 동일 게임 세션 여부는 확인되지 않았다. 수치 차이는 후보 쌍의 비교 결과다.",
            "- 정점 편차는 로더가 대응을 승인한 Shape만 공통 Head 좌표계에서 계산한다.",
            "- DDS 항목은 로더가 해석한 참조다. 이 검사는 게임에서 실제로 사용된 재질이나 GPU 픽셀을 측정하지 않는다.",
            "",
            "## 프리셋으로 계산한 Shape",
            ""
        };

        foreach(var part in direct.Scene.Parts.Where(part=>part.VisibleInPreview))
        {
            lines.Add($"### {part.Name} [{part.HeadPartId}]");
            lines.Add("");
            lines.Add($"- 프리셋 지오메트리 {part.Reference.Length} 정점, {part.Indices.Length/3} 삼각형");
            lines.Add($"- 프리셋 재질 {Material(part)}");
            var matches=targets[(part.HeadPartId,part.Name)].Take(2).ToArray();
            if(matches.Length==0&&part.LogicalModel.Length>0)
                matches=models[part.LogicalModel].Where(candidate=>candidate.Name==part.Name&&
                    candidate.HeadPartType==part.HeadPartType&&candidate.Indices.SequenceEqual(part.Indices))
                    .Take(2).ToArray();
            if(matches.Length!=1 || !matches[0].ExportedGeometry || matches[0].Reference.Length!=part.Reference.Length)
            {
                lines.Add("- Export 정점 비교 불가. 승인된 일대일 대응 없음.");
                lines.Add("");
                continue;
            }

            var other=matches[0];
            matched.Add(other);
            double max=0,sum=0;
            var offsets=new Vector3[part.Reference.Length];
            var offsetSum=Vector3.Zero;
            for(int i=0;i<part.Reference.Length;i++)
            {
                var before=Vector3.Transform(part.Reference[i],part.PreviewTransform);
                var after=Vector3.Transform(other.Reference[i],other.PreviewTransform);
                var delta=offsets[i]=after-before;
                offsetSum+=delta;
                double distance=delta.Length();
                max=Math.Max(max,distance);
                sum+=distance*distance;
            }
            var average=offsetSum/offsets.Length;
            double withoutTranslation=Math.Sqrt(offsets.Average(offset=>(double)(offset-average).LengthSquared()));
            lines.Add(FormattableString.Invariant($"- 정점 편차 RMS {Math.Sqrt(sum/offsets.Length):F6}, 최대 {max:F6}, 단일 평행이동 제거 후 RMS {withoutTranslation:F6}"));
            if(part.Normals.Length==part.Reference.Length&&other.Normals.Length==other.Reference.Length&&
               Matrix4x4.Invert(part.PreviewTransform,out var invPart)&&Matrix4x4.Invert(other.PreviewTransform,out var invOther))
            {
                var a=Matrix4x4.Transpose(invPart);var b=Matrix4x4.Transpose(invOther);
                var angles=new List<double>();
                var evaluated=PreviewNormals.Evaluate(part,part.Reference);
                var exportedNormals=PreviewNormals.Evaluate(other,other.Reference);
                for(int i=0;i<part.Normals.Length;i++)
                {
                    var n=PreviewNormals.Unit(Vector3.TransformNormal(evaluated[i],a));
                    var m=PreviewNormals.Unit(Vector3.TransformNormal(exportedNormals[i],b));
                    if(n!=Vector3.Zero&&m!=Vector3.Zero)angles.Add(Math.Acos(Math.Clamp(Vector3.Dot(n,m),-1f,1f))*180/Math.PI);
                }
                if(angles.Count>0)lines.Add(FormattableString.Invariant($"- 중립 형상 평가 노멀 각도 차이 평균 {angles.Average():F4}°, 최대 {angles.Max():F4}° (표정/셰이더 결과 아님)"));
            }
            lines.Add($"- Export 적용 후 재질 {Material(other)}");
            lines.Add("");
        }
        if(matched.Count==0)lines.Add("**정점 비교 대상 0개. 이 입력은 형상 검증 자료로 사용할 수 없다.**");
        lines.Add($"승인된 비교 Shape 수 {matched.Count}");
        lines.Add("");
        lines.Add("## Export 경로에서만 복원된 Shape");
        lines.Add("");
        var directKeys=direct.Scene.Parts.Select(part=>(part.HeadPartId,part.Name)).ToHashSet();
        lines.AddRange(paired.Scene.Parts.Where(part=>part.VisibleInPreview&&part.ExportedGeometry&&!matched.Contains(part)&&
            !directKeys.Contains((part.HeadPartId,part.Name))).Select(part=>$"- {part.Name} [{part.HeadPartId}] / {Material(part)}"));
        lines.Add("");
        lines.Add("## 원본 Export NIF Shape와 재질");
        lines.Add("");
        lines.AddRange(raw.Parts.Select(part=>$"- {part.Name} / {part.Visibility} / {Material(part)}"));
        lines.Add("");
        lines.Add("## 프리셋과 Export 적용 진단");
        lines.Add("");
        lines.AddRange(direct.Messages.Concat(paired.Messages).Distinct()
            .Where(message=>!message.StartsWith("Resource provenance:")).Select(message=>"- "+message));
        Directory.CreateDirectory(Path.GetDirectoryName(Path.GetFullPath(output))!);
        File.WriteAllLines(output,lines);
        Console.WriteLine($"Export comparison recorded: {matched.Count} paired shapes / {raw.Parts.Count} raw export shapes.");
    }

    static string Digest(string path)
    {
        using var source=File.OpenRead(path);
        return Convert.ToHexString(SHA256.HashData(source));
    }

    static string Material(FacePart part)
    {
        var slots=part.TextureReferences.Select((path,index)=>(path,index))
            .Where(slot=>!string.IsNullOrWhiteSpace(slot.path)).Select(slot=>$"{slot.index}={slot.path} -> {(slot.index==0?part.TexturePath:part.AuxiliaryTextures.ElementAtOrDefault(slot.index)??"")}");
        return $"shader {part.Lighting.Type}, alpha 0x{part.AlphaFlags:X4}/{part.AlphaReference}, "+
            $"No Sorter={(part.AlphaFlags&PreviewOrdering.NoSorter)!=0}, diffuse read={part.Diffuse!=null}, resolved diffuse={part.TexturePath}, declared -> resolved slots: "+string.Join(", ",slots);
    }
}
