# Linux and Android

Every player builds the game on their own machine from their own clean USA ROM. Generated game
code and the finished game stay there; no package contains them.

## Linux: AppImage

`Secret-of-the-Stars-Linux-x64.AppImage` is the Companion with everything setup needs: Python, the
ROM analyzer, the Zig compiler, SDL3 and the pinned sources. It needs a 64-bit PC with glibc 2.31 or
newer (Ubuntu 20.04, Debian 11, SteamOS 3 and later), and no Proton or developer tools.

```sh
chmod +x Secret-of-the-Stars-Linux-x64.AppImage
./Secret-of-the-Stars-Linux-x64.AppImage
```

Choose your ROM, then run **Game setup**. It takes about 10 to 40 minutes, once per version. Settings,
saves and the built game go to `~/.local/share/CompanionGames/secret-of-the-stars`, or to
RecompLauncher's data folder when it started the Companion.

RecompLauncher installs the AppImage and runs the same setup by itself (`recomplauncher.json`).

### Make the AppImage

`tools/package_linux.py` runs on Windows or Linux. `tools` prepares the setup folder from pinned
downloads, `image` publishes the Companion and packs the AppImage. `--help` lists the inputs. It
refuses to pack ROMs, saves or generated game code.

### Build from source on Linux

The AppImage above needs none of this.

