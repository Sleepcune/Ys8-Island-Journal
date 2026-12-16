#pragma once
#include <thread>
#include <memory>
#include <chrono>
#include <mutex>
#include "refill_hotkeys.h"
#include "../vitals-module-v2/hp_backend.h"

namespace ys8ui {
// Only the short, mutex-protected refill runs here. The UI thread still owns
// attachment, hook changes, recovery, and all controls.
class RefillWorker {
public:
    static constexpr UINT Report=WM_APP+26;
    struct Completion {
        bool hp=false;
        ys8vitals::State state;
        ys8vitals::Result result;
        double elapsed_ms=0;
    };
    ~RefillWorker(){stop();}
    bool active()const{return worker_.joinable();}
    void stop(){
        if(active()){
            SetEvent(stop_);
            worker_.join();
        }
        if(stop_)CloseHandle(stop_);
        stop_=nullptr;
        pending_.reset();
    }
    std::unique_ptr<Completion> take(){
        std::lock_guard<std::mutex> lock(mutex_);
        return std::move(pending_);
    }
    void start(HWND window,DWORD pid,ys8hpdetail::Session& session,unsigned hp,unsigned sp){
        stop();
        stop_=CreateEventW(nullptr,TRUE,FALSE,nullptr);
        if(!stop_)return;
        try{
            worker_=std::thread([this,window,pid,&session,hp,sp]{
                RefillHotkeys keys(hp,sp);
                using Clock=std::chrono::steady_clock;
                auto down=[](int key){return (GetAsyncKeyState(key)&0x8000)!=0;};
                // A normal 4 ms timeout can round up to a full Windows tick.
                // Use a high-resolution wait only while the game has focus.
                constexpr DWORD high_resolution=0x2;
                HANDLE timer=CreateWaitableTimerExW(nullptr,nullptr,high_resolution,TIMER_ALL_ACCESS);
                HANDLE handles[]={stop_,timer};
                LARGE_INTEGER interval{};
                interval.QuadPart=-40000; // 4 ms in 100 ns units.
                while(WaitForSingleObject(stop_,0)==WAIT_TIMEOUT){
                    DWORD current=0;
                    GetWindowThreadProcessId(GetForegroundWindow(),&current);
                    const bool foreground=current==pid;
                    if(keys.active()!=foreground)
                        keys.scope(foreground,hp&&down(hp),sp&&down(sp));
                    if(!foreground){
                        if(WaitForSingleObject(stop_,16)!=WAIT_TIMEOUT)break;
                        continue;
                    }
                    for(unsigned key:{hp,sp}){
                        if(!key)continue;
                        const bool pressed=down(key);
                        const bool modified=pressed&&(down(VK_CONTROL)||down(VK_SHIFT)||down(VK_MENU)||down(VK_LWIN)||down(VK_RWIN));
                        const auto action=keys.input(key,pressed,modified);
                        if(action==RefillAction::None)continue;
                        const auto start=Clock::now();
                        Completion report;
                        report.hp=action==RefillAction::Hp;
                        report.result=session.refill_foreground(pid,report.hp,report.state);
                        report.elapsed_ms=std::chrono::duration<double,std::milli>(Clock::now()-start).count();
                        if(report.result.code=="inactive")continue;
                        std::lock_guard<std::mutex> lock(mutex_);
                        pending_=std::make_unique<Completion>(std::move(report));
                        PostMessageW(window,Report,0,0);
                    }
                    if(timer&&SetWaitableTimer(timer,&interval,0,nullptr,nullptr,FALSE)){
                        if(WaitForMultipleObjects(2,handles,FALSE,INFINITE)!=WAIT_OBJECT_0+1)break;
                    }else if(WaitForSingleObject(stop_,4)!=WAIT_TIMEOUT)break;
                }
                if(timer)CloseHandle(timer);
            });
        }catch(const std::system_error&){stop();}
    }
private:
    HANDLE stop_=nullptr;
    std::thread worker_;
    std::mutex mutex_;
    std::unique_ptr<Completion> pending_;
};
}
