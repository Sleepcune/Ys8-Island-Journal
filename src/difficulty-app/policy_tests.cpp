#include "key_policy.h"
#include <iostream>
using ys8ui::Action;
int main() {
    int passed=0,failed=0;
    auto check=[&](bool v,const char* name){std::cout << (v?"PASS ":"FAIL ") << name << '\n';v?++passed:++failed;};
    ys8ui::KeyPolicy p; ys8ui::Input i; i.attached=true;i.game_foreground=true;
    check(p.update(i)==Action::None,"focus acquisition does not toggle");
    i.now_ms=20;i.ctrl=true;check(p.update(i)==Action::None,"Ctrl down waits for release");
    i.now_ms=60;check(p.update(i)==Action::None,"Ctrl hold does not repeat");
    i.now_ms=100;i.ctrl=false;check(p.update(i)==Action::Accelerate&&p.active(),"standalone short Ctrl toggles on once");
    i.now_ms=120;check(p.update(i)==Action::None&&p.active(),"release does not repeat");
    i.now_ms=140;i.ctrl=true;p.update(i);i.now_ms=180;i.ctrl=false;
    check(p.update(i)==Action::Normal&&!p.active(),"second short Ctrl restores normal");
    i.now_ms=200;i.ctrl=true;p.update(i);i.now_ms=220;i.other_key=true;p.update(i);i.now_ms=240;i.other_key=false;p.update(i);i.now_ms=260;i.ctrl=false;
    check(p.update(i)==Action::None&&!p.active(),"system chord canceled even when Alt released first");
    i.now_ms=300;i.ctrl=true;p.update(i);i.now_ms=950;i.ctrl=false;
    check(p.update(i)==Action::None&&!p.active(),"long Ctrl is not a standalone tap");
    i.now_ms=1000;i.ctrl=true;p.update(i);i.now_ms=1050;i.ctrl=false;p.update(i);i.now_ms=1100;i.game_foreground=false;
    check(p.update(i)==Action::Normal&&!p.active(),"focus loss neutralizes speed");
    i.now_ms=1150;i.game_foreground=true;check(p.update(i)==Action::None&&!p.active(),"focus return does not restart speed");
    i.now_ms=1200;i.game_foreground=false;i.ctrl=true;p.update(i);i.now_ms=1250;i.game_foreground=true;p.update(i);i.now_ms=1280;i.ctrl=false;
    check(p.update(i)==Action::None&&!p.active(),"Ctrl held during focus acquisition cannot toggle");
    check(p.prepare()==Action::Normal&&p.pending()&&!p.active(),"manual start neutralizes then waits for game focus");
    i.now_ms=1290;i.game_foreground=false; p.update(i);
    check(p.pending()&&!p.active(),"manual click survives first background observation");
    i.game_foreground=true;
    i.now_ms=1300;check(p.update(i)==Action::Accelerate&&p.active()&&!p.pending(),"manual start applies when foreground");
    i.now_ms=1350;i.other_key=true;i.game_foreground=true;
    check(p.update(i)==Action::None&&p.active(),"F12 alone must not change active speed");
    i.now_ms=1370;i.other_key=false;i.game_foreground=false;
    check(p.update(i)==Action::Normal&&!p.active(),"focus loss still restores normal after unrelated key");
    i.now_ms=1400;p.prepare();check(p.stop()==Action::Normal&&!p.pending(),"manual normal cancels pending start");
    i.attached=false;i.game_foreground=true;i.ctrl=true;i.now_ms=1500;p.update(i);i.attached=true;i.now_ms=1550;p.update(i);i.ctrl=false;i.now_ms=1600;
    check(p.update(i)==Action::None&&!p.active(),"reconnect with held Ctrl does not toggle");
    i.ctrl=true;i.now_ms=1650;p.update(i);i.attached=false;i.now_ms=1680;p.update(i);
    check(!p.active()&&!p.pending(),"disconnect clears UI speed state");
    std::cout << "SUMMARY passed=" << passed << " failed=" << failed << '\n';return failed?1:0;
}
