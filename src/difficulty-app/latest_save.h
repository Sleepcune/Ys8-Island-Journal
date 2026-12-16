#pragma once
#include <filesystem>
#include <fstream>
#include <vector>
#include <algorithm>
#include <cstdint>

namespace ys8ui {
struct SaveChoice {
    int slot=0;
    std::filesystem::file_time_type modified{};
    std::uint32_t checksum=0;
    std::wstring label()const{
        return slot==255?L"自动存档":L"存档 "+std::to_wstring(slot);
    }
};

inline bool verify_save(const std::filesystem::path& path,SaveChoice& choice){
    std::ifstream file(path,std::ios::binary|std::ios::ate);
    if(!file||file.tellg()!=819200)return false;
    std::vector<std::uint32_t> words(819200/4);
    file.seekg(0);
    if(!file.read(reinterpret_cast<char*>(words.data()),819200))return false;
    std::uint32_t sum=0,inverted=0;
    for(size_t i=0;i<words.size()-2;++i){
        sum+=words[i];
        inverted+=~words[i];
    }
    choice.checksum=sum;
    return sum==words[words.size()-2]&&inverted==words.back();
}

inline SaveChoice newest_save(const std::filesystem::path& directory){
    namespace fs=std::filesystem;
    std::error_code error;
    fs::directory_iterator entries(directory,error);
    SaveChoice latest;
    fs::path selected;
    for(;!error&&entries!=fs::directory_iterator();entries.increment(error)){
        const auto folder=entries->path();
        const auto name=folder.filename().wstring();
        if(name.size()!=8||name.substr(0,4)!=L"data"||name.find_first_not_of(L"0123456789",4)!=name.npos)continue;
        const int slot=std::stoi(name.substr(4));
        if(slot<1||slot>255)continue;
        const auto path=folder/L"savedata.dat";
        if(!fs::exists(path,error)){
            if(error)return {};
            continue;
        }
        const auto time=fs::last_write_time(path,error);
        if(error)return {};
        if(!latest.slot||time>latest.modified||(time==latest.modified&&slot<latest.slot)){
            latest={slot,time,0};
            selected=path;
        }
    }
    if(error||!latest.slot||!fs::is_regular_file(selected.parent_path()/L"info.txt",error)||
       !verify_save(selected,latest)||fs::last_write_time(selected,error)!=latest.modified||error)return {};
    return latest;
}
}
