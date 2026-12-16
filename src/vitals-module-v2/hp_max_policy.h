#pragma once
#include <cmath>
#include <cstdint>
#include <cstring>
#include <limits>

namespace ys8hpdetail::hpmax {
// Only rounding-mode invariant paths are supported. Exact dyadic fractions
// are now accepted as well as integers; no controller/game MXCSR assumption.
struct Maximum {bool supported=false;float value=0;const char* reason="unsupported HP maximum";};
inline bool accumulate(std::int64_t& sum,std::int32_t value){
    const auto next=sum+std::int64_t(value);
    if(next<std::numeric_limits<std::int32_t>::min()||next>std::numeric_limits<std::int32_t>::max())return false;
    sum=next;return true;
}
inline bool exact_integer(float input,std::int64_t& value){
    std::uint32_t bits=0;std::memcpy(&bits,&input,4);
    // Inspect IEEE bits before any floating comparison: DAZ may otherwise make
    // a runtime subnormal compare equal to zero in the controller process.
    if((bits&0x7f800000u)==0&&(bits&0x007fffffu)!=0)return false;
    constexpr float exact_limit=16777216.f;
    if(!std::isfinite(input)||input<-exact_limit||input>exact_limit||std::trunc(input)!=input)return false;
    value=static_cast<std::int64_t>(input);return true;
}
// A bounded fixed-point proof, not a replacement native floating evaluator.
// Decode IEEE bits into units of 2^-32. Native ADDSS is rounding independent
// only when each intermediate sum is itself exactly representable binary32.
inline bool fixed_input(float input,std::int64_t& value){
    std::uint32_t bits=0;std::memcpy(&bits,&input,4);
    const auto absolute=bits&0x7fffffffu;
    if(!absolute){value=0;return true;}
    const int exponent=int((bits>>23)&255)-127;
    if(exponent<-32||exponent>24||((bits>>23)&255)==255)return false;
    std::uint64_t significand=(bits&0x7fffffu)|0x800000u;
    const int shift=exponent+9;
    if(shift<0){const unsigned discarded=unsigned(-shift);if(significand&((std::uint64_t(1)<<discarded)-1))return false;significand>>=discarded;}
    else significand<<=unsigned(shift);
    constexpr std::uint64_t limit=std::uint64_t(16777216)<<32;
    if(significand>limit)return false;
    value=(bits>>31)?-static_cast<std::int64_t>(significand):static_cast<std::int64_t>(significand);return true;
}
inline bool exact_binary32(std::int64_t value){
    std::uint64_t magnitude=value<0?std::uint64_t(-value):std::uint64_t(value);
    if(!magnitude)return true;
    while((magnitude&1u)==0)magnitude>>=1;
    return magnitude<=0xffffffu;
}
inline Maximum maximum(float base,float temporary,float supplementary,float current,bool enabled,std::int64_t effect_sum){
    std::uint32_t extra_bits=0;std::memcpy(&extra_bits,&supplementary,4);
    if((extra_bits&0x7fffffffu)!=0)return {false,0,"unsupported supplementary HP branch"};
    std::int64_t b=0,t=0;
    if(!fixed_input(base,b)||!fixed_input(temporary,t))return {false,0,"HP maxima outside proven exact binary32 subset"};
    constexpr std::int64_t unit=std::int64_t(1)<<32;
    constexpr std::int64_t exact_limit=16777216*unit;
    auto total=t+b;
    if(total<-exact_limit||total>exact_limit||!exact_binary32(total))return {false,0,"HP base addition is rounding sensitive"};
    if(enabled){
        if(effect_sum<std::numeric_limits<std::int32_t>::min()||effect_sum>std::numeric_limits<std::int32_t>::max())return {false,0,"equipment effect sum overflows int32"};
        // Native multiplies by five, then by two. Refuse overflow rather than
        // emulate modular wrapping on malformed or outlier equipment records.
        const auto times_five=effect_sum*5;
        if(times_five<std::numeric_limits<std::int32_t>::min()||times_five>std::numeric_limits<std::int32_t>::max())return {false,0,"equipment effect multiply by five overflows int32"};
        const auto bonus=times_five*2;
        if(bonus<std::numeric_limits<std::int32_t>::min()||bonus>std::numeric_limits<std::int32_t>::max())return {false,0,"equipment effect multiply by two overflows int32"};
        if(bonus<-16777216||bonus>16777216)return {false,0,"equipment conversion is rounding sensitive"};
        total+=bonus*unit;
        if(total<-exact_limit||total>exact_limit||!exact_binary32(total))return {false,0,"HP equipment addition is rounding sensitive"};
    }
    // Every native add (+0 included), int32 conversion and multiply by one is
    // now exact. The two native player MINSS caps therefore reduce to this cap.
    if(total<=0)return {false,0,"computed HP maximum is nonpositive"};
    const auto capped=total>9999*unit?9999*unit:total;
    const float result=std::ldexp(static_cast<float>(capped),-32);
    if(!std::isfinite(current)||current<1.f||current>result)return {false,0,"current HP is outside computed maximum"};
    return {true,result,""};
}
}
