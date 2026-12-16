#pragma once

#define WIN32_LEAN_AND_MEAN
#include <windows.h>
#include <cstdint>
#include <string>

namespace ys8ui {
class GameStatusOverlay {
public:
    GameStatusOverlay()=default;
    ~GameStatusOverlay();
    GameStatusOverlay(const GameStatusOverlay&)=delete;
    GameStatusOverlay& operator=(const GameStatusOverlay&)=delete;

    bool show(HWND target,const std::wstring& text,std::uint64_t now_ms,std::uint64_t duration_ms);
    void update(bool target_foreground,std::uint64_t now_ms);
    void hide();
    void destroy();
    HWND native_window()const{return window_;}

private:
    static LRESULT CALLBACK window_proc(HWND,UINT,WPARAM,LPARAM);
    bool create_window();
    void paint(HWND);
    void position();

    HWND window_=nullptr;
    HWND target_=nullptr;
    HFONT font_=nullptr;
    std::wstring text_;
    std::uint64_t expires_at_=0;
    int width_=0;
    int height_=0;
};
}
