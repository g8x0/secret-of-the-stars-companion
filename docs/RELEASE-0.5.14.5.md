# Secret of the Stars 0.5.14.5

Native 0.5.14 / Companion 0.3.10. RetroAchievements replaces the built-in local
achievements.

## RetroAchievements

The game now earns the official
[Tecmo Secret of the Stars set](https://retroachievements.org/game/1250) on
RetroAchievements while you play. Sign in on the Companion's **Achievements** page
(your password is sent once over HTTPS and never stored), leave **Use RetroAchievements**
ticked, and play. Unlocks appear on screen. [Full details](RETROACHIEVEMENTS.md).

- **Casual mode only**, as RetroAchievements allows for recomps and ports.
- It turns itself off for the session, and says why, when the XP or gold multiplier is not 1x,
  the random encounter rate is not 100% or the starting shop discount is on. Widescreen,
  enhanced pixels, faster menus, HD menu frames, the journal, the map, movement boost and
  fast-forward keep it on.
- It needs the same clean, unheadered USA ROM Setup already asks for, and an internet
  connection while you play. No sign-in means no client and no network traffic at all.
- Windows only for now; the Linux and Android previews build without it.

The previous 16 local achievements, their in-game browser (Ctrl+J / Back+Y) and the
Companion's local progress page were removed. Old progress files stay where they were but
are no longer read.

## Also

- The build helper has an optional `--thin-lto` switch. In testing it produced identical
  frames and was 1-3% faster, so it is not the default.
- RecompLauncher setup is unchanged: it builds the game from your ROM, and Play opens the
  Companion, where you can sign in.

The package is still ROM-free authored source plus the Companion launcher. No ROM,
generated game code or game binary is included.
