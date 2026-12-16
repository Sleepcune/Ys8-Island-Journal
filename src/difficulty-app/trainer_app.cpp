#ifndef UNICODE
#define UNICODE
#endif
#ifndef _UNICODE
#define _UNICODE
#endif
#define WIN32_LEAN_AND_MEAN
#include <windows.h>
#include "../portable.h"
#include <shellapi.h>
#include <string>
#include <fstream>
#include <string_view>
#include <sstream>
#include <iomanip>
#include <exception>
#include <mutex>
#include "native/speed_backend.h"
#include "native/speed_factor_policy.h"
#include "native/xp_backend.h"
#include "../vitals-module-v2/hp_backend.h"
#include "../vitals-module-v2/sp_backend.h"
#include "key_policy.h"
#include "ctrl_input.h"
#include "refill_hotkeys.h"
#include "refill_worker.h"
#include "latest_save.h"
#include "cleanup_policy.h"
#include "vitals_ui_policy.h"
#include "resource_refresh_policy.h"
#include "ui_tick_policy.h"
#include "material_editor_path.h"
#include "input_trace.h"
#include "game_status_overlay.h"
#include "../ui-common/native_ui.h"
namespace {
using ys8ui::Adapter;using ys8ui::RecoveryOperation;using ys8ui::OperationResult;
constexpr int Connect=101,Disconnect=102,Start=103,Normal=104,Speed=105,XpMultiplier=110,XpApply=111,XpOff=112;
constexpr int Refresh=120,RefillHp=121,RefillSp=122,LockHp=123,LockSp=124,Taken=125,Dealt=126,Assist=127,VitalsOff=128,MaterialEditor=129,DoubleLock=130;
constexpr int RefillExtra=131,ClearAilments=132,OpenInventory=133,AutoReel=134,RefillPopup=135;
bool refill_popup=false;
bool auto_reel=false;
constexpr UINT_PTR ReelTimer=2;
constexpr ULONGLONG status_interval=1000;
constexpr wchar_t Title[]=L"伊苏 VIII 修改器 · R48";
constexpr int SpeedTitle=2014,DealtLabel=2012;
constexpr int ContinueGame=136,EquipmentEditor=137,CharacterEditor=138,KeySettings=139,Workshop=140,OneHit=141,JourneyHub=142,MapHub=143,TrialHub=144,CombatHub=145;
float before_one_hit=1.f;
const std::filesystem::path save_root=ys8local::root()/L"savedata"/L"steamsave";
ys8ui::SaveChoice save_choice;
ys8hpdetail::ContinueRequest loading;
ULONGLONG load_deadline=0;
constexpr auto SpeedPresetCount=static_cast<LRESULT>(ys8speed::kSpeedPresets.size());
constexpr float XpPresets[]={1.f,2.f,3.f,5.f,10.f},TakenPresets[]={1.f,.75f,.5f,.25f},DealtPresets[]={1.f,2.f,3.f,5.f,10.f,-1.f};
// The GUI owns session lifetime and recovery. Only foreground refills run
// in the dedicated input worker, serialized by the resource session.
ys8speed::Session session;ys8xp::Session xp_session;ys8hpdetail::Session hp_session;ys8spdetail::Session sp_session;
ys8ui::RefillWorker refill_worker;
ys8speed::Status snapshot;ys8xp::Status xp_snapshot;ys8vitals::Status hp_snapshot,sp_snapshot;
ys8vitals::State resources;ys8ui::KeyPolicy policy;ys8ui::CtrlTracker ctrl_keys;ys8ui::RefillHotkeys refill_keys;ys8ui::VitalsPolicy vitals;
ys8ui::InputTrace input_trace;ys8ui::InputTrace::Row trace_row;ys8ui::GameStatusOverlay game_overlay;
ys8style::Surface ui;
float xp_requested=1.f;bool xp_active=false,recovery_pending=false,last_foreground=false,raw_input=false;
HWND window=nullptr,connection=nullptr,mode=nullptr,error_box=nullptr,combo=nullptr,xp_combo=nullptr,xp_detail=nullptr,hp_value=nullptr,sp_value=nullptr,taken_combo=nullptr,dealt_combo=nullptr;
ULONGLONG last_status=0,last_render=0,smoke_end=0;
std::wstring last_message;
struct Dashboard {
    int enabled[146]{}, choice[4]{}, status[6]{};
    wchar_t hp[64]{},sp[64]{},speed[64]{},xp[64]{},notice[1024]{};
};
Dashboard published;
std::mutex view_lock;
void publish(){
    Dashboard view{};
    for(int id: {Connect,Disconnect,Start,Normal,Speed,XpMultiplier,XpOff,Refresh,RefillHp,RefillSp,LockHp,LockSp,Taken,Dealt,Assist,VitalsOff,DoubleLock,RefillExtra,ClearAilments,AutoReel,RefillPopup,ContinueGame})
        view.enabled[id]=IsWindowEnabled(ui.item(id))?1:0;
    int pos=0;
    for(auto box:{combo,xp_combo,taken_combo,dealt_combo})view.choice[pos++]=int(SendMessageW(box,CB_GETCURSEL,0,0));
    view.status[0]=bool(IsWindowEnabled(ui.item(Refresh)));view.status[1]=recovery_pending;
    view.status[2]=vitals.confirmed().lock_hp;view.status[3]=vitals.confirmed().lock_sp;
    view.status[4]=refill_popup;view.status[5]=auto_reel;
    GetWindowTextW(hp_value,view.hp,64);GetWindowTextW(sp_value,view.sp,64);
    GetWindowTextW(mode,view.speed,64);GetWindowTextW(xp_detail,view.xp,64);
    lstrcpynW(view.notice,last_message.c_str(),1024);
    std::lock_guard<std::mutex> guard(view_lock);
    published=view;
}
  HANDLE original_target=nullptr;bool original_target_exited=false,original_identity_bound=false,connection_bound=false;DWORD connected_pid=0;
std::wstring wide(const std::string& s){if(s.empty())return {};const int n=MultiByteToWideChar(CP_UTF8,0,s.data(),int(s.size()),nullptr,0);std::wstring out(n,L'\0');MultiByteToWideChar(CP_UTF8,0,s.data(),int(s.size()),out.data(),n);return out;}
const wchar_t* adapter_name(Adapter a){switch(a){case Adapter::Speed:return L"速度";case Adapter::Xp:return L"经验";case Adapter::Hp:return L"生命/伤害";case Adapter::Sp:return L"锁 SP";}return L"未知";}
ys8ui::TargetLife original_lifetime(){if(original_target_exited)return ys8ui::TargetLife::Exited;if(!original_target||!original_identity_bound)return ys8ui::TargetLife::Unknown;const DWORD r=WaitForSingleObject(original_target,0);if(r==WAIT_OBJECT_0){original_target_exited=true;return ys8ui::TargetLife::Exited;}return r==WAIT_TIMEOUT?ys8ui::TargetLife::Running:ys8ui::TargetLife::Unknown;}
void release_lifetime_handle(){if(original_target){CloseHandle(original_target);original_target=nullptr;}original_identity_bound=false;}
template<class T>OperationResult result_of(const T& r){return {r.ok,r.code,r.message};}
template<class T>std::wstring explain(const T& r){
    std::wstring text=L"操作未完成。";
    if(r.code=="version_mismatch"||r.code=="path_mismatch"||r.code=="signature"||r.code=="context_mismatch")text=L"游戏路径或版本不受支持，已拒绝操作。";
    else if(r.code=="process_open")text=L"无法连接游戏；请确认游戏已启动且权限一致。";
    else if(r.code=="busy"||r.code=="already_attached")text=L"游戏已有连接，请先关闭另一份修改器。";
    else if(r.code=="foreign_hook"||r.code=="foreign_stub"||r.code=="ownership")text=L"发现其他修改或未知状态，已停止新操作。";
    else if(r.code=="unsupported_contract"||r.code=="invalid_options")text=L"当前后端不支持所选功能或参数。";
    else if(r.code=="world_unavailable"||r.code=="world_drift"||r.code=="world_blocked"||r.code=="leader_identity"||r.code=="dead_or_invalid"||r.code=="unsupported_hp_max")text=L"当前世界、角色或生命上限暂不支持此操作。";
    else if(r.code=="wrong_thread")text=L"操作线程不匹配，请保留本窗口并重试恢复。";
    else if(r.code=="thread_resume"||r.code=="cleanup_pending"||r.code=="rollback_protection"||r.code=="protect_restore")text=L"恢复尚未完成，请重试恢复。";
    else if(r.code=="busy_instruction")text=L"当前暂时无法安全还原，请稍候重试。";
    else if(r.code=="not_attached"||r.code=="target_exited")text=L"游戏未连接或已经退出。";
    else if(r.code=="extra_locked")text=L"当前存档或场景尚未解锁 EX 技能。";
    else if(r.code=="inventory_stale")text=L"场景或持有数量已变化，请刷新背包后再修改。";
    else if(r.code=="inventory_item")text=L"只能修改适用范围内已持有的道具。";
    else if(r.code=="inventory_partial")text=L"部分道具未能确认回退，请刷新背包核对数量。";
    else if(r.code=="fish_state")text=L"当前收线条数据异常，轻松收线已暂停。";
    return text+L"\r\n["+wide(r.code)+L"] "+wide(r.message);
}
void poll_status(){snapshot=session.status();xp_snapshot=xp_session.status();hp_snapshot=hp_session.status();sp_snapshot=sp_session.status();}
template<class S>ys8ui::CleanupState legacy_state(const S& s){ys8ui::CleanupState out;out.known=true;out.attached=s.attached;out.retained=s.allocations_retained;out.detached=s.state=="detached";out.ownership_error=s.state=="ownership_error";out.cleanup_pending=s.state=="cleanup_pending";out.pid=s.pid;return out;}
ys8ui::CleanupState vital_state(const ys8vitals::Status& s,std::size_t tokens){auto out=legacy_state(s);out.pending_suspend_count=s.pending_suspend_count;out.pending_hook_protect=s.pending_hook_protect;out.registry_count=tokens;out.owner_thread=s.owner_thread;return out;}
std::array<ys8ui::CleanupState,4> cleanup_views(){return {legacy_state(snapshot),legacy_state(xp_snapshot),vital_state(hp_snapshot,ys8hpdetail::Session::pending_cleanup_count()),vital_state(sp_snapshot,ys8spdetail::Session::pending_cleanup_count())};}
bool vital_debt(const ys8vitals::Status& s){return s.allocations_retained||s.pending_suspend_count||s.pending_hook_protect||s.state=="cleanup_pending"||s.state=="ownership_error";}
  // A connection is deliberately passive.  No game hook is installed until
  // the user prepares a feature that needs it; this keeps the normal game
  // loop completely untouched after clicking “连接游戏”.
  bool connected(){return !recovery_pending&&connection_bound&&original_identity_bound&&original_lifetime()==ys8ui::TargetLife::Running&&!snapshot.allocations_retained&&!xp_snapshot.allocations_retained&&!vital_debt(hp_snapshot)&&!vital_debt(sp_snapshot)&&ys8hpdetail::Session::pending_cleanup_count()==0&&ys8spdetail::Session::pending_cleanup_count()==0;}
ys8ui::VitalCapabilities capabilities(){const auto hp=hp_session.capabilities(),sp=sp_session.capabilities();return {hp.refill_hp,hp.refill_sp,hp.lock_hp,sp.lock_sp,hp.damage_taken,hp.damage_dealt};}
bool game_foreground(){DWORD pid=0;GetWindowThreadProcessId(GetForegroundWindow(),&pid);return connected()&&pid==connected_pid;}
float chosen_speed(){const LRESULT i=SendMessageW(combo,CB_GETCURSEL,0,0);return i>=0&&i<SpeedPresetCount?ys8speed::kSpeedPresets[static_cast<std::size_t>(i)].factor:2.f;}
template<std::size_t N>float chosen(HWND h,const float(&presets)[N]){const LRESULT i=SendMessageW(h,CB_GETCURSEL,0,0);return i>=0&&static_cast<std::size_t>(i)<N?presets[i]:1.f;}
template<std::size_t N>void select_preset(HWND h,const float(&presets)[N],float value){
    const auto item=std::find(std::begin(presets),std::end(presets),value);
    if(item!=std::end(presets)){const auto index=item-std::begin(presets);if(SendMessageW(h,CB_GETCURSEL,0,0)!=index)SendMessageW(h,CB_SETCURSEL,index,0);}
}
void set_check_state(){const auto& c=vitals.confirmed();select_preset(taken_combo,TakenPresets,c.damage_taken);select_preset(dealt_combo,DealtPresets,c.damage_dealt);}
void invalidate_live_inventory();
void clear_requested(){policy.stop();refill_keys.scope(false,false,false);xp_requested=1.f;xp_active=false;vitals.disconnected();last_foreground=false;resources={};connection_bound=false;connected_pid=0;if(xp_combo)select_preset(xp_combo,XpPresets,1.f);invalidate_live_inventory();}
OperationResult recover_operation(Adapter adapter,RecoveryOperation operation){
    if(operation==RecoveryOperation::Drain){if(adapter==Adapter::Hp){std::vector<ys8hpdetail::Session::CleanupReceipt> receipts;return result_of(ys8hpdetail::Session::retry_pending_cleanup(&receipts));}if(adapter==Adapter::Sp){std::vector<ys8spdetail::Session::CleanupReceipt> receipts;return result_of(ys8spdetail::Session::retry_pending_cleanup(&receipts));}return {true,"ok","no registry"};}
    if(operation==RecoveryOperation::Detach){switch(adapter){case Adapter::Sp:return result_of(sp_session.detach());case Adapter::Hp:return result_of(hp_session.detach());case Adapter::Xp:return result_of(xp_session.detach());case Adapter::Speed:return result_of(session.detach());}}
    switch(adapter){case Adapter::Sp:{const auto s=sp_session.status();if(s.attached&&s.target_alive)return result_of(sp_session.neutralize());break;}case Adapter::Hp:{const auto s=hp_session.status();if(s.attached&&s.target_alive)return result_of(hp_session.neutralize());break;}case Adapter::Xp:{const auto s=xp_session.status();if(s.attached&&s.target_alive)return result_of(xp_session.set_multiplier(1.f));break;}case Adapter::Speed:{const auto s=session.status();if(s.attached&&s.target_alive)return result_of(session.set_speed(1.f));break;}}
    return {true,"ok","not live/attached; no option write"};
}
ys8ui::CleanupState recover_state(Adapter adapter){switch(adapter){case Adapter::Speed:snapshot=session.status();return legacy_state(snapshot);case Adapter::Xp:xp_snapshot=xp_session.status();return legacy_state(xp_snapshot);case Adapter::Hp:hp_snapshot=hp_session.status();return vital_state(hp_snapshot,ys8hpdetail::Session::pending_cleanup_count());case Adapter::Sp:sp_snapshot=sp_session.status();return vital_state(sp_snapshot,ys8spdetail::Session::pending_cleanup_count());}return {};}
std::wstring recovery_details(const ys8ui::CleanupReport& report){std::wstring text;for(const auto& receipt:report.receipts){if(!receipt.result.ok)text+=L"\r\n"+std::wstring(adapter_name(receipt.adapter))+L"："+explain(receipt.result);}for(std::size_t i=0;i<report.states.size();++i){const auto& s=report.states[i];if(s.retained||s.pending_suspend_count||s.pending_hook_protect||s.registry_count||!s.known){std::wostringstream line;line<<L"\r\n"<<adapter_name(static_cast<Adapter>(i))<<L" PID="<<s.pid<<L" 暂停债务="<<s.pending_suspend_count<<L" 保护债务="<<s.pending_hook_protect<<L" 留驻="<<s.retained<<L" token="<<s.registry_count<<L" owner="<<s.owner_thread;text+=line.str();}}return text;}
#include "hotkeys.h"
void render(bool force=false);
bool disconnect(bool closing=false){
    refill_worker.stop();
    loading={};
    auto_reel=false;
    KillTimer(window,ReelTimer);
    clear_requested();recovery_pending=true;
    const auto report=ys8ui::recover_all(recover_operation,recover_state);const bool clean=report.may_close(original_lifetime());recovery_pending=!clean;
    last_message=clean?L"已断开，持续效果已还原。":L"恢复尚未完成。保留本窗口，点击“重试恢复”；也可正常关闭原游戏后重试。";
    last_message+=recovery_details(report);if(clean)release_lifetime_handle();render(true);
    if(closing&&!clean){MessageBoxW(window,last_message.c_str(),Title,MB_OK|MB_ICONWARNING);}return clean;
}
bool neutralize_vitals(){bool okay=true;for(auto a:{Adapter::Hp,Adapter::Sp}){const auto r=recover_operation(a,RecoveryOperation::Neutralize);if(!r.ok){okay=false;last_message+=L"\r\n"+std::wstring(adapter_name(a))+L"："+explain(r);}}vitals.clear();set_check_state();if(!okay)recovery_pending=true;return okay;}
void focus_lost(){
    // HP/SP and damage options are explicit persistent choices. Only the
    // game-time speed and reward multiplier are tied to game foreground.
    if(!policy.active()&&!xp_active)return;
    policy.stop();xp_requested=1.f;xp_active=false;select_preset(xp_combo,XpPresets,1.f);last_message=L"已切出游戏，速度和经验倍率已恢复。";
    bool okay=true;for(auto a:{Adapter::Xp,Adapter::Speed}){const auto r=recover_operation(a,RecoveryOperation::Neutralize);if(!r.ok){okay=false;last_message+=L"\r\n"+std::wstring(adapter_name(a))+L"："+explain(r);}}if(!okay)recovery_pending=true;poll_status();
}
void settle_command_focus(){if(last_foreground&&!game_foreground()){focus_lost();last_foreground=false;}}
  bool ensure_speed_attached(){
    if(snapshot.attached&&snapshot.target_alive)return true;
    if(!connected())return false;
    const auto r=session.attach(connected_pid);poll_status();
    if(!r.ok){last_message=L"速度模块未能按需挂载："+explain(r);return false;}
    return snapshot.attached&&snapshot.target_alive;
  }
  bool ensure_hp_attached(){
    if(hp_snapshot.attached&&hp_snapshot.target_alive)return true;
    if(!connected())return false;
    if(hp_snapshot.target_alive){
        const auto r=hp_session.detach();
        poll_status();
        if(!r.ok){last_message=explain(r);return false;}
    }
    const auto r=hp_session.attach(connected_pid);poll_status();
    if(!r.ok){last_message=L"生命模块未能按需挂载："+explain(r);return false;}
    return hp_snapshot.attached&&hp_snapshot.target_alive;
  }
bool ensure_resources(){
    if(!connected())return false;
    if(hp_snapshot.target_alive&&hp_snapshot.pid==connected_pid)return true;
    const auto result=hp_session.attach_passive(connected_pid);
    poll_status();
    if(!result.ok)last_message=explain(result);
    return result.ok;
}
  bool ensure_sp_attached(){
    if(sp_snapshot.attached&&sp_snapshot.target_alive)return true;
    if(!connected())return false;
    const auto r=sp_session.attach(connected_pid);poll_status();
    if(!r.ok){last_message=L"SP 模块未能按需挂载："+explain(r);return false;}
    return sp_snapshot.attached&&sp_snapshot.target_alive;
  }
  bool apply_speed(ys8ui::Action action){
    if(action==ys8ui::Action::None)return true;
    if(action==ys8ui::Action::Normal&&!snapshot.attached)return true;
    if(action!=ys8ui::Action::Normal&&!ensure_speed_attached())return false;
    const auto r=session.set_speed(action==ys8ui::Action::Normal?1.f:chosen_speed());trace_row.attempted=true;trace_row.ok=r.ok;trace_row.code=r.code;if(!r.ok){policy.stop();last_message=explain(r);return false;}return true;
  }
void speed_action(ys8ui::Action action){
    if(!apply_speed(action)||action==ys8ui::Action::None)return;
    last_message=action==ys8ui::Action::Accelerate?L"速度参数已提交。切出游戏会恢复 1 倍，返回后需重新开启。":L"已恢复正常速度。";
    snapshot=session.status();
    if(!game_foreground())return;
    std::wostringstream message;
    if(action==ys8ui::Action::Accelerate)message<<L"加速已开启 · "<<chosen_speed()<<L" 倍";
    else message<<L"已恢复正常速度";
    game_overlay.show(GetForegroundWindow(),message.str(),GetTickCount64(),1800);
}
void display_resources(const ys8vitals::State& fresh){
    resources=fresh;
    if(vitals.observe_world(fresh.coherent,{fresh.manager,fresh.engine,fresh.leader,fresh.slot})){
        focus_lost();
        const bool restored=neutralize_vitals();
        if(restored)last_message+=L"\r\n角色或场景已变化，战斗参数已还原。";
    }
}
void refresh_resources(){
    if(!ensure_resources())return;
    ys8vitals::State fresh;
    const auto result=hp_session.read_state(fresh);
    last_message=result.ok?L"已刷新当前角色 HP 与共享 SP。":explain(result);
    display_resources(fresh);
}
void connect_game(){
    poll_status();if(!ys8ui::connection_may_start(cleanup_views(),original_lifetime(),recovery_pending)){last_message=L"上一连接或清理尚未完成，请先点击“重试恢复/断开还原”。";render(true);return;}
    // Both registries are drained even if the first reports an error.
    const auto hd=recover_operation(Adapter::Hp,RecoveryOperation::Drain),sd=recover_operation(Adapter::Sp,RecoveryOperation::Drain);poll_status();if(!hd.ok||!sd.ok||!ys8ui::connection_may_start(cleanup_views(),original_lifetime(),false)){recovery_pending=true;last_message=L"旧清理尚未完成，未建立新连接。";if(!hd.ok)last_message+=L"\r\n"+explain(hd);if(!sd.ok)last_message+=L"\r\n"+explain(sd);render(true);return;}
    const auto candidates=ys8speed::enumerate_supported_processes();if(candidates.empty()){last_message=L"未找到 ys8.exe。请先从 Steam 启动伊苏 VIII。";render(true);return;}if(candidates.size()!=1){last_message=L"检测到多个游戏进程。请保留一份游戏后再连接。";render(true);return;}
    release_lifetime_handle();original_target_exited=false;clear_requested();original_target=OpenProcess(SYNCHRONIZE|PROCESS_QUERY_LIMITED_INFORMATION,FALSE,candidates.front());FILETIME created{},exited{},kernel{},user{};
    if(!original_target||!GetProcessTimes(original_target,&created,&exited,&kernel,&user)||WaitForSingleObject(original_target,0)!=WAIT_TIMEOUT){release_lifetime_handle();last_message=L"无法核实原游戏进程生命周期，未连接。请重试。";render(true);return;}original_identity_bound=true;
    // Passive connect: only bind the verified process identity.  Installing
    // speed/HP/SP hooks here made the game's high-frequency paths pay the
    // trampoline cost even when every feature was disabled.  Each backend is
    // attached lazily by the first operation that actually needs it.
    connection_bound=true;
    connected_pid=candidates.front();
    recovery_pending=false;
    resources={};
    const auto prepared=hp_session.attach_passive(connected_pid);
    if(prepared.ok)refill_worker.start(window,connected_pid,hp_session,bindings[1],bindings[2]);
    poll_status();
    last_message=prepared.ok?L"已连接。":L"资源模块尚未就绪。\r\n"+explain(prepared);
    render(true);
}
void advance_load(){
    if(loading.stage==ys8hpdetail::ContinueRequest::Idle)return;
    if(!connected()||GetTickCount64()>load_deadline){
        loading={};
        last_message=L"自动读档已停止，请查看游戏中的存档列表。";
        return;
    }
    if(loading.stage==ys8hpdetail::ContinueRequest::Selecting){
        const auto check=ys8ui::newest_save(save_root);
        if(check.slot!=save_choice.slot||check.modified!=save_choice.modified||check.checksum!=save_choice.checksum){
            loading={};
            last_message=L"最新存档已变化，请重新选择。";
            return;
        }
    }
    const auto result=hp_session.continue_game(loading);
    if(!result.ok||loading.stage==ys8hpdetail::ContinueRequest::Submitted){
        last_message=result.ok?L"游戏正在载入"+save_choice.label()+L"。":L"读档已停止，请在游戏标题菜单重试。\r\n"+explain(result);
        loading={};
    }
}
void continue_game(){
    if(loading.stage!=ys8hpdetail::ContinueRequest::Idle)return;
    if(!connected())connect_game();
    if(!connected()||!ensure_resources()){render(true);return;}
    save_choice=ys8ui::newest_save(save_root);
    if(!save_choice.slot){
        last_message=L"找不到可校验的最新存档，请在游戏里手动选择。";
    }else{
        loading.slot=save_choice.slot;
        const auto result=hp_session.continue_game(loading);
        if(result.ok){
            load_deadline=GetTickCount64()+15000;
            last_message=L"正在核对"+save_choice.label()+L"，请保持游戏在前台。";
            EnumWindows([](HWND h,LPARAM)->BOOL{
                DWORD pid=0;
                GetWindowThreadProcessId(h,&pid);
                if(pid!=connected_pid||!IsWindowVisible(h)||GetWindow(h,GW_OWNER))return TRUE;
                if(IsIconic(h))ShowWindow(h,SW_RESTORE);
                SetForegroundWindow(h);
                return FALSE;
            },0);
        }else{
            loading={};
            last_message=L"请在游戏标题菜单出现后点击「继续游戏」。\r\n"+explain(result);
        }
    }
    render(true);
}
void stop_xp(){
    xp_requested=1.f;xp_active=false;
    const auto result=xp_session.detach();
    xp_snapshot=xp_session.status();
    last_message=result.ok?L"已恢复 1 倍经验。":explain(result);
    render(true);
}
void apply_xp(){
    const float requested=chosen(xp_combo,XpPresets);
    settle_command_focus();
    if(!connected())return;
    if(requested==1.f){stop_xp();return;}
    const auto result=xp_snapshot.attached?xp_session.set_multiplier(1.f):xp_session.attach(connected_pid);
    xp_snapshot=xp_session.status();
    if(!result.ok){last_message=explain(result);render(true);return;}
    xp_requested=requested;xp_active=false;
    last_message=L"经验倍率已选定，返回游戏即启用。";
    render(true);
}
void apply_vitals_now(int command,int profile=0){
    const auto previous=vitals.confirmed();
    auto desired=previous;
    switch(command){
    case 201:desired={(profile&1)!=0,(profile&2)!=0,1.f,1.f};break;
    case LockHp:desired.lock_hp=!desired.lock_hp;break;
    case LockSp:desired.lock_sp=!desired.lock_sp;break;
    case Taken:desired.damage_taken=chosen(taken_combo,TakenPresets);break;
    case Dealt:desired.damage_dealt=chosen(dealt_combo,DealtPresets);break;
    case OneHit:desired.damage_dealt=previous.damage_dealt==-1.f?before_one_hit:-1.f;break;
    case Assist:desired={false,false,.5f,2.f};break;
    case DoubleLock:desired={true,true,previous.damage_taken,previous.damage_dealt};break;
    case VitalsOff:desired={};break;
    }
    settle_command_focus();
    if(!connected())return;
    const auto cap=capabilities();
    if(!ys8ui::supported_choices(desired,cap)){last_message=L"当前版本无法应用此战斗选项。";render(true);return;}
    const auto plan=ys8ui::vital_changes(previous,desired);
    if(!plan.hp&&!plan.sp){last_message=L"所选战斗参数已生效。";render(true);return;}
    if((plan.hp&&!ensure_hp_attached())||(plan.sp&&!ensure_sp_attached())){render(true);return;}
    vitals.prepare(desired,cap);
    ys8vitals::Options hp;hp.lock_hp=desired.lock_hp;hp.damage_taken=desired.damage_taken;hp.damage_dealt=desired.damage_dealt;
    ys8vitals::Options sp;sp.lock_sp=desired.lock_sp;
    if(plan.hp){
        const auto result=hp_session.set_options(hp);
        if(!result.ok){last_message=L"生命/伤害参数未提交："+explain(result);neutralize_vitals();poll_status();render(true);return;}
    }
    if(plan.sp){
        const auto result=sp_session.set_options(sp);
        if(!result.ok){last_message=L"锁 SP 参数未提交："+explain(result);neutralize_vitals();poll_status();render(true);return;}
    }
    poll_status();
    const ys8ui::VitalChoices observed{hp_snapshot.options.lock_hp,sp_snapshot.options.lock_sp,hp_snapshot.options.damage_taken,hp_snapshot.options.damage_dealt};
    const bool confirmed=connected()&&observed==desired;
    vitals.committed(confirmed,observed);
    if(confirmed && desired.damage_dealt==-1.f && previous.damage_dealt!=-1.f)before_one_hit=previous.damage_dealt;
    if(confirmed && command==OneHit && game_foreground())
        game_overlay.show(GetForegroundWindow(),desired.damage_dealt==-1.f?L"一击秒杀  ·  开":L"一击秒杀  ·  关",GetTickCount64(),1200);
    if(!confirmed){last_message=L"战斗参数读回不一致，正在还原。";neutralize_vitals();}
    else if(command==LockHp)last_message=desired.lock_hp?L"已开启锁血。":L"已关闭锁血。";
    else if(command==LockSp)last_message=desired.lock_sp?L"已补满并锁定共享 SP。":L"已关闭共享 SP 锁定。";
    else if(command==DoubleLock)last_message=L"已开启锁血和共享 SP 锁定。";
    else if(command==VitalsOff)last_message=L"战斗参数已还原。";
    else if(command==Assist)last_message=L"轻松战斗已启用：承伤 50%，直接命中 2 倍。";
    else if(desired.damage_dealt==-1.f)last_message=L"一击秒杀已开启，仅对主控角色直接命中生效。";
    else if(command==OneHit)last_message=L"一击秒杀已关闭，已恢复原输出倍率。";
    else last_message=L"伤害倍率已更新。";
    if(plan.sp)resources={};
    render(true);
}
void display_refill(bool hp,const ys8vitals::Result& result,const ys8vitals::State& fresh,double elapsed=-1){
    const wchar_t* failed=hp?L"回血未完成。":L"补 SP 未完成。";
    last_message=result.ok?(hp?L"当前角色的 HP 已补满。":L"共享 SP 已补满。"):failed+std::wstring(L"\r\n")+explain(result);
    if(result.ok)display_resources(fresh);
    else resources={};
    if(result.ok&&elapsed>=0){
        std::wostringstream timing;
        timing<<L"  按键检测至读回 "<<std::fixed<<std::setprecision(2)<<elapsed<<L" 毫秒";
        last_message+=timing.str();
    }
    poll_status();
    render(true);
}
bool refill(bool hp){
    if(!ensure_resources()){render(true);return false;}
    ys8vitals::State fresh;
    const auto result=hp?hp_session.refill_hp(&fresh):hp_session.refill_sp(&fresh);
    display_refill(hp,result,fresh);
    return result.ok;
}
void use_combat_support(int command){
    if(!ensure_resources()){render(true);return;}
    unsigned shortened=0;
    if(command==RefillExtra){
        const auto result=hp_session.refill_extra();
        last_message=result.ok?L"EX 槽已补满。":L"补满 EX 未完成。\r\n"+explain(result);
    }else{
        const auto result=hp_session.clear_ailments(shortened);
        if(!result.ok)last_message=L"解除异常状态未完成。\r\n"+explain(result);
        else if(shortened)last_message=L"已请求当前角色的 "+std::to_wstring(shortened)+L" 项异常在下一次游戏更新时解除。";
        else last_message=L"当前角色没有需要解除的常规异常。";
    }
    poll_status();
    render(true);
}
bool pressed(unsigned key){return key&&(GetAsyncKeyState(static_cast<int>(key))&0x8000)!=0;}
bool modifier_pressed(){
    return pressed(VK_CONTROL)||pressed(VK_SHIFT)||pressed(VK_MENU)||pressed(VK_LWIN)||pressed(VK_RWIN);
}
void scope_refill_keys(bool foreground){
    if(foreground==refill_keys.active())return;
    refill_keys.scope(foreground,foreground&&pressed(bindings[1]),foreground&&pressed(bindings[2]));
}
void refill_notice(bool hp,bool filled){
    if(filled&&!refill_popup)return;
    if(!game_foreground())return;
    const wchar_t* message=filled?(hp?L"生命已补满":L"共享 SP 已补满")
                                 :(hp?L"当前无法补满生命":L"当前无法补满共享 SP");
    game_overlay.show(GetForegroundWindow(),message,GetTickCount64(),1550);
}
void run_refill_hotkey(ys8ui::RefillAction action){
    if(action==ys8ui::RefillAction::None||!game_foreground())return;
    const bool hp=action==ys8ui::RefillAction::Hp;
    refill_notice(hp,refill(hp));
}
void open_editor(bool equipment,const wchar_t* route=nullptr){
    wchar_t module[32768]{};
    const DWORD length=GetModuleFileNameW(nullptr,module,static_cast<DWORD>(_countof(module)));
    if(length==0||length>=_countof(module)){
        last_message=L"无法定位修改器目录。";
        render(true);
        return;
    }
    const std::wstring module_path(module,length);
    const std::wstring path=equipment
        ?(std::filesystem::path(module_path).parent_path()/L"Ys8EquipmentEditor.exe").wstring()
        :ys8ui::material_editor_path(module_path);
    if(GetFileAttributesW(path.c_str())==INVALID_FILE_ATTRIBUTES){
        last_message=L"未找到编辑器：\r\n"+path;
        render(true);
        return;
    }
    const auto result=reinterpret_cast<INT_PTR>(ShellExecuteW(window,L"open",path.c_str(),route,nullptr,SW_SHOWNORMAL));
    if(result<=32){
        std::wostringstream message;
        message<<L"编辑器启动失败，错误码 "<<result<<L"。";
        last_message=message.str();
    }else{
        last_message=equipment?L"已切换到冒险工坊。":L"存档副本将另存为新文件。";
    }
    render(true);
}
void invalidate_live_inventory(){}
void render(bool force){
    if(!window)return;
    const auto now=GetTickCount64();
    if(!ys8ui::should_render(now,last_render,force))return;
    last_render=now;
    const bool ready=connected();
    const auto cap=capabilities();
    const auto states=cleanup_views();
    std::wostringstream state;
    if(ready)state<<L"●  已连接";
    else state<<(recovery_pending?L"●  等待恢复":L"○  未连接");
    ui.text(DealtLabel,(bindings[18]?L"输出倍率   ·   秒杀 "+key_name(bindings[18]):std::wstring(L"输出倍率")).c_str());
    ui.text(SpeedTitle,keyed(L"游戏速度",0).c_str());
    for(int i=1;i<=4;++i)ui.text(actions[i],keyed(labels[i],i).c_str());
    ui.caption(connection,state.str());
    ui.tint(connection,ready?ys8style::Good:recovery_pending?ys8style::Warning:ys8style::Muted);
    ui.caption(error_box,last_message);
    const bool has_message=!last_message.empty();
    if(bool(GetWindowLongW(error_box,GWL_STYLE)&WS_VISIBLE)!=has_message)
        ShowWindow(error_box,has_message?SW_SHOWNA:SW_HIDE);
    EnableWindow(ui.item(ContinueGame),!recovery_pending&&loading.stage==ys8hpdetail::ContinueRequest::Idle);
    EnableWindow(ui.item(Connect),ys8ui::connection_may_start(states,original_lifetime(),recovery_pending));
    EnableWindow(ui.item(Disconnect),connection_bound||recovery_pending||!states[0].detached||!states[1].detached||!states[2].detached||!states[3].detached||states[2].registry_count||states[3].registry_count);
    ui.text(Disconnect,recovery_pending?L"重试恢复":L"断开还原");

    std::wostringstream speed;
    if(policy.active())speed<<L"已加速 · "<<snapshot.requested_speed<<L" 倍";
    else speed<<(policy.pending()?L"返回游戏后加速":L"原速");
    ui.caption(mode,speed.str());
    ui.tint(mode,policy.active()?ys8style::Good:ys8style::Muted);
    EnableWindow(ui.item(Start),ready&&!policy.active()&&!policy.pending());
    EnableWindow(ui.item(Normal),ready&&(policy.active()||policy.pending()));
    EnableWindow(combo,ready&&!policy.active()&&!policy.pending());

    std::wostringstream xp;
    if(xp_requested>1.f)xp<<xp_requested<<L" 倍 · "<<(xp_active?L"已启用":L"等待返回游戏");
    else xp<<L"1 倍";
    ui.caption(xp_detail,xp.str());
    ui.tint(xp_detail,xp_active?ys8style::Good:ys8style::Muted);
    select_preset(xp_combo,XpPresets,xp_requested);
    EnableWindow(xp_combo,ready);
    EnableWindow(ui.item(XpOff),ready&&xp_snapshot.attached);

    std::wstring hp_text=L"—",sp_text=L"—";
    if(resources.coherent){
        std::wostringstream hp,sp;
        hp<<std::fixed<<std::setprecision(std::floor(resources.hp)==resources.hp?0:1)<<resources.hp<<L" / ";
        if(resources.hp_supported)hp<<std::setprecision(std::floor(resources.hp_max)==resources.hp_max?0:1)<<resources.hp_max;
        else hp<<L"—";
        sp<<std::fixed<<std::setprecision(2)<<resources.sp/100.0<<L" / "<<resources.sp_max/100.0;
        hp_text=hp.str();sp_text=sp.str();
    }
    ui.caption(hp_value,hp_text);ui.caption(sp_value,sp_text);
    EnableWindow(ui.item(Refresh),ready);
    ui.text(RefillPopup,refill_popup?L"提示 · 开":L"提示 · 关");
    ui.button_tone(RefillPopup,refill_popup?ys8style::ButtonTone::On:ys8style::ButtonTone::Quiet);
    EnableWindow(ui.item(RefillHp),ys8ui::may_request_refill(ready,recovery_pending,cap.refill_hp));
    EnableWindow(ui.item(RefillSp),ys8ui::may_request_refill(ready,recovery_pending,cap.refill_sp));
    EnableWindow(ui.item(RefillExtra),ready);
    EnableWindow(ui.item(ClearAilments),ready);
    EnableWindow(ui.item(OpenInventory),ready);
    EnableWindow(ui.item(AutoReel),ready);
    ui.text(AutoReel,auto_reel?L"轻松收线  ·  开":L"轻松收线  ·  关");
    ui.button_tone(AutoReel,auto_reel?ys8style::ButtonTone::On:ys8style::ButtonTone::Regular);
    const auto& c=vitals.confirmed();
    ui.text(LockHp,c.lock_hp?L"锁血  ·  开":L"锁血  ·  关");
    ui.text(LockSp,c.lock_sp?L"锁 SP  ·  开":L"锁 SP  ·  关");
    ui.button_tone(LockHp,c.lock_hp?ys8style::ButtonTone::On:ys8style::ButtonTone::Regular);
    ui.button_tone(LockSp,c.lock_sp?ys8style::ButtonTone::On:ys8style::ButtonTone::Regular);
    set_check_state();
    EnableWindow(ui.item(LockHp),ready&&cap.lock_hp);
    EnableWindow(ui.item(LockSp),ready&&cap.lock_sp);
    EnableWindow(taken_combo,ready&&cap.damage_taken);
    EnableWindow(dealt_combo,ready&&cap.damage_dealt);
    EnableWindow(ui.item(Assist),ready&&cap.damage_taken&&cap.damage_dealt);
    EnableWindow(ui.item(DoubleLock),ready&&cap.lock_hp&&cap.lock_sp&&!(c.lock_hp&&c.lock_sp));
    EnableWindow(ui.item(VitalsOff),ready&&!c.neutral());
    publish();
}
void register_raw_input(HWND h){const RAWINPUTDEVICE devices[2]={{1,6,RIDEV_INPUTSINK,h},{1,2,RIDEV_INPUTSINK,h}};raw_input=RegisterRawInputDevices(devices,2,sizeof(RAWINPUTDEVICE))!=FALSE;input_trace.raw_input=raw_input;if(!raw_input)last_message+=L"\r\n键盘原始输入注册失败，快捷键已退回逐轮读取，短按可能漏检。";}
void unregister_raw_input(){if(!raw_input)return;const RAWINPUTDEVICE devices[2]={{1,6,RIDEV_REMOVE,nullptr},{1,2,RIDEV_REMOVE,nullptr}};RegisterRawInputDevices(devices,2,sizeof(RAWINPUTDEVICE));raw_input=false;}
void raw_event(WPARAM wp,LPARAM lp){
    const auto at=ys8ui::extend_message_time(GetTickCount64(),static_cast<std::uint32_t>(GetMessageTime()));RAWINPUT data{};UINT size=sizeof data;
    if(GetRawInputData(reinterpret_cast<HRAWINPUT>(lp),RID_INPUT,&data,&size,sizeof(RAWINPUTHEADER))==UINT(-1))return;
    const bool keyboard=data.header.dwType==RIM_TYPEKEYBOARD;if(!keyboard&&(data.header.dwType!=RIM_TYPEMOUSE||!(data.data.mouse.usButtonFlags&0x3ff)))return;
    const bool attached=connected(),foreground=GET_RAWINPUT_CODE_WPARAM(wp)==RIM_INPUTSINK&&game_foreground();bool acted=false;
    auto apply=[&](ys8ui::Action action){trace_row.action=action;speed_action(action);acted=true;};
    auto feed=[&](unsigned key,bool down){if(!key)return;trace_row={};trace_row.raw=true;trace_row.tick=GetTickCount64();trace_row.event_ms=at;trace_row.vkey=key;trace_row.down=down;trace_row.attached=attached;trace_row.foreground=foreground;trace_row.target_pid=connected_pid;GetWindowThreadProcessId(GetForegroundWindow(),&trace_row.foreground_pid);trace_row.active_before=policy.active();trace_row.pending_before=policy.pending();
        ctrl_keys.feed(policy,attached,foreground,key,down,at,apply);trace_row.ctrl=ctrl_keys.speed_down();trace_row.other=ctrl_keys.other();trace_row.active_after=policy.active();trace_row.pending_after=policy.pending();trace_row.finished=GetTickCount64();if(foreground||key==ys8ui::VkLControl||key==ys8ui::VkRControl||key<=6)input_trace.push(trace_row);};
    if(keyboard){
        const auto key=ys8ui::raw_key(data.data.keyboard.VKey,data.data.keyboard.MakeCode,(data.data.keyboard.Flags&RI_KEY_E0)!=0);
        const bool down=(data.data.keyboard.Flags&RI_KEY_BREAK)==0;
        const bool first=down&&key&&!ctrl_keys.held(key);
        feed(key,down);
        if(first&&foreground&&!ctrl_keys.modifier()&&!modifier_pressed())extra_key(key);
        scope_refill_keys(foreground);
        if(!refill_worker.active()&&(key==bindings[1]||key==bindings[2])){
            run_refill_hotkey(refill_keys.input(key,down,down&&(ctrl_keys.modifier()||modifier_pressed())));
        }
    }else ys8ui::mouse_buttons(data.data.mouse.usButtonFlags,feed);
    if(acted)render(true);
}
void toggle_reel(){
    if(!auto_reel&&!ensure_resources()){render(true);return;}
    if(auto_reel){
        KillTimer(window,ReelTimer);
        auto_reel=false;
    }else{
        auto_reel=SetTimer(window,ReelTimer,25,nullptr)!=0;
        if(!auto_reel){
            last_message=L"未能启动收线计时器。";
            render(true);
            return;
        }
    }
    last_message=auto_reel?L"提竿后预填约 99%，再按收线。":L"轻松收线已关闭。";
    render(true);
}
void check_reel(){
    if(!auto_reel||!connected()||!game_foreground())return;
    bool assisted=false;
    const auto result=hp_session.reel_if_hooked(assisted);
    if(!result.ok){
        KillTimer(window,ReelTimer);
        auto_reel=false;
        last_message=L"轻松收线已关闭。\r\n"+explain(result);
        poll_status();
        game_overlay.show(GetForegroundWindow(),L"轻松收线已暂停，请查看修改器",GetTickCount64(),1800);
        render(true);
    }else if(assisted){
        last_message=L"已预填，请手动收线。";
    }
}
void tick(){
    const auto now=GetTickCount64();if(smoke_end&&now>=smoke_end){smoke_end=0;SendMessageW(window,WM_CLOSE,0,0);return;}
    trace_row={};trace_row.tick=now;
    if(now-last_status>=status_interval){poll_status();last_status=now;const bool changed=connection_bound&&original_lifetime()==ys8ui::TargetLife::Exited;const bool broken=snapshot.state=="ownership_error"||xp_snapshot.state=="ownership_error"||snapshot.allocations_retained||xp_snapshot.allocations_retained||vital_debt(hp_snapshot)||vital_debt(sp_snapshot);if(!recovery_pending&&(changed||broken)){disconnect();return;}}
    trace_row.status_end=GetTickCount64();const bool foreground=game_foreground();if(last_foreground&&!foreground)focus_lost();last_foreground=foreground;
    trace_row.focus_end=GetTickCount64();
    game_overlay.update(foreground,now);
    scope_refill_keys(foreground);
    if(foreground&&!raw_input&&!refill_worker.active()){
        const bool modified=modifier_pressed();
        for(const auto key:{bindings[1],bindings[2]}){
            run_refill_hotkey(refill_keys.input(key,pressed(key),modified));
        }
    }
    trace_row.resources_end=GetTickCount64();ys8ui::Input in;in.attached=connected();in.game_foreground=foreground;
    trace_row.sample_begin=GetTickCount64();GetWindowThreadProcessId(GetForegroundWindow(),&trace_row.foreground_pid);trace_row.target_pid=connected_pid;in.now_ms=trace_row.sample_begin;
    if(raw_input){ctrl_keys.resync(policy,in.attached,foreground,HIWORD(GetQueueStatus(QS_RAWINPUT))!=0,in.now_ms,[](unsigned key){return (GetAsyncKeyState(int(key))&0x8000)!=0;},speed_action);in.ctrl=ctrl_keys.speed_down();in.other_key=ctrl_keys.other();}
    else {
        in.ctrl=pressed(bindings[0]);
        in.other_key=pressed(VK_MENU)||pressed(VK_LWIN)||pressed(VK_RWIN)||(bindings[0]!=VK_CONTROL&&pressed(VK_CONTROL));
        static bool previous[256]{},was_foreground=false;
        for(int i:{3,4,5,6,7,18}){
            unsigned key=bindings[i];
            if(!key)continue;
            bool down=pressed(key);
            if(foreground&&was_foreground&&down&&!previous[key]&&!modifier_pressed())extra_key(key);
            previous[key]=down;
        }
        was_foreground=foreground;
    }
    if(input_trace.enabled())for(unsigned key=1;key<255;++key)if(pressed(key))trace_row.keys[key/8]|=static_cast<unsigned char>(1u<<(key%8));
    trace_row.sample_end=GetTickCount64();trace_row.attached=in.attached;trace_row.foreground=in.game_foreground;trace_row.ctrl=in.ctrl;trace_row.other=in.other_key;trace_row.active_before=policy.active();trace_row.pending_before=policy.pending();
    if(connected()&&foreground&&xp_requested>1.f&&xp_snapshot.attached&&!xp_active){const auto r=xp_session.set_multiplier(xp_requested);if(r.ok)xp_active=true;else{xp_requested=1;last_message=explain(r);}xp_snapshot=xp_session.status();}
    const auto action=policy.update(in);trace_row.action=action;speed_action(action);trace_row.active_after=policy.active();trace_row.pending_after=policy.pending();trace_row.finished=GetTickCount64();input_trace.push(trace_row);render(false);
}
#include "trainer_layout.h"

LRESULT CALLBACK procedure(HWND h,UINT message,WPARAM wp,LPARAM lp){try{switch(message){
    case WM_APP+81:{
        const int id=int(wp);
        if(id==KeySettings){install_keys(read_keys());last_message=L"快捷键已更新。";render(true);return 1;}
        if(id==MaterialEditor){open_editor(false);return 1;}
        if(id<0||id>=146||!ui.item(id)||!IsWindowEnabled(ui.item(id)))return 0;
        if(id==Speed||id==Taken||id==Dealt||id==XpMultiplier){
            auto target=ui.item(id);
            if(lp<0||lp>=SendMessageW(target,CB_GETCOUNT,0,0))return 0;
            SendMessageW(target,CB_SETCURSEL,WPARAM(lp),0);
            if(id!=Speed)SendMessageW(h,WM_COMMAND,MAKEWPARAM(id,CBN_SELCHANGE),0);
        }else SendMessageW(h,WM_COMMAND,WPARAM(id),0);
        render(true);return 1;
    }
    case WM_APP+83:{
        if(wp>3||lp<0||lp>SpeedPresetCount||!connected())return 0;
        settle_command_focus();
        if(!connected())return 0;
        if(policy.active()||policy.pending()){
            SendMessageW(h,WM_COMMAND,Normal,0);
            if(policy.active()||policy.pending()||!connected())return 0;
        }
        if(xp_requested>1.f||xp_active){stop_xp();if(xp_snapshot.attached)return 0;}
        if(auto_reel)toggle_reel();
        if(!connected())return 0;
        apply_vitals_now(201,int(wp));
        const auto c=vitals.confirmed();
        if(!connected()||c.lock_hp!=bool(wp&1)||c.lock_sp!=bool(wp&2)||c.damage_taken!=1.f||c.damage_dealt!=1.f)return 0;
        if(lp!=0){
            SendMessageW(combo,CB_SETCURSEL,WPARAM(lp-1),0);
            SendMessageW(h,WM_COMMAND,Start,0);
        }
        bool ok=connected() && (!lp||policy.active()||policy.pending());
        if(ok)last_message=L"总览战斗设置已更新。";
        render(true);return ok?1:0;
    }
    case WM_APP+82:
        if(!disconnect(false))return 0;
        DestroyWindow(h);return 1;
    case WM_CREATE:create_ui(h);register_raw_input(h);return 0;
    case WM_INPUT:raw_event(wp,lp);break;
    case WM_SIZE:if(window)layout_ui();return 0;
    case WM_VSCROLL:ui.scroll(SB_VERT,wp);return 0;
    case WM_HSCROLL:ui.scroll(SB_HORZ,wp);return 0;
    case WM_MOUSEWHEEL:ui.wheel(GET_WHEEL_DELTA_WPARAM(wp));return 0;
    case WM_DPICHANGED:{ui.change_dpi(HIWORD(wp));auto* r=reinterpret_cast<RECT*>(lp);SetWindowPos(h,nullptr,r->left,r->top,r->right-r->left,r->bottom-r->top,SWP_NOZORDER|SWP_NOACTIVATE);layout_ui();return 0;}
    case WM_CTLCOLORSTATIC:case WM_CTLCOLOREDIT:case WM_CTLCOLORBTN:return reinterpret_cast<LRESULT>(ui.color(message,reinterpret_cast<HDC>(wp),reinterpret_cast<HWND>(lp)));
     case WM_DRAWITEM:if(ui.draw_item(reinterpret_cast<DRAWITEMSTRUCT*>(lp)))return TRUE;break;
    case WM_PAINT:ui.paint();return 0;
    case ys8ui::RefillWorker::Report:{
        const auto report=refill_worker.take();
        if(report&&connected()){
            display_refill(report->hp,report->result,report->state,report->elapsed_ms);
            refill_notice(report->hp,report->result.ok);
        }
        return 0;
    }
    case WM_TIMER:
        if(wp==ReelTimer)check_reel();
        else {advance_load();ui.reveal_focus();tick();}
        return 0;
    case WM_COMMAND:switch(LOWORD(wp)){
        case Connect:connect_game();break;
        case Disconnect:disconnect();break;
        case ContinueGame:continue_game();break;
        case Refresh:refresh_resources();render(true);break;
        case RefillHp:refill(true);break;
        case RefillSp:refill(false);break;
        case RefillExtra:case ClearAilments:if(HIWORD(wp)==BN_CLICKED)use_combat_support(LOWORD(wp));break;
        case OpenInventory:break;
        case AutoReel:if(HIWORD(wp)==BN_CLICKED&&connected())toggle_reel();break;
        case RefillPopup:if(HIWORD(wp)==BN_CLICKED){refill_popup=!refill_popup;render(true);}break;
        case MaterialEditor:open_editor(false);break;
        case EquipmentEditor:open_editor(true,L"--equipment");break;
        case CharacterEditor:open_editor(true,L"--character");break;
        case Workshop:open_editor(true,L"--workshop");break;
        case JourneyHub:open_editor(true,L"--journey");break;
        case MapHub:open_editor(true,L"--map");break;
        case TrialHub:open_editor(true,L"--trials");break;
        case CombatHub:open_editor(true,L"--assist");break;
        case KeySettings:install_keys(read_keys());break;
        case OneHit:case LockHp:case LockSp:case Assist:case DoubleLock:case VitalsOff:
            if(HIWORD(wp)==BN_CLICKED)apply_vitals_now(LOWORD(wp));
            break;
        case Taken:case Dealt:
            if(HIWORD(wp)==CBN_SELCHANGE)apply_vitals_now(LOWORD(wp));
            break;
        case XpMultiplier:if(HIWORD(wp)==CBN_SELCHANGE)apply_xp();break;
        case XpOff:stop_xp();break;
        case Start:settle_command_focus();if(connected()){if(apply_speed(policy.prepare()))last_message=L"切回游戏后加速。";snapshot=session.status();render();}break;
        case Normal:policy.stop();if(connected()&&apply_speed(ys8ui::Action::Normal))last_message=L"已恢复正常速度。";snapshot=session.status();render();break;}
        return 0;
    case WM_CLOSE:return 0;
    case WM_QUERYENDSESSION:return disconnect()?TRUE:FALSE;
    case WM_DESTROY:KillTimer(h,1);KillTimer(h,ReelTimer);unregister_raw_input();game_overlay.destroy();input_trace.save();release_lifetime_handle();PostQuitMessage(0);return 0;
    }}catch(const std::exception& e){const std::wstring error=L"操作异常："+wide(e.what());recovery_pending=true;try{disconnect();last_message=error+L"\r\n"+last_message;render();}catch(...){last_message=error+L"\r\n恢复过程异常，请保留本窗口并重试恢复。";if(error_box)SetWindowTextW(error_box,last_message.c_str());}if(message==WM_QUERYENDSESSION)return FALSE;return 0;}return DefWindowProcW(h,message,wp,lp);}
}

