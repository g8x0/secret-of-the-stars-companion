/*
 * Secret of the Stars — desktop host shim.
 *
 * Identity and hooks, nothing else. The host itself is the framework's
 * (snesrecomp/runner/src/desktop/host_main.h): the pre-boot launcher, ROM
 * resolution and digest checks, config.ini and keybinds.ini, the window and
 * the SDL / OpenGL presenters, audio, gamepads, the in-game save-state
 * browser and rewind filmstrip, the OSD, the pacing clock, crash handlers and
 * the post-mortem report, mod packages, Generate & rebuild, and the netplay
 * barrier when the project is built with it. A fix there reaches this
 * project on a submodule pull; nothing in this file needs to change for it.
 *
 * This file used to BE the host -- a ~700-line copy made at scaffold time --
 * so every project scaffolded before a fix kept the bug. Two ports of the
 * same game, a week apart, had different hosts.
 *
 * Nothing here ever ships a ROM. The player supplies one; the host makes
 * that easy (launcher, then positional argument, then a copy beside the
 * executable, then the rom.cfg cache, then a file picker) and checks what it
 * is handed against the digests in rom_identity.txt.
 *
 * Grow this file only with what is specific to THIS title: a custom
 * presenter (prepare_frame / draw_frame), an SPC player, a pacing rule
 * (keep_pacing_debt), a Mods provider. See SnesDesktopHostGame for the
 * complete list of hooks and what each is for.
 */

#include "host_main.h"
#include "snes_ra.h"
#include "foundation_qol.h"
#include "foundation_shop.h"
#include <string.h>
#include <stdlib.h>
#include "game_rtl.h"
#include "desktop/config.h"
#include "foundation_presentation.h"
#include "foundation_diagnostics.h"
#include "foundation_menu.h"
#include "foundation_journal.h"
#include "foundation_map.h"
#include "foundation_map_points.h"
#include "common_rtl.h"
#include "foundation_loading.h"
#include "foundation_clear.h"
#include "foundation_column_lookup.h"
#include "foundation_wide_actors.h"
#include "foundation_hotkeys.h"
#include "foundation_native_backend.h"
#include "snesrecomp_rom_identity.h"  /* generated from rom_identity.txt */

#ifndef __ANDROID__
#define SDL_MAIN_HANDLED 1
#endif
#include "desktop/sdl_compat.h"
#ifdef __ANDROID__
/* SDLActivity loads libmain.so and dlsyms its SDL_main. */
#define main SDL_main
#endif

#ifndef SNES_GAME_VERSION
#define SNES_GAME_VERSION "dev"
#endif

/* This title has one input seat. Ignore a controller's stale SDL player-2
 * preference rather than silently routing it to an unused guest port. */
static void FoundationAfterConfig(void) {
    FoundationHotkeysInit();
    g_config.enable_gamepad[1] = false;
    g_config.player_src[1] = 0;
    FoundationPresentationInit();
    FoundationMenuInit();
    FoundationJournalInit();
    FoundationMapInit();
    FoundationMapPointsInit();
    FoundationLoadingInit();
    FoundationClearInit();
    FoundationColumnLookupInit();
    FoundationWideActorsInit();
}

/* RetroAchievements (official set "Tecmo Secret of the Stars", game 1250).
 * Casual only. The Companion signs in and writes retroachievements.token
 * beside this executable; without that file there is no client and no
 * network. foundation.ini RetroAchievements=0 turns it off. */
static int ra_scripted;   /* --script: automated input never earns unlocks */
static int ra_checked;

static int FoundationRaSetting(void) {
    int on = 1;
    FILE *f = fopen("foundation.ini", "r");
    char line[160], key[80]; int value;
    if (f) {
        while (fgets(line, sizeof(line), f)) {
            if (sscanf(line, " %79[^=]=%d", key, &value) != 2) continue;
            size_t n = strlen(key);
            while (n && (key[n-1] == ' ' || key[n-1] == '\t')) key[--n] = 0;
            if (!strcmp(key, "RetroAchievements")) on = value != 0;
        }
        fclose(f);
    }
    return on;
}

