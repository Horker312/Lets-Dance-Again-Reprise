using System.IO;
using System.Windows;
using FaceAssets;
namespace DanceStudio;
public sealed partial class MainWindow {
 void DropError(Exception error)=>MessageBox.Show(this,UiText.Error(error.Message),Brand.Name,MessageBoxButton.OK,MessageBoxImage.Warning);
 void BindExplorerDrop(){
  ExplorerFileDrop.BindAsync(this,files=>files.All(FacialLibrary.IsSupported)||files.All(f=>ExplorerFileDrop.Ends(f,".tri"))||ExplorerFileDrop.Single(files,".danceproj",".jslot",".hkx",".wav",".xwm",".wxm",".facepreview.json",".nif",".xml"),async files=>{
   if(busy)return;string path=files[0];
   if(files.All(FacialLibrary.IsSupported)){timelineTabs.SelectedItem=facialTab;EnsureFacialEditor();await facialEditor!.ImportLibraryFiles(files);}
   else if(ExplorerFileDrop.Ends(path,".danceproj"))await OpenDroppedProject(path);
   else if(ExplorerFileDrop.Ends(path,".jslot"))await ImportPreviewFace(path);
   else if(files.All(f=>ExplorerFileDrop.Ends(f,".tri")))faceTools.ImportDroppedTris(files,this,message=>faceStatus.Text=message);
   else if(ExplorerFileDrop.Ends(path,".facepreview.json"))faceTools.ImportDroppedProfile(path);
   else if(ExplorerFileDrop.Ends(path,".nif")||ExplorerFileDrop.Ends(path,".xml"))await LoadDroppedRig(path);
   else await DropAsset(path,-1,0);
  },DropError);
 }
 async Task OpenDroppedProject(string path)=>await Guard(async()=>{if(dirty&&!ConfirmDiscard())return;var before=Project;await LoadProject(SongProject.Load(path));if(!ReferenceEquals(before,Project)){projectPath=path;RecentDialogPaths.RememberFile(RecentDialogPaths.Groups.Project,path);}});
 async Task LoadDroppedRig(string path)=>await Guard(async()=>{SetBusy(true,UiText.T("t0208"));await ChangeSkeleton(path);RecentDialogPaths.RememberFile(RecentDialogPaths.Groups.Skeleton,path);SetBusy(false,UiText.T("t0209"));});
 System.Windows.Controls.Button AssetDropButton(System.Windows.Controls.Button b,int row){ExplorerFileDrop.BindAsync(b,paths=>row==2?ExplorerFileDrop.Single(paths,".wav",".xwm",".wxm"):ExplorerFileDrop.Single(paths,".hkx"),paths=>DropAsset(paths[0],row,0),DropError);return b;}
 System.Windows.Controls.Button RigDropButton(System.Windows.Controls.Button b){ExplorerFileDrop.BindAsync(b,paths=>ExplorerFileDrop.Single(paths,".nif",".hkx",".xml",".json")&&!FacialLibrary.IsSupported(paths[0])&&!ExplorerFileDrop.Ends(paths[0],".facepreview.json"),paths=>LoadDroppedRig(paths[0]),DropError);return b;}
 internal async Task DropAsset(string path,int row,double start)=>await Guard(async()=>{
  if(busy)return;
  string ext=Path.GetExtension(path).ToLowerInvariant();
  bool audio=ext is ".wav" or ".xwm" or ".wxm";
  if(!audio&&ext!=".hkx")throw new InvalidDataException(UiText.T("dropUnsupported"));
  if(audio)row=2;
  else if(row is <0 or >1){var answer=MessageBox.Show(this,UiText.T("dropHkx"),Brand.Name,MessageBoxButton.YesNoCancel);if(answer==MessageBoxResult.Cancel)return;row=answer==MessageBoxResult.Yes?0:1;}
  var old=new[]{Project.Dance,Project.Camera,Project.Audio}[row];if(old.Path.Length>0&&MessageBox.Show(this,UiText.T("dropReplace"),Brand.Name,MessageBoxButton.YesNo)!=MessageBoxResult.Yes)return;
  Stop();await LoadAssetCandidate(path,row,start);
 });
}
