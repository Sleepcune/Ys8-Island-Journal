// Included in the trainer's owner namespace after its connection operations.
class InventoryWindow {
    enum : int { Search=610,Rows=611,Quantity=612,Apply=613,Reload=614,Message=615,
                 Heading=616,Subtitle=617,SearchLabel=618,QuantityLabel=619,
                 Category=620,Held=621,Plus10=622,Plus100=623,Max=624,Batch=625,Undo=626,Summary=627,
                 NameHeader=628,GroupHeader=629,CountHeader=630,StatusHeader=631 };
    HWND window_=nullptr;
    ys8style::Surface surface_;
    ys8hpdetail::InventorySnapshot snapshot_;
    bool updating_=false;
    std::vector<std::size_t> matches_;
    material::Quantities undo_{};
    bool held_only_=false;

    bool editable(std::size_t index)const{
        const auto& item=snapshot_.items[index];
        return snapshot_&&item.obtained&&item.quantity>0;
    }
    int limit(std::size_t index)const{
        return ys8hpdetail::inventory_limit(index,snapshot_.items[index].quantity);
    }
    bool can_fill(std::size_t index)const{
        return editable(index)&&snapshot_.items[index].quantity<limit(index);
    }
    static std::wstring_view keywords(int id){
        switch(id){
        case 530:return L"库鲁的果实 库鲁果 克鲁果实 庫魯果實 cruberry";
        case 535:return L"库鲁的丰果 成熟库鲁果 库鲁丰实 ripe";
        case 531:case 536:return L"椰果 椰子果实 coconut";
        case 532:case 537:return L"芒果 mango";
        case 533:case 538:return L"龙树的果实 龙树之果";
        case 500:case 501:case 508:case 509:return L"回血 恢复药 hp";
        case 503:case 504:case 505:return L"复活药";
        case 506:case 507:return L"ex";
        case 523:return L"力之灵药 力之灵药水 str";
        case 524:return L"守之灵药 防御力 def";
        case 525:return L"命之灵药 生命值 hp";
        case 526:return L"鬼神的灵香 sp";
        case 527:return L"升级 等级 修验者的秘药";
        case 628:return L"钓饵 bait";
        default:return {};
        }
    }

