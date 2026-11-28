#pragma once
#include <algorithm>
#include <array>
#include <cstdint>
namespace DanceStudio {
// Same two-float POD layout as the framework's C ImVec2. No font or texture.
struct PickerIconPoint {float x,y;};
inline std::array<PickerIconPoint,10> PickerStarPoints(PickerIconPoint center,float radius){
 // Clockwise, alternating outer and inner vertices, with the upper tip first.
 constexpr std::array<PickerIconPoint,10> unit{{
  {0.f,-1.f},{.2645f,-.3641f},{.9511f,-.3090f},{.4280f,.1391f},
  {.5878f,.8090f},{0.f,.45f},{-.5878f,.8090f},{-.4280f,.1391f},
  {-.9511f,-.3090f},{-.2645f,-.3641f}}};
 std::array<PickerIconPoint,10> result{};
 for(std::size_t i=0;i<unit.size();++i)result[i]={center.x+unit[i].x*radius,center.y+unit[i].y*radius};
 return result;
}
inline constexpr std::uint32_t PickerIconColor(bool favorite){return favorite?0xFF56BDE8u:0xFFD4D4D4u;} // ImGui ABGR
}
