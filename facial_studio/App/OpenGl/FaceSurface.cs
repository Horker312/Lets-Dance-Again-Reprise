using System.ComponentModel;
using System.IO;
using System.Numerics;
using System.Runtime.InteropServices;
using System.Windows.Interop;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using FaceAssets;

namespace FacialStudio.OpenGl;

internal sealed class FaceSurface : HwndHost
{
    const string ClassName = "FacialStudio.OpenGL.FaceSurface";
    static ushort atom;
    static readonly WindowProcedure nativeProcedure = DefWindowProcW;
    nint window;
    Wgl? context;
    FaceRenderer? renderer;
    IReadOnlyList<FacePart> parts = Array.Empty<FacePart>();
    bool hair = true, dragging;
    int lastX, lastY;
    bool failed;
    FacePart? isolated;
    bool wireframe,axes,includeAuxiliary;
    FaceInspectionMode inspectionMode;
    public Vector3 Target { get; set; }
    public float Yaw { get; set; } = MathF.PI;
    public float Pitch { get; set; }
    public float Radius { get; set; } = 50;
    public float FieldOfView { get; set; } = 40;
    public string? Driver => renderer?.Driver;
    public (long Allocations,long Uploads) Statistics => (renderer?.GeometryAllocations??0,renderer?.PositionUploads??0);
    public string Diagnostics => string.Join("\n",new[]{Driver??""}.Concat(renderer?.Issues??Array.Empty<string>()));
    internal string MaterialDiagnostics => string.Join("\n",new[]{"OpenGL materials",Diagnostics}
        .Concat(renderer?.DescribeMaterials(parts)??["OpenGL has not initialized."]));
    public event Action<string>? Failed;
    internal Func<float,RenderCamera>? ViewCamera { get; set; }
    internal Func<WorldFrame>? ViewFrame { get; set; }
    internal Action<double,double>? OrbitDrag { get; set; }
    internal Action<int>? OrbitWheel { get; set; }
    internal long GuideAllocations => renderer?.GuideAllocations??0;

    public void SetScene(IReadOnlyList<FacePart> source,bool showHair)
    {
        parts=source;
        hair=showHair;
        renderer?.InvalidateScene();
        Redraw();
    }

    internal void Diagnose(FacePart? isolatedPart,bool wire=false,bool showAxes=false,bool includeNonvisual=false,FaceInspectionMode mode=FaceInspectionMode.Material)
    {
        isolated=isolatedPart;
        wireframe=wire;
        axes=showAxes;
        includeAuxiliary=includeNonvisual;
        inspectionMode=mode;
        Redraw();
    }

    public void SetHair(bool showHair) { hair=showHair; Redraw(); }
    public void Redraw() { if (window != 0) InvalidateRect(window,0,false); }

    public void Fit(IEnumerable<FacePart> candidates)
    {
        var min = new Vector3(float.PositiveInfinity);
        var max = new Vector3(float.NegativeInfinity);
        foreach (var part in candidates)
        foreach (var vertex in part.Reference)
        {
            var point = Vector3.Transform(vertex, part.PreviewTransform);
            point = new(point.X, point.Z, -point.Y);
            min = Vector3.Min(min, point);
            max = Vector3.Max(max, point);
        }
        if (!FaceScene.Finite(min) || !FaceScene.Finite(max)) return;
        Target = (min + max) * .5f;
        Radius = Math.Max(1, Math.Max(max.X - min.X, max.Y - min.Y) * 2.3f);
        Redraw();
    }

