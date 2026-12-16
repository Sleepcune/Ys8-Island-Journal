#pragma once
#include <array>
#include <cstddef>

namespace ys8speed {
struct SpeedPreset {
    float factor;
    const wchar_t* label;
};

inline constexpr std::array<SpeedPreset, 6> kSpeedPresets{{
    {1.25f, L"1.25 倍"},
    {1.5f, L"1.5 倍"},
    {2.0f, L"2 倍（默认）"},
    {3.0f, L"3 倍"},
    {4.0f, L"4 倍"},
    {5.0f, L"5 倍"},
}};

constexpr bool valid_speed_factor(float factor) {
    return factor >= 0.5f && factor <= 5.0f;
}
}
