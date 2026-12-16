/* Title-owned, optional presentation. No ROM, WRAM, SRAM or timing writes. */
#include "foundation_presentation.h"
#include "common_rtl.h"
#include "snes/ppu.h"
#include "snes/snes.h"
#include "snes_overlay_draw.h"
#include "foundation_scale2x.h"
#include "foundation_journal.h"
#include "foundation_map.h"
#include "foundation_hotkeys.h"
#include "foundation_wide.h"
#include "foundation_wide_actors.h"
#include "foundation_hd_ui.h"
#include "desktop/sdl_compat.h"
#include <stdatomic.h>
#include <stdio.h>
#include <stdlib.h>
#include <string.h>

extern Snes *g_snes;
extern Ppu *g_ppu;
static int battle_info, experimental_wide, enhanced_pixels, hidden;
static unsigned frame_number;
static int input_watch;
static SDL_Joystick *test_pad;
static int input_test;

void FoundationPresentationReset(void) {
    /* Also called after a modal rewind/browser closes. Discard events queued
     * while gameplay was frozen, including the Select+R3 rewind gesture. */
    FoundationHotkeysReset();
    FoundationWideReset();
}

void FoundationPresentationShutdown(void) {
    input_watch = 0;
    if (test_pad) { SDL_JoystickClose(test_pad); test_pad = NULL; }
}

void FoundationPresentationBeforeFrame(void) {
    if (!input_watch) {
        input_watch = 1;
        const char *test = getenv("SNESRECOMP_FOUNDATION_HUD_INPUT_TEST");
        input_test = test && !strcmp(test, "keyboard") ? 1 : test && !strcmp(test, "pad") ? 2 : 0;
        if (input_test == 2) {
#if SNESRECOMP_SDL3
            SDL_VirtualJoystickDesc desc;
            SDL_INIT_INTERFACE(&desc);
            desc.type = SDL_JOYSTICK_TYPE_GAMEPAD;
            desc.naxes = SDL_GAMEPAD_AXIS_COUNT;
            desc.nbuttons = 15;
            desc.name = "foundation HUD test controller";
            SDL_JoystickID id = SDL_AttachVirtualJoystick(&desc);
            test_pad = id ? SDL_OpenJoystick(id) : NULL;
#else
            int id = SDL_JoystickAttachVirtual(SDL_JOYSTICK_TYPE_GAMECONTROLLER,
                                              SDL_CONTROLLER_AXIS_MAX, 15, 0);
            test_pad = id >= 0 ? SDL_JoystickOpen(id) : NULL;
#endif
            fprintf(stderr, "[foundation_hud_input] virtual pad %s\n", test_pad ? "attached" : "FAILED");
        }
    }
    /* Finite opt-in input fixtures, removed from ordinary player launches.
     * They use SDL events/devices rather than poking guest input or HUD state. */
    if (input_test == 1 && (frame_number == 30 || frame_number == 60 ||
                           frame_number == 90 || (frame_number > 30 && frame_number < 60))) {
        SDL_Event event = {0};
        event.type = frame_number == 60 ? SDL_KEYUP : SDL_KEYDOWN;
#if SNESRECOMP_SDL3
        event.key.key = SDLK_h;
        event.key.repeat = frame_number > 30 && frame_number < 60;
#else
        event.key.keysym.sym = SDLK_h;
        event.key.repeat = frame_number > 30 && frame_number < 60;
#endif
        SDL_PushEvent(&event);
    }
    if (test_pad && (frame_number == 30 || frame_number == 60 || frame_number == 90 || frame_number == 120)) {
        bool down = frame_number == 30 || frame_number == 90;
#if SNESRECOMP_SDL3
        SDL_SetJoystickVirtualButton(test_pad, SDL_GAMEPAD_BUTTON_RIGHT_STICK, down);
#else
        SDL_JoystickSetVirtualButton(test_pad, SDL_CONTROLLER_BUTTON_RIGHTSTICK, down);
#endif
        SDL_JoystickUpdate();
    }
}

