#!/bin/bash
# macOS build. Produces ./affinity, one self-contained file. Needs the .NET SDK 8 or later (brew install dotnet).
# Internal test use: build.sh --fixture NAME OUTPUT_FILE
set -euo pipefail
root="$(cd "$(dirname "${BASH_SOURCE[0]}")" && pwd -P)"
fail(){ echo "$1" >&2; exit 1; }
[ "$(uname -s)" = Darwin ] || fail 'build.sh is for macOS. On Windows run build.ps1.'
command -v dotnet >/dev/null || fail 'The .NET SDK was not found. Install it (for example: brew install dotnet) and run build.sh again.'
sdk="$(dotnet --version)"; [ "${sdk%%.*}" -ge 8 ] || fail ".NET SDK 8 or later is required, found $sdk."
# Ask the hardware, not the shell: under Rosetta uname reports x86_64 on Apple silicon.
if [ "$(sysctl -in hw.optional.arm64 2>/dev/null)" = 1 ]; then rid=osx-arm64; else rid=osx-x64; fi
for d in "$root/.artifacts" "$root/.artifacts/build"; do
  [ ! -L "$d" ] || fail "Unsafe build directory: $d"
  mkdir -p "$d"
done
fixture=''; entry="$root/affinity"; name=affinity
if [ "${1:-}" = --fixture ]; then
  [ $# -eq 3 ] || fail 'Usage: build.sh --fixture NAME OUTPUT_FILE'
  case "$2" in McpFixture|NativeFixture|WorkflowFixture|MacFixture) ;; *) fail "Unknown fixture: $2";; esac
  fixture="$2"; name="$2"; entry="$3"
elif [ $# -ne 0 ]; then fail 'Usage: build.sh'; fi
[ ! -L "$entry" ] && [ ! -d "$entry" ] || fail "Unsafe launcher path: $entry"
stage="$(mktemp -d "$root/.artifacts/build/XXXXXXXXXXXX")"
export DOTNET_CLI_TELEMETRY_OPTOUT=1 DOTNET_NOLOGO=1
if ! dotnet publish "$root/mac/affinity.csproj" -c Release -r "$rid" -o "$stage/out" --artifacts-path "$root/.artifacts/dotnet/${fixture:-cli}" \
     "-p:AffinityFixture=$fixture" -v quiet >"$stage/build.txt" 2>&1; then cat "$stage/build.txt" >&2; fail 'Build failed'; fi
# Keep the previous executable, like build.ps1, and switch over in one rename.
if [ -e "$entry" ]; then cp -p "$entry" "$stage/previous-$name"; fi
mv -f "$stage/out/$name" "$entry"
echo "Built $entry ($rid; previous executable retained in .artifacts/build/)"
