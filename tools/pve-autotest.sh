#!/usr/bin/env bash
# 自动测试对局（PvE）：与 tools/pve-autotest.cmd 相同，说明见 docs/PVE-TUNING-WORKFLOW.md。
set -euo pipefail
root="$(cd "$(dirname "$0")/.." && pwd)"
jobs=$(( $(nproc) / 2 )); [ "$jobs" -lt 1 ] && jobs=1
compare=""
grep -Eq '^[[:space:]]*[^#[:space:]]' "$root/tuning/pve-candidate.txt" && compare="--compare"
exec dotnet run -c Release --project "$root/server/P1k.PveMatch" -- --seeds 1 --jobs "$jobs" --tuning-file "$root/tuning/pve-candidate.txt" $compare --targets "$root/tuning/pve-targets.txt" --out "$root/results" "$@"
