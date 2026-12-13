# RetroAchievements

Secret of the Stars Companion earns the official
[Tecmo Secret of the Stars set on RetroAchievements](https://retroachievements.org/game/1250)
while you play. It replaces the earlier built-in local achievements.

## Turning it on

1. In the Companion, press **RetroAchievements** in the left column.
2. Sign in with your [retroachievements.org](https://retroachievements.org) user name and
   password. No account yet? Press **Create an account**.
3. Leave **Use RetroAchievements** ticked and play. A message shows how many achievements
   you have when the game starts, and each unlock appears the same way.

Your password is sent once, over HTTPS, to retroachievements.org to get a sign-in token.
It is never stored. Only your user name and that token are kept, in
`retroachievements.token` beside the game in the selected profile. **Sign out** deletes it.
Updating the selected profile to a new build keeps the file, like your saves. A brand-new
profile from Setup starts signed out.

### Playing through RecompLauncher

RecompLauncher's **Play** opens the Companion, so sign in on its RetroAchievements page once.

## What to expect

- **Casual mode only.** RetroAchievements accepts Casual (softcore) unlocks from recomps and
  ports; it does not accept Hardcore from them. This port also has save states, rewind and
  enhancements. Loading a save or rewinding restarts any achievement that was partway through.
- **What turns it off for the session**, with an on-screen message saying why: an XP or gold
  multiplier other than 1x, a random encounter rate other than 100%, or the starting shop
  discount. Close the game, put the option back, and start again to earn achievements.
  Widescreen, enhanced pixels, faster menus, HD menu frames, the journal, the map, movement
  boost and fast-forward keep it on.
- **Automated runs never earn anything.** A game started with `--script` does not start the
  client.
- **Internet needed.** Unlocks are sent as they happen. If the connection drops for a moment,
  the game says so and keeps retrying while you play. When you quit, it waits up to 3 seconds
  for unlocks still on their way.
- **The USA ROM.** RetroAchievements recognises the game by the same clean, unheadered USA ROM
  that Setup asks for (MD5 `d26babb046182e3a564fb1bdddce7e42`).
- **Windows only for now.** The Linux and Android previews build without the client.

## Earlier built-in achievements

The previous local achievements, their in-game browser (Ctrl+J / Back+Y) and the Companion's
local progress page were removed. Their progress files were left untouched in each profile's
`Achievements` folder but are no longer read.

## How it works

The game runs as native code, not in an emulator, but its memory is the SNES memory the set was
written for. The official [rcheevos](https://github.com/RetroAchievements/rcheevos) 12.5.0
library (MIT, `native/foundation/third_party/rcheevos`, notice in `licenses/RCHEEVOS-MIT.txt`)
checks the set's conditions after every real frame, exactly as an emulator would: WRAM is
addresses `$000000-$01FFFF` and the cartridge's battery RAM follows from `$020000`. The client
glue (`native/foundation/src/retroachievements`) is the same `snes_ra`/`ra_http` code Illusion of
Gaia Companion uses. Requests go out with the User-Agent
`SecretOfTheStarsCompanion/<version> (Windows)` plus the rcheevos version, as the
[RetroAchievements recomp policy](https://retroachievements.org/forums/topic/38675) asks, and
nothing about you or your computer.

For developers: `SNESRECOMP_RA_DUMP_SET=<file>` writes the loaded set's achievement
definitions to that file after sign-in, for reviewing which memory each achievement reads.
`-DSOTS_DISABLE_RETROACHIEVEMENTS=ON` builds without the client.
