#include "../../difficulty-app/native/speed_factor_policy.h"
#include <cmath>
#include <iostream>
#include <limits>

int main() {
    int failures = 0;
    const auto check = [&](bool condition, const char* name) {
        std::cout << (condition ? "PASS " : "FAIL ") << name << '\n';
        if (!condition) ++failures;
    };

    check(ys8speed::valid_speed_factor(5.0f), "accepts requested 5x top speed");
    check(ys8speed::valid_speed_factor(4.0f), "retains existing 4x speed");
    check(ys8speed::valid_speed_factor(1.0f), "accepts normal speed for recovery");
    check(ys8speed::valid_speed_factor(0.5f), "accepts inclusive lower backend limit");
    check(!ys8speed::valid_speed_factor(5.01f), "rejects speeds above the new ceiling");
    check(!ys8speed::valid_speed_factor(0.49f), "rejects speeds below the existing floor");
    check(!ys8speed::valid_speed_factor(std::numeric_limits<float>::infinity()), "rejects infinite speed");
    check(!ys8speed::valid_speed_factor(-std::numeric_limits<float>::infinity()), "rejects negative infinite speed");
    check(!ys8speed::valid_speed_factor(std::numeric_limits<float>::quiet_NaN()), "rejects NaN speed");
    check(ys8speed::kSpeedPresets.size() == 6, "shows six bounded speed presets");
    constexpr float expected[] = {1.25f, 1.5f, 2.0f, 3.0f, 4.0f, 5.0f};
    for (std::size_t i = 0; i < ys8speed::kSpeedPresets.size(); ++i) {
        check(ys8speed::kSpeedPresets[i].factor == expected[i], "keeps preset order and value");
    }
    check(ys8speed::kSpeedPresets.back().factor == 5.0f, "offers 5x as the highest preset");
    return failures == 0 ? 0 : 1;
}
