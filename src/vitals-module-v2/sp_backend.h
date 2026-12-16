#pragma once
#include "vitals_backend.h"
#include <cstdint>
#include <memory>
#include <string>
#include <vector>
namespace ys8spdetail {
using ys8vitals::Options;using ys8vitals::Result;using ys8vitals::FileIdentity;using ys8vitals::State;using ys8vitals::Status;using ys8vitals::Capabilities;
Result inspect_file(const std::wstring&,FileIdentity&);
#ifdef YS8_VITALS_TESTING
using ys8vitals::TestTarget;
#endif
class Session {
public:
    using CleanupReceipt=ys8vitals::CleanupReceipt;
    Session();~Session()noexcept;Session(const Session&)=delete;Session& operator=(const Session&)=delete;
    static std::size_t pending_cleanup_count();static std::vector<Status> pending_cleanup_status();
    static Result retry_pending_cleanup(std::vector<CleanupReceipt>* receipts=nullptr);
    Result attach(std::uint32_t);Result attach_passive(std::uint32_t);Status status();Capabilities capabilities()const{return {false,false,false,false,true,false};}
    Result read_state(State&);Result refill_hp();Result refill_sp();
    Result set_options(const Options&);Result neutralize(){return set_options({});}Result detach();
#ifdef YS8_VITALS_TESTING
    Result attach_fixture(std::uint32_t,const TestTarget&);void test_fault(int);static void test_pending_fault(int);
#endif
private:struct Impl;struct CleanupRegistry;static CleanupRegistry& cleanup_registry();std::unique_ptr<Impl> impl_;
};
}
