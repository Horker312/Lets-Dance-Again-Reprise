using System.Globalization;
using System.Windows;
using System.Windows.Controls;

namespace FaceAssets;

public sealed partial class FaceAssetPanel
{
    sealed record AdjustTarget(string Key,string Label);
    void AdjustHeadParts()
    {
        if(importingSelection)return;
        var scene=Require();
        if(scene.JslotPath==null||scene.ExportedNifPath!=null||scene.Parts.Any(p=>p.ExportedGeometry))
            throw new InvalidOperationException(tr("원본 프리셋에서 조립한 머리 부품만 조절할 수 있습니다."));
        var keys=new[]{"HPOS","HPOS_B"}.Concat(scene.Parts.Where(p=>p.HeadPartType>=7&&p.HeadPartType!=uint.MaxValue)
            .Select(p=>"HPOS_X"+p.HeadPartType.ToString(CultureInfo.InvariantCulture))).Distinct(StringComparer.Ordinal);
        var choices=keys.Select(k=>new AdjustTarget(k,(k=="HPOS"?tr("헤어"):k=="HPOS_B"?tr("수염 타입"):tr("추가 HeadPart")+" "+k[6..])+" · "+
            string.Join(", ",HairPositionerPreset.Targets(scene,k).Select(p=>p.Name))))
            .Where(c=>HairPositionerPreset.Targets(scene,c.Key).Length>0).ToArray();
        if(choices.Length==0)throw new InvalidOperationException(tr("확인된 조절 대상이 없습니다."));
        var dialog=NewAssetDialog(Window.GetWindow(this),"머리 부품 조절",620,600);
        var panel=new StackPanel{Margin=new Thickness(12)};
        dialog.Content=new ScrollViewer{Content=panel,VerticalScrollBarVisibility=ScrollBarVisibility.Auto};
        panel.Children.Add(new TextBlock{Text=tr("프리셋은 변경하지 않습니다. 적용 후 얼굴 설정 파일에 저장할 수 있습니다."),TextWrapping=TextWrapping.Wrap});
        if(scene.DeferredHeadPartOffsets.Count>0||scene.Warnings.Any(w=>w.StartsWith("HairPositioner target deferred:",StringComparison.Ordinal)))
            panel.Children.Add(new TextBlock{Text=tr("보류된 조절값은 현재 화면에 적용되지 않았을 수 있습니다. 상세 진단을 확인하세요."),TextWrapping=TextWrapping.Wrap});
        var targets=new ComboBox{ItemsSource=choices,DisplayMemberPath=nameof(AdjustTarget.Label),Margin=new Thickness(0,8,0,8)};
        panel.Children.Add(targets);
        var pivot=new ComboBox{ItemsSource=new[]{tr("머리 본"),tr("부품 중심"),tr("모델 원점")},Margin=new Thickness(0,4,0,8)};
        panel.Children.Add(new TextBlock{Text=tr("피벗")});panel.Children.Add(pivot);
        var edits=new TextBox[9];
        for(int i=0;i<9;i++)
        {
            var row=new DockPanel{Margin=new Thickness(0,2,0,2)};
            var label=new TextBlock{Text=tr(i<3?"이동":i<6?"회전 (도)":"크기")+" "+"XYZ"[i%3],Width=125,VerticalAlignment=VerticalAlignment.Center};
            DockPanel.SetDock(label,Dock.Left);row.Children.Add(label);
            edits[i]=new TextBox{MinWidth=120};row.Children.Add(edits[i]);panel.Children.Add(row);
        }
        void Display(HeadPartOffsetSetting setting)
        {
            for(int i=0;i<9;i++)edits[i].Text=setting.Channels[i].ToString("R",CultureInfo.InvariantCulture);
            pivot.SelectedIndex=setting.Pivot;
        }
        var initial=choices.ToDictionary(c=>c.Key,c=>HairPositionerPreset.Current(scene,c.Key),StringComparer.Ordinal);
        var drafts=new Dictionary<string,(string[] Values,int Pivot)>(StringComparer.Ordinal);
        var explicitlyReviewed=new HashSet<string>(StringComparer.Ordinal);
        string? active=null;
        void CaptureDraft()
        {
            if(active!=null)drafts[active]=(edits.Select(e=>e.Text).ToArray(),pivot.SelectedIndex);
        }
        targets.SelectionChanged+=(_,_)=>{
            CaptureDraft();
            if(targets.SelectedItem is not AdjustTarget selected){active=null;return;}
            active=selected.Key;
            if(drafts.TryGetValue(active,out var draft))
            {for(int i=0;i<9;i++)edits[i].Text=draft.Values[i];pivot.SelectedIndex=draft.Pivot;}
            else Display(initial[active]);
        };
        var buttons=new WrapPanel{Margin=new Thickness(0,10,0,0)};panel.Children.Add(buttons);
        Button Add(string text){var button=new Button{Content=tr(text),Margin=new Thickness(0,0,6,6)};buttons.Children.Add(button);return button;}
        Add("기본값 초기화").Click+=(_,_)=>{if(active!=null){explicitlyReviewed.Add(active);Display(new(active,[0,0,0,0,0,0,1,1,1],0));}};
        Add("편집 시작값 복원").Click+=(_,_)=>{if(active!=null){explicitlyReviewed.Remove(active);Display(initial[active]);}};
        Add("프리셋 값 복원").Click+=(_,_)=>{
            if(active==null)return;
            explicitlyReviewed.Add(active);
            if(scene.PresetHairPositioner?.Groups.GetValueOrDefault(active) is {Invalid:false} stored)
                Display(new(active,stored.Channels,stored.Pivot));
            else Display(new(active,[0,0,0,0,0,0,1,1,1],0));
        };
        var feedback=new TextBlock{TextWrapping=TextWrapping.Wrap};panel.Children.Add(feedback);
        Add("보류된 조절값 불러오기").Click+=(_,_)=>{
            if(active!=null&&scene.DeferredHeadPartOffsets.FirstOrDefault(x=>x.Target==active) is { } saved)
            {explicitlyReviewed.Add(active);Display(saved);feedback.Text=tr("저장 리소스가 변경되었을 수 있습니다. 값을 확인한 뒤 적용하세요.");}
        };
        bool applied=false;
        Add("적용").Click+=(_,_)=>{
            if(!ReferenceEquals(Scene,scene))return;
            CaptureDraft();var changes=new List<HeadPartOffsetSetting>();
            foreach(var (key,draft) in drafts)
            {
                var values=new float[9];
                for(int i=0;i<9;i++)if(!float.TryParse(draft.Values[i],NumberStyles.Float,CultureInfo.InvariantCulture,out values[i])&&
                    !float.TryParse(draft.Values[i],NumberStyles.Float,CultureInfo.CurrentCulture,out values[i]))
                {feedback.Text=key+": "+tr("숫자 값을 확인하세요.");return;}
                if(values.SequenceEqual(initial[key].Channels)&&draft.Pivot==initial[key].Pivot&&
                    !explicitlyReviewed.Contains(key))continue;
                changes.Add(new(key,values,draft.Pivot));
            }
            if(!HairPositionerPreset.TrySetMany(scene,changes,out string error)){feedback.Text=error;return;}
            applied=changes.Count>0;dialog.DialogResult=true;
        };
        var cancel=Add("취소");cancel.IsCancel=true;
        targets.SelectedIndex=0;
        dialog.ShowDialog();
        if(applied&&ReferenceEquals(Scene,scene))Notify();
    }

