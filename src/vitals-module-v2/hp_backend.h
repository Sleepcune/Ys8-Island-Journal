#pragma once
#include "vitals_backend.h"
#include "live_inventory.h"
#include <cstdint>
#include <memory>
#include <string>
#include <vector>
namespace ys8hpdetail {
using ys8vitals::Options;using ys8vitals::Result;using ys8vitals::FileIdentity;using ys8vitals::State;using ys8vitals::Status;using ys8vitals::Capabilities;
Result inspect_file(const std::wstring&,FileIdentity&);
struct ContinueRequest {
    enum Stage { Idle, Opening, Selecting, Submitted } stage=Idle;
    std::uint64_t engine=0,title=0;
    int slot=0,index=-1;
};
#ifdef YS8_VITALS_TESTING
using ys8vitals::TestTarget;
#endif
class Session {
public:
    using CleanupReceipt=ys8vitals::CleanupReceipt;
    Session();~Session()noexcept;Session(const Session&)=delete;Session& operator=(const Session&)=delete;
    static std::size_t pending_cleanup_count();static std::vector<Status> pending_cleanup_status();
    static Result retry_pending_cleanup(std::vector<CleanupReceipt>* receipts=nullptr);
    Result attach(std::uint32_t);Result attach_passive(std::uint32_t);Status status();Capabilities capabilities()const{Capabilities c;c.damage_dealt=true;return c;}
    Result read_state(State&);
    Result continue_game(ContinueRequest& request);
    Result refill_hp(State* after=nullptr);
    Result refill_sp(State* after=nullptr);
    Result refill_foreground(std::uint32_t pid,bool hp,State& after);
    Result clear_ailments(unsigned& shortened);
    Result refill_extra();
    Result reel_if_hooked(bool& assisted);
    Result read_inventory(InventorySnapshot&);
    Result set_inventory_quantities(const InventorySnapshot& expected,const material::Quantities& amounts,InventorySnapshot& updated);
    Result set_inventory_quantity(const InventorySnapshot& expected,std::size_t index,int quantity,InventorySnapshot& updated);
    Result set_options(const Options&);Result neutralize(){return set_options({});}Result detach();
#ifdef YS8_VITALS_TESTING
    Result attach_fixture(std::uint32_t,const TestTarget&);void test_fault(int);static void test_pending_fault(int);
#endif
private:struct Impl;struct CleanupRegistry;static CleanupRegistry& cleanup_registry();std::unique_ptr<Impl> impl_;
};
}
