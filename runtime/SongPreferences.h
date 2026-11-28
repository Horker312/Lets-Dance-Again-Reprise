#pragma once
#include "TrackData.h"
#include <mutex>
#include <memory>
namespace DanceStudio {
struct SongPreferenceData {
 std::vector<std::string> favorites,recent;
 bool Favorite(const std::string&id)const{return std::find(favorites.begin(),favorites.end(),id)!=favorites.end();}
};
// User preferences are independent of exported song packages and save games.
class SongPreferences {
 std::filesystem::path path=L"Data/SKSE/Plugins/DanceStudio/SongPreferences.json";
 std::mutex lock;std::shared_ptr<const SongPreferenceData> active;std::string error;
 void LoadLocked(){if(active)return;auto data=std::make_shared<SongPreferenceData>();try{if(std::filesystem::exists(path)){auto j=ReadJson(path,1024*1024);if(j.at("schemaVersion")!=1)throw std::runtime_error("Song preference schema");auto read=[&](const char*key,auto&out){for(const auto&v:j.at(key)){auto id=v.get<std::string>();if(!id.empty()&&id.size()<=128&&std::find(out.begin(),out.end(),id)==out.end())out.push_back(std::move(id));}};read("favorites",data->favorites);read("recent",data->recent);}}catch(const std::exception&e){error=e.what();}active=std::move(data);}
 void SaveLocked(const SongPreferenceData&data){std::filesystem::path temp;HANDLE file=INVALID_HANDLE_VALUE;bool owned=false;try{std::filesystem::create_directories(path.parent_path());auto bytes=Json{{"schemaVersion",1},{"favorites",data.favorites},{"recent",data.recent}}.dump();if(bytes.size()>1024*1024)throw std::runtime_error("Song preferences file too large");static std::atomic<unsigned> serial{};for(unsigned attempt=0;attempt<32;++attempt){temp=path;temp+=L".tmp."+std::to_wstring(GetCurrentProcessId())+L"."+std::to_wstring(serial.fetch_add(1));file=CreateFileW(temp.c_str(),GENERIC_WRITE,0,nullptr,CREATE_NEW,FILE_ATTRIBUTE_NORMAL,nullptr);if(file!=INVALID_HANDLE_VALUE){owned=true;break;}if(GetLastError()!=ERROR_FILE_EXISTS)break;}if(!owned)throw std::runtime_error(L10n::T("r0047"));DWORD wrote{};if(!WriteFile(file,bytes.data(),static_cast<DWORD>(bytes.size()),&wrote,nullptr)||wrote!=bytes.size()||!FlushFileBuffers(file))throw std::runtime_error(L10n::T("r0049"));CloseHandle(file);file=INVALID_HANDLE_VALUE;if(!MoveFileExW(temp.c_str(),path.c_str(),MOVEFILE_REPLACE_EXISTING|MOVEFILE_WRITE_THROUGH))throw std::runtime_error(L10n::T("r0050"));owned=false;error.clear();}catch(const std::exception&e){if(file!=INVALID_HANDLE_VALUE)CloseHandle(file);if(owned)DeleteFileW(temp.c_str());error=e.what();}}
public:
 std::shared_ptr<const SongPreferenceData> Current(){std::scoped_lock guard(lock);LoadLocked();return active;}
 std::string Error(){std::scoped_lock guard(lock);return error;}
 void Toggle(const std::string&id){if(id.empty())return;std::scoped_lock guard(lock);LoadLocked();auto data=std::make_shared<SongPreferenceData>(*active);auto i=std::find(data->favorites.begin(),data->favorites.end(),id);if(i!=data->favorites.end())data->favorites.erase(i);else data->favorites.push_back(id);active=data;SaveLocked(*data);}
 void Played(const std::string&id)noexcept{try{if(id.empty())return;std::scoped_lock guard(lock);LoadLocked();auto data=std::make_shared<SongPreferenceData>(*active);std::erase(data->recent,id);data->recent.insert(data->recent.begin(),id);if(data->recent.size()>50)data->recent.resize(50);active=data;SaveLocked(*data);}catch(...){}}
};
}
