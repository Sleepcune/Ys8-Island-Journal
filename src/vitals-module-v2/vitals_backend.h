#pragma once
#include "vitals_policy.h"
#include <cstdint>
#include <memory>
#include <string>
#include <vector>
namespace ys8vitals {
struct Result { bool ok=false; std::string code,message; explicit operator bool()const{return ok;} };
struct FileIdentity { std::uint64_t size=0;std::uint16_t machine=0;std::string sha256; };
struct State { bool coherent=false,hp_supported=false;std::uint64_t manager=0,engine=0,leader=0;int slot=-1;float hp=0,hp_max=0;std::int32_t sp=0,sp_max=0;std::string hp_reason;float hp_base=0,hp_temporary=0,hp_supplementary=0;std::int64_t hp_equipment_sum=0;bool hp_equipment_enabled=false,hp_inputs_read=false; };
struct Status {
    bool attached=false,target_alive=false,allocations_retained=false,cleanup_exception=false;
    std::uint32_t pid=0,missed_updates=0,code_protect=0,data_protect=0,pending_suspend_count=0,pending_hook_protect=0,owner_thread=0;
    std::uint64_t code_address=0,data_address=0,suspend_calls=0,resume_calls=0,executions=0,engine_object=0;
    float raw_delta=0,scaled_delta=0,requested_speed=1;bool heartbeat_fallback=false,telemetry_consistent=false;
    std::string state,last_error; Options options{};
};
struct CleanupReceipt {Status before,after;Result result;};
struct Capabilities { bool refill_hp=true,refill_sp=true,lock_hp=true,damage_taken=true,lock_sp=false,damage_dealt=true; };
Result inspect_file(const std::wstring&,FileIdentity&);
#ifdef YS8_VITALS_TESTING
struct TestTarget { std::wstring exact_path;FileIdentity identity;std::uint32_t hook_rva=0,context_rva=0,context_size=0,manager_global_rva=0,engine_global_rva=0,function_rva=0,outgoing_return_rva=0,sp_hook_rva=0,sp_context_rva=0,sp_context_size=0,sp_branch_rva=0;bool resource_only=false; };
#endif
class Session {
public:
    Session();~Session();Session(const Session&)=delete;Session& operator=(const Session&)=delete;
    Result attach(std::uint32_t);Status status();Capabilities capabilities()const{return {};}
    Result read_state(State&);Result refill_hp();Result refill_sp();
    Result set_options(const Options&);Result neutralize(){return set_options({});}Result detach();
#ifdef YS8_VITALS_TESTING
    Result attach_fixture(std::uint32_t,const TestTarget&);void test_fault(int);
#endif
private:struct Impl;std::unique_ptr<Impl> impl_;
};
}
