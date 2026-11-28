using System.Text.Json;
namespace FacialPresets;
// Compact UTF-8 snapshots keep authored objects independent from preview/UI aliases.
public sealed class EditHistory<T> {
 readonly List<byte[]> undo=[],redo=[];byte[]? pending;
 static byte[] Encode(T data)=>JsonSerializer.SerializeToUtf8Bytes(data);
 public void Begin(T data){pending??=Encode(data);}
 static void Trim(List<byte[]> stack){long bytes=0;int keep=0;for(int i=stack.Count-1;i>=0;i--){bytes+=stack[i].LongLength;if(keep>0&&(keep>=100||bytes>96L*1024*1024))break;keep++;}if(stack.Count>keep)stack.RemoveRange(0,stack.Count-keep);}
 static byte[] Pop(List<byte[]> stack){var value=stack[^1];stack.RemoveAt(stack.Count-1);return value;}
 public bool Commit(T data){if(pending==null)return false;var old=pending;pending=null;if(old.AsSpan().SequenceEqual(Encode(data)))return false;undo.Add(old);redo.Clear();Trim(undo);return true;}
 public T? Cancel(){if(pending==null)return default;var old=pending;pending=null;return JsonSerializer.Deserialize<T>(old);}
 public T? Undo(T data){if(pending!=null)Commit(data);if(undo.Count==0)return default;redo.Add(Encode(data));Trim(redo);return JsonSerializer.Deserialize<T>(Pop(undo));}
 public T? Redo(T data){if(pending!=null||redo.Count==0)return default;undo.Add(Encode(data));Trim(undo);return JsonSerializer.Deserialize<T>(Pop(redo));}
 public void Clear(){pending=null;undo.Clear();redo.Clear();}
}
