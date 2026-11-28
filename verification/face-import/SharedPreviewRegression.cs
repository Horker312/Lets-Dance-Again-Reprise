using System.Buffers.Binary;
using System.IO;
using System.Numerics;
using FaceAssets;

internal static partial class Program
{
    static int CheckSharedPreviewRegression(string output)
    {
        string folder=Path.Combine(Path.GetFullPath(output),"shared-preview-"+Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(folder);
        try
        {
            void Check(bool condition,string name)
            {
                if(!condition)throw new InvalidOperationException(name);
                Console.WriteLine("PASS "+name);
            }
            void Reject(Action action,string name)
            {
                try{action();}catch(InvalidDataException){Console.WriteLine("PASS "+name);return;}
                throw new InvalidOperationException(name);
            }
            CheckPresetRacePolicy(folder,Check);
            CheckHeadFidelity(Check);
            CheckRenderFidelity(folder,Check);
            CheckNifBindConvention(folder,Check);
            var declaredHair=new FacePart{Name="HairExtra",HeadPartType=0,DeclaredHair=true,
                Reference=[Vector3.Zero,Vector3.UnitX,Vector3.UnitY],Positions=[Vector3.Zero,Vector3.UnitX,Vector3.UnitY],Indices=[0,1,2]};
            var hairScene=new FaceScene();hairScene.Parts.Add(declaredHair);
            Check(declaredHair.IsPreviewHair&&ImportOverview.Describe(hairScene,[]).Single(x=>x.Label=="머리카락").State=="연결됨",
                "declared extra hair is reported consistently with renderer");
            var miscHair=new FacePart{Name="Wednesday_HL",HeadPartType=0,Lighting=PreviewMaterial.Default with{Type=6}};
            var miscBrow=new FacePart{Name="FemaleHeadBrows",HeadPartType=0,Lighting=PreviewMaterial.Default with{Type=6}};
            var eyeHairShader=new FacePart{Name="Eyes",HeadPartType=2,Lighting=PreviewMaterial.Default with{Type=6}};
            Check(miscHair.IsPreviewHair&&!miscBrow.IsPreviewHair&&!eyeHairShader.IsPreviewHair,"Hair Tint misc fallback does not classify authored eyes or named brows as hair");
            declaredHair.Visibility=FacePartVisibility.PhysicsAuxiliary;
            Check(ImportOverview.Describe(hairScene,[]).Single(x=>x.Label=="머리카락").State=="프리셋에 없거나 누락","physics-only hair is not counted as visible hair");
            string Dds(string name,int w,int h,int levels,byte[] payload,bool bc=false)
            {
                byte[] header=new byte[128];
                void U(int offset,uint value)=>BinaryPrimitives.WriteUInt32LittleEndian(header.AsSpan(offset,4),value);
                U(0,0x20534444);U(4,124);U(8,bc?0xA1007u:0x2100fu);U(12,(uint)h);U(16,(uint)w);
                U(20,(uint)(bc?8:w*4));U(28,(uint)levels);U(76,32);U(80,bc?4u:0x41u);U(108,0x401008);
                if(bc)U(84,0x31545844);
                else{U(88,32);U(92,0xff0000);U(96,0xff00);U(100,0xff);U(104,0xff000000);}
                string path=Path.Combine(folder,name+".dds");
                File.WriteAllBytes(path,header.Concat(payload).ToArray());return path;
            }
            var raw=Enumerable.Repeat(new byte[]{1,2,3,4},6).SelectMany(x=>x).Concat(new byte[]{80,90,100,110}).ToArray();
            string rgba=Dds("odd-authored",3,2,2,raw);
            var mips=DdsTexture.ReadMipChain(rgba,128,1024);
            Check(mips.Count==2&&mips[0].Width==3&&mips[0].Height==2&&mips[1].Width==1&&mips[1].Height==1&&
                mips[1].Bgra.SequenceEqual(new byte[]{80,90,100,110}),"authored raw odd-size mip and alpha preserved");
            Check(DdsTexture.GeneratedMipBytes(1,8)==60&&DdsTexture.GeneratedMipBytes(3,2)==28,
                "generated chain budget includes narrow and odd-sized textures");
            var topOnly=DdsTexture.ReadMipChain(Dds("top-only",3,2,1,raw[..24]),128,1024);
            Check(topOnly.Count==1&&topOnly[0].Bgra.Length==24,"top-only DDS is available to generated mip fallback");
            Reject(()=>DdsTexture.ReadMipChain(rgba,2,1024),"device limit");
            Reject(()=>DdsTexture.ReadMipChain(rgba,128,27),"decoded budget includes all levels");
            string truncated=Dds("truncated",3,2,2,raw[..^1]);
            Reject(()=>DdsTexture.ReadMipChain(truncated,128,1024),"truncated lower mip rejected");
            var fallbackTop=DdsTexture.Load(truncated,true);var fallbackPixels=new byte[24];
            fallbackTop.CopyPixels(fallbackPixels,12,0);
            Check(fallbackPixels.SequenceEqual(raw[..24]),"damaged lower mip does not discard valid top-level color/alpha for fallback");
            Reject(()=>DdsTexture.ReadMipChain(Dds("invalid-count",3,2,8,raw),128,1024),"impossible mip count rejected");
            // Distinct BC1 block endpoints: solid red, then solid green. Last
            // sub-4x4 mip still consumes a complete 8-byte compression block.
            byte[] blocks=[0,248,0,0,0,0,0,0,224,7,0,0,0,0,0,0];
            var bc=DdsTexture.ReadMipChain(Dds("bc1-authored",4,4,2,blocks,true),128,1024);
            Check(bc.Count==2&&bc[0].Bgra[2]>240&&bc[0].Bgra[1]<10&&bc[1].Width==2&&bc[1].Bgra[1]>240&&bc[1].Bgra[2]<10,
                "BC1 authored partial chain uses separate block payloads");

            var part=new FacePart{Reference=[Vector3.Zero,Vector3.UnitX,Vector3.UnitY,Vector3.One],Indices=[0,1,2,1,3,2]};
            string Tri(string name,FacePart source,int[] indices,string morph)
            {
                string path=Path.Combine(folder,name+".tri");File.WriteAllBytes(path,WriteTri(source,indices,(morph,(short)10)));return path;
            }
            var primary=TriFace.Read(Tri("base",part,part.Indices,"Base"));
            var reordered=TriFace.Read(Tri("extra",part,[3,2,1,1,2,0],"Extra"));
            var changed=new FacePart{Reference=part.Reference.Select(v=>v+new Vector3(.25f,0,0)).ToArray(),Indices=part.Indices};
            var shifted=TriFace.Read(Tri("ss",changed,part.Indices,"SS"));
            var wrong=TriFace.Read(Tri("wrong",part,[0,2,1,1,3,2],"Wrong"));
            var scene=new FaceScene();scene.AttachTri(part,primary);scene.AttachTri(part,reordered);
            Check(part.Tri!.Morphs.ContainsKey("Extra")&&primary.SameReference(reordered),"triangle order/cyclic rotation accepted");
            Reject(()=>scene.AttachTri(part,shifted),"unconfirmed reference difference rejected");
            scene.AttachTri(part,shifted,confirmSculpt:true);
            Check(part.Tri!.Morphs.ContainsKey("Base")&&part.Tri.Morphs.ContainsKey("SS")&&part.Tri.Vertices.SequenceEqual(primary.Vertices),"confirmed reference difference preserves base and adds deltas");
            var before=part.Tri;
            Reject(()=>scene.AttachTri(part,wrong,confirmSculpt:true),"reversed winding rejected");
            Check(ReferenceEquals(before,part.Tri)&&!part.Tri!.Morphs.ContainsKey("Wrong"),"failed binding leaves prior state unchanged");

            // Two distinct character materials with the same complete indexed geometry.
            // Use the production InspectScenes/Apply entry points, with in-memory NIF data
            // and real DDS decodes to isolate the identity policy from Nifly serialization.
            string eyeA=Dds("eye-A",1,1,1,[255,0,0,255]);
            string eyeB=Dds("eye-B",1,1,1,[0,0,255,255]);
            string auxA=Dds("eye-mask-A",1,1,1,[0,0,0,255]);
            string auxB=Dds("eye-mask-B",1,1,1,[255,255,255,255]);
            FacePart Surface(string name,uint type,string diffuse,string aux,byte alpha)=>new(){
                Name=name,DeclaredEditorId=name,HeadPartType=type,Reference=[Vector3.Zero,Vector3.UnitX,Vector3.UnitY],
                Indices=[0,1,2],UV=[Vector2.Zero,Vector2.UnitX,Vector2.UnitY],
                Normals=[Vector3.UnitZ,Vector3.UnitZ,Vector3.UnitZ],TextureReference=diffuse,TexturePath=diffuse,Diffuse=DdsTexture.Load(diffuse),
                AuxiliaryTextures=["",aux],TextureReferences=[diffuse,aux],Alpha=true,AlphaFlags=513,AlphaReference=alpha};
            FaceScene Character(string diffuse,string aux,byte alpha){
                var result=new FaceScene();result.Parts.Add(Surface("Head",1,diffuse,aux,alpha));
                result.Parts.Add(Surface("Eyes",2,diffuse,aux,alpha));result.Apply(null);return result;
            }
            string exportPath=Path.Combine(folder,"character-B.nif");
            var characterB=Character(eyeB,auxB,190);
            characterB.SourceHashes[exportPath]=new string('B',64);
            var characterA=Character(eyeA,auxA,31);
            var notes=new List<string>();
            Check(AutomaticFaceImport.InspectScenes(characterA,characterB,exportPath).Equivalent,"Complete equal geometry cannot establish material identity");
            var eye=characterA.Parts.Single(p=>p.HeadPartType==2);var presetMaterial=eye.Diffuse;
            ExportedFace.Apply(characterA,exportPath,notes,false,characterB);
            Check(eye.Diffuse==presetMaterial&&eye.TexturePath==eyeA&&eye.AuxiliaryTextures[1]==auxA&&eye.TextureReferences[0]==eyeA&&
                eye.AlphaReference==31&&!eye.ExportedGeometry&&!eye.ExportedMaterial&&characterA.ExportedNifPath==null&&
                characterA.GeometryEquivalentExportPath==exportPath,"Geometry-only association preserves preset DDS, auxiliary slots, alpha and confirmation state");
            var confirmedCharacter=Character(eyeA,auxA,31);
            ExportedFace.Apply(confirmedCharacter,exportPath,notes,true,characterB);
            var confirmedEye=confirmedCharacter.Parts.Single(p=>p.HeadPartType==2);
            Check(confirmedEye.TexturePath==eyeB&&confirmedEye.AuxiliaryTextures[1]==auxB&&confirmedEye.AlphaReference==190&&
                confirmedEye.ExportedMaterial&&confirmedCharacter.ExportedNifPath==exportPath,"Explicit confirmation still allows Export material replacement");

            var retained=Character(eyeA,auxA,31);
            var retainedEye=retained.Parts.Single(p=>p.HeadPartType==2);
            retainedEye.PreservePresetDiffuse=true;
            retainedEye.TextureReferences=[eyeA,auxA,"","","","","",auxA];
            retainedEye.AuxiliaryTextures=["",auxA,"","","","","",auxA];
            var partialExport=Character(eyeB,auxB,190);
            partialExport.SourceHashes[exportPath]=new string('B',64);
            var exportEye=partialExport.Parts.Single(p=>p.HeadPartType==2);
            exportEye.TextureReferences=[eyeB,"missing-normal.dds","","","","","",""];
            exportEye.AuxiliaryTextures=["","","","","","","",""];
            ExportedFace.Apply(retained,exportPath,notes,true,partialExport);
            Check(retainedEye.TexturePath==eyeA&&retainedEye.TextureReferences[0]==eyeA&&
                retainedEye.TextureReferences[1]==auxA&&retainedEye.AuxiliaryTextures[1]==auxA&&
                retainedEye.AuxiliaryTextures[7]==""&&notes.Any(n=>n.Contains("missing-normal.dds")),
                "confirmed Export keeps preset diffuse and missing normal fallback; empty slots stay empty");

            var shapes=new[]{new FacePart{Name="Eyes"},new FacePart{Name="Lashes"}};
            var named=HeadPartShapeMapping.ExactNames([("id1","Eyes"),("id2","Lashes")],shapes);
            Check(named.Count==2&&ReferenceEquals(named["id2"],shapes[1]),"shared NIF exact unique shape mapping");
            Check(HeadPartShapeMapping.ExactNames([("id1","Eyes"),("id2","Eyes")],shapes).Count==0,"ambiguous shared NIF not duplicated");
            var extra=new FacePart{Name="Auxiliary"};
            var partial=HeadPartShapeMapping.ExactNames([("id1","Eyes"),("id2","Lashes"),("id3","Lashes")],[..shapes,extra]);
            Check(partial.Count==1&&ReferenceEquals(partial["id1"],shapes[0]),"independent eye survives conflicting lashes and extra shape");
            var duplicateShape=HeadPartShapeMapping.ExactNames([("id1","Eyes"),("id2","Lashes")],[..shapes,new FacePart{Name="lashes"}]);
            Check(duplicateShape.Count==1&&ReferenceEquals(duplicateShape["id1"],shapes[0]),"duplicate shape name does not suppress independent mapping");
            var surplus=HeadPartShapeMapping.ExactNames([("id1","Eyes"),("id2","Lashes")],[..shapes,extra]);
            Check(surplus.Count==2,"extra authored shape does not invalidate confirmed owners");
            var entries=new[]{(Id:0,Flags:(ushort)0,Depth:5f),(Id:1,Flags:(ushort)0,Depth:1f),
                (Id:2,Flags:PreviewOrdering.NoSorter,Depth:8f),(Id:3,Flags:(ushort)0,Depth:7f),(Id:4,Flags:(ushort)0,Depth:2f)};
            Check(PreviewOrdering.Blended(entries,e=>e.Depth).Select(e=>e.Id).SequenceEqual(new[]{1,4,0,3,2}),
                "unverified No Sorter retains established depth sorting");
            Check(PreviewOrdering.Blended(new[]{(Id:0,Depth:1f),(Id:1,Depth:1f)},e=>e.Depth).Select(e=>e.Id).SequenceEqual(new[]{0,1}),
                "equal depth retains original shape order");
            // ELLE log: Type 16 with regular environment bit, not EyeData bit.
            var elle=PreviewMaterial.Default with {Type=16,Flags=0x86400383u,EyeReflectionScale=.6f};
            Check(elle.UsesEnvironment&&elle.UsesGenericEnvironment&&!elle.UsesEyeEnvironment&&elle.EnvironmentReflectionScale==.6f&&elle.UsesTextureSlot(4)&&elle.UsesTextureSlot(5),"generic Type 16 eye uses cubemap and mask without requiring EyeData");
            Check(!(elle with{Flags=0}).UsesEnvironment&&(elle with{EyeReflectionScale=0}).EnvironmentReflectionScale==0,"eye reflection flag and authored zero strength preserved");
            var dedicated=elle with{Flags=1u<<17};
            Check(dedicated.UsesEyeEnvironment&&dedicated.UsesEnvironment&&!dedicated.UsesGenericEnvironment,"dedicated eye path remains distinct");
            var alphaHair=new FacePart{Name="YUKI",HeadPartType=3,Lighting=PreviewMaterial.Default with{Type=6},AlphaFlags=0x12ED,AlphaReference=60,
                Reference=[Vector3.Zero,Vector3.UnitX,Vector3.UnitY],Indices=[0,1,2],UV=[Vector2.Zero,Vector2.UnitX,Vector2.UnitY],TexturePath="same.dds"};
            var core=alphaHair.CopyForResources();core.AlphaFlags=0x12EE;core.AlphaReference=180;
            Check(PreviewOrdering.ComplementaryHair(alphaHair,core),"verified identical hair with 60/180 cutouts pairs");
            core.Reference[1]+=Vector3.UnitZ;
            Check(!PreviewOrdering.ComplementaryHair(alphaHair,core),"similar but different geometry not paired");
            core.Reference[1]=Vector3.UnitX;core.TexturePath="different.dds";
            Check(!PreviewOrdering.ComplementaryHair(alphaHair,core),"different alpha textures not paired");
            int[] originalIndices=[0,1,2,3,4,5,6,7,8];
            Vector3[] sortVertices=[new(0,0,2),new(1,0,2),new(0,1,2),new(0,0,-3),new(1,0,-3),new(0,1,-3),new(0,0,2),new(1,0,2),new(0,1,2)];
            Check(PreviewOrdering.SortTriangles(originalIndices,sortVertices,Vector3.UnitZ).SequenceEqual(new[]{3,4,5,0,1,2,6,7,8})&&originalIndices.SequenceEqual(Enumerable.Range(0,9)),"triangle depth order stable; original indices retained");
            var lash=new FacePart{Name="Lashes",HeadPartType=2,Reference=[new(0,0,-99),Vector3.UnitX,Vector3.UnitY],Indices=[0,1,2]};
            var diagnosticNotes=new List<string>();var raw=(Vector3[])lash.Reference.Clone();
            var audit=new GeometryAudit(lash,raw,diagnosticNotes);
            var evaluated=(Vector3[])raw.Clone();evaluated[1]+=new Vector3(0,0,-100);audit.Stage("Sculpt",evaluated);
            Check(lash.PreviewRole==PreviewPartRole.Lash&&lash.GeometryDiagnostics.Any(d=>d.Contains("Sculpt")&&d.Contains("vertex=1"))&&diagnosticNotes.Count==1&&lash.Reference[0].Z==-99&&lash.Reference[1]==Vector3.UnitX,"finite authored outlier preserved; newly shifted vertex attributed to stage");
            evaluated[0]=new(float.NaN,0,0);Reject(()=>audit.Stage("invalid",evaluated),"non-finite evaluated stage rejected");
            var diagnosticScene=new FaceScene();diagnosticScene.Parts.Add(lash);lash.Positions=(Vector3[])lash.Reference.Clone();
            Check(ImportOverview.Describe(diagnosticScene,[]).Single(x=>x.Label=="눈").State=="누락"&&ImportOverview.Describe(diagnosticScene,[]).Single(x=>x.Label=="속눈썹").State=="연결됨","lash-only HDPT does not count as an eyeball");
            var n=PreviewNormals.Transport(Vector3.UnitZ,Vector3.UnitZ,Vector3.UnitY);
            Check(Vector3.Distance(n,Vector3.UnitY)<1e-5f,"authored normal follows 90 degree geometric rotation");
            Check(Vector3.Distance(PreviewNormals.Transport(Vector3.UnitZ,Vector3.UnitZ,-Vector3.UnitZ),-Vector3.UnitZ)<1e-5f,"antiparallel normal transport finite");
            Check(PreviewNormals.Transport(Vector3.UnitZ,Vector3.Zero,Vector3.Zero)==Vector3.UnitZ,"degenerate geometry preserves authored normal");
            return 0;
        }
        catch(Exception error){Console.Error.WriteLine(error);return 1;}
    }
}
