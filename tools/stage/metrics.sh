#!/bin/bash
# metrics.sh <tag> [n=30] [seed=1]: fun and achievement metrics per stage (docs/dev/stage-metrics.md).
# Plays the same n random builds per stage with the bot at three strengths (SP_SAMPLES 1, 10, 100), then prints the table.
# The same builds also go to two restricted bots (SP_PERSONA hold, nokill) at 100 samples.
# CURVE=<games> also plays that many builds per stage for win-probability curves (first 6 wins, 8 games played on from every turn; several minutes a win, about two hours in all at CURVE=16).
D="$(cd "$(dirname "$0")" && pwd)"
for s in 1 10 100; do SP_SAMPLES=$s "$D/loop.sh" "$1-$s" "${2:-30}" "${3:-1}" >/dev/null; done
for p in hold nokill; do SP_PERSONA=$p SP_SAMPLES=100 "$D/loop.sh" "$1.$p" "${2:-30}" "${3:-1}" >/dev/null; done
[ -n "$CURVE" ] && SP_SAMPLES=100 SP_CURVE=8 "$D/loop.sh" "$1.curve" "$CURVE" "${3:-1}" >/dev/null
py "$D/metrics.py" "$1"