void FoundationPresentationInit(void) {
    FoundationHdUiInit();
    FILE *file = fopen("foundation.ini", "r");
    char line[128], key[64]; int value;
    if (file) {
        while (fgets(line, sizeof(line), file)) {
            if (sscanf(line, " %63[^=]=%d", key, &value) != 2) continue;
            size_t len = strlen(key);
            while (len && (key[len-1] == ' ' || key[len-1] == '\t')) key[--len] = 0;
            if (!strcmp(key, "BattleInfo")) battle_info = value == 1;
            if (!strcmp(key, "EnhancedPixels")) enhanced_pixels = value == 1;
            if (!strcmp(key, "ExperimentalFieldWide")) experimental_wide = value == 1;
            if (!strcmp(key, "ExperimentalFieldActors")) FoundationWideActorsSetEnabled(value == 1);
        }
        fclose(file);
    }
    const char *env = getenv("SNESRECOMP_FOUNDATION_BATTLE_INFO");
    if (env) battle_info = !strcmp(env, "1");
    env = getenv("SNESRECOMP_FOUNDATION_WIDE");
    if (env) experimental_wide = !strcmp(env, "1");
    env = getenv("SNESRECOMP_FOUNDATION_ENHANCED_PIXELS");
    if (env) enhanced_pixels = !strcmp(env, "1");
    fprintf(stderr, "[foundation] presentation: battle_info=%d enhanced_pixels=%d experimental_field_wide=%d\n",
            battle_info, enhanced_pixels, experimental_wide);
}

/* The 4x surface exists only for the authored menu-frame art. Frames without
 * a bound menu frame present at 1x/2x and the GPU scales them; the host
 * resizes its texture when a menu opens or closes. */
int FoundationPresentationScale(void) { return FoundationHdUiActive() ? 4 : enhanced_pixels ? 2 : 1; }

void FoundationPresentationAfterFrame(const SnesDesktopHostFrameStats *stats) {
    frame_number = stats->frame;
    int toggle = FoundationHotkeysConsumeBattleInfo();
    if (battle_info && g_ram[0x20] == 5 && toggle) {
        hidden = !hidden;
        fprintf(stderr, "[foundation] frame %u battle info %s\n", frame_number, hidden ? "hidden" : "shown");
    }
}

void FoundationPresentationPrepare(int drawable_w, int drawable_h, int *w, int *h) {
    (void)drawable_w; (void)drawable_h;
    *w = FoundationWideWidth(experimental_wide); *h = 224;
    if (g_ppu) PpuSetWidescreenLayerMask(g_ppu, 3);
}

/* Current enemy records only; bars never write battle state or cache max HP.
 * The wide sidebar fits inside the authentic 72-pixel left margin. */
static int BattleInfoReady(void) {
    /* A43F sets 0410=1 before the original battle loader; A6E3 sets 2 on
     * exit. A93E/A941 clear brightness before AA81..ABCF loads records, and
     * A9CD..A9D2 starts the fade only after that loader returns. Do not paint
     * stale enemy records over a black/forced-blank transition. */
    return g_ppu && g_ram[0x20] == 5 && g_ram[0x0410] == 1 &&
           !PPU_forcedBlank(g_ppu) && PPU_brightness(g_ppu) != 0;
}

static void DrawHpBar(uint32_t *pixels, int stride, int h, int x, int y,
                      int width, unsigned hp, unsigned maximum) {
    snes_ovl_fill_rect(pixels, stride, h, x, y, width, 6, 0xff293a57);
    snes_ovl_fill_rect(pixels, stride, h, x + 1, y + 1, width - 2, 4, 0xff101b2c);
    unsigned value = hp > maximum ? maximum : hp;
    unsigned filled = maximum ? value * (unsigned)(width - 2) / maximum : 0;
    uint32_t color = value * 4 <= maximum ? 0xffff7a78 :
                     value * 2 <= maximum ? 0xffffdf78 : 0xff62d9c1;
    if (filled) snes_ovl_fill_rect(pixels, stride, h, x + 1, y + 1, filled, 4, color);
}

