#include "cleanup_policy.h"
#include <iostream>
int main() {
    int passed=0,failed=0;
    auto check=[&](bool value,const char* name){std::cout<<(value?"PASS ":"FAIL ")<<name<<'\n';value?++passed:++failed;};
    using ys8ui::TargetLife;using ys8ui::cleanup_may_close;
    check(cleanup_may_close(true,false,TargetLife::Unknown),"successful clean detach permits close");
    check(!cleanup_may_close(true,true,TargetLife::Unknown),"retained memory with unknown original lifetime blocks clean close");
    check(!cleanup_may_close(true,true,TargetLife::Running),"retained memory with living original target blocks clean close");
    check(cleanup_may_close(true,true,TargetLife::Exited),"confirmed original process exit permits stale retained flag close");
    check(!cleanup_may_close(false,true,TargetLife::Running),"failed detach and living target remain visible");
    check(!cleanup_may_close(false,false,TargetLife::Unknown),"failed detach cannot be reported as a successful cleanup");
#ifdef YS8UI_AGGREGATE_CLEANUP_V1
    ys8ui::CleanupReport state;for(auto& s:state.states){s.known=true;s.detached=true;}state.detach_ok.fill(true);state.drain_ok.fill(true);
    state.states[2].pending_suspend_count=1;
    check(!state.may_close(TargetLife::Unknown),"v2 pending suspend debt blocks clean close");
#endif
    std::cout<<"SUMMARY passed="<<passed<<" failed="<<failed<<'\n';return failed?1:0;
}
