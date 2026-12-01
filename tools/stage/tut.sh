#!/bin/bash
# tut.sh <tag>: on each unit's unlock stage, 20 random builds that field two of it against 20 that leave it out.
D="$(cd "$(dirname "$0")" && pwd)"; out="$D/scratch/$1"; rm -f "$out".*
for p in sword:s3 archer:s4 gravedigger:s6 shield:s7 scout:s8 doctor:s10 lamp:s11 knight:s12 crossbow:s13 hunter:s14 headsman:s16 inquisitor:s17; do k=${p%%:*}; s=${p##*:}
  ( SP_FORCE=$k "$D/sp" builds $s 20 11 > "$out.$k.with" 2>/dev/null ) &
  ( SP_BAN=$k "$D/sp" builds $s 20 12 > "$out.$k.without" 2>/dev/null ) &
done; wait
for f in "$out".*.with; do k=$(basename "$f" | cut -d. -f2)
  for w in with without; do awk -F'\t' -v k=$k -v w=$w '{n++; won+=$5; if($5){lost+=$6}; b+=$8; h+=$9; t+=$10; l+=$15; g+=$16} END{printf "%-12s %-8s win %2d/%2d  lost %.1f  bury %.1f heal %.1f trap %.1f lamp %.1f mound %.1f\n", k, w, won, n, (won?lost/won:0), b/n, h/n, t/n, l/n, g/n}' "$out.$k.$w"; done; done
