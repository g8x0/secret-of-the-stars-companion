"""Configure a platform build using an existing verified private source build.
No generation, ROM loading, cleanup, installation or publication.
Configuration may let CMake fetch its pinned build dependencies.
"""
from pathlib import Path
import argparse, hashlib, json, platform, re, subprocess
from pathlib import PureWindowsPath

def sha(path): return hashlib.sha256(path.read_bytes()).hexdigest()

def android_sdl_sources(sdl):
    """The folder with SDL's own Java activity; only the pinned SDL3 release is accepted."""
    java=sdl/'android-project/app/src/main/java'
    if not (java/'org/libsdl/app/SDLActivity.java').is_file():raise ValueError('SDL3 Java source missing')
    version=(sdl/'include/SDL3/SDL_version.h').read_text(encoding='utf-8')
    if re.findall(r'^\s*#define SDL_(?:MAJOR|MINOR|MICRO)_VERSION\s+(\d+)',version,re.M)!=['3','4','10']:raise ValueError('Expected pinned SDL3 3.4.10 sources')
    return java

def android_toolchain(ndk):
    return ['-DCMAKE_TOOLCHAIN_FILE='+(ndk/'build/cmake/android.toolchain.cmake').as_posix(),'-DANDROID_ABI=arm64-v8a','-DANDROID_PLATFORM=android-26','-DANDROID_STL=c++_static']

def main():
    p=argparse.ArgumentParser(description=__doc__)
    p.add_argument('--source-build',type=Path,required=True,
                   help='Private output from --prepare-platform-sources or an existing public-helper build')
    p.add_argument('--runtime',type=Path,required=True,help='Matching pinned patched runtime, with submodules')
    p.add_argument('--platform',choices=['linux','android'],required=True)
    p.add_argument('--output',type=Path,required=True,help='Fresh private platform output; existing paths refused')
    p.add_argument('--sdl-source',type=Path,help='Matching SDL3 source including android-project Java')
    p.add_argument('--cmake',default='cmake')
    p.add_argument('--toolchain-file',type=Path,help='Linux cross-compilation CMake toolchain')
    p.add_argument('--ndk',type=Path,help='Android NDK 28.2.13676358 (Android only)')
    p.add_argument('--configure',action='store_true',help='Run the CMake configuration')
    args=p.parse_args();base=args.source_build.resolve();runtime=args.runtime.resolve();out=args.output.absolute()
    receipt = base / 'platform-source-receipt.json'
    prepared_only = receipt.is_file()
    if not prepared_only:
        receipt = base / 'source-build-receipt.json'
    r = json.loads(receipt.read_bytes())
    project = base / 'project'
    expected_status = 'platform_sources_prepared' if prepared_only else 'compiled_unqualified'
    if r.get('status') != expected_status or r.get('public_build') is not True:
        p.error('Supply a private public-helper preparation or compilation receipt')
    if prepared_only:
        actual_files = {path.relative_to(project).as_posix() for path in project.rglob('*') if path.is_file()}
        if actual_files != set(r['project_inputs']):
            p.error('Prepared project file list changed')
        for name, digest in r['project_inputs'].items():
            path = (project / name).resolve(strict=True)
            if not path.is_relative_to(project.resolve()) or sha(path) != digest:
                p.error('Prepared project input changed: ' + name)
    for name,digest in r['authored_inputs'].items():
        if name!='recomp/funcs.h' and sha(project/name)!=digest:p.error('Authored input changed: '+name)
    cache=json.loads((project/'src/gen/.snesrecomp-cache.json').read_bytes())
    for name,digest in cache['outputs'].items():
        if Path(name).is_absolute() or '..' in Path(name).parts or sha(project/'src/gen'/name)!=digest:p.error('Generated input changed: '+name)
    arch=base/'arch_native'/PureWindowsPath(r['architectural_native_generation']['output']).name
    if sha(arch)!=r['architectural_native_generation']['output_sha256']:p.error('Architectural native C differs')
    provenance=r['runtime_source_provenance']
    for name,digest in provenance['patched_sources'].items():
        if sha(runtime/name)!=digest:p.error('Patched runtime input differs: '+name)
    actual=subprocess.check_output(['git','rev-parse','HEAD'],cwd=runtime,text=True).strip()
    if actual!=r['runtime_pin']:p.error('Runtime revision differs')
    if out.exists():p.error('Output already exists; preserve it and choose a fresh path')
    if args.toolchain_file and args.platform != 'linux':
        p.error('--toolchain-file applies to Linux builds; use --ndk for Android')
    if args.platform == 'linux' and args.configure and platform.system() != 'Linux' and not args.toolchain_file:
        p.error('Linux configuration requires a Linux host or an explicit cross-compilation toolchain')
    if args.platform=='android':
        if not args.ndk:p.error('Android requires --ndk')
        if not args.sdl_source:p.error('Android requires --sdl-source (matching SDL3 donor sources)')
        sdl = args.sdl_source.resolve(strict=True)
        try:
            android_sdl_sources(sdl)
        except ValueError as exc:
            p.error(str(exc))
        if not (project/'platforms/application.cmake').is_file():p.error('Prepared source predates Android shared target adapter; use next public-helper source build')
    out.mkdir(parents=True)
    definitions=['-DCMAKE_BUILD_TYPE=Release','-DSNESRECOMP_ROOT='+runtime.as_posix(),'-DSOTS_ARCH_NATIVE_SOURCE='+arch.as_posix(),'-DSNESRECOMP_FRAME_IMPL=HLE','-DSNESRECOMP_EXECUTION_DEFAULT=off','-DSNESRECOMP_ENABLE_NET=OFF']
    if args.platform == 'linux':
        # Use the runtime's hash-pinned SDL3 release unless an explicit donor is supplied.
        definitions.extend(('-DSNESRECOMP_SDL_BACKEND=SDL3', '-DCMAKE_DISABLE_FIND_PACKAGE_SDL3=ON'))
    if args.sdl_source:
        definitions.append('-DSNESRECOMP_SDL3_SOURCE_DIR=' + args.sdl_source.resolve(strict=True).as_posix())
    if args.toolchain_file:
        definitions.append('-DCMAKE_TOOLCHAIN_FILE=' + args.toolchain_file.resolve(strict=True).as_posix())
    if args.platform=='android':
        definitions.extend([*android_toolchain(args.ndk.resolve(strict=True)),'-DSDL_SHARED=ON','-DSDL_STATIC=OFF'])
    command=[args.cmake,'-S',str(project),'-B',str(out/'build'),'-G','Ninja',*definitions]
    plan={'platform':args.platform,'source_receipt_sha256':sha(receipt),'native_generated_sha256':sha(arch),'command':command,'compiled':False,'playable_qualified':False,'scope':'Private native source reuse, not a released platform build. No game data uploaded or bundled by this tool.'}
    (out/'platform-plan.json').write_text(json.dumps(plan,indent=2)+'\n')
    if args.configure:subprocess.run(command,check=True)
    print(json.dumps(plan,indent=2))

if __name__=='__main__':main()
