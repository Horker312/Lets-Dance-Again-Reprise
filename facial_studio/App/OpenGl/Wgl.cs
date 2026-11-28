using System.ComponentModel;
using System.Runtime.InteropServices;

namespace FacialStudio.OpenGl;

internal sealed unsafe class Wgl : IDisposable
{
    public nint Dc { get; }
    readonly nint window;
    nint context;

    public Wgl(nint window)
    {
        this.window = window;
        Dc = GetDC(window);
        nint bootstrap = 0;
        try
        {
            var format = new PixelFormat
            {
                Size = (ushort)sizeof(PixelFormat), Version = 1,
                Flags = 0x25, ColorBits = 32, AlphaBits = 8, DepthBits = 24
            };
            int id = ChoosePixelFormat(Dc, &format);
            if (id == 0 || !SetPixelFormat(Dc, id, &format))
                throw new Win32Exception("Could not set the OpenGL pixel format.");
            bootstrap = wglCreateContext(Dc);
            if (bootstrap == 0 || !wglMakeCurrent(Dc, bootstrap))
                throw new Win32Exception("Could not create the WGL context.");
            var create = (delegate* unmanaged<nint,nint,int*,nint>)Gl.Address("wglCreateContextAttribsARB");
            // WGL_ARB_create_context and WGL_ARB_create_context_profile.
            int* attributes = stackalloc int[] { 0x2091, 3, 0x2092, 3, 0x9126, 1, 0 };
            context = create(Dc, 0, attributes);
            if (context == 0)
                throw new NotSupportedException("OpenGL 3.3 Core is unavailable.");
            MakeCurrent();
        }
        catch
        {
            Dispose();
            throw;
        }
        finally
        {
            if (bootstrap != 0) wglDeleteContext(bootstrap);
        }
    }

    public void MakeCurrent()
    {
        if (!wglMakeCurrent(Dc, context)) throw new Win32Exception("The OpenGL context is unavailable.");
    }

    public void Dispose()
    {
        wglMakeCurrent(0, 0);
        if (context != 0) { wglDeleteContext(context); context = 0; }
        if (Dc != 0) ReleaseDC(window, Dc);
    }

    [StructLayout(LayoutKind.Sequential)]
    struct PixelFormat
    {
        public ushort Size, Version;
        public uint Flags;
        public byte PixelType, ColorBits, RedBits, RedShift, GreenBits, GreenShift, BlueBits, BlueShift,
            AlphaBits, AlphaShift, AccumBits, AccumRedBits, AccumGreenBits, AccumBlueBits, AccumAlphaBits,
            DepthBits, StencilBits, AuxBuffers, LayerType, Reserved;
        public uint LayerMask, VisibleMask, DamageMask;
    }

    [DllImport("user32")] static extern nint GetDC(nint window);
    [DllImport("user32")] static extern int ReleaseDC(nint window, nint dc);
    [DllImport("gdi32")] static extern int ChoosePixelFormat(nint dc, PixelFormat* format);
    [DllImport("gdi32")] static extern bool SetPixelFormat(nint dc, int id, PixelFormat* format);
    [DllImport("gdi32")] internal static extern bool SwapBuffers(nint dc);
    [DllImport("opengl32")] static extern nint wglCreateContext(nint dc);
    [DllImport("opengl32")] static extern bool wglDeleteContext(nint context);
    [DllImport("opengl32")] internal static extern bool wglMakeCurrent(nint dc, nint context);
    [DllImport("opengl32", CharSet = CharSet.Ansi)] internal static extern nint wglGetProcAddress(string name);
}
