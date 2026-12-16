#include "refill_hotkeys.h"
#include <iostream>

int main(){
    using namespace ys8ui;
    int failures=0;
    const auto check=[&](bool pass,const char* name){
        std::cout<<(pass?"PASS ":"FAIL ")<<name<<'\n';
        if(!pass)++failures;
    };
    RefillHotkeys keys;
    check(keys.input(RefillHotkeys::Hp,true,false)==RefillAction::None,"background press is ignored");
    keys.scope(true,true,false);
    check(keys.input(RefillHotkeys::Hp,true,false)==RefillAction::None,"held key from the old foreground cannot activate");
    keys.input(RefillHotkeys::Hp,false,false);
    check(keys.input(RefillHotkeys::Hp,true,false)==RefillAction::Hp,"F6 starts one HP refill");
    keys.scope(true,true,false);
    check(keys.input(RefillHotkeys::Hp,true,false)==RefillAction::None,"hold and autorepeat do not refill twice");
    check(keys.input(RefillHotkeys::Sp,true,false)==RefillAction::Sp,"F7 starts one SP refill independently");
    keys.input(RefillHotkeys::Sp,false,false);
    check(keys.input(RefillHotkeys::Sp,true,true)==RefillAction::None,"modified F7 is ignored");
    check(keys.input(RefillHotkeys::Sp,true,false)==RefillAction::None,"releasing a modifier cannot trigger a held F7");
    check(keys.input(0x77,false,false)==RefillAction::None,"an unrelated key does not trigger or rearm the action");
    keys.input(RefillHotkeys::Sp,false,false);
    check(keys.input(RefillHotkeys::Sp,true,false)==RefillAction::Sp,"release then press rearms the shortcut");
    keys.scope(false,true,true);
    check(keys.input(RefillHotkeys::Hp,true,false)==RefillAction::None,"leaving the game disables shortcuts");
    keys.scope(true,false,false);
    check(keys.input(RefillHotkeys::Hp,true,false)==RefillAction::Hp,"a new press after reconnection works");
    RefillHotkeys custom('R',0);
    custom.scope(true,false,false);
    check(custom.input(RefillHotkeys::Hp,true,false)==RefillAction::None,"old refill key ignored");
    check(custom.input('R',true,false)==RefillAction::Hp,"new refill key");
    check(custom.input(0,true,false)==RefillAction::None,"no binding");
    return failures==0?0:1;
}
