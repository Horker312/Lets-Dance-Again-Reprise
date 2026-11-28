using System.IO;
using System.Windows;
using System.Windows.Controls;
using Microsoft.Win32;

namespace FaceAssets;

public sealed partial class FaceAssetPanel
{
    sealed record LoadedTri(string Path, string Hash, TriFace Data, FacePart[] Matches);
    sealed record MappingTarget(FacePart? Part, string Label, string Hint);
    sealed record TriAttachment(FacePart Part, LoadedTri File);
    bool importingSelection;

    async void RunImportPicker(Func<Task> work, Action<string>? report = null)
    {
        if (importingSelection) return;
        importingSelection = true;
        status.Text = "";
        try { await work(); }
        catch (Exception error) when (ImportFiles.Expected(error)||error is OutOfMemoryException)
        {
            string message = tr("얼굴 미리보기 오류: ") + tr(error.Message);
            if (report != null) report(message);
            else if (IsLoaded) status.Text = message;
        }
        finally { importingSelection = false; }
    }

    public void PickManualTris(Window? owner,Action<string> report)
    {
        if (importingSelection) return;
        var scene = RequireTriTarget();
        string[] files = PickFiles(owner,"TRI|*.tri",RecentDialogPaths.Groups.FaceTri,"표정 TRI 선택");
        if (files.Length != 0) RunImportPicker(()=>AddManualTrisAsync(scene,owner,()=>files,false,report),report);
    }

    public void ImportDroppedTris(string[] paths,Window? owner=null,Action<string>? report=null){
        if(importingSelection)return;var scene=RequireTriTarget();RunImportPicker(()=>AddManualTrisAsync(scene,owner??Window.GetWindow(this),()=>paths,false,report),report);
    }
    public void ImportDroppedMeshes(string[] paths,bool add=false){
        if(importingSelection)return;var nifs=paths.Where(p=>ExplorerFileDrop.Ends(p,".nif")).ToArray();var tris=paths.Where(p=>ExplorerFileDrop.Ends(p,".tri")).ToArray();
        if(nifs.Length==0)return;RunImportPicker(()=>SelectMeshFilesAsync(add,nifs,tris));
    }
    void ImportDroppedTriFolder(string path){if(importingSelection)return;var scene=RequireTriTarget();RunImportPicker(()=>AddManualTrisAsync(scene,Window.GetWindow(this),()=>EnumerateTriSetFiles(path),true,null));}
    void PickManualTriFolder()
    {
        if (importingSelection) return;
        var scene = RequireTriTarget();
        var owner = Window.GetWindow(this);
        var dialog = new OpenFolderDialog { Title = tr("표정 TRI 세트 폴더 선택") };
        if (RecentDialogPaths.Folder(dialog,owner,"facial-tri-set",Path.GetDirectoryName(scene.Parts[0].Source)))
            RunImportPicker(()=>AddManualTrisAsync(scene,owner,()=>EnumerateTriSetFiles(dialog.FolderName),true,null));
    }

    async Task AddManualTrisAsync(FaceScene scene,Window? owner,Func<string[]> choosePaths,bool review,Action<string>? report)
    {
        if (!IsCurrent(owner,scene)) return;
        var targets = scene.Parts.ToArray();
        var issues = new List<string>();
        var (pathCount,files) = await Task.Run(() =>
        {
            string[] paths = choosePaths();
            return (paths.Length,ReadSelectedTris(paths,targets,issues));
        });
        if (!IsCurrent(owner,scene) || !scene.Parts.SequenceEqual(targets)) return;
        if (files.Count == 0)
        {
            string detail = tr("연결할 수 있는 TRI를 찾지 못했습니다.");
            scene.Warnings.AddRange(issues);
            if (issues.Count > 0) NotifyMorphChange();
            if (report != null) report(detail);
            else status.Text = detail;
            return;
        }

        List<TriAttachment>? selected;
        if (!review && pathCount == 1 && SuggestTarget(files[0]) is FacePart suggested)
            selected = [new(suggested,files[0])];
        else selected = ShowMapping(owner,scene,files,issues,customTri:true);
        if (selected == null || !IsCurrent(owner,scene) || !scene.Parts.SequenceEqual(targets)) return;
        var prepared = await Task.Run(()=>ValidateAttachments(scene,selected,issues));
        if (!IsCurrent(owner,scene) || !scene.Parts.SequenceEqual(targets)) return;
        foreach(var entry in selected.Where(e=>!prepared.Any(p=>p.Entry.Part==e.Part&&p.Entry.File.Path==e.File.Path)))
            DeferManualTri(scene,entry);
        ApplySelectedTris(scene,prepared,customOnly:false,issues:issues,reassign:true);
        scene.Warnings.AddRange(issues);
        if (selected.Count > 0 || issues.Count > 0) NotifyMorphChange();
    }

