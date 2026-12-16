#pragma once
#ifndef UNICODE
#define UNICODE
#define _UNICODE
#endif
#ifndef WIN32_LEAN_AND_MEAN
#define WIN32_LEAN_AND_MEAN
#endif
#include <windows.h>
#include <algorithm>
#include <cmath>
#include <cstring>
#include <sstream>
#include <string>
#include <vector>

namespace ys8style {
constexpr COLORREF Background=RGB(219,241,250),Panel=RGB(245,251,255),PanelRaised=RGB(230,245,254),Border=RGB(174,205,221),Ink=RGB(19,53,82),Muted=RGB(64,96,119),Accent=RGB(0,104,163),Good=RGB(0,105,88),Warning=RGB(151,72,12);
enum class ButtonTone {Regular,Primary,Quiet,On};
struct Widget {HWND h=nullptr;RECT logical{};bool fixed=false,decorative=false;int heading=0;COLORREF tint=CLR_INVALID;ButtonTone tone=ButtonTone::Regular;};
struct PanelBox {RECT logical{};bool fixed=false;bool raised=false;};

class Surface {
    HWND root_=nullptr,body_=nullptr,last_focus_=nullptr;bool fixed_=true,laying_out_=false;
    int dpi_=96,header_=120,scroll_=0,hscroll_=0,body_height_=600,canvas_width_=840;
    HWND wheel_target_=nullptr;
    int wheel_remainder_=0;
    bool island_=false;
    HFONT normal_=nullptr,title_=nullptr,strong_=nullptr,metric_=nullptr;
    HBRUSH background_=CreateSolidBrush(Background),panel_=CreateSolidBrush(Panel),raised_=CreateSolidBrush(PanelRaised),edit_=CreateSolidBrush(RGB(250,253,255)),border_=CreateSolidBrush(Border),glass_=nullptr;
    std::vector<Widget> widgets_;std::vector<PanelBox> panels_;
    static constexpr COLORREF Sea=Background,Deck=Panel,Inset=PanelRaised,Edge=Border,Sand=RGB(8,73,121),Foam=RGB(0,112,133);
    static COLORREF blend(COLORREF from,COLORREF to,float fraction){
        const auto channel=[fraction](int low,int high){return int(low+(high-low)*fraction+.5f);};
        return RGB(channel(GetRValue(from),GetRValue(to)),channel(GetGValue(from),GetGValue(to)),channel(GetBValue(from),GetBValue(to)));
    }
    void build_glass(){
        if(glass_)DeleteObject(glass_);
        glass_=nullptr;
        RECT client{};
        GetClientRect(root_,&client);
        const int width=px(canvas_width_),height=std::max(int(client.bottom),px(header_)+px(body_height_));
        if(width<1||height<1||height>32000000/width)return;
        BITMAPINFO info{};
        info.bmiHeader.biSize=sizeof(BITMAPINFOHEADER);
        info.bmiHeader.biWidth=width;
        info.bmiHeader.biHeight=-height;
        info.bmiHeader.biPlanes=1;
        info.bmiHeader.biBitCount=32;
        void* data=nullptr;
        const auto bitmap=CreateDIBSection(nullptr,&info,DIB_RGB_COLORS,&data,nullptr,0);
        if(!bitmap)return;
        auto pixels=static_cast<DWORD*>(data);
        for(int row=0;row<height;++row){
            const float position=float(row)/height;
            const float center=.48f+.48f*std::cos(position*5.2f);
            const auto left=blend(RGB(175,225,253),RGB(171,235,224),position);
            const auto right=blend(RGB(137,222,228),RGB(201,196,251),position);
            for(int column=0;column<width;++column){
                const float across=float(column)/width;
                const float distance=across-center;
                const auto tint=blend(left,right,across);
                pixels[row*width+column]=blend(tint,RGB(251,247,255),.56f/(1.f+distance*distance*21.f));
            }
        }
        const float radius=float(px(17)),scale=96.f/dpi_;
        for(const auto& box:panels_){
            const int offset=box.fixed?0:px(header_);
            const int left=px(box.logical.left),right=px(box.logical.right);
            const int top=px(box.logical.top)+offset,bottom=px(box.logical.bottom)+offset;
            const int padding=px(8);
            for(int row=std::max(0,top-padding);row<std::min(height,bottom+padding);++row){
                const float vertical=float(row-top)/(bottom-top);
                const float dy=std::max(0.f,radius-std::min(row-top,bottom-1-row));
                for(int column=std::max(0,left-padding);column<std::min(width,right+padding);++column){
                    const float dx=std::max(0.f,radius-std::min(column-left,right-1-column));
                    const float distance=(std::sqrt(dx*dx+dy*dy)-radius)*scale;
                    auto& color=pixels[row*width+column];
                    if(distance>0){
                        const float shadow=std::max(0.f,1.f-distance/8.f);
                        color=blend(color,Ink,shadow*shadow*(row>=bottom-1?.14f:.065f));
                    }else{
                        const float opacity=(box.fixed?.27f:box.raised?.59f:.70f)+.13f*(1.f-vertical);
                        color=blend(color,RGB(255,255,255),opacity);
                    }
                    const float edge=std::max(0.f,1.f-std::abs(distance+.4f)*.7f);
                    color=blend(color,RGB(255,255,255),edge);
                    if(box.fixed&&vertical<.55f&&distance<-1.f){
                        const float shine=.55f-vertical;
                        color=blend(color,RGB(255,255,255),shine*shine);
                    }
                }
            }
        }
        for(int index=0;index<width*height;++index){
            const auto color=pixels[index];
            pixels[index]=RGB(GetBValue(color),GetGValue(color),GetRValue(color));
        }
        glass_=CreatePatternBrush(bitmap);
        DeleteObject(bitmap);
    }
    HBRUSH backdrop(HDC dc,bool fixed,int left=0,int top=0){
        if(!glass_)return background_;
        SetBrushOrgEx(dc,-left,-top-(fixed?0:px(header_)),nullptr);
        return glass_;
    }
    static void rule(HDC dc,int x1,int y1,int x2,int y2,COLORREF color,int width=1){
        const auto pen=CreatePen(PS_SOLID,width,color);
        const auto old=SelectObject(dc,pen);
        MoveToEx(dc,x1,y1,nullptr);LineTo(dc,x2,y2);
        SelectObject(dc,old);DeleteObject(pen);
    }
    void charts(HDC dc,const RECT& r){
        const int width=r.right-r.left,height=r.bottom-r.top;
        const int cx=r.right-px(125),cy=r.top+px(59);
        if(width<px(585)||height<px(144))return;
        const int saved=SaveDC(dc);
        IntersectClipRect(dc,r.left+width/2,r.top+px(4),r.right-px(4),r.top+px(99));
        const auto old_brush=SelectObject(dc,GetStockObject(NULL_BRUSH));
        const auto coast=CreatePen(PS_SOLID,px(1),RGB(255,255,255));
        const auto old_pen=SelectObject(dc,coast);
        for(int n:{38,54,70})Ellipse(dc,cx-px(n),cy-px(n),cx+px(n),cy+px(n));
        SelectObject(dc,old_pen);SelectObject(dc,old_brush);DeleteObject(coast);
        for(int i=0;i<5;++i){
            POINT line[45];
            for(int n=0;n<45;++n){
                const double phase=n*.142799666;
                const double a=47+11*std::sin(phase*3+.3)+7*std::cos(phase*5)+i*7;
                line[n]={cx-px(58)+px(int(a*1.75*std::cos(phase))),cy+px(8)+px(int(a*.47*std::sin(phase)+7*std::sin(phase*2)))};
            }
            const auto pen=CreatePen(PS_SOLID,px(1),RGB(111+i*22,194+i*11,207+i*9));
            const auto old=SelectObject(dc,pen);Polyline(dc,line,45);SelectObject(dc,old);DeleteObject(pen);
        }
        rule(dc,cx,cy-px(42),cx,cy+px(36),RGB(97,162,190));
        rule(dc,cx-px(39),cy,cx+px(39),cy,RGB(97,162,190));
        POINT rose[]={{cx,cy-px(27)},{cx+px(6),cy-px(6)},{cx+px(21),cy},{cx+px(6),cy+px(6)},
                      {cx,cy+px(21)},{cx-px(6),cy+px(6)},{cx-px(21),cy},{cx-px(6),cy-px(6)},{cx,cy-px(27)}};
        const auto rose_pen=CreatePen(PS_SOLID,px(1),Sand);
        const auto rose_old=SelectObject(dc,rose_pen);Polyline(dc,rose,9);SelectObject(dc,rose_old);DeleteObject(rose_pen);
        RestoreDC(dc,saved);
    }
    static LRESULT CALLBACK readonly_edit_proc(HWND h,UINT m,WPARAM w,LPARAM l){
        const auto previous=reinterpret_cast<WNDPROC>(GetPropW(h,L"Ys8R13ReadonlyEditProc"));
        if(!previous)return DefWindowProcW(h,m,w,l);
        if(m==WM_NCDESTROY)RemovePropW(h,L"Ys8R13ReadonlyEditProc");
        const LRESULT result=CallWindowProcW(previous,h,m,w,l);
        if(m==WM_GETDLGCODE&&w==VK_TAB)return result&~(DLGC_WANTALLKEYS|DLGC_WANTTAB);
        return result;
    }
    void paint_picker(HWND control,HDC dc){
        RECT area{};
        GetClientRect(control,&area);
        const int saved=SaveDC(dc);
        for(const auto& widget:widgets_)if(widget.h==control){
            FillRect(dc,&area,backdrop(dc,widget.fixed,px(widget.logical.left),px(widget.logical.top)));
            break;
        }
        const bool enabled=IsWindowEnabled(control);
        const bool focused=GetFocus()==control;
        SelectObject(dc,GetStockObject(DC_PEN));
        SelectObject(dc,GetStockObject(DC_BRUSH));
        SetDCPenColor(dc,focused?Accent:Border);
        SetDCBrushColor(dc,enabled?RGB(252,254,255):RGB(238,246,251));
        RoundRect(dc,0,0,area.right,area.bottom,px(16),px(16));
        const int middle=area.bottom/2,arrow=area.right-px(16);
        SetDCPenColor(dc,enabled?Accent:Muted);
        MoveToEx(dc,arrow-px(4),middle-px(2),nullptr);
        LineTo(dc,arrow,middle+px(2));
        LineTo(dc,arrow+px(5),middle-px(3));
        wchar_t label[128]{};
        GetWindowTextW(control,label,static_cast<int>(std::size(label)));
        SetTextColor(dc,enabled?Ink:Muted);
        SetBkMode(dc,TRANSPARENT);
        SelectObject(dc,normal_);
        area.left+=px(10);
        area.right-=px(26);
        DrawTextW(dc,label,-1,&area,DT_SINGLELINE|DT_VCENTER|DT_END_ELLIPSIS|DT_NOPREFIX);
        RestoreDC(dc,saved);
    }
    static LRESULT CALLBACK picker_proc(HWND control,UINT message,WPARAM wp,LPARAM lp){
        auto* surface=reinterpret_cast<Surface*>(GetPropW(control,L"Ys8Picker"));
        const auto previous=reinterpret_cast<WNDPROC>(GetPropW(control,L"Ys8PickerProc"));
        if(surface&&(message==WM_PAINT||message==WM_PRINTCLIENT)){
            PAINTSTRUCT paint{};
            const auto dc=wp?reinterpret_cast<HDC>(wp):BeginPaint(control,&paint);
            surface->paint_picker(control,dc);
            if(!wp)EndPaint(control,&paint);
            return 0;
        }
        if(message==WM_NCDESTROY){
            RemovePropW(control,L"Ys8Picker");
            RemovePropW(control,L"Ys8PickerProc");
        }
        const auto result=CallWindowProcW(previous,control,message,wp,lp);
        if(message==CB_SETCURSEL||message==WM_SETFOCUS||message==WM_KILLFOCUS||message==WM_ENABLE||
           message==WM_KEYDOWN||message==WM_LBUTTONUP||message==WM_CAPTURECHANGED||message==WM_MOUSEWHEEL)
            InvalidateRect(control,nullptr,FALSE);
        return result;
    }
    void paint_box(HDC dc,const PanelBox& box,int y_offset){
        RECT r{px(box.logical.left)-hscroll_,px(box.logical.top)-y_offset,px(box.logical.right)-hscroll_,px(box.logical.bottom)-y_offset};
        if(glass_){
            if(box.fixed)charts(dc,r);
            return;
        }
        FillRect(dc,&r,box.raised?raised_:panel_);FrameRect(dc,&r,border_);
    }
    void paint_body(HDC dc,const RECT& clip){
        FillRect(dc,&clip,backdrop(dc,false,hscroll_,scroll_));
        for(const auto& box:panels_)if(!box.fixed)paint_box(dc,box,scroll_);
    }
    static LRESULT CALLBACK body_proc(HWND h,UINT m,WPARAM w,LPARAM l){
        auto* self=reinterpret_cast<Surface*>(GetPropW(h,L"Ys8Surface"));
        if(m==WM_ERASEBKGND)return 1;
        if(m==WM_PAINT&&self){PAINTSTRUCT ps{};HDC dc=BeginPaint(h,&ps);self->paint_body(dc,ps.rcPaint);EndPaint(h,&ps);return 0;}
        if(m==WM_COMMAND||m==WM_NOTIFY||m==WM_DRAWITEM||m==WM_CTLCOLORSTATIC||m==WM_CTLCOLOREDIT||m==WM_CTLCOLORBTN||m==WM_CTLCOLORLISTBOX)return SendMessageW(GetParent(h),m,w,l);
        return DefWindowProcW(h,m,w,l);
    }
    HFONT make_font(int size,int weight,const wchar_t* family){
        auto make=[&](const wchar_t* name){
            return CreateFontW(-px(size),0,0,0,weight,FALSE,FALSE,FALSE,DEFAULT_CHARSET,
                               OUT_DEFAULT_PRECIS,CLIP_DEFAULT_PRECIS,CLEARTYPE_QUALITY,DEFAULT_PITCH,name);
        };
        HFONT font=make(family);
        HDC dc=GetDC(root_);
        wchar_t actual[LF_FACESIZE]{};
        const auto previous=SelectObject(dc,font);
        GetTextFaceW(dc,LF_FACESIZE,actual);
        SelectObject(dc,previous);
        ReleaseDC(root_,dc);
        if(lstrcmpiW(actual,family)==0)return font;
        DeleteObject(font);
        return make(L"Microsoft YaHei UI");
    }
public:
    int forced_dpi=0;std::wstring qa_path;
    ~Surface(){if(glass_)DeleteObject(glass_);if(normal_)DeleteObject(normal_);if(title_)DeleteObject(title_);if(strong_)DeleteObject(strong_);if(metric_)DeleteObject(metric_);DeleteObject(background_);DeleteObject(panel_);DeleteObject(raised_);DeleteObject(edit_);DeleteObject(border_);}
    int px(int n)const{return MulDiv(n,dpi_,96);}
    int dpi()const{return dpi_;}
    void init(HWND h,int header,bool island=false){
        root_=h;header_=header;HDC dc=GetDC(h);dpi_=forced_dpi?forced_dpi:GetDeviceCaps(dc,LOGPIXELSX);ReleaseDC(h,dc);
        using GetDpi=UINT(WINAPI*)(HWND);auto raw=GetProcAddress(GetModuleHandleW(L"user32.dll"),"GetDpiForWindow");GetDpi get=nullptr;static_assert(sizeof get==sizeof raw);std::memcpy(&get,&raw,sizeof get);if(!forced_dpi&&get)dpi_=int(get(h));
        island_=island;
        if(island_)light_frame(h);
        create_fonts();
    }
    static void light_frame(HWND h){
        const auto dwm=LoadLibraryExW(L"dwmapi.dll",nullptr,LOAD_LIBRARY_SEARCH_SYSTEM32);
        if(!dwm)return;
        using SetAttribute=HRESULT(WINAPI*)(HWND,DWORD,LPCVOID,DWORD);
        const auto raw=GetProcAddress(dwm,"DwmSetWindowAttribute");
        SetAttribute set=nullptr;
        static_assert(sizeof(set)==sizeof(raw));
        std::memcpy(&set,&raw,sizeof(set));
        if(set){
            constexpr DWORD border=34,caption=35,text=36;
            set(h,border,&Edge,sizeof(Edge));set(h,caption,&Sea,sizeof(Sea));set(h,text,&Ink,sizeof(Ink));
        }
        FreeLibrary(dwm);
    }
    void create_fonts(){
        normal_=make_font(15,FW_NORMAL,L"Noto Sans SC");
        title_=make_font(island_?29:23,FW_NORMAL,L"Noto Serif SC SemiBold");
        strong_=make_font(island_?18:16,FW_NORMAL,L"Noto Sans SC Medium");
        metric_=make_font(27,FW_SEMIBOLD,L"Segoe UI Variable Display");
    }
    void begin_body(){
        WNDCLASSW wc{};wc.hInstance=GetModuleHandleW(nullptr);wc.lpfnWndProc=body_proc;wc.lpszClassName=L"Ys8R13ScrollBody";wc.hCursor=LoadCursorW(nullptr,IDC_ARROW);wc.hbrBackground=background_;RegisterClassW(&wc);
        body_=CreateWindowExW(WS_EX_CONTROLPARENT,wc.lpszClassName,L"",WS_CHILD|WS_VISIBLE,0,px(header_),1,1,root_,nullptr,wc.hInstance,nullptr);SetPropW(body_,L"Ys8Surface",reinterpret_cast<HANDLE>(this));fixed_=false;
    }
    void begin_layout(){panels_.clear();if(glass_){DeleteObject(glass_);glass_=nullptr;}}
    void panel(int x,int y,int w,int h,bool raised=false,bool fixed=false){panels_.push_back({{x,y,x+w,y+h},fixed,raised});}
    HWND add(const wchar_t* cls,const wchar_t* text,DWORD style,int x,int y,int w,int h,int id=0){
        const bool edit=lstrcmpW(cls,L"EDIT")==0;
        const bool push_button=lstrcmpW(cls,L"BUTTON")==0&&((style&BS_TYPEMASK)==BS_PUSHBUTTON);
        if(push_button)style=(style&~BS_TYPEMASK)|BS_OWNERDRAW;
        const bool combo=island_&&lstrcmpW(cls,L"COMBOBOX")==0;
        if(combo)style|=CBS_OWNERDRAWFIXED|CBS_HASSTRINGS;
        HWND out=CreateWindowExW(edit&&!island_?WS_EX_CLIENTEDGE:0,cls,text,WS_CHILD|WS_VISIBLE|style,px(x),px(y),px(w),px(h),fixed_?root_:body_,reinterpret_cast<HMENU>(static_cast<INT_PTR>(id)),GetModuleHandleW(nullptr),nullptr);
        if(edit&&(style&ES_READONLY)&&(style&ES_MULTILINE)){
            const auto previous=GetWindowLongPtrW(out,GWLP_WNDPROC);
            if(SetPropW(out,L"Ys8R13ReadonlyEditProc",reinterpret_cast<HANDLE>(previous)))SetWindowLongPtrW(out,GWLP_WNDPROC,reinterpret_cast<LONG_PTR>(readonly_edit_proc));
        }
        SendMessageW(out,WM_SETFONT,reinterpret_cast<WPARAM>(normal_),TRUE);
        if(combo){
            SendMessageW(out,CB_SETITEMHEIGHT,0,px(29));
            SendMessageW(out,CB_SETITEMHEIGHT,static_cast<WPARAM>(-1),px(27));
            const auto previous=GetWindowLongPtrW(out,GWLP_WNDPROC);
            if(SetPropW(out,L"Ys8PickerProc",reinterpret_cast<HANDLE>(previous))&&SetPropW(out,L"Ys8Picker",this))
                SetWindowLongPtrW(out,GWLP_WNDPROC,reinterpret_cast<LONG_PTR>(picker_proc));
        }
        widgets_.push_back({out,{x,y,x+w,y+h},fixed_,(style&BS_TYPEMASK)==BS_GROUPBOX&&lstrcmpW(cls,L"BUTTON")==0});return out;
    }
    bool draw_item(const DRAWITEMSTRUCT* item){
        if(!item||!item->hwndItem)return false;
        if(island_&&item->CtlType==ODT_COMBOBOX){
            auto rect=item->rcItem;
            const auto dc=item->hDC;
            const bool selected=(item->itemState&ODS_SELECTED)!=0;
            const bool enabled=IsWindowEnabled(item->hwndItem)!=FALSE;
            FillRect(dc,&rect,selected?raised_:edit_);
            if(item->itemID!=static_cast<UINT>(-1)){
                wchar_t value[120]{};
                SendMessageW(item->hwndItem,CB_GETLBTEXT,item->itemID,reinterpret_cast<LPARAM>(value));
                rect.left+=px(9);rect.right-=px(3);
                const auto old=SelectObject(dc,normal_);
                SetTextColor(dc,enabled?Ink:Muted);SetBkMode(dc,TRANSPARENT);
                DrawTextW(dc,value,-1,&rect,DT_SINGLELINE|DT_VCENTER|DT_END_ELLIPSIS);
                SelectObject(dc,old);
            }
            if(item->itemState&ODS_FOCUS)DrawFocusRect(dc,&item->rcItem);
            return true;
        }
        if(item->CtlType!=ODT_BUTTON)return false;
        wchar_t text[512]{};GetWindowTextW(item->hwndItem,text,static_cast<int>(std::size(text)));
        const bool enabled=(item->itemState&ODS_DISABLED)==0,pressed=(item->itemState&ODS_SELECTED)!=0;
        HDC dc=item->hDC;RECT r=item->rcItem;InflateRect(&r,-px(1),-px(1));
        auto fill=enabled?(pressed?Border:Panel):PanelRaised;
        auto edge=enabled?Accent:Border;
        auto ink=enabled?Ink:Muted;
        if(island_){
            auto tone=ButtonTone::Regular;
            for(const auto& widget:widgets_)if(widget.h==item->hwndItem){
                tone=widget.tone;
                FillRect(dc,&item->rcItem,backdrop(dc,widget.fixed,px(widget.logical.left),px(widget.logical.top)));
                break;
            }
            fill=enabled?(pressed?RGB(188,228,247):RGB(251,254,255)):RGB(229,239,246);
            edge=enabled?RGB(136,189,215):RGB(205,224,235);
            ink=enabled?Ink:RGB(89,114,131);
            if(enabled&&tone==ButtonTone::Primary){fill=pressed?Sand:Accent;edge=fill;ink=RGB(255,255,255);}
            if(enabled&&tone==ButtonTone::On){fill=pressed?RGB(183,231,223):RGB(204,248,234);edge=Good;ink=Good;}
            if(enabled&&tone==ButtonTone::Quiet&&!pressed){fill=Deck;ink=Muted;}
        }
        HBRUSH brush=CreateSolidBrush(fill);HBRUSH old_brush=reinterpret_cast<HBRUSH>(SelectObject(dc,brush));HPEN pen=CreatePen(PS_SOLID,px(1),edge);HPEN old_pen=reinterpret_cast<HPEN>(SelectObject(dc,pen));
        RoundRect(dc,r.left,r.top,r.right,r.bottom,px(18),px(18));SelectObject(dc,old_pen);SelectObject(dc,old_brush);DeleteObject(pen);DeleteObject(brush);
        if(enabled&&!pressed)rule(dc,r.left+px(8),r.top+px(1),r.right-px(8),r.top+px(1),blend(fill,RGB(255,255,255),.6f));
        SetBkMode(dc,TRANSPARENT);SetTextColor(dc,ink);HFONT font=reinterpret_cast<HFONT>(SendMessageW(item->hwndItem,WM_GETFONT,0,0));HGDIOBJ old_font=font?SelectObject(dc,font):nullptr;DrawTextW(dc,text,-1,&r,DT_CENTER|DT_VCENTER|DT_SINGLELINE|DT_END_ELLIPSIS);if(old_font)SelectObject(dc,old_font);
        if((item->itemState&ODS_FOCUS)&&enabled){RECT focus=r;InflateRect(&focus,-px(4),-px(4));DrawFocusRect(dc,&focus);}return true;
    }
    void heading(HWND h,bool title=false){for(auto& w:widgets_)if(w.h==h)w.heading=title?2:1;SendMessageW(h,WM_SETFONT,reinterpret_cast<WPARAM>(title?title_:strong_),TRUE);}
    void metric(HWND h){for(auto& w:widgets_)if(w.h==h)w.heading=3;SendMessageW(h,WM_SETFONT,reinterpret_cast<WPARAM>(metric_),TRUE);}
    void tint(HWND h,COLORREF color){for(auto& w:widgets_)if(w.h==h&&w.tint!=color){w.tint=color;InvalidateRect(h,nullptr,TRUE);break;}}
    void button_tone(int id,ButtonTone tone){const auto h=item(id);for(auto& w:widgets_)if(w.h==h&&w.tone!=tone){w.tone=tone;InvalidateRect(h,nullptr,TRUE);break;}}
    void caption(HWND h,const std::wstring& value){
        const int size=GetWindowTextLengthW(h);
        if(size==static_cast<int>(value.size())){
            std::wstring old(size+1,L'\0');
            GetWindowTextW(h,old.data(),size+1);old.resize(size);
            if(old==value)return;
        }
        SetWindowTextW(h,value.c_str());
    }
    HWND item(int id)const{for(const auto& w:widgets_)if(GetDlgCtrlID(w.h)==id)return w.h;return nullptr;}
    LRESULT send(int id,UINT m,WPARAM w=0,LPARAM l=0){return SendMessageW(item(id),m,w,l);}
    void text(int id,const wchar_t* s){caption(item(id),s);}
    int width()const{RECT r{};GetClientRect(root_,&r);return std::max(620,MulDiv(r.right,96,dpi_));}
    void place(HWND h,int x,int y,int w,int height){for(auto& widget:widgets_)if(widget.h==h){widget.logical={x,y,x+w,y+height};return;}}
    void place_id(int id,int x,int y,int w,int height){place(item(id),x,y,w,height);}
    void finish(int body_height){
        if(laying_out_)return;
        laying_out_=true;body_height_=body_height;canvas_width_=width();RECT client{};GetClientRect(root_,&client);
        if(island_&&!glass_)build_glass();
        const int page=std::max(1,int(client.bottom)-px(header_));
        const UINT mask=SIF_RANGE|SIF_PAGE|SIF_POS|(island_?0:SIF_DISABLENOSCROLL);
        SCROLLINFO vertical{sizeof(SCROLLINFO),mask,0,std::max(0,px(body_height_)-1),UINT(page),scroll_,0};SetScrollInfo(root_,SB_VERT,&vertical,TRUE);vertical.fMask=SIF_POS;GetScrollInfo(root_,SB_VERT,&vertical);scroll_=vertical.nPos;
        SCROLLINFO horizontal{sizeof(SCROLLINFO),mask,0,px(island_?620:canvas_width_)-1,UINT(std::max(1,int(client.right))),hscroll_,0};SetScrollInfo(root_,SB_HORZ,&horizontal,TRUE);horizontal.fMask=SIF_POS;GetScrollInfo(root_,SB_HORZ,&horizontal);hscroll_=horizontal.nPos;
        RECT sized{};GetClientRect(root_,&sized);
        MoveWindow(body_,0,px(header_),sized.right,std::max(1,int(sized.bottom)-px(header_)),TRUE);
        for(const auto& widget:widgets_){const auto& r=widget.logical;MoveWindow(widget.h,px(r.left)-hscroll_,px(r.top)-(widget.fixed?0:scroll_),px(r.right-r.left),px(r.bottom-r.top),TRUE);}
        RedrawWindow(root_,nullptr,nullptr,RDW_INVALIDATE|RDW_ERASE|RDW_ALLCHILDREN);laying_out_=false;
        if(island_&&(sized.right!=client.right||sized.bottom!=client.bottom))PostMessageW(root_,WM_SIZE,SIZE_RESTORED,MAKELPARAM(sized.right,sized.bottom));
    }
    bool laying_out()const{return laying_out_;}
    void scroll_to(int position){
        SCROLLINFO info{sizeof(SCROLLINFO),SIF_ALL,0,0,0,0,0};
        if(!GetScrollInfo(root_,SB_VERT,&info))return;
        const int limit=std::max(0,info.nMax+1-int(info.nPage));
        position=std::clamp(position,0,limit);
        if(position==scroll_)return;
        last_focus_=GetFocus();
        scroll_=position;
        SetScrollPos(root_,SB_VERT,scroll_,TRUE);
        auto batch=BeginDeferWindowPos(static_cast<int>(widgets_.size()));
        for(const auto& widget:widgets_){
            if(widget.fixed||!batch)continue;
            batch=DeferWindowPos(batch,widget.h,nullptr,px(widget.logical.left)-hscroll_,
                px(widget.logical.top)-scroll_,0,0,SWP_NOSIZE|SWP_NOZORDER|SWP_NOACTIVATE|SWP_NOREDRAW);
        }
        if(!batch||!EndDeferWindowPos(batch)){finish(body_height_);return;}
        RedrawWindow(body_,nullptr,nullptr,RDW_INVALIDATE|RDW_ALLCHILDREN);
    }
    void scroll(UINT bar,WPARAM wp){
        SCROLLINFO info{sizeof(SCROLLINFO),SIF_ALL,0,0,0,0,0};
        GetScrollInfo(root_,int(bar),&info);
        int pos=info.nPos;
        switch(LOWORD(wp)){
        case SB_LINEUP:pos-=px(32);break;
        case SB_LINEDOWN:pos+=px(32);break;
        case SB_PAGEUP:pos-=int(info.nPage);break;
        case SB_PAGEDOWN:pos+=int(info.nPage);break;
        case SB_THUMBPOSITION:case SB_THUMBTRACK:pos=info.nTrackPos;break;
        case SB_TOP:pos=0;break;
        case SB_BOTTOM:pos=info.nMax;break;
        default:return;
        }
        if(bar==SB_VERT){scroll_to(pos);return;}
        hscroll_=std::max(0,pos);
        finish(body_height_);
    }
    void wheel(short delta,HWND target=nullptr){
        if(!delta)return;
        UINT lines=3;
        SystemParametersInfoW(SPI_GETWHEELSCROLLLINES,0,&lines,0);
        if(!lines)return;
        SCROLLINFO info{sizeof(SCROLLINFO),SIF_ALL,0,0,0,0,0};
        wchar_t kind[20]{};
        if(target)GetClassNameW(target,kind,static_cast<int>(std::size(kind)));
        const bool list=lstrcmpiW(kind,L"LISTBOX")==0;
        const bool edit=lstrcmpiW(kind,L"EDIT")==0;
        const bool inner=(list||edit)&&GetScrollInfo(target,SB_VERT,&info)&&info.nPage&&
            (delta>0?info.nPos>info.nMin:info.nPos+int(info.nPage)<=info.nMax);
        if(!inner){
            target=root_;
            if(!GetScrollInfo(root_,SB_VERT,&info))return;
        }
        if(wheel_target_!=target){wheel_remainder_=0;wheel_target_=target;}
        const int unit=inner?1:px(32);
        const int page=std::max(1,int(info.nPage));
        const int amount=lines==WHEEL_PAGESCROLL?page:std::min(page,int(std::min(lines,100u))*unit);
        const auto total=wheel_remainder_-static_cast<long long>(delta)*amount;
        const int distance=static_cast<int>(total/WHEEL_DELTA);
        wheel_remainder_=int(total%WHEEL_DELTA);
        if(!distance)return;
        if(!inner)scroll_to(scroll_+distance);
        else if(list)SendMessageW(target,LB_SETTOPINDEX,std::clamp(info.nPos+distance,0,std::max(0,info.nMax-page+1)),0);
        else SendMessageW(target,EM_LINESCROLL,0,distance);
    }
    bool route_wheel(const MSG& message){
        if(message.message!=WM_MOUSEWHEEL||!root_)return false;
        const POINT point{short(LOWORD(message.lParam)),short(HIWORD(message.lParam))};
        const HWND target=WindowFromPoint(point);
        if(target!=root_&&!IsChild(root_,target))return false;
        const HWND focus=GetFocus();
        wchar_t kind[20]{};
        if(focus&&GetClassNameW(focus,kind,static_cast<int>(std::size(kind)))&&
           lstrcmpiW(kind,L"COMBOBOX")==0&&SendMessageW(focus,CB_GETDROPPEDSTATE,0,0))return false;
        wheel(GET_WHEEL_DELTA_WPARAM(message.wParam),target);
        return true;
    }
    void reveal_focus(){HWND focus=GetFocus();if(focus==last_focus_)return;last_focus_=focus;for(const auto& widget:widgets_)if(widget.h==focus){RECT r{};GetClientRect(body_,&r);const int top=px(widget.logical.top),bottom=px(widget.logical.bottom),left=px(widget.logical.left),right=px(widget.logical.right);if(!widget.fixed){if(top<scroll_)scroll_=top;else if(bottom>scroll_+r.bottom)scroll_=std::max(0,bottom-int(r.bottom));}if(left<hscroll_)hscroll_=left;else if(right>hscroll_+r.right)hscroll_=std::max(0,right-int(r.right));finish(body_height_);break;}}
    HBRUSH color(UINT message,HDC dc,HWND child){
        SetTextColor(dc,Ink);SetBkMode(dc,TRANSPARENT);
        if(island_){
            wchar_t kind[16]{};
            GetClassNameW(child,kind,static_cast<int>(std::size(kind)));
            if(message==WM_CTLCOLOREDIT||message==WM_CTLCOLORLISTBOX||lstrcmpW(kind,L"EDIT")==0){
                SetBkColor(dc,RGB(250,253,255));return edit_;
            }
            for(const auto& widget:widgets_)if(widget.h==child){
                if(widget.tint!=CLR_INVALID)SetTextColor(dc,widget.tint);
                else if(widget.heading==2)SetTextColor(dc,Sand);
                else if(widget.heading==3)SetTextColor(dc,Foam);
                if(glass_){
                    RECT bounds{};
                    GetClientRect(child,&bounds);
                    FillRect(dc,&bounds,backdrop(dc,widget.fixed,px(widget.logical.left),px(widget.logical.top)));
                    return static_cast<HBRUSH>(GetStockObject(NULL_BRUSH));
                }
                for(auto p=panels_.rbegin();p!=panels_.rend();++p){
                    const auto& r=p->logical;
                    if(widget.fixed==p->fixed&&widget.logical.left>=r.left&&widget.logical.right<=r.right&&widget.logical.top>=r.top&&widget.logical.bottom<=r.bottom){
                        SetBkColor(dc,p->raised?Inset:Deck);
                        return p->raised?raised_:panel_;
                    }
                }
                break;
            }
            SetBkColor(dc,Sea);return background_;
        }
        if(message==WM_CTLCOLOREDIT){SetTextColor(dc,Ink);SetBkColor(dc,Panel);return edit_;}
        const auto f=reinterpret_cast<HFONT>(SendMessageW(child,WM_GETFONT,0,0));if(f==title_||f==strong_)SetTextColor(dc,Accent);
        SetBkColor(dc,Background);return background_;
    }
    void paint(){PAINTSTRUCT ps{};HDC dc=BeginPaint(root_,&ps);FillRect(dc,&ps.rcPaint,backdrop(dc,true,hscroll_));for(const auto& box:panels_)if(box.fixed)paint_box(dc,box,0);EndPaint(root_,&ps);}
    void change_dpi(int dpi){
        if(forced_dpi)return;
        dpi_=dpi;DeleteObject(normal_);DeleteObject(title_);DeleteObject(strong_);DeleteObject(metric_);create_fonts();
        for(const auto& w:widgets_){
            SendMessageW(w.h,WM_SETFONT,reinterpret_cast<WPARAM>(w.heading==3?metric_:w.heading==2?title_:w.heading==1?strong_:normal_),TRUE);
            if(!island_)continue;
            wchar_t kind[16]{};GetClassNameW(w.h,kind,static_cast<int>(std::size(kind)));
            if(lstrcmpW(kind,L"COMBOBOX")==0){SendMessageW(w.h,CB_SETITEMHEIGHT,0,px(29));SendMessageW(w.h,CB_SETITEMHEIGHT,static_cast<WPARAM>(-1),px(27));}
        }
    }
    // Geometry/text evidence from the actual native controls. This is not a
    // screenshot and cannot substitute for visual inspection by CUA.
    bool verify(){
        if(qa_path.empty())return true;
        std::ostringstream out;int failures=0;out<<"{\"dpi\":"<<dpi_<<",\"canvas_width\":"<<canvas_width_<<",\"body_height\":"<<body_height_<<",\"controller_pid\":"<<GetCurrentProcessId()<<",\"controls\":[";
        bool first=true;for(const auto& widget:widgets_){if(!first)out<<',';first=false;const auto& r=widget.logical;const bool bounds=r.left>=0&&r.top>=0&&r.right<=canvas_width_&&r.bottom<=(widget.fixed?header_:body_height_);bool fits=true;
            wchar_t cls[40]{},text[32768]{};GetClassNameW(widget.h,cls,40);GetWindowTextW(widget.h,text,32768);const bool caption=lstrcmpW(cls,L"STATIC")==0||(lstrcmpW(cls,L"BUTTON")==0&&!widget.decorative);
            if(caption){HDC dc=GetDC(widget.h);auto old=SelectObject(dc,reinterpret_cast<HFONT>(SendMessageW(widget.h,WM_GETFONT,0,0)));const bool button=lstrcmpW(cls,L"BUTTON")==0;const auto type=GetWindowLongPtrW(widget.h,GWL_STYLE)&BS_TYPEMASK;const int padding=button?px(type==BS_AUTOCHECKBOX?24:16):0;RECT measured{0,0,std::max(1,px(r.right-r.left)-padding),0};DrawTextW(dc,text,-1,&measured,DT_CALCRECT|DT_WORDBREAK|DT_NOPREFIX);fits=measured.bottom<=px(r.bottom-r.top)-(button?px(8):0)&&measured.right<=px(r.right-r.left)-padding;SelectObject(dc,old);ReleaseDC(widget.h,dc);}
            if(!bounds||!fits)++failures;
            RECT actual{};GetWindowRect(widget.h,&actual);out<<"{\"id\":"<<GetDlgCtrlID(widget.h)<<",\"fixed\":"<<widget.fixed<<",\"bounds_ok\":"<<bounds<<",\"static_text_fits\":"<<fits<<",\"enabled\":"<<bool(IsWindowEnabled(widget.h))<<",\"tabstop\":"<<bool(GetWindowLongPtrW(widget.h,GWL_STYLE)&WS_TABSTOP)<<",\"decorative\":"<<widget.decorative<<",\"x\":"<<r.left<<",\"y\":"<<r.top<<",\"w\":"<<r.right-r.left<<",\"h\":"<<r.bottom-r.top<<",\"actual_w\":"<<actual.right-actual.left<<",\"actual_h\":"<<actual.bottom-actual.top<<'}';}
        out<<"],\"overlaps\":[";first=true;for(std::size_t i=0;i<widgets_.size();++i)for(std::size_t j=i+1;j<widgets_.size();++j){const auto& a=widgets_[i];const auto& b=widgets_[j];if(a.decorative||b.decorative||a.fixed!=b.fixed)continue;RECT ra{},rb{},overlap{};GetWindowRect(a.h,&ra);GetWindowRect(b.h,&rb);if(IntersectRect(&overlap,&ra,&rb)){if(!first)out<<',';first=false;++failures;out<<'['<<GetDlgCtrlID(a.h)<<','<<GetDlgCtrlID(b.h)<<']';}}
        out<<"],\"enabled_tab_order\":[";HWND current=GetNextDlgTabItem(root_,nullptr,FALSE),start=current;first=true;for(unsigned n=0;current&&n<widgets_.size()+2;++n){if(!first)out<<',';first=false;out<<GetDlgCtrlID(current);current=GetNextDlgTabItem(root_,current,FALSE);if(current==start)break;}out<<"],\"failures\":"<<failures<<",\"screenshot\":false}\n";
        auto text=out.str();HANDLE f=CreateFileW(qa_path.c_str(),GENERIC_WRITE,FILE_SHARE_READ,nullptr,CREATE_NEW,FILE_ATTRIBUTE_NORMAL,nullptr);if(f==INVALID_HANDLE_VALUE)return false;DWORD n=0;bool ok=WriteFile(f,text.data(),DWORD(text.size()),&n,nullptr)&&n==text.size();CloseHandle(f);return ok&&failures==0;
    }
};
inline void enable_dpi(){using SetAwareness=BOOL(WINAPI*)(HANDLE);auto raw=GetProcAddress(GetModuleHandleW(L"user32.dll"),"SetProcessDpiAwarenessContext");SetAwareness f=nullptr;static_assert(sizeof f==sizeof raw);std::memcpy(&f,&raw,sizeof f);if(f)f(reinterpret_cast<HANDLE>(static_cast<INT_PTR>(-4)));else SetProcessDPIAware();}
}



