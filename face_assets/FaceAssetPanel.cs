using System.IO;
using System.Text.Json;
using System.Security.Cryptography;
using System.Windows;
using System.Windows.Controls;
using Microsoft.Win32;
namespace FaceAssets;

// Editor-only resources, never part of SongProject or game export.
public sealed partial class FaceAssetPanel:Expander {
 readonly Func<string,string> tr;readonly Action<FaceScene?> changed;readonly ComboBox parts=new(){MinWidth=180,MaxWidth=280};readonly CheckBox enabled=new(){IsChecked=true};readonly TextBlock status=new(){TextWrapping=TextWrapping.Wrap,MaxWidth=700};
 readonly bool alwaysShowFace;
 readonly Action? morphChanged;
 readonly Action<Window>? themeDialog;
 const string FaceRequired="TRI를 적용할 얼굴이 없습니다. RaceMenu 프리셋 또는 얼굴 NIF를 먼저 불러오세요.";
 public FaceScene? Scene{get;private set;}
 public void SetPreviewEnabled(bool value){if(!alwaysShowFace){enabled.IsChecked=value;Notify();}}
 public void Adopt(FaceAssetPanel other){Scene=other.Scene;bindings.Clear();bindings.AddRange(other.bindings);pendingBindings.Clear();pendingBindings.AddRange(other.pendingBindings);pendingTextures.Clear();pendingTextures.AddRange(other.pendingTextures);enabled.IsChecked=other.Enabled;Notify();}public bool Enabled=>alwaysShowFace||enabled.IsChecked==true;
 public FaceAssetPanel(Action<FaceScene?> update,Func<string,string>? translate=null,bool alwaysShowFace=false,Action? morphChanged=null,Action<Window>? themeDialog=null,bool manualDds=false){tr=translate??(s=>s);changed=update;this.alwaysShowFace=alwaysShowFace;this.morphChanged=morphChanged;this.themeDialog=themeDialog;Foreground=System.Windows.Media.Brushes.Gainsboro;Loaded+=(_,_)=>{if(Style==null&&Application.Current.TryFindResource(typeof(Expander)) is Style style)Style=style;};Header=tr("얼굴 NIF · DDS · TRI");IsExpanded=false;var panel=new StackPanel();Content=panel;var common=new WrapPanel();panel.Children.Add(common);var tabs=new TabControl();panel.Children.Add(tabs);WrapPanel Section(string name){var row=new WrapPanel();tabs.Items.Add(new TabItem{Header=tr(name),Content=row});return row;}bool legacy=themeDialog==null;var buttons=Section(legacy?"메시":"얼굴");Button B(string text,Action action){var b=new Button{Content=tr(text),ToolTip=tr(text)};b.Click+=(_,_)=>{try{action();}catch(Exception e){status.Text=tr("얼굴 미리보기 오류: ")+tr(e.Message);}};buttons.Children.Add(b);return b;}
  if(!alwaysShowFace){enabled.Content=tr("실제 얼굴 표시");common.Children.Add(enabled);enabled.Click+=(_,_)=>Notify();}
  void DropError(Exception e)=>status.Text=tr("얼굴 미리보기 오류: ")+tr(e.Message);
  bool MeshFiles(string[] files)=>files.Any(f=>ExplorerFileDrop.Ends(f,".nif"))&&files.All(f=>ExplorerFileDrop.Ends(f,".nif")||ExplorerFileDrop.Ends(f,".tri"));
  ExplorerFileDrop.Bind(B(legacy?"얼굴 NIF 열기":"얼굴 열기",()=>SelectNif(false)),MeshFiles,paths=>ImportDroppedMeshes(paths),DropError);
  ExplorerFileDrop.Bind(B(legacy?"HeadPart NIF 추가":"HeadPart 추가",()=>SelectNif(true)),MeshFiles,paths=>ImportDroppedMeshes(paths,true),DropError);
  if(legacy){
   common.Children.Add(parts);
   parts.SelectionChanged+=(_,_)=>ShowStatus();
   buttons=Section("표정 TRI");
   B("호환 TRI 찾기",()=>FindCompatibleTris());
   ExplorerFileDrop.Bind(B("선택 부위 TRI 연결",SelectTri),paths=>ExplorerFileDrop.Single(paths,".tri"),paths=>{var scene=RequireTriTarget();var part=parts.SelectedItem as FacePart??PickTriTarget(scene,paths[0]);if(part!=null&&ReferenceEquals(Scene,scene)){ConnectTri(part,paths[0]);parts.SelectedItem=part;}},DropError);
   manualTris.DisplayMemberPath="Label";
   buttons.Children.Add(manualTris);
   detachTri.Content=tr("선택한 수동 TRI 연결 해제");
   detachTri.Click+=(_,_)=>{if(manualTris.SelectedItem is ManualChoice choice)DisconnectTri(Selected(),choice.Path);};
   buttons.Children.Add(detachTri);
  }
  if(manualDds&&!legacy){common.Children.Add(parts);parts.SelectionChanged+=(_,_)=>ShowStatus();}
  buttons=Section("재질 DDS");
  ExplorerFileDrop.Bind(B("텍스처 폴더",()=>{var d=new OpenFolderDialog();if(RecentDialogPaths.Folder(d,Window.GetWindow(this),RecentDialogPaths.Groups.FaceTextureFolder)){SetTextureFolder(d.FolderName);}}),paths=>paths.Length==1&&Directory.Exists(paths[0]),paths=>{SetTextureFolder(paths[0]);},DropError);
  if(legacy||manualDds){
   B("텍스처 폴더 연결 해제",ClearTextureFolder);
   ExplorerFileDrop.Bind(B("선택 부위 DDS",()=>{var scene=Require();var p=File("DDS|*.dds",RecentDialogPaths.Groups.FaceDds);if(p!=null&&ReferenceEquals(Scene,scene))ImportDroppedDds(p);}),paths=>ExplorerFileDrop.Single(paths,".dds"),paths=>ImportDroppedDds(paths[0]),DropError);
   B("수동 DDS 연결 해제",()=>{var target=Selected();Require().ClearManualTexture(target);pendingTextures.RemoveAll(t=>t.Part==target.Name&&t.Nif.Equals(target.Source,StringComparison.OrdinalIgnoreCase));Notify();});
  }
  buttons=Section("설정 파일");B("보류된 연결 확인 / 삭제",ManagePendingConnections);ExplorerFileDrop.Bind(B("얼굴 설정 열기",OpenProfilePicker),paths=>ExplorerFileDrop.Single(paths,".json")&&!ExplorerFileDrop.Ends(paths[0],".facialpreset.json")&&!ExplorerFileDrop.Ends(paths[0],".facialclip.json"),paths=>ImportDroppedProfile(paths[0]),DropError);B("얼굴 설정 저장",()=>{var d=new SaveFileDialog{Filter="Face preview|*.facepreview.json",FileName="face.facepreview.json",DefaultExt=".facepreview.json",AddExtension=true};if(RecentDialogPaths.Save(d,Window.GetWindow(this),RecentDialogPaths.Groups.FaceProfile))SaveProfile(d.FileName);});
  {
   buttons=new WrapPanel();panel.Children.Add(buttons);
   B("머리 부품 조절",AdjustHeadParts);
   B("머리 부품 표시 설정",ChooseHeadPartVisibility);
   B("사용자 TRI 연결 관리",ManageManualTris);
   ExplorerFileDrop.Bind(B("TRI 폴더에서 일괄 추가",PickManualTriFolder),paths=>paths.Length==1&&Directory.Exists(paths[0]),paths=>ImportDroppedTriFolder(paths[0]),DropError);
  }
  panel.Children.Add(status);
  ExplorerFileDrop.Bind(this,paths=>MeshFiles(paths)||paths.All(f=>ExplorerFileDrop.Ends(f,".tri"))||ExplorerFileDrop.Single(paths,".facepreview.json")||((legacy||manualDds)&&ExplorerFileDrop.Single(paths,".dds")),paths=>{
   if(MeshFiles(paths))ImportDroppedMeshes(paths);
   else if(paths.All(f=>ExplorerFileDrop.Ends(f,".tri")))ImportDroppedTris(paths);
   else if(ExplorerFileDrop.Ends(paths[0],".dds"))ImportDroppedDds(paths[0]);else ImportDroppedProfile(paths[0]);
  },DropError);
 }
 void ImportDroppedDds(string path){var scene=Require();var target=Selected();scene.SetTexture(target,path,true);pendingTextures.RemoveAll(t=>t.Part==target.Name&&t.Nif.Equals(target.Source,StringComparison.OrdinalIgnoreCase));Notify();}
 void ManagePendingConnections(){
  var dialog=NewAssetDialog(Window.GetWindow(this),"보류된 연결",720,420);
  var panel=new DockPanel{Margin=new Thickness(12)};dialog.Content=panel;
  var buttons=new WrapPanel();DockPanel.SetDock(buttons,Dock.Bottom);panel.Children.Add(buttons);
  var list=new ListBox();panel.Children.Add(list);
  var rows=pendingBindings.Select(b=>(Text:"TRI: "+b.Part+" / "+b.Tri,Item:(object)b)).Concat(pendingTextures.Select(t=>(Text:"DDS: "+t.Part+" / "+t.Dds,Item:(object)t))).ToList();
  void Refresh(){list.ItemsSource=rows.Select(r=>r.Text).ToArray();}Refresh();
  var remove=new Button{Content=tr("선택한 보류 연결 삭제")};buttons.Children.Add(remove);
  remove.Click+=(_,_)=>{int i=list.SelectedIndex;if(i<0)return;var item=rows[i].Item;if(item is Binding b)pendingBindings.Remove(b);if(item is Texture t)pendingTextures.Remove(t);rows.RemoveAt(i);Refresh();};
  buttons.Children.Add(new Button{Content=tr("닫기"),IsCancel=true});dialog.ShowDialog();
 }
 FaceScene Require()=>Scene??throw new InvalidOperationException(tr("얼굴 NIF를 먼저 여세요."));
 void SelectNif(bool add){
  if(themeDialog!=null){RunImportPicker(()=>SelectMeshFilesAsync(add));return;}
  var path=File("NIF|*.nif",RecentDialogPaths.Groups.FaceNif);if(path!=null)LoadNif(path,add);
 }
 FacePart Selected()=>parts.SelectedItem as FacePart??throw new InvalidOperationException(tr("얼굴 부위를 선택하세요."));
 string? File(string filter,string group){var d=new OpenFileDialog{Filter=filter};return RecentDialogPaths.Open(d,Window.GetWindow(this),group)?d.FileName:null;}
 readonly List<Binding> bindings=[];
 readonly List<Binding> pendingBindings=[];
 readonly List<Texture> pendingTextures=[];
 string? pendingTextureRoot;
 readonly Button detachTri=new(){Visibility=Visibility.Collapsed};
 readonly ComboBox manualTris=new(){MinWidth=120,MaxWidth=235};
 sealed record ManualChoice(string Path){
  public string Label=>System.IO.Path.GetFileName(Path);
 }
 public void SelectTri(){
  var scene=RequireTriTarget();
  var part=parts.SelectedItem as FacePart;
  var path=File("TRI|*.tri",RecentDialogPaths.Groups.FaceTri);
  if(path==null||!ReferenceEquals(Scene,scene))return;
  if(part==null)part=PickTriTarget(scene,path);
  if(part==null||!ReferenceEquals(Scene,scene))return;
  ConnectTri(part,path);
  parts.SelectedItem=part;
 }
 FaceScene RequireTriTarget()=>Scene is {Parts.Count:>0} scene?scene:
  throw new InvalidOperationException(tr(alwaysShowFace?FaceRequired:"얼굴 NIF를 먼저 여세요."));
 FacePart? PickTriTarget(FaceScene scene,string path){
  var picker=new Window{Title=tr("얼굴 부위를 선택하세요."),SizeToContent=SizeToContent.Height,Width=420,
   Owner=Window.GetWindow(this),WindowStartupLocation=WindowStartupLocation.CenterOwner,ResizeMode=ResizeMode.NoResize,ShowInTaskbar=false};
  if(picker.Owner is {} owner){picker.Background=owner.Background;picker.Foreground=owner.Foreground;}
  var panel=new StackPanel{Margin=new Thickness(12)};
  panel.Children.Add(new TextBlock{Text=Path.GetFileName(path),TextWrapping=TextWrapping.Wrap});
  var choices=new ComboBox{ItemsSource=scene.Parts.Select((part,index)=>new PartChoice(part,index+1)).ToArray(),
   DisplayMemberPath=nameof(PartChoice.Label),MaxDropDownHeight=260,Margin=new Thickness(0,8,0,8)};
  panel.Children.Add(choices);
  var buttons=new WrapPanel{HorizontalAlignment=HorizontalAlignment.Right};
  var apply=new Button{Content=tr("선택 부위 TRI 연결"),IsDefault=true,IsEnabled=false,Margin=new Thickness(0,0,6,0)};
  choices.SelectionChanged+=(_,_)=>apply.IsEnabled=choices.SelectedItem is PartChoice;
  apply.Click+=(_,_)=>picker.DialogResult=true;
  buttons.Children.Add(apply);
  buttons.Children.Add(new Button{Content=tr("취소"),IsCancel=true});
  panel.Children.Add(buttons);picker.Content=panel;
  picker.Loaded+=(_,_)=>choices.Focus();
  return picker.ShowDialog()==true?(choices.SelectedItem as PartChoice)?.Part:null;
 }
 sealed record PartChoice(FacePart Part,int Index){
  public string Label=>$"{Index}. {Part.Name} · {Path.GetFileName(Part.Source)}";
 }
 public void ConnectTri(FacePart part,string path){
  var scene=RequireTriTarget();
  path=Path.GetFullPath(path);
  string digest=Hash(path);
  var tri=TriFace.Read(path);
  if(Hash(path)!=digest)throw new IOException("TRI changed while reading.");
  AttachManual(scene,part,path,tri,scene.SourceHashes.GetValueOrDefault(part.Source)??OptionalHash(part.Source),digest);
  NotifyMorphChange();
 }
 void AttachManual(FaceScene scene,FacePart part,string path,TriFace tri,string nifHash,string triHash){
  scene.AttachManualTri(part,path,tri);
  bindings.RemoveAll(b=>b.Manual==true&&SameTarget(b,part)&&b.Tri.Equals(path,StringComparison.OrdinalIgnoreCase));
  bindings.Add(new(part.Source,part.Name,path,false,nifHash,triHash,Manual:true));
  pendingBindings.RemoveAll(b=>SameTarget(b,part)&&b.Tri.Equals(path,StringComparison.OrdinalIgnoreCase));
 }
 public bool DisconnectTri(FacePart part,string path){
  var scene=Require();
  if(!scene.DetachManualTri(part,path))return false;
  bindings.RemoveAll(b=>b.Manual==true&&SameTarget(b,part)&&b.Tri.Equals(path,StringComparison.OrdinalIgnoreCase));
  if(scene.CustomTriSet&&!scene.Parts.Any(p=>p.ManualTris.Count>0))scene.SetCustomTriSet(false);
  NotifyMorphChange();
  return true;
 }
 static bool SameTarget(Binding binding,FacePart part)=>binding.Part==part.Name&&binding.Nif.Equals(part.Source,StringComparison.OrdinalIgnoreCase);
 static void RestoreTri(FaceScene scene,FacePart part,Binding binding,string path,bool confirmed,CancellationToken cancellation=default){
  if(binding.Manual==true){
   string currentHash=Hash(path);
   var data=TriFace.Read(path,cancellation:cancellation);
   if(Hash(path)!=currentHash)throw new IOException("TRI changed while reading.");
   if(currentHash!=binding.TriHash)scene.Warnings.Add(part.Name+": attached TRI changed; current contents used.");
   scene.AttachManualTri(part,path,data);
  }else scene.AttachTri(part,TriFace.Read(path,cancellation:cancellation),confirmed);
 }
 // Prepare on the import worker; commit only the returned snapshot on the UI thread.
 public static Snapshot PrepareReconnection(FaceScene next,Snapshot old,ImportContext context){
  context.Cancellation.ThrowIfCancellationRequested();if(old.TextureRoot!=null)try{next.SetTextureRoot(old.TextureRoot);}catch(Exception e)when(ImportFiles.Expected(e)){next.Warnings.Add("Texture folder reconnect: "+e.Message);}
  var deferredTextures=new List<Texture>();
  foreach(var p in old.Scene?.Parts.Where(p=>p.ManualTexturePath!=null)??[]){context.Cancellation.ThrowIfCancellationRequested();try{var match=next.Parts.SingleOrDefault(n=>n.Name==p.Name&&n.HeadPartId==p.HeadPartId)??throw new InvalidDataException("Manual DDS target is missing");next.SetTexture(match,p.ManualTexturePath!,true);}catch(Exception e)when(ImportFiles.Expected(e)||e is InvalidOperationException){deferredTextures.Add(new(p.Source,p.Name,p.ManualTexturePath!));next.Warnings.Add(p.Name+": manual DDS reconnect: "+e.Message);}}
  foreach(var t in old.PendingTextures??[]){context.Cancellation.ThrowIfCancellationRequested();try{var target=next.Parts.Single(p=>p.Name==t.Part&&p.Source.Equals(t.Nif,StringComparison.OrdinalIgnoreCase));next.SetTexture(target,t.Dds,true);}catch(Exception e)when(ImportFiles.Expected(e)||e is InvalidOperationException){deferredTextures.Add(t);next.Warnings.Add(t.Part+": pending DDS: "+e.Message);}}
  foreach(var part in next.Parts)part.ManualTris.Clear();
  var accepted=new List<Binding>();
  var deferred=new List<Binding>();
  foreach(var b in old.Bindings.Concat(old.PendingBindings??[]).DistinctBy(b=>(b.Nif,b.Part,b.Tri,b.Manual))){
   context.Cancellation.ThrowIfCancellationRequested();
   try{
    var source=old.Scene?.Parts.FirstOrDefault(p=>SameTarget(b,p));
    var target=source==null?next.Parts.SingleOrDefault(p=>SameTarget(b,p)):next.Parts.SingleOrDefault(p=>p.Name==b.Part&&p.HeadPartId==source.HeadPartId&&
     ExportMaterialResources.MatchTopologyAndUv(source,p));
    if(target==null)throw new InvalidDataException("TRI target could not be verified; use Add custom TRI to select a new target.");
    string path=GameResources.CachedLogicalPath(b.Tri) is string logical?next.Resources?.Find(logical)
     ??throw new InvalidDataException("Archived TRI missing: "+logical):b.Tri;
    string hash=next.SourceHashes.GetValueOrDefault(target.Source)??OptionalHash(target.Source);
    RestoreTri(next,target,b,path,b.Confirmed,context.Cancellation);
    accepted.Add(b with{Nif=target.Source,NifHash=hash,Tri=path,TriHash=Hash(path)});
   }catch(Exception e)when(ImportFiles.Expected(e)||e is InvalidOperationException){deferred.Add(b);next.ReportTriIssue(b.Part+" TRI reconnect ("+b.Tri+"): "+e.Message);}
  }
  if(old.Scene is { } previous&&previous.JslotPath!=null&&previous.JslotPath.Equals(next.JslotPath,StringComparison.OrdinalIgnoreCase))
  {
   foreach(var setting in previous.HeadPartOffsets.Concat(previous.DeferredHeadPartOffsets))
   {context.Cancellation.ThrowIfCancellationRequested();HairPositionerPreset.Restore(next,setting,previous.JslotHash,context.Cancellation);}
   if(previous.JslotHash!=null&&previous.JslotHash==next.JslotHash)HeadPartVisibilitySetting.Restore(next,previous.Parts.Where(p=>p.UserPreviewHidden).Select(p=>HeadPartVisibilitySetting.From(previous,p)).Concat(previous.DeferredHeadPartVisibility));
  }
  next.SetCustomTriSet(old.Scene?.CustomTriSet==true&&accepted.Any(b=>b.Manual==true));
  return new(next,accepted.ToArray(),old.TextureRoot,old.Enabled,deferred.ToArray(),deferredTextures.Distinct().ToArray());
 }
 public void AdoptReconnectedScene(FaceScene next)=>RestoreState(PrepareReconnection(next,CaptureState(),new ImportContext()));

