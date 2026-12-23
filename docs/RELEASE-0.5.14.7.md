# Secret of the Stars 0.5.14.7

Native 0.5.14 / Companion 0.4.0. Linux gets a real build, and the Companion is new on every system.

## Linux, without Proton

- **`Secret-of-the-Stars-Linux-x64.AppImage` is the whole thing in one file.** Choose your ROM, run
  **Game setup**, play. Python, the compiler and everything else setup needs is inside.
- **RecompLauncher's Easy Setup uses it too**, so Linux no longer goes through Proton and missing
  Windows tools.
- It needs a 64-bit PC with glibc 2.31 or newer (Ubuntu 20.04, Debian 11, SteamOS 3 and later).
  Setup takes about 10 to 40 minutes, once.

**This AppImage has not been run on a Linux PC yet.** It was built and checked on Windows. If something
goes wrong, please report your distribution and what you saw.

## New Companion

- One launcher for Windows, Linux and Android. RetroAchievements stays Windows-only for now.
- Settings save as you change them, with **Undo last change**.
- A Controller page that shows your connected controller and lets you remap it on a picture.
- Saves, tools and Game setup have their own pages. Every setting from the old launcher is still here.

## Saves

- In-game saves are now written about a second after you save, not only when the game closes. A crash
  or a forced close no longer loses them.

## Updating

Your saves, settings and RetroAchievements sign-in carry over. The game is built from your own ROM, so
it rebuilds once after this update. On Windows, setup still needs the tools in BUILDING.md.

The packages contain no ROM, generated game code or game binary.
