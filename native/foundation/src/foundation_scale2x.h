#pragma once
#include <stddef.h>
#include <stdint.h>
void FoundationScale2x(const uint32_t *src, int w, int h, uint8_t *dst, size_t pitch);
void FoundationScale2xColumns(const uint32_t *src, int w, int h, int x0, int x1,
                              uint8_t *dst, size_t pitch);
