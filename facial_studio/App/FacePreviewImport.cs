using System.IO;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using FaceAssets;
using FacialPresets;
namespace FacialStudio;
public sealed partial class FacePreview {
 readonly SemaphoreSlim importWorker=new(1,1);CancellationTokenSource? importCancellation;long importGeneration;bool importerClosed,committingImport;
 readonly TextBlock importProgress=new(){TextWrapping=TextWrapping.Wrap};readonly Button cancelImport=new(),retryImport=new(),generatedImport=new(),racePicker=new();
 string lastImportStage="preset";string? lastSlot,lastRoot;PreparedFace? preparedImport;MorphResources? stagedMorphResources;GameResources? stagedResources;string[] stagedMorphNames=[];
 public bool Importing=>importCancellation!=null;
 public IReadOnlyList<ImportNotice> ImportNotices=>preparedImport?.Notices??[];
 void InitializeImporter(Panel buttons){cancelImport.Content=L.T("불러오기 취소");retryImport.Content=L.T("다시 검색");generatedImport.Content=L.T("생성 부품 로그 확인");cancelImport.Visibility=retryImport.Visibility=generatedImport.Visibility=Visibility.Collapsed;buttons.Children.Add(cancelImport);buttons.Children.Add(retryImport);buttons.Children.Add(generatedImport);racePicker.Content=L.T("종족 선택");racePicker.Visibility=Visibility.Collapsed;buttons.Children.Add(racePicker);buttons.Children.Add(importProgress);racePicker.Click+=async(_,_)=>await ChoosePlayerRace();
  cancelImport.Click+=(_,_)=>CancelImport();retryImport.Click+=async(_,_)=>{await RetryRaceMenuAsync();};generatedImport.Click+=async(_,_)=>{if(lastSlot!=null&&MessageBox.Show(Window.GetWindow(this),L.T("현재 프리셋에 대응하는 게임 세션의 생성 로그인지 확인해주세요. 다른 세션의 ID라면 눈·눈썹이 잘못 연결될 수 있습니다. 이 로그를 사용할까요?"),L.T("생성 부품 확인"),MessageBoxButton.YesNo)==MessageBoxResult.Yes)await RetryRaceMenuAsync(allowGenerated:true);};
  AllowDrop=true;PreviewDragOver+=(_,e)=>{if(e.Data.GetData(DataFormats.FileDrop) is string[] paths&&paths.Length==1&&Path.GetExtension(paths[0]).Equals(".jslot",StringComparison.OrdinalIgnoreCase)){e.Effects=DragDropEffects.Copy;e.Handled=true;}};
  PreviewDrop+=async(_,e)=>{if(e.Data.GetData(DataFormats.FileDrop) is string[] paths&&paths.Length==1&&Path.GetExtension(paths[0]).Equals(".jslot",StringComparison.OrdinalIgnoreCase)){e.Handled=true;await ImportRaceMenuAsync(paths[0]);}};
 }
 async Task RetryRaceMenuAsync(bool allowGenerated=false){
  if(lastSlot is not string slot||Importing)return;
  var scene=Scene;
  bool same=scene?.JslotPath is string old&&old.Equals(slot,StringComparison.OrdinalIgnoreCase);
  await ImportRaceMenuAsync(slot,lastRoot,same?scene!.ExportedNifPath:null,allowGenerated:allowGenerated,reconnect:same,reuseRace:true);
 }
 void SetImportControls(bool busy){Assets.IsEnabled=!busy;racePicker.IsEnabled=!busy;retryImport.IsEnabled=!busy;generatedImport.IsEnabled=!busy;cancelImport.Visibility=busy?Visibility.Visible:Visibility.Collapsed;}
 void RefreshRacePicker(FaceScene? scene){racePicker.Visibility=scene?.JslotPath!=null&&scene.PlayerRaces.Length>0?Visibility.Visible:Visibility.Collapsed;racePicker.Content=L.T("종족 선택")+(scene?.EvaluatedRaceId is string id?" · "+(scene.PlayerRaces.FirstOrDefault(r=>r.Id==id)?.EditorId??id):"");}
 async Task ChoosePlayerRace(){
  var scene=Scene;if(Importing||scene?.JslotPath is not string slot||scene.PlayerRaces.Length==0)return;
  var id=ShowRaceDialog(scene.PlayerRaces,scene.SelectedRaceId??"",false);
  if(id==null||Importing||!ReferenceEquals(scene,Scene))return;
  if(string.Equals(id,scene.SelectedRaceId??"",StringComparison.OrdinalIgnoreCase))return;
  if((scene.ExportedNifPath!=null||scene.GeometryEquivalentExportPath!=null)&&MessageBox.Show(Window.GetWindow(this),L.T("종족을 다시 평가하려면 내보낸 얼굴 NIF 대신 프리셋 모프를 사용해야 합니다. 계속할까요?"),L.T("종족 선택"),MessageBoxButton.YesNo)!=MessageBoxResult.Yes)return;
  await ImportRaceMenuAsync(slot,scene.JslotRoot,allowGenerated:false,reconnect:true,selectedRace:id);
 }
 string? ShowRaceDialog(FaceScene.RaceChoice[] choices,string? initial,bool importing,string? path=null,CancellationToken token=default,string? gender=null)=>
  RacePickerDialog.Show(Window.GetWindow(this),choices,initial,new(L.T("종족 선택"),L.T("프리셋을 만든 플레이 가능 종족을 선택하세요. 호환이 확인되지 않은 종족은 얼굴형이 달라질 수 있습니다."),L.T("자동 판별"),L.T("HeadPart 호환 미확인"),L.T(importing?"얼굴 불러오기":"적용"),L.T("취소"),L.T("플레이 가능 종족을 찾지 못했습니다. 자동 판별로 계속하거나 리소스 환경을 확인하세요.")),ThemeAssetDialog,path,token,gender==null?null:L.T("성별 (추정)")+": "+L.T(gender switch{"female"=>"여성","male"=>"남성",_=>"미확인"}));
 public void RefreshImportLanguage(){RefreshRacePicker(Scene);cancelImport.Content=L.T("불러오기 취소");retryImport.Content=L.T("다시 검색");generatedImport.Content=L.T("생성 부품 로그 확인");ShowResourceRoot();if(Importing)importProgress.Text=L.T(StageLabel(lastImportStage));else if(lastImport!=null)ShowImport(lastImport);else RefreshConnectionSummary();}
 public void CancelImport(){++importGeneration;importCancellation?.Cancel();importCancellation=null;SetImportControls(false);importProgress.Text=L.T("불러오기를 취소했습니다. 이전 얼굴과 편집 내용은 유지됩니다.");}
 public void CloseImporter(){CancelStartupResources();importerClosed=true;++importGeneration;importCancellation?.Cancel();importCancellation=null;}
 static string StageLabel(string name)=>name switch{"preset"=>"프리셋을 확인하고 있습니다...","environment"=>"활성 리소스 환경을 확인하고 있습니다...","plugins"=>"플러그인과 HeadPart를 해석하고 있습니다...","headparts"=>"얼굴 부품 정보를 확인하고 있습니다...","race"=>"종족을 선택해주세요.","parts"=>"메시·TRI·텍스처를 연결하고 있습니다...","exported"=>"확인된 얼굴 NIF를 연결하고 있습니다...","morphs"=>"표정 미리보기를 준비하고 있습니다...",_=>"리소스 무결성을 확인하고 있습니다..."};
 public async Task<bool> ImportRaceMenuAsync(string path,string? root=null,string? selectedExport=null,bool allowGenerated=false,bool reconnect=false,string? selectedRace=null,bool reuseRace=false,bool promptForRace=true){
  CancelStartupResources();
  if(importerClosed)return false;
  try{path=Path.GetFullPath(path);}catch(Exception error)when(ImportFiles.Expected(error)){
   LogImport("Preset path",error);importProgress.Text=L.T("얼굴 리소스에 접근하지 못했습니다. 경로·접근 권한을 확인하거나 다시 검색해주세요. 이전 작업은 유지됩니다.");return false;
  }
  if(!reconnect&&Importing&&lastSlot==path&&root==lastRoot&&selectedExport==null)return false;
  importCancellation?.Cancel();var cancellation=new CancellationTokenSource();importCancellation=cancellation;long generation=++importGeneration;lastSlot=path;bool entered=false;SetImportControls(true);
  try{
  try{root??=resourceRoot??GameResources.Detect();}catch(Exception e)when(ImportFiles.Expected(e)){LogImport("Environment",e);importProgress.Text=L.T("리소스 환경을 확인하지 못했습니다. Data 폴더를 선택하거나 다시 검색해주세요.");retryImport.Visibility=Visibility.Visible;return false;}lastRoot=root;
  if(root==null){var d=new Microsoft.Win32.OpenFolderDialog{Title=L.T("게임 Data 또는 추출한 리소스 폴더 선택")};if(d.ShowDialog(Window.GetWindow(this))!=true){if(generation==importGeneration)CancelImport();return false;}root=d.FolderName;if(importerClosed||generation!=importGeneration||cancellation.IsCancellationRequested)return false;lastRoot=root;}
  retryImport.Visibility=generatedImport.Visibility=Visibility.Collapsed;
  // File identity alone never authorizes carrying manual resources into a new preset.
  var reconnectState=reconnect?Assets.CaptureExpressionState():null;FaceAssetPanel.Snapshot? reconnected=null;
  var previewMorphs=current?.Channels.Values.SelectMany(c=>c.Morphs).Where(m=>m.Enabled).Select(m=>new Morph{Backend=m.Backend,Id=m.Id,Name=m.Name,Strength=m.Strength,Enabled=m.Enabled}).ToArray()??[];
  var progress=new Progress<string>(stage=>{if(!importerClosed&&generation==importGeneration){lastImportStage=stage;importProgress.Text=L.T(StageLabel(stage));}});
  var priorScene=Scene;
  bool choose=promptForRace&&selectedRace==null&&(selectedExport==null||reconnect||reuseRace);
  string? raceId=selectedRace??(!choose&&reconnect?priorScene?.SelectedRaceId:null);
  string? SelectRace(RaceMenuImport.RaceSelection request)=>Dispatcher.Invoke(()=>{
   if(importerClosed||generation!=importGeneration||cancellation.IsCancellationRequested)return null;
   if((reuseRace||reconnect)&&RaceMenuImport.TryReuseRace(priorScene,request,out var saved))return saved;
   return ShowRaceDialog(request.Choices,request.SuggestedRaceId,true,request.PresetPath,cancellation.Token,request.Gender);
  },System.Windows.Threading.DispatcherPriority.Normal,cancellation.Token);
  var context=new ImportContext{Cancellation=cancellation.Token,Progress=progress,AcceptDeclaredTopology=true,AllowUnprovenGeneratedIds=allowGenerated,SelectedRaceId=raceId,
   SelectRace=choose?SelectRace:null};
  (PreparedFace Face,FaceAssetPanel.Snapshot? Reconnected) PrepareCurrent(string? selected){
   var validRoot=ResourceRootPreference.Validate(root!);
   // Only the explicitly supplied path (e.g. reconnecting the current scene) is used.
   var next=AutomaticFaceImport.Prepare(path,validRoot,context,selected,selected!=null,previewMorphs);
   FaceAssetPanel.Snapshot? snapshot=null;
   if(reconnectState?.Scene?.JslotPath is string priorSlot&&priorSlot.Equals(path,StringComparison.OrdinalIgnoreCase)){
    snapshot=FaceAssetPanel.PrepareReconnection(next.Result.Scene,reconnectState,context);
    next.Result.Scene.Resources!.VerifyCurrent();

   }
   return (next,snapshot);
  }
  void Verify(PreparedFace face){
   face.Result.Scene.Resources!.VerifyCurrent();
   var scene=face.Result.Scene;
   if(ImportFiles.Digest(path)!=scene.JslotHash)throw new IOException("Preset changed before preview commit");
   if((scene.ExportedNifPath??scene.GeometryEquivalentExportPath) is string export &&
      (!scene.SourceHashes.TryGetValue(export,out var hash)||!hash.Equals(ImportFiles.Digest(export),StringComparison.OrdinalIgnoreCase)))
    throw new IOException("Exported NIF changed before preview commit");
  }
  await importWorker.WaitAsync(cancellation.Token);entered=true;
   var (next,snapshot)=await Task.Run(()=>PrepareCurrent(selectedExport),cancellation.Token);reconnected=snapshot;
   cancellation.Token.ThrowIfCancellationRequested();
   await Task.Run(()=>Verify(next),cancellation.Token);
   if(importerClosed||generation!=importGeneration||cancellation.IsCancellationRequested||(reconnect&&!ReferenceEquals(priorScene,Scene)))return false;
   if(next.Result.Scene.Parts.Count==0){
    importDetails.Text=next.Result.Summary;
    importProgress.Text=L.T("표시할 수 있는 얼굴 부품이 없습니다. 이전 작업을 유지합니다. 필요하면 기존 수동 리소스 연결을 이용해 주세요.");
    retryImport.Visibility=Visibility.Visible;
    generatedImport.Visibility=next.Notices.Any(n=>n.Code=="generated-identity")?Visibility.Visible:Visibility.Collapsed;
    return false;
   }
   var old=Assets.CaptureState();var previous=lastImport;var previousRoot=resourceRoot;var oldPrepared=preparedImport;
   try{committingImport=true;stagedResources=next.Result.Scene.Resources;stagedMorphResources=next.MorphResources;stagedMorphNames=previewMorphs.Where(m=>m.Backend=="MFEE").Select(m=>m.Name).ToArray();preparedImport=next;resourceRoot=root;lastImport=next.Result;next.Result.Scene.ShowHair=hair.IsChecked==true;if(reconnected!=null)Assets.RestoreState(reconnected);else Assets.AdoptPresetScene(next.Result.Scene);ShowImport(next.Result);}catch{lastImport=previous;resourceRoot=previousRoot;preparedImport=oldPrepared;try{Assets.RestoreState(old);}catch(Exception restore){LogImport("Rollback",restore);}throw;}finally{committingImport=false;}
   int warnings=next.Notices.Count(n=>n.Severity==ImportSeverity.Warning),confirmations=next.Notices.Count(n=>n.Severity==ImportSeverity.NeedsConfirmation);importProgress.Text="";retryImport.Visibility=warnings+confirmations>0?Visibility.Visible:Visibility.Collapsed;generatedImport.Visibility=next.Notices.Any(n=>n.Code=="generated-identity")?Visibility.Visible:Visibility.Collapsed;RememberResourceRoot(root);
   if(selectedExport!=null&&next.Result.Scene.ExportedNifPath is string explicitNif)try{await Task.Run(()=>FaceAssociations.Remember(path,explicitNif,next.Result.Scene.Resources!,next.Result.Scene.JslotHash,next.Result.Scene.SourceHashes[explicitNif]),cancellation.Token);}
   catch(Exception e)when(e is OperationCanceledException||ImportFiles.Expected(e)){LogImport("Save NIF association",e);}
   return true;
  }catch(OperationCanceledException){if(!importerClosed&&generation==importGeneration)importProgress.Text=L.T("불러오기를 취소했습니다. 이전 얼굴과 편집 내용은 유지됩니다.");return false;}catch(OutOfMemoryException e){if(!importerClosed&&generation==importGeneration){LogImport("Actual allocation failure",e);importProgress.Text=L.T("실제 메모리 할당에 실패했습니다. 이전 얼굴과 편집 내용은 유지됩니다.");retryImport.Visibility=Visibility.Visible;}return false;}catch(Exception e)when(ImportFiles.Expected(e)||e is System.Reflection.TargetInvocationException){if(!importerClosed&&generation==importGeneration){LogImport("Import",e);importDetails.Text=e+"\n"+importDetails.Text;importProgress.Text=L.T(e is System.Text.Json.JsonException or InvalidDataException or FormatException?"프리셋 또는 얼굴 리소스를 해석하지 못했습니다. 원본 파일과 활성 모드를 확인해주세요. 이전 작업은 유지됩니다.":"얼굴 리소스에 접근하지 못했습니다. 경로·접근 권한을 확인하거나 다시 검색해주세요. 이전 작업은 유지됩니다.");retryImport.Visibility=Visibility.Visible;}return false;
  }finally{if(entered)importWorker.Release();if(!importerClosed&&generation==importGeneration){importCancellation=null;SetImportControls(false);}cancellation.Dispose();}
 }
 public async Task<bool> ImportGameFaceAsync(string path){
  CancelStartupResources();
  if(importerClosed)return false;
  importCancellation?.Cancel();
  using var cancellation=new CancellationTokenSource();
  importCancellation=cancellation;
  long generation=++importGeneration;
  SetImportControls(true);
  importProgress.Text=L.T("게임에서 내보낸 얼굴을 불러오고 있습니다...");
  var old=Assets.CaptureState();
  var expressionState=Assets.CaptureExpressionState();
  bool entered=false;
  try{
   await importWorker.WaitAsync(cancellation.Token);
   entered=true;
   string? root=resourceRoot;
   var (scene,bindings)=await Task.Run(()=>{
    if(root==null)try{root=GameResources.Detect();}catch(Exception e)when(ImportFiles.Expected(e)){LogImport("Capture resource root",e);}
    var loaded=GameFaceCapture.Load(path,root,cancellation.Token);

    return (loaded,FaceAssetPanel.CarryExpressionBindings(loaded,expressionState,cancellation.Token));
   },cancellation.Token);
   if(importerClosed||generation!=importGeneration||cancellation.IsCancellationRequested)return false;
   var previous=lastImport;
   var previousPrepared=preparedImport;
   try{
    committingImport=true;

    scene.ShowHair=hair.IsChecked==true;
    preparedImport=null;
    Assets.AdoptImportedScene(scene,bindings);
    var report=new RaceMenuImport.Result(scene,scene.Warnings.ToList(),0,0);
    lastImport=report;
    ShowImport(report);
   }catch{
    lastImport=previous;
    preparedImport=previousPrepared;
    Assets.RestoreState(old);
    throw;
   }finally{committingImport=false;}
   lastSlot=null;lastRoot=null;
   importProgress.Text="";
   retryImport.Visibility=generatedImport.Visibility=Visibility.Collapsed;
   return true;
  }catch(OperationCanceledException){return false;}
  catch(Exception e)when(ImportFiles.Expected(e)){
   if(!importerClosed&&generation==importGeneration){
    LogImport("Game face import",e);
    importProgress.Text=L.T("게임 얼굴을 불러오지 못했습니다. 이전 작업은 유지됩니다.");
   }
   return false;
  }finally{
   if(entered)importWorker.Release();
   if(!importerClosed&&generation==importGeneration){
    importCancellation=null;
    SetImportControls(false);
   }
  }
 }
 static string NoticeText(ImportNotice notice){string area=L.T(notice.Area switch{"face"=>"얼굴","eyes"=>"눈","hair"=>"머리카락","brows"=>"눈썹",_=>"얼굴 부품"});string action=L.T(notice.Code switch{"texture-missing"=>"텍스처가 없어 중립 재질로 표시합니다. 다시 검색하거나 DDS를 수동 연결할 수 있습니다.","tri-missing"=>"표정 TRI가 없어 이 부위의 변형이 제한됩니다. 다시 검색하거나 호환 TRI를 연결해주세요.","geometry-audit"=>"비정상 좌표 또는 검증되지 않은 부착 좌표계가 발견되었습니다. 상세 진단을 확인해주세요.","generated-identity"=>"생성된 부품의 세션을 확인하지 못했습니다. 생성 부품 로그 확인 또는 기존 수동 리소스 연결을 이용해주세요.",_=>"일부 얼굴형을 복원하지 못했습니다. 상세 진단을 확인하거나 대응하는 내보낸 NIF를 연결해주세요."});return L.T(notice.Severity==ImportSeverity.Warning?"경고":"확인 필요")+" · "+area+": "+action;}
 internal static void LogImport(string stage,Exception error){try{var folder=Path.Combine(Path.GetDirectoryName(L.SettingsPath)!,"Logs");Directory.CreateDirectory(folder);File.AppendAllText(Path.Combine(folder,"face-import.log"),DateTimeOffset.Now.ToString("O")+" "+stage+" "+error+"\n");}catch(IOException){}catch(UnauthorizedAccessException){}}
}
