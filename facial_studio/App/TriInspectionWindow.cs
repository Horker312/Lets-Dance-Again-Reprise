using System.IO;
using System.Numerics;
using System.Windows;
using System.Windows.Controls;
using FaceAssets;
using DanceStudio;
using FacialStudio.OpenGl;
using Microsoft.Win32;

namespace FacialStudio;

internal sealed class TriInspectionWindow : Window
{
    sealed record Entry(TriFace Data, FacePart Mesh)
    {
        public string Label => Path.GetFileName(Mesh.Source);
    }

    const int MaxParts = 16;
    const long MaxMorphSamples = 4_000_000;
    readonly List<Entry> entries = [];
    readonly FaceSurface surface = new() { MinHeight = 200 };
    readonly ComboBox parts = new() { MinWidth = 145, MaxWidth = 225, DisplayMemberPath = nameof(Entry.Label) };
    readonly ComboBox morphs = new() { MinWidth = 145, MaxWidth = 225 };
    readonly Slider strength = new() { Minimum = 0, Maximum = 100, Width = 100, VerticalAlignment = VerticalAlignment.Center };
    readonly TextBlock percent = new() { MinWidth = 42, VerticalAlignment = VerticalAlignment.Center };
    readonly TextBlock details = new() { TextWrapping = TextWrapping.Wrap };
    readonly TextBlock error = new() { TextWrapping = TextWrapping.Wrap };
    readonly Button addPart, addMorphs;
    bool refreshing;

    internal FaceSurface RenderSurface => surface;

    public TriInspectionWindow()
    {
        Title = L.T("TRI 단독 검사");
        Width = 760;
        Height = 570;
        MinWidth = 430;
        MinHeight = 400;
        WindowStartupLocation = WindowStartupLocation.CenterOwner;
        ShowInTaskbar = false;
        StudioTheme.Window(this);

        var layout = new DockPanel { Margin = new Thickness(12) };
        Content = layout;
        var tools = new WrapPanel();
        DockPanel.SetDock(tools, Dock.Top);
        layout.Children.Add(tools);
        var openPart=Button("얼굴 TRI 열기", () => Open(path => LoadFile(path)));tools.Children.Add(openPart);
        addPart = Button("눈·입 부위 TRI 추가", () => Open(path => LoadFile(path, add:true)));
        addMorphs = Button("확장 모프 TRI 추가", () => Open(OverlayFile));
        tools.Children.Add(addPart);
        tools.Children.Add(addMorphs);
        bool TriFile(string[] paths)=>ExplorerFileDrop.Single(paths,".tri");
        void DropError(Exception ex)=>error.Text=L.T("로딩 실패: ")+L.T(ex.Message);
        ExplorerFileDrop.Bind(openPart,TriFile,paths=>{LoadFile(paths[0]);error.Text="";},DropError);
        ExplorerFileDrop.Bind(addPart,TriFile,paths=>{LoadFile(paths[0],add:true);error.Text="";},DropError);
        ExplorerFileDrop.Bind(addMorphs,TriFile,paths=>{OverlayFile(paths[0]);error.Text="";},DropError);
        ExplorerFileDrop.Bind(this,TriFile,paths=>{LoadFile(paths[0]);error.Text="";},DropError);
        tools.Children.Add(Button("정렬하기", () =>
        {
            surface.Yaw = MathF.PI;
            surface.Pitch = 0;
            if (entries.Count > 0) surface.Fit([entries[0].Mesh]);
        }));

        var controls = new WrapPanel();
        DockPanel.SetDock(controls, Dock.Top);
        layout.Children.Add(controls);
        controls.Children.Add(parts);
        controls.Children.Add(morphs);
        controls.Children.Add(strength);
        controls.Children.Add(percent);
        System.Windows.Automation.AutomationProperties.SetName(parts,L.T("얼굴 부위를 선택하세요."));
        System.Windows.Automation.AutomationProperties.SetName(morphs,L.T("TRI 모프"));
        System.Windows.Automation.AutomationProperties.SetName(strength,L.T("TRI 모프 강도"));
        parts.SelectionChanged += (_, _) => RefreshMorphs();
        morphs.SelectionChanged += (_, _) => ApplyMorph();
        strength.ValueChanged += (_, _) => ApplyMorph();

        var readout = new StackPanel { Margin = new Thickness(0, 6, 0, 0) };
        readout.Children.Add(details);
        readout.Children.Add(error);
        var graphicsError = new TextBlock { TextWrapping = TextWrapping.Wrap };
        readout.Children.Add(graphicsError);
        DockPanel.SetDock(readout, Dock.Bottom);
        layout.Children.Add(readout);
        layout.Children.Add(surface);
        surface.Failed += reason =>
        {
            graphicsError.Text = L.T("OpenGL 3.3 미리보기를 시작할 수 없습니다. 그래픽 드라이버를 확인해 주세요.");
            graphicsError.ToolTip = reason;
        };
        Closed += (_, _) => surface.Dispose();
        RefreshMorphs();
        details.Text = L.T("검사할 TRI 파일을 여세요.");
    }