 public sealed record Snapshot(FaceScene? Scene,Binding[] Bindings,string? TextureRoot,bool Enabled,Binding[]? PendingBindings=null,Texture[]? PendingTextures=null);
 public Snapshot CaptureState()=>new(Scene,bindings.ToArray(),pendingTextureRoot,Enabled,pendingBindings.ToArray(),pendingTextures.ToArray());
 public Snapshot CaptureExpressionState(){
  var snapshot=CaptureState();
  var copy=snapshot.Scene?.CopyForResources();
  return snapshot with{Scene=copy};
 }
 public void RestoreState(Snapshot snapshot){Scene=snapshot.Scene;bindings.Clear();bindings.AddRange(snapshot.Bindings);pendingBindings.Clear();pendingBindings.AddRange(snapshot.PendingBindings??[]);pendingTextures.Clear();pendingTextures.AddRange(snapshot.PendingTextures??[]);pendingTextureRoot=snapshot.TextureRoot;enabled.IsChecked=snapshot.Enabled;Notify();}
 // Retain prior bindings only for the same verified export, or a hash-bound
 // RaceMenu association with equivalent HeadPart vertex correspondence.
 public static Binding[] CarryExpressionBindings(FaceScene next,Snapshot previous,CancellationToken cancellation){
  var old=previous.Scene;
  if(old==null||next.ExportedNifPath is not string nif||!old.Parts.Any(p=>p.MorphNames.Any()))return [];
  bool sameExport=old.ExportedNifPath is string prior&&prior.Equals(nif,StringComparison.OrdinalIgnoreCase);
  bool trusted=sameExport;
  if(!trusted&&old.JslotPath is string slot&&next.Resources is {} resources)
   try{
    trusted=FaceAssociations.Preferred(slot,resources).Contains(nif,StringComparer.OrdinalIgnoreCase)||AutomaticFaceImport.InspectScenes(old,next,nif).Equivalent;
   }catch(Exception e)when(ImportFiles.Expected(e)){next.ReportTriIssue("Previous face association could not be verified: "+e.Message);}
  var carried=new List<Binding>();
  foreach(var source in old.Parts.Where(p=>p.MorphNames.Any())){
   cancellation.ThrowIfCancellationRequested();
   var matches=next.Parts.Where(p=>ExportMaterialResources.MatchTopologyAndUv(p,source)&&
    (sameExport?p.Name==source.Name:
     p.HeadPartId.Length>0&&p.HeadPartId==source.HeadPartId||ExportMaterialResources.SamePart(p,source)))
    .Take(2).ToList();
   if(matches.Count!=1||!trusted)continue;
   var target=matches[0];
   try{
    bool manualRejected=false;
    foreach(var binding in previous.Bindings.Where(b=>b.Nif==source.Source&&b.Part==source.Name)){
     cancellation.ThrowIfCancellationRequested();
     try{
      string currentHash=Hash(binding.Tri);
      var tri=TriFace.Read(binding.Tri,cancellation:cancellation);
      if(Hash(binding.Tri)!=currentHash)throw new IOException("TRI changed while reading.");
      if(currentHash!=binding.TriHash)next.Warnings.Add(target.Name+": attached TRI changed; current contents used.");
      if(binding.Manual==true)next.AttachManualTri(target,binding.Tri,tri);
      else next.AttachVerifiedExpression(target,tri);
      carried.Add(binding with{Nif=target.Source,Part=target.Name,Confirmed=true,NifHash=next.SourceHashes[nif].ToUpperInvariant(),TriHash=currentHash});
     }catch(Exception e)when(ImportFiles.Expected(e)){manualRejected=true;next.ReportTriIssue(target.Name+" manual TRI: "+e.Message);}
    }
    if(!manualRejected&&source.Tri!=null&&source.Tri.Morphs.Keys.Any(n=>target.Tri?.Morphs.ContainsKey(n)!=true))
     next.AttachVerifiedExpression(target,source.Tri);
   }catch(Exception e)when(ImportFiles.Expected(e)){next.ReportTriIssue(target.Name+" previous TRI: "+e.Message);}
  }
  int missing=old.Parts.SelectMany(p=>p.MorphNames).Distinct(StringComparer.OrdinalIgnoreCase)
   .Count(name=>!next.Parts.Any(p=>p.HasMorph(name)));
  if(missing>0)next.ReportTriIssue($"{missing} previously connected morphs could not be verified for this export. The face is still available; connect a compatible TRI manually.");
  return carried.ToArray();
 }
 // A fresh jslot load has no previous manual bindings or texture-folder override.
 // The scene already contains its own active Data root; do not reload its textures here.
 public void AdoptPresetScene(FaceScene scene)=>RestoreState(new Snapshot(scene,[],null,true));
 public void AdoptImportedScene(FaceScene scene,IEnumerable<Binding>? carried=null){if(pendingTextureRoot!=null)try{scene.SetTextureRoot(pendingTextureRoot);}catch(Exception e)when(ImportFiles.Expected(e)){scene.Warnings.Add("Manual texture folder unavailable: "+e.Message);}Scene=scene;bindings.Clear();pendingBindings.Clear();pendingTextures.Clear();if(carried!=null)bindings.AddRange(carried);enabled.IsChecked=true;Notify();}
 public void AdoptScene(FaceScene scene){if(pendingTextureRoot!=null)scene.SetTextureRoot(pendingTextureRoot);Scene=scene;bindings.Clear();pendingBindings.Clear();pendingTextures.Clear();Notify();}
 public FaceScene.TextureResult? SetTextureFolder(string root){if(!Directory.Exists(root))throw new DirectoryNotFoundException(root);pendingTextureRoot=Path.GetFullPath(root);if(Scene==null){status.Text=tr("텍스처 폴더 저장됨 · 얼굴을 불러오면 적용합니다.");return null;}var result=Scene.SetTextureRoot(root);Notify();status.Text=tr("텍스처 적용")+": "+string.Format(tr("{0}개 중 {1}개 성공 · 누락 {2} · 오류 {3}"),result.Total,result.Applied,result.Missing.Count,result.Rejected.Count)+"\n"+string.Join("\n",result.Missing.Concat(result.Rejected).Take(6));return result;}
 public void ClearTextureFolder(){pendingTextureRoot=null;if(Scene!=null){Scene.TextureRoot=null;Scene.ReloadTextures();Notify();}}
 public void LoadNif(string path,bool add=false){if(add){Require().AddNif(path);}else{var next=FaceScene.Load(path,pendingTextureRoot??Scene?.TextureRoot);Scene=next;bindings.Clear();pendingBindings.Clear();pendingTextures.Clear();}Notify();}
 public void Notify(){if(themeDialog!=null){status.Text="";changed(Enabled?Scene:null);return;}var selected=parts.SelectedItem as FacePart;parts.ItemsSource=Scene?.Parts.ToList();parts.SelectedItem=Scene?.Parts.Contains(selected!)==true?selected:
  alwaysShowFace?(Scene?.Parts.Count==1?Scene.Parts[0]:null):
  Scene?.Parts.FirstOrDefault(p=>p.Name.Contains("Head",StringComparison.OrdinalIgnoreCase))??Scene?.Parts.FirstOrDefault();ShowStatus();changed(Enabled?Scene:null);}
 void NotifyMorphChange(){if(morphChanged==null){Notify();return;}ShowStatus();morphChanged();}
 void ShowStatus(){
  if(themeDialog!=null){status.Text="";return;}
  var p=parts.SelectedItem as FacePart;
  var selectedPath=(manualTris.SelectedItem as ManualChoice)?.Path;
  var choices=p?.ManualTris.Select(t=>new ManualChoice(t.Path)).ToArray()??[];
  manualTris.ItemsSource=choices;
  manualTris.SelectedItem=choices.FirstOrDefault(c=>c.Path==selectedPath)??choices.LastOrDefault();
  manualTris.Visibility=choices.Length>0?Visibility.Visible:Visibility.Collapsed;
  detachTri.Visibility=manualTris.Visibility;
  if(Scene==null||p==null){status.Text="";return;}
  int count=p.MorphNames.Count();
  status.Text=p.Name+" · "+tr(count>0?"모프 연결됨":"모프 연결 안됨");
  status.ToolTip=string.Join("\n",p.ManualTris.Select(t=>t.Path).Concat(Scene.Warnings.TakeLast(4)));
 }
 public int FindCompatibleTris(){var scene=Require();int attached=0;foreach(var part in scene.Parts){var directory=Path.GetDirectoryName(part.Source)!;var stem=Path.GetFileNameWithoutExtension(part.Source);var names=new[]{stem,part.Name}.Distinct(StringComparer.OrdinalIgnoreCase);foreach(var name in names){if(name.IndexOfAny(Path.GetInvalidFileNameChars())>=0)continue;foreach(var suffix in new[]{".tri","_Extra.tri"}){string path=Path.Combine(directory,name+suffix);if(!System.IO.File.Exists(path)||bindings.Any(b=>b.Nif==part.Source&&b.Part==part.Name&&b.Tri.Equals(path,StringComparison.OrdinalIgnoreCase)))continue;try{var tri=TriFace.Read(path);string match=scene.Compatibility(part,tri);if(!match.StartsWith("EXACT")){scene.Warnings.Add(part.Name+": "+match+" / "+Path.GetFileName(path));continue;}scene.AttachTri(part,tri);bindings.Add(new(part.Source,part.Name,Path.GetFullPath(path),false,Hash(part.Source),Hash(path)));attached++;}catch(Exception e){scene.Warnings.Add(part.Name+": TRI "+e.Message);}}}}NotifyMorphChange();return attached;}
 public sealed record Binding(string Nif,string Part,string Tri,bool Confirmed,string NifHash,string TriHash,string? LogicalNif=null,string? LogicalTri=null,bool? Manual=null);
 public sealed record Texture(string Nif,string Part,string Dds,string? LogicalNif=null,string? LogicalDds=null);
 public sealed class Settings { [System.Text.Json.Serialization.JsonIgnore(Condition=System.Text.Json.Serialization.JsonIgnoreCondition.WhenWritingNull)] public List<HeadPartOffsetSetting>? HeadPartOffsets{get;set;}[System.Text.Json.Serialization.JsonIgnore(Condition=System.Text.Json.Serialization.JsonIgnoreCondition.WhenWritingNull)] public Dictionary<string,string>? AssetHashes{get;set;}[System.Text.Json.Serialization.JsonIgnore(Condition=System.Text.Json.Serialization.JsonIgnoreCondition.WhenWritingDefault)] public bool CustomTriSet{get;set;} public bool ShowHair{get;set;}=true;public string? ExportedFaceNif{get;set;}public string? ExportedFaceHash{get;set;}public Dictionary<string,string>? ResourceHashes{get;set;}public List<string>? ResourcePlugins{get;set;}public Dictionary<string,string>? RaceMenuNifHashes{get;set;}public string? RaceMenuPresetHash{get;set;}public string? RaceMenuSelectedRace{get;set;}public bool RaceMenuDeclaredTopology{get;set;}public bool RaceMenuReferenceConfirmed{get;set;}public string? RaceMenuPreset{get;set;}public string? RaceMenuRoot{get;set;}public int SchemaVersion{get;set;}=1;public string? TextureRoot{get;set;}public List<string> Nifs{get;set;}=[];public List<Binding> Bindings{get;set;}=[];public List<Texture> Textures{get;set;}=[];}
 static string OptionalHash(string p){try{return Hash(p);}catch(Exception e)when(ImportFiles.Expected(e)){return "";}}
 static string Hash(string p){using var stream=System.IO.File.OpenRead(p);return Convert.ToHexString(SHA256.HashData(stream));}
 public void SaveProfile(string path){if(!path.EndsWith(".facepreview.json",StringComparison.OrdinalIgnoreCase))throw new InvalidDataException("Save face setup with .facepreview.json; NIF/DDS/TRI and preset files cannot be overwritten.");var scene=Require();string basePath=Path.GetDirectoryName(Path.GetFullPath(path))!;string Rel(string p)=>Path.GetRelativePath(basePath,p);var s=new Settings{HeadPartOffsets=scene.HeadPartOffsets.Count+scene.DeferredHeadPartOffsets.Count==0?null:scene.HeadPartOffsets.Concat(scene.DeferredHeadPartOffsets).ToList(),AssetHashes=SavedAssetHashes(scene,Rel),CustomTriSet=scene.CustomTriSet,ShowHair=scene.ShowHair,ExportedFaceNif=scene.ExportedNifPath==null?null:Rel(scene.ExportedNifPath),ExportedFaceHash=scene.ExportedNifPath==null?null:scene.SourceHashes.GetValueOrDefault(scene.ExportedNifPath),ResourceHashes=scene.Resources?.Origins.Where(o=>o.Sha256.Length==64).GroupBy(o=>o.Logical,StringComparer.OrdinalIgnoreCase).ToDictionary(g=>g.Key,g=>g.Last().Sha256,StringComparer.OrdinalIgnoreCase),ResourcePlugins=scene.ResourcePlugins.ToList(),RaceMenuNifHashes=scene.JslotPath==null?null:scene.Parts.Select(p=>p.Source).Where(p=>GameResources.CachedLogicalPath(p)==null).Distinct(StringComparer.OrdinalIgnoreCase).ToDictionary(Rel,p=>scene.SourceHashes.GetValueOrDefault(p)??OptionalHash(p)),RaceMenuPresetHash=scene.JslotHash,RaceMenuSelectedRace=scene.SelectedRaceId,RaceMenuDeclaredTopology=scene.JslotDeclaredTopology,RaceMenuReferenceConfirmed=scene.JslotReferenceConfirmed,RaceMenuPreset=scene.JslotPath==null?null:Rel(scene.JslotPath),RaceMenuRoot=scene.JslotRoot==null?null:Rel(scene.JslotRoot),TextureRoot=scene.TextureRoot==null?null:Rel(scene.TextureRoot),Nifs=scene.Parts.Where(p=>!scene.AutomaticSources.Contains(p.Source)).Select(p=>p.Source).Distinct(StringComparer.OrdinalIgnoreCase).Select(Rel).ToList(),Bindings=bindings.Concat(pendingBindings).Concat(scene.Parts.SelectMany(p=>p.AutoTriPaths.Select(t=>new Binding(p.Source,p.Name,t,false,scene.SourceHashes.GetValueOrDefault(p.Source)??OptionalHash(p.Source),OptionalHash(t))))).DistinctBy(b=>(b.Nif,b.Part,b.Tri,b.Manual)).Select(b=>b with{Nif=Rel(b.Nif),Tri=Rel(b.Tri),LogicalNif=b.LogicalNif??GameResources.CachedLogicalPath(b.Nif),LogicalTri=b.LogicalTri??GameResources.CachedLogicalPath(b.Tri)}).ToList(),Textures=scene.Parts.Where(p=>p.TexturePath.Length>0&&p.ManualTexturePath!=null).Select(p=>new Texture(Rel(p.Source),p.Name,Rel(p.TexturePath),GameResources.CachedLogicalPath(p.Source),GameResources.CachedLogicalPath(p.TexturePath))).Concat(pendingTextures.Select(t=>t with{Nif=Rel(t.Nif),Dds=Rel(t.Dds)})).DistinctBy(t=>(t.Nif,t.Part,t.Dds)).ToList()};string temp=path+Guid.NewGuid()+".tmp";try{System.IO.File.WriteAllText(temp,JsonSerializer.Serialize(s,new JsonSerializerOptions{WriteIndented=true}));System.IO.File.Move(temp,path,true);}finally{if(System.IO.File.Exists(temp))System.IO.File.Delete(temp);}}
}
