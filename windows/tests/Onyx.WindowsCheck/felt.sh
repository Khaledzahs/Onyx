#!/bin/bash
# felt.sh run <out> [ids] [--dry] [--turns n] | felt.sh compare <old> <new>
# A request as the owner feels it (Felt.cs), on the build that BIN names: the folder with Onyx.WindowsCheck.exe. Without BIN: this worktree's Release build.
# run spends turns of the owner's plan (--dry: none) and writes <out>/table.md and felt.json. compare takes two folders with one or more runs below them.
W="$(cd "$(dirname "$0")/../.." && pwd)"
B=${BIN:-$W/tests/Onyx.WindowsCheck/bin/Release/net10.0-windows10.0.19041.0}
if [ "$1" = compare ] && [ -n "$3" ]; then "$B/Onyx.WindowsCheck.exe" --latency compare "$2" "$3"; exit; fi
[ "$1" = run ] && [ -n "$2" ] || { sed -n 2,4p "$0"; exit 2; }
out=$2; shift 2; mkdir -p "$out"
# The speech models of the installed Onyx are only read. It waits by itself until no build or check works, and new ones wait for it (stage/slot.sh).
"$B/Onyx.WindowsCheck.exe" --latency "$@" --out "$out" --models "${MODELS:-$LOCALAPPDATA/Onyx/models}" 2>&1 | grep --line-buffered -vE "^(cohere_v2|ggml_|load_backend|  Device |$)" | tee "$out/run.txt"
