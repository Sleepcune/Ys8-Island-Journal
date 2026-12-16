#define WIN32_LEAN_AND_MEAN
#include <windows.h>
#include <iostream>
#include "probe_access.h"
int main() {
    int local=7;
    HANDLE h=OpenProcess(ys8ui::probe_read_access,FALSE,GetCurrentProcessId());
    MEMORY_BASIC_INFORMATION m{};SetLastError(0);
    const SIZE_T bytes=h?VirtualQueryEx(h,&local,&m,sizeof m):0;
    const DWORD error=GetLastError();
    if(h)CloseHandle(h);
    const bool readonly=(ys8ui::probe_read_access&(PROCESS_VM_WRITE|PROCESS_VM_OPERATION))==0;
    const bool explicit_query_contract=(ys8ui::probe_read_access&PROCESS_QUERY_INFORMATION)!=0;
    const bool pass=bytes==sizeof m&&m.State==MEM_COMMIT&&readonly&&explicit_query_contract;
    std::cout<<"{\"owned_self_process\":true,\"requested_access\":"<<ys8ui::probe_read_access<<",\"query_bytes\":"<<bytes<<",\"error\":"<<error<<",\"readonly\":"<<(readonly?"true":"false")<<",\"explicit_query_contract\":"<<(explicit_query_contract?"true":"false")<<",\"pass\":"<<(pass?"true":"false")<<"}\n";
    return pass?0:1;
}
