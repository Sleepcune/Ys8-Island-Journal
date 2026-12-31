// Dedicated decoder for the user's own local ITP map layer. Decode directly
// from the tiled source to WPF Pbgra32. No device, shader, cache or full RGBA
// intermediate is needed. The overview keeps only one pixel per 2x2 group.
#include <cstdint>
#include "third_party/bcdec_bc7.h"

namespace {
using Byte = std::uint8_t;
using UInt = std::uint32_t;

inline void pixel(Byte* dst, UInt red, UInt green, UInt blue, UInt alpha) {
    dst[0] = static_cast<Byte>((blue * alpha + 127) / 255);
    dst[1] = static_cast<Byte>((green * alpha + 127) / 255);
    dst[2] = static_cast<Byte>((red * alpha + 127) / 255);
    dst[3] = static_cast<Byte>(alpha);
}

inline UInt mean(const Byte* group) {
    const UInt sum = group[0] + group[4] + group[16] + group[20];
    return (sum + 1 + ((sum >> 2) & 1)) >> 2;  // nearest, ties to even
}

template<bool overview>
void decode(const Byte* src, UInt w, UInt h, Byte* dest) {
    constexpr UInt side = overview ? 2 : 4;
    const UInt stride = (w / 4) * side * 4;
    for (UInt y = 0; y < h / 4; ++y) {
        for (UInt x = 0; x < w / 4; ++x) {
            // Each 32x32 tile contains a Morton-ordered 8x8 grid of BC7 blocks.
            const UInt tile = (y / 8) * (w / 32) + x / 8;
            const UInt slot = (x&1) | ((y&1)<<1) | ((x&2)<<1) | ((y&2)<<2) | ((x&4)<<2) | ((y&4)<<3);
            Byte block[64];
            bcdec_bc7(src + (tile * 64 + slot) * 16, block, 16);
            Byte* out = dest + y * side * stride + x * side * 4;
            for (UInt j = 0; j < side; ++j) {
                for (UInt i = 0; i < side; ++i) {
                    if constexpr (overview) {
                        const Byte* p = block + j * 32 + i * 8;
                        pixel(out + i * 4, mean(p), mean(p+1), mean(p+2), mean(p+3));
                    } else {
                        const Byte* p = block + j * 16 + i * 4;
                        pixel(out + i * 4, p[0], p[1], p[2], p[3]);
                    }
                }
                out += stride;
            }
        }
    }
}
}

extern "C" __declspec(dllexport) int __cdecl YsMapPixels(const Byte* src, UInt bytes, UInt w, UInt h,
                                                         Byte* dest, UInt capacity) noexcept {
    const bool island = w == 4096 && h == 4096;
    if (!src || !dest || !w || !h || (!island && (w > 2048 || h > 2048)) ||
        (w|h) % 32 || bytes != w*h || capacity != (island ? bytes : bytes*4)) return 0;
    if (island) decode<true>(src, w, h, dest);
    else decode<false>(src, w, h, dest);
    return 1;
}
