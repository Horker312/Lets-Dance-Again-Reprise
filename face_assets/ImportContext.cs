using System.IO;
using System.Security.Cryptography;
namespace FaceAssets;
// Per-request ownership. No parsed faces or plugin databases are shared between profiles.
public sealed class ImportContext {
 public CancellationToken Cancellation{get;init;}
 public IProgress<string>? Progress{get;init;}
 public bool AllowUnprovenGeneratedIds{get;init;}=true; // legacy synchronous/manual entry point
 public string? SelectedRaceId{get;init;} // stable plugin-local FormID, never a runtime index
 // Optional interactive checkpoint, called on the loading worker before face evaluation. Null result cancels; empty string requests automatic inference.
 public Func<RaceMenuImport.RaceSelection,string?>? SelectRace{get;init;}
 public bool AcceptDeclaredTopology{get;init;}
 internal bool LoadExpressionExtensions{get;init;}
 public bool SkipGeneratedIds{get;init;}
 public void Stage(string name){Cancellation.ThrowIfCancellationRequested();Progress?.Report(name);}
}
public sealed record ResourceOrigin(string Logical,string Selected,string Backing,string? Archive,string Reason,string Sha256);
public static class ImportFiles {
 public static string BuildIdentity{
  get{var app=System.Reflection.Assembly.GetEntryAssembly();return "Face pipeline: shared-head-fidelity-r4.4 / application="+app?.GetName().Name+" "+app?.GetName().Version+" / app MVID="+app?.ManifestModule.ModuleVersionId+" / FaceAssets MVID="+typeof(ImportFiles).Module.ModuleVersionId;}
 }
 public static string Digest(string path){using var f=File.OpenRead(path);return Convert.ToHexString(SHA256.HashData(f));}
 public static bool Expected(Exception e)=>e is InvalidDataException or IOException or UnauthorizedAccessException or System.Text.Json.JsonException or InvalidOperationException or FormatException or ArgumentException or NotSupportedException or OverflowException or KeyNotFoundException;
}
