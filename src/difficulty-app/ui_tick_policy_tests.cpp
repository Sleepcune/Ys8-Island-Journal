#include "ui_tick_policy.h"
#include <iostream>

int main() {
    int passed = 0;
    int failed = 0;
    const auto check = [&](bool value, const char* name) {
        if (value) {
            ++passed;
        } else {
            std::cerr << "FAIL: " << name << "\n";
            ++failed;
        }
    };

    check(ys8ui::should_render(1000, 900, false),
          "passive paint runs after the coalescing interval");
    check(!ys8ui::should_render(950, 900, false),
          "passive paint is coalesced inside the interval");
    check(ys8ui::should_render(950, 900, true),
          "explicit command paint bypasses the interval");
    check(ys8ui::should_render(50, 900, false),
          "clock regression does not suppress a pending paint");
    check(!ys8ui::should_auto_refresh_resources(),
          "timer never starts a thread-freezing resource snapshot");

    std::cout << "SUMMARY passed=" << passed << " failed=" << failed << "\n";
    return failed == 0 ? 0 : 1;
}
