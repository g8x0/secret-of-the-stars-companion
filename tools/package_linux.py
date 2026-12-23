"""Package the Companion for Linux x86-64 as one AppImage. ROM-free: players build the game from their own ROM.

The package holds the launcher (Companion/desktop), the pinned authored sources and everything needed to compile them:
CPython, the Zig compiler, the ROM analyzer and SDL3. It never holds generated game code or a compiled game.
Runs on Windows or Linux; file permissions are written into the image, not read from the disk.

Two steps, because the first takes the game's compile recipe from a private build:
  tools      builds SDL3, the analyzer and the Python launcher and stages the setup folder
  image      publishes the launcher and packs the AppImage
See docs/PLATFORMS.md for the inputs.
"""
import argparse
import ast
import hashlib
import json
import os
from pathlib import Path
import re
import shlex
import shutil
import subprocess
import sys
import tempfile
from types import SimpleNamespace
import xml.etree.ElementTree as ET

REPO = Path(__file__).resolve().parents[1]
PLATFORMS = REPO / 'tools/platforms'
sys.path.insert(0, str(PLATFORMS))
import prepare_android_phone as phone  # noqa: E402  (the setup folder is staged by the same code as the Android app's)

TARGET = 'x86_64-linux-gnu.2.31'
MUSL = 'x86_64-unknown-linux-musl'
APPIMAGE_RUNTIME_SHA256 = '2fca8b443c92510f1483a883f60061ad09b46b978b2631c807cd873a47ec260d'  # AppImage/type2-runtime 20251108
ZIG_INCLUDES = {'any-linux-any', 'generic-glibc', 'x86-linux-any', 'x86-linux-gnu', 'x86_64-linux-any', 'x86_64-linux-gnu'}
ZIG_UNUSED = {'lib/libc/mingw', 'lib/libc/wasi', 'lib/libc/darwin', 'lib/libc/freebsd', 'lib/libc/netbsd', 'lib/libc/musl', 'lib/libtsan', 'doc'}
PRIVATE = {'.sfc', '.smc', '.srm', '.sav', '.state', '.pcm', '.token', '.exe', '.dll', '.pdb'}


def run(command, **options):
    print('+', ' '.join(map(str, command))[:200], flush=True)
    subprocess.run(list(map(str, command)), check=True, **options)


def export_recipe(args, capsule, sdl_build):
    """The compile commands CMake gives for Linux, with their inputs copied into the setup folder."""
    build, private, runtime = args.linux_build.resolve(), args.source_build.resolve(), args.runtime.resolve()
    project = private / 'project'
    roots = ((project / 'src/gen', 'generated', 'project/src/gen'), (project / 'recomp', 'generated', 'project/recomp'),
             (private / 'arch_native', 'generated', 'arch_native'), (project, 'capsule', 'repository/native/foundation'),
             (runtime, 'capsule', 'compile/runtime'), (args.sdl_source.resolve() / 'include', 'capsule', 'compile/sdl'),
             (build / 'snesrecomp_rom_identity', 'capsule', 'compile/rom_identity'), (sdl_build, 'capsule', 'compile/sdl_build'))
    copied = set()

    def relocate(raw):
        path = Path(raw).resolve()
        for source, owner, destination in roots:
            if path.is_relative_to(source):
                return owner, (Path(destination) / path.relative_to(source)).as_posix()
        raise ValueError('Compiler input is outside the pinned source folders: ' + raw)

    def copy(source, destination):
        target = capsule / destination
        if destination in copied:
            return
        copied.add(destination)
        if target.exists():
            if target.read_bytes() != source.read_bytes():
                raise ValueError('Two different inputs for ' + destination)
            return
        target.parent.mkdir(parents=True, exist_ok=True)
        if destination.endswith('snesrecomp_rom_identity.h'):   # its first line names the folder it was made in
            content = source.read_text(encoding='utf-8')
            target.write_text(re.sub(r'^/\* Generated from .*?rom_identity\.txt', '/* Generated from rom_identity.txt', content), encoding='utf-8', newline='\n')
        else:
            shutil.copyfile(source, target)

    units, includes = [], set()
    for row in json.loads(subprocess.check_output(['ninja', '-t', 'compdb'], cwd=build)):
        if 'SecretOfTheStarsSNESRecomp.dir' not in row.get('output', '') or Path(row['file']).suffix not in {'.c', '.cpp'}:
            continue
        arguments = shlex.split(row['command'].replace('\\"', '\0').replace('\\', '/').replace('\0', '\\"'))
        flags, rest = [], iter(arguments[1:arguments.index('-MD')])
        for flag in rest:
            if flag.startswith(('--target=', '--sysroot=', '--gcc-toolchain=')):
                continue
            if flag.startswith('-I') or flag in {'-isystem', '-include'}:
                option, raw = ('-I', flag[2:]) if flag.startswith('-I') else (flag, next(rest))
                owner, relative = relocate(raw)
                flags.append([option, owner, relative])
                if owner == 'capsule':
                    includes.add((Path(raw).resolve(), relative, option))
            elif flag.startswith('-D') or flag in {'-O1', '-O2', '-O3', '-w', '-fPIC', '-pthread', '-std=gnu11', '-std=gnu++17'}:
                flags.append(flag)
            else:
                raise ValueError('Unrecognized compiler option: ' + flag)
        owner, relative = relocate(row['file'])
        if owner == 'capsule':
            copy(Path(row['file']).resolve(), relative)
        units.append({'owner': owner, 'source': relative, 'flags': flags})
    if len(units) < 100 or sum(unit['owner'] == 'generated' for unit in units) < 10:
        raise ValueError('The Linux build folder does not describe the game.')
    header = lambda path: path.suffix.lower() in {'.h', '.hpp', '.inc'}
    for folder, relative, option in includes:
        if option == '-include':
            copy(folder, relative)
            continue
        for path in folder.rglob('*'):
            if path.is_file() and header(path) and relocate(str(path))[0] == 'capsule':
                copy(path, relocate(str(path))[1])
    (capsule / 'recipe.json').write_text(json.dumps({'format': 1, 'target': TARGET, 'units': units}, indent=2) + '\n', encoding='utf-8')
    print(f'Recipe: {len(units)} compile units, {len(copied)} inputs')


