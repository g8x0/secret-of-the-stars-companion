/* Color-preserving Scale2x/EPX presentation, based on the published algorithm:
 * https://www.scale2x.it/algorithm . Implemented here for ARGB8888 surfaces.
 * The owner's EarthBound implementation informed the 8-level tolerance:
 * one SNES color step should not toggle text-edge decisions every frame. */
#include "foundation_scale2x.h"

static inline int Similar(uint32_t a, uint32_t b) {
    if (a == b) return 1;
    int d0 = (int)(a & 255) - (int)(b & 255);
    int d1 = (int)((a >> 8) & 255) - (int)((b >> 8) & 255);
    int d2 = (int)((a >> 16) & 255) - (int)((b >> 16) & 255);
    return d0 >= -8 && d0 <= 8 && d1 >= -8 && d1 <= 8 && d2 >= -8 && d2 <= 8;
}

/* Scale columns [x0,x1) of a w-wide image; neighbors clamp at the image edges,
 * so any split of the columns produces exactly the whole-image result. */
void FoundationScale2xColumns(const uint32_t *src, int w, int h, int x0, int x1,
                              uint8_t *dst, size_t pitch) {
    for (int y = 0; y < h; ++y) {
        uint32_t *upper = (uint32_t *)(dst + (size_t)y * 2 * pitch);
        uint32_t *lower = (uint32_t *)(dst + ((size_t)y * 2 + 1) * pitch);
        const uint32_t *row = src + (size_t)y * w;
        const uint32_t *above = src + (size_t)(y ? y - 1 : y) * w;
        const uint32_t *below = src + (size_t)(y + 1 < h ? y + 1 : y) * w;
        for (int x = x0; x < x1; ++x) {
            uint32_t e = row[x], b = above[x], hval = below[x];
            uint32_t d = row[x ? x - 1 : x], f = row[x + 1 < w ? x + 1 : x];
            uint32_t c0 = e, c1 = e, c2 = e, c3 = e;
            if (!Similar(b, hval) && !Similar(d, f)) {
                if (Similar(d, b)) c0 = d;
                if (Similar(b, f)) c1 = f;
                if (Similar(d, hval)) c2 = d;
                if (Similar(hval, f)) c3 = f;
            }
            upper[x * 2] = c0; upper[x * 2 + 1] = c1;
            lower[x * 2] = c2; lower[x * 2 + 1] = c3;
        }
    }
}

void FoundationScale2x(const uint32_t *src, int w, int h, uint8_t *dst, size_t pitch) {
    FoundationScale2xColumns(src, w, h, 0, w, dst, pitch);
}