// The WPF shell owns the only visible trainer window. This private event loop
// serializes existing input workers, session state and cleanup in the same process.
extern "C" __declspec(dllexport) int YsView(Dashboard* result,int bytes){
    if(!result||bytes!=int(sizeof(Dashboard)))return 0;
    std::lock_guard<std::mutex> guard(view_lock);
    *result=published;
    return 1;
}
extern "C" __declspec(dllexport) int YsRun(HWND owner){
    auto instance=GetModuleHandleW(nullptr);
    install_keys(read_keys());
    WNDCLASSW wc{};
    wc.hInstance=instance;wc.lpfnWndProc=procedure;wc.lpszClassName=L"Ys8ControllerR48";
    wc.hCursor=LoadCursorW(nullptr,IDC_ARROW);
    if(!RegisterClassW(&wc))return 2;
    HWND h=CreateWindowExW(WS_EX_TOOLWINDOW|WS_EX_NOACTIVATE,wc.lpszClassName,L"",WS_POPUP,
        0,0,960,740,nullptr,nullptr,instance,nullptr);
    if(!h)return 3;
    PostMessageW(owner,WM_APP+580,reinterpret_cast<WPARAM>(h),0);
    MSG msg{};
    while(GetMessageW(&msg,nullptr,0,0)>0){
        TranslateMessage(&msg);
        DispatchMessageW(&msg);
    }
    return 0;
}
