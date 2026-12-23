# Companion notices

The Companion is built on the [Companion launcher kit](https://github.com/rages4calm/companion-launcher)
(`Companion.Launcher.*` 0.17.1), Copyright (c) 2026 Carl Prewitt Jr., under the MIT license below.
Some game-specific parts come from EarthBound Companion, by the same author under the same license.

Permission is hereby granted, free of charge, to any person obtaining a copy
of this software and associated documentation files (the "Software"), to deal
in the Software without restriction, including without limitation the rights
to use, copy, modify, merge, publish, distribute, sublicense, and/or sell copies
of the Software, and to permit persons to whom the Software is furnished to do
so, subject to the following conditions:

The above copyright notice and this permission notice shall be included in all
copies or substantial portions of the Software.

THE SOFTWARE IS PROVIDED "AS IS", WITHOUT WARRANTY OF ANY KIND, EXPRESS OR
IMPLIED, INCLUDING BUT NOT LIMITED TO THE WARRANTIES OF MERCHANTABILITY,
FITNESS FOR A PARTICULAR PURPOSE AND NONINFRINGEMENT. IN NO EVENT SHALL THE
AUTHORS OR COPYRIGHT HOLDERS BE LIABLE FOR ANY CLAIM, DAMAGES OR OTHER
LIABILITY, WHETHER IN AN ACTION OF CONTRACT, TORT OR OTHERWISE, ARISING FROM,
OUT OF OR IN CONNECTION WITH THE SOFTWARE OR THE USE OR OTHER DEALINGS IN THE
SOFTWARE.

This reuse does not include GPL-marked Redux conversion/setup, randomizers,
original game content, third-party engine code or another game's assets.
WinForms/.NET are supplied by Microsoft's SDK/runtime, whose bundled runtime
notices apply to self-contained publishing. Native game/runtime notices remain
separate from this launcher.
# Bundled .NET runtime

The self-contained Windows build uses Microsoft .NET and Windows Desktop
runtime 8.0.27. The installed companion folder includes their original license
texts and the .NET third-party notices copied from the restored runtime packages.

This does not include GPL-marked Redux conversion or setup code, randomizers, original game
content, third-party engine code or another game's assets. The game and its runtime have their
own notices, separate from this launcher.

# What each build contains

Texts named here are in the `licenses` folder.

- **All builds:** Microsoft .NET (`DOTNET-LICENSE.txt`, `DOTNET-THIRD-PARTY-NOTICES.txt`).
- **Windows:** the Windows Desktop runtime 8.0.27 (`WINDOWS-DESKTOP-LICENSE.txt`) and SDL3.
- **Linux and Android:** Avalonia, MicroCom and Tmds.DBus (`AVALONIA-MIT.txt`), SkiaSharp and
  HarfBuzzSharp with Skia and HarfBuzz (`SKIASHARP-LICENSE.txt`, `SKIASHARP-THIRD-PARTY-NOTICES.txt`),
  and SDL3 (zlib license).
- **Linux and Android game setup:** Zig, CPython and the pinned runtime, each with its own license
  in the setup folder's `notices`, Python and runtime folders.
- **Android:** AndroidX and Kotlin libraries, Apache License 2.0.
- **Linux AppImage:** the [AppImage type 2 runtime](https://github.com/AppImage/type2-runtime), MIT.
