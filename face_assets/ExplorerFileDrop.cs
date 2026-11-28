using System.IO;
using System.Windows;

namespace FaceAssets;

// Use bubbling events so specific file targets take precedence over window-wide fallback.
public static class ExplorerFileDrop {
 public static bool Ends(string path,string extension)=>path.EndsWith(extension,StringComparison.OrdinalIgnoreCase);
 public static bool Has(IDataObject data,Func<string[],bool> accepts){try{return data.GetDataPresent(DataFormats.FileDrop)&&data.GetData(DataFormats.FileDrop) is string[] paths&&paths.Length>0&&accepts(paths);}catch{return false;}}
 public static bool Single(string[] paths,params string[] extensions)=>paths.Length==1&&extensions.Any(x=>Ends(paths[0],x));
 public static void BindAsync(UIElement target,Func<string[],bool> accepts,Func<string[],Task> load,Action<Exception> report){
  target.AllowDrop=true;
  void Over(object sender,DragEventArgs e){if(!e.Data.GetDataPresent(DataFormats.FileDrop)||!Has(e.Data,accepts))return;e.Effects=DragDropEffects.Copy;e.Handled=true;}
  target.DragEnter+=Over;target.DragOver+=Over;
  target.Drop+=async(_,e)=>{if(!Has(e.Data,accepts))return;var paths=(string[])e.Data.GetData(DataFormats.FileDrop);e.Handled=true;e.Effects=DragDropEffects.Copy;try{await load(paths);}catch(Exception ex){report(ex);}};
 }
 public static void Bind(UIElement target,Func<string[],bool> accepts,Action<string[]> load,Action<Exception> report)=>BindAsync(target,accepts,paths=>{load(paths);return Task.CompletedTask;},report);
}
