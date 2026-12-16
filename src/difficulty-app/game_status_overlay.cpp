#include "game_status_overlay.h"

#include <algorithm>

namespace ys8ui {
namespace {
constexpr wchar_t OverlayClassName[]=L"Ys8TrainerGameStatusOverlay";
constexpr std::uint8_t OverlayAlpha=224;

int screen_dpi(){
    HDC screen=GetDC(nullptr);
    if(!screen)return 96;
    const int dpi=GetDeviceCaps(screen,LOGPIXELSX);
    ReleaseDC(nullptr,screen);
    return dpi>0?dpi:96;
}
int scale(int value,int dpi){return MulDiv(value,dpi,96);}
}

GameStatusOverlay::~GameStatusOverlay(){destroy();}

bool GameStatusOverlay::show(HWND target,const std::wstring& text,std::uint64_t now_ms,std::uint64_t duration_ms){
    if(!target||!IsWindow(target)||text.empty()||duration_ms==0)return false;
    if(!create_window())return false;

    target_=target;
    text_=text;
    expires_at_=now_ms+duration_ms;
    InvalidateRect(window_,nullptr,TRUE);
    update(true,now_ms);
    return window_&&IsWindowVisible(window_);
}

void GameStatusOverlay::update(bool target_foreground,std::uint64_t now_ms){
    if(!window_||!target_)return;
    if(!target_foreground||now_ms>=expires_at_||!IsWindow(target_)||IsIconic(target_)){
        hide();
        return;
    }
    position();
}

void GameStatusOverlay::hide(){
    if(window_&&IsWindowVisible(window_))ShowWindow(window_,SW_HIDE);
    target_=nullptr;
    expires_at_=0;
    text_.clear();
}

void GameStatusOverlay::destroy(){
    hide();
    if(window_)DestroyWindow(window_);
    window_=nullptr;
    if(font_)DeleteObject(font_);
    font_=nullptr;
}

bool GameStatusOverlay::create_window(){
    if(window_)return true;

    HINSTANCE instance=GetModuleHandleW(nullptr);
    WNDCLASSW type{};
    type.lpfnWndProc=window_proc;
    type.hInstance=instance;
    type.lpszClassName=OverlayClassName;
    if(!RegisterClassW(&type)&&GetLastError()!=ERROR_CLASS_ALREADY_EXISTS)return false;

    if(font_)DeleteObject(font_);
    font_=nullptr;
    const int dpi=screen_dpi();
    font_=CreateFontW(-scale(18,dpi),0,0,0,FW_SEMIBOLD,FALSE,FALSE,FALSE,
                      DEFAULT_CHARSET,OUT_DEFAULT_PRECIS,CLIP_DEFAULT_PRECIS,
                      CLEARTYPE_QUALITY,DEFAULT_PITCH|FF_DONTCARE,L"Noto Sans SC");
    const DWORD extended_style=WS_EX_LAYERED|WS_EX_TRANSPARENT|WS_EX_NOACTIVATE|WS_EX_TOOLWINDOW|WS_EX_TOPMOST;
    window_=CreateWindowExW(extended_style,OverlayClassName,L"",WS_POPUP,0,0,1,1,
                            nullptr,nullptr,instance,this);
    if(!window_)return false;
    if(!SetLayeredWindowAttributes(window_,0,OverlayAlpha,LWA_ALPHA)){
        DestroyWindow(window_);
        window_=nullptr;
        return false;
    }
    return true;
}

void GameStatusOverlay::position(){
    RECT client{};
    POINT origin{};
    if(!GetClientRect(target_,&client)||!ClientToScreen(target_,&origin)){
        hide();
        return;
    }

    const int dpi=screen_dpi();
    const int client_width=client.right-client.left;
    const int client_height=client.bottom-client.top;
    const int width=std::max(1,std::min(scale(360,dpi),client_width-scale(32,dpi)));
    const int height=std::max(1,std::min(scale(58,dpi),client_height));
    const int left=origin.x+std::max(0,(client_width-width)/2);
    const int top=origin.y+std::min(scale(30,dpi),std::max(0,client_height-height));
    if(!SetWindowPos(window_,HWND_TOPMOST,left,top,width,height,SWP_NOACTIVATE|SWP_SHOWWINDOW)){
        hide();
        return;
    }
    width_=width;
    height_=height;
}

void GameStatusOverlay::paint(HWND target){
    PAINTSTRUCT paint{};
    HDC dc=BeginPaint(target,&paint);
    RECT client{};
    GetClientRect(target,&client);

    HBRUSH panel=CreateSolidBrush(RGB(234,249,255));
    HPEN border=CreatePen(PS_SOLID,1,RGB(140,196,213));
    FillRect(dc,&client,panel);
    HGDIOBJ old_brush=SelectObject(dc,panel);
    HGDIOBJ old_pen=SelectObject(dc,border);
    const int corner=scale(12,screen_dpi());
    RoundRect(dc,0,0,client.right+1,client.bottom+1,corner,corner);

    SetBkMode(dc,TRANSPARENT);
    SetTextColor(dc,RGB(12,64,99));
    HFONT selected_font=font_?font_:static_cast<HFONT>(GetStockObject(DEFAULT_GUI_FONT));
    HGDIOBJ old_font=SelectObject(dc,selected_font);
    InflateRect(&client,-scale(12,screen_dpi()),0);
    DrawTextW(dc,text_.c_str(),-1,&client,DT_CENTER|DT_VCENTER|DT_SINGLELINE|DT_NOPREFIX);

    SelectObject(dc,old_font);
    SelectObject(dc,old_pen);
    SelectObject(dc,old_brush);
    DeleteObject(border);
    DeleteObject(panel);
    EndPaint(target,&paint);
}

LRESULT CALLBACK GameStatusOverlay::window_proc(HWND target,UINT message,WPARAM wp,LPARAM lp){
    auto* overlay=reinterpret_cast<GameStatusOverlay*>(GetWindowLongPtrW(target,GWLP_USERDATA));
    if(message==WM_NCCREATE){
        const auto* create=reinterpret_cast<const CREATESTRUCTW*>(lp);
        overlay=static_cast<GameStatusOverlay*>(create->lpCreateParams);
        SetWindowLongPtrW(target,GWLP_USERDATA,reinterpret_cast<LONG_PTR>(overlay));
        overlay->window_=target;
    }

    switch(message){
        case WM_NCHITTEST:return HTTRANSPARENT;
        case WM_MOUSEACTIVATE:return MA_NOACTIVATE;
        case WM_ERASEBKGND:return 1;
        case WM_PAINT:
            if(overlay)overlay->paint(target);
            return 0;
        case WM_NCDESTROY:
            if(overlay&&overlay->window_==target)overlay->window_=nullptr;
            SetWindowLongPtrW(target,GWLP_USERDATA,0);
            break;
    }
    return DefWindowProcW(target,message,wp,lp);
}
}