static void DrawBattleInfo(uint8_t *dst, size_t pitch, int w, int h) {
    if (!BattleInfoReady()) return;
    unsigned slots[4], count = 0;
    for (unsigned i = 0; i < 4; ++i)
        if (!(g_ram[0x6100 + i * 0x1c] & 0x80)) slots[count++] = i;
    if (!count || w < 240 || h < 216) return;
    uint32_t *pixels = (uint32_t *)dst;
    int stride = (int)(pitch / 4), side = w == 400;
    int x = side ? 4 : (w - 240) / 2, y = 6;
    int panel_w = side ? 64 : 240, panel_h = side ? 28 + (int)count * 42 : 24 + (int)count * 18;
    snes_ovl_fill_rect(pixels, stride, h, x, y, panel_w, panel_h, 0xff080e1c);
    snes_ovl_stroke_rect(pixels, stride, h, x, y, panel_w, panel_h, 0xff809bc8);
    snes_ovl_draw_text(pixels, stride, h, x + 6, y + 6,
                       side ? "ENEMIES" : "ENEMY HP", 0xffffdf78, 1);
    if (side) snes_ovl_fill_rect(pixels, stride, h, x + 6, y + 18, 52, 1, 0xff293a57);
    for (unsigned row = 0; row < count; ++row) {
        unsigned offset = 0x6100 + slots[row] * 0x1c, id = g_ram[offset];
        unsigned hp = g_ram[offset + 1] | g_ram[offset + 2] << 8;
        unsigned maximum = g_ram[offset + 3] | g_ram[offset + 4] << 8;
        /* B6D9 copies the original 0F:C200+id*14 HP word to +1/+3.
         * E16A..E16F explicitly skips damage when current HP is FFFF;
         * Golan25 uses that sentinel until Graviton changes it to enemy26.
         * It is not a quantitative 65,535-HP health pool. */
        int immune = hp == 0xffff;
        int quantified_maximum = maximum && maximum != 0xffff;
        int top = side ? y + 26 + (int)row * 42 : y + 22 + (int)row * 18;
        char text[32];
        if (side) {
            snprintf(text, sizeof(text), "%u #%02X", slots[row] + 1, id);
            snes_ovl_draw_text(pixels, stride, h, x + 6, top, text, 0xfff0f3fa, 1);
            if (immune) snprintf(text, sizeof(text), "IMMUNE");
            else snprintf(text, sizeof(text), "%u HP", hp);
            /* Five-digit values need their own row in this narrow sidebar. */
            if (!immune && hp > 999) snprintf(text, sizeof(text), "%u", hp);
            snes_ovl_draw_text(pixels, stride, h, x + 6, top + 10, text, 0xfff0f3fa, 1);
            if (!immune) {
                if (quantified_maximum) snprintf(text, sizeof(text), "/%u", maximum);
                else snprintf(text, sizeof(text), "/--");
                snes_ovl_draw_text(pixels, stride, h, x + 6, top + 20, text, 0xffa7b9d8, 1);
                if (quantified_maximum)
                    DrawHpBar(pixels, stride, h, x + 6, top + 31, 52, hp, maximum);
            }
        } else {
            snprintf(text, sizeof(text), "%u #%02X", slots[row] + 1, id);
            snes_ovl_draw_text(pixels, stride, h, x + 6, top, text, 0xfff0f3fa, 1);
            if (immune) snprintf(text, sizeof(text), "IMMUNE");
            else if (quantified_maximum) snprintf(text, sizeof(text), "%5u / %-5u", hp, maximum);
            else snprintf(text, sizeof(text), "%5u / --", hp);
            snes_ovl_draw_text(pixels, stride, h, x + 54, top, text, 0xfff0f3fa, 1);
            if (!immune && quantified_maximum)
                DrawHpBar(pixels, stride, h, x + 166, top + 1, 66, hp, maximum);
        }
    }
}

