// Offline tests for ctrl_input.h, the event adapter the trainer's Raw Input
// handler will call. Key events keep their own times and are dispatched after
// a tick that blocks for the measured 1093 ms, as queued messages would be.
// Not a real-game acceptance test.
#include "ctrl_input.h"
#include <cstdio>
#include <utility>
#include <vector>
using namespace ys8ui;
int main(){
    int passed=0,failed=0;auto check=[&](bool ok,const char* name){std::printf("%s %s\n",ok?"PASS":"FAIL",name);ok?++passed:++failed;};
    KeyPolicy p;CtrlTracker t;std::vector<Action> seen;auto apply=[&](Action a){seen.push_back(a);};
    auto tick=[&](bool fg,std::uint64_t now){const Action a=p.update(t.sample(true,fg,now));if(a!=Action::None)seen.push_back(a);};
    auto key=[&](unsigned vk,bool down,std::uint64_t at){t.feed(p,true,true,vk,down,at,apply);};
    const unsigned ctrl=raw_key(0x11,0x1D,false);check(ctrl==VkLControl,"raw generic Ctrl maps to left Ctrl");
    {KeyPolicy direct;CtrlTracker keys;std::vector<Action> actions;auto record=[&](Action action){actions.push_back(action);};keys.feed(direct,true,true,VkLControl,true,100,record);keys.feed(direct,true,true,VkLControl,false,300,record);check(actions==std::vector<Action>{Action::Accelerate}&&direct.active(),"connected game toggles speed from Ctrl without manual preparation");keys.feed(direct,true,true,VkLControl,true,400,record);keys.feed(direct,true,true,VkLControl,false,600,record);check(actions==std::vector<Action>{Action::Accelerate,Action::Normal}&&!direct.active(),"second in-game Ctrl tap returns to normal");}
    p.prepare();tick(true,0);check(seen==std::vector<Action>{Action::Accelerate}&&p.active(),"prepared speed applies on first foreground tick (2x)");
    key(ctrl,true,100);key(ctrl,false,300);tick(true,1093);check(seen.size()==2&&seen[1]==Action::Normal&&!p.active(),"200 ms tap queued behind 1093 ms tick restores normal (2->1)");
    key(ctrl,true,1200);key(ctrl,false,1400);tick(true,2186);check(seen.size()==3&&seen[2]==Action::Accelerate&&p.active(),"second 200 ms tap restores chosen speed (1->2)");
    key(ctrl,true,2300);key(ctrl,false,2901);tick(true,3279);check(seen.size()==3&&p.active(),"601 ms hold is not a tap");
    key(ctrl,true,3400);key(0x41,true,3450);key(0x41,false,3500);key(ctrl,false,3550);check(seen.size()==4&&!p.active(),"A during Ctrl still toggles");
    key('W',true,3600);key(ctrl,true,3650);key(ctrl,false,3700);
    check(seen.size()==5&&p.active(),"W held before Ctrl works");
    key(0xa0,true,3750);key(ctrl,true,3800);key(ctrl,false,3900);
    check(seen.size()==6&&!p.active(),"sprinting with Shift and W does not block Ctrl");
    key(0xa0,false,4000);key('W',false,4010);
    key(ctrl,true,4100);key(ctrl,false,4200);
    tick(false,4372);check(seen.size()==8&&seen[7]==Action::Normal&&!p.active(),"focus loss restores normal");
    tick(true,5465);check(seen.size()==8&&!p.active(),"focus return does not restart speed");
    auto activate=[](KeyPolicy& policy,CtrlTracker& keys){policy.prepare();return policy.update(keys.sample(true,true,0))==Action::Accelerate&&policy.active();};
    {KeyPolicy policy;CtrlTracker keys;std::vector<Action> actions;auto record=[&](Action action){actions.push_back(action);};const unsigned left=raw_key(0x11,0x1D,false),right=raw_key(0x11,0x1D,true);
        check(right==VkRControl&&activate(policy,keys),"right Ctrl (E0 flag) maps to right Ctrl");
        keys.feed(policy,true,true,left,true,100,record);keys.feed(policy,true,true,right,true,150,record);keys.feed(policy,true,true,left,false,200,record);
        check(actions.empty()&&keys.ctrl()&&policy.active(),"left Ctrl released while right Ctrl is held does not toggle early");
        keys.feed(policy,true,true,right,false,300,record);check(actions==std::vector<Action>{Action::Normal}&&!policy.active(),"last Ctrl release toggles once for the merged 200 ms press");
        keys.feed(policy,true,true,left,true,400,record);keys.feed(policy,true,true,left,true,950,record);keys.feed(policy,true,true,left,false,1001,record);
        check(actions.size()==1&&!policy.active(),"auto-repeat Ctrl down does not restart a 601 ms hold");}
    check(extend_message_time(10000,9800)==9800,"message time 200 ms in the past is kept");
    check(extend_message_time(0x100000010ull,0xFFFFFFF0u)==0xFFFFFFF0ull,"message time before the 32-bit wrap maps to the previous epoch");
    check(extend_message_time(10000,10005)==10000,"message time in the future clamps to now");
    check(extend_message_time(100,0xFFFFFF00u)==100,"message time before the counter start clamps to now");
    {KeyPolicy policy;CtrlTracker keys;std::vector<Action> actions;auto record=[&](Action action){actions.push_back(action);};activate(policy,keys);const std::uint64_t now=0x100000040ull;
        keys.feed(policy,true,true,VkLControl,true,extend_message_time(now,0xFFFFFF00u),record);keys.feed(policy,true,true,VkLControl,false,extend_message_time(now,0x10u),record);
        check(actions==std::vector<Action>{Action::Normal},"272 ms tap across the 32-bit wrap toggles once");}
    auto reads_up=[](unsigned){return false;};
    {KeyPolicy policy;CtrlTracker keys;std::vector<Action> actions;auto record=[&](Action action){actions.push_back(action);};activate(policy,keys);
        keys.feed(policy,true,true,VkLControl,true,100,record);keys.resync(policy,true,true,true,1200,reads_up,record);keys.resync(policy,true,true,true,2300,reads_up,record);
        check(actions.empty()&&keys.ctrl(),"resync keeps Ctrl while raw input is still queued");
        keys.feed(policy,true,true,VkLControl,false,300,record);check(actions==std::vector<Action>{Action::Normal},"queued real release still toggles at its own event time");}
    {KeyPolicy policy;CtrlTracker keys;std::vector<Action> actions;auto record=[&](Action action){actions.push_back(action);};activate(policy,keys);
        keys.feed(policy,true,true,VkLControl,true,100,record);keys.resync(policy,true,true,false,200,reads_up,record);keys.resync(policy,true,true,false,1100,reads_up,record);
        check(actions.empty()&&keys.ctrl(),"resync waits for 1000 ms of up readings before clearing");
        keys.resync(policy,true,true,false,1200,reads_up,record);check(actions.empty()&&!keys.ctrl()&&policy.active(),"lost Ctrl release is cleared without toggling");
        keys.feed(policy,true,true,VkLControl,true,1300,record);keys.feed(policy,true,true,VkLControl,false,1500,record);check(actions==std::vector<Action>{Action::Normal}&&!policy.active(),"next real tap after cleanup toggles");}
    {std::vector<std::pair<unsigned,bool>> buttons;mouse_buttons(0x0001u|0x0200u,[&](unsigned vk,bool down){buttons.push_back({vk,down});});check(buttons==std::vector<std::pair<unsigned,bool>>{{1,true},{6,false}},"raw mouse flags map to left down and X2 up");
        KeyPolicy policy;CtrlTracker keys;std::vector<Action> actions;auto record=[&](Action action){actions.push_back(action);};activate(policy,keys);
        keys.feed(policy,true,true,VkLControl,true,100,record);mouse_buttons(0x0001u,[&](unsigned vk,bool down){keys.feed(policy,true,true,vk,down,150,record);});mouse_buttons(0x0002u,[&](unsigned vk,bool down){keys.feed(policy,true,true,vk,down,180,record);});keys.feed(policy,true,true,VkLControl,false,250,record);
        check(actions.size()==1&&!policy.active(),"mouse click during movement does not block a tap");
        keys.bind(0x77);
        keys.feed(policy,true,true,'W',true,300,record);
        keys.feed(policy,true,true,0x77,true,310,record);
        keys.feed(policy,true,true,0x77,false,410,record);
        check(actions.size()==2&&policy.active(),"remapped F8 works while running");
        keys.feed(policy,true,true,VkLControl,true,450,record);
        keys.feed(policy,true,true,VkLControl,false,470,record);
        check(actions.size()==2&&policy.active(),"old key inactive after remapping");
        keys.feed(policy,true,true,0x77,true,500,record);
        keys.resync(policy,true,true,false,550,reads_up,record);
        keys.resync(policy,true,true,false,1550,reads_up,record);
        check(actions.size()==2&&!keys.speed_down(),"missed release cannot toggle remapped key");
        keys.bind(0);
        keys.feed(policy,true,true,0x77,true,1600,record);
        keys.feed(policy,true,true,0x77,false,1650,record);
        check(actions.size()==2,"disabled speed key");}
    std::printf("SUMMARY passed=%d failed=%d\n",passed,failed);return failed?1:0;
}
