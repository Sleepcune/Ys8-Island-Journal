#pragma once
#include <cstdint>
namespace ys8ui {
enum class Action { None, Normal, Accelerate };
struct Input { bool attached=false, game_foreground=false, ctrl=false, other_key=false; std::uint64_t now_ms=0; };
class KeyPolicy {
    bool active_=false,pending_=false,foreground_=false,last_ctrl_=false,tap_=false;
    std::uint64_t pressed_=0;
public:
    Action update(const Input& in) {
        if(!in.attached) {
            active_=pending_=foreground_=tap_=false;last_ctrl_=in.ctrl;return Action::None;
        }
        if(!in.game_foreground) {
            const bool restore=active_;
            if(foreground_)pending_=false;
            active_=foreground_=tap_=false;last_ctrl_=in.ctrl;return restore?Action::Normal:Action::None;
        }
        if(!foreground_) {
            foreground_=true;tap_=false;last_ctrl_=in.ctrl;
            if(pending_){pending_=false;active_=true;return Action::Accelerate;}
            return Action::None;
        }
        if(pending_){pending_=false;active_=true;last_ctrl_=in.ctrl;tap_=false;return Action::Accelerate;}
        if(in.ctrl&&!last_ctrl_){pressed_=in.now_ms;tap_=!in.other_key;}
        if(in.ctrl&&in.other_key)tap_=false;
        Action action=Action::None;
        if(!in.ctrl&&last_ctrl_) {
            if(tap_&&!in.other_key&&in.now_ms-pressed_<=600){active_=!active_;action=active_?Action::Accelerate:Action::Normal;}
            tap_=false;
        }
        last_ctrl_=in.ctrl;return action;
    }
    Action prepare() { active_=foreground_=tap_=false;pending_=true;return Action::Normal; }
    Action stop() { active_=pending_=tap_=false;return Action::Normal; }
    bool active() const { return active_; }
    bool pending() const { return pending_; }
};
}
