// Included inside the UI owner namespace.
enum LayoutId {
    HeroTitle=2000,ConnectionLabel=2002,ResourceTitle=2004,HpLabel,SpLabel,HpValue,SpValue,
    CombatTitle=2010,TakenLabel,SpeedDetail=2015,XpTitle=2017,XpDetail,
    LogContent=2023,FishingTitle
};

HWND label(int id,const wchar_t* text,bool heading=false,COLORREF color=CLR_INVALID){
    const auto h=ui.add(L"STATIC",text,SS_LEFT|SS_NOPREFIX,0,0,100,24,id);
    if(heading)ui.heading(h);
    if(color!=CLR_INVALID)ui.tint(h,color);
    return h;
}
HWND button(int id,const wchar_t* text,ys8style::ButtonTone tone=ys8style::ButtonTone::Regular){
    const auto h=ui.add(L"BUTTON",text,WS_TABSTOP|BS_PUSHBUTTON,0,0,100,34,id);
    ui.button_tone(id,tone);
    return h;
}
HWND picker(int id,std::initializer_list<const wchar_t*> items){
    const auto h=ui.add(L"COMBOBOX",L"",WS_TABSTOP|CBS_DROPDOWNLIST,0,0,100,178,id);
    for(const auto* item:items)SendMessageW(h,CB_ADDSTRING,0,reinterpret_cast<LPARAM>(item));
    SendMessageW(h,CB_SETCURSEL,0,0);
    return h;
}
struct Card {
    int x,y,w;
    void at(int id,int left,int top,int width,int height)const{ui.place_id(id,x+left,y+top,width,height);}
    void heading(int id)const{at(id,18,16,w-36,28);}
};
void layout_ui(){
    if(ui.laying_out())return;
    ui.begin_layout();
    const int width=ui.width(),margin=16,gap=14;
    const int content=width-2*margin;
    const bool columns=width>=850;
    const int half=(content-gap)/2;
    const int left_width=columns?half:content;
    const int right_width=columns?content-half-gap:content;
    const int right_x=columns?margin+half+gap:margin;

    const Card hero{margin,12,content};
    ui.panel(hero.x,hero.y,hero.w,80,false,true);
    hero.at(HeroTitle,20,16,180,46);
    hero.at(ConnectionLabel,203,31,content-504,23);
    hero.at(ContinueGame,content-300,22,88,36);
    hero.at(Connect,content-204,22,82,36);
    hero.at(Disconnect,content-114,22,96,36);

    constexpr int row_height=232;
    const Card resource{margin,8,left_width};
    const Card combat{right_x,columns?8:resource.y+row_height+gap,right_width};
    ui.panel(resource.x,resource.y,resource.w,row_height,true);
    ui.panel(combat.x,combat.y,combat.w,row_height);
    const int rwidth=(resource.w-48)/2;
    resource.at(ResourceTitle,18,16,resource.w-222,28);
    resource.at(RefillPopup,resource.w-191,14,102,30);
    resource.at(Refresh,resource.w-80,14,62,30);
    resource.at(HpLabel,18,54,rwidth,22);
    resource.at(SpLabel,30+rwidth,54,rwidth,22);
    resource.at(HpValue,18,78,rwidth,40);
    resource.at(SpValue,30+rwidth,78,rwidth,40);
    resource.at(RefillHp,18,129,rwidth,38);
    resource.at(RefillSp,30+rwidth,129,rwidth,38);
    resource.at(RefillExtra,18,177,rwidth,36);
    resource.at(ClearAilments,30+rwidth,177,rwidth,36);

    const int cwidth=(combat.w-48)/2;
    combat.heading(CombatTitle);
    combat.at(LockHp,18,53,cwidth,38);
    combat.at(LockSp,30+cwidth,53,cwidth,38);
    combat.at(TakenLabel,18,101,cwidth,21);
    combat.at(DealtLabel,30+cwidth,101,cwidth,21);
    combat.at(Taken,18,126,cwidth,180);
    combat.at(Dealt,30+cwidth,126,cwidth,180);
    const int short_button=(combat.w-56)/3;
    combat.at(Assist,18,177,short_button,36);
    combat.at(DoubleLock,28+short_button,177,short_button,36);
    combat.at(VitalsOff,38+2*short_button,177,short_button,36);

    const Card pace{margin,combat.y+row_height+gap,left_width};
    const Card rewards{right_x,columns?pace.y:pace.y+114+gap,right_width};
    ui.panel(pace.x,pace.y,pace.w,114);
    ui.panel(rewards.x,rewards.y,rewards.w,114);
    pace.at(SpeedTitle,18,16,180,28);
    rewards.at(XpTitle,18,16,126,28);
    pace.at(SpeedDetail,200,20,pace.w-218,23);
    rewards.at(XpDetail,148,20,rewards.w-166,23);
    const int pace_picker=(pace.w-52)/3;
    pace.at(Speed,18,59,pace_picker,152);
    pace.at(Start,26+pace_picker,57,pace_picker,36);
    pace.at(Normal,34+2*pace_picker,57,pace_picker,36);
    const int xp_width=(rewards.w-48)/2;
    rewards.at(XpMultiplier,18,59,xp_width,152);
    rewards.at(XpOff,rewards.w-xp_width-18,57,xp_width,36);

    const Card tools{margin,rewards.y+114+gap,left_width};
    const int tools_height=113;
    const Card fishing{right_x,columns?tools.y:tools.y+tools_height+gap,right_width};
    ui.panel(tools.x,tools.y,tools.w,tools_height,true);
    ui.panel(fishing.x,fishing.y,fishing.w,tools_height);
    const int tw=(tools.w-52)/3,fw=(fishing.w-52)/3;
    int slot=0;
    for(int id:{CharacterEditor,EquipmentEditor,OpenInventory,Workshop,MaterialEditor,KeySettings}){
        tools.at(id,18+(slot%3)*(tw+8),15+(slot/3)*45,tw,38);
        ++slot;
    }
    fishing.at(JourneyHub,18,15,fw,38);
    fishing.at(MapHub,26+fw,15,fw,38);
    fishing.at(TrialHub,34+2*fw,15,fw,38);
    fishing.at(CombatHub,18,60,fw,38);
    fishing.at(AutoReel,26+fw,60,fw*2+8,38);
    const Card status{margin,fishing.y+tools_height+gap,content};
    status.at(LogContent,2,0,status.w-4,44);
    ui.finish(status.y+55);
}
void create_ui(HWND h){
    using ys8style::ButtonTone;
    window=h;ui.init(h,98,true);
    ui.heading(label(HeroTitle,L"伊苏 VIII"),true);
    connection=label(ConnectionLabel,L"",false,ys8style::Muted);
    button(ContinueGame,L"继续游戏",ButtonTone::Primary);
    button(Connect,L"连接");
    button(Disconnect,L"断开还原",ButtonTone::Quiet);
    ui.begin_body();
    label(ResourceTitle,L"状态恢复",true);
    button(RefillPopup,L"提示 · 关",ButtonTone::Quiet);
    button(Refresh,L"刷新",ButtonTone::Quiet);
    label(HpLabel,L"生命  HP",false,ys8style::Muted);
    label(SpLabel,L"共享  SP",false,ys8style::Muted);
    hp_value=label(HpValue,L"—");ui.metric(hp_value);
    sp_value=label(SpValue,L"—");ui.metric(sp_value);
    button(RefillHp,L"回血",ButtonTone::Primary);
    button(RefillSp,L"回 SP");
    button(RefillExtra,L"补满 EX");
    button(ClearAilments,L"解除异常");

    label(CombatTitle,L"战斗设置",true);
    button(LockHp,L"锁血  ·  关");button(LockSp,L"锁 SP  ·  关");
    label(TakenLabel,L"承伤比例",false,ys8style::Muted);
    label(DealtLabel,L"输出倍率",false,ys8style::Muted);
    taken_combo=picker(Taken,{L"100%",L"75%",L"50%",L"25%"});
    dealt_combo=picker(Dealt,{L"1 倍",L"2 倍",L"3 倍",L"5 倍",L"10 倍",L"一击秒杀"});
    button(Assist,L"轻松战斗",ButtonTone::Quiet);
    button(DoubleLock,L"双锁",ButtonTone::Quiet);
    button(VitalsOff,L"还原战斗",ButtonTone::Quiet);

    label(SpeedTitle,L"游戏速度",true);
    mode=ui.add(L"STATIC",L"",SS_RIGHT,0,0,100,24,SpeedDetail);
    combo=picker(Speed,{});
    for(const auto& preset:ys8speed::kSpeedPresets)SendMessageW(combo,CB_ADDSTRING,0,reinterpret_cast<LPARAM>(preset.label));
    SendMessageW(combo,CB_SETCURSEL,2,0);
    button(Start,L"加速");button(Normal,L"恢复原速",ButtonTone::Quiet);

    label(XpTitle,L"经验倍率",true);
    xp_detail=ui.add(L"STATIC",L"",SS_RIGHT,0,0,100,24,XpDetail);
    xp_combo=picker(XpMultiplier,{L"1 倍",L"2 倍",L"3 倍",L"5 倍",L"10 倍"});
    button(XpOff,L"还原",ButtonTone::Quiet);

    button(OpenInventory,L"实时背包");
    button(CharacterEditor,L"人物技能",ButtonTone::Primary);
    button(EquipmentEditor,L"装备属性");
    button(KeySettings,L"快捷键");
    button(MaterialEditor,L"存档副本");
    button(Workshop,L"物品生成");
    button(JourneyHub,L"难度与成就",ButtonTone::Primary);
    button(MapHub,L"地图传送");
    button(TrialHub,L"海岛试炼");
    button(CombatHub,L"战斗辅助");
    button(AutoReel,L"轻松收线  ·  关");
    error_box=ui.add(L"EDIT",L"",ES_MULTILINE|ES_READONLY|ES_AUTOVSCROLL|WS_TABSTOP,0,0,100,44,LogContent);
    layout_ui();
    SetTimer(h,1,100,nullptr);
    poll_status();
    render(true);
}
