#pragma once

constexpr int KeyCount=26;
using Keys=std::array<unsigned,KeyCount>;
constexpr Keys defaults{VK_CONTROL,VK_F6,VK_F7,0,0,0,0,0,VK_F2,VK_F3,VK_F5,VK_F8,VK_F9,VK_F10,VK_F11,VK_SPACE,0,0,VK_F4};
constexpr int actions[]{0,RefillHp,RefillSp,RefillExtra,ClearAilments,LockHp,LockSp,AutoReel};
constexpr const wchar_t* labels[]{L"加速 / 原速",L"回血",L"回 SP",L"补满 EX",L"解除异常",L"锁血",L"锁 SP",L"轻松收线",L"快捷面板",L"对话回看",L"试炼记胜 / Shift 记败",L"连续闪避",L"记录位置",L"返回标记",L"地图选点 / 跨图",L"空中再跳",L"切换自动闪避",L"切换自动格挡",L"一击秒杀",L"下一宝箱",L"停用辅助",L"方案一",L"方案二",L"方案三",L"方案四",L"返回上一步"};
Keys bindings=defaults;
std::wstring key_name(unsigned k){
    if(k==VK_CONTROL)return L"Ctrl";
    if(k>=VK_F1&&k<=VK_F12)return L"F"+std::to_wstring(k-VK_F1+1);
    if(k>=VK_NUMPAD0&&k<=VK_NUMPAD9)return L"Num "+std::to_wstring(k-VK_NUMPAD0);
    if((k>='A'&&k<='Z')||(k>='0'&&k<='9'))return std::wstring(1,wchar_t(k));
    return k==VK_SPACE?L"空格":L"";
}
std::wstring key_error(const Keys& keys,int n,unsigned k){
    if(!k)return {};
    if(k==VK_CONTROL&&n!=0)return L"Ctrl 仅用于加速，请换一个键。";
    if(key_name(k).empty())return L"支持字母、数字、小键盘数字、空格和 F1 至 F12。";
    for(int i=0;i<KeyCount;++i)if(i!=n&&keys[i]==k)return key_name(k)+L" 已用于「"+labels[i]+L"」，请先解除绑定。";
    return {};
}
std::filesystem::path key_file(){
    wchar_t module[32768]{};
    if(!GetModuleFileNameW(nullptr,module,32768))return {};
    return std::filesystem::path(module).parent_path()/L"hotkeys.txt";
}
Keys read_keys(){
    std::ifstream in(key_file());
    Keys keys{};
    for(int i=0;i<8;++i)if(!(in>>keys[i])||!key_error(keys,i,keys[i]).empty())return defaults;
    if((in>>std::ws).eof()){
        for(int i=8;i<KeyCount;i++)if(key_error(keys,i,defaults[i]).empty())keys[i]=defaults[i];
        return keys;
    }
    for(int i=8;i<18;i++)if(!(in>>keys[i])||!key_error(keys,i,keys[i]).empty())return defaults;
    if((in>>std::ws).eof()){
        if(key_error(keys,18,defaults[18]).empty())keys[18]=defaults[18];
        return keys;
    }
    if(!(in>>keys[18])||!key_error(keys,18,keys[18]).empty())return defaults;
    if((in>>std::ws).eof())return keys;
    for(int i=19;i<KeyCount;i++){
        if(i==25&&(in>>std::ws).eof())return keys;
        if(!(in>>keys[i])||!key_error(keys,i,keys[i]).empty())return defaults;
    }
    return (in>>std::ws).eof()?keys:defaults;
}
[[maybe_unused]] bool write_keys(const Keys& keys){
    auto file=key_file();
    if(file.empty())return false;
    auto tmp=file;
    tmp+=L"."+std::to_wstring(GetCurrentProcessId())+L".tmp";
    std::ofstream out(tmp);
    if(!out)return false;
    for(auto k:keys)out<<k<<'\n';
    out.close();
    if(out&&MoveFileExW(tmp.c_str(),file.c_str(),MOVEFILE_REPLACE_EXISTING|MOVEFILE_WRITE_THROUGH))return true;
    DeleteFileW(tmp.c_str());
    return false;
}
std::wstring keyed(const wchar_t* label,int i){
    return bindings[i]?std::wstring(label)+L"   "+key_name(bindings[i]):label;
}
void extra_key(unsigned key){
    if(!key||!connected()||!game_foreground())return;
    if(key==bindings[18]){
        if(IsWindowEnabled(dealt_combo))SendMessageW(window,WM_COMMAND,OneHit,0);
        return;
    }
    if(key==bindings[8])return; // In-process WPF panel owns F2.
    for(int i=3;i<8;++i)if(key==bindings[i]&&IsWindowEnabled(ui.item(actions[i]))){
        SendMessageW(window,WM_COMMAND,actions[i],0);
        break;
    }
}
void install_keys(Keys keys){
    bindings=keys;
    ctrl_keys.bind(keys[0]);
    refill_keys=ys8ui::RefillHotkeys(keys[1],keys[2]);
    if(refill_worker.active())refill_worker.start(window,connected_pid,hp_session,keys[1],keys[2]);
}
