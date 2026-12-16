#pragma once
#include <windows.h>
#include <array>
#include <cstdint>
#include <sstream>
#include <string>
#include <vector>
#include "key_policy.h"
namespace ys8ui {
// Optional, bounded diagnostics. No input generation, hooks, or extra owner
// thread. Export only to an explicitly supplied, previously nonexistent file.
// Schema 2 adds one row per handled Raw Input event (source "raw") and tick
// phase times. Outside the game only Ctrl and mouse-button events are kept.
class InputTrace {
public:
    static constexpr std::size_t Capacity=16384;
    struct Row {
        ULONGLONG tick=0,sample_begin=0,sample_end=0,finished=0,status_end=0,focus_end=0,resources_end=0,event_ms=0;
        DWORD foreground_pid=0,target_pid=0;unsigned vkey=0;
        std::array<unsigned char,32> keys{};
        bool raw=false,down=false,attached=false,foreground=false,ctrl=false,other=false;
        bool active_before=false,pending_before=false,active_after=false,pending_after=false;
        Action action=Action::None;bool attempted=false,ok=false;std::string code;
    };
    bool raw_input=false;
private:
    std::vector<Row> rows_;std::size_t next_=0;std::wstring path_;
public:
    void enable(std::wstring path){path_=std::move(path);rows_.reserve(Capacity);}
    bool enabled()const{return !path_.empty();}
    void push(Row row){if(!enabled())return;if(rows_.size()<Capacity)rows_.push_back(std::move(row));else{rows_[next_]=std::move(row);next_=(next_+1)%Capacity;}}
    bool save(){
        if(!enabled())return true;
        std::ostringstream s;s<<"{\"schema\":2,\"kind\":\"product_ctrl_samples\",\"owner_thread\":"<<GetCurrentThreadId()<<",\"controller_pid\":"<<GetCurrentProcessId()<<",\"raw_input\":"<<raw_input<<",\"capacity\":"<<Capacity<<",\"rows\":[";
        for(std::size_t j=0;j<rows_.size();++j){const auto& r=rows_[(next_+j)%rows_.size()];if(j)s<<',';
            s<<"{\"source\":\""<<(r.raw?"raw":"tick")<<"\",\"tick\":"<<r.tick<<",\"event_ms\":"<<r.event_ms<<",\"vkey\":"<<r.vkey<<",\"down\":"<<r.down<<",\"status_end\":"<<r.status_end<<",\"focus_end\":"<<r.focus_end<<",\"resources_end\":"<<r.resources_end<<",\"sample_begin\":"<<r.sample_begin<<",\"sample_end\":"<<r.sample_end<<",\"finished\":"<<r.finished<<",\"foreground_pid\":"<<r.foreground_pid<<",\"target_pid\":"<<r.target_pid<<",\"attached\":"<<r.attached<<",\"foreground\":"<<r.foreground<<",\"ctrl\":"<<r.ctrl<<",\"other\":"<<r.other<<",\"active_before\":"<<r.active_before<<",\"pending_before\":"<<r.pending_before<<",\"active_after\":"<<r.active_after<<",\"pending_after\":"<<r.pending_after<<",\"action\":"<<int(r.action)<<",\"set_speed_attempted\":"<<r.attempted<<",\"set_speed_ok\":"<<r.ok<<",\"set_speed_code\":\"";
            for(char c:r.code)if(c!='"'&&c!='\\'&&static_cast<unsigned char>(c)>=32)s<<c;
            s<<"\",\"keys_down\":[";bool first=true;for(unsigned k=1;k<255;++k)if(r.keys[k/8]&(1u<<(k%8))){if(!first)s<<',';first=false;s<<k;}s<<"]}";
        }
        s<<"]}\n";const auto text=s.str();HANDLE f=CreateFileW(path_.c_str(),GENERIC_WRITE,FILE_SHARE_READ,nullptr,CREATE_NEW,FILE_ATTRIBUTE_NORMAL,nullptr);if(f==INVALID_HANDLE_VALUE)return false;DWORD n=0;const bool ok=WriteFile(f,text.data(),DWORD(text.size()),&n,nullptr)&&n==text.size()&&FlushFileBuffers(f);CloseHandle(f);return ok;
    }
};
}
