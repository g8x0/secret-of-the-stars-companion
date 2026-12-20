# Secret of the Stars 0.5.14.6

Native 0.5.14 / Companion 0.3.10. A performance update: the same game, doing much less
work per frame.

## Faster

- **The game's own code runs about three times faster.** Before every original game
  instruction, the runtime used to re-check the same ROM facts from scratch and scan every
  hook. It now remembers those answers for your cartridge and only re-checks when the game
  state really changes. On the test PC, time spent running the game per frame fell from
  about 8.2 ms to about 2.4 ms.
- **Widescreen upscaling does less work.** The original 256-pixel centre is upscaled once
  instead of twice, cutting upscale and compose time by about 30%. The pixels are identical.
- **Nothing about the game changes.** Six recorded scenes (about 3,700 frames) produced
  byte-identical game state, screens and sound before and after.

Slower PCs, laptops and handhelds should notice it most. The same changes are in Android
preview 15.

## Updating

The game is built from your own ROM, so the first launch after updating rebuilds it, like
any update. Your saves, settings and RetroAchievements sign-in carry over. RecompLauncher
users get the same rebuild through its setup step.

The package is still ROM-free authored source plus the Companion launcher. No ROM,
generated game code or game binary is included.
