#!/usr/bin/env bash
# Raw RGB24 864x486 30 fps frames (HowtoRecorder, rows bottom-first unless ROWS=top-first) -> looping VP8 webm + 8-frame contact sheet.
# tutorial.md 5-1 1: the last frame holds 0.6 s (18 frames), then 6 frames cross-fade into the first. Usage: encode.sh <in.rgb> <out.webm> <sheet.png>
set -euo pipefail
IN="$1"; OUT="$2"; SHEET="$3"
W=864; H=486; FRAME=$((W * H * 3))
SIZE=$(stat -c %s "$IN")
[ $((SIZE % FRAME)) -eq 0 ] && [ "$SIZE" -gt 0 ] || { echo "FAIL $IN is not whole $W x $H frames ($SIZE bytes)"; exit 1; }
N=$((SIZE / FRAME))
TMP="$(mktemp -d)"
trap 'rm -rf "$TMP"' EXIT
head -c "$FRAME" "$IN" > "$TMP/first.rgb"
tail -c "$FRAME" "$IN" > "$TMP/last.rgb"
FLIP=vflip; [ "${ROWS:-bottom-first}" = top-first ] && FLIP=null
RAW=(-f rawvideo -pix_fmt rgb24 -s "${W}x${H}" -r 30)
# 1.2M measured against 2M on a 192-1 frame: no visible difference (docs/dev/howto-clips.md).
ffmpeg -hide_banner -loglevel error -y "${RAW[@]}" -i "$IN" "${RAW[@]}" -stream_loop 5 -i "$TMP/last.rgb" "${RAW[@]}" -stream_loop 5 -i "$TMP/first.rgb" \
  -filter_complex "[0:v]tpad=stop_mode=clone:stop=18[main];[1:v][2:v]blend=all_expr='A*(1-(N+1)/7)+B*(N+1)/7'[fade];[main][fade]concat=n=2:v=1:a=0,$FLIP,format=yuv420p[v]" \
  -map "[v]" -c:v libvpx -b:v "${RATE:-1.2M}" -g 30 -an "$OUT"
TOTAL=$((N + 24))
ffmpeg -hide_banner -loglevel error -y -i "$OUT" -vf "select='not(mod(n\,$(( (TOTAL + 7) / 8 ))))',scale=432:243,tile=4x2" -frames:v 1 "$SHEET"
GOT=$(ffprobe -v error -count_frames -select_streams v:0 -show_entries stream=codec_name,width,height,r_frame_rate,nb_read_frames -of csv=p=0 "$OUT")
AUDIO=$(ffprobe -v error -select_streams a -show_entries stream=index -of csv=p=0 "$OUT" | grep -c . || true)
echo "encode: $GOT audio=$AUDIO input=$N expected=$TOTAL"
[ "$GOT" = "vp8,$W,$H,30/1,$TOTAL" ] && [ "$AUDIO" = 0 ] || { echo "FAIL encoded clip is not vp8 ${W}x${H} 30 fps $TOTAL frames without audio"; exit 1; }
