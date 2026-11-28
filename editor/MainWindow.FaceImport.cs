using System.IO;
using System.Windows;
using System.Windows.Controls;
using FaceAssets;
using FacialPresets;
using FacialStudio;
using Microsoft.Win32;

namespace DanceStudio;

public sealed partial class MainWindow
{
    readonly TextBlock faceStatus = new() { TextWrapping=TextWrapping.Wrap, Foreground=StudioTheme.Muted };
    readonly Button cancelFace = new() { Visibility=Visibility.Collapsed };
    readonly Button addFaceTri = new() { IsEnabled=false };
    readonly Button faceRacePicker = new() { Visibility=Visibility.Collapsed, IsEnabled=false };
    readonly TextBlock faceRaceStatus = new() { TextWrapping=TextWrapping.Wrap, Foreground=StudioTheme.Muted, Visibility=Visibility.Collapsed };
    readonly TextBox faceDetails = new()
    {
        IsReadOnly=true, TextWrapping=TextWrapping.Wrap, MaxHeight=180,
        VerticalScrollBarVisibility=ScrollBarVisibility.Auto
    };
    CancellationTokenSource? faceImport;
    PreparedFace? committingFace;
    MorphResources? faceMorphs;
    readonly HashSet<string> checkedMorphs = new(StringComparer.OrdinalIgnoreCase);

    StackPanel BuildFacePanel()
    {
        var panel = new StackPanel();
        var actions = new WrapPanel();
        panel.Children.Add(actions);
        actions.Children.Add(Button(UiText.T("faceLoadPreset"),PickFacePreset));
        faceRacePicker.Content=UiText.T("faceRacePicker");
        faceRacePicker.Click+=async(_,_)=>await ChoosePreviewRace();
        actions.Children.Add(faceRacePicker);
        actions.Children.Add(Button("생성 부품 로그 확인",async()=>{
            if(faceTools.Scene?.JslotPath is string slot&&faceTools.Scene.JslotRoot is string root&&
                MessageBox.Show(this,"현재 프리셋과 같은 게임 세션의 생성 로그입니까? 다른 세션이면 부품이 잘못 연결될 수 있습니다.",Brand.Name,MessageBoxButton.YesNo)==MessageBoxResult.Yes)
                await ImportPreviewFace(slot,root,faceTools.Scene.ExportedNifPath,allowGenerated:true,reconnect:true);
        }));
        actions.Children.Add(Button("얼굴 단독 미리보기",ShowIndependentFace));
        addFaceTri.Content=UiText.T("faceAddTri");
        addFaceTri.Click+=(_,_)=>faceTools.PickManualTris(this,message=>faceStatus.Text=message);
        actions.Children.Add(addFaceTri);
        ExplorerFileDrop.Bind(addFaceTri,files=>files.All(f=>ExplorerFileDrop.Ends(f,".tri")),files=>faceTools.ImportDroppedTris(files,this,message=>faceStatus.Text=message),DropError);
        cancelFace.Content=UiText.T("faceCancel");
        cancelFace.Click+=(_,_)=>faceImport?.Cancel();
        actions.Children.Add(cancelFace);
        panel.Children.Add(faceStatus);
        panel.Children.Add(faceRaceStatus);
        panel.Children.Add(faceZoom);
        faceTools.Header=UiText.T("faceAdvanced");
        panel.Children.Add(faceTools);
        var details=new StackPanel();
        details.Children.Add(Button(UiText.T("faceSaveDiagnostics"),SavePreviewFaceDiagnostics));
        details.Children.Add(faceDetails);
        ((Panel)faceTools.Content).Children.Add(new Expander {Header=UiText.T("faceDetails"),Content=details});
        ShowFaceStatus();
        return panel;
    }

    void SavePreviewFaceDiagnostics()
    {
        var dialog=new SaveFileDialog{Filter="Text (*.txt)|*.txt",FileName="Dance-Studio-face-diagnostics.txt"};
        if(!RecentDialogPaths.Save(dialog,this,RecentDialogPaths.Groups.DiagnosticsReport))return;
        try { SongProject.AtomicWrite(dialog.FileName,BuildPreviewFaceDiagnostics()); }
        catch(Exception error)when(ImportFiles.Expected(error))
        {
            StartupDiagnostics.Error("Face diagnostics",error);
            MessageBox.Show(this,UiText.T("t0128"),Brand.Name,MessageBoxButton.OK,MessageBoxImage.Warning);
        }
    }

