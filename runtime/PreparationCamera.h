#pragma once
#include "CameraStage.h"
#include "SessionCore.h"
namespace DanceStudio {
// Camera-only adjustment in the selected subject's yaw-relative space.
inline bool MayMovePreparationCamera(SessionState state,bool recorded,bool owns,bool blocked){
 return (state==SessionState::Preparing||state==SessionState::Armed)&&recorded&&owns&&!blocked;
}
inline Vec PreparationCameraStep(Quat firstDirection,Vec axes,double seconds){
 if(!std::isfinite(seconds)||seconds<=0)return {};
 auto forward=firstDirection.Apply({0,1,0});forward.z=0;
 if(Dot(forward,forward)<1e-8){auto right=firstDirection.Apply({1,0,0});right.z=0;forward=Cross(Vec{0,0,1},right);}
 if(Dot(forward,forward)<1e-8)forward={0,1,0};
 forward=Unit(forward);auto right=Cross(forward,Vec{0,0,1});
 auto delta=right*axes.x+forward*axes.y+Vec{0,0,axes.z};
 const auto length=std::sqrt(Dot(delta,delta));if(length>1)delta=delta*(1/length);
 // Equal translation speed on all axes, independent of rendering FPS.
 constexpr double speed=100.;
 return delta*(speed*std::min(seconds,.1));
}
// Change only the native free-camera translation setting during our ownership.
// Do not overwrite a value changed by another owner while the lease was active.
struct FreeCameraSpeedLease {
 float original{},applied{};bool active{},restoring{};
 bool Acquire(float current){if(active||!std::isfinite(current)||current<=0)return false;original=current;applied=current*.5f;active=true;restoring=false;return true;}
 std::optional<float> Release(std::optional<float> current){if(!active)return {};if(!current){restoring=true;return {};}active=false;restoring=false;if(*current==applied)return original;return {};}
};
}
