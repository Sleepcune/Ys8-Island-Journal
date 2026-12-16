#pragma once
#include "../material-editor/material_core.h"
#include <algorithm>

namespace ys8hpdetail {
struct InventoryItem { int quantity=0;bool obtained=false; };
struct InventorySnapshot {
    std::uint64_t manager=0,engine=0,leader=0;
    std::array<InventoryItem,material::ItemCount> items{};
    explicit operator bool()const{return manager!=0;}
};
// Build 9885278. Native save/load copies these arrays from/to the live
// manager. The native use-item path reads and decrements the same int16s.
inline constexpr std::uint64_t inventory_quantity_offset=0x20f34;
inline constexpr std::uint64_t inventory_flags_offset=0x22c92;
inline constexpr int inventory_first_id=*std::min_element(material::Ids.begin(),material::Ids.end());
inline constexpr int inventory_last_id=*std::max_element(material::Ids.begin(),material::Ids.end());
using InventoryQuantities=std::array<std::int16_t,inventory_last_id-inventory_first_id+1>;
using InventoryFlags=std::array<unsigned char,inventory_last_id/4-inventory_first_id/4+1>;

inline InventoryItem inventory_item(int id,const InventoryQuantities& totals,const InventoryFlags& flags){
    return {totals[id-inventory_first_id],
            (flags[id/4-inventory_first_id/4]&(1u<<(2*(id%4))))!=0};
}
inline int inventory_limit(std::size_t index,int current){
    return std::max(current,material::edit_limit(index));
}
}