    internal string BuildPreviewFaceDiagnostics()=>faceDetails.Text+"\n\n"+FacePartDiagnostics.DescribeAssembly(faceScene?.Parts)+"\n\n"+
        string.Join("\n\n",faceScene?.Parts.Select(FacePartDiagnostics.Describe)??[])+"\n\n"+
        stage.RenderSurface.MaterialDiagnostics+"\n\n"+ImportFiles.BuildIdentity;

    async void PickFacePreset()
    {
        var dialog = new OpenFileDialog { Filter="RaceMenu (*.jslot)|*.jslot", Title=UiText.T("faceLoadPreset") };
        if (RecentDialogPaths.Open(dialog,this,"face-racemenu"))
            await ImportPreviewFace(dialog.FileName);
    }

    async Task ChoosePreviewRace()
    {
        var scene=faceTools.Scene;
        if(faceImport!=null||scene?.JslotPath is not string slot||scene.PlayerRaces.Length==0)return;
        var id=ShowPreviewRaceDialog(scene.PlayerRaces,scene.SelectedRaceId??"",false);
        if(id==null||!ReferenceEquals(scene,faceTools.Scene)||faceImport!=null)return;
        if(id.Equals(scene.SelectedRaceId??"",StringComparison.OrdinalIgnoreCase))return;
        if((scene.ExportedNifPath!=null||scene.GeometryEquivalentExportPath!=null)&&
            MessageBox.Show(this,UiText.T("faceRaceExportWarning"),UiText.T("faceRacePicker"),MessageBoxButton.YesNo,MessageBoxImage.Warning)!=MessageBoxResult.Yes)return;
        await ImportPreviewFace(slot,scene.JslotRoot,reconnect:true,selectedRace:id);
    }

    string? ShowPreviewRaceDialog(FaceScene.RaceChoice[] choices,string? initial,bool importing,string? path=null,CancellationToken token=default,string? gender=null)=>
        RacePickerDialog.Show(this,choices,initial,new(UiText.T("faceRacePicker"),UiText.T("faceRacePrompt"),UiText.T("faceRaceAuto"),
            UiText.T("faceRaceCompatibility"),UiText.T(importing?"faceLoadPreset":"faceRaceApply"),UiText.T("faceRaceCancel"),UiText.T("faceRaceNoRaces")),StudioTheme.Window,path,token,gender==null?null:UiText.T("faceRaceGender")+": "+UiText.T(gender switch{"female"=>"faceRaceFemale","male"=>"faceRaceMale",_=>"faceRaceUnknownSex"}));