    std::wstring input(int id)const{
        const auto control=surface_.item(id);
        const int size=GetWindowTextLengthW(control);
        std::wstring value(size+1,L'\0');
        GetWindowTextW(control,value.data(),size+1);
        value.resize(size);
        return value;
    }
    int selected(){
        const auto row=surface_.send(Rows,LB_GETCURSEL);
        return row>=0&&static_cast<std::size_t>(row)<matches_.size()?static_cast<int>(matches_[row]):-1;
    }
    void set_row(){
        const auto index=selected();
        const bool enabled=index>=0&&editable(index);
        EnableWindow(surface_.item(Quantity),enabled);
        EnableWindow(surface_.item(Apply),enabled);
        for(int button:{Plus10,Plus100,Max})EnableWindow(surface_.item(button),enabled&&can_fill(index));
        surface_.text(Quantity,enabled?std::to_wstring(snapshot_.items[index].quantity).c_str():L"");
        surface_.text(Max,enabled?(L"补满 "+std::to_wstring(limit(index))).c_str():L"补满");
    }
    void show_rows(int keep=-1){
        auto query=input(Search);
        const auto first=query.find_first_not_of(L" \t");
        if(first==std::wstring::npos)query.clear();
        else query=query.substr(first,query.find_last_not_of(L" \t")-first+1);
        if(!query.empty())CharLowerBuffW(query.data(),static_cast<DWORD>(query.size()));
        if(query==L"ripe cruberry"||query==L"成熟库鲁果实")query=L"535";
        const int category=static_cast<int>(surface_.send(Category,CB_GETCURSEL))-1;
        const int previous_top=keep>=0?int(surface_.send(Rows,LB_GETTOPINDEX)):0;
        updating_=true;
        surface_.send(Rows,WM_SETREDRAW,FALSE);
        surface_.send(Rows,LB_RESETCONTENT);
        matches_.clear();
        int select=-1;
        if(snapshot_)for(std::size_t i=0;i<snapshot_.items.size();++i){
            const std::wstring_view name=material::Names[i];
            const std::wstring_view group=material::Categories[material::item_category(i)].name;
            if(category>=0&&category!=int(material::item_category(i)))continue;
            if(held_only_&&!editable(i))continue;
            const auto id=material::Ids[i];
            if(name.find(query)==name.npos&&group.find(query)==group.npos&&
               keywords(id).find(query)==name.npos&&std::to_wstring(id)!=query)continue;
            const auto& item=snapshot_.items[i];
            const wchar_t* state=item.quantity?(item.obtained?L"可编辑":L"只读"):L"未持有";
            const std::wstring row=std::wstring(name)+L"\t"+std::wstring(group)+L"\t"+std::to_wstring(item.quantity)+L"\t"+state;
            if(surface_.send(Rows,LB_ADDSTRING,0,reinterpret_cast<LPARAM>(row.c_str()))<0)continue;
            if(static_cast<int>(i)==keep)select=static_cast<int>(matches_.size());
            matches_.push_back(i);
        }
        if(select>=0){
            surface_.send(Rows,LB_SETCURSEL,select);
            surface_.send(Rows,LB_SETTOPINDEX,previous_top);
        }
        surface_.send(Rows,WM_SETREDRAW,TRUE);
        InvalidateRect(surface_.item(Rows),nullptr,TRUE);
        updating_=false;
        const auto fill_count=std::count_if(matches_.begin(),matches_.end(),[&](auto index){return can_fill(index);});
        const auto available=std::count_if(matches_.begin(),matches_.end(),[&](auto index){return editable(index);});
        surface_.caption(surface_.item(Summary),L"共 "+std::to_wstring(matches_.size())+L" 项   ·   可编辑 "+std::to_wstring(available)+L" 项");
        surface_.caption(surface_.item(Batch),L"补满当前列表  ("+std::to_wstring(fill_count)+L")");
        EnableWindow(surface_.item(Batch),fill_count>0);
        EnableWindow(surface_.item(Undo),snapshot_&&std::any_of(undo_.begin(),undo_.end(),[](int amount){return amount>0;}));
        set_row();
    }
    void set_message(const std::wstring& message){surface_.caption(surface_.item(Message),message);}
    void refresh(){
        const int keep=selected();
        undo_={};
        snapshot_={};
        if(!connected()||!ensure_resources()){
            show_rows();
            set_message(connected()?last_message:L"请先连接游戏。");
            return;
        }
        const auto result=hp_session.read_inventory(snapshot_);
        show_rows(keep);
        set_message(result.ok?L"快捷按钮直接修改数量。刷新或关闭窗口后，撤销记录会清空。":explain(result));
        poll_status();
        render(true);
    }
    void commit(const material::Quantities& amounts,std::wstring message,bool undo=false){
        if(!connected()||!ensure_resources()){invalidate();set_message(last_message);return;}
        const int keep=selected();
        ys8hpdetail::InventorySnapshot updated;
        const auto result=hp_session.set_inventory_quantities(snapshot_,amounts,updated);
        undo_={};
        if(result.ok){
            if(!undo){
                for(std::size_t index=0;index<amounts.size();++index){
                    if(!amounts[index]||amounts[index]==snapshot_.items[index].quantity)continue;
                    const int previous=snapshot_.items[index].quantity;
                    if(previous>ys8hpdetail::inventory_limit(index,amounts[index])){
                        undo_={};
                        message+=L" 原数量超过上限，此次无法撤销。";
                        break;
                    }
                    undo_[index]=previous;
                }
            }
            snapshot_=updated;
            show_rows(keep);
            set_message(message);
        }else{
            invalidate();
            set_message(explain(result));
        }
        poll_status();
        render(true);
    }
    void restock(){
        material::Quantities amounts{};
        int count=0;
        for(auto index:matches_)if(can_fill(index)){
            amounts[index]=limit(index);
            ++count;
        }
        if(count)commit(amounts,L"已补满列表中的 "+std::to_wstring(count)+L" 项道具。");
    }
    void apply(int command){
        const int index=selected();
        if(index<0||!editable(index)||!connected()){
            set_message(L"请刷新并选择一项已持有道具。");
            return;
        }
        const int current=snapshot_.items[index].quantity;
        int amount=limit(index);
        if(command==Apply){
            const auto entry=input(Quantity);
            if(entry.empty()||entry.size()>3||entry.find_first_not_of(L"0123456789")!=std::wstring::npos){
                set_message(L"请输入正整数数量。");
                return;
            }
            amount=std::stoi(entry);
            if(amount<1||amount>limit(index)){
                set_message(L"可填写 1–"+std::to_wstring(limit(index))+L"。");
                return;
            }
        }else if(command!=Max){
            amount=std::min(amount,current+(command==Plus10?10:100));
        }
        if(current==amount){set_message(L"当前已是该数量。");return;}
        material::Quantities amounts{};
        amounts[index]=amount;
        commit(amounts,std::wstring(material::Names[index])+L"已设为 "+std::to_wstring(amount)+L"。");
    }
    void draw_row(const DRAWITEMSTRUCT& row){
        if(row.itemID>=matches_.size())return;
        const auto index=matches_[row.itemID];
        const auto& item=snapshot_.items[index];
        const bool highlight=row.itemState&ODS_SELECTED;
        const auto dc=row.hDC;
        const int saved=SaveDC(dc);
        SetDCBrushColor(dc,highlight?RGB(196,235,251):row.itemID%2?RGB(241,249,253):RGB(250,253,255));
        FillRect(dc,&row.rcItem,static_cast<HBRUSH>(GetStockObject(DC_BRUSH)));
        SetBkMode(dc,TRANSPARENT);
        auto column=[&](int start,int end,const std::wstring& text,COLORREF color,UINT align=DT_LEFT){
            auto area=row.rcItem;
            const auto width=area.right-area.left;
            area.right=area.left+width*end/100;
            area.left+=width*start/100;
            SetTextColor(dc,color);
            DrawTextW(dc,text.c_str(),-1,&area,DT_SINGLELINE|DT_VCENTER|DT_END_ELLIPSIS|align);
        };
        column(2,10,std::to_wstring(material::Ids[index]),ys8style::Muted);
        column(10,35,material::Names[index],ys8style::Ink);
        column(35,55,material::Categories[material::item_category(index)].name,ys8style::Muted);
        column(55,77,std::to_wstring(item.quantity)+L"  /  "+std::to_wstring(limit(index)),ys8style::Ink,DT_RIGHT);
        column(80,97,item.quantity?(item.obtained?L"可编辑":L"只读"):L"未持有",editable(index)?ys8style::Good:ys8style::Muted,DT_RIGHT);
        if(row.itemState&ODS_FOCUS)DrawFocusRect(dc,&row.rcItem);
        RestoreDC(dc,saved);
    }
    void layout(){
        if(surface_.laying_out())return;
        const int width=surface_.width();
        surface_.begin_layout();
        surface_.panel(16,10,width-32,64,false,true);
        surface_.place_id(Heading,31,19,180,44);
        surface_.place_id(Subtitle,214,33,width-246,23);
        surface_.panel(16,6,width-32,363,true);
        surface_.place_id(SearchLabel,32,20,42,24);
        surface_.place_id(Search,76,18,width-474,26);
        surface_.place_id(Category,width-386,17,123,290);
        surface_.place_id(Held,width-252,15,106,32);
        surface_.place_id(Reload,width-136,15,102,32);
        const int columns=width-64;
        surface_.place_id(NameHeader,32+columns*2/100,60,130,23);
        surface_.place_id(GroupHeader,32+columns*35/100,60,80,23);
        surface_.place_id(CountHeader,32+columns*77/100-115,60,115,23);
        surface_.place_id(StatusHeader,32+columns*97/100-75,60,75,23);
        surface_.place_id(Rows,32,87,width-64,224);
        surface_.send(Rows,LB_SETITEMHEIGHT,0,surface_.px(28));
        surface_.place_id(Summary,34,328,width-365,24);
        surface_.place_id(Batch,width-306,320,158,36);
        surface_.place_id(Undo,width-139,320,107,36);
        surface_.panel(16,381,width-32,115);
        surface_.place_id(QuantityLabel,32,404,55,23);
        surface_.place_id(Quantity,90,401,75,26);
        surface_.place_id(Apply,175,395,100,36);
        surface_.place_id(Plus10,width-300,395,70,36);
        surface_.place_id(Plus100,width-222,395,74,36);
        surface_.place_id(Max,width-140,395,108,36);
        surface_.place_id(Message,32,442,width-64,42);
        surface_.finish(510);
    }
    void create(HWND view){
        window_=view;
        surface_.init(view,80,true);
        auto add=[&](const wchar_t* cls,const wchar_t* caption,DWORD style,int id){
            return surface_.add(cls,caption,style,0,0,1,1,id);
        };
        surface_.heading(add(L"STATIC",L"实时背包",SS_LEFT,Heading),true);
        const auto subtitle=std::to_wstring(material::ItemCount)+L" 项  ·  仅可修改已持有道具";
        surface_.tint(add(L"STATIC",subtitle.c_str(),SS_LEFT,Subtitle),ys8style::Muted);
        surface_.begin_body();
        add(L"STATIC",L"查找",SS_LEFT,SearchLabel);
        add(L"EDIT",L"",WS_TABSTOP|ES_AUTOHSCROLL,Search);
        add(L"COMBOBOX",L"",WS_TABSTOP|WS_VSCROLL|CBS_DROPDOWNLIST,Category);
        surface_.send(Category,CB_ADDSTRING,0,reinterpret_cast<LPARAM>(L"全部分类"));
        for(const auto& group:material::Categories)surface_.send(Category,CB_ADDSTRING,0,reinterpret_cast<LPARAM>(group.name));
        surface_.send(Category,CB_SETCURSEL,0);
        add(L"BUTTON",L"仅可编辑",WS_TABSTOP|BS_PUSHBUTTON,Held);
        add(L"BUTTON",L"刷新",WS_TABSTOP|BS_PUSHBUTTON,Reload);
        surface_.tint(add(L"STATIC",L"编号     道具",SS_LEFT,NameHeader),ys8style::Muted);
        surface_.tint(add(L"STATIC",L"分类",SS_LEFT,GroupHeader),ys8style::Muted);
        surface_.tint(add(L"STATIC",L"持有量  /  上限",SS_RIGHT,CountHeader),ys8style::Muted);
        surface_.tint(add(L"STATIC",L"状态",SS_RIGHT,StatusHeader),ys8style::Muted);
        add(L"LISTBOX",L"",WS_TABSTOP|WS_VSCROLL|LBS_HASSTRINGS|LBS_OWNERDRAWFIXED|LBS_NOTIFY|LBS_NOINTEGRALHEIGHT,Rows);
        surface_.tint(add(L"STATIC",L"",SS_LEFT,Summary),ys8style::Muted);
        add(L"BUTTON",L"补满当前列表",WS_TABSTOP|BS_PUSHBUTTON,Batch);
        add(L"BUTTON",L"撤销上次",WS_TABSTOP|BS_PUSHBUTTON,Undo);
        add(L"STATIC",L"新数量",SS_LEFT,QuantityLabel);
        add(L"EDIT",L"",WS_TABSTOP|ES_NUMBER|ES_AUTOHSCROLL,Quantity);
        add(L"BUTTON",L"应用",WS_TABSTOP|BS_PUSHBUTTON,Apply);
        surface_.button_tone(Apply,ys8style::ButtonTone::Primary);
        add(L"BUTTON",L"+10",WS_TABSTOP|BS_PUSHBUTTON,Plus10);
        add(L"BUTTON",L"+100",WS_TABSTOP|BS_PUSHBUTTON,Plus100);
        add(L"BUTTON",L"补满",WS_TABSTOP|BS_PUSHBUTTON,Max);
        add(L"EDIT",L"",WS_TABSTOP|WS_VSCROLL|ES_MULTILINE|ES_READONLY|ES_AUTOVSCROLL,Message);
        surface_.send(Search,EM_SETLIMITTEXT,64);
        surface_.send(Quantity,EM_SETLIMITTEXT,3);
        set_row();
        layout();
    }
    static LRESULT CALLBACK proc(HWND h,UINT message,WPARAM wp,LPARAM lp){
        auto* self=reinterpret_cast<InventoryWindow*>(GetWindowLongPtrW(h,GWLP_USERDATA));
        if(message==WM_NCCREATE){
            self=static_cast<InventoryWindow*>(reinterpret_cast<CREATESTRUCTW*>(lp)->lpCreateParams);
            SetWindowLongPtrW(h,GWLP_USERDATA,reinterpret_cast<LONG_PTR>(self));
        }
        if(!self)return DefWindowProcW(h,message,wp,lp);
        auto& ui=self->surface_;
        try{switch(message){
        case WM_CREATE:self->create(h);return 0;
        case WM_SIZE:if(self->window_)self->layout();return 0;
        case WM_DPICHANGED:{
            ui.change_dpi(HIWORD(wp));
            const auto* rect=reinterpret_cast<const RECT*>(lp);
            SetWindowPos(h,nullptr,rect->left,rect->top,rect->right-rect->left,rect->bottom-rect->top,SWP_NOZORDER|SWP_NOACTIVATE);
            self->layout();return 0;
        }
        case WM_VSCROLL:ui.scroll(SB_VERT,wp);return 0;
        case WM_HSCROLL:ui.scroll(SB_HORZ,wp);return 0;
        case WM_MOUSEWHEEL:ui.wheel(GET_WHEEL_DELTA_WPARAM(wp));return 0;
        case WM_DRAWITEM:
            if(wp==Rows){self->draw_row(*reinterpret_cast<DRAWITEMSTRUCT*>(lp));return TRUE;}
            if(ui.draw_item(reinterpret_cast<DRAWITEMSTRUCT*>(lp)))return TRUE;
            break;
        case WM_CTLCOLORLISTBOX:case WM_CTLCOLORSTATIC:case WM_CTLCOLOREDIT:case WM_CTLCOLORBTN:
            return reinterpret_cast<LRESULT>(ui.color(message,reinterpret_cast<HDC>(wp),reinterpret_cast<HWND>(lp)));
        case WM_PAINT:ui.paint();return 0;
        case WM_COMMAND:
            if(self->updating_)return 0;
            switch(LOWORD(wp)){
            case Reload:if(HIWORD(wp)==BN_CLICKED)self->refresh();break;
            case Apply:case Plus10:case Plus100:case Max:
                if(HIWORD(wp)==BN_CLICKED)self->apply(LOWORD(wp));
                break;
            case Held:
                self->held_only_=!self->held_only_;
                ui.button_tone(Held,self->held_only_?ys8style::ButtonTone::On:ys8style::ButtonTone::Regular);
                ui.text(Held,self->held_only_?L"✓ 仅可编辑":L"仅可编辑");
                self->show_rows();
                break;
            case Category:if(HIWORD(wp)==CBN_SELCHANGE)self->show_rows();break;
            case Batch:if(HIWORD(wp)==BN_CLICKED)self->restock();break;
            case Undo:if(HIWORD(wp)==BN_CLICKED&&IsWindowEnabled(ui.item(Undo)))self->commit(self->undo_,L"已撤销上次修改。",true);break;
            case Search:if(HIWORD(wp)==EN_CHANGE)self->show_rows();break;
            case Rows:if(HIWORD(wp)==LBN_SELCHANGE)self->set_row();break;
            }
            return 0;
        case WM_CLOSE:ShowWindow(h,SW_HIDE);self->invalidate();return 0;
        case WM_DESTROY:self->window_=nullptr;return 0;
        }}catch(const std::exception& error){self->set_message(L"背包操作未完成。\r\n"+wide(error.what()));return message==WM_CREATE?-1:0;}
        return DefWindowProcW(h,message,wp,lp);
    }
public:
    void invalidate(){
        snapshot_={};
        undo_={};
        if(!window_)return;
        show_rows();
        set_message(L"背包读数已清除。连接游戏后可刷新。");
    }
    void open(HWND owner,bool activate=true){
        if(!window_){
            WNDCLASSW cls{};
            cls.hInstance=GetModuleHandleW(nullptr);cls.lpfnWndProc=proc;
            cls.lpszClassName=L"Ys8LiveInventoryR32";cls.hCursor=LoadCursorW(nullptr,IDC_ARROW);
            if(!RegisterClassW(&cls)&&GetLastError()!=ERROR_CLASS_ALREADY_EXISTS)return;
            const int dpi=ui.dpi();
            window_=CreateWindowExW(WS_EX_CONTROLPARENT,cls.lpszClassName,L"伊苏 VIII · 实时背包",
                WS_OVERLAPPEDWINDOW|WS_CLIPCHILDREN|WS_VSCROLL|WS_HSCROLL,CW_USEDEFAULT,CW_USEDEFAULT,
                MulDiv(742,dpi,96),MulDiv(670,dpi,96),owner,nullptr,cls.hInstance,this);
        }
        if(!window_)return;
        ShowWindow(window_,activate?SW_SHOWNORMAL:SW_SHOWNOACTIVATE);
        if(activate)SetForegroundWindow(window_);
        refresh();
    }
    bool route(MSG& msg){
        if(!window_||!IsWindowVisible(window_))return false;
        if(surface_.route_wheel(msg))return true;
        if(msg.message==WM_KEYDOWN&&msg.wParam==VK_RETURN&&msg.hwnd==surface_.item(Quantity)){
            SendMessageW(window_,WM_COMMAND,Apply,0);
            return true;
        }
        const bool handled=IsDialogMessageW(window_,&msg);
        if(handled&&msg.message==WM_KEYDOWN)surface_.reveal_focus();
        return handled;
    }
};
