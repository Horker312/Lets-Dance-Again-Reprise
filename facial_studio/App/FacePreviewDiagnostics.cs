using System.IO;
using System.Numerics;
using System.Windows;
using System.Windows.Controls;
using FaceAssets;
using FacialStudio.OpenGl;
using Microsoft.Win32;

namespace FacialStudio;

public sealed partial class FacePreview
{
    readonly Dictionary<FacePart,bool> diagnosticHidden=new();
    readonly ComboBox diagnosticParts=new(), diagnosticMode=new();
    readonly CheckBox isolatePart=new(), wirePart=new(), axesPart=new();
    readonly TextBox partDetail=new(){IsReadOnly=true,TextWrapping=TextWrapping.Wrap,MaxHeight=130,
        VerticalScrollBarVisibility=ScrollBarVisibility.Auto};

    UIElement BuildPartInspection()
    {
        var panel=new StackPanel();
        panel.Children.Add(diagnosticParts);
        diagnosticMode.ItemsSource=new[]{L.T("최종 재질"),L.T("Diffuse 단독"),L.T("텍스처 없는 형상"),L.T("UV 검사"),L.T("알파 검사")};
        diagnosticMode.SelectedIndex=0;
        diagnosticMode.SelectionChanged+=(_,_)=>UpdatePartInspection();
        panel.Children.Add(diagnosticMode);
        var controls=new WrapPanel();
        panel.Children.Add(controls);
        foreach(var (check,label) in new[]{
            (isolatePart,"선택 부품만 표시"),(wirePart,"와이어프레임"),(axesPart,"머리 좌표축")})
        {
            check.Content=L.T(label);
            check.Margin=new Thickness(3);
            check.Click+=(_,_)=>UpdatePartInspection();
            controls.Children.Add(check);
        }
        Add("선택 부품 표시 전환",()=>{if(diagnosticParts.SelectedItem is FacePart part){diagnosticHidden.TryAdd(part,part.Hidden);part.Hidden=!part.Hidden;UpdatePartInspection();}});
        Add("깊이 버퍼 저장",()=>{
            var dialog=new SaveFileDialog{Filter="PNG|*.png",FileName="face-depth.png"};
            if(dialog.ShowDialog(Window.GetWindow(this))!=true)return;
            try{SaveDepth(dialog.FileName);}
            catch(Exception error)when(ImportFiles.Expected(error)){partDetail.Text=error.Message;}
        });
        panel.Children.Add(partDetail);
        diagnosticParts.SelectionChanged+=(_,_)=>UpdatePartInspection();
        var expander=new Expander{Header=L.T("부품별 미리보기 검사"),Content=panel};
        expander.Collapsed+=(_,_)=>ResetInspection();
        expander.IsVisibleChanged+=(_,_)=>{if(!expander.IsVisible)ResetInspection();};
        return expander;
        void Add(string label,Action action){var button=new Button{Content=L.T(label)};button.Click+=(_,_)=>action();controls.Children.Add(button);}
    }

    void ResetInspection()
    {
        foreach(var (part,hidden) in diagnosticHidden)part.Hidden=hidden;
        diagnosticHidden.Clear();
        isolatePart.IsChecked=wirePart.IsChecked=axesPart.IsChecked=false;
        diagnosticMode.SelectedIndex=0;
        UpdatePartInspection();
    }

    void RefreshInspection(FaceScene? scene)
    {
        ResetInspection();
        diagnosticParts.ItemsSource=scene?.Parts;
        if(scene?.Parts.Count>0)diagnosticParts.SelectedIndex=0;
        UpdatePartInspection();
    }

    void UpdatePartInspection()
    {
        var part=diagnosticParts.SelectedItem as FacePart;
        viewport.Diagnose(isolatePart.IsChecked==true?part:null,wirePart.IsChecked==true,axesPart.IsChecked==true,mode:(FaceInspectionMode)Math.Max(0,diagnosticMode.SelectedIndex));
        partDetail.Text=part==null?"":FacePartDiagnostics.Describe(part);
    }

    internal void SaveDepth(string path)
    {
        var (values,width,height)=viewport.ReadDepth();
        float minimum=values.Min();
        float span=Math.Max(1-minimum,1e-8f);
        byte[] pixels=new byte[values.Length];
        for(int y=0;y<height;y++)for(int x=0;x<width;x++)
            pixels[y*width+x]=(byte)Math.Clamp((1-values[(height-y-1)*width+x])/span*255,0,255);
        var bitmap=System.Windows.Media.Imaging.BitmapSource.Create(width,height,96,96,
            System.Windows.Media.PixelFormats.Gray8,null,pixels,width);
        var encoder=new System.Windows.Media.Imaging.PngBitmapEncoder();
        encoder.Frames.Add(System.Windows.Media.Imaging.BitmapFrame.Create(bitmap));
        using var stream=File.Create(path);
        encoder.Save(stream);
    }
}