    internal async Task<bool> ImportPreviewFace(string path, string? root=null,
        string? selectedExport=null,bool allowGenerated=false,bool reconnect=false,string? selectedRace=null,bool promptForRace=true)
    {
        faceImport?.Cancel();
        var cancellation = new CancellationTokenSource();
        faceImport=cancellation;
        var token=cancellation.Token;
        cancelFace.Visibility=Visibility.Visible;
        faceTools.IsEnabled=addFaceTri.IsEnabled=faceRacePicker.IsEnabled=false;
        faceStatus.Text=UiText.T("facePreparing");
        try
        {
            path=Path.GetFullPath(path);
            var priorScene=faceTools.Scene;
            bool samePreset=priorScene?.JslotPath is string previousPath&&previousPath.Equals(path,StringComparison.OrdinalIgnoreCase);
            if(reconnect&&!samePreset)throw new InvalidDataException("Race re-evaluation requires the current RaceMenu preset.");
            var reconnectState=reconnect?faceTools.CaptureExpressionState():null;
            // null means reuse the current same-preset choice; empty string explicitly restores automatic inference.
            bool choose=promptForRace&&selectedRace==null&&(selectedExport==null||reconnect);
            string? raceId=selectedRace??(!choose&&samePreset&&(reconnect||!promptForRace)?priorScene?.SelectedRaceId:null);
            root ??= await Task.Run(GameResources.Detect,token);
            if (!IsCurrent()) return false;
            if (root==null)
            {
                var folder=new OpenFolderDialog {Title=UiText.T("faceDataFolder")};
                if (!RecentDialogPaths.Folder(folder,this,"face-game-data")) return false;
                root=folder.FolderName;
            }
            if (Directory.Exists(Path.Combine(root,"Data")) && File.Exists(Path.Combine(root,"Data","Skyrim.esm")))
                root=Path.Combine(root,"Data");
            var morphs=Project.FacialTracks.SelectMany(track=>track.Clip is {} clip
                ? clip.Keys.SelectMany(key=>key.State.Channels.Values.SelectMany(channel=>channel.Morphs))
                : track.Preset.Channels.Values.SelectMany(channel=>channel.Morphs))
                .Where(morph=>morph.Backend=="MFEE"&&morph.Enabled)
                .DistinctBy(morph=>morph.Name,StringComparer.OrdinalIgnoreCase)
                .Select(morph=>new Morph{Backend=morph.Backend,Id=morph.Id,Name=morph.Name}).ToArray();
            var progress = new Progress<string>(stageName=>
            {
                if(IsCurrent())faceStatus.Text=UiText.T(stageName switch
                {
                    "plugins" or "environment"=>"faceImportResources",
                    "exported"=>"faceImportExport",
                    "race"=>"faceRacePrompt",
                    "morphs" or "validation"=>"faceImportValidation",
                    _=>"facePreparing"
                });
            });
            string? SelectRace(RaceMenuImport.RaceSelection request)=>Dispatcher.Invoke(()=>
                {
                    if(!IsCurrent())return null;
                    if(reconnect&&RaceMenuImport.TryReuseRace(priorScene,request,out var saved))return saved;
                    return ShowPreviewRaceDialog(request.Choices,request.SuggestedRaceId,true,request.PresetPath,token,request.Gender);
                },
                System.Windows.Threading.DispatcherPriority.Normal,token);
            var context=new ImportContext {Cancellation=token,Progress=progress,AcceptDeclaredTopology=true,AllowUnprovenGeneratedIds=allowGenerated,
                SelectedRaceId=raceId,SelectRace=choose?SelectRace:null};
            var (prepared,reconnected)=await Task.Run(()=>
            {
                var next=AutomaticFaceImport.Prepare(path,root,context,selectedExport,selectedExport!=null,morphs);
                FaceAssetPanel.Snapshot? snapshot=null;
                if(reconnectState?.Scene is {} oldScene)
                {
                    next.Result.Scene.ShowHair=oldScene.ShowHair;
                    snapshot=FaceAssetPanel.PrepareReconnection(next.Result.Scene,reconnectState,context);
                }
                return (next,snapshot);
            },token);
            if(!IsCurrent())return false;
            var scene=prepared.Result.Scene;
            if(scene.Parts.Count==0)throw new InvalidDataException("No supported face parts.");
            await Task.Run(()=>
            {
                scene.Resources!.VerifyCurrent();
                if(!StringComparer.OrdinalIgnoreCase.Equals(ImportFiles.Digest(path),scene.JslotHash) ||
                   (scene.ExportedNifPath??scene.GeometryEquivalentExportPath) is string export && !StringComparer.OrdinalIgnoreCase.Equals(
                       ImportFiles.Digest(export),scene.SourceHashes.GetValueOrDefault(export)))
                    throw new IOException("Face files changed during import.");
            },token);
            if(!IsCurrent()||(reconnect&&!ReferenceEquals(priorScene,faceTools.Scene)))return false;
            var previous=faceTools.CaptureState();
            committingFace=prepared;
            try
            {
                checkedMorphs.Clear();
                foreach(var morph in morphs)checkedMorphs.Add(morph.Name);
                if(reconnected!=null)faceTools.RestoreState(reconnected);
                else faceTools.AdoptPresetScene(scene);
                // Include reconnect diagnostics added after the initial import summary.
                var extra=scene.Warnings.Except(prepared.Result.Messages,StringComparer.Ordinal).ToArray();
                faceDetails.Text=prepared.Result.Summary+(extra.Length==0?"":"\n"+string.Join("\n",extra));
            }
            catch
            {
                committingFace=null;
                faceTools.RestoreState(previous);
                throw;
            }
            finally{committingFace=null;}
            if(selectedExport!=null&&scene.ExportedNifPath is string explicitNif)
            {
                try
                {
                    await Task.Run(()=>FaceAssociations.Remember(path,explicitNif,scene.Resources!,scene.JslotHash,scene.SourceHashes[explicitNif]));
                }
                catch(Exception error) when(ImportFiles.Expected(error)){StartupDiagnostics.Error("Save face pairing",error);}
            }
            return true;
        }
        catch(OperationCanceledException) {return false;}
        catch(OutOfMemoryException error)
        {
            if(IsCurrent())
            {
                StartupDiagnostics.Error("Face allocation failure",error);
                faceDetails.Text=error.Message;
                MessageBox.Show(this,UiText.T("faceRaceMemoryFailure"),Brand.Name,MessageBoxButton.OK,MessageBoxImage.Warning);
            }
            return false;
        }
        catch(Exception error) when(ImportFiles.Expected(error))
        {
            if(IsCurrent())
            {
                faceDetails.Text=error.Message;
                MessageBox.Show(this,UiText.T("faceFailed")+"\n"+error.Message,Brand.Name,MessageBoxButton.OK,MessageBoxImage.Warning);
            }
            return false;
        }
        finally
        {
            if(ReferenceEquals(faceImport,cancellation))
            {
                faceImport=null;
                if(!closed)
                {
                    cancelFace.Visibility=Visibility.Collapsed;
                    faceTools.IsEnabled=true;
                    ShowFaceStatus();
                }
            }
            cancellation.Dispose();
        }

        bool IsCurrent()=>!closed && !token.IsCancellationRequested && ReferenceEquals(faceImport,cancellation);
    }

