"""Build the game from the player's ROM inside the Linux Companion package.

Runs in the package's own Python, with its own Zig compiler, ROM analyzer and pinned sources. The package may be a
read-only AppImage: everything written goes to the work folder and the finished build folder. Progress is printed as
SOTS_SETUP:<step>, SOTS_UNITS:<done>/<total> and SOTS_ERROR:<reason> lines, like the Android setup.
"""
import argparse
from concurrent.futures import ThreadPoolExecutor
import hashlib
import json
import os
from pathlib import Path
import re
import shutil
import subprocess
import sys

TARGET = 'x86_64-linux-gnu.2.31'
GAME = 'SecretOfTheStarsSNESRecomp'
ARCHITECTURE_C = 'arch_native/sots_arch78.generated.c'
LEGACY_REGIONS_C = 'project/src/gen/native_regions_v2.c'
# The same first-run settings as the Windows build (tools/build_public_foundation.py), with OpenGL for Direct3D 11.
CONFIG = ('[Graphics]\nRenderer=opengl\nFullscreen=0\nVSync=1\nNewRenderer=0\nWidescreen=0\n'
          '[Sound]\nEnableAudio=1\nAudioFreq=32040\nAudioChannels=2\nAudioSamples=512\n[General]\nAutosave=0\nSkipLauncher=1\n')
STATE_ABI = ('src/foundation_state.c', 'src/foundation_state.h', 'src/game_rtl.c', 'src/game_rtl.h', 'src/variables.h')


def default_jobs():
    """One compiler for each processor, and no more than the free memory allows."""
    count = len(os.sched_getaffinity(0)) if hasattr(os, 'sched_getaffinity') else os.cpu_count() or 1
    try:
        free = int(re.search(r'MemAvailable:\s+(\d+)', Path('/proc/meminfo').read_text()).group(1)) // 1_500_000
    except (OSError, AttributeError):
        free = 4
    return max(1, min(count, free, 12))


def compile_game(recipe, capsule, generated, zig, work, output, jobs):
    import phone_compile
    roots = {'capsule': capsule, 'generated': generated}
    located = lambda owner, relative: str(phone_compile._located(roots, owner, relative))
    env = dict(os.environ, ZIG_GLOBAL_CACHE_DIR=str(work / 'zig-cache'), ZIG_LOCAL_CACHE_DIR=str(work / 'zig-local'))

    def run(command):
        result = subprocess.run(list(map(str, command)), cwd=work, env=env, capture_output=True, text=True, errors='replace')
        if result.returncode:
            lines = (result.stderr or result.stdout).strip().splitlines()
            detail = next((line for line in lines if 'error' in line.lower()), lines[-1] if lines else 'no compiler output')
            raise RuntimeError(f'The compiler stopped with code {result.returncode}: {detail.strip()}')

    tasks = []
    for unit in recipe['units']:
        flags = []
        for flag in unit['flags']:
            flags += [flag] if isinstance(flag, str) else [flag[0], located(flag[1], flag[2])]
        flags += ['-I', located('generated', 'project/src')]
        source = Path(located(unit['owner'], unit['source']))
        split = {ARCHITECTURE_C: phone_compile._architecture_parts, LEGACY_REGIONS_C: phone_compile._legacy_region_parts}
        if unit['owner'] == 'generated' and unit['source'] in split:
            for part in split[unit['source']](source, work):
                # The splitter removes each part before writing the next one; these compile side by side.
                kept = part.with_name('part-' + part.name)
                shutil.copyfile(part, kept)
                tasks.append((kept, flags))
        else:
            tasks.append((source, flags))

    driver = lambda source: [zig, 'c++' if source.suffix == '.cpp' else 'cc', '-target', TARGET, '-g0', '-fno-sanitize=all']
    objects = [work / f'unit-{number:03d}.o' for number in range(len(tasks))]
    print(f'SOTS_UNITS:0/{len(tasks)}', flush=True)
    # The first compiler run fills Zig's cache with the C library; the others then share it.
    (work / 'warm.cpp').write_text('#include <vector>\nint main() { return (int)std::vector<int>().size(); }\n')
    run([zig, 'c++', '-target', TARGET, work / 'warm.cpp', '-o', work / 'warm'])
    with ThreadPoolExecutor(jobs) as pool:
        pending = [pool.submit(run, [*driver(source), *flags, '-c', source, '-o', target])
                   for (source, flags), target in zip(tasks, objects)]
        try:
            for number, task in enumerate(pending, 1):
                task.result()
                print(f'SOTS_UNITS:{number}/{len(tasks)}', flush=True)
        except BaseException:
            pool.shutdown(cancel_futures=True)
            raise
    # A response file, because this many paths can pass the command line limit.
    listing = work / 'objects.rsp'
    listing.write_text('\n'.join('"' + path.as_posix() + '"' for path in objects) + '\n', encoding='utf-8')
    run([zig, 'c++', '-target', TARGET, '-s', '-o', output, '@' + str(listing), capsule / 'lib/libSDL3.a', '-lm', '-ldl', '-lpthread'])