    string[] PickFiles(Window? owner, string filter, string group, string title)
    {
        var dialog = new OpenFileDialog { Multiselect = true, Filter = filter, Title = tr(title) };
        return RecentDialogPaths.Open(dialog,owner,group)
            ? dialog.FileNames.Select(Path.GetFullPath).Distinct(StringComparer.OrdinalIgnoreCase).ToArray() : [];
    }

    async Task SelectMeshFilesAsync(bool add,string[]? droppedNifs=null,string[]? droppedTris=null)
    {
        var owner = Window.GetWindow(this);
        var prior = Scene;
        if (add) Require();
        string[] nifs = droppedNifs ?? PickFiles(owner,"NIF|*.nif",RecentDialogPaths.Groups.FaceNif,"얼굴 NIF 선택");
        if (nifs.Length == 0 || !IsCurrent(owner,prior)) return;
        string[] tris = droppedTris ?? PickFiles(owner,"TRI|*.tri",RecentDialogPaths.Groups.FaceTri,"표정 TRI 선택 · 취소하면 NIF만 불러옵니다");
        if (!IsCurrent(owner,prior)) return;
        if (nifs.Length > 32) throw new InvalidDataException(tr("한 번에 NIF를 최대 32개까지 열 수 있습니다."));

        var next = add ? prior!.CopyForResources() : new FaceScene { TextureRoot = pendingTextureRoot ?? prior?.TextureRoot };
        var (files, issues) = await Task.Run(() =>
        {
            var warnings = new List<string>();
            int added = 0;
            foreach (string nif in nifs)
            {
                try { next.AddNif(nif); added++; }
                catch (Exception error) when (ImportFiles.Expected(error)) { warnings.Add(Path.GetFileName(nif) + " · " + error.Message); }
            }
            if (added == 0) throw new InvalidDataException(string.Join("\n",warnings));
            return (ReadSelectedTris(tris,next.Parts.ToArray(),warnings),warnings);
        });
        if (!IsCurrent(owner,prior)) return;
        var selected = tris.Length == 0 ? [] : ShowMapping(owner,next,files,issues);
        if (selected == null || !IsCurrent(owner,prior)) return;
        var prepared = await Task.Run(()=>ValidateAttachments(next,selected,issues));
        if (!IsCurrent(owner,prior)) return;
        if (!add) { bindings.Clear();pendingBindings.Clear();pendingTextures.Clear(); }
        foreach(var entry in selected.Where(e=>!prepared.Any(p=>p.Entry.Part==e.Part&&p.Entry.File.Path==e.File.Path)))DeferManualTri(next,entry);
        ApplySelectedTris(next,prepared,issues:issues);
        next.Warnings.AddRange(issues);
        Scene = next;
        Notify();
        if (issues.Count > 0) status.Text = string.Join("\n",issues.Take(6));
    }

    bool IsCurrent(Window? owner, FaceScene? scene) =>
        (owner == null || owner.IsLoaded) && ReferenceEquals(Scene,scene);