def zig_files(zig):
    for path in sorted(zig.rglob('*')):
        name = path.relative_to(zig).as_posix()
        if not path.is_file() or any(name == item or name.startswith(item + '/') for item in ZIG_UNUSED):
            continue
        if name.startswith('lib/libc/include/') and name.split('/')[3] not in ZIG_INCLUDES:
            continue
        yield path, name


def build_tools(args):
    capsule = args.setup.absolute()
    host_zig = args.host_zig.resolve(strict=True)
    phone.stage(SimpleNamespace(source_build=args.source_build, runtime=args.runtime, capsule=capsule, python_prefix=args.python))
    tools = capsule / 'bin'
    (tools / 'zig').mkdir(parents=True)
    sdl_build = args.linux_build.resolve() / '_deps/sdl3-build'
    run(['cmake', '--build', args.linux_build, '--target', 'SDL3-static', '--parallel', args.jobs])
    export_recipe(args, capsule, sdl_build)
    (capsule / 'lib').mkdir()
    shutil.copyfile(sdl_build / 'libSDL3.a', capsule / 'lib/libSDL3.a')
    for path, name in zig_files(args.zig.resolve(strict=True)):
        target = tools / 'zig' / name
        target.parent.mkdir(parents=True, exist_ok=True)
        shutil.copyfile(path, target)
    python = args.python.resolve(strict=True)
    shutil.copyfile(python / 'lib/libpython3.14.so.1.0', tools / 'libpython3.14.so.1.0')
    android = PLATFORMS / 'android'
    run([host_zig, 'cc', '-target', TARGET, '-O2', '-s', '-I', python / 'include/python3.14', android / 'python_launcher.c',
         android / 'digest_snapshot.c', python / 'lib/libpython3.14.so.1.0', '-Wl,-rpath,$ORIGIN', '-o', tools / 'python'])
    # Rust's own linker makes the static analyzer, so no Linux system is needed.
    rust = args.runtime.resolve() / 'recompiler-rs'
    target = args.linux_build.resolve().parent / 'analyzer'
    run(['cargo', *([args.rust_toolchain] if args.rust_toolchain else []), 'build', '--release', '--locked', '--target', MUSL,
         '--manifest-path', rust / 'Cargo.toml', '--target-dir', target],
        env=dict(os.environ, CARGO_TARGET_X86_64_UNKNOWN_LINUX_MUSL_LINKER='rust-lld', CARGO_ENCODED_RUSTFLAGS='\x1f'.join([
            '-Cstrip=symbols', f'--remap-path-prefix={rust}=analyzer', f'--remap-path-prefix={Path.home()}=home'])))
    built = [path for path in (target / MUSL / 'release').iterdir() if path.is_file() and path.read_bytes()[:4] == b'\x7fELF' and path.suffix == '']
    if len(built) != 1:
        raise ValueError('Expected one analyzer program: ' + str(built))
    shutil.copyfile(built[0], tools / 'analyzer')
    # The launcher's own SDL3, for the Controller page.
    exports = args.sdl_source.resolve() / 'src/dynapi/SDL_dynapi.sym'
    run(['clang', '--target=x86_64-linux-gnu', '--sysroot=' + os.environ['LINUX_SYSROOT'], '--gcc-toolchain=' + os.environ['LINUX_SYSROOT'] + '/usr',
         '-fuse-ld=lld', '-static-libgcc', '-shared', '-s', '-Wl,-soname,libSDL3.so.0', '-Wl,--version-script=' + str(exports), '-Wl,--whole-archive', capsule / 'lib/libSDL3.a',
         '-Wl,--no-whole-archive', '-lm', '-ldl', '-lpthread', '-o', capsule / 'lib/libSDL3.so.0'])
    shutil.copyfile(PLATFORMS / 'linux/build_game.py', capsule / 'build_game.py')
    shutil.copyfile(android / 'phone_compile.py', capsule / 'phone_compile.py')
    notices = capsule / 'notices'
    notices.mkdir()
    shutil.copyfile(args.zig / 'LICENSE', notices / 'ZIG-LICENSE.txt')
    shutil.copyfile(args.sdl_source / 'LICENSE.txt', notices / 'SDL3-LICENSE.txt')
    shutil.copyfile(python / 'lib/python3.14/LICENSE.txt', notices / 'PYTHON-LICENSE.txt')
    record = json.loads((capsule / 'setup-inputs.json').read_bytes())
    record['first_run_foundation_ini'] = first_run_foundation_ini()
    files = sorted(path for path in capsule.rglob('*') if path.is_file())
    check_private(files)
    record['files'] = {path.relative_to(capsule).as_posix(): phone.sha(path) for path in files if not path.is_relative_to(tools)}
    record['native_tools'] = {path.relative_to(tools).as_posix(): phone.sha(path) for path in files if path.is_relative_to(tools)}
    (capsule / 'bundle.json').write_text(json.dumps(record, indent=2) + '\n', encoding='utf-8')
    print('Setup folder:', capsule)