def receipt_for(capsule, bundle, executable):
    source = capsule / 'repository/native/foundation'
    authored = json.loads((source / 'authored-files.json').read_bytes())
    state = (source / 'src/foundation_state.c').read_text(encoding='utf-8')
    version = int(re.search(r'#define FOUNDATION_VERSION (\d+)u', state).group(1))
    identity = re.search(r'FoundationStateIdentity\(void\).*?return "([^"]+)"', state).group(1)
    abi = '\n'.join(authored[name] for name in STATE_ABI) + '\n' + bundle['runtime_pin'] + '\n' + sha256(capsule / 'repository/patches/runtime-foundation.patch')
    return {
        'status': 'compiled_unqualified', 'public_build': True, 'platform': 'linux-x86_64', 'compiler_target': TARGET,
        'version': (source / 'VERSION').read_text().strip(), 'rom_sha256': bundle['rom_sha256'], 'rom_copied': False,
        'runtime_pin': bundle['runtime_pin'], 'executable_sha256': sha256(executable), 'authored_inputs': authored,
        'checkpoint_schema': {'identity': identity, 'writes': version, 'reads': list(range(1, version + 1))},
        'save_compatibility': 'secret-of-the-stars-usa-sram-v1',
        'execution_state_abi_sha256': hashlib.sha256(abi.encode()).hexdigest(),
        'limits': "Compiled on the player's own computer from their own ROM; gameplay qualification remains separate."}


def sha256(path):
    with path.open('rb') as stream:
        return hashlib.file_digest(stream, 'sha256').hexdigest()


def build(args):
    capsule = args.package.resolve(strict=True)
    sys.path.insert(0, str(capsule))
    import build_on_phone
    tools = (args.tools or capsule / 'bin').resolve(strict=True)
    print('SOTS_SETUP:verify', flush=True)
    bundle = build_on_phone.verified_inputs(capsule, tools)
    output, work = args.output.absolute(), args.work.absolute()
    if output.exists():
        raise FileExistsError(f'The build folder already exists: {output}')
    work.mkdir(parents=True)
    os.environ['TMPDIR'] = str(work)
    try:
        inputs = work / 'inputs'
        for name in ('repository', 'runtime'):   # generation writes into its own copy
            shutil.copytree(capsule / name, inputs / name, copy_function=shutil.copyfile)
        generated = args.generated.resolve(strict=True) if args.generated else work / 'generated'
        if not args.generated:
            generated.mkdir()
            build_on_phone.generate(inputs, generated, args.rom.resolve(strict=True), tools / args.analyzer, bundle)
        print('SOTS_SETUP:compile', flush=True)
        staged = work / 'result'
        (staged / 'build').mkdir(parents=True)
        (staged / 'profile').mkdir()
        compiling = work / 'compile'
        compiling.mkdir()
        game = staged / 'build' / GAME
        compile_game(json.loads((capsule / 'recipe.json').read_bytes()), capsule, generated,
                     (args.zig or tools / 'zig/zig').resolve(strict=True), compiling, game, args.jobs or default_jobs())
        header = game.read_bytes()[:20]
        if not header.startswith(b'\x7fELF\x02\x01') or header[18:20] != b'\x3e\x00':
            raise RuntimeError('The compiler did not produce a Linux x86-64 program.')
        game.chmod(0o755)
        (staged / 'profile/config.ini').write_text(CONFIG, encoding='ascii', newline='\n')
        (staged / 'profile/foundation.ini').write_text(bundle['first_run_foundation_ini'], encoding='ascii', newline='\n')
        (staged / 'source-build-receipt.json').write_text(json.dumps(receipt_for(capsule, bundle, game), indent=2) + '\n', encoding='utf-8')
        output.parent.mkdir(parents=True, exist_ok=True)
        shutil.move(staged, output)
    finally:
        shutil.rmtree(work, ignore_errors=True)
    print('Native build complete.', flush=True)


def main():
    parser = argparse.ArgumentParser(description=__doc__)
    parser.add_argument('--package', type=Path, default=Path(__file__).resolve().parent, help='The setup folder of the package')
    parser.add_argument('--rom', type=Path, required=True)
    parser.add_argument('--output', type=Path, required=True, help='New build folder')
    parser.add_argument('--work', type=Path, required=True, help='New temporary folder; removed at the end')
    parser.add_argument('--jobs', type=int)
    # For checking the package on another system.
    parser.add_argument('--tools', type=Path, help=argparse.SUPPRESS)
    parser.add_argument('--zig', type=Path, help=argparse.SUPPRESS)
    parser.add_argument('--analyzer', default='analyzer', help=argparse.SUPPRESS)
    parser.add_argument('--generated', type=Path, help=argparse.SUPPRESS)
    build(parser.parse_args())


if __name__ == '__main__':
    try:
        main()
    except (OSError, ValueError, KeyError, RuntimeError, AttributeError, subprocess.SubprocessError) as error:
        detail = str(error).strip().splitlines()
        print(f'SOTS_ERROR:{detail[-1] if detail else type(error).__name__}', file=sys.stderr, flush=True)
        raise SystemExit(1)
