#pragma once
#include "cleanup_policy.h"
namespace ys8ui {
struct VitalChoices {
    bool lock_hp=false,lock_sp=false;
    float damage_taken=1.f,damage_dealt=1.f;
    bool neutral()const{return !lock_hp&&!lock_sp&&damage_taken==1.f&&damage_dealt==1.f;}
};
inline bool operator==(const VitalChoices& a,const VitalChoices& b){return a.lock_hp==b.lock_hp&&a.lock_sp==b.lock_sp&&a.damage_taken==b.damage_taken&&a.damage_dealt==b.damage_dealt;}
struct VitalCapabilities {bool refill_hp=false,refill_sp=false,lock_hp=false,lock_sp=false,damage_taken=false,damage_dealt=false;};
struct ResourceView {bool coherent=false,hp_supported=false;};
inline bool may_refill_hp(bool connected,bool recovering,const VitalCapabilities& cap,const ResourceView& state){return connected&&!recovering&&cap.refill_hp&&state.coherent&&state.hp_supported;}
inline bool may_refill_sp(bool connected,bool recovering,const VitalCapabilities& cap,const ResourceView& state){return connected&&!recovering&&cap.refill_sp&&state.coherent;}
// The button itself may be used before the optional resource panel has been
// refreshed. The operation takes a fresh snapshot immediately before writing.
inline bool may_request_refill(bool connected,bool recovering,bool capability){return connected&&!recovering&&capability;}
inline bool supported_choices(const VitalChoices& c,const VitalCapabilities& cap){const bool taken=c.damage_taken==1.f||c.damage_taken==.75f||c.damage_taken==.5f||c.damage_taken==.25f;const bool dealt=c.damage_dealt==1.f||c.damage_dealt==2.f||c.damage_dealt==3.f||c.damage_dealt==5.f||c.damage_dealt==10.f||c.damage_dealt==-1.f;return taken&&dealt&&(!c.lock_hp||cap.lock_hp)&&(!c.lock_sp||cap.lock_sp)&&(c.damage_taken==1.f||cap.damage_taken)&&(c.damage_dealt==1.f||cap.damage_dealt);}
struct VitalCommitPlan {bool hp=false,sp=false;};
inline VitalCommitPlan vital_changes(const VitalChoices& previous,const VitalChoices& next){
    return {previous.lock_hp!=next.lock_hp||previous.damage_taken!=next.damage_taken||previous.damage_dealt!=next.damage_dealt,
            previous.lock_sp!=next.lock_sp};
}
inline VitalCommitPlan vital_commit_plan(const VitalChoices& desired,bool hp_attached,bool sp_attached){
    const bool hp_requested=desired.lock_hp||desired.damage_taken!=1.f||desired.damage_dealt!=1.f;
    return {hp_attached||hp_requested,sp_attached||desired.lock_sp};
}
struct WorldIdentity {std::uint64_t manager=0,engine=0,leader=0;int slot=-1;};
inline bool operator==(const WorldIdentity& a,const WorldIdentity& b){return a.manager==b.manager&&a.engine==b.engine&&a.leader==b.leader&&a.slot==b.slot;}
enum class VitalAction { None, Commit, Neutralize };
class VitalsPolicy {
    VitalChoices desired_{},confirmed_{};WorldIdentity world_{};
    bool pending_=false,active_=false,foreground_=false,world_known_=false;
public:
    bool prepare(const VitalChoices& desired,const VitalCapabilities& cap){if(!supported_choices(desired,cap))return false;desired_=desired;confirmed_={};active_=false;pending_=true;foreground_=false;return true;}
    VitalAction foreground(bool now){
        // Continuous vitality options are committed by the command that
        // changed them. Switching to the trainer window must not silently
        // clear a live HP/SP hook or require a second preparation step.
        foreground_=now;
        return now&&pending_?VitalAction::Commit:VitalAction::None;
    }
    void committed(bool okay,const VitalChoices& observed){if(okay&&observed==desired_){confirmed_=observed;active_=!observed.neutral();pending_=false;}else clear();}
    bool observe_world(bool coherent,const WorldIdentity& world){
        const bool changed=(world_known_&&(!coherent||!(world_==world)))||(!coherent&&(active_||pending_));
        world_known_=coherent;if(coherent)world_=world;
        // The caller must also normalize speed and XP on any established world
        // drift, even when neither HP nor SP options happened to be active.
        if(changed){clear();return true;}return false;
    }
    void clear(){desired_=confirmed_={};pending_=active_=foreground_=false;}
    void disconnected(){clear();world_={};world_known_=false;}
    bool pending()const{return pending_;}bool active()const{return active_;}
    const VitalChoices& desired()const{return desired_;}const VitalChoices& confirmed()const{return confirmed_;}
};
struct ConnectionAttempt {bool ok=false;Adapter failed=Adapter::Speed;std::vector<OperationResult> results;};
template<class Attach,class Rollback>
ConnectionAttempt connect_primary(Attach attach,Rollback rollback){
    ConnectionAttempt attempt;constexpr std::array<Adapter,3> order={Adapter::Speed,Adapter::Hp,Adapter::Sp};
    for(auto adapter:order){OperationResult result;try{result=attach(adapter);}catch(const std::exception& e){result={false,"exception",e.what()};}catch(...){result={false,"exception","unknown attach exception"};}attempt.results.push_back(result);if(!result.ok){attempt.failed=adapter;rollback();return attempt;}}
    attempt.ok=true;return attempt;
}
}
