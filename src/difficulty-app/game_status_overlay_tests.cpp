#define WIN32_LEAN_AND_MEAN
#include <windows.h>
#include <iostream>
#include <stdexcept>
#include "game_status_overlay.h"

int main() {
    int passed=0,failed=0;
    auto check=[&](bool value,const char* name){
        std::cout<<(value?"PASS ":"FAIL ")<<name<<'\n';
        value?++passed:++failed;
    };

    constexpr wchar_t HostClass[]=L"Ys8OverlayTestHost";
    WNDCLASSW hostClass{};
    hostClass.lpfnWndProc=DefWindowProcW;
    hostClass.hInstance=GetModuleHandleW(nullptr);
    hostClass.lpszClassName=HostClass;
    RegisterClassW(&hostClass);
    HWND host=CreateWindowExW(0,HostClass,L"",WS_OVERLAPPEDWINDOW,40,40,800,600,nullptr,nullptr,hostClass.hInstance,nullptr);
    check(host!=nullptr,"test game window creates");
    if(!host)return 1;

    ShowWindow(host,SW_SHOW);
    SetForegroundWindow(host);
    const HWND foregroundBefore=GetForegroundWindow();
    const ULONGLONG now=GetTickCount64();
    ys8ui::GameStatusOverlay overlay;
    check(overlay.show(host,L"加速已开启 · 2 倍",now,1500),"speed status overlay appears over the game window");

    const HWND overlayWindow=overlay.native_window();
    const LONG_PTR style=GetWindowLongPtrW(overlayWindow,GWL_EXSTYLE);
    const LONG_PTR required=WS_EX_LAYERED|WS_EX_TRANSPARENT|WS_EX_NOACTIVATE|WS_EX_TOPMOST;
    check(overlayWindow&&IsWindowVisible(overlayWindow),"overlay window is visible");
    check((style&required)==required,"overlay is layered, click-through and non-activating");
    check(GetForegroundWindow()==foregroundBefore,"showing the overlay keeps game focus");
    check(SendMessageW(overlayWindow,WM_NCHITTEST,0,0)==HTTRANSPARENT,"overlay hit testing passes through");

    overlay.update(true,now+1600);
    check(!IsWindowVisible(overlayWindow),"overlay hides after the notification interval");
    overlay.destroy();
    DestroyWindow(host);
    UnregisterClassW(HostClass,hostClass.hInstance);

    std::cout<<"SUMMARY passed="<<passed<<" failed="<<failed<<'\n';
    return failed?1:0;
}
