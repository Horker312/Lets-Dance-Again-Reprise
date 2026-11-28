using System.Numerics;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using FaceAssets;
using FacialStudio.OpenGl;
using V=System.Numerics.Vector3;

namespace DanceStudio;

public sealed class PreviewView : Border
{
    readonly TextBlock warning = new()
    {
        Foreground=Brushes.LightGray,HorizontalAlignment=HorizontalAlignment.Center,
        VerticalAlignment=VerticalAlignment.Center,TextWrapping=TextWrapping.Wrap,Visibility=Visibility.Collapsed
    };
    readonly FaceSurface surface = new();
    readonly DanceRenderScene scene;
    readonly bool orbit;
    bool validCamera,renderFailed,faceMirror,faceZoom;
    double aspect=16.0/9,yaw=28,pitch=12,distance=370;
    double cameraFov=48;
    Pose cameraPose=new(V.Zero,Quaternion.Identity,V.One);
    IReadOnlyList<FacePart>? surfaceParts;

    public PreviewView(bool orbit):this(orbit,new()) {}

    internal PreviewView(bool orbit,DanceRenderScene scene)
    {
        this.orbit=orbit;
        this.scene=scene;
        Background=new SolidColorBrush(Color.FromRgb(17,23,34));
        CornerRadius=new CornerRadius(8);
        ClipToBounds=true;
        var frame=new Grid{Background=Brushes.Black};
        Child=frame;
        frame.Children.Add(surface);
        frame.Children.Add(warning);
        surface.HorizontalAlignment=orbit?HorizontalAlignment.Stretch:HorizontalAlignment.Center;
        surface.VerticalAlignment=orbit?VerticalAlignment.Stretch:VerticalAlignment.Center;
        surface.ViewCamera=ViewCamera;
        surface.ViewFrame=()=>scene.Frame(!IsFaceZoom);
        surface.Failed+=error=>
        {
            renderFailed=true;
            StartupDiagnostics.Record("OpenGL preview",error);
            RefreshVisibility();
        };
        if(orbit)
        {
            surface.OrbitDrag=(dx,dy)=>
            {
                yaw+=dx*.4;
                pitch=Math.Clamp(pitch-dy*.3,-65,75);
            };
            surface.OrbitWheel=delta=>distance=Math.Clamp(distance*Math.Pow(.9,delta/120.0),
                scene.Rig?.SkeletonOnly==true?.5:70,scene.Rig?.SkeletonOnly==true?100000:2000);
        }
        SizeChanged+=(_,_)=>FitAspect();
        RefreshVisibility();
    }

    internal bool HasRig=>scene.Rig!=null;
    internal FaceSurface RenderSurface=>surface;
    internal double FieldOfView=>orbit?IsFaceZoom?36:48:cameraFov;
    internal (double Width,double Height) ViewportSize=>(surface.Width,surface.Height);
    internal object RenderStatistics=>new { Driver=surface.Driver, Faces=scene.Faces.Count, Guides=scene.Guides.Count,
        FaceAllocations=surface.Statistics.Allocations,FaceUploads=surface.Statistics.Uploads,
        GuideAllocations=surface.GuideAllocations,CameraValid=orbit||validCamera };
    internal bool CanCapture=>!renderFailed&&(orbit||validCamera);
    internal WorldFrame Frame=>scene.Frame(!IsFaceZoom);

    bool IsFaceZoom=>orbit&&faceZoom&&scene.FaceCenter.HasValue;

    public void SetCameraValid(bool valid)
    {
        if(orbit||valid==validCamera)return;
        validCamera=valid;
        RefreshVisibility();
    }

    void RefreshVisibility()
    {
        bool show=!renderFailed&&(orbit||validCamera);
        surface.Visibility=show?Visibility.Visible:Visibility.Hidden;
        warning.Text=UiText.T(renderFailed?"previewOpenGlFailed":"t0318");
        warning.Visibility=show?Visibility.Collapsed:Visibility.Visible;
        if(show)surface.Redraw();
    }

    public void SetAspect(double ratio)
    {
        aspect=ratio;
        FitAspect();
    }

    void FitAspect()
    {
        if(!orbit&&ActualWidth>0&&ActualHeight>0)
        {
            surface.Width=Math.Min(ActualWidth,ActualHeight*aspect);
            surface.Height=surface.Width/aspect;
        }
        surface.Redraw();
    }

    public void SetRig(Rig rig)
    {
        scene.SetRig(rig);
        distance=370;
        if(rig.SkeletonOnly&&scene.World is { } world)
        {
            var span=world.Select(p=>p.T).Aggregate(V.Max)-world.Select(p=>p.T).Aggregate(V.Min);
            distance=Math.Max(2,span.Length()*1.5);
        }
        SyncSurface();
    }

    public void Clear()
    {
        scene.SetRig(null);
        if(!orbit)SetCameraValid(false);
        SyncSurface();
    }

    public void SetFace(FaceScene? face)
    {
        scene.SetFace(face);
        SyncSurface();
    }

    internal void SyncSurface()
    {
        if(!ReferenceEquals(surfaceParts,scene.Faces))
        {
            surfaceParts=scene.Faces;
            surface.SetScene(surfaceParts,scene.ShowHair);
        }
        else surface.SetHair(scene.ShowHair);
    }

    public void SetFaceMirror(bool mirror)=>SetFaceOptions(mirror,faceZoom);

    public void SetFaceOptions(bool mirror,bool zoom)
    {
        faceMirror=mirror;
        faceZoom=zoom;
        surface.Redraw();
    }

    public string Mode=>scene.Mode;
    public string FaceIssue=>scene.FaceIssue;

    public void SetStageYaw(double degrees)
    {
        scene.SetFloorYaw(degrees);
        surface.Redraw();
    }

    public void Update(Pose[] world)
    {
        scene.Update(world,faceMirror);
        SyncSurface();
    }

    public void Camera(Pose pose,double fov,double yawDegrees,string axis,bool mirror=false)
    {
        if(orbit)return;
        cameraPose=PoseEdits.CameraView(pose,yawDegrees,axis,mirror);
        cameraFov=Math.Clamp(fov,5,140);
        surface.Redraw();
    }

    internal RenderCamera ViewCamera(float ratio)
    {
        V position,target,up;
        if(orbit)
        {
            bool zoom=IsFaceZoom;
            target=scene.Target;
            double radius=distance;
            if(zoom)
            {
                target=scene.FaceCenter!.Value;
                radius=Math.Clamp(distance/6,8,150);
            }
            double y=yaw*Math.PI/180,p=pitch*Math.PI/180;
            position=target+new V((float)(radius*Math.Sin(y)*Math.Cos(p)),(float)(radius*Math.Cos(y)*Math.Cos(p)),(float)(radius*Math.Sin(p)));
            up=V.UnitZ;
        }
        else
        {
            position=cameraPose.T;
            target=position+V.Transform(V.UnitY,cameraPose.R);
            up=V.Transform(V.UnitZ,cameraPose.R);
        }
        return new(Matrix4x4.CreateLookAt(RenderCamera.Display(position),RenderCamera.Display(target),RenderCamera.Display(up)),
            RenderCamera.Perspective((float)FieldOfView,ratio,.1f,20000,true),V.Zero);
    }
}
