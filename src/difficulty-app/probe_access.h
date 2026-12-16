#pragma once
#include <windows.h>
namespace ys8ui {
inline constexpr DWORD probe_read_access=PROCESS_VM_READ|PROCESS_QUERY_INFORMATION|SYNCHRONIZE;
}
