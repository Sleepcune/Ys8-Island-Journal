HWND control(const wchar_t* cls,const wchar_t* text,DWORD style,int id){
    return ui.add(cls,text,style,0,0,1,1,id);
}
void layout_ui(){
    if(ui.laying_out())return;
    ui.begin_layout();
    const int w=ui.width(),margin=24,gutter=18,inside=margin+gutter,inner=w-inside*2;
    ui.panel(12,8,w-24,66,true,true);
    ui.place_id(600,inside,16,inner-298,44);
    ui.place_id(Open,w-inside-280,23,132,36);
    ui.place_id(Save,w-inside-138,23,138,36);

    ui.panel(margin,8,w-margin*2,87);
    ui.place_id(602,inside,15,inner,22);
    ui.place(path_label,inside,38,inner,46);

    const int table_y=109,table_h=305;
    ui.panel(margin,table_y,w-margin*2,table_h,true);
    ui.place_id(603,inside,table_y+14,68,26);
    ui.place_id(Category,inside+72,table_y+12,164,285);
    ui.place_id(DraftSummary,inside+252,table_y+16,inner-252,28);
    const int current_x=w-inside-236,edit_x=w-inside-152,state_x=w-inside-58;
    ui.place_id(604,inside,table_y+62,current_x-inside-10,22);
    ui.place_id(605,current_x,table_y+62,64,22);
    ui.place_id(606,edit_x,table_y+62,66,22);
    ui.place_id(607,state_x,table_y+62,58,22);
    for(int row=0;row<static_cast<int>(material::MaxCategoryItems);++row){
        const int y=table_y+90+row*32;
        ui.place_id(ItemName+row,inside,y+4,current_x-inside-10,24);
        ui.place_id(Original+row,current_x,y+4,64,24);
        ui.place_id(Quantity+row,edit_x,y,66,27);
        ui.place_id(ItemState+row,state_x,y+4,58,24);
    }

    const int actions_y=429,button_gap=8,button_w=(inner-button_gap*3)/4;
    ui.panel(margin,actions_y,w-margin*2,66,true);
    const int actions[]={RestockCategory,RestockAll,FillAll,Reset};
    for(int i=0;i<4;++i)ui.place_id(actions[i],inside+(button_w+button_gap)*i,actions_y+15,button_w,35);
    ui.panel(margin,509,w-margin*2,70);
    ui.place(status_label,inside,523,inner,41);
    ui.finish(590);
}
void create_ui(HWND h){
    main_window=h;ui.init(h,78,true);
    ui.heading(control(L"STATIC",L"素材副本编辑器",SS_LEFT,600),true);
    control(L"BUTTON",L"打开副本…",WS_TABSTOP|BS_PUSHBUTTON,Open);
    control(L"BUTTON",L"另存为…",WS_TABSTOP|BS_PUSHBUTTON,Save);
    ui.button_tone(Open,ys8style::ButtonTone::Primary);
    ui.button_tone(Save,ys8style::ButtonTone::On);

    ui.begin_body();
    ui.heading(control(L"STATIC",L"只读源文件",SS_LEFT,602));
    path_label=control(L"EDIT",L"",ES_MULTILINE|ES_READONLY|ES_AUTOVSCROLL|WS_TABSTOP,Path);
    ui.heading(control(L"STATIC",L"分类",SS_LEFT,603));
    HWND category_combo=control(L"COMBOBOX",L"",WS_TABSTOP|CBS_DROPDOWNLIST|WS_VSCROLL,Category);
    for(const auto& category:material::Categories)SendMessageW(category_combo,CB_ADDSTRING,0,reinterpret_cast<LPARAM>(category.name));
    ui.send(Category,CB_SETCURSEL,0);
    control(L"STATIC",L"",SS_LEFT,DraftSummary);
    control(L"STATIC",L"道具名称",SS_LEFT,604);
    control(L"STATIC",L"原数量",SS_LEFT,605);
    control(L"STATIC",L"新数量",SS_LEFT,606);
    control(L"STATIC",L"来源",SS_LEFT,607);
    for(int row=0;row<static_cast<int>(material::MaxCategoryItems);++row){
        control(L"STATIC",L"",SS_LEFT,ItemName+row);
        control(L"STATIC",L"—",SS_LEFT,Original+row);
        HWND field=control(L"EDIT",L"",ES_NUMBER|ES_AUTOHSCROLL|WS_TABSTOP,Quantity+row);
        SendMessageW(field,EM_SETLIMITTEXT,3,0);
        control(L"STATIC",L"—",SS_LEFT,ItemState+row);
    }
    control(L"BUTTON",L"本类补至 99",WS_TABSTOP|BS_PUSHBUTTON,RestockCategory);
    control(L"BUTTON",L"全部补至 99",WS_TABSTOP|BS_PUSHBUTTON,RestockAll);
    control(L"BUTTON",L"全部补满",WS_TABSTOP|BS_PUSHBUTTON,FillAll);
    control(L"BUTTON",L"恢复原数量",WS_TABSTOP|BS_PUSHBUTTON,Reset);
    status_label=control(L"EDIT",L"副本需另存到普通文件夹。",ES_MULTILINE|ES_READONLY|ES_AUTOVSCROLL|WS_VSCROLL|WS_TABSTOP,Status);
    layout_ui();refresh();SetTimer(h,2,50,nullptr);if(smoke)SetTimer(h,1,smoke_milliseconds,nullptr);
}
