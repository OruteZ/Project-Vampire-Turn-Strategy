#!/bin/bash
# watch.sh <out.html> <stage> <formation|""> <upgrades|""> <seed> [<stage> ...]: a page that steps through bot games turn by turn (docs/dev/stage-tools.md).
# e.g. watch.sh a.html s9 "comp:archer:3 sword:2 pspear:*" "" 1 s9 "comp:archer:3 sword:2 pspear:*" archer_atk,archer_rng 1
D="$(cd "$(dirname "$0")" && pwd)"; mkdir -p "$D/scratch"; out="$1"; shift
"$D/sp" trace "$@" > "$D/scratch/trace.json" && py "$D/watch.py" "$D/scratch/trace.json" "$out"
