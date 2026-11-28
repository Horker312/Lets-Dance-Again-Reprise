#include "TrackData.h"
#include "PreparationCamera.h"
#include "PickerSearch.h"
#include "PickerFavoriteIcon.h"
#include "AudioDevice.h"
#include <iostream>
#include <thread>
#include <chrono>
using namespace DanceStudio;
unsigned checks{};
void Check(bool ok,const char* what){++checks;if(!ok)throw std::runtime_error(what);}
template<class F>void Reject(F f,const char* what){bool threw=false;try{f();}catch(...){threw=true;}Check(threw,what);}
int main(int argc,char**argv){try{
 Check(PickerMatches(PickerFold("aespa - Drama"),PickerFold("AESPA drama")),"Case-insensitive multi-word song search");
 Check(PickerMatches(PickerFold("아이브 LOVE DIVE"),PickerFold("아이브 dive")),"UTF-8 title search");
 Check(!PickerMatches(PickerFold("aespa - Drama"),PickerFold("aespa supernova")),"All search tokens required");
 Check(PickerMatches(PickerFold("Song"),L""),"Empty song search shows all");
 Check(PickerTitle("Title##internal").find("##")==std::string::npos,"Song title cannot override widget identifier");
 Check(PickerTitle("가나다",4)=="가…","UTF-8 title truncation");
 Check(PickerTitle("가나다",4,"...")=="가...","Picker ASCII ellipsis preserves UTF-8 boundaries");
 {struct TestTrack{std::string id;};std::vector<TestTrack> cameras{{"other"},{"same"}};
  Check(PickerMatchingCamera(cameras,"same")==2,"Same package camera selected by ID");
  Check(PickerMatchingCamera(cameras,"missing")==0&&PickerMatchingCamera(cameras,"")==0,"No matching camera defaults to free camera");
  Check(PickerVisibleRows()==8,"Fixed picker list height");
  std::vector<int> filtered{3,1};PickerPrependFreeCamera(filtered,false);
  Check(filtered==std::vector<int>({3,1})&&PickerSelectedRow(filtered,0)==-1,"Dance list has no synthetic camera choice");
  PickerPrependFreeCamera(filtered,true);
  Check(filtered==std::vector<int>({PickerFreeCameraRow,3,1}),"Free camera always precedes filtered camera tracks");
  Check(PickerSelectedRow(filtered,0)==0&&PickerRowSelection(filtered[0])==0,"Free camera maps to existing zero selection");
  Check(PickerSelectedRow(filtered,4)==1&&PickerRowSelection(filtered[2])==2&&PickerSelectedRow(filtered,3)==-1,"Filtered camera selection mapping");
  filtered.clear();PickerPrependFreeCamera(filtered,true);
  Check(filtered.size()==1&&filtered.front()==PickerFreeCameraRow,"Free camera remains when no camera tracks match");}
 Check(PickerDuration(179.6)=="3m 00s","Song duration rollover");
 {const PickerIconPoint center{40.f,30.f};const float radius=10.f;const auto star=PickerStarPoints(center,radius);
  Check(star.size()==10&&star[0].x==40.f&&star[0].y==20.f,"Star has ten vertices and upper tip");
  bool shape=true;for(std::size_t i=0;i<star.size();++i){const float x=star[i].x-center.x,y=star[i].y-center.y;const float expected=i%2?4.5f:10.f;shape=shape&&std::abs(std::sqrt(x*x+y*y)-expected)<.002f&&std::abs(x)<=radius&&std::abs(y)<=radius;}
  Check(shape,"Star alternating radii and button bounds");
  float area=0;for(std::size_t i=0;i<star.size();++i){const auto a=star[i],b=star[(i+1)%star.size()];area+=a.x*b.y-b.x*a.y;}
  Check(area>0.f,"Star winding is clockwise in screen coordinates");
  Check(PickerIconColor(true)==0xFF56BDE8u&&PickerIconColor(false)==0xFFD4D4D4u,"Gold favorite and gray outline ABGR colors");}

 {auto near=[](Vec a,Vec b){return Dot(a-b,a-b)<1e-12;};
  Check(MayMovePreparationCamera(SessionState::Preparing,true,true,false)&&MayMovePreparationCamera(SessionState::Armed,true,true,false),"Preparation camera admission");
  Check(!MayMovePreparationCamera(SessionState::Playing,true,true,false)&&!MayMovePreparationCamera(SessionState::Armed,false,true,false)&&!MayMovePreparationCamera(SessionState::Armed,true,false,false)&&!MayMovePreparationCamera(SessionState::Armed,true,true,true),"Preparation camera stops outside ownership/readiness");
  Check(near(PreparationCameraStep(Quat{}, {1,0,0},.05),{5,0,0}),"Camera right");
  Check(near(PreparationCameraStep(Quat{}, {0,1,0},.05),{0,5,0}),"Camera forward");
  Check(near(PreparationCameraStep(Quat{}, {0,0,-1},.05),{0,0,-5}),"Camera descend");
  Check(near(PreparationCameraStep(Quat{}, {0,0,1},.05),{0,0,5}),"Camera rise");
  Check(near(PreparationCameraStep(Yaw(1.5707963267948966), {0,1,0},.05),{-5,0,0}),"Camera screen-relative yaw");
  auto diagonal=PreparationCameraStep(Quat{}, {1,1,1},.05);Check(std::abs(Dot(diagonal,diagonal)-25)<1e-9,"Equal diagonal speed");
  Check(near(PreparationCameraStep(Quat{}, {0,0,0},.05),{}),"No held input");
  Check(near(PreparationCameraStep(Quat{}, {1,0,0},.05)+PreparationCameraStep(Quat{}, {1,0,0},.05),PreparationCameraStep(Quat{}, {1,0,0},.1)),"Frame-time independent camera motion");
  Check(near(PreparationCameraStep(Quat{}, {1,0,0},10),{10,0,0}),"No long-frame jump");
  FreeCameraSpeedLease speed;Check(speed.Acquire(20)&&speed.applied==10&&!speed.Acquire(10),"Native speed halved once");
  Check(speed.Release(10)==20&&!speed.active,"Native speed restored");Check(speed.Acquire(30)&&!speed.Release(8),"External speed change preserved");
  Check(speed.Acquire(40)&&!speed.Release(std::nullopt)&&speed.active&&speed.restoring,"Missing setting retains restoration lease");Check(speed.Release(20)==40&&!speed.active&&!speed.restoring,"Delayed restore succeeds when setting returns");
 }

 for(int i=0;i<500;++i){double t=i*.013;Quat q=Yaw(t);Vec p{2,5,7};Check(Dot(q.Inv().Apply(q.Apply(p))-p,q.Inv().Apply(q.Apply(p))-p)<1e-20,"Quaternion inverse");auto r=Look(q.Apply({0,1,0}),q.Apply({0,0,1}));Check(Dot(r.Apply({0,1,0})-q.Apply({0,1,0}),r.Apply({0,1,0})-q.Apply({0,1,0}))<1e-20,"Camera +Y basis");auto mid=Slerp(Yaw(t),Yaw(t+.2),.5);Check(std::abs(Dot(mid.Apply({0,1,0}),Yaw(t+.1).Apply({0,1,0}))-1)<1e-10,"Slerp time interpolation");}
 Json c={{"schemaVersion",1},{"duration",2},{"fov",45},{"yawDegrees",0},{"forward","+Y"},{"samples",Json::array({{{"time",0},{"position",{0,1,2}},{"rotation",{0,0,0,1}}},{{"time",2},{"position",{2,3,4}},{"rotation",{0,0,0,-1}}}})}};
 auto track=CameraTrack::Read(c,2);Check(track.At(-1).pos.x==0&&track.At(100).pos.x==2,"Camera clamps endpoints");Check(track.At(1).pos.y==2,"Linear camera position");Check(std::abs(track.At(1).rot.w)==1,"Antipodal quaternion shortest path");
 for(std::string axis:{"+Y","-Y","+X","-X","+Z","-Z"}){auto v=c;v["forward"]=axis;auto t=CameraTrack::Read(v,2);auto direction=t.Direction(t.At(1).rot).Apply({0,1,0});Check(std::abs(Dot(direction,t.forward)-1)<1e-9,"Six source camera axes");}
 {auto j=c;j["samples"][1]["time"]=0;Reject([&]{CameraTrack::Read(j,2);},"Duplicate sample timestamp rejected");}
 {auto j=c;j["samples"][0]["rotation"]={0,0,0,0};Reject([&]{CameraTrack::Read(j,2);},"Zero quaternion rejected");}
 {auto j=c;j["samples"][0]["position"]={1,2};Reject([&]{CameraTrack::Read(j,2);},"Malformed position rejected");}
 {auto j=c;j["samples"][1]["time"]=1.9;Reject([&]{CameraTrack::Read(j,2);},"Camera coverage rejected");}
 {auto j=c;j["fov"]=180;Reject([&]{CameraTrack::Read(j,2);},"Bad FOV rejected");}
 {auto j=c;j["forward"]="bad";Reject([&]{CameraTrack::Read(j,2);},"Bad optical axis rejected");}
 auto base=std::filesystem::current_path();Reject([&]{RelativeFile(base,"../escape.wav");},"Parent traversal rejected");Reject([&]{RelativeFile(base,"C:/escape.wav");},"Absolute path rejected");Reject([&]{RelativeFile(base,"\\escape.wav");},"Root relative path rejected");Check(RelativeFile(base,"safe/file.wav").lexically_relative(base)==std::filesystem::path("safe/file.wav"),"Relative file accepted");
 std::vector<char> b(44+48000,0);auto put16=[&](size_t n,std::uint16_t v){b[n]=char(v);b[n+1]=char(v>>8);};auto put32=[&](size_t n,std::uint32_t v){put16(n,v&65535);put16(n+2,v>>16);};std::memcpy(b.data(),"RIFF",4);put32(4,static_cast<std::uint32_t>(b.size()-8));std::memcpy(b.data()+8,"WAVEfmt ",8);put32(16,16);put16(20,1);put16(22,1);put32(24,48000);put32(28,96000);put16(32,2);put16(34,16);std::memcpy(b.data()+36,"data",4);put32(40,48000);
 auto wave=ReadWave(b,.5);Check(wave.Frames()==24000&&wave.rate==48000,"PCM sample count");Reject([&]{ReadWave(b,.6);},"WAV duration mismatch rejected");{auto bad=b;bad[34]=24;Reject([&]{ReadWave(bad,.5);},"Non-PCM16 rejected");}{auto bad=b;bad.pop_back();Reject([&]{ReadWave(bad,.5);},"Truncated RIFF rejected");}{auto bad=b;bad[32]=4;Reject([&]{ReadWave(bad,.5);},"Block align mismatch rejected");}
 AudioDevice device;ApplyVolume(wave,0);device.Open(std::move(wave));std::this_thread::sleep_for(std::chrono::milliseconds(100));Check(device.Frames()<100,"Prepared audio stays paused");device.Pause(false);std::this_thread::sleep_for(std::chrono::milliseconds(130));auto first=device.Frames();Check(first>1000&&first<20000,"Native hardware sample clock advances");device.Pause(true);std::this_thread::sleep_for(std::chrono::milliseconds(40));auto held=device.Frames();std::this_thread::sleep_for(std::chrono::milliseconds(100));Check(device.Frames()<=held+480,"Menu pause holds the hardware clock");device.Pause(false);std::this_thread::sleep_for(std::chrono::milliseconds(90));Check(device.Frames()>held,"Audio resumes from held sample");device.Close();device.Close();Reject([&]{device.Frames();},"Closed device rejects clock requests");
 if(argc>1){auto song=ReadSong(std::filesystem::path(argv[1]));auto camera=CameraTrack::Read(ReadJson(RelativeFile(song.root,song.manifest.at("cameraSamples"))),song.duration);auto audio=ReadWave(ReadBytes(RelativeFile(song.root,song.manifest.at("music")),384ull*1024*1024),song.duration);Check(audio.Frames()>0,"Packaged Booo audio parsed by production code");for(int i=0;i<=1000;++i){auto sample=camera.At(song.duration*i/1000.);auto rot=camera.Direction(sample.rot);Check(std::isfinite(sample.pos.x+sample.pos.y+sample.pos.z+rot.w),"Packaged Booo camera sampling finite");}}
 std::cout<<"PASS "<<checks<<" production track/math/WAV validations and muted native audio-device clock/pause checks\n";return 0;
 }catch(const std::exception&e){std::cerr<<"FAIL: "<<e.what()<<"\n";return 1;}}
