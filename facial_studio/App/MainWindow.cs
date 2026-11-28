using System.Windows;
using System.Windows.Controls;
using Microsoft.Win32;
using FacialPresets;
using DanceStudio;
using System.Windows.Media;
using System.Windows.Input;
namespace FacialStudio;
public sealed class MainWindow:Window {
 sealed class Document {public Preset Data=new();public string? Path;public bool Dirty;public override string ToString()=>Data.Name+(Dirty?" *":"");}
 MfeeCatalog mfee=StartupLog.Initialize("MfeeCatalog initialization",MfeeCatalog.Documented);readonly TextBlock catalogStatus=new(){TextWrapping=TextWrapping.Wrap};readonly CheckBox activeOnly=new(){Content=L.T("활성 모프만 표시")};readonly TextBox extendedName=new();
 IReadOnlyList<MfeeEntry> availableMorphs=[];
 readonly FacePreview facePreview=StartupLog.Initialize("FacePreview initialization",()=>new FacePreview());readonly ComboBox resourceNames=new();
 ClipPanel? clipPanel;Preset? clipEditing;Preset? Editing=>clipEditing??doc?.Data;
 readonly Button placePreset=new(){Content=L.T("현재 시간에 키로 추가"),Margin=new Thickness(2),Padding=new Thickness(6),Visibility=Visibility.Collapsed};readonly List<Button> presetSaveButtons=[];Point? presetDragStart;Document? presetDragSource;bool presetDragging,cancelPresetDrag;
 readonly List<Document> documents=[];Document? doc;bool loading;
 readonly ListBox presets=new();readonly TextBox name=new(),search=new();
 readonly ListBox rows=new();readonly TextBlock summary=new(){TextWrapping=TextWrapping.Wrap};readonly ListBox catalog=new(){Height=132};readonly ComboBox categoryFilter=new();readonly ComboBox backendChoice=new(){ItemsSource=new[]{"MFG 기본 표정","MFEE 확장 표정"},SelectedIndex=1};readonly TextBlock candidateInfo=new(){TextWrapping=TextWrapping.Wrap};readonly Button addCandidate=new(){Content="프리셋에 추가"};bool updatingCatalog;string? manualRegistry;Expander? morphDiagnostics; (Visibility Visibility,bool Expanded)? diagnosticState;readonly Expander clipExpander=new();
 Morph? solo;
 readonly Grid layout=new();readonly ColumnDefinition left=new(){Width=new GridLength(210),MinWidth=170},center=new(){Width=new GridLength(1,GridUnitType.Star),MinWidth=360},right=new(){Width=new GridLength(360),MinWidth=290};
 public MainWindow(){
  availableMorphs=mfee.Entries;
  StartupLog.Stage("MainWindow constructor body entered");
  Title=$"Facial Studio {typeof(MainWindow).Assembly.GetName().Version?.ToString(3)}";Width=Math.Min(1380,SystemParameters.WorkArea.Width);Height=Math.Min(900,SystemParameters.WorkArea.Height);MinWidth=Math.Min(1000,SystemParameters.WorkArea.Width);MinHeight=Math.Min(650,SystemParameters.WorkArea.Height);StartupLog.Initialize("WPF theme resources",()=>{StudioTheme.Window(this);_ = (Style)Application.Current.FindResource(typeof(ListBoxItem));return true;});Content=layout;layout.Margin=new Thickness(12);
  layout.ColumnDefinitions.Add(left);layout.ColumnDefinitions.Add(new(){Width=new GridLength(5)});layout.ColumnDefinitions.Add(center);layout.ColumnDefinitions.Add(new(){Width=new GridLength(5)});layout.ColumnDefinitions.Add(right);
  var lp=new StackPanel{Margin=new Thickness(6)};Place(new ScrollViewer{Content=lp,VerticalScrollBarVisibility=ScrollBarVisibility.Auto},0);lp.Children.Add(new TextBlock{Text="Facial Studio",FontSize=20,Foreground=StudioTheme.Accent});var language=new ComboBox{ItemsSource=L.Languages,DisplayMemberPath="Name",SelectedValuePath="Id",SelectedValue=L.Language};lp.Children.Add(language);bool changingLanguage=false;language.SelectionChanged+=(_,_)=>{if(changingLanguage||language.SelectedValue is not string chosen||chosen==L.Language)return;try{L.Set(chosen);}catch(Exception error){changingLanguage=true;language.SelectedValue=L.Language;changingLanguage=false;MessageBox.Show(this,error.Message,"Facial Studio");return;}clipPanel?.RefreshLanguage();facePreview.RefreshImportLanguage();RefreshLanguageChoices();Refresh();UpdatePlacement();L.Apply(this);};lp.Children.Add(new TextBlock{Text=L.T("프리셋"),FontSize=16});lp.Children.Add(presets);presets.Height=260;presets.SetBinding(FrameworkElement.MaxWidthProperty,new System.Windows.Data.Binding("ActualWidth"){Source=lp});presets.SetValue(ScrollViewer.HorizontalScrollBarVisibilityProperty,ScrollBarVisibility.Disabled);
  var presetStyle=new Style(typeof(ListBoxItem),(Style)Application.Current.FindResource(typeof(ListBoxItem)));presetStyle.Setters.Add(new Setter(Control.HorizontalContentAlignmentProperty,HorizontalAlignment.Stretch));presets.ItemContainerStyle=presetStyle;
  var presetTemplate=new DataTemplate();var presetLabel=new FrameworkElementFactory(typeof(TextBlock));presetLabel.SetBinding(TextBlock.TextProperty,new System.Windows.Data.Binding());presetLabel.SetBinding(FrameworkElement.ToolTipProperty,new System.Windows.Data.Binding(){StringFormat="{0}\n"+L.T("클립 편집 중 프리셋을 타임라인으로 끌어 키를 배치하세요.")});presetLabel.SetValue(TextBlock.TextTrimmingProperty,TextTrimming.CharacterEllipsis);presetLabel.SetValue(TextBlock.TextWrappingProperty,TextWrapping.NoWrap);presetTemplate.VisualTree=presetLabel;presets.ItemTemplate=presetTemplate;presets.ToolTip=L.T("클립 편집 중 프리셋을 타임라인으로 끌어 키를 배치하세요.");lp.Children.Add(placePreset);placePreset.Click+=(_,_)=>{if(doc==null||clipPanel?.Active!=true)return;try{clipPanel.PlacePresetAt(clipPanel.Position,doc.Data);}catch(Exception e){MessageBox.Show(this,L.T(e.Message),"Facial Studio");}};
  presets.PreviewMouseLeftButtonDown+=(_,e)=>{presetDragStart=null;presetDragSource=null;if(clipPanel?.Active!=true||e.OriginalSource is not DependencyObject target)return;var container=ItemsControl.ContainerFromElement(presets,target) as ListBoxItem;if(container?.Content is Document candidate){presetDragStart=e.GetPosition(presets);presetDragSource=candidate;}};
  presets.PreviewMouseMove+=(_,e)=>{if(presetDragging||presetDragStart is not Point start||presetDragSource is not Document source||clipPanel?.Active!=true||e.LeftButton!=MouseButtonState.Pressed)return;var point=e.GetPosition(presets);if(Math.Abs(point.X-start.X)<SystemParameters.MinimumHorizontalDragDistance&&Math.Abs(point.Y-start.Y)<SystemParameters.MinimumVerticalDragDistance)return;try{var payload=new PresetDrag(source.Data);presetDragging=true;cancelPresetDrag=false;DragDrop.DoDragDrop(presets,new DataObject(PresetDrag.Format,payload),DragDropEffects.Copy);}catch(Exception ex){MessageBox.Show(this,L.T(ex.Message),"Facial Studio");}finally{presetDragging=false;presetDragStart=null;presetDragSource=null;clipPanel.Timeline.ClearPresetPreview();}e.Handled=true;};
  presets.PreviewMouseLeftButtonUp+=(_,_)=>{presetDragStart=null;presetDragSource=null;};presets.QueryContinueDrag+=(_,e)=>{if(e.EscapePressed||cancelPresetDrag||clipPanel?.Active!=true){e.Action=DragAction.Cancel;e.Handled=true;clipPanel?.Timeline.ClearPresetPreview();}};presets.LostMouseCapture+=(_,_)=>{if(!presetDragging)clipPanel?.Timeline.ClearPresetPreview();};Deactivated+=(_,_)=>{if(presetDragging){cancelPresetDrag=true;clipPanel?.Timeline.ClearPresetPreview();}};
  Button(lp,L.T("새 프리셋"),()=>Add(new Preset()));FaceAssets.ExplorerFileDrop.Bind(Button(lp,L.T("불러오기"),Open),files=>files.All(f=>FaceAssets.ExplorerFileDrop.Ends(f,".json")&&!FaceAssets.ExplorerFileDrop.Ends(f,".facialclip.json")&&!FaceAssets.ExplorerFileDrop.Ends(f,".facepreview.json")),files=>{foreach(var f in files)Add(PresetFile.Load(f),f);},DropError);presetSaveButtons.Add(Button(lp,L.T("저장"),()=>Save(false)));presetSaveButtons.Add(Button(lp,L.T("다른 이름으로 저장"),()=>Save(true)));Button(lp,L.T("복제"),()=>{if(doc!=null)Add(PresetFile.Clone(doc.Data));});Button(lp,L.T("목록에서 삭제"),Delete);
  lp.Children.Add(new TextBlock{Text=L.T("이름")});lp.Children.Add(name);
  name.TextChanged+=(_,_)=>{if(!loading&&doc!=null){Editing!.Name=name.Text;Changed();}};
  presets.SelectionChanged+=(_,_)=>{doc=presets.SelectedItem as Document;if(clipPanel?.Active==true){loading=true;name.Text=doc?.Data.Name??"";loading=false;UpdatePlacement();return;}LoadEditor();UpdatePlacement();};
  var preview=new Grid{Background=StudioTheme.Panel,Margin=new Thickness(8),MinWidth=360,MinHeight=320};Place(preview,2);
  var previewLayout=new DockPanel();preview.Children.Add(previewLayout);clipPanel=new ClipPanel(p=>{var oldSolo=solo;clipEditing=p;presets.IsEnabled=true;foreach(var b in presetSaveButtons)b.IsEnabled=p==null;UpdatePlacement();name.IsEnabled=p==null;solo=p==null?null:p.Channels.Values.SelectMany(c=>c.Morphs).FirstOrDefault(m=>m.Backend==oldSolo?.Backend&&m.Id==oldSolo?.Id);rows.IsEnabled=clipPanel?.Playing!=true;if(clipPanel?.Playing==true){facePreview.Update(Editing,solo);return;}if(p==null)LoadEditor();else Refresh();},()=>Editing??new Preset(),()=>documents.Select(d=>d.Data));clipPanel.PresetImported+=(preset,path)=>Add(preset,path);clipExpander.Header=L.T("클립 편집");clipExpander.Content=new ScrollViewer{Content=clipPanel,VerticalScrollBarVisibility=ScrollBarVisibility.Auto};clipExpander.MaxHeight=440;DockPanel.SetDock(clipExpander,Dock.Bottom);previewLayout.Children.Add(clipExpander);clipExpander.Expanded+=(_,e)=>{if(ReferenceEquals(e.OriginalSource,clipExpander))clipPanel.SetActive(true);};clipExpander.Collapsed+=(_,e)=>{if(!ReferenceEquals(e.OriginalSource,clipExpander))return;if(!clipPanel.CommitPending()){clipExpander.IsExpanded=true;return;}clipPanel.SetActive(false);};clipPanel.ActiveChanged+=value=>{facePreview.SetClipEditing(value);if(morphDiagnostics!=null){if(value){diagnosticState=(morphDiagnostics.Visibility,morphDiagnostics.IsExpanded);morphDiagnostics.Visibility=Visibility.Collapsed;}else if(diagnosticState is {} state){morphDiagnostics.IsExpanded=state.Expanded;morphDiagnostics.Visibility=state.Visibility;diagnosticState=null;}}clipExpander.IsExpanded=value;UpdatePlacement();ResizeClip();if(!value){cancelPresetDrag=true;clipPanel.Timeline.ClearPresetPreview();}};void ResizeClip(){if(previewLayout.ActualHeight>0)clipExpander.MaxHeight=Math.Max(160,Math.Min(440,previewLayout.ActualHeight-facePreview.MinimumDisplayHeight));}previewLayout.SizeChanged+=(_,_)=>ResizeClip();facePreview.SizeChanged+=(_,_)=>ResizeClip();facePreview.MinHeight=280;previewLayout.Children.Add(facePreview);facePreview.LoadedResources+=()=>{if(Editing!=null)foreach(var m in Editing.Channels.Values.SelectMany(c=>c.Morphs).Where(m=>m.Backend=="MFEE"))facePreview.EnsureMorph(m);resourceNames.ItemsSource=facePreview.AvailableNames.ToList();resourceNames.SelectedIndex=-1;DiscoverCatalog();Refresh();};

  for(int col=1;col<=3;col+=2){var splitter=new GridSplitter{Width=5,HorizontalAlignment=HorizontalAlignment.Stretch,ResizeDirection=GridResizeDirection.Columns,ResizeBehavior=GridResizeBehavior.PreviousAndNext};Place(splitter,col);}
  var rp=new DockPanel{Margin=new Thickness(8)};Place(rp,4);var top=new StackPanel();var finderScroll=new ScrollViewer{Content=top,VerticalScrollBarVisibility=ScrollBarVisibility.Auto,MaxHeight=420};DockPanel.SetDock(finderScroll,Dock.Top);rp.Children.Add(finderScroll);
  top.Children.Add(backendChoice);var mfeePanel=new StackPanel();top.Children.Add(mfeePanel);
  mfeePanel.Children.Add(new TextBlock{Text=L.T("모프 찾기")});mfeePanel.Children.Add(search);search.TextChanged+=(_,_)=>RefreshCatalog();mfeePanel.Children.Add(categoryFilter);categoryFilter.SelectionChanged+=(_,_)=>{if(!loading)RefreshCatalog();};ReloadCategories();mfeePanel.Children.Add(catalog);catalog.SelectionChanged+=(_,_)=>{if(!updatingCatalog)DescribeCandidate();};catalog.MouseDoubleClick+=(_,_)=>AddSelectedCandidate();mfeePanel.Children.Add(candidateInfo);addCandidate.Content=L.T("프리셋에 추가");addCandidate.Click+=(_,_)=>{try{AddSelectedCandidate();}catch(Exception e){MessageBox.Show(this,L.T(e.Message),"Facial Studio");}};mfeePanel.Children.Add(addCandidate);
  var advanced=new StackPanel();var extra=new Expander{Header=L.T("상세 진단 · 직접 모프 지정"),IsExpanded=false,Content=advanced};morphDiagnostics=extra;mfeePanel.Children.Add(extra);advanced.Children.Add(catalogStatus);
  FaceAssets.ExplorerFileDrop.Bind(Button(advanced,L.T("MFEE 등록 목록 열기"),()=>{var file=new OpenFileDialog{Filter="MFEE registry|*.json"};if(file.ShowDialog(this)==true){manualRegistry=file.FileName;DiscoverCatalog();Refresh();}}),files=>FaceAssets.ExplorerFileDrop.Single(files,".json")&&!FaceAssets.ExplorerFileDrop.Ends(files[0],".facialpreset.json")&&!FaceAssets.ExplorerFileDrop.Ends(files[0],".facialclip.json")&&!FaceAssets.ExplorerFileDrop.Ends(files[0],".facepreview.json"),files=>{manualRegistry=files[0];DiscoverCatalog();Refresh();},DropError);
  advanced.Children.Add(new TextBlock{Text=L.T("TRI 모프 목록")});advanced.Children.Add(resourceNames);Button(advanced,L.T("TRI 모프 추가 (MFEE 등록은 별도 확인)"),()=>{if(resourceNames.SelectedItem is string n)AddNamedMorph(n);});advanced.Children.Add(new TextBlock{Text=L.T("MFEE 등록 이름")});advanced.Children.Add(extendedName);Button(advanced,L.T("MFEE 모프 추가 (지원 여부 미확인)"),()=>{var n=extendedName.Text.Trim();if(n.Length>0)AddNamedMorph(n);});

  var mfgPanel=new StackPanel();top.Children.Add(mfgPanel);var mfgChoice=new ComboBox();var mfgChoices=new List<Choice>();foreach(var kind in new[]{"expression","modifier","phoneme"})for(int i=0;i<(kind=="expression"?17:kind=="modifier"?14:16);i++){string id=kind+":"+i;mfgChoices.Add(new(id,kind+" / "+FaceAssets.TriFace.MfgName(id)+" ["+i+"]"));}mfgChoice.ItemsSource=mfgChoices;mfgChoice.SelectedIndex=0;mfgPanel.Children.Add(mfgChoice);Button(mfgPanel,L.T("선택한 MFG 모프 추가"),()=>{if(mfgChoice.SelectedItem is Choice c){AddMorph("MFG",c.Id,FaceAssets.TriFace.MfgName(c.Id)!);}});
  void Backend(){mfgPanel.Visibility=backendChoice.SelectedIndex==0?Visibility.Visible:Visibility.Collapsed;mfeePanel.Visibility=backendChoice.SelectedIndex==1?Visibility.Visible:Visibility.Collapsed;}backendChoice.SelectionChanged+=(_,_)=>Backend();Backend();
  var addedHeader=new StackPanel();addedHeader.Children.Add(new TextBlock{Text=L.T("추가한 모프"),FontWeight=FontWeights.Bold});addedHeader.Children.Add(activeOnly);DockPanel.SetDock(addedHeader,Dock.Top);rp.Children.Add(addedHeader);activeOnly.Click+=(_,_)=>Refresh();
  var rowStyle=new Style(typeof(ListBoxItem),(Style)Application.Current.FindResource(typeof(ListBoxItem)));rowStyle.Setters.Add(new Setter(Control.HorizontalContentAlignmentProperty,HorizontalAlignment.Stretch));rows.ItemContainerStyle=rowStyle;rows.SetValue(ScrollViewer.VerticalScrollBarVisibilityProperty,ScrollBarVisibility.Auto);rows.SetValue(ScrollViewer.HorizontalScrollBarVisibilityProperty,ScrollBarVisibility.Disabled);VirtualizingPanel.SetIsVirtualizing(rows,true);VirtualizingPanel.SetVirtualizationMode(rows,VirtualizationMode.Recycling);rows.SetValue(ScrollViewer.CanContentScrollProperty,true);var template=new DataTemplate(typeof(Morph));template.VisualTree=new FrameworkElementFactory(typeof(MorphRow));rows.ItemTemplate=template;rp.Children.Add(rows);
  SizeChanged+=(_,_)=>{right.Width=new GridLength(ActualWidth<1180?300:360);left.Width=new GridLength(ActualWidth<1180?180:210);};Closing+=(_,e)=>{if(facePreview.Importing)facePreview.CancelImport();if(clipPanel!=null&&!clipPanel.CommitPending()){e.Cancel=true;return;}if((documents.Any(d=>d.Dirty)||clipPanel?.Dirty==true)&&MessageBox.Show(L.T("저장하지 않은 변경이 있습니다. 종료할까요?"),"Facial Studio",MessageBoxButton.YesNo)!=MessageBoxResult.Yes)e.Cancel=true;};
  PreviewKeyDown+=(_,e)=>{if(clipPanel?.Active!=true||System.Windows.Input.Keyboard.FocusedElement is TextBox)return;if((System.Windows.Input.Keyboard.Modifiers&System.Windows.Input.ModifierKeys.Control)!=0){if(e.Key==System.Windows.Input.Key.Z){clipPanel.Undo();e.Handled=true;}else if(e.Key==System.Windows.Input.Key.Y){clipPanel.Redo();e.Handled=true;}}};
  FaceAssets.ExplorerFileDrop.BindAsync(this,files=>files.All(f=>FaceAssets.ExplorerFileDrop.Ends(f,".facialpreset.json"))||FaceAssets.ExplorerFileDrop.Single(files,".facialclip.json",".jslot",".facepreview.json")||files.All(f=>FaceAssets.ExplorerFileDrop.Ends(f,".tri"))||(files.Any(f=>FaceAssets.ExplorerFileDrop.Ends(f,".nif"))&&files.All(f=>FaceAssets.ExplorerFileDrop.Ends(f,".nif")||FaceAssets.ExplorerFileDrop.Ends(f,".tri"))),async files=>{
   if(files.All(f=>FaceAssets.ExplorerFileDrop.Ends(f,".facialpreset.json"))){foreach(var f in files)Add(PresetFile.Load(f),f);}
   else if(FaceAssets.ExplorerFileDrop.Ends(files[0],".facialclip.json"))clipPanel!.OpenFile(files[0]);
   else if(FaceAssets.ExplorerFileDrop.Ends(files[0],".jslot"))await facePreview.ImportRaceMenuAsync(files[0]);
   else if(FaceAssets.ExplorerFileDrop.Ends(files[0],".facepreview.json"))facePreview.Assets.ImportDroppedProfile(files[0]);
   else if(files.All(f=>FaceAssets.ExplorerFileDrop.Ends(f,".tri")))facePreview.ImportDroppedTris(files);
   else if(!facePreview.Importing)facePreview.Assets.ImportDroppedMeshes(files);
  },DropError);
  Loaded+=(_,_)=>{RefreshLanguageChoices();L.Apply(this);};Closed+=(_,_)=>{facePreview.CloseImporter();clipPanel?.Pause();};Add(new Preset());StartupLog.Stage("MainWindow constructor completed");
 }
 public Task InitializeResourcesAsync()=>facePreview.InitializeResourceRootAsync();
 void RefreshLanguageChoices(){bool old=loading;loading=true;int b=backendChoice.SelectedIndex;updatingCatalog=true;backendChoice.ItemsSource=new[]{L.T("MFG 기본 표정"),L.T("MFEE 확장 표정")};backendChoice.SelectedIndex=b;updatingCatalog=false;loading=old;}
 void UpdatePlacement(){bool clip=clipPanel?.Active==true;placePreset.Visibility=clip?Visibility.Visible:Visibility.Collapsed;placePreset.IsEnabled=clip&&doc!=null;placePreset.ToolTip=L.T(doc==null?"먼저 왼쪽 목록에서 프리셋을 선택하세요.":"선택한 프리셋의 사본을 현재 재생 위치에 배치합니다.");ToolTipService.SetShowOnDisabled(placePreset,true);presets.Cursor=clip?Cursors.Hand:Cursors.Arrow;}
 void Place(UIElement item,int column){Grid.SetColumn(item,column);layout.Children.Add(item);}
 static Button Button(Panel panel,string text,Action action){var b=new Button{Content=text,Margin=new Thickness(2),Padding=new Thickness(6)};b.Click+=(_,_)=>{try{action();}catch(Exception ex){MessageBox.Show(L.T(ex.Message),"Facial Studio");}finally{if(Window.GetWindow(panel) is {} w)L.Apply(w);}};panel.Children.Add(b);return b;}
 sealed record Choice(string Id,string Label){public override string ToString()=>Label;}
 void Add(Preset p,string? path=null){var d=new Document{Data=p,Path=path,Dirty=path==null};documents.Add(d);presets.Items.Add(d);presets.SelectedItem=d;}
 void LoadEditor(){if(Editing!=null)foreach(var m in Editing.Channels.Values.SelectMany(c=>c.Morphs).Where(m=>m.Backend=="MFEE"))facePreview.EnsureMorph(m);solo=null;loading=true;name.Text=Editing?.Name??"";loading=false;Refresh();}
 void Changed(){if(Editing==null)return;if(clipEditing!=null){clipPanel?.Edited(clipEditing);rows.IsEnabled=true;UpdateSummary();return;}if(doc==null)return;doc.Dirty=true;presets.Items.Refresh();UpdateSummary();}
 void UpdateSummary(){facePreview.Update(Editing,solo);summary.Text=doc==null?"":L.F("{0} · 모프 {1}종",Editing!.Name,Editing.Channels.Values.Sum(c=>c.Morphs.Count));}
 void FocusMorph(Morph m){Refresh();rows.SelectedItem=m;rows.ScrollIntoView(m);}
 void AddMorph(string backend,string id,string label){if(Editing==null)return;var found=Editing.Channels.Values.SelectMany(c=>c.Morphs).FirstOrDefault(m=>m.Backend==backend&&m.Name.Equals(label,StringComparison.OrdinalIgnoreCase));if(found!=null){if(backend=="MFEE")facePreview.EnsureMorph(found);FocusMorph(found);return;}if(Editing.Channels.Values.SelectMany(c=>c.Morphs).Any(m=>m.Backend==backend&&m.Id==id&&!m.Name.Equals(label,StringComparison.OrdinalIgnoreCase)))throw new InvalidOperationException(L.T("같은 안정 ID가 다른 모프에 사용 중입니다. 기존 자료를 확인해주세요."));var group=ChannelFor(backend,id,availableMorphs.FirstOrDefault(e=>e.Name.Equals(label,StringComparison.OrdinalIgnoreCase))?.Category);var morph=new Morph{Backend=backend,Id=id,Name=label,Strength=25};var probe=FacialTimeline.Copy(Editing!);if(!probe.Channels.ContainsKey(group))probe.Channels[group]=new();probe.Channels[group].Morphs.Add(morph);PresetFile.Validate(probe);if(!Editing.Channels.TryGetValue(group,out var channel))Editing.Channels[group]=channel=new();channel.Morphs.Add(morph);if(backend=="MFEE"){if(!Editing.RequiredResources.Contains("MFEE + target race compatible TRI (verify in game)"))Editing.RequiredResources.Add("MFEE + target race compatible TRI (verify in game)");facePreview.EnsureMorph(morph);}Changed();FocusMorph(morph);}
 void AddSelectedCandidate(){if(catalog.SelectedItem is Choice c)AddNamedMorph(c.Label);}
 void AddNamedMorph(string name){
  var related=documents.Select(d=>d.Data).Concat(clipPanel?.Snapshot().Keys.Select(k=>k.State)??[]);
  AddMorph("MFEE",MorphIdentity.Resolve(name,Editing,related,mfee),name);
 }
 internal static string ChannelFor(string backend,string id,string? category){
  if(backend=="MFG"){
   if(id.StartsWith("phoneme:",StringComparison.Ordinal))return "mouth";
   if(id.StartsWith("modifier:",StringComparison.Ordinal)&&int.TryParse(id.AsSpan(9),out int modifier)&&modifier is >=0 and <14)return "eyes";
   return "emotion";
  }
  if(string.Equals(category,"Eyes",StringComparison.OrdinalIgnoreCase))return "eyes";
  return string.Equals(category,"Mouth",StringComparison.OrdinalIgnoreCase)?"mouth":"emotion";
 }
 void DescribeCandidate(){
  var entry=catalog.SelectedItem is Choice c?availableMorphs.FirstOrDefault(e=>e.Name==c.Label):null;
  addCandidate.IsEnabled=entry!=null;
  candidateInfo.Text=entry?.Name??L.T(catalog.Items.Count==0?"검색 결과 없음 · 검색어나 카테고리를 변경하세요.":"모프를 선택하세요.");
  if(entry==null){candidateInfo.ToolTip=null;return;}
  try{candidateInfo.ToolTip=MorphDetails(new Morph{Backend="MFEE",
   Id=MorphIdentity.Resolve(entry.Name,Editing,documents.Select(d=>d.Data),mfee),Name=entry.Name});}
  catch(System.IO.InvalidDataException error){candidateInfo.ToolTip=error.Message;}
 }
 void RefreshCatalog(){string? name=(catalog.SelectedItem as Choice)?.Label;updatingCatalog=true;catalog.ItemsSource=availableMorphs.Where(d=>((categoryFilter.SelectedItem as ComboBoxItem)?.Tag as string is not string category||category=="*"||d.Category==category)&&(d.Name+" "+d.Id+" "+d.Category).Contains(search.Text,StringComparison.OrdinalIgnoreCase)).Select(d=>new Choice(d.Name,d.Name)).ToList();catalog.SelectedItem=catalog.Items.Cast<Choice>().FirstOrDefault(c=>c.Label==name);updatingCatalog=false;DescribeCandidate();catalogStatus.Text=L.F("등록 정보: {0}/{1} · 게임에서 확인 필요",mfee.Entries.Count(e=>e.ApiRegistered),mfee.Entries.Count);}
 void MergeCatalog(MfeeCatalog registry){foreach(var e in registry.Entries){var old=mfee.Entries.FirstOrDefault(x=>x.Name.Equals(e.Name,StringComparison.OrdinalIgnoreCase));if(old!=null){old.ApiRegistered=e.ApiRegistered;old.ActorReadable=e.ActorReadable;}else if(!mfee.Entries.Any(x=>x.Id==e.Id))mfee.Entries.Add(e);}}
 void DiscoverCatalog(){
  mfee=MfeeCatalog.Documented();
  catalogStatus.ToolTip=null;
  foreach(string path in facePreview.RegistryPaths().Concat(manualRegistry==null?[]:new[]{manualRegistry}).Where(System.IO.File.Exists))
   try{MergeCatalog(MfeeCatalog.Load(path));}catch(Exception error){catalogStatus.ToolTip=path+": "+error.Message;}
  availableMorphs=BuildAvailableMorphs(mfee,facePreview.DeclaredMorphs,facePreview.AvailableNames);
  ReloadCategories();
 }
 internal static IReadOnlyList<MfeeEntry> BuildAvailableMorphs(MfeeCatalog registry,
  IEnumerable<(string Category,string Name)> declared,IEnumerable<string> connected){
  var entries=registry.Entries.ToDictionary(e=>e.Name,StringComparer.OrdinalIgnoreCase);
  foreach(var (category,name) in declared.Concat(connected.Select(name=>("TRI",name)))){
   if(string.IsNullOrWhiteSpace(name)||name.Length>512||name.Any(char.IsControl))continue;
   entries.TryAdd(name,new(){Name=name,Category=category});
  }
  return entries.Values.ToArray();
 }
 void ReloadCategories(){bool previous=loading;loading=true;try{var old=(categoryFilter.SelectedItem as ComboBoxItem)?.Tag as string;categoryFilter.Items.Clear();categoryFilter.Items.Add(new ComboBoxItem{Content=L.T("모든 카테고리"),Tag="*"});foreach(var category in availableMorphs.Select(e=>e.Category).Distinct().OrderBy(e=>e))categoryFilter.Items.Add(new ComboBoxItem{Content=category,Tag=category});categoryFilter.SelectedItem=categoryFilter.Items.Cast<ComboBoxItem>().FirstOrDefault(e=>e.Tag as string==old)??categoryFilter.Items[0];}finally{loading=previous;}}
 void Refresh(){RefreshCatalog();rows.ItemsSource=null;if(Editing==null)return;rows.ItemsSource=Editing.Channels.Values.SelectMany(c=>c.Morphs).Where(m=>activeOnly.IsChecked!=true||m.Enabled).ToList();UpdateSummary();L.Apply(this);}
 internal async Task<bool> LoadAutomaticSmoke(string slot,string root)=>await facePreview.ImportRaceMenuAsync(slot,root,promptForRace:false);
 internal FaceAssets.FaceScene? ImportedScene=>facePreview.Scene;
 internal FaceAssets.RaceMenuImport.Result LoadRaceMenuSmoke(string preset,string root,bool confirmed=false)=>facePreview.LoadRaceMenu(preset,root,confirmed);
 internal void LoadPreviewSmoke(string setup,string preset){facePreview.Assets.LoadProfile(setup);Add(PresetFile.Load(preset));}
 internal void CleanForSmoke(){foreach(var document in documents)document.Dirty=false;clipPanel?.CleanForSmoke();}
 internal void BeginMorphEdit()=>clipPanel?.BeginMorphEdit();
 internal void EndMorphEdit(bool canceled=false)=>clipPanel?.EndMorphEdit(canceled);
 internal void MorphEdited(bool filter=false){Changed();if(filter&&activeOnly.IsChecked==true)Refresh();}
 internal void DeleteMorph(Morph m){if(Editing==null)return;foreach(var channel in Editing.Channels.Values)channel.Morphs.Remove(m);Changed();Refresh();}
 internal string MorphLabel(Morph m)=>m.Name;
 internal bool IsMorphConnected(Morph m)=>facePreview.IsMorphConnected(m);
 internal string MorphState(Morph m)=>facePreview.PreviewState(m);
 internal string MorphDetails(Morph m)=>L.T("안정 ID")+": "+m.Id+"\n"+L.T("모프 목록: 사용 가능")+"\n"+L.T("TRI 데이터 연결 상태")+": "+facePreview.PreviewState(m)+"\n"+L.T(m.Backend=="MFEE"&&mfee.Entries.Any(e=>e.ApiRegistered&&e.Name.Equals(m.Name,StringComparison.OrdinalIgnoreCase))?"MFEE 등록: 진단 기록에서 확인됨":"MFEE 등록: 등록 정보 미확인")+"\n"+L.T("게임 적용: 게임에서 확인 필요")+(facePreview.DescribeTriSources(m.Name) is {Length:>0} sources?"\n"+sources:"");
 internal void RetryMorph(Morph m){facePreview.EnsureMorph(m,true);Refresh();}
 void DropError(Exception e)=>MessageBox.Show(this,L.T(e.Message),"Facial Studio");
 void Open(){var d=new OpenFileDialog{Filter=L.T("표정 프리셋|*.facialpreset.json;*.json")};if(d.ShowDialog()==true){var p=PresetFile.Load(d.FileName);Add(p,d.FileName);}}
 void Save(bool other){if(clipPanel?.Active==true){clipPanel.Save();return;}if(doc==null)return;string? path=other?null:doc.Path;if(path==null){var d=new SaveFileDialog{Filter=L.T("표정 프리셋|*.facialpreset.json"),FileName="preset.facialpreset.json"};if(d.ShowDialog()!=true)return;path=d.FileName;}PresetFile.Save(path,Editing!);doc.Path=path;doc.Dirty=false;presets.Items.Refresh();}

 void Delete(){if(doc==null)return;if(MessageBox.Show(L.T("저장하지 않은 변경은 잃게 됩니다. 목록에서 제거할까요? 취소하려면 아니요를 누르세요. 저장 파일은 삭제하지 않습니다."),L.T("프리셋 제거"),MessageBoxButton.YesNo)!=MessageBoxResult.Yes)return;var old=doc;presets.Items.Remove(old);documents.Remove(old);if(documents.Count>0)presets.SelectedIndex=0;else Add(new Preset());}
}