    static List<LoadedTri> ReadSelectedTris(string[] paths, FacePart[] targets, List<string> issues)
    {
        if (paths.Length > TriSetFileLimit) throw new InvalidDataException("한 번에 TRI를 최대 128개까지 열 수 있습니다.");
        var result = new List<LoadedTri>();
        foreach (string path in paths)
        {
            try
            {
                string hash = Hash(path);
                var data = TriFace.Read(path);
                if (Hash(path) != hash) throw new IOException("TRI changed while reading.");
                if (data.Morphs.Count == 0) throw new InvalidDataException("TRI에 연결할 모프가 없습니다.");
                result.Add(new(path,hash,data,IndexedTriMatches(targets,data)));
            }
            catch (Exception error) when (ImportFiles.Expected(error))
            { issues.Add(Path.GetFileName(path) + " · " + error.Message); }
        }
        return result;
    }

    static (TriAttachment Entry,string Hash)[] ValidateAttachments(FaceScene scene, IReadOnlyList<TriAttachment> selected, List<string> issues)
    {
        var results = new List<(TriAttachment Entry,string Hash)>();
        foreach (var entry in selected)
        {
            try
            {
                var file = entry.File;
                string digest = Hash(file.Path);
                if (digest != file.Hash)
                {
                    var data = TriFace.Read(file.Path);
                    if (Hash(file.Path) != digest) throw new IOException("TRI changed while reading.");
                    file = file with { Hash=digest,Data=data };
                    issues.Add(Path.GetFileName(file.Path)+": TRI changed; using current contents for the selected target.");
                }
                string hash;
                if (scene.SourceHashes.TryGetValue(entry.Part.Source,out var original))
                {
                    hash=original;
                    if (!System.IO.File.Exists(entry.Part.Source) || !Hash(entry.Part.Source).Equals(original,StringComparison.OrdinalIgnoreCase))
                        issues.Add(entry.Part.Name+": source NIF changed or is missing; attaching to the currently loaded mesh.");
                }
                else hash=Hash(entry.Part.Source);
                results.Add((entry with { File=file },hash));
            }
            catch (Exception error) when (ImportFiles.Expected(error))
            { issues.Add(Path.GetFileName(entry.File.Path)+": "+error.Message); }
        }
        return results.ToArray();
    }

    void DeferManualTri(FaceScene scene,TriAttachment entry)
    {
        var binding=new Binding(entry.Part.Source,entry.Part.Name,entry.File.Path,false,scene.SourceHashes.GetValueOrDefault(entry.Part.Source)??OptionalHash(entry.Part.Source),entry.File.Hash,Manual:true);
        if(!pendingBindings.Contains(binding))pendingBindings.Add(binding);
    }

    void ApplySelectedTris(FaceScene scene, (TriAttachment Entry,string Hash)[] entries,bool customOnly=true,List<string>? issues=null,bool reassign=false)
    {
        int connected=0;
        foreach (var (entry,hash) in entries)
        {
            try
            {
                AttachManual(scene,entry.Part,entry.File.Path,entry.File.Data,hash,entry.File.Hash);
                connected++;
                if(reassign)foreach(var part in scene.Parts.Where(p=>p!=entry.Part))
                    if(scene.DetachManualTri(part,entry.File.Path))bindings.RemoveAll(b=>b.Manual==true&&SameTarget(b,part)&&b.Tri.Equals(entry.File.Path,StringComparison.OrdinalIgnoreCase));
            }
            catch(Exception e)when(ImportFiles.Expected(e)){DeferManualTri(scene,entry);(issues??scene.Warnings).Add(entry.Part.Name+": "+e.Message);}
        }
        if (customOnly && connected > 0 && scene.JslotPath == null) scene.SetCustomTriSet(true);
    }

    static FacePart? SuggestTarget(LoadedTri file) =>
        file.Matches.Length == 1 ? file.Matches[0] : UniqueReferenceMatch(file.Matches,file.Data);

