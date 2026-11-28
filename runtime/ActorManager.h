#pragma once
#include "Localization.h"
#include "ActorWindowLayout.h"
#include <atomic>
#include <memory>
#include <array>
#include <algorithm>
#include <vector>
#include "PickerSearch.h"
namespace DanceStudio {
enum class ActorAction{Open,Assign,Place,Remove,Camera,Player,Back};
struct ActorRequest{ActorAction action{};unsigned slot{};std::uint64_t revision{};};
struct ActorList {std::array<std::string,5> names,statusKeys;std::array<bool,5> assigned{},placed{};bool hasPlayer{};unsigned camera{};std::uint64_t revision{};};
// Render callbacks never touch live game objects. Requests are validated and
// resolved on the engine update thread against the published roster revision.
class ActorManager {
 struct Window{std::atomic_bool IsOpen{false},BlockUserInput{true};};
 std::atomic_bool desiredOpen{};Window*window{};bool(*begin)(const char*,bool*,int){};void(*end)(){};void(*text)(const char*,const char*){};bool(*button)(const char*){};
 struct Vec2{float x,y;};
 void(*sameLine)(float,float){};void(*beginGroup)(){};void(*endGroup)(){};void(*separator)(){};float(*windowWidth)(){};bool(*largeButton)(const char*,Vec2){};void(*pushWrap)(float){};void(*popWrap)(){};bool groupOpen{},wrapOpen{};
 void(*nextSize)(Vec2,int){};void(*nextPos)(Vec2,int,Vec2){};bool initialWidthSet{};
 static BOOL CALLBACK ClientWindow(HWND window,LPARAM data){DWORD pid{};GetWindowThreadProcessId(window,&pid);RECT client{};if(pid==GetCurrentProcessId()&&IsWindowVisible(window)&&GetClientRect(window,&client)){auto& width=*reinterpret_cast<float*>(data);width=std::max(width,float(client.right-client.left));}return TRUE;}
 void InitialWidth(){if(initialWidthSet||!nextSize||!nextPos)return;float clientWidth=0;EnumWindows(ClientWindow,reinterpret_cast<LPARAM>(&clientWidth));float width=ActorManagerInitialWidth(clientWidth);if(width<=0)return;nextSize({width,0},1);nextPos({16,32},1,{0,0});initialWidthSet=true;}
 std::atomic<std::shared_ptr<const ActorList>> list;std::atomic<std::shared_ptr<const ActorRequest>> request;static inline ActorManager*instance{};
 static void __stdcall Draw()noexcept{if(instance)instance->Render();}
 void Render()noexcept{bool began=false;try{if(!desiredOpen.load()){window->IsOpen=false;return;}InitialWidth();bool open=true;bool visible=begin(L10n::T("actorWindowTitle"),&open,0);began=true;if(!open)Hide();if(visible&&open&&desiredOpen.load())if(auto l=list.load()){
  auto send=[&](ActorAction a,unsigned slot){request.store(std::make_shared<ActorRequest>(ActorRequest{a,slot,l->revision}));};
  auto count=std::count(l->assigned.begin(),l->assigned.end(),true);auto summary=std::string(L10n::T("pickerParticipants"))+" "+std::to_string(count)+" / 5";text(summary.c_str(),nullptr);
  if(separator)separator();
  bool horizontal=sameLine&&beginGroup&&endGroup&&windowWidth&&largeButton&&windowWidth()>=850.f;
  for(unsigned i=0;i<5&&desiredOpen.load();++i){
   auto title=std::to_string(i+1)+". "+PickerTitle(l->names[i],horizontal?56:120);
   const char*status=l->statusKeys[i].empty()?"aEmpty":l->statusKeys[i].c_str();
   if(horizontal){beginGroup();groupOpen=true;if(pushWrap&&popWrap){pushWrap(windowWidth()*.36f);wrapOpen=true;}}text(title.c_str(),nullptr);text(L10n::T(status),nullptr);if(wrapOpen){popWrap();wrapOpen=false;}if(horizontal){endGroup();groupOpen=false;sameLine(windowWidth()*.38f,0);}
   auto action=[&](const char*key,ActorAction a,bool hide=false,float size=0){auto label=std::string(L10n::T(key))+"##Actor"+std::to_string(i)+"_"+std::to_string(static_cast<int>(a));if(largeButton?largeButton(label.c_str(),{horizontal?size:0,0}):button(label.c_str())){send(a,i);if(hide)Hide();return true;}return false;};
   if(l->assigned[i]){
    if(action(l->placed[i]?"actorMove":"actorPlace",ActorAction::Place,true,horizontal?windowWidth()*.12f:0))break;
    if(horizontal)sameLine(windowWidth()*.51f,0);
    if(l->camera==i)text(L10n::T("actorCameraActive"),nullptr);else if(action("actorSetCamera",ActorAction::Camera,false,horizontal?windowWidth()*.19f:0))break;
    if(horizontal)sameLine(windowWidth()*.71f,0);if(action("aRemove",ActorAction::Remove,false,horizontal?windowWidth()*.10f:0))break;
    if(horizontal)sameLine(windowWidth()*.82f,0);if(action("actorReplace",ActorAction::Assign,true,horizontal?windowWidth()*.15f:0))break;
   }else{
    if(action("aAssign",ActorAction::Assign,true))break;
    if(!l->hasPlayer){if(horizontal)sameLine(0,-1);if(action("aPlayer",ActorAction::Player))break;}
   }
   if(separator)separator();
  }
  if(desiredOpen.load()&&(largeButton?largeButton(L10n::T("actorBack"),{0,30}):button(L10n::T("actorBack")))){send(ActorAction::Back,0);Hide();}
 }end();began=false;}catch(...){if(wrapOpen)try{popWrap();wrapOpen=false;}catch(...){}if(groupOpen)try{endGroup();groupOpen=false;}catch(...){}if(began)try{end();}catch(...){}}}
public:
 void Publish(std::shared_ptr<const ActorList>l){list.store(std::move(l));}
 std::shared_ptr<const ActorRequest>Take(){return request.exchange(nullptr);}
 bool Open(){if(!window)return false;desiredOpen=true;window->BlockUserInput=true;window->IsOpen=true;return true;}
 void Hide(){desiredOpen=false;if(window){window->BlockUserInput=false;window->IsOpen=false;}}
 void Close(){Hide();request.store(nullptr);}
 bool Register(){if(window)return true;auto m=GetModuleHandleW(L"SKSEMenuFramework.dll");if(!m)return false;auto get=[&](const char*n){return GetProcAddress(m,n);};auto api=reinterpret_cast<unsigned(*)()>(get("GetMenuFrameworkAPIVersion"));if(!api||api()!=1)return false;
  nextSize=reinterpret_cast<decltype(nextSize)>(get("igSetNextWindowSize"));nextPos=reinterpret_cast<decltype(nextPos)>(get("igSetNextWindowPos"));

  sameLine=reinterpret_cast<decltype(sameLine)>(get("igSameLine"));beginGroup=reinterpret_cast<decltype(beginGroup)>(get("igBeginGroup"));endGroup=reinterpret_cast<decltype(endGroup)>(get("igEndGroup"));separator=reinterpret_cast<decltype(separator)>(get("igSeparator"));windowWidth=reinterpret_cast<decltype(windowWidth)>(get("igGetWindowWidth"));largeButton=reinterpret_cast<decltype(largeButton)>(get("igButton"));pushWrap=reinterpret_cast<decltype(pushWrap)>(get("igPushTextWrapPos"));popWrap=reinterpret_cast<decltype(popWrap)>(get("igPopTextWrapPos"));
  begin=reinterpret_cast<decltype(begin)>(get("igBegin"));end=reinterpret_cast<decltype(end)>(get("igEnd"));text=reinterpret_cast<decltype(text)>(get("igTextUnformatted"));button=reinterpret_cast<decltype(button)>(get("igSmallButton"));auto add=reinterpret_cast<Window*(*)(void(__stdcall*)())>(get("AddWindow"));if(!begin||!end||!text||!button||!add)return false;instance=this;window=add(Draw);return window!=nullptr;
 }
};
}
