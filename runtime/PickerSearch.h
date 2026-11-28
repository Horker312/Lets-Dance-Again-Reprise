#pragma once
#include <Windows.h>
#include <string>
#include <string_view>
#include <sstream>
#include <algorithm>
#include <vector>
namespace DanceStudio {
inline std::wstring PickerFold(std::string_view text){if(text.empty())return{};int n=MultiByteToWideChar(CP_UTF8,MB_ERR_INVALID_CHARS,text.data(),static_cast<int>(text.size()),nullptr,0);if(n<=0)return{};std::wstring result(n,L'\0');MultiByteToWideChar(CP_UTF8,MB_ERR_INVALID_CHARS,text.data(),static_cast<int>(text.size()),result.data(),n);CharLowerBuffW(result.data(),static_cast<DWORD>(result.size()));return result;}
inline bool PickerMatches(const std::wstring&title,const std::wstring&query){std::wistringstream tokens(query);for(std::wstring token;tokens>>token;)if(title.find(token)==std::wstring::npos)return false;return true;}
inline std::string PickerTitle(std::string text,size_t max=120,std::string_view ellipsis="…"){if(text.size()>max){while(max>0&&(static_cast<unsigned char>(text[max])&0xc0)==0x80)--max;text.resize(max);text+=ellipsis;}for(size_t i=0;(i=text.find("##",i))!=std::string::npos;i+=3)text.replace(i,2,"# #");for(char&c:text)if(c=='\n'||c=='\r'||c=='\t'||c=='\0')c=' ';return text;}
// 1-based index; zero means free camera. Match identity, not display title.
template<class Tracks>inline int PickerMatchingCamera(const Tracks&tracks,const std::string&id){if(id.empty())return 0;auto it=std::find_if(tracks.begin(),tracks.end(),[&](const auto&t){return t.id==id;});return it==tracks.end()?0:static_cast<int>(it-tracks.begin())+1;}
// Fixed capacity: a short/empty catalog uses the same vertical space as a long one.
inline constexpr int PickerVisibleRows(){return 8;}
inline constexpr int PickerFreeCameraRow=-1;
inline int PickerRowSelection(int index){return index+1;}
inline int PickerSelectedRow(const std::vector<int>&indices,int selection){auto it=std::find(indices.begin(),indices.end(),selection-1);return it==indices.end()?-1:static_cast<int>(it-indices.begin());}
inline void PickerPrependFreeCamera(std::vector<int>&indices,bool cameraView){if(cameraView)indices.insert(indices.begin(),PickerFreeCameraRow);}
inline std::string PickerDuration(double seconds){auto n=static_cast<unsigned>(seconds+0.5);auto m=n/60,s=n%60;return std::to_string(m)+"m "+(s<10?"0":"")+std::to_string(s)+"s";}
}
