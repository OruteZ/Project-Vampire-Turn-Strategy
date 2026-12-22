#!/bin/bash
# lab.sh <tag> [n=100] [seed=1]: how hard each stage is and what each upgrade is worth, from the same games (docs/dev/stage-tools.md).
# 5 games a formation; n=100 on all 20 stages is 10000 games. STAGES="4 6 7" for some. Run again with other tags and seeds, then lab.py <tag> <tag>... reads them together.
D="$(cd "$(dirname "$0")" && pwd)"; mkdir -p "$D/scratch"; out="$D/scratch/$1.tsv"
ids=all; [ -n "$STAGES" ] && ids="s$(echo $STAGES | sed 's/ /,s/g')"
"$D/sp" lab "$ids" "${2:-100}" "${3:-1}" > "$out" && py "$D/lab.py" "$1"