static void FoundationOnRom(const uint8_t *rom, size_t size) {
    FoundationNativeBackendOnRom(rom, size);
    SnesRa_SetClientName("SecretOfTheStarsCompanion");
    SnesRa_SetEnabled(!ra_scripted && FoundationRaSetting() && SnesRa_HasToken());
    if (!SnesRa_Enabled()) return;
    SnesRa_Init("SecretOfTheStarsCompanion", SNES_GAME_VERSION);
    SnesRa_LoadGameFromBuffer(rom, size);
}

/* The game's own options that change what the set measures. Checked once
 * the options are loaded, before any frame counts. */
static void FoundationRaFrame(void) {
    if (!SnesRa_Enabled()) return;
    if (!ra_checked) {
        ra_checked = 1;
        const char *why = FoundationQolAchievementBlock();
        if (!why && FoundationShopDiscountEnabled()) why = "starting shop discount is on";
        if (why) SnesRa_SetBlocked(why);
    }
    SnesRa_Frame();
}

static void FoundationBeforeFrame(void) {
    FoundationHotkeysBeforeFrame();
    FoundationPresentationBeforeFrame();
    FoundationJournalBeforeFrame();
    FoundationMapBeforeFrame();
    FoundationLoadingBeforeFrame();
    FoundationClearBeforeFrame();
    FoundationColumnLookupBeforeFrame();
    FoundationWideActorsBeforeFrame();
    FoundationNativeBackendBeforeFrame();
}
/* Battery save (save.srm). The runtime writes it only on a clean shutdown,
 * but Android apps are usually closed by swiping them away or killed in the
 * background, so an in-game save never reached the disk. Write it whenever
 * the game's SRAM has changed and then stayed unchanged for a second (a save
 * spread over a few frames is complete by then), and right away when the app
 * goes to the background or is being destroyed. */
enum { kSramSettleFrames = 60 };
static uint8 *sram_seen, *sram_written;
static int sram_size, sram_stable, sram_watching;

static void FoundationSramFlush(void) {
    if (!sram_written || !g_sram || g_sram_size != sram_size) return;
    if (!memcmp(g_sram, sram_written, (size_t)sram_size)) return;
    if (RtlTryWriteSram()) memcpy(sram_written, g_sram, (size_t)sram_size);
}

#if SNESRECOMP_SDL3
/* SDL delivers these from SDL_PollEvent on the game thread, between frames. */
static bool SDLCALL FoundationSramLifecycle(void *userdata, SDL_Event *event) {
    (void)userdata;
    if (event->type == SDL_EVENT_WILL_ENTER_BACKGROUND ||
        event->type == SDL_EVENT_TERMINATING)
        FoundationSramFlush();
    return true;
}
#endif

static void FoundationSramAfterFrame(void) {
    if (!g_sram || g_sram_size <= 0) return;
    if (g_sram_size != sram_size) {
        free(sram_seen); free(sram_written);
        sram_seen = malloc((size_t)g_sram_size);
        sram_written = malloc((size_t)g_sram_size);
        if (!sram_seen || !sram_written) {
            free(sram_seen); free(sram_written);
            sram_seen = sram_written = NULL; sram_size = 0;
            return;
        }
        sram_size = g_sram_size;
        /* What the runtime loaded from save.srm is what is on disk. */
        memcpy(sram_seen, g_sram, (size_t)sram_size);
        memcpy(sram_written, g_sram, (size_t)sram_size);
        sram_stable = 0;
    }
#if SNESRECOMP_SDL3
    if (!sram_watching) sram_watching = SDL_AddEventWatch(FoundationSramLifecycle, NULL);
#endif
    if (memcmp(g_sram, sram_seen, (size_t)sram_size)) {
        memcpy(sram_seen, g_sram, (size_t)sram_size);
        sram_stable = 0;
        return;
    }
    if (sram_stable < kSramSettleFrames && ++sram_stable == kSramSettleFrames)
        FoundationSramFlush();
}