    static Button Button(string label, Action action)
    {
        var button = new Button { Content = L.T(label), Margin = new Thickness(0, 0, 5, 5) };
        button.Click += (_, _) => action();
        return button;
    }

    void Open(Action<string> load)
    {
        var dialog = new OpenFileDialog { Filter = L.T("얼굴 메시·모프 (FRTRI003)|*.tri") };
        if (!RecentDialogPaths.Open(dialog, this, "facial-tri-inspection")) return;
        try { load(dialog.FileName); error.Text = ""; }
        catch (Exception ex) when (ImportFiles.Expected(ex)) { error.Text = L.T("로딩 실패: ") + L.T(ex.Message); }
    }

    internal void LoadFile(string path, bool add = false)
    {
        var data = TriFace.Read(path);
        if (data.Indices.Length == 0)
            throw new InvalidDataException(L.T("기본 얼굴에는 삼각형이 필요합니다."));
        if (add && entries.Count >= MaxParts)
            throw new InvalidDataException(L.T("최대 16개 부위를 지원합니다."));
        if ((add ? MorphSamples() : 0) + Samples(data) > MaxMorphSamples)
            throw new InvalidDataException(L.T("미리보기 리소스 합계가 너무 큽니다."));

        var vertices = Vectors(data.Vertices);
        var entry = new Entry(data, new FacePart
        {
            Name = Path.GetFileName(path), Source = path, Reference = vertices, Positions = vertices, Indices = data.Indices
        });
        if (!add) entries.Clear();
        entries.Add(entry);
        parts.ItemsSource = entries.ToArray();
        parts.SelectedItem = entry;
        surface.SetScene(entries.Select(e => e.Mesh).ToArray(), true);
        if (!add || entries.Count == 1) surface.Fit([entry.Mesh]);
    }

    void OverlayFile(string path)
    {
        if (parts.SelectedItem is not Entry entry) return;
        var extra = TriFace.Read(path);
        long replaced = extra.Morphs.Keys.Sum(key => (long)(entry.Data.Morphs.GetValueOrDefault(key)?.Length ?? 0));
        if (MorphSamples() - replaced + Samples(extra) > MaxMorphSamples)
            throw new InvalidDataException(L.T("미리보기 리소스 합계가 너무 큽니다."));
        entry.Data.OverlayManual(extra);
        RefreshMorphs();
        details.Text += "\n" + Path.GetFileName(path) + " · " + Describe(extra, entry.Data);
    }

    long MorphSamples() => entries.Sum(e => Samples(e.Data));
    static long Samples(TriFace data) => data.Morphs.Values.Sum(delta => (long)delta.Length);
    static Vector3[] Vectors(System.Windows.Media.Media3D.Point3D[] points) =>
        points.Select(p => new Vector3((float)p.X, (float)p.Y, (float)p.Z)).ToArray();

    static string Describe(TriFace data, TriFace baseline)
    {
        bool sameTopology = baseline.SameTopology(data);
        return L.F("정점 {0:N0}개 · 삼각형 {1:N0}개 · 모프 {2:N0}개", data.Vertices.Length, data.Indices.Length / 3, data.Morphs.Count)
            + " · " + L.T(sameTopology ? "토폴로지 일치" : "토폴로지 차이")
            + " · " + L.T(baseline.SameReference(data) ? "기준 정점 일치" : "기준 정점 불일치 또는 비교 불가");
    }

    void RefreshMorphs()
    {
        refreshing = true;
        var entry = parts.SelectedItem as Entry;
        morphs.ItemsSource = entry?.Data.Morphs.Keys.Order(StringComparer.OrdinalIgnoreCase).ToArray() ?? [];
        morphs.SelectedIndex = 0;
        strength.Value = 0;
        addPart.IsEnabled = addMorphs.IsEnabled = entry != null;
        if (entry != null) details.Text = Describe(entry.Data, entries[0].Data);
        refreshing = false;
        ApplyMorph();
    }

    void ApplyMorph()
    {
        if (refreshing) return;
        var selected = parts.SelectedItem as Entry;
        var name = morphs.SelectedItem as string;
        strength.IsEnabled = name != null;
        percent.Text = $"{strength.Value:0}%";
        foreach (var entry in entries)
        {
            var mesh = entry.Mesh;
            var points = ReferenceEquals(entry, selected) && name != null && strength.Value > 0
                ? Vectors(entry.Data.Evaluate([(name, strength.Value / 100)])) : mesh.Reference;
            if (!mesh.Positions.AsSpan().SequenceEqual(points)) mesh.Positions = points;
        }
        surface.Redraw();
    }

    internal void SelectMorph(string name, double value)
    {
        morphs.SelectedItem = name;
        if (morphs.SelectedItem == null) throw new ArgumentException("Unknown TRI morph", nameof(name));
        strength.Value = value;
    }
}
