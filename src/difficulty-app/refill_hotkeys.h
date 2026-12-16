#pragma once

namespace ys8ui {
enum class RefillAction {None,Hp,Sp};

class RefillHotkeys {
public:
    static constexpr unsigned Hp=0x75,Sp=0x76; // F6 and F7.

    RefillHotkeys(unsigned hp=Hp,unsigned sp=Sp):hp_(hp),sp_(sp){}
    bool active()const{return foreground_;}
    void scope(bool foreground,bool hp_down,bool sp_down){
        if(foreground==foreground_)return;
        foreground_=foreground;
        hp_down_=hp_down;
        sp_down_=sp_down;
    }
    RefillAction input(unsigned key,bool down,bool modified){
        if(!foreground_||!key)return RefillAction::None;
        if(key==hp_)return press(hp_down_,down,modified,RefillAction::Hp);
        if(key==sp_)return press(sp_down_,down,modified,RefillAction::Sp);
        return RefillAction::None;
    }
private:
    unsigned hp_,sp_;
    bool foreground_=false,hp_down_=false,sp_down_=false;

    static RefillAction press(bool& previous,bool down,bool modified,RefillAction action){
        const bool first_press=down&&!previous;
        previous=down;
        return first_press&&!modified?action:RefillAction::None;
    }
};
}