    protected override HandleRef BuildWindowCore(HandleRef parent)
    {
        // A private DC keeps the pixel format isolated from other WPF child windows.
        var module = GetModuleHandleW(null);
        if (atom == 0)
        {
            var windowClass = new WindowClass
            {
                Style=0x20, Procedure=Marshal.GetFunctionPointerForDelegate(nativeProcedure),
                Instance=module, ClassName=ClassName, Cursor=LoadCursorW(0,32512)
            };
            atom=RegisterClassW(ref windowClass);
            if (atom==0 && Marshal.GetLastWin32Error()!=1410)
                throw new Win32Exception("Cannot register the face preview surface.");
        }
        window=CreateWindowExW(0,ClassName,"",0x56000000,0,0,1,1,parent.Handle,0,module,0);
        if (window==0) throw new Win32Exception("Cannot create the face preview surface.");
        failed=false;
        try { context=new Wgl(window); renderer=new FaceRenderer(); }
        catch (Exception error) { ReportError(error); }
        finally { Wgl.wglMakeCurrent(0,0); }
        return new HandleRef(this,window);
    }

    protected override void DestroyWindowCore(HandleRef handle)
    {
        try { if (renderer!=null) { context?.MakeCurrent(); renderer.Dispose(); } }
        catch (Win32Exception) { }
        finally
        {
            renderer=null;
            context?.Dispose();
            context=null;
            DestroyWindow(handle.Handle);
            window=0;
        }
    }

    protected override nint WndProc(nint hwnd,int message,nint wParam,nint lParam,ref bool handled)
    {
        switch (message)
        {
            case 0x000F: // WM_PAINT
                try { Render(swap:true); }
                catch (Exception error) { ReportError(error); }
                ValidateRect(hwnd,0);
                handled=true;
                break;
            case 0x0014: // WM_ERASEBKGND
                handled=renderer!=null;
                return handled ? 1 : 0;
            case 0x0005: Redraw(); break;
            case 0x0201 when ViewCamera==null || OrbitDrag!=null:
                dragging=true;
                lastX=Low(lParam); lastY=High(lParam);
                SetCapture(hwnd);
                handled=true;
                break;
            case 0x0202 when dragging:
                if (dragging) ReleaseCapture();
                dragging=false;
                handled=true;
                break;
            case 0x0215: dragging=false; break;
            case 0x0200 when dragging:
                int x=Low(lParam), y=High(lParam);
                var scale=VisualTreeHelper.GetDpi(this);
                if(OrbitDrag is { } drag)
                    drag((x-lastX)/scale.DpiScaleX,(y-lastY)/scale.DpiScaleY);
                else
                {
                    Yaw-=(x-lastX)*.01f/(float)scale.DpiScaleX;
                    Pitch=Math.Clamp(Pitch+(y-lastY)*.01f/(float)scale.DpiScaleY,-1.4f,1.4f);
                }
                lastX=x; lastY=y;
                Redraw();
                handled=true;
                break;
            case 0x020A when ViewCamera==null || OrbitWheel!=null:
                if(OrbitWheel is { } wheel)wheel(High(wParam));
                else Radius=Math.Clamp(Radius*MathF.Exp(-High(wParam)*.001f),.5f,10000);
                Redraw();
                handled=true;
                break;
        }
        return 0;
    }

    void ReportError(Exception error)
    {
        if (failed) return;
        failed=true;
        Dispatcher.BeginInvoke(() => Failed?.Invoke(error.Message));
    }

    byte[]? Render(bool swap,Action<FaceRenderer,int,int>? inspect=null)
    {
        if (renderer==null||context==null||failed||!GetClientRect(window,out var rect)||rect.Right<=0||rect.Bottom<=0) return null;
        context.MakeCurrent();
        try
        {
            renderer.IsolatedPart=isolated;
            renderer.Wireframe=wireframe;
            renderer.Axes=axes;
            renderer.IncludeAuxiliary=includeAuxiliary;
            renderer.InspectionMode=inspectionMode;
            if(ViewCamera is { } camera)
                renderer.Draw(parts,hair,camera((float)rect.Right/rect.Bottom),rect.Right,rect.Bottom,ViewFrame?.Invoke());
            else renderer.Draw(parts,hair,Target,Yaw,Pitch,Radius,FieldOfView,rect.Right,rect.Bottom);
            if(inspect!=null){inspect(renderer,rect.Right,rect.Bottom);return null;}
            if (!swap) return renderer.Capture(rect.Right,rect.Bottom);
            if (!Wgl.SwapBuffers(context.Dc)) throw new Win32Exception("Could not display the OpenGL frame.");
            return null;
        }
        finally { Wgl.wglMakeCurrent(0,0); }
    }

