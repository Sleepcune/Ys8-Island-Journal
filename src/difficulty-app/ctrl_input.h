#pragma once
#include "key_policy.h"
#include <array>
#include <cstdint>
namespace ys8ui {
// Applies real key and mouse-button transitions to KeyPolicy at their own
// event times, so a slow GUI tick cannot drop a short Ctrl tap between two
// level samples or stretch its hold time to one tick. Only system chords cancel a tap.
// resync() clears a key whose release was never delivered (for example across
// the secure desktop) only after it has read up for 1000 ms with no raw input
// queued, so it never takes over a queued real release. A cleared Ctrl is
// released as a chord and cannot toggle.
constexpr unsigned VkControl=0x11,VkLControl=0xA2,VkRControl=0xA3;
inline std::uint64_t extend_message_time(std::uint64_t now,std::uint32_t message){const std::uint32_t back=std::uint32_t(now)-message;return back>0x7fffffffu||back>now?now:now-back;}
// Raw keyboard reports generic Ctrl/Shift/Alt; the E0 flag or scan code gives
// the side. Fake keys (0xFF) and keyboard overrun (make code 0xFF) map to 0.
inline unsigned raw_key(unsigned vkey,unsigned make,bool e0){if(make==0xFF||vkey==0||vkey>=0xFF)return 0;if(vkey==VkControl)return e0?VkRControl:VkLControl;if(vkey==0x10)return make==0x36?0xA1:0xA0;if(vkey==0x12)return e0?0xA5:0xA4;return vkey;}
template<class F>void mouse_buttons(unsigned flags,F f){constexpr unsigned keys[5]={1,2,4,5,6};for(unsigned i=0;i<5;++i){if(flags&(1u<<(2*i)))f(keys[i],true);if(flags&(2u<<(2*i)))f(keys[i],false);}}
class CtrlTracker {
    unsigned speed_=VkControl;
    std::array<bool,256> down_{};std::array<std::uint64_t,256> up_since_{};
    template<class Apply>static void step(KeyPolicy& policy,const Input& in,Apply& apply){const Action action=policy.update(in);if(action!=Action::None)apply(action);}
public:
    void bind(unsigned speed){
        speed_=speed;
        down_.fill(false);
        up_since_.fill(0);
    }
    bool ctrl()const{return down_[VkLControl]||down_[VkRControl];}
    bool speed_down()const{return speed_==VkControl?ctrl():(speed_!=0&&down_[speed_]);}
    bool modifier()const{return ctrl()||down_[0xA0]||down_[0xA1]||down_[0xA4]||down_[0xA5]||down_[0x5B]||down_[0x5C];}
    bool other()const{
        return down_[0xA4]||down_[0xA5]||down_[0x5B]||down_[0x5C]||
               (speed_!=VkControl&&ctrl());
    }
    bool held(unsigned key)const{return key<down_.size()&&down_[key];}
    Input sample(bool attached,bool foreground,std::uint64_t now)const{return {attached,foreground,speed_down(),other(),now};}
    template<class Apply>void feed(KeyPolicy& policy,bool attached,bool foreground,unsigned key,bool down,std::uint64_t at,Apply apply){
        if(key==0||key>=255)return;
        if(key==VkControl)key=VkLControl;
        step(policy,{attached,foreground,speed_down(),other(),at},apply);down_[key]=down;up_since_[key]=0;step(policy,{attached,foreground,speed_down(),other(),at},apply);
    }
    template<class Physical,class Apply>void resync(KeyPolicy& policy,bool attached,bool foreground,bool raw_pending,std::uint64_t now,Physical physical,Apply apply){
        const std::uint64_t mark=now+1;
        for(unsigned key=1;key<255;++key){
            if(!down_[key])continue;
            if(physical(key)){up_since_[key]=0;continue;}
            if(!up_since_[key]){up_since_[key]=mark;continue;}
            if(raw_pending||mark<up_since_[key]||mark-up_since_[key]<1000)continue;
            const bool control=speed_==VkControl?(key==VkLControl||key==VkRControl):key==speed_;down_[key]=false;up_since_[key]=0;step(policy,{attached,foreground,speed_down(),control||other(),now},apply);
        }
    }
};
}
