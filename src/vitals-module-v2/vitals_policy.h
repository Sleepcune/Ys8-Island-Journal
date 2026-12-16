#pragma once
#include <cmath>
namespace ys8vitals {
struct Options { bool lock_hp=false,lock_sp=false; float damage_taken=1.f,damage_dealt=1.f; };
inline bool valid_options(const Options& o) { return !o.lock_sp&&(o.damage_taken==1.f||o.damage_taken==.75f||o.damage_taken==.5f||o.damage_taken==.25f)&&(o.damage_dealt==1.f||o.damage_dealt==2.f||o.damage_dealt==3.f||o.damage_dealt==5.f||o.damage_dealt==10.f||o.damage_dealt==-1.f); }
inline bool valid_sp_options(const Options& o) { return !o.lock_hp&&o.damage_taken==1.f&&o.damage_dealt==1.f; }
inline float hp_delta(float delta,bool eligible,const Options& o) {
    if(!eligible||!valid_options(o)||!std::isfinite(delta)||delta>=0.f||delta < -100000000.f)return delta;
    return o.lock_hp?0.f:delta*o.damage_taken;
}
}
