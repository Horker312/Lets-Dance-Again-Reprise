using System.Runtime.InteropServices;

namespace FacialStudio.OpenGl;

// Windows x64 uses a single native calling convention for these entry points.
// This binding is limited to the OpenGL calls used by the face surface.
internal sealed unsafe class Gl
{
    static readonly nint Library = NativeLibrary.Load("opengl32.dll");
    internal static nint Address(string name)
    {
        nint address = Wgl.wglGetProcAddress(name);
        if (address is 0 or 1 or 2 or 3 or -1)
            address = NativeLibrary.GetExport(Library, name);
        return address;
    }
    internal readonly delegate* unmanaged<float,float,float,float,void> ClearColor = (delegate* unmanaged<float,float,float,float,void>)Address("glClearColor");
    internal readonly delegate* unmanaged<uint,void> Clear = (delegate* unmanaged<uint,void>)Address("glClear");
    internal readonly delegate* unmanaged<int,int,int,int,void> Viewport = (delegate* unmanaged<int,int,int,int,void>)Address("glViewport");
    internal readonly delegate* unmanaged<uint,void> Enable = (delegate* unmanaged<uint,void>)Address("glEnable");
    internal readonly delegate* unmanaged<uint,void> Disable = (delegate* unmanaged<uint,void>)Address("glDisable");
    internal readonly delegate* unmanaged<uint,uint,void> PolygonMode = (delegate* unmanaged<uint,uint,void>)Address("glPolygonMode");
    internal readonly delegate* unmanaged<uint,void> DepthFunc = (delegate* unmanaged<uint,void>)Address("glDepthFunc");
    internal readonly delegate* unmanaged<byte,void> DepthMask = (delegate* unmanaged<byte,void>)Address("glDepthMask");
    internal readonly delegate* unmanaged<uint,uint,void> BlendFunc = (delegate* unmanaged<uint,uint,void>)Address("glBlendFunc");
    internal readonly delegate* unmanaged<uint,void> FrontFace = (delegate* unmanaged<uint,void>)Address("glFrontFace");
    internal readonly delegate* unmanaged<uint,void> CullFace = (delegate* unmanaged<uint,void>)Address("glCullFace");
    internal readonly delegate* unmanaged<float,float,void> PolygonOffset = (delegate* unmanaged<float,float,void>)Address("glPolygonOffset");
    internal readonly delegate* unmanaged<uint,int,uint,nint,void> DrawElements = (delegate* unmanaged<uint,int,uint,nint,void>)Address("glDrawElements");
    internal readonly delegate* unmanaged<int,int,int,int,uint,uint,void*,void> ReadPixels = (delegate* unmanaged<int,int,int,int,uint,uint,void*,void>)Address("glReadPixels");
    internal readonly delegate* unmanaged<void> Finish = (delegate* unmanaged<void>)Address("glFinish");
    internal readonly delegate* unmanaged<uint,nint> GetString = (delegate* unmanaged<uint,nint>)Address("glGetString");
    internal readonly delegate* unmanaged<uint,int*,void> GetIntegerv = (delegate* unmanaged<uint,int*,void>)Address("glGetIntegerv");
    internal readonly delegate* unmanaged<uint> GetError = (delegate* unmanaged<uint>)Address("glGetError");
    internal readonly delegate* unmanaged<int,uint*,void> GenVertexArrays = (delegate* unmanaged<int,uint*,void>)Address("glGenVertexArrays");
    internal readonly delegate* unmanaged<uint,void> BindVertexArray = (delegate* unmanaged<uint,void>)Address("glBindVertexArray");
    internal readonly delegate* unmanaged<int,uint*,void> DeleteVertexArrays = (delegate* unmanaged<int,uint*,void>)Address("glDeleteVertexArrays");
    internal readonly delegate* unmanaged<int,uint*,void> GenBuffers = (delegate* unmanaged<int,uint*,void>)Address("glGenBuffers");
    internal readonly delegate* unmanaged<uint,uint,void> BindBuffer = (delegate* unmanaged<uint,uint,void>)Address("glBindBuffer");
    internal readonly delegate* unmanaged<uint,nint,void*,uint,void> BufferData = (delegate* unmanaged<uint,nint,void*,uint,void>)Address("glBufferData");
    internal readonly delegate* unmanaged<uint,nint,nint,void*,void> BufferSubData = (delegate* unmanaged<uint,nint,nint,void*,void>)Address("glBufferSubData");
    internal readonly delegate* unmanaged<int,uint*,void> DeleteBuffers = (delegate* unmanaged<int,uint*,void>)Address("glDeleteBuffers");
    internal readonly delegate* unmanaged<uint,int,uint,byte,int,nint,void> VertexAttribPointer = (delegate* unmanaged<uint,int,uint,byte,int,nint,void>)Address("glVertexAttribPointer");
    internal readonly delegate* unmanaged<uint,void> EnableVertexAttribArray = (delegate* unmanaged<uint,void>)Address("glEnableVertexAttribArray");
    internal readonly delegate* unmanaged<uint,uint> CreateShader = (delegate* unmanaged<uint,uint>)Address("glCreateShader");
    internal readonly delegate* unmanaged<uint,int,byte**,int*,void> ShaderSource = (delegate* unmanaged<uint,int,byte**,int*,void>)Address("glShaderSource");
    internal readonly delegate* unmanaged<uint,void> CompileShader = (delegate* unmanaged<uint,void>)Address("glCompileShader");
    internal readonly delegate* unmanaged<uint,uint,int*,void> GetShaderiv = (delegate* unmanaged<uint,uint,int*,void>)Address("glGetShaderiv");
    internal readonly delegate* unmanaged<uint,int,int*,byte*,void> GetShaderInfoLog = (delegate* unmanaged<uint,int,int*,byte*,void>)Address("glGetShaderInfoLog");
    internal readonly delegate* unmanaged<uint,void> DeleteShader = (delegate* unmanaged<uint,void>)Address("glDeleteShader");
    internal readonly delegate* unmanaged<uint> CreateProgram = (delegate* unmanaged<uint>)Address("glCreateProgram");
    internal readonly delegate* unmanaged<uint,uint,void> AttachShader = (delegate* unmanaged<uint,uint,void>)Address("glAttachShader");
    internal readonly delegate* unmanaged<uint,void> LinkProgram = (delegate* unmanaged<uint,void>)Address("glLinkProgram");
    internal readonly delegate* unmanaged<uint,uint,int*,void> GetProgramiv = (delegate* unmanaged<uint,uint,int*,void>)Address("glGetProgramiv");
    internal readonly delegate* unmanaged<uint,int,int*,byte*,void> GetProgramInfoLog = (delegate* unmanaged<uint,int,int*,byte*,void>)Address("glGetProgramInfoLog");
    internal readonly delegate* unmanaged<uint,void> DeleteProgram = (delegate* unmanaged<uint,void>)Address("glDeleteProgram");
    internal readonly delegate* unmanaged<uint,void> UseProgram = (delegate* unmanaged<uint,void>)Address("glUseProgram");
    internal readonly delegate* unmanaged<uint,byte*,int> GetUniformLocation = (delegate* unmanaged<uint,byte*,int>)Address("glGetUniformLocation");
    internal readonly delegate* unmanaged<int,int,void> Uniform1i = (delegate* unmanaged<int,int,void>)Address("glUniform1i");
    internal readonly delegate* unmanaged<int,float,void> Uniform1f = (delegate* unmanaged<int,float,void>)Address("glUniform1f");
    internal readonly delegate* unmanaged<int,float,float,void> Uniform2f = (delegate* unmanaged<int,float,float,void>)Address("glUniform2f");
    internal readonly delegate* unmanaged<int,float,float,float,void> Uniform3f = (delegate* unmanaged<int,float,float,float,void>)Address("glUniform3f");
    internal readonly delegate* unmanaged<int,int,byte,float*,void> UniformMatrix4fv = (delegate* unmanaged<int,int,byte,float*,void>)Address("glUniformMatrix4fv");
    internal readonly delegate* unmanaged<int,uint*,void> GenTextures = (delegate* unmanaged<int,uint*,void>)Address("glGenTextures");
    internal readonly delegate* unmanaged<int,uint*,void> DeleteTextures = (delegate* unmanaged<int,uint*,void>)Address("glDeleteTextures");
    internal readonly delegate* unmanaged<uint,uint,void> BindTexture = (delegate* unmanaged<uint,uint,void>)Address("glBindTexture");
    internal readonly delegate* unmanaged<uint,uint,int,void> TexParameteri = (delegate* unmanaged<uint,uint,int,void>)Address("glTexParameteri");
    internal readonly delegate* unmanaged<uint,int,int,int,int,int,uint,uint,void*,void> TexImage2D = (delegate* unmanaged<uint,int,int,int,int,int,uint,uint,void*,void>)Address("glTexImage2D");
    internal readonly delegate* unmanaged<uint,void> GenerateMipmap = (delegate* unmanaged<uint,void>)Address("glGenerateMipmap");
    internal readonly delegate* unmanaged<uint,void> ActiveTexture = (delegate* unmanaged<uint,void>)Address("glActiveTexture");
}