int FoundationPresentationDraw(uint8_t *dst, size_t pitch, const uint8_t *field,
                               int w, int h, double alpha) {
    (void)alpha;
    uint8_t *present_dst = dst;
    size_t present_pitch = pitch;
    static uint32_t logical[800 * 240];
    static uint32_t intermediate[800 * 480];
    int hd = FoundationHdUiActive();
    if (enhanced_pixels || hd) { dst = (uint8_t *)logical; pitch = w * 4; }
    for (int y = 0; y < h; ++y)
        memcpy(dst + y * pitch, field + y * w * 4, w * 4);
    if (battle_info && !hidden && g_ram[0x20] == 5)
        DrawBattleInfo(dst, pitch, w, h);
    if (FoundationMapVisible()) FoundationMapDraw(dst, pitch, w, h);
    else FoundationJournalDraw(dst, pitch, w, h);
    if (enhanced_pixels) {
        uint8_t *scaled = hd ? (uint8_t *)intermediate : present_dst;
        size_t scaled_pitch = hd ? w * 8 : present_pitch;
        if (w == 400) {
            /* Keep even the edge decisions of the original enhanced viewport
             * identical. New neighbors must not change its first/last column.
             * The side columns use the whole wide image; the center is scaled
             * once, on its own, instead of being scaled twice. */
            static uint32_t center[256 * 240];
            FoundationScale2xColumns(logical, w, h, 0, 72, scaled, scaled_pitch);
            FoundationScale2xColumns(logical, w, h, 328, 400, scaled, scaled_pitch);
            for (int y = 0; y < h; ++y)
                memcpy(center + y * 256, logical + y * w + 72, 256 * 4);
            FoundationScale2x(center, 256, h, scaled + 144 * 4, scaled_pitch);
        } else {
            FoundationScale2x(logical, w, h, scaled, scaled_pitch);
        }
    }
    if (hd) {
        const uint32_t *source = enhanced_pixels ? intermediate : logical;
        int factor = enhanced_pixels ? 2 : 4;
        int source_w = enhanced_pixels ? w * 2 : w;
        int source_h = enhanced_pixels ? h * 2 : h;
        for (int y = 0; y < source_h; ++y) for (int dy = 0; dy < factor; ++dy) {
            uint32_t *row = (uint32_t *)(present_dst + (y * factor + dy) * present_pitch);
            for (int x = 0; x < source_w; ++x) for (int dx = 0; dx < factor; ++dx)
                row[x * factor + dx] = source[y * source_w + x];
        }
        FoundationHdUiDraw(present_dst, present_pitch, logical, w, h);
    }
    dst = present_dst; pitch = present_pitch;
    int output_w = w * FoundationPresentationScale(), output_h = h * FoundationPresentationScale();
    /* Opt-in diagnostic captures. The environment is read once, not per frame. */
    static int capture_env_read;
    static const char *path, *at, *sequence, *directory;
    if (!capture_env_read) {
        path = getenv("SNESRECOMP_FOUNDATION_PRESENT_CAPTURE");
        at = getenv("SNESRECOMP_FOUNDATION_CAPTURE_AT");
        sequence = getenv("SNESRECOMP_FOUNDATION_CAPTURE_SEQUENCE");
        directory = getenv("SNESRECOMP_FOUNDATION_CAPTURE_DIR");
        capture_env_read = 1;
    }
    static unsigned captured;
    if (path && at && frame_number == (unsigned)strtoul(at, NULL, 10) && captured != frame_number) {
        FILE *file = fopen(path, "wb");
        if (file) {
            for (int y = 0; y < output_h; ++y) fwrite(dst + y * pitch, 4, output_w, file);
            fclose(file);
            fprintf(stderr, "[foundation] composed capture %dx%d at %u\n", output_w, output_h, frame_number);
        }
        captured = frame_number;
    }
    /* Finite diagnostic snapshots of the composed surface; state_dump's
     * framebuffer intentionally crops the authentic 256-column center. */
    static unsigned sequence_captured;
    if (sequence && directory && frame_number != sequence_captured) {
        for (const char *p = sequence; *p;) {
            char *end;
            unsigned wanted = (unsigned)strtoul(p, &end, 10);
            if (end == p) break;
            if (wanted == frame_number) {
                char filename[1024];
                snprintf(filename, sizeof(filename), "%s/frame-%u-%dx%d.bgrx", directory,
                         frame_number, output_w, output_h);
                FILE *file = fopen(filename, "wb");
                if (file) {
                    for (int y = 0; y < output_h; ++y) fwrite(dst + y * pitch, 4, output_w, file);
                    fclose(file);
                }
                sequence_captured = frame_number;
                break;
            }
            p = *end == ',' ? end + 1 : end;
            if (!*p || p == end) break;
        }
    }
    return 1;
}
