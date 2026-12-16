#include <iostream>

#include "resource_refresh_policy.h"

int main() {
    int passed = 0;
    int failed = 0;
    auto check = [&](bool value, const char* name) {
        if (value) {
            ++passed;
        } else {
            std::cerr << "FAIL: " << name << "\n";
            ++failed;
        }
    };

    check(!ys8ui::should_auto_refresh_resources(true, false, false, 2000, 1000, 1000),
          "passive connection does not poll before the HP module is mounted");
    check(ys8ui::should_auto_refresh_resources(true, true, false, 2000, 1000, 1000),
          "mounted HP module may refresh while the game is in the background");
    check(!ys8ui::should_auto_refresh_resources(true, true, true, 2000, 1000, 1000),
          "game foreground never triggers automatic refresh");
    check(!ys8ui::should_auto_refresh_resources(false, true, false, 2000, 1000, 1000),
          "disconnected refresh is rejected");
    check(!ys8ui::should_auto_refresh_resources(true, true, false, 1500, 1000, 1000),
          "refresh waits for the full interval");
    check(!ys8ui::should_auto_refresh_resources(true, true, false, 900, 1000, 1000),
          "clock regression does not trigger refresh");

    std::cout << "SUMMARY passed=" << passed << " failed=" << failed << "\n";
    return failed == 0 ? 0 : 1;
}