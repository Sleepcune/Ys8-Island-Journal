#pragma once
#include <cstdint>
#include <memory>
#include <string>
#include <vector>

namespace ys8xp {
struct Result { bool ok = false; std::string code; std::string message; explicit operator bool() const { return ok; } };
struct Status {
    bool attached = false, target_alive = false, allocations_retained = false;
    std::uint32_t pid = 0, missed_updates = 0, code_protect = 0, data_protect = 0;
    std::uint64_t code_address = 0, data_address = 0, suspend_calls = 0, resume_calls = 0;
    std::uint64_t executions = 0, manager_object = 0;
    float raw_reward = 0, scaled_reward = 0;
    bool heartbeat_fallback = false, telemetry_consistent = false;
    float requested_multiplier = 1.0f;
    std::string state, last_error;
};
struct FileIdentity { std::uint64_t size = 0; std::uint16_t machine = 0; std::string sha256; };
Result inspect_file(const std::wstring& path, FileIdentity& out);
std::vector<std::uint32_t> enumerate_supported_processes();
#ifdef YS8_XP_TESTING
struct TestTarget {
    std::wstring exact_path;
    FileIdentity identity;
    std::uint32_t hook_rva = 0, context_rva = 0, context_size = 0, manager_rva = 0;
};
#endif
class Session {
public:
    Session();
    ~Session();
    Session(const Session&) = delete;
    Session& operator=(const Session&) = delete;
    Result attach(std::uint32_t pid);
    Status status();
    Result set_multiplier(float factor);
    Result detach();
#ifdef YS8_XP_TESTING
    Result attach_fixture(std::uint32_t pid, const TestTarget& target);
    // Deterministic failures after real thread suspension / patch publication. Stage4 stops the heartbeat for owned-fixture temporal tests.
    void test_fault(int stage);
#endif
private:
    struct Impl;
    std::unique_ptr<Impl> impl_;
};
}
