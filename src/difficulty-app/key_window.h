namespace key_window {
HWND frame=nullptr;
ys8style::Surface s;
Keys draft{};
int capture=-1;
enum { Heading=310,Hint,Reset,Cancel,Save,Label=320,Pick=340 };
using Tone=ys8style::ButtonTone;
void refresh(int n=-1,const wchar_t* message=nullptr){
    capture=n;
    for(int i=0;i<KeyCount;++i){
        s.text(Pick+i,n==i?L"请按键…":draft[i]?key_name(draft[i]).c_str():L"未设置");
        s.button_tone(Pick+i,n==i?Tone::Primary:draft[i]?Tone::On:Tone::Regular);
    }
    s.text(Hint,message?message:n<0?L"点击后按新键。Delete 清除。工坊功能需开启对应开关，快捷面板可直接用。":L"按下新键，或按 Delete 清除。");
    s.tint(s.item(Hint),message?ys8style::Warning:ys8style::Muted);
}
void layout(){
    if(s.laying_out())return;
    s.begin_layout();
    int w=s.width()-32,half=(w-12)/2;
    s.place_id(Heading,22,18,w-12,36);
    s.place_id(Hint,23,60,w-14,25);
    for(int col=0;col<2;++col){
        int x=16+col*(half+12);
        s.panel(x,6,half,428,col==0);
        for(int row=0;row<10;++row){
            int i=col==0?(row<8?row:row==8?18:8):9+row,y=14+row*41;
            if(col==1 && row==9)break;
            s.place_id(Label+i,x+20,y+8,half-150,26);
            s.place_id(Pick+i,x+half-122,y,104,38);
        }
    }
    s.place_id(Reset,16,449,110,38);
    s.place_id(Cancel,w-196,449,94,38);
    s.place_id(Save,w-92,449,108,38);
    s.finish(503);
}
void init(HWND h){
    frame=h;
    s.init(h,92,true);
    s.heading(s.add(L"STATIC",L"快捷键",SS_LEFT,0,0,100,30,Heading),true);
    s.add(L"STATIC",L"",SS_LEFT,0,0,200,24,Hint);
    s.begin_body();
    auto add=[](int id,const wchar_t* t,Tone tone){
        s.add(L"BUTTON",t,WS_TABSTOP|BS_PUSHBUTTON,0,0,100,38,id);
        s.button_tone(id,tone);
    };
    for(int i=0;i<KeyCount;++i){
        s.add(L"STATIC",labels[i],SS_LEFT,0,0,100,24,Label+i);
        add(Pick+i,L"",Tone::Regular);
    }
    add(Reset,L"恢复默认",Tone::Quiet);
    add(Cancel,L"取消",Tone::Regular);
    add(Save,L"保存",Tone::Primary);
    layout();
}
LRESULT CALLBACK proc(HWND h,UINT m,WPARAM w,LPARAM l){
    switch(m){
    case WM_CREATE:init(h);return 0;
    case WM_SIZE:if(frame)layout();return 0;
    case WM_DPICHANGED:{s.change_dpi(HIWORD(w));auto r=reinterpret_cast<RECT*>(l);SetWindowPos(h,nullptr,r->left,r->top,r->right-r->left,r->bottom-r->top,SWP_NOZORDER|SWP_NOACTIVATE);layout();return 0;}
    case WM_VSCROLL:s.scroll(SB_VERT,w);return 0;
    case WM_HSCROLL:s.scroll(SB_HORZ,w);return 0;
    case WM_MOUSEWHEEL:s.wheel(GET_WHEEL_DELTA_WPARAM(w));return 0;
    case WM_DRAWITEM:if(s.draw_item(reinterpret_cast<DRAWITEMSTRUCT*>(l)))return TRUE;break;
    case WM_CTLCOLORSTATIC:case WM_CTLCOLORBTN:return reinterpret_cast<LRESULT>(s.color(m,reinterpret_cast<HDC>(w),reinterpret_cast<HWND>(l)));
    case WM_PAINT:s.paint();return 0;
    case WM_ACTIVATE:if(LOWORD(w)==WA_INACTIVE&&capture>=0)refresh();break;
    case WM_COMMAND:{
        int id=LOWORD(w);
        if(HIWORD(w)!=BN_CLICKED)return 0;
        if(id>=Pick&&id<Pick+KeyCount)refresh(id-Pick);
        if(id==Reset){draft=defaults;refresh();}
        if(id==Cancel||id==IDCANCEL)ShowWindow(h,SW_HIDE);
        if(id==Save){
            if(!write_keys(draft)){refresh(-1,L"保存失败，请检查修改器目录是否可写。");return 0;}
            install_keys(draft);
            last_message=L"快捷键已更新。";
            render(true);
            ShowWindow(h,SW_HIDE);
        }
        return 0;}
    case WM_CLOSE:ShowWindow(h,SW_HIDE);return 0;
    case WM_DESTROY:frame=nullptr;return 0;
    }
    return DefWindowProcW(h,m,w,l);
}
void open(){
    if(!frame){
        WNDCLASSW wc{};
        wc.hInstance=GetModuleHandleW(nullptr);wc.lpfnWndProc=proc;
        wc.lpszClassName=L"Ys8KeysR32";wc.hCursor=LoadCursorW(nullptr,IDC_ARROW);
        if(!RegisterClassW(&wc)&&GetLastError()!=ERROR_CLASS_ALREADY_EXISTS)return;
        int dpi=ui.dpi();
        frame=CreateWindowExW(WS_EX_CONTROLPARENT,wc.lpszClassName,L"伊苏 VIII · 快捷键",
            WS_OVERLAPPEDWINDOW|WS_CLIPCHILDREN|WS_VSCROLL|WS_HSCROLL,CW_USEDEFAULT,CW_USEDEFAULT,
            MulDiv(784,dpi,96),MulDiv(656,dpi,96),window,nullptr,wc.hInstance,nullptr);
    }
    if(!frame)return;
    if(!IsWindowVisible(frame)){draft=bindings;refresh();}
    ShowWindow(frame,smoke_end?SW_SHOWNOACTIVATE:SW_SHOWNORMAL);
    if(!smoke_end)SetForegroundWindow(frame);
}
bool route(MSG& msg){
    if(!frame||!IsWindowVisible(frame))return false;
    if(s.route_wheel(msg))return true;
    if(msg.hwnd!=frame&&!IsChild(frame,msg.hwnd))return false;
    if(msg.message==WM_KEYDOWN||(msg.message==WM_SYSKEYDOWN&&msg.wParam==VK_F10)){
        unsigned k=unsigned(msg.wParam);
        if((msg.lParam&(1LL<<30))&&k!=VK_TAB)return true;
        if(capture>=0){
            if(k==VK_ESCAPE){refresh();return true;}
            if(k==VK_BACK||k==VK_DELETE)k=0;
            auto error=key_error(draft,capture,k);
            if(error.empty()){draft[capture]=k;refresh();}
            else refresh(capture,error.c_str());
            return true;
        }
        if(k==VK_ESCAPE){ShowWindow(frame,SW_HIDE);return true;}
    }
    bool handled=IsDialogMessageW(frame,&msg);
    if(handled&&msg.message==WM_KEYDOWN)s.reveal_focus();
    return handled;
}
}
