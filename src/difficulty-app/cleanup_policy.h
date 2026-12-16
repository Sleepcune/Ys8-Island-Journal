#pragma once
#include <array>
#include <cstddef>
#include <cstdint>
#include <exception>
#include <string>
#include <vector>
#define YS8UI_AGGREGATE_CLEANUP_V1 1
namespace ys8ui {
enum class TargetLife { Unknown, Running, Exited };
inline bool cleanup_may_close(bool detached_ok,bool retained,TargetLife original_target) {
    return detached_ok&&(!retained||original_target==TargetLife::Exited);
}
enum class Adapter : std::size_t { Speed=0, Xp=1, Hp=2, Sp=3 };
enum class RecoveryOperation { Neutralize, Detach, Drain };
struct OperationResult {bool ok=false;std::string code,message;};
struct CleanupState {
    bool known=false,attached=false,retained=false,detached=false,ownership_error=false,cleanup_pending=false;
    std::uint32_t pending_suspend_count=0,pending_hook_protect=0,owner_thread=0,pid=0;
    std::size_t registry_count=0;
};
struct RecoveryReceipt {Adapter adapter;RecoveryOperation operation;OperationResult result;};
struct CleanupReport {
    std::array<CleanupState,4> states{};
    std::array<bool,4> detach_ok{};
    std::array<bool,2> drain_ok{};
    std::vector<RecoveryReceipt> receipts;
    bool may_close(TargetLife life)const{
        if(!drain_ok[0]||!drain_ok[1])return false;
        for(std::size_t i=0;i<states.size();++i){const auto& s=states[i];
            if(!detach_ok[i]||!s.known||s.attached||!s.detached||s.ownership_error||s.cleanup_pending||s.pending_suspend_count||s.pending_hook_protect||s.registry_count)return false;
            if(i>=2?s.retained:!cleanup_may_close(true,s.retained,life))return false;
        }return true;
    }
};
inline bool connection_may_start(const std::array<CleanupState,4>& states,TargetLife life,bool recovering){
    CleanupReport check;check.states=states;check.detach_ok.fill(true);check.drain_ok.fill(true);return !recovering&&check.may_close(life);
}
// The GUI supplies native operations. This single caller-thread sequence is
// also exercised with controlled operations; one failure never skips another
// adapter or either retained-cleanup registry.
template<class Operation,class ReadState>
CleanupReport recover_all(Operation operation,ReadState read_state){
    CleanupReport report;
    auto invoke=[&](Adapter adapter,RecoveryOperation op){OperationResult r;try{r=operation(adapter,op);}catch(const std::exception& e){r={false,"exception",e.what()};}catch(...){r={false,"exception","unknown recovery exception"};}report.receipts.push_back({adapter,op,r});return r.ok;};
    constexpr std::array<Adapter,4> reverse={Adapter::Sp,Adapter::Hp,Adapter::Xp,Adapter::Speed};
    for(auto adapter:reverse){invoke(adapter,RecoveryOperation::Neutralize);}
    for(auto adapter:reverse){report.detach_ok[static_cast<std::size_t>(adapter)]=invoke(adapter,RecoveryOperation::Detach);}
    report.drain_ok[0]=invoke(Adapter::Hp,RecoveryOperation::Drain);
    report.drain_ok[1]=invoke(Adapter::Sp,RecoveryOperation::Drain);
    for(std::size_t i=0;i<report.states.size();++i){try{report.states[i]=read_state(static_cast<Adapter>(i));}catch(...){report.states[i]={};}}
    return report;
}
}
