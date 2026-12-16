#pragma once
#include <array>
#include <cmath>
#include <cstdint>

namespace ys8hpdetail::ailments {
// Native Cure's six standard CONDTIME entries (poison, paralysis, burn,
// freeze, bleeding and darkness). Higher entries include beneficial effects.
constexpr std::uint64_t duration_offset=0xa60;
constexpr float expiry_duration=0.0001f;
using Timers=std::array<float,6>;

inline bool expedite(Timers& timers,unsigned& shortened){
    shortened=0;
    for(const float timer:timers)if(!std::isfinite(timer)||timer<0.f)return false;
    for(auto& timer:timers){
        if(timer<=expiry_duration)continue;
        timer=expiry_duration;
        ++shortened;
    }
    return true;
}
}
