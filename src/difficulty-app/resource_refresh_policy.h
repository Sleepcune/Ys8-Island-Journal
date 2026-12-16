#pragma once
#include <cstdint>

namespace ys8ui {
// Resource snapshots freeze target threads. A passive connection must not
// install the HP module just to refresh this display. Once it is attached,
// updates may run while the game is outside an active gameplay frame.
inline bool should_auto_refresh_resources(bool connected,
                                          bool resource_module_attached,
                                          bool game_foreground,
                                          std::uint64_t now,
                                          std::uint64_t last,
                                          std::uint64_t interval) {
    return connected && resource_module_attached && !game_foreground && now >= last && now - last >= interval;
}
}
