# Secret of the Stars Companion

The game's launcher for Windows, Linux and Android: game setup, Play and Resume, settings,
keyboard and controller mapping, checkpoints, RetroAchievements sign-in and updates.

It is built on the [Companion launcher kit](https://github.com/rages4calm/companion-launcher) 0.17.1.
The kit draws the pages; this folder says what this game can do.

| Files | Role |
| --- | --- |
| `GameAdapter.cs`, `GameOptions.cs` | The game as the kit sees it: settings, launch, setup, saves |
| `Core/` | Settings files, profiles, source builds and updates, with no window code |
| `GameRun.cs`, `Commands.cs` | Starting the game, and the checks below |
| `Program.cs`, `Companion.csproj` | Windows |
| `desktop/`, `LinuxPackage.cs` | Linux (Avalonia) |
| `android/`, `Core/PhoneGame.cs` | Android (Avalonia), with the game screen and touch controls in Java |

## Settings and saves

Opening the launcher changes nothing. A setting saves as soon as you change it, **Undo last
change** puts it back, and only the line you changed is written: comments, custom keys and unknown
lines stay. The game must be closed. Conflicting or unknown keys are refused before anything is written.

**Play** starts at the title. **Resume** hands the game a copy of the newest checkpoint, or the one
you choose. **Game setup** builds the game from your ROM into a new profile, and an update copies
settings and saves into a new profile and keeps the old one, so you can go back.

## Build

Get the kit's packages first: clone the kit beside this repository's parent folder as
`CompanionLauncher`, or pass `--kit-packages`.

- Windows: `python tools/build_public_companion.py` (.NET 8 SDK or newer).
- Linux and Android: see [docs/PLATFORMS.md](../docs/PLATFORMS.md).

## Checks

```powershell
& "Secret of the Stars Companion.exe" --self-test <new-folder> --root <project>
& "Secret of the Stars Companion.exe" --public-self-test <new-folder> --root <project> --rom <rom>
& "Secret of the Stars Companion.exe" --profile-update-test <new-folder> --root <project> --rom <rom>
& "Secret of the Stars Companion.exe" --launch-test Play --verify-frames 300 --root <project>
```

They work on copies and open no windows. Refresh `authored-files.json` after a deliberate change.
