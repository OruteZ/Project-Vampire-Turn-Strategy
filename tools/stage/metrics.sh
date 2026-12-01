#!/bin/bash
# metrics.sh <tag> [n=30] [seed=1]: fun and achievement metrics per stage (docs/dev/stage-metrics.md).
# Plays the same n random builds per stage with the bot at three strengths (SP_SAMPLES 1, 10, 100), then prints the table.
D="$(cd "$(dirname "$0")" && pwd)"
for s in 1 10 100; do SP_SAMPLES=$s "$D/loop.sh" "$1-$s" "${2:-30}" "${3:-1}" >/dev/null; done
py "$D/metrics.py" "$1"
