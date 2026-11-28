using System.IO;
using System.Windows;
using System.Windows.Controls;

namespace FaceAssets;

// Shared WPF dialog for the initial import checkpoint and later race changes.
// null = cancel; empty string = explicit automatic inference.
public static class RacePickerDialog
{
    public sealed record Labels(string Title,string Prompt,string Auto,string Unverified,string Apply,string Cancel,string NoRaces);

    public static string? Show(Window? owner, IReadOnlyList<FaceScene.RaceChoice> choices,
        string? initialId, Labels labels, Action<Window> theme, string? presetPath=null,
        CancellationToken cancellation=default,string? genderLabel=null)
    {
        cancellation.ThrowIfCancellationRequested();
        var rows=new[]{new FaceScene.RaceChoice("",labels.Auto,true)}.Concat(choices).ToArray();
        var list=new ComboBox{MinWidth=320,MaxWidth=560,MaxDropDownHeight=340,Margin=new Thickness(0,8,0,8),
            ItemsSource=rows.Select(r=>r.Id.Length==0?r.EditorId:r.EditorId+" · "+r.Id+(r.Compatible?"":" · "+labels.Unverified)).ToArray(),
            SelectedIndex=initialId==null?(choices.Count==0?0:-1):Array.FindIndex(rows,r=>r.Id.Equals(initialId,StringComparison.OrdinalIgnoreCase))};
        var panel=new StackPanel{Margin=new Thickness(16),MaxWidth=560};
        if(presetPath!=null)panel.Children.Add(new TextBlock{Text=Path.GetFileName(presetPath),TextWrapping=TextWrapping.Wrap,Margin=new Thickness(0,0,0,8)});
        if(!string.IsNullOrWhiteSpace(genderLabel))panel.Children.Add(new TextBlock{Text=genderLabel,TextWrapping=TextWrapping.Wrap,Margin=new Thickness(0,0,0,8)});
        panel.Children.Add(new TextBlock{Text=labels.Prompt,TextWrapping=TextWrapping.Wrap});
        panel.Children.Add(list);
        if(choices.Count==0)panel.Children.Add(new TextBlock{Text=labels.NoRaces,TextWrapping=TextWrapping.Wrap,Margin=new Thickness(0,0,0,8)});
        var buttons=new WrapPanel{HorizontalAlignment=HorizontalAlignment.Right};
        var apply=new Button{Content=labels.Apply,IsDefault=true,MinWidth=90,IsEnabled=list.SelectedIndex>=0};
        list.SelectionChanged+=(_,_)=>apply.IsEnabled=list.SelectedIndex>=0;
        buttons.Children.Add(apply);
        buttons.Children.Add(new Button{Content=labels.Cancel,IsCancel=true,MinWidth=90});
        panel.Children.Add(buttons);
        var dialog=new Window{Owner=owner,Title=labels.Title,WindowStartupLocation=owner==null?WindowStartupLocation.CenterScreen:WindowStartupLocation.CenterOwner,
            SizeToContent=SizeToContent.WidthAndHeight,ResizeMode=ResizeMode.NoResize,ShowInTaskbar=false,Content=panel};
        theme(dialog);
        apply.Click+=(_,_)=>dialog.DialogResult=true;
        var dispatcher=dialog.Dispatcher;
        using var registration=cancellation.Register(()=>{
            if(!dispatcher.HasShutdownStarted)dispatcher.BeginInvoke(new Action(()=>{if(dialog.IsVisible)dialog.Close();}));
        });
        cancellation.ThrowIfCancellationRequested();
        bool? accepted=dialog.ShowDialog();
        cancellation.ThrowIfCancellationRequested();
        return accepted==true&&list.SelectedIndex>=0?rows[list.SelectedIndex].Id:null;
    }
}