def first_run_foundation_ini():
    """The same first-run enhancement settings as the Windows build."""
    for node in ast.walk(ast.parse((REPO / 'tools/build_public_foundation.py').read_text(encoding='utf-8'))):
        if isinstance(node, ast.Call) and node.args and isinstance(node.args[0], ast.Constant) and str(node.args[0].value).startswith('[Enhancements]\n'):
            return node.args[0].value
    raise ValueError('First-run settings were not found in the build helper.')


def check_private(files):
    bad = [str(path) for path in files if path.suffix.lower() in PRIVATE or path.name in {'libmain.so', 'SecretOfTheStarsSNESRecomp', 'config.ini', 'setup.json'}
           or 'recomp-ui' in path.as_posix() or path.name.endswith('.generated.c') or path.name == 'native_regions_v2.c']
    if bad:
        raise ValueError('Private or excluded files in the package: ' + ', '.join(bad[:5]))


def is_program(path):
    with path.open('rb') as stream:
        head = stream.read(4)
    return head == b'\x7fELF' or head[:2] == b'#!'


def image(args):
    output, setup = args.output.absolute(), args.setup.resolve(strict=True)
    if output.exists():
        raise ValueError('The output already exists; choose a new name.')
    runtime = args.appimage_runtime.read_bytes()
    if hashlib.sha256(runtime).hexdigest() != APPIMAGE_RUNTIME_SHA256:
        raise ValueError('The AppImage runtime is not the pinned release.')
    version = ET.parse(REPO / 'Companion/Companion.csproj').findtext('.//Version')
    with tempfile.TemporaryDirectory(prefix='sots-') as temporary:
        work = Path(temporary)
        app = work / 'companion'
        run(['dotnet', 'publish', REPO / 'Companion/desktop/Companion.Desktop.csproj', '-c', 'Release', '-r', 'linux-x64', '--self-contained',
             '-o', app, '--nologo', '-v', 'quiet', '-p:PublishSingleFile=true', '-p:DebugType=none'])
        for path in [*app.glob('*.pdb'), *app.glob('*.dbg')]:
            path.unlink()
        shutil.copyfile(setup / 'lib/libSDL3.so.0', app / 'libSDL3.so.0')
        from PIL import Image
        icon = Image.open(REPO / 'Companion/Assets/sots-companion.ico')
        icon.size = max(icon.info['sizes'])
        icon.convert('RGBA').resize((256, 256), Image.LANCZOS).save(work / 'icon.png')
        linux = REPO / 'packaging/linux'
        entries = [('AppRun', linux / 'AppRun', 0o755), ('secret-of-the-stars.desktop', linux / 'secret-of-the-stars.desktop', 0o644),
                   ('secret-of-the-stars.png', work / 'icon.png', 0o644), ('.DirIcon', work / 'icon.png', 0o644),
                   ('recomplauncher.json', REPO / 'recomplauncher.json', 0o644), ('LICENSE', REPO / 'LICENSE', 0o644),
                   ('THIRD_PARTY_NOTICES.md', REPO / 'THIRD_PARTY_NOTICES.md', 0o644), ('COMPANION-NOTICES.md', REPO / 'Companion/THIRD-PARTY-NOTICES.md', 0o644),
                   *((f'licenses/{path.name}', path, 0o644) for path in sorted((REPO / 'licenses').glob('*.*')) if path.is_file())]
        for name, folder in (('companion', app), ('companion/setup', setup)):
            files = [path for path in sorted(folder.rglob('*')) if path.is_file() and '__pycache__' not in path.parts]
            check_private(files)
            entries += [(f'{name}/{path.relative_to(folder).as_posix()}', path, 0o755 if is_program(path) else 0o644) for path in files]
        folders = sorted({'/'.join(name.split('/')[:depth]) for name, _, _ in entries for depth in range(1, name.count('/') + 1)})
        listing = work / 'files.txt'
        with listing.open('w', encoding='utf-8', newline='\n') as stream:
            stream.writelines(f'dir "/{folder}" 0755 0 0\n' for folder in folders)
            stream.writelines(f'file "/{name}" {mode:04o} 0 0 {path.absolute().as_posix()}\n' for name, path, mode in entries)
        packed = work / 'image.squashfs'
        run([args.gensquashfs, '-q', '-j', args.jobs, '-c', 'zstd', '-X', 'level=19', '-F', listing, packed])
        output.parent.mkdir(parents=True, exist_ok=True)
        with output.open('xb') as stream:
            stream.write(runtime)
            with packed.open('rb') as source:
                shutil.copyfileobj(source, stream)
    print(json.dumps({'appimage': str(output), 'version': version, 'bytes': output.stat().st_size, 'sha256': phone.sha(output)}, indent=2))