    // Explicit session visibility control for runtime-generated parts. Never
    // guess Erin emotion state or make authored NIF-cull/collision geometry visible.
    void ChooseHeadPartVisibility()
    {
        if(importingSelection)return;
        var scene=Require();var dialog=NewAssetDialog(Window.GetWindow(this),"머리 부품 표시 설정",620,500);
        var panel=new DockPanel{Margin=new Thickness(12)};dialog.Content=panel;
        var buttons=DialogButtons(dialog,"적용");DockPanel.SetDock(buttons,Dock.Bottom);panel.Children.Add(buttons);
        var content=new StackPanel();panel.Children.Add(new ScrollViewer{Content=content,VerticalScrollBarVisibility=ScrollBarVisibility.Auto});
        content.Children.Add(new TextBlock{Text=tr("현재 미리보기에서만 부품 표시를 변경합니다."),TextWrapping=TextWrapping.Wrap});
        var rows=scene.Parts.Where(p=>p.VisibleInPreview).Select(p=>(Part:p,Check:new CheckBox{Content=p.Name+" · "+p.PreviewRole,IsChecked=!p.UserPreviewHidden})).ToArray();
        foreach(var row in rows)content.Children.Add(row.Check);
        if(dialog.ShowDialog()!=true||!ReferenceEquals(Scene,scene))return;
        foreach(var row in rows)
        {
            bool hide=row.Check.IsChecked!=true;
            if(hide!=row.Part.UserPreviewHidden)
                scene.DeferredHeadPartVisibility.RemoveAll(v=>v.Owner==row.Part.HeadPartId&&v.Name==row.Part.Name&&v.Shape==row.Part.SourceShapeIndex);
            row.Part.UserPreviewHidden=hide;
        }
        Notify();
    }
}
