#pragma once
#include <cstdint>

namespace ys8ui {

// The timer runs much more often than a human can read the window.  Keep
// explicit command results immediate, while coalescing passive timer paints.
inline bool should_render(std::uint64_t now,
                          std::uint64_t last,
                          bool force,
                          std::uint64_t interval = 100) {
    return force || now < last || now - last >= interval;
}

// Resource snapshots freeze target threads.  They are only safe on an
// explicit user request, so the passive timer must never start one.
inline bool should_auto_refresh_resources() {
    return false;
}

}
