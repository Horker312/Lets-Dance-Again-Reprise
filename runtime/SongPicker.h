#pragma once
#include "Localization.h"
#include "ProductInfo.h"
#include "TrackData.h"
#include "CameraFramingSettings.h"
#include "SongPreferences.h"
#include "PickerSearch.h"
#include "PickerFavoriteIcon.h"
#include <array>
#include <Windows.h>
#include <atomic>
#include <memory>
#include <string>
#include <vector>
#include <algorithm>
#include <cstdint>
#include <cstdarg>

namespace DanceStudio {
struct PickerSong {std::string id,title;unsigned token{};double duration{};bool dance{},camera{};std::wstring searchable;};
struct PickerList {std::uint64_t generation{};std::vector<PickerSong> dances,cameras;bool loading{};std::string error,summary;};
inline void FillPickerTracks(PickerList&out,const std::vector<Song>&songs){out.dances.clear();out.cameras.clear();for(auto&s:songs){if(s.HasDance())out.dances.push_back({s.id,s.title,s.token,s.duration,s.HasDance(),s.HasCamera(),PickerFold(s.title)});if(s.HasCamera())out.cameras.push_back({s.id,s.title,s.token,s.duration,s.HasDance(),s.HasCamera(),PickerFold(s.title)});}auto order=[](const PickerSong&a,const PickerSong&b){if(a.searchable!=b.searchable)return a.searchable<b.searchable;if(a.title!=b.title)return a.title<b.title;return a.id<b.id;};std::sort(out.dances.begin(),out.dances.end(),order);std::sort(out.cameras.begin(),out.cameras.end(),order);}
struct PickerChoice {std::uint64_t generation{},cycle{};std::string id;unsigned token{};std::string cameraId;};
class SongPicker {
 struct Window {std::atomic_bool IsOpen{false},BlockUserInput{true};};
 using Callback=void(__stdcall*)();using Begin=bool(*)(const char*,bool*,int);using End=void(*)();
 using Text=void(*)(const char*,const char*);using Button=bool(*)(const char*);using Combo=bool(*)(const char*,int*,const char*const[],int,int);
 using Checkbox=bool(*)(const char*,bool*);
 void(*width)(float){};Window* window{};Begin begin{};End end{};Text text{};Button button{};Combo combo{};Checkbox checkbox{};
 using Vec2=PickerIconPoint;
 struct DrawList; // Opaque; only the framework may access its layout.
 DrawList*(*windowDrawList)(){};void(*itemRectMin)(Vec2*){};void(*itemRectMax)(Vec2*){};float(*buttonHeight)(){};
 void(*drawLine)(DrawList*,Vec2,Vec2,std::uint32_t,float){};
 void(*drawTriangle)(DrawList*,Vec2,Vec2,Vec2,std::uint32_t){};
 void(*drawConcave)(DrawList*,const Vec2*,int,std::uint32_t){};
 bool(*itemVisible)(){};bool(*itemHovered)(int){};void(*setTooltipV)(const char*,va_list){};
 using InputCallback=int(*)(void*);
 bool(*input)(const char*,char*,size_t,int,InputCallback,void*){};Combo listbox{};
 void(*sameLine)(float,float){};void(*separator)(){};float(*windowWidth)(){};void(*nextSize)(Vec2,int){};bool(*largeButton)(const char*,Vec2){};
 bool(*beginList)(const char*,Vec2){};void(*endList)(){};bool(*selectable)(const char*,bool,int,Vec2){};float(*lineHeight)(){};float(*frameHeight)(){};void(*pushWrap)(float){};void(*popWrap)(){};
 bool listOpen{},wrapOpen{};SongPreferences preferences;std::array<char,512> search{};int view{},filter{};std::atomic<unsigned> participantCount{};std::atomic<std::shared_ptr<const std::string>> participantNames;
 CameraFramingStore* framing{};std::string framingError;
 std::atomic_bool ready{},actors{};std::atomic<std::uint64_t> cycle{};std::atomic<std::shared_ptr<const PickerList>> list;
 std::atomic<std::shared_ptr<const PickerChoice>> choice;
 std::shared_ptr<const PickerList> displayed;int selected{},selectedCamera{};std::string rememberedDance,rememberedCamera;unsigned localeRevision=~0u;
 std::shared_ptr<const PickerList> cachedList;std::shared_ptr<const SongPreferenceData> cachedPrefs;std::vector<int> indices;std::vector<std::string> rowLabels,starLabels;std::vector<const char*> rows;std::string cachedSearch;int cachedView=-1,cachedFilter=-1;unsigned cachedLocale=~0u;
 static inline SongPicker* instance{};
 template<class T>static T Fn(HMODULE m,const char*n){return reinterpret_cast<T>(GetProcAddress(m,n));}
 static void __stdcall Draw()noexcept{if(instance)instance->Render();}
 void SetDance(int value){if(value<0||!displayed||value>static_cast<int>(displayed->dances.size()))return;selected=value;rememberedDance=value>0&&displayed?displayed->dances[value-1].id:"";}
 void SetCamera(int value){if(value<0||!displayed||value>static_cast<int>(displayed->cameras.size()))return;selectedCamera=value;rememberedCamera=value>0&&displayed?displayed->cameras[value-1].id:"";}
 // An explicitly selected dance defaults to its own camera (or free camera).
 // The camera tab can still override the camera independently.
 void ChooseDance(int value){SetDance(value);if(value>0&&displayed&&value<=static_cast<int>(displayed->dances.size()))SetCamera(PickerMatchingCamera(displayed->cameras,displayed->dances[value-1].id));}
 void ChooseRow(int index){if(view==0){if(index>=0)ChooseDance(PickerRowSelection(index));}else SetCamera(PickerRowSelection(index));}
 bool RowFavorites()const{return beginList&&endList&&selectable&&sameLine;}
 bool StarDrawing()const{return largeButton&&buttonHeight&&windowDrawList&&itemRectMin&&itemRectMax&&drawLine&&(drawConcave||drawTriangle);}
 void FavoriteTooltip(const char*format,...){va_list args;va_start(args,format);setTooltipV(format,args);va_end(args);}
 bool FavoriteButton(const char*id,bool favorite){
  const auto*action=L10n::T(favorite?"pickerStarRemove":"pickerStarAdd");
  auto*draw=StarDrawing()?windowDrawList():nullptr;
  bool clicked=false;
  if(draw){
   const float side=std::max(1.f,buttonHeight());
   // An ordinary square ImGui button supplies hit testing, focus and navigation.
   // Its hidden label is stable across favorite state changes.
   clicked=largeButton(id,{side,side});
   if(!itemVisible||itemVisible()){
    Vec2 lo{},hi{};itemRectMin(&lo);itemRectMax(&hi);
    const float radius=std::min(hi.x-lo.x,hi.y-lo.y)*.37f;
    if(radius>0.f){
     const Vec2 center{(lo.x+hi.x)*.5f,(lo.y+hi.y)*.5f};
     const auto points=PickerStarPoints(center,radius);const auto color=PickerIconColor(favorite);
     const float stroke=std::max(1.f,radius*.14f);
     if(favorite){
      if(drawConcave)drawConcave(draw,points.data(),static_cast<int>(points.size()),color);
      else{
       // Older cimgui exports: fill the concave shape as a fan. Cover internal AA seams.
       for(std::size_t i=0;i<points.size();++i)drawTriangle(draw,center,points[i],points[(i+1)%points.size()],color);
       for(const auto&p:points)drawLine(draw,center,p,color,stroke);
      }
     }
     for(std::size_t i=0;i<points.size();++i)drawLine(draw,points[i],points[(i+1)%points.size()],color,stroke);
    }
   }
  }else{
   // No safe drawing API: retain a labeled action, never an empty or broken glyph button.
   auto label=std::string(action)+id;clicked=button(label.c_str());
  }
  if(itemHovered&&setTooltipV&&itemHovered(0))FavoriteTooltip("%s",action);
  return clicked;
 }
 void Library(float w){
  auto prefs=preferences.Current();
  const char*filters[]={L10n::T("pickerAll"),L10n::T("pickerFavorites"),L10n::T("pickerRecent")};
  const char*targets[]={L10n::T("pickerDanceList"),L10n::T("pickerCameraList")};
  auto tabs=[&](const char*const*names,int count,int&value,const char*key){if(sameLine){for(int i=0;i<count;++i){if(i)sameLine(0,-1);auto label=(i==value?std::string("[ ")+names[i]+" ]":std::string(names[i]))+"##"+key+std::to_string(i);if(button(label.c_str()))value=i;}}else{if(width)width(w);combo(L10n::T(key),&value,names,count,count);}};
  tabs(filters,3,filter,"pickerFilter");
  if(input){if(width)width(w);input(L10n::T("pickerSearch"),search.data(),search.size(),0,nullptr,nullptr);if(search[0]&&button(L10n::T("pickerClearSearch")))search.fill(0);}else text(L10n::T("pickerSearchUnavailable"),nullptr);
  tabs(targets,2,view,"pickerTarget");
  const auto&tracks=view==0?displayed->dances:displayed->cameras;
  if(cachedList!=displayed||cachedPrefs!=prefs||cachedView!=view||cachedFilter!=filter||cachedSearch!=search.data()||cachedLocale!=localeRevision){
   cachedList=displayed;cachedPrefs=prefs;cachedView=view;cachedFilter=filter;cachedSearch=search.data();cachedLocale=localeRevision;
   auto query=PickerFold(cachedSearch);indices.clear();rows.clear();rowLabels.clear();starLabels.clear();
   for(int i=0;i<static_cast<int>(tracks.size());++i){const auto&t=tracks[i];if(filter==1&&!prefs->Favorite(t.id))continue;if(filter==2&&std::find(prefs->recent.begin(),prefs->recent.end(),t.id)==prefs->recent.end())continue;if(PickerMatches(t.searchable,query))indices.push_back(i);}
   if(filter==2)std::stable_sort(indices.begin(),indices.end(),[&](int a,int b){return std::find(prefs->recent.begin(),prefs->recent.end(),tracks[a].id)<std::find(prefs->recent.begin(),prefs->recent.end(),tracks[b].id);});
   // Free camera is a control choice, not a song; always show it before filtered tracks.
   PickerPrependFreeCamera(indices,view!=0);
   for(int index:indices){if(index==PickerFreeCameraRow){if(RowFavorites())starLabels.emplace_back();rowLabels.push_back(std::string(L10n::T("r0025"))+(RowFavorites()?"##PickerFreeCameraRow":""));continue;}const auto&t=tracks[index];const bool favorite=prefs->Favorite(t.id);if(RowFavorites())starLabels.push_back("###PickerFavoriteRow"+std::to_string(view)+"_"+std::to_string(index));rowLabels.push_back((!RowFavorites()&&favorite?std::string("[")+L10n::T("pickerFavorites")+"] ":std::string{})+PickerTitle(t.title,90,"...")+"  ·  "+PickerDuration(t.duration)+"  "+L10n::T(t.dance&&t.camera?"pickerBoth":t.dance?"pickerDanceShort":"pickerCameraShort")+"##PickerRow"+std::to_string(index));}
   for(auto&row:rowLabels)rows.push_back(row.c_str());
  }
  auto current=view==0?selected:selectedCamera;int chosen=PickerSelectedRow(indices,current);
  auto count=std::string(L10n::T("pickerResults"))+" "+std::to_string(rows.size()-(view!=0?1u:0u));text(count.c_str(),nullptr);
  // Dance can still be cleared independently; free camera is now a permanent list row.
  if(view==0&&current>0){if(sameLine)sameLine(0,-1);if(button(L10n::T("pickerNoDance"))){SetDance(0);current=0;chosen=-1;}}
  if(RowFavorites()){
   // Keep row indices and preference snapshot stable until the list has ended.
   std::string toggleId;
   const float rowHeight=frameHeight?frameHeight():(lineHeight?lineHeight()+8.f:28.f);
   const float h=std::max(1.f,rowHeight)*PickerVisibleRows()+12.f;
   if(beginList("##PickerTracks",{-1.f,h})){
    listOpen=true;
    if(rows.empty())text(L10n::T("pickerNoResults"),nullptr);
    for(size_t i=0;i<indices.size();++i){
     const int index=indices[i];
     if(index==PickerFreeCameraRow){if(selectable(rows[i],current==0,0,{0,buttonHeight?buttonHeight():0.f}))ChooseRow(index);continue;}
     const auto&track=tracks[index];
     if(FavoriteButton(starLabels[i].c_str(),prefs->Favorite(track.id)))toggleId=track.id;
     sameLine(0,-1);
     if(selectable(rows[i],current==index+1,0,{0,0}))ChooseRow(index);
    }
    endList();listOpen=false;
   }
   if(!toggleId.empty())preferences.Toggle(toggleId);
  }else if(rows.empty())text(L10n::T("pickerNoResults"),nullptr);
  else{
   // Older framework builds retain the existing filtered list/combobox and favorite action.
   if(width)width(w);auto selectList=listbox?listbox:combo;if(selectList("##PickerTracks",&chosen,rows.data(),static_cast<int>(rows.size()),PickerVisibleRows())&&chosen>=0&&chosen<static_cast<int>(indices.size()))ChooseRow(indices[chosen]);
   current=view==0?selected:selectedCamera;
   if(current>0&&current<=static_cast<int>(tracks.size())&&std::find(indices.begin(),indices.end(),current-1)!=indices.end()){auto id=tracks[current-1].id;if(button(L10n::T(prefs->Favorite(id)?"pickerUnfavorite":"pickerFavorite")))preferences.Toggle(id);}
  }
  if(auto error=preferences.Error();!error.empty())text((std::string(L10n::T("pickerPreferenceError"))+" "+error).c_str(),nullptr);
 }
 void PerformerOptions(){
  // Keep a compact selection line only for independent choices or a hidden selection.
  const int active=view==0?selected:selectedCamera;
  const bool hidden=active>0&&std::find(indices.begin(),indices.end(),active-1)==indices.end();
  if((selected>0||selectedCamera>0)&&(hidden||selected==0||selectedCamera==0||displayed->dances[selected-1].id!=displayed->cameras[selectedCamera-1].id)){
   auto info=std::string(L10n::T("pickerDanceShort"))+" - "+(selected>0?PickerTitle(displayed->dances[selected-1].title,48,"..."):L10n::T("r0024"))+" / "+L10n::T("pickerCameraShort")+" - "+(selectedCamera>0?PickerTitle(displayed->cameras[selectedCamera-1].title,48,"..."):L10n::T("r0025"));text(info.c_str(),nullptr);
  }
  auto count=std::string(L10n::T("pickerParticipants"))+" "+std::to_string(participantCount.load())+" / 5";text(count.c_str(),nullptr);if(sameLine)sameLine(0,-1);if(button(L10n::T("aManage"))){actors=true;window->IsOpen=false;}
  if(auto names=participantNames.load();names&&!names->empty())text(names->c_str(),nullptr);
  if(framing){auto tuning=framing->Current();bool enabled=tuning.scaleEnabled;if(checkbox(L10n::T("r0161"),&enabled)){tuning.scaleEnabled=enabled;framing->Save(tuning,framingError);}if(!framingError.empty())text(framingError.c_str(),nullptr);}
 }
 bool callbackLogged{},errorLogged{};
 void Render()noexcept{
  bool began=false;try{if(!callbackLogged){callbackLogged=true;SKSE::log::info("SongPicker render callback entered");}
   // Fixed-width, content-height window: the fixed list expands the outer window vertically.
   // AlwaysAutoResize (64) lets wrapped guidance and performer details grow the window too.
   auto session=cycle.load();bool open=window->IsOpen.load();if(nextSize){auto monitor=MonitorFromWindow(GetForegroundWindow(),MONITOR_DEFAULTTOPRIMARY);MONITORINFO info{sizeof(MONITORINFO)};float w=620.f;if(GetMonitorInfoW(monitor,&info))w=std::min(w,float(info.rcWork.right-info.rcWork.left)*.92f);nextSize({w,0.f},1);}bool visible=begin(L10n::T("r0023"),&open,64);began=true;
   if(!open){window->IsOpen=false;choice.store(nullptr);}
   if(visible&&open){auto snapshot=list.load();if(snapshot!=displayed||localeRevision!=L10n::revision.load()){localeRevision=L10n::revision.load();
     displayed=snapshot;selected=selectedCamera=0;
     if(displayed){for(size_t i=0;i<displayed->dances.size();++i)if(displayed->dances[i].id==rememberedDance)selected=static_cast<int>(i+1);for(size_t i=0;i<displayed->cameras.size();++i)if(displayed->cameras[i].id==rememberedCamera)selectedCamera=static_cast<int>(i+1);}
    }
    if(!displayed||displayed->loading)text(L10n::T("r0028"),nullptr);else if(!displayed->error.empty())text(displayed->error.c_str(),nullptr);else{
     // Keep the agreed vertical layout at every window width. ActorManager is independent.
     float w=windowWidth?std::max(120.f,windowWidth()-120.f):500.f;
     Library(w);
     if(separator)separator();
     if(pushWrap&&popWrap){pushWrap(0.f);wrapOpen=true;}
     PerformerOptions();
     if(!displayed->summary.empty())text(displayed->summary.c_str(),nullptr);
     text(L10n::T("r0027"),nullptr);text(L10n::T("pickerPreparationMove"),nullptr);text(L10n::T("r0163"),nullptr);
     if(wrapOpen){popWrap();wrapOpen=false;}
     if((largeButton?largeButton(L10n::T("r0034"),{-1.f,32.f}):button(L10n::T("r0034")))&&window->IsOpen.load()&&cycle.load()==session&&(selected>0||selectedCamera>0)&&selected>=0&&selectedCamera>=0&&selected<=static_cast<int>(displayed->dances.size())&&selectedCamera<=static_cast<int>(displayed->cameras.size())){PickerChoice result;result.generation=displayed->generation;result.cycle=session;if(selected>0){result.id=displayed->dances[selected-1].id;result.token=displayed->dances[selected-1].token;}if(selectedCamera>0)result.cameraId=displayed->cameras[selectedCamera-1].id;choice.store(std::make_shared<PickerChoice>(std::move(result)));window->IsOpen=false;}
    }
   }
   end();began=false;
  }catch(...){cachedList.reset();if(listOpen)try{endList();listOpen=false;}catch(...){}if(wrapOpen)try{popWrap();wrapOpen=false;}catch(...){}if(began)try{end();}catch(...){}if(!errorLogged){errorLogged=true;try{SKSE::log::error("SongPicker render exception (further errors suppressed)");}catch(...){}}}
 }
public:
 explicit SongPicker(CameraFramingStore* store=nullptr):framing(store){}
 void Publish(std::shared_ptr<const PickerList> value){auto current=list.load();while(!current||value->generation>=current->generation){if(list.compare_exchange_weak(current,value))return;}}
 std::shared_ptr<const PickerChoice> Take(){auto value=choice.exchange(nullptr);return value&&value->cycle==cycle.load()?value:nullptr;}
 void PublishParticipants(unsigned count,std::string names){participantCount=count;participantNames.store(std::make_shared<const std::string>(std::move(names)));}
 void RecordPlayback(const std::string&id)noexcept{preferences.Played(id);}
 bool TakeActors(){return actors.exchange(false);}
 bool Open(){if(!ready.load(std::memory_order_acquire))return false;cycle.fetch_add(1);choice.store(nullptr);window->BlockUserInput=true;window->IsOpen=true;return true;}
 void Cancel(){cycle.fetch_add(1);choice.store(nullptr);if(ready.load(std::memory_order_acquire))window->IsOpen=false;}
 bool Register(std::string&error){
  if(ready.load())return true;auto m=GetModuleHandleW(L"SKSEMenuFramework.dll");if(!m){error=L10n::T("r0145");return false;}
  auto api=Fn<unsigned(*)()>(m,"GetMenuFrameworkAPIVersion");
  if(!api||api()!=1){error=L10n::T("r0146");return false;}
  width=Fn<void(*)(float)>(m,"igSetNextItemWidth");auto add=Fn<Window*(*)(Callback)>(m,"AddWindow");begin=Fn<Begin>(m,"igBegin");end=Fn<End>(m,"igEnd");text=Fn<Text>(m,"igTextUnformatted");button=Fn<Button>(m,"igSmallButton");combo=Fn<Combo>(m,"igCombo_Str_arr");
  checkbox=Fn<Checkbox>(m,"igCheckbox");
  input=Fn<decltype(input)>(m,"igInputText");listbox=Fn<Combo>(m,"igListBox_Str_arr");sameLine=Fn<decltype(sameLine)>(m,"igSameLine");separator=Fn<decltype(separator)>(m,"igSeparator");windowWidth=Fn<decltype(windowWidth)>(m,"igGetWindowWidth");nextSize=Fn<decltype(nextSize)>(m,"igSetNextWindowSize");largeButton=Fn<decltype(largeButton)>(m,"igButton");
  beginList=Fn<decltype(beginList)>(m,"igBeginListBox");endList=Fn<decltype(endList)>(m,"igEndListBox");selectable=Fn<decltype(selectable)>(m,"igSelectable_Bool");lineHeight=Fn<decltype(lineHeight)>(m,"igGetTextLineHeightWithSpacing");frameHeight=Fn<decltype(frameHeight)>(m,"igGetFrameHeightWithSpacing");pushWrap=Fn<decltype(pushWrap)>(m,"igPushTextWrapPos");popWrap=Fn<decltype(popWrap)>(m,"igPopTextWrapPos");
  windowDrawList=Fn<decltype(windowDrawList)>(m,"igGetWindowDrawList");itemRectMin=Fn<decltype(itemRectMin)>(m,"igGetItemRectMin");itemRectMax=Fn<decltype(itemRectMax)>(m,"igGetItemRectMax");buttonHeight=Fn<decltype(buttonHeight)>(m,"igGetFrameHeight");
  drawLine=Fn<decltype(drawLine)>(m,"ImDrawList_AddLine");drawTriangle=Fn<decltype(drawTriangle)>(m,"ImDrawList_AddTriangleFilled");drawConcave=Fn<decltype(drawConcave)>(m,"ImDrawList_AddConcavePolyFilled");
  itemVisible=Fn<decltype(itemVisible)>(m,"igIsItemVisible");itemHovered=Fn<decltype(itemHovered)>(m,"igIsItemHovered");setTooltipV=Fn<decltype(setTooltipV)>(m,"igSetTooltipV");
  if(!add||!begin||!end||!text||!button||!combo||!checkbox){error=L10n::T("r0147");return false;}
  if(!StarDrawing())SKSE::log::info("SongPicker: favorite icon drawing exports unavailable; using labeled favorite actions");
  instance=this;window=add(Draw);if(!window){error=L10n::T("r0148");return false;}ready.store(true,std::memory_order_release);return true;
 }
};
}