static void FoundationAfterFrame(const SnesDesktopHostFrameStats *stats) {
    if (!RtlSpeculativeFrame()) {
        FoundationRaFrame();
        FoundationSramAfterFrame();
    }
    FoundationPresentationAfterFrame(stats);
    FoundationJournalAfterFrame(stats);
    FoundationMapAfterFrame(stats);
    FoundationMapPointsAfterFrame((int)FoundationJournalDestinationState(g_ram, 0x20000));
}
static void FoundationReset(void) {
    FoundationNativeBackendReset();
    FoundationHotkeysReset();
    FoundationPresentationReset();
    FoundationJournalReset();
    FoundationMapReset();
    FoundationMapPointsReset();
    FoundationLoadingReset();
    FoundationClearReset();
    FoundationColumnLookupReset();
}
static void FoundationShutdown(void) {
    SnesRa_Quit(3000);   /* unlocks earned just before quitting: up to 3 s */
    FoundationHotkeysShutdown();
    FoundationLoadingShutdown();
    FoundationClearShutdown();
    FoundationColumnLookupShutdown();
    FoundationWideActorsShutdown();
    FoundationJournalShutdown();
    FoundationMapShutdown();
    FoundationPresentationShutdown();
}

static const SnesDesktopHostGame kGameHost = {
    .display_name        = "Secret of the Stars",
    .window_title        = "Secret of the Stars",
    .region              = SNESRECOMP_ROM_REGION,
    .rom_file            = SNESRECOMP_ROM_FILE,
    .expected_sha256_hex = SNESRECOMP_ROM_EXPECTED_SHA256,
    .expected_crc32_hex  = SNESRECOMP_ROM_EXPECTED_CRC32,
    .game_id             = SNESRECOMP_ROM_GAME_ID,
    .build_version       = SNES_GAME_VERSION,
    .game_info           = &kGameInfo,
    .num_players         = 1,
    .after_config        = FoundationAfterConfig,
    .on_rom_loaded       = FoundationOnRom,
    .before_run_frame    = FoundationBeforeFrame,
    .on_reset            = FoundationReset,
    .on_shutdown         = FoundationShutdown,
    .native_widescreen   = 1,
    .prepare_frame       = FoundationPresentationPrepare,
    .after_run_frame     = FoundationAfterFrame,
    .end_sim_frame       = FoundationDiagnosticsRendered,
    .draw_frame          = FoundationPresentationDraw,
    .presentation_scale  = FoundationPresentationScale,
    .title_hotkey        = FoundationHotkeysCommand,
    /* Battery-backed SRAM shows the launcher's SAVES panel. Leave NULL for a
     * title without one. The path is exe-relative. */
    .sram_path           = "saves/save.srm",
};

#ifndef __ANDROID__
#undef main   /* desktop: keep plain main() even if SDL_main.h remapped it */
#endif
int main(int argc, char **argv)
{
    for(int i=1;i<argc;++i)if(!strcmp(argv[i],"--script")||!strncmp(argv[i],"--script=",9))ra_scripted=1;
#if defined(__ANDROID__) && defined(SDL_HINT_AUDIO_DEVICE_SAMPLE_FRAMES)
    /* SDL3 ignores the runtime's AudioSamples setting and lets Android pick a
     * small low-latency buffer, which runs dry (music stutters) whenever a
     * frame runs long on mid-range devices. Ask for a larger device buffer
     * (about 43 ms at 48 kHz) before the runtime opens audio; SDL may adjust
     * it, and an SDL_AUDIO_DEVICE_SAMPLE_FRAMES environment value still wins. */
    SDL_SetHint(SDL_HINT_AUDIO_DEVICE_SAMPLE_FRAMES, "2048");
#endif
    FoundationNativeBackendConfigure();
    ConfigUseFoundationHotkeyDefaults();
    return snesrecomp_desktop_main(&kGameHost, argc, argv);
}
