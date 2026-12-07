#!/usr/bin/env bash
# Dev build of the Avalonia client (src/ArwDeck.Desktop) for Linux and macOS, no installer. Examples:
#   ./dev_build.sh                 build for this machine's OS, then run it
#   ./dev_build.sh -linux          Linux target   (runs it only when this machine is Linux)
#   ./dev_build.sh -macos          macOS target   (runs it only when this machine is a Mac)
#   ./dev_build.sh -all            both targets   (compiles the other OS's build to check it, runs the native one)
#   ./dev_build.sh -release        Release instead of Debug
#   ./dev_build.sh -norun          build only
#   ./dev_build.sh -clean          clean first (stale bin/obj)
#   ./dev_build.sh -- ~/photos     anything after -- is passed to the app (e.g. a folder to open)
# This machine's OS builds in place (fast, incremental: bin/<config>/net10.0/arwdeck). The other OS is published
# self-contained into dist-dev/<rid>/ (it can't run here, but a compile or packaging error shows up).
# From Windows (Git Bash) nothing can run, so -all / -linux / -macos only compile-check those targets.
# For installers use installer/desktop/build.sh (or installer\build.ps1 on Windows).
set -euo pipefail

config=Debug; run=1; clean=0; linux=0; mac=0; args=()
while [ $# -gt 0 ]; do
  case "$1" in
    -linux|--linux) linux=1 ;;
    -macos|--macos|-mac|--mac) mac=1 ;;
    -all|--all) linux=1; mac=1 ;;
    -release|--release) config=Release ;;
    -norun|--norun) run=0 ;;
    -clean|--clean) clean=1 ;;
    --) shift; args=("$@"); break ;;
    -h|-help|--help) sed -n '2,12p' "$0" | sed 's/^# \{0,1\}//'; exit 0 ;;
    *) echo "unknown option: $1 (see ./dev_build.sh --help)" >&2; exit 1 ;;
  esac
  shift
done

root=$(cd "$(dirname "$0")" && pwd)
proj="$root/src/ArwDeck.Desktop/ArwDeck.Desktop.csproj"
case "$(uname -s)" in
  Linux) host=linux ;;
  Darwin) host=osx ;;
  MINGW*|MSYS*|CYGWIN*) host=windows ;;   # Git Bash: nothing here can run, but both targets can be compile-checked
  *) echo "unsupported OS: $(uname -s)" >&2; exit 1 ;;
esac
case "$(uname -m)" in x86_64|amd64) arch=x64 ;; arm64|aarch64) arch=arm64 ;; *) echo "unsupported CPU: $(uname -m)" >&2; exit 1 ;; esac
[ $linux -eq 0 ] && [ $mac -eq 0 ] && { [ $host = osx ] && mac=1 || linux=1; }

# A running dev copy keeps its files busy.
pkill -f "$root/src/ArwDeck.Desktop/bin/" 2>/dev/null && echo "Closed running dev instance" || true

[ $clean -eq 1 ] && dotnet clean "$proj" -c "$config" -v q -nologo

native=0
for target in linux osx; do
  [ $target = linux ] && [ $linux -eq 0 ] && continue
  [ $target = osx ] && [ $mac -eq 0 ] && continue
  if [ "$target" = "$host" ]; then
    echo "Building $config ($target-$arch)..."
    dotnet build "$proj" -c "$config" -v q -nologo
    native=1
  else
    # Other OS: any CPU of that OS will do for a compile check; use this machine's arch.
    echo "Publishing $config for $target-$arch (compile check, can't run here)..."
    dotnet publish "$proj" -c "$config" -r "$target-$arch" --self-contained -p:IncludeAiModel=false -o "$root/dist-dev/$target-$arch" -v q -nologo
  fi
done

if [ $run -eq 1 ] && [ $native -eq 1 ]; then
  exe="$root/src/ArwDeck.Desktop/bin/$config/net10.0/arwdeck"
  echo "Starting $exe"
  exec "$exe" "${args[@]+"${args[@]}"}"
fi
