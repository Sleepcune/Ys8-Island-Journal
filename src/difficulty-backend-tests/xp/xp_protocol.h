#pragma once
#include <windows.h>
#include <cstdint>
struct Snapshot { std::uint64_t rax,r11,r10,rcx,rdx,rbx,r9,flags,initial_flags,rsp,initial_rsp; std::uint32_t mxcsr,initial_mxcsr; unsigned char xmm0[16],xmm10[16]; };
struct Shared { DWORD pid; std::uint64_t module,hook,global; volatile LONG command; std::uint32_t bits; int recipient,manager_mode; Snapshot result; std::uint32_t record_after; };
extern "C" void xp_checked(void*,void*,Snapshot*,int);
extern "C" unsigned char xp_patch[];
extern "C" void* xp_manager;