    internal (string Name,bool Static,bool Dynamic,bool Indices)[] ReadGeometryAudit()
    {
        (string Name,bool Static,bool Dynamic,bool Indices)[] result=[];
        Render(false,(r,w,h)=>result=r.AuditGeometryBuffers());
        return result.Length!=0?result:throw new InvalidOperationException("No OpenGL geometry data.");
    }

    internal (float[] Samples,int Width,int Height) ReadDepth()
    {
        (float[] Samples,int Width,int Height) result=([],0,0);
        Render(false,(r,w,h)=>result=(r.CaptureDepth(w,h),w,h));
        return result.Samples.Length!=0?result:throw new InvalidOperationException("No OpenGL depth data.");
    }

    internal void CapturePng(string path)
    {
        if (!GetClientRect(window,out var rect) || Render(swap:false) is not { } pixels)
            throw new InvalidOperationException("The OpenGL surface has not rendered.");
        int stride=rect.Right*4;
        var row=new byte[stride];
        for (int y=0;y<rect.Bottom/2;y++)
        {
            int other=(rect.Bottom-y-1)*stride;
            Buffer.BlockCopy(pixels,y*stride,row,0,stride);
            Buffer.BlockCopy(pixels,other,pixels,y*stride,stride);
            Buffer.BlockCopy(row,0,pixels,other,stride);
        }
        var encoder=new PngBitmapEncoder();
        encoder.Frames.Add(BitmapFrame.Create(BitmapSource.Create(rect.Right,rect.Bottom,96,96,PixelFormats.Bgr32,null,pixels,stride)));
        using var stream=File.Create(path);
        encoder.Save(stream);
    }

    static short Low(nint v) => unchecked((short)(long)v);
    static short High(nint v) => unchecked((short)((long)v>>16));
    delegate nint WindowProcedure(nint window,uint message,nint wParam,nint lParam);
    [StructLayout(LayoutKind.Sequential,CharSet=CharSet.Unicode)]
    struct WindowClass
    {
        public uint Style;
        public nint Procedure;
        public int ExtraClass, ExtraWindow;
        public nint Instance, Icon, Cursor, Brush;
        public string? Menu,ClassName;
    }
    [StructLayout(LayoutKind.Sequential)] struct Rect { public int Left,Top,Right,Bottom; }
    [DllImport("user32",CharSet=CharSet.Unicode,SetLastError=true)] static extern ushort RegisterClassW(ref WindowClass windowClass);
    [DllImport("kernel32",CharSet=CharSet.Unicode)] static extern nint GetModuleHandleW(string? name);
    [DllImport("user32",CharSet=CharSet.Unicode)] static extern nint LoadCursorW(nint instance,nint cursor);
    [DllImport("user32",CharSet=CharSet.Unicode)] static extern nint CreateWindowExW(uint exStyle,string name,string title,uint style,int x,int y,int w,int h,nint parent,nint menu,nint instance,nint param);
    [DllImport("user32")] static extern nint DefWindowProcW(nint window,uint msg,nint w,nint l);
    [DllImport("user32")] static extern bool DestroyWindow(nint window);
    [DllImport("user32")] static extern bool GetClientRect(nint window,out Rect rect);
    [DllImport("user32")] static extern bool InvalidateRect(nint window,nint rect,bool erase);
    [DllImport("user32")] static extern bool ValidateRect(nint window,nint rect);
    [DllImport("user32")] static extern nint SetCapture(nint window);
    [DllImport("user32")] static extern bool ReleaseCapture();
}