Install Python 3.11 or newer, Git, Clang, CMake 3.24 or newer, Ninja, and [Rustup](https://rustup.rs/)
with the pinned Rust 1.97.1 toolchain. The first run needs network access for
the pinned dependencies. On Debian or Ubuntu, this installs the build tools and
SDL dependencies for X11 graphics, ALSA audio, and controller detection:

```sh
sudo apt install build-essential git python3 clang cmake ninja-build pkg-config \
  libx11-dev libxext-dev libxrandr-dev libxcursor-dev libxfixes-dev libxi-dev \
  libxkbcommon-dev libgl1-mesa-dev libasound2-dev libudev-dev
rustup toolchain install 1.97.1
```

For native Wayland support, also install `libwayland-dev`, `wayland-protocols`,
`libegl-dev` and `libdecor-0-dev`. See [SDL's Linux dependency notes](https://wiki.libsdl.org/SDL3/README-linux).

Extract the Linux preview source ZIP. From that folder, run setup with the path
to your clean, unheadered **Tecmo Secret of the Stars (USA)** ROM:

```sh
python3 tools/platforms/setup_linux.py "$HOME/Games/Secret of the Stars (USA).sfc"
"$HOME/.local/share/secret-of-the-stars/play.sh"
```

The script builds in your home folder and writes `play.sh` when compilation
finishes. Use `--output /path/to/new-folder` to choose another location and
`--jobs` to change the default of two parallel build jobs. If generation already
finished and you need to retry compilation, pass `--source-build` with the
previous setup folder's `sources` directory and choose a new `--output`.
The game uses the build's writable `native/build` folder for settings and saves.
Keep the ROM at the path you supplied to setup.

### Reuse a prepared native build

Generate the private inputs on a machine with the toolchain from [BUILDING.md](../BUILDING.md).
Use the matching runtime path printed by the helper. This step does not compile a
Windows executable. An existing public-helper build also works as input.

```sh
python tools/build_public_foundation.py --prepare-platform-sources \
  --rom /private/secret-of-the-stars-usa.sfc --output-dir /private/sots-native-build
```

`tools/platforms/prepare.py` checks the receipt, generated sources and pinned
runtime before writing platform build commands. CMake may fetch build
dependencies. Preparation receipts record generation only.

On Linux, place your private generated project, source receipt, architectural C
and matching pinned runtime on that machine. The generated source build retains
its `project/` and `arch_native/` layout. Paths to the runtime and dependencies
must refer to their Linux locations. Install Clang, CMake, Ninja and the SDL3
build dependencies, then run:

```sh
python3 tools/platforms/prepare.py --platform linux \
  --source-build /private/sots-native-build --runtime /private/pinned-runtime \
  --output /tmp/sots-linux-build --configure
cmake --build /tmp/sots-linux-build/build --target SecretOfTheStarsSNESRecomp -j4
```

Launch the resulting executable with `--no-launcher --rom /path/to/your/game.sfc`.
Keep it in a private writable folder so the game can save settings and progress.
Keyboard and gamepad input use SDL.
For a cross-build, pass `--toolchain-file` with a target Linux CMake toolchain.
Use `--sdl-source` to build against a local copy of the pinned SDL3 source.

## Android

The Android app is the same Companion. Choose the ROM, run **Game setup**, then **Play**. Setup generates
and compiles the game on the phone, and later launches reuse it. Keep the app open during setup. The
settings, saves and game of the earlier previews stay in place: the app has the same ID and folders.

The APK contains no ROM or generated game code. Touch controls:

The landscape touch overlay puts a sliding D-pad on the left and the SNES face
buttons on the right. **Tools** opens Journal, Map, Boost and Turbo. The
top-right controls button hides or restores the overlay and remembers your
choice for controller play. Hiding, pausing or losing focus releases held touch
keys. SDL continues to handle physical gamepads. Touches follow the game's
default keyboard mapping, so changing a corresponding key binding also changes
whether the touch control can trigger it.

### Build the app

1. Prepare the private sources as above, then configure the Android build with the pinned SDL3 3.4.10
   source and NDK 28.2.13676358. This is only used to record how each file is compiled:

   ```sh
   python tools/platforms/prepare.py --platform android --configure --ndk <ndk> \
     --source-build /private/sots-native-build --runtime /private/pinned-runtime \
     --sdl-source /private/SDL3-3.4.10 --output /tmp/sots-android
   ```

2. Stage the setup capsule with `tools/platforms/prepare_android_phone.py stage`, export the recipe
   into it with `tools/platforms/android/phone_compile.py`, then write the app's inputs with
   `prepare_android_phone.py finish`. Build `libpython-launcher.so` from both
   `android/python_launcher.c` and `android/digest_snapshot.c` with the pinned Android CPython.
3. Run the `dotnet publish` command that `finish` prints. It needs the .NET 10 SDK with the Android
   workload and the kit's packages (see [Companion/README.md](../Companion/README.md)). Sign with
   your own key.

The game library is built with SDL3 as a shared `libSDL3.so`. The setup worker accepts only the exact
clean USA ROM, and writes the finished module and its receipt to the app's private no-backup folder.
Large dispatch tables are compiled in smaller pieces so they fit in a phone's memory.

EarthBound's Android code was inspected as a behavior reference. Its Java touch
implementation is GPL-licensed, so it was not copied into this repository's
PolyForm code. These small Activities are original implementations. SDL's own
Java code is supplied by the external pinned SDL source tree at build time.

## Checks performed

- **AppImage:** packed and read back; every setup file matched its recorded hash. Its setup script,
  run on Windows with the Windows build of the same compiler, produced a valid Linux x86-64 game from
  the ROM. The finished AppImage has **not been run on a Linux PC**.
- **Android app on the Companion:** compiled. It has **not been run on a phone**. The parts it shares
  with Windows were checked there with a stand-in for the phone's game.
- Earlier previews: the Linux x86-64 game compiled and linked against the Debian glibc sysroot
  using SDL3 with X11 and ALSA support. A single-core software-only Linux VM
  ran 180 frames each from a cold start and a copied battle checkpoint. Both
  runs exited cleanly and rendered offscreen. The battle run produced nonzero
  game audio. Physical playback, desktop graphics drivers, and physical input
  checks remain open.
- A fresh emulator install imported the ROM, built the private ARM64 library,
  and played the opening scene. The optimized compiler also completed a separate
  ARM64 rebuild from the same generated sources and reached the title screen.
  Muted emulator playback checks covered the touch overlay and hide/show behavior.
  Testing setup, audio and
  controller use on a physical Android device remains open.
- To report a problem, include the platform and version, the device or Linux
  distribution, your input device, and the steps to reproduce it. Share text
  diagnostics with personal paths removed. Keep ROMs and saves private.

## Frozen runtime compatibility

The Android adapter verifies the exact pinned desktop-host source before
force-including one Android-only compatibility header. The frozen local turbo
patch accidentally calls a desktop-only OpenGL setter on Android; its preceding
SDL renderer vsync update remains active. The adapter does not modify runtime
caches or affect Windows. A future runtime pin must review or remove this shim.
