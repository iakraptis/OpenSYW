"""OpenSYW test suite: build, YAML check, then every automated test map, headless.

Usage (from the repository root):
  python run_tests.py                        # build + check-yaml + all maps, headless and in parallel
  python run_tests.py --only start-test,combat-test
  python run_tests.py --no-build --no-check
  python run_tests.py --windowed --only spell-test   # watch one test in a window, at normal speed

The maps are run by the engine's shared runner (engine/tools/run_tests.py): each test map is its own game with no
window (Game.Platform=Null) and no frame-rate cap (Launch.Uncapped=true), several at once. A map passes or fails by
the game's exit code, which testlib.lua sets through the engine's Lua Test API (Test.Pass/Test.Fail); a crash, fatal
Lua error, desync or tick limit also fails it. Every option other than --no-build and --no-check is passed to that
runner (--jobs, --seed, --repeat, --max-ticks...; see its usage). Per-map settings are in tests.json.
Logs, replays and summary.md are written to test-results/<map>/ and test-results/. The maps need the game assets
generated from an original copy of Seven Years War (bot-test and pathing-test are built by the asset installer).
Headless runs don't exercise rendering, effects or sound: check those in the game.
"""
import re
import subprocess
import sys
from pathlib import Path

SDK = Path(__file__).resolve().parent


def build():
    print('Building OpenRA.Mods.Syw ...', flush=True)
    r = subprocess.run(['dotnet', 'build', str(SDK / 'OpenRA.Mods.Syw'), '-c', 'Debug', '--nologo', '-v', 'q'],
                       capture_output=True, text=True)
    errors = sorted({line.strip() for line in r.stdout.splitlines() if ' error ' in line})
    if r.returncode != 0 or errors:
        print('\n'.join(errors) or r.stdout[-2000:])
        return False
    return True


def check_yaml():
    print('Checking YAML ...', flush=True)
    r = subprocess.run(['cmd', '/c', str(SDK / 'make.cmd'), 'test'], cwd=SDK, capture_output=True, text=True,
                       stdin=subprocess.DEVNULL)
    errors = [line for line in r.stdout.splitlines() if re.search(r'error|exception', line, re.I)]
    for line in errors:
        print('  ' + line)
    return not errors


def main():
    args = sys.argv[1:]
    no_build, no_check = '--no-build' in args, '--no-check' in args
    passed_on = [a for a in args if a not in ('--no-build', '--no-check')]
    if '-h' in args or '--help' in args:
        print(__doc__)
    elif not no_build and not build():
        sys.exit('Build failed')

    yaml_ok = True if no_check or '--help' in args or '-h' in args else check_yaml()
    if not yaml_ok:
        print('YAML check FAILED (the maps run anyway)', flush=True)

    r = subprocess.run([sys.executable, str(SDK / 'engine' / 'tools' / 'run_tests.py'), *passed_on], cwd=SDK)
    sys.exit(r.returncode if yaml_ok else 1)


if __name__ == '__main__':
    main()
