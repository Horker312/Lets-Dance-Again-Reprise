using System.IO;
using System.Windows.Documents;
using System.Windows;
using System.Windows.Controls;
using FacialStudio.OpenGl;
using Microsoft.Win32;
using FacialPresets;
using FaceAssets;
namespace FacialStudio;
public sealed partial class FacePreview:DockPanel {
 public FaceAssetPanel Assets{get;}
 readonly Expander advanced=new();

 public double MinimumDisplayHeight{get{double overhead=0;foreach(UIElement child in Children)if(!ReferenceEquals(child,viewport)&&child.Visibility!=Visibility.Collapsed){child.Measure(new Size(Math.Max(1,ActualWidth),double.PositiveInfinity));overhead+=child.DesiredSize.Height;}return Math.Max(MinHeight,viewport.MinHeight+overhead);}}
 // Keep the same controls and resource objects. Collapsed removes the complete
 // dock slot, including the header, content, margins and expander toggle.
 public void SetClipEditing(bool value){advanced.Visibility=value?Visibility.Collapsed:Visibility.Visible;}
 RaceMenuImport.Result? lastImport;string? resourceRoot;readonly TextBox importDetails=new(){IsReadOnly=true,TextWrapping=TextWrapping.Wrap,VerticalScrollBarVisibility=ScrollBarVisibility.Auto,MaxHeight=140};
 readonly TextBlock importSummary=new(){TextWrapping=TextWrapping.Wrap};readonly CheckBox hair=new(){IsChecked=true};
 FaceScene? textured;Preset? current;Morph? currentSolo;MorphResources? morphResources;readonly HashSet<string> searched=new(StringComparer.OrdinalIgnoreCase);public FaceScene? Scene=>textured;public string ResourceDetail {get;private set;}="";
 readonly FaceSurface viewport=new(){MinHeight=180};
 readonly TextBlock status=new(){Text=L.T("얼굴을 불러오세요."),TextWrapping=TextWrapping.Wrap};
 TriInspectionWindow? inspector;