    List<TriAttachment>? ShowMapping(Window? owner, FaceScene scene, List<LoadedTri> files, List<string> issues,bool customTri=false)
    {
        var dialog = NewAssetDialog(owner,customTri?"사용자 TRI 연결":"NIF와 TRI 연결",760,540);
        var layout = new DockPanel { Margin = new Thickness(14) };
        dialog.Content = layout;
        var explanation = new TextBlock
        {
            Text = tr("TRI마다 적용할 NIF 부위를 선택하세요. 여러 TRI를 같은 부위에 연결할 수 있습니다.") +
                "\n"+tr("표시된 순서대로 연결합니다. 같은 부위의 동일 이름 모프는 아래쪽 TRI가 우선합니다."),
            TextWrapping = TextWrapping.Wrap, Margin = new Thickness(0,0,0,10)
        };
        DockPanel.SetDock(explanation,Dock.Top);
        layout.Children.Add(explanation);
        var buttons = DialogButtons(dialog,"적용");
        DockPanel.SetDock(buttons,Dock.Bottom);
        layout.Children.Add(buttons);
        var rows = new StackPanel();
        layout.Children.Add(new ScrollViewer { Content = rows, VerticalScrollBarVisibility = ScrollBarVisibility.Auto,
            HorizontalScrollBarVisibility = ScrollBarVisibility.Disabled });

        var targets = new List<MappingTarget>{new(null,tr("연결하지 않음"),"")};
        targets.AddRange(scene.Parts.Select((part,index)=>new MappingTarget(part,
            $"{index+1}. {Path.GetFileName(part.Source)} · {part.Name}",part.Source)));
        var selectors = new List<(LoadedTri File,ComboBox Selector)>();
        int index = 0;
        foreach (var file in files.OrderBy(f=>TriLayer(f.Path)))
        {
            var row = new StackPanel { Margin = new Thickness(0,0,8,12) };
            rows.Children.Add(row);
            row.Children.Add(new TextBlock { Text = $"{++index}. {Path.GetFileName(file.Path)}", ToolTip = file.Path,
                TextTrimming = TextTrimming.CharacterEllipsis, FontWeight = FontWeights.SemiBold });
            var selector = new ComboBox { ItemsSource = targets, MaxDropDownHeight = 265, Margin = new Thickness(0,3,0,3) };
            var label = new FrameworkElementFactory(typeof(TextBlock));
            label.SetBinding(TextBlock.TextProperty,new System.Windows.Data.Binding(nameof(MappingTarget.Label)));
            label.SetBinding(ToolTipService.ToolTipProperty,new System.Windows.Data.Binding(nameof(MappingTarget.Hint)));
            label.SetValue(TextBlock.TextTrimmingProperty,TextTrimming.CharacterEllipsis);
            selector.ItemTemplate = new DataTemplate { VisualTree = label };
            System.Windows.Automation.AutomationProperties.SetName(selector,Path.GetFileName(file.Path));
            row.Children.Add(selector);
            var note = new TextBlock { TextWrapping = TextWrapping.Wrap };
            row.Children.Add(note);
            selector.SelectionChanged += (_,_) =>
            {
                var part = (selector.SelectedItem as MappingTarget)?.Part;
                note.Text = part == null ? "" : file.Matches.Contains(part)
                    ? tr("정점 수와 삼각형 구조가 일치합니다.")
                    : tr("정점 수 또는 삼각형 구조가 다릅니다. 잘못 연결하면 미리보기에서 얼굴이 깨질 수 있습니다.");
            };
            var suggestion = SuggestTarget(file);
            selector.SelectedItem = targets.First(t=>t.Part == suggestion);
            selectors.Add((file,selector));
        }
        foreach (string issue in issues)
            rows.Children.Add(new TextBlock { Text = issue, TextWrapping = TextWrapping.Wrap, Margin = new Thickness(0,0,8,6) });
        if (dialog.ShowDialog() != true) return null;
        return selectors.Where(row=>row.Selector.SelectedItem is MappingTarget {Part:not null})
            .Select(row=>new TriAttachment(((MappingTarget)row.Selector.SelectedItem).Part!,row.File)).ToList();
    }

