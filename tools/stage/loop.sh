#!/bin/bash
# loop.sh <tag> [n=20] [seed=1]: n random builds per stage on every stage (STAGES="4 6 7" for some). Output scratch/<tag>.tsv
D="$(cd "$(dirname "$0")" && pwd)"; mkdir -p "$D/scratch"; out="$D/scratch/$1.tsv"
ids=all; [ -n "$STAGES" ] && ids="s$(echo $STAGES | sed 's/ /,s/g')"
"$D/sp" builds "$ids" "${2:-20}" "${3:-1}" > "$out"; wc -l < "$out"