def main():
    parser = argparse.ArgumentParser(description=__doc__, formatter_class=argparse.RawDescriptionHelpFormatter)
    commands = parser.add_subparsers(dest='action', required=True)
    first = commands.add_parser('tools')
    first.add_argument('--setup', type=Path, required=True, help='New setup folder')
    first.add_argument('--source-build', type=Path, required=True, help='Private public-helper build, for the recipe only')
    first.add_argument('--runtime', type=Path, required=True, help='Its patched runtime')
    first.add_argument('--linux-build', type=Path, required=True, help='Build folder configured by platforms/prepare.py for Linux')
    first.add_argument('--sdl-source', type=Path, required=True)
    first.add_argument('--zig', type=Path, required=True, help='Unpacked Zig for x86_64-linux, for the package')
    first.add_argument('--host-zig', type=Path, required=True, help='The same Zig version for this computer')
    first.add_argument('--python', type=Path, required=True, help='python-build-standalone CPython 3.14 for x86_64-unknown-linux-gnu')
    first.add_argument('--rust-toolchain', help='For example +1.97.1, with the ' + MUSL + ' target')
    second = commands.add_parser('image')
    second.add_argument('--setup', type=Path, required=True)
    second.add_argument('--output', type=Path, required=True, help='New AppImage; name it ...-Linux-x64.AppImage')
    second.add_argument('--gensquashfs', type=Path, required=True, help='From squashfs-tools-ng')
    second.add_argument('--appimage-runtime', type=Path, required=True)
    for command in (first, second):
        command.add_argument('--jobs', type=int, default=4)
    args = parser.parse_args()
    (build_tools if args.action == 'tools' else image)(args)


if __name__ == '__main__':
    main()
