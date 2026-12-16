#ifndef UNICODE
#define UNICODE
#define _UNICODE
#endif
#include "material_core.h"
#include <commdlg.h>
#include <shellapi.h>
#include <shlobj.h>
#include <array>
#include <string>
#include "../ui-common/native_ui.h"
namespace {
enum Controls {
    Open=101,Path=102,FillAll=103,Save=104,Status=105,Category=106,
    RestockCategory=107,RestockAll=108,Reset=109,DraftSummary=110,
    ItemName=200,Original=300,Quantity=400,ItemState=500,
};
HWND main_window=nullptr,path_label=nullptr,status_label=nullptr;
ys8style::Surface ui;
material::Bytes source;
material::Rows rows{};
std::array<std::wstring,material::ItemCount> draft{};
std::wstring source_path;
std::size_t category=0;
bool rendering=false,smoke=false;
UINT smoke_milliseconds=4000;
int quantity_from(const std::wstring& text){
    if(text.empty()||text.size()>3||text.find_first_not_of(L"0123456789")!=std::wstring::npos)return -1;
    int value=0;
    for(wchar_t digit:text)value=value*10+(digit-L'0');
    return value;
}
void update_summary(){
    if(source.empty()){
        ui.text(DraftSummary,L"打开存档后即可编辑。");
        return;
    }
    unsigned changes=0,invalid=0;
    for(std::size_t i=0;i<draft.size();++i){
        if(!rows[i].editable)continue;
        const int value=quantity_from(draft[i]);
        if(!material::valid_quantity(rows[i],value))++invalid;
        else if(value!=rows[i].quantity)++changes;
    }
    std::wstring text=std::to_wstring(changes)+L" 项数量已调整";
    if(invalid)text+=L" · "+std::to_wstring(invalid)+L" 项输入无效";
    ui.text(DraftSummary,text.c_str());
}
void refresh(){
    const bool loaded=!source.empty();
    for(int id:{Save,FillAll,RestockCategory,RestockAll,Reset})EnableWindow(ui.item(id),loaded);
    SetWindowTextW(path_label,loaded?source_path.c_str():L"请选择 SAVEDATA.DAT。");
    rendering=true;
    for(std::size_t row=0;row<material::MaxCategoryItems;++row){
        const std::size_t index=material::Categories[category].first+row;
        const int offset=static_cast<int>(row);
        const bool visible=index<material::category_end(category);
        for(int id:{ItemName,Original,Quantity,ItemState}){
            const auto control=ui.item(id+offset);
            if(!visible)ui.text(id+offset,L"");
            ShowWindow(control,visible?SW_SHOWNA:SW_HIDE);
        }
        if(!visible)continue;
        const auto& item=rows[index];
        ui.text(ItemName+offset,material::Names[index]);
        ui.text(Original+offset,loaded&&item.editable?std::to_wstring(item.quantity).c_str():L"—");
        ui.text(Quantity+offset,loaded&&item.editable?draft[index].c_str():L"");
        EnableWindow(ui.item(Quantity+offset),loaded&&item.editable);
        ui.text(ItemState+offset,!loaded?L"—":!item.editable?L"仅保留":item.quantity>0?L"已拥有":item.obtained?L"可补回":L"可新增");
    }
    rendering=false;
    update_summary();
}
void restore_draft(){
    for(std::size_t i=0;i<draft.size();++i)draft[i]=std::to_wstring(rows[i].quantity);
    refresh();
}
void restock(bool all,int minimum){
    if(source.empty())return;
    const std::size_t first=all?0:material::Categories[category].first;
    const std::size_t end=all?rows.size():material::category_end(category);
    for(std::size_t i=first;i<end;++i){
        if(!rows[i].editable)continue;
        const int current=quantity_from(draft[i]);
        const int base=material::valid_quantity(rows[i],current)?current:rows[i].quantity;
        draft[i]=std::to_wstring(std::max(base,std::min(minimum,rows[i].edit_limit)));
    }
    refresh();
    SetWindowTextW(status_label,all?L"全部类别已更新。另存后才会生成副本。":L"本类素材已更新。另存后才会生成副本。");
}
bool open_source(const std::wstring& path){
 material::Bytes next;material::Rows next_rows;std::wstring error;
 if(!material::load_file(path,next,error)||!material::parse(next,next_rows,error)){SetWindowTextW(status_label,error.c_str());return false;}
 source=std::move(next);rows=next_rows;source_path=path;restore_draft();
 SetWindowTextW(status_label,L"校验通过。可切换类别、逐项修改或批量补库。");return true;
}
void choose_source(){
 std::array<wchar_t,32768> path{};OPENFILENAMEW o{};o.lStructSize=sizeof o;o.hwndOwner=main_window;o.lpstrFilter=L"伊苏8 存档 (SAVEDATA.DAT)\0*.dat\0所有文件\0*.*\0\0";o.lpstrFile=path.data();o.nMaxFile=static_cast<DWORD>(path.size());o.lpstrTitle=L"只读打开已复制的 SAVEDATA.DAT";o.Flags=OFN_EXPLORER|OFN_FILEMUSTEXIST|OFN_PATHMUSTEXIST|OFN_NOCHANGEDIR;if(GetOpenFileNameW(&o))open_source(path.data());
}
bool get_values(material::Quantities& values){
 for(std::size_t i=0;i<rows.size();i++){
  values[i]=rows[i].quantity;
  if(!rows[i].editable)continue;
  const int value=quantity_from(draft[i]);
  if(!material::valid_quantity(rows[i],value)){
      category=material::item_category(i);
      ui.send(Category,CB_SETCURSEL,category);
      refresh();
      SetFocus(ui.item(Quantity+static_cast<int>(i-material::Categories[category].first)));
      const std::wstring error=std::wstring(material::Names[i])+L"的数量需填写 "+std::to_wstring(rows[i].quantity>0?1:0)+L"–"+std::to_wstring(material::maximum_quantity(rows[i]))+L"。";
      SetWindowTextW(status_label,error.c_str());
      return false;
  }
  values[i]=value;
 }
 return true;
}
void save_copy(){
 if(source.empty())return;
 material::Quantities values{};if(!get_values(values))return;
 material::Bytes edited;std::wstring error;if(!material::edit_copy(source,values,edited,error)){SetWindowTextW(status_label,error.c_str());return;}
 std::array<wchar_t,32768> file{};const wchar_t* name=L"SAVEDATA-素材副本.dat";lstrcpyW(file.data(),name);
 wchar_t documents[MAX_PATH]{};
 SHGetFolderPathW(main_window,CSIDL_PERSONAL,nullptr,SHGFP_TYPE_CURRENT,documents);
 OPENFILENAMEW o{};o.lStructSize=sizeof o;o.hwndOwner=main_window;o.lpstrFilter=L"存档副本 (*.dat)\0*.dat\0\0";o.lpstrFile=file.data();o.nMaxFile=static_cast<DWORD>(file.size());o.lpstrTitle=L"另存为存档副本";o.lpstrInitialDir=*documents?documents:nullptr;o.lpstrDefExt=L"dat";o.Flags=OFN_EXPLORER|OFN_PATHMUSTEXIST|OFN_NOCHANGEDIR;
 if(!GetSaveFileNameW(&o))return;
 if(!material::write_new(file.data(),edited,error)){SetWindowTextW(status_label,error.c_str());MessageBoxW(main_window,error.c_str(),L"未生成副本",MB_OK|MB_ICONWARNING);return;}
 const std::wstring result=L"副本已保存并通过读回校验。\r\n"+std::wstring(file.data());
 SetWindowTextW(status_label,result.c_str());
}
#include "material_layout.h"
LRESULT CALLBACK window_proc(HWND h,UINT m,WPARAM w,LPARAM l){
 switch(m){
 case WM_CREATE:create_ui(h);return 0;
 case WM_SIZE:if(main_window)layout_ui();return 0;
 case WM_VSCROLL:ui.scroll(SB_VERT,w);return 0;
 case WM_HSCROLL:ui.scroll(SB_HORZ,w);return 0;
 case WM_MOUSEWHEEL:ui.wheel(GET_WHEEL_DELTA_WPARAM(w));return 0;
 case WM_DPICHANGED:{ui.change_dpi(HIWORD(w));auto* r=reinterpret_cast<RECT*>(l);SetWindowPos(h,nullptr,r->left,r->top,r->right-r->left,r->bottom-r->top,SWP_NOZORDER|SWP_NOACTIVATE);layout_ui();return 0;}
 case WM_CTLCOLORSTATIC:case WM_CTLCOLOREDIT:case WM_CTLCOLORBTN:return reinterpret_cast<LRESULT>(ui.color(m,reinterpret_cast<HDC>(w),reinterpret_cast<HWND>(l)));
  case WM_DRAWITEM:if(ui.draw_item(reinterpret_cast<DRAWITEMSTRUCT*>(l)))return TRUE;break;
 case WM_PAINT:ui.paint();return 0;
 case WM_COMMAND:{
    const int id=LOWORD(w),notification=HIWORD(w);
    if(id==Category&&notification==CBN_SELCHANGE){
        const LRESULT next=ui.send(Category,CB_GETCURSEL);
        if(next>=0&&static_cast<std::size_t>(next)<material::Categories.size()){
            category=static_cast<std::size_t>(next);
            refresh();
        }
        return 0;
    }
    if(id>=Quantity&&id<Quantity+static_cast<int>(material::MaxCategoryItems)&&notification==EN_CHANGE&&!rendering&&!source.empty()){
        const auto index=material::Categories[category].first+static_cast<std::size_t>(id-Quantity);
        if(index>=material::category_end(category)||!rows[index].editable)return 0;
        wchar_t value[32]{};
        GetWindowTextW(ui.item(id),value,static_cast<int>(std::size(value)));
        draft[index]=value;
        update_summary();
        return 0;
    }
    if(notification==BN_CLICKED){
        switch(id){
            case Open:choose_source();return 0;
            case Save:save_copy();return 0;
            case RestockCategory:restock(false,99);return 0;
            case RestockAll:restock(true,99);return 0;
            case FillAll:restock(true,999);return 0;
            case Reset:restore_draft();SetWindowTextW(status_label,L"已恢复源文件中的数量。");return 0;
        }
    }
    break;
 }
 case WM_TIMER:ui.reveal_focus();if(w==1){KillTimer(h,1);DestroyWindow(h);return 0;}break;
 case WM_CLOSE:DestroyWindow(h);return 0;
 case WM_DESTROY:KillTimer(h,2);PostQuitMessage(0);return 0;
 }
 return DefWindowProcW(h,m,w,l);
}
}
int WINAPI wWinMain(HINSTANCE instance,HINSTANCE,LPWSTR,int show){
 ys8style::enable_dpi();int argc=0;LPWSTR* argv=CommandLineToArgvW(GetCommandLineW(),&argc);std::wstring smoke_source;int test_width=0,test_height=0;
 for(int i=1;argv&&i<argc;++i){const std::wstring arg=argv[i];if(arg==L"--smoke-ui")smoke=true;else if(arg==L"--smoke-seconds"&&i+1<argc){smoke=true;smoke_milliseconds=1000u*UINT(std::clamp(_wtoi(argv[++i]),1,300));}else if(arg==L"--source-copy"&&i+1<argc)smoke_source=argv[++i];else if(arg==L"--qa-ui"&&i+1<argc)ui.qa_path=argv[++i];else if(arg==L"--test-dpi"&&i+1<argc)ui.forced_dpi=_wtoi(argv[++i]);else if(arg==L"--test-client"&&i+2<argc){test_width=_wtoi(argv[++i]);test_height=_wtoi(argv[++i]);}}
 if(argv){LocalFree(argv);}WNDCLASSW c{};c.lpfnWndProc=window_proc;c.hInstance=instance;c.lpszClassName=L"Ys8MaterialCopyEditorR22";c.hCursor=LoadCursorW(nullptr,IDC_ARROW);c.hbrBackground=CreateSolidBrush(ys8style::Background);if(!RegisterClassW(&c))return 2;
 RECT area{};SystemParametersInfoW(SPI_GETWORKAREA,0,&area,0);const DWORD style=WS_OVERLAPPEDWINDOW|WS_VSCROLL|WS_HSCROLL|WS_CLIPCHILDREN;
 HDC screen=GetDC(nullptr);const int dpi=ui.forced_dpi?ui.forced_dpi:GetDeviceCaps(screen,LOGPIXELSX);ReleaseDC(nullptr,screen);const int width=test_width?test_width:std::min(MulDiv(800,dpi,96),int(area.right-area.left)-32),height=test_height?test_height:std::min(MulDiv(800,dpi,96),int(area.bottom-area.top)-40);
 HWND h=CreateWindowExW(WS_EX_CONTROLPARENT,c.lpszClassName,L"伊苏 VIII · 素材副本编辑器",style,CW_USEDEFAULT,CW_USEDEFAULT,width,height,nullptr,nullptr,instance,nullptr);if(!h)return 3;
 if(!smoke_source.empty()){open_source(smoke_source);}ShowWindow(h,smoke?SW_SHOWNOACTIVATE:show);UpdateWindow(h);layout_ui();const bool qa_ok=ui.verify();
 MSG msg{};
 while(GetMessageW(&msg,nullptr,0,0)>0){
    if(ui.route_wheel(msg)||IsDialogMessageW(h,&msg))continue;
    TranslateMessage(&msg);
    DispatchMessageW(&msg);
 }
 DeleteObject(c.hbrBackground);
 return qa_ok?0:4;
}