    void ApplyPreviewFace(FaceScene? scene)
    {
        faceScene=scene;
        if(committingFace==null)
        {
            faceMorphs=scene?.Resources is {} resources?new MorphResources(resources):null;
            checkedMorphs.Clear();
        }
        else faceMorphs=committingFace.MorphResources;
        if(scene!=null&&Rig==null&&!stage.HasRig)
        {
            var previewRig=DanceStudio.Rig.Load(DanceStudio.Rig.BuiltinId);
            stage.SetRig(previewRig);
            camera.SetRig(previewRig);
        }
        UpdateFacialPose();
        stage.SetFace(scene);
        camera.SyncSurface();
        faceDetails.Text=scene==null?"":string.Join("\n",scene.Warnings);
        ShowFaceStatus();
        UpdatePreview();
    }

    void ShowIndependentFace()
    {
        if(faceTools.Scene is not {Parts.Count:>0} scene)return;
        var surface=new FacialStudio.OpenGl.FaceSurface();
        var panel=new DockPanel();
        var note=new TextBlock{Text="얼굴 단독 미리보기 · 현재 표정 스냅샷, 스켈레톤 애니메이션과 별개",TextWrapping=TextWrapping.Wrap};
        DockPanel.SetDock(note,Dock.Top);panel.Children.Add(note);panel.Children.Add(surface);
        var dialog=new Window{Owner=this,Title="얼굴 단독 미리보기",Width=680,Height=650,Content=panel};
        surface.Failed+=error=>note.Text=error;
        surface.SetScene(scene.Parts,scene.ShowHair);surface.Fit(scene.Parts.Where(p=>p.VisibleInPreview));
        try{dialog.ShowDialog();}finally{surface.Dispose();}
    }

    void ShowFaceStatus()
    {
        addFaceTri.IsEnabled=faceImport==null&&faceTools.Scene?.Parts.Count>0;
        var scene=faceTools.Scene;
        bool canChoose=scene?.JslotPath!=null&&scene.PlayerRaces.Length>0;
        faceRacePicker.Visibility=faceRaceStatus.Visibility=canChoose?Visibility.Visible:Visibility.Collapsed;
        faceRacePicker.IsEnabled=canChoose&&faceImport==null;
        if(canChoose&&scene!=null)
        {
            string evaluated=scene.EvaluatedRaceId is string id
                ?scene.PlayerRaces.FirstOrDefault(r=>r.Id.Equals(id,StringComparison.OrdinalIgnoreCase))?.EditorId??id
                :UiText.T("faceRaceUnresolved");
            faceRaceStatus.Text=UiText.F("faceRaceCurrent",evaluated,UiText.T(string.IsNullOrEmpty(scene.SelectedRaceId)?"faceRaceAuto":"faceRaceManual"));
        }
        else faceRaceStatus.Text="";
        faceStatus.Text=scene==null?UiText.T("faceNone"):UiText.F("faceConnected",
            Path.GetFileName(scene.JslotPath??scene.Parts.FirstOrDefault()?.Source),scene.Parts.Count);
    }

    // Dance Studio edits placements, not clip keys. Clear prepared evaluators on facial edits.
    System.Runtime.CompilerServices.ConditionalWeakTable<FacialClip,Func<double,Preset>> facialPlaybackIndex=new();
    void InvalidateFacialPlaybackIndex()=>facialPlaybackIndex=new();
    void UpdateFacialPose()
    {
        if(faceScene==null)return;
        var pose=FacialTimeline.Evaluate(Project.FacialTracks,cursor,(clip,time)=>facialPlaybackIndex.GetValue(clip,c=>c.PrepareEvaluation())(time));
        if(faceMorphs!=null)
           foreach(var morph in pose.Channels.Values.SelectMany(channel=>channel.Morphs))
               if(morph.Enabled&&morph.Backend=="MFEE"&&checkedMorphs.Add(morph.Name))
               {
                   try{faceMorphs.Connect(faceScene,morph.Name);}
                   catch(Exception error) when(ImportFiles.Expected(error)){StartupDiagnostics.Error("Preview morph",error);}
               }
        faceScene.Apply(pose);
    }
}