 public string OpenGlDiagnostics=>viewport.Diagnostics;
 internal FaceSurface RenderSurface=>viewport;
 public FacePreview(){
 StartupLog.Stage("FacePreview constructor body entered");
 Assets=new FaceAssetPanel(SetScene,L.T,alwaysShowFace:true,morphChanged:RefreshMorphBindings,themeDialog:ThemeAssetDialog){Header=L.T("수동 리소스 연결"),IsExpanded=false};
 var buttons=new WrapPanel();SetDock(buttons,Dock.Top);Children.Add(buttons);
 Button Make(string name,Action action){var b=new Button{Content=L.T(name),Padding=new Thickness(5),Margin=new Thickness(2)};b.Click+=(_,_)=>{try{action();}catch(Exception e){status.Text=L.T("로딩 실패: ")+e.Message;importDetails.Text=e.ToString()+"\n"+importDetails.Text;}};return b;}
 buttons.Children.Add(Make("RaceMenu 프리셋 불러오기",OpenRaceMenu));
 var triButton=Make("사용자 TRI 추가",()=>{
  if(!HasFace)status.Text=L.T("TRI를 적용할 얼굴이 없습니다. RaceMenu 프리셋 또는 얼굴 NIF를 먼저 불러오세요.");
  else if(Importing)status.Text=L.T("얼굴 불러오기가 끝난 뒤 TRI를 추가하세요.");
  else Assets.PickManualTris(Window.GetWindow(this),message=>{if(!importerClosed)status.Text=message;});
 });buttons.Children.Add(triButton);ExplorerFileDrop.Bind(triButton,paths=>paths.All(p=>ExplorerFileDrop.Ends(p,".tri")),ImportDroppedTris,e=>status.Text=L.T(e.Message));
 hair.Content=L.T("머리카락 표시");hair.Margin=new Thickness(8,3,8,3);hair.VerticalAlignment=VerticalAlignment.Center;
 hair.Click+=(_,_)=>{if(textured!=null){textured.ShowHair=hair.IsChecked==true;viewport.SetHair(textured.ShowHair);}};
 buttons.Children.Add(hair);
 var align=Make("정렬하기",()=>{viewport.Yaw=MathF.PI;viewport.Pitch=0;FitScene();});
 align.ToolTip=L.T("얼굴을 정면으로 돌리고 화면에 맞춥니다.");
 buttons.Children.Add(align);
 var fov=new Slider{Minimum=25,Maximum=75,Value=viewport.FieldOfView,Width=76,
  VerticalAlignment=VerticalAlignment.Center,Margin=new Thickness(3,0,6,0),ToolTip=L.T("미리보기 시야각")};
 System.Windows.Automation.AutomationProperties.SetName(fov,L.T("미리보기 시야각"));
 fov.ValueChanged+=(_,e)=>{viewport.FieldOfView=(float)e.NewValue;viewport.Redraw();};
 var fovControls=new StackPanel{Orientation=Orientation.Horizontal,VerticalAlignment=VerticalAlignment.Center};
 fovControls.Children.Add(new TextBlock{Text="FOV",VerticalAlignment=VerticalAlignment.Center,Margin=new Thickness(5,0,0,0)});
 fovControls.Children.Add(fov);buttons.Children.Add(fovControls);
 InitializeImporter(buttons);
 ShowResourceRoot();
 var paths=new WrapPanel();var rootButton=Make("리소스 Data 폴더",ChooseRoot);paths.Children.Add(rootButton);ExplorerFileDrop.BindAsync(rootButton,files=>files.Length==1&&Directory.Exists(files[0]),async files=>{await ChangeResourceRootAsync(files[0]);},e=>status.Text=L.T(e.Message));paths.Children.Add(rootDisplay);
 var resourceSettings=new Expander{Header=L.T("리소스 경로 설정"),Content=paths};
 var diagnostics=new StackPanel();diagnostics.Children.Add(Make("진단 결과 저장",SaveDiagnostics));diagnostics.Children.Add(importDetails);diagnostics.Children.Add(BuildPartInspection());var detail=new Expander{Header=L.T("상세 진단"),Content=diagnostics};
 var overview=new Expander{Header=L.T("얼굴 불러오기 결과"),Content=importSummary,IsExpanded=false};
 var settings=new StackPanel();
 foreach(var panel in new UIElement[]{overview,detail,Assets,Make("TRI 단독 검사",()=>ShowTriInspector()),resourceSettings})settings.Children.Add(panel);
 advanced.Header=L.T("고급 기능");advanced.Content=new ScrollViewer{Content=settings,MaxHeight=210,VerticalScrollBarVisibility=ScrollBarVisibility.Auto};
 SetDock(advanced,Dock.Bottom);Children.Add(advanced);
 var graphicsError=new TextBlock{Visibility=Visibility.Collapsed,TextWrapping=TextWrapping.Wrap};
 viewport.Failed+=detail=>{graphicsError.Text=L.T("OpenGL 3.3 미리보기를 시작할 수 없습니다. 그래픽 드라이버를 확인해 주세요.");graphicsError.Visibility=Visibility.Visible;importDetails.Text+= "\nOpenGL: "+detail;};
 SetDock(status,Dock.Bottom);Children.Add(status);
 SetDock(graphicsError,Dock.Bottom);Children.Add(graphicsError);
 Children.Add(viewport);
 }
 static void ThemeAssetDialog(Window dialog){
  DanceStudio.StudioTheme.Window(dialog);
  dialog.Resources.MergedDictionaries.Add(new(){Source=new Uri("/FacialStudio;component/DialogTheme.xaml",UriKind.Relative)});
 }
 public RaceMenuImport.Result LoadRaceMenu(string path,string root,bool confirmed=false,string? exported=null){if(Importing)CancelImport();var result=RaceMenuImport.Load(path,root,confirmed,exported);if(result.Scene.Parts.Count==0)return result;lastImport=result;resourceRoot=root;result.Scene.ShowHair=hair.IsChecked==true;Assets.AdoptPresetScene(result.Scene);return result;}
 void ShowImport(RaceMenuImport.Result result){importDetails.Text=result.Summary+"\n"+string.Join("\n",result.Scene.Warnings.Except(result.Messages));var report=ImportOverview.Describe(result.Scene,result.Messages);importSummary.Inlines.Clear();foreach(var item in report){var run=new Run(L.T(item.Label)+": "+L.T(item.State));ToolTipService.SetToolTip(run,item.Detail);importSummary.Inlines.Add(run);importSummary.Inlines.Add(new LineBreak());}if(preparedImport?.Result==result)foreach(var notice in preparedImport.Notices.Where(ShowNotice)){importSummary.Inlines.Add(new LineBreak());importSummary.Inlines.Add(new Run(NoticeText(notice)));}RefreshConnectionSummary();}
 bool ShowNotice(ImportNotice notice)=>notice.Severity!=ImportSeverity.Information&&
  (notice.Code!="tri-missing"||textured!.Parts.Any(p=>p.Name==notice.Detail&&
   AutomaticFaceImport.Part(p.HeadPartType)==notice.Area&&!p.MorphNames.Any()));
 void RefreshConnectionSummary(){
  var scene=textured;
  if(scene?.Parts.Count>0){
   int warnings=ReferenceEquals(preparedImport?.Result.Scene,scene)?preparedImport!.Notices.Count(ShowNotice)+scene.TriConnectionIssues:0;
   if(!ReferenceEquals(preparedImport?.Result.Scene,scene))
    warnings=scene.Parts.Count(p=>p.VisibleInPreview && (p.Diffuse==null || (!p.MorphNames.Any()&&(p.HeadPartType==1||p.Lighting.Type==4||p.ExpressionTriReference.Length>0))))+scene.TriConnectionIssues;
   int names=scene.Parts.SelectMany(p=>p.MorphNames).Distinct(StringComparer.OrdinalIgnoreCase).Count();
   status.Text=L.F("얼굴 연결 완료 · 표정 모프 {0}종 · 기본 DDS {1}/{2} · 경고 {3}",names,scene.Parts.Count(p=>p.VisibleInPreview&&p.Opacity>0&&p.Diffuse!=null),scene.Parts.Count(p=>p.VisibleInPreview&&p.Opacity>0),warnings);
   if(ImportOverview.Describe(scene,scene.Warnings).Any(i=>i.Label=="텍스처"&&i.State=="부분 적용"))status.Text+=" · "+L.T("부분 적용");
   if(scene.ManualTriCount>0)status.Text+=" · "+L.F("사용자 TRI {0}개 연결됨",scene.ManualTriCount);
  }else status.Text=L.T("얼굴을 불러오세요.");
 }
 void SaveDiagnostics(){var d=new SaveFileDialog{Filter="Text|*.txt",FileName="Facial-Studio-face-diagnostics.txt"};if(d.ShowDialog(Window.GetWindow(this))==true)File.WriteAllText(d.FileName,BuildFaceDiagnostics());}
 internal string BuildFaceDiagnostics()=>(lastImport==null?importSummary.Text:string.Join("\n",ImportOverview.Describe(lastImport.Scene,lastImport.Messages).Select(i=>L.T(i.Label)+": "+L.T(i.State)+"\n"+i.Detail)))+
  "\n\n"+importDetails.Text+"\n\n"+FacePartDiagnostics.DescribeAssembly(textured?.Parts)+"\n\n"+string.Join("\n\n",textured?.Parts.Select(FacePartDiagnostics.Describe)??[])+"\n\n"+viewport.MaterialDiagnostics+"\n\n"+ImportFiles.BuildIdentity;
 public void ImportDroppedTris(string[] paths){if(Importing){status.Text=L.T("얼굴 불러오기가 끝난 뒤 TRI를 추가하세요.");return;}Assets.ImportDroppedTris(paths,Window.GetWindow(this),message=>{if(!importerClosed)status.Text=message;});}
 async void ChooseRoot(){var d=new OpenFolderDialog{Title=L.T("게임 Data 또는 추출한 리소스 폴더 선택")};if(RecentDialogPaths.Folder(d,Window.GetWindow(this),"facial-resource-root",resourceRoot)){await ChangeResourceRootAsync(d.FolderName);}else importProgress.Text=L.T("폴더 선택을 취소했습니다. 기존 설정은 유지됩니다.");}
 public Task<bool> ReconnectRoot(string root)=>ChangeResourceRootAsync(root);
 void InitializeResources(){if(textured==null)return;if(stagedMorphResources!=null&&ReferenceEquals(stagedResources,textured.Resources)){morphResources=stagedMorphResources;stagedMorphResources=null;searched.UnionWith(stagedMorphNames);ResourceDetail=string.Join("\n",morphResources.Notes);return;}try{if(textured.Resources!=null){morphResources=new MorphResources(textured.Resources);ResourceDetail=string.Join("\n",morphResources.Notes);}}catch(Exception e){ResourceDetail=e.Message;}}
 public bool CustomTriSet=>textured?.CustomTriSet==true;
 public IEnumerable<(string Category,string Name)> DeclaredMorphs=>morphResources?.Declared??[];
 internal string DescribeTriSources(string morph)=>string.Join("\n",(textured?.ManualSources(morph)??[]).Select(e=>
  L.F(e.Active?"활성 사용자 TRI · {0} · {1}":"이전 사용자 TRI · {0} · {1}",e.Part,e.Path)));
 public IEnumerable<string> RegistryPaths(){foreach(string root in new[]{resourceRoot,textured?.Resources?.Root}.OfType<string>().Distinct())yield return Path.Combine(root,"SKSE","Plugins","DanceStudio.MFEE.catalog.json");yield return Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.MyDocuments),"My Games","Skyrim Special Edition","SKSE","DanceStudio.MFEE.catalog.json");}
 public bool EnsureMorph(Morph morph,bool retry=false){if(morph.Backend!="MFEE"||textured==null||CustomTriSet)return Supports(morph);if(!retry&&!searched.Add(morph.Name))return Supports(morph);searched.Add(morph.Name);try{morphResources??=textured.Resources==null?null:new MorphResources(textured.Resources);var result=(morphResources??new MorphResources(new GameResources(Path.GetDirectoryName(textured.Parts[0].Source)!))).Connect(textured,morph.Name);ResourceDetail=result.ToString();importDetails.Text=(ResourceDetail+"\n"+importDetails.Text)[..Math.Min(32768,ResourceDetail.Length+1+importDetails.Text.Length)];if(result.Attached>0){textured.InvalidateGeometry();Update(current,currentSolo);RefreshConnectionSummary();}}catch(Exception e){ResourceDetail=e.Message;importDetails.Text=e.Message;}return Supports(morph);}
 public string PreviewState(Morph morph)=>L.T(IsMorphConnected(morph)?"연결됨":"연결 안됨");
 async void OpenRaceMenu(){var d=new OpenFileDialog{Filter="RaceMenu preset|*.jslot"};if(RecentDialogPaths.Open(d,Window.GetWindow(this),RecentDialogPaths.Groups.FaceProfile))await ImportRaceMenuAsync(d.FileName);}
 internal TriInspectionWindow ShowTriInspector(){
  if(inspector!=null){inspector.Activate();return inspector;}
  var window=new TriInspectionWindow{Owner=Window.GetWindow(this)};
  window.Closed+=(_,_)=>inspector=null;
  window.Show();
  return inspector=window;
 }
 public event Action? LoadedResources;
 void RefreshMorphBindings(){
  if(!committingImport&&Importing)CancelImport();
  Update(current,currentSolo);
  if(lastImport!=null)ShowImport(lastImport);else RefreshConnectionSummary();
  LoadedResources?.Invoke();
 }
 void SetScene(FaceScene? scene){
  if(!committingImport&&Importing)CancelImport();
  if(scene==null){lastImport=null;importSummary.Text="";importDetails.Text="";}
  else if(scene.JslotPath==null)lastImport=new(scene,scene.Warnings.ToList(),0,0);
  else if(!ReferenceEquals(lastImport?.Scene,scene))lastImport=new(scene,scene.Warnings.ToList(),0,0);
  hair.IsChecked=scene?.ShowHair??true;
  bool changed=!ReferenceEquals(textured,scene);
  textured=scene;RefreshRacePicker(scene);
  if(changed){RefreshInspection(scene);morphResources=null;searched.Clear();InitializeResources();}
  viewport.SetScene(scene?.Parts??[],scene?.ShowHair??true);
  if(changed)FitScene();
  Update(current,currentSolo);if(lastImport!=null)ShowImport(lastImport);else RefreshConnectionSummary();
  LoadedResources?.Invoke();QueueManualResourceConnection(scene);
 }
 void FitScene(){
  if(textured==null)return;
  var candidates=textured.Parts;
  var head=candidates.FirstOrDefault(p=>p.HeadPartType==1)
   ??candidates.Where(p=>p.Lighting.Type==4).MaxBy(p=>p.Reference.Length);
  viewport.Fit(head==null?candidates:[head]);
 }
 public bool Supports(Morph morph){if(morph.Backend=="MFG"&&morph.Id.StartsWith("modifier:")&&int.TryParse(morph.Id.Split(':')[1],out int modifier)&&modifier>=14)return false;return IsMorphConnected(morph);}
 public bool IsMorphConnected(Morph morph){string? n=morph.Backend=="MFG"?TriFace.MfgName(morph.Id):morph.Name;return n!=null&&textured?.Parts.Any(p=>p.HasMorph(n))==true;}
 public IEnumerable<string> AvailableNames=>(textured?.Parts.SelectMany(p=>p.MorphNames)??[]).Distinct(StringComparer.OrdinalIgnoreCase).OrderBy(x=>x);
 public bool HasFace=>textured?.Parts.Count>0;
 public void Update(Preset? preset,Morph? solo){
  current=preset;currentSolo=solo;
  if(textured==null)return;
  if(solo!=null&&preset!=null){
   var copy=FacialTimeline.Copy(preset);
   foreach(var channel in copy.Channels.Values)channel.Morphs.RemoveAll(m=>m.Backend!=solo.Backend||m.Id!=solo.Id);
   textured.Apply(copy);
  }else textured.Apply(preset);
  viewport.Redraw();
 }
}