    Window NewAssetDialog(Window? owner,string title,double width,double height)
    {
        var dialog = new Window { Owner = owner, Title = tr(title), ShowInTaskbar = false,
            Width = Math.Min(width,SystemParameters.WorkArea.Width), Height = Math.Min(height,SystemParameters.WorkArea.Height),
            MinWidth = Math.Min(430,SystemParameters.WorkArea.Width), MinHeight = Math.Min(240,SystemParameters.WorkArea.Height),
            WindowStartupLocation = WindowStartupLocation.CenterOwner };
        themeDialog?.Invoke(dialog);
        return dialog;
    }

    WrapPanel DialogButtons(Window dialog, string confirm)
    {
        var buttons = new WrapPanel { Margin = new Thickness(0,10,0,0), HorizontalAlignment = HorizontalAlignment.Right };
        var ok = new Button { Content = tr(confirm), IsDefault = true };
        ok.Click += (_,_)=>dialog.DialogResult = true;
        buttons.Children.Add(ok);
        buttons.Children.Add(new Button { Content = tr("취소"), IsCancel = true });
        return buttons;
    }

    sealed record ManagedTri(FacePart Part,string Path,string Label);

    void ManageManualTris()
    {
        var scene = RequireTriTarget();
        var owner = Window.GetWindow(this);
        var dialog = NewAssetDialog(owner,"사용자 TRI 연결 관리",760,460);
        var layout = new DockPanel { Margin=new Thickness(14) };
        dialog.Content = layout;
        var description = new TextBlock { TextWrapping=TextWrapping.Wrap, Margin=new Thickness(0,0,0,10) };
        DockPanel.SetDock(description,Dock.Top);
        layout.Children.Add(description);
        var buttons = new WrapPanel { HorizontalAlignment=HorizontalAlignment.Right, Margin=new Thickness(0,10,0,0) };
        var detach = new Button { Content=tr("선택한 수동 TRI 연결 해제"), IsEnabled=false };
        buttons.Children.Add(detach);
        buttons.Children.Add(new Button { Content=tr("닫기"), IsCancel=true, Margin=new Thickness(6,0,0,0) });
        DockPanel.SetDock(buttons,Dock.Bottom);
        layout.Children.Add(buttons);
        var list = new ListBox();
        var label = new FrameworkElementFactory(typeof(TextBlock));
        label.SetBinding(TextBlock.TextProperty,new System.Windows.Data.Binding(nameof(ManagedTri.Label)));
        label.SetBinding(ToolTipService.ToolTipProperty,new System.Windows.Data.Binding(nameof(ManagedTri.Path)));
        label.SetValue(TextBlock.TextWrappingProperty,TextWrapping.Wrap);
        list.ItemTemplate = new DataTemplate { VisualTree=label };
        layout.Children.Add(list);
        void Refresh()
        {
            description.Text = scene.ManualTriCount==0 ? tr("연결된 사용자 TRI가 없습니다.") :
                tr("같은 부위의 동일 이름 모프는 더 최근에 연결한 TRI가 우선합니다.");
            list.ItemsSource = scene.Parts.SelectMany(part=>part.ManualTris.Select((entry,index)=>{
                string text = string.Format(tr("{0} · {1} · 모프 {2}종 · 연결 순서 {3}/{4}"),
                    Path.GetFileName(entry.Path),part.Name,entry.Data.Morphs.Count,index+1,part.ManualTris.Count);
                return new ManagedTri(part,entry.Path,text);
            })).ToArray();
        }
        list.SelectionChanged += (_,_)=>detach.IsEnabled=list.SelectedItem is ManagedTri;
        detach.Click += (_,_)=>{
            if (list.SelectedItem is not ManagedTri chosen || !IsCurrent(owner,scene)) return;
            DisconnectTri(chosen.Part,chosen.Path);
            Refresh();
        };
        Refresh();
        dialog.ShowDialog();
    }
}
