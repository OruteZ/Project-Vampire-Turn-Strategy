# 전투 음악 원본 (#185)

`Assets/_Project/Audio/Music/battle_calm.ogg`·`battle_tense.ogg` 를 만든 자리. 규칙은 `docs/audio/sounds.md` 2절, 판단은 `docs/areas/audio.md`.

| 칸 | Suno 곡 | 분석 | 자른 자리 |
|---|---|---|---|
| calm | 43aa8552-a723-4518-a155-9fc4dada6503 (v6-mini, 생성) | `calm_43aa8552.analysis.json` 69.8 BPM · D 단조 | 첫 마디(0.200 초)부터 40 마디, 늘임 0.984~1.016 |
| tense | 56d9cf1a-7ac1-43e0-9628-10a74d549185 (calm 의 커버) | `tense_56d9cf1a.analysis.json` 반 박으로 잡혀 `--group 8` | 첫 마디(0.222 초)부터 40 마디, 늘임 1.013~1.016 |

무료 플랜이라 WAV 를 못 받아 MP3 로 받았다. 루프는 70 BPM · 40 마디 · 44.1 kHz 스테레오 6,048,000 샘플이고, git 무게 때문에 OGG(q7)로 넣는다.

스타일 문구:
- calm: Dark medieval folk underscore, tense, patient and brooding, slow creeping dread, sustained low cello and contrabass drone, distant hurdy-gurdy fragments, sparse muffled frame drum heartbeat on beat one, 72 BPM, 4/4, D minor, steady dynamics without a big climax, small ensemble, dry intimate mix, loopable game background music, instrumental, no choir, no snare
- tense (커버): Dark medieval folk battle music, urgent and relentless, the hunt has begun, driving sixteenth-note low cello and contrabass ostinato, double-time muffled frame drum pulse, hurdy-gurdy drone, rising string tremolo, 72 BPM, 4/4, D minor, denser but not louder, no big climax, small ensemble, dry intimate mix, loopable game background music, instrumental, no choir, no snare

다시 만들기:

```
py tools/audio/music_loop.py cut calm.mp3 tools/audio/music/calm_43aa8552.analysis.json --bpm 70 --bars 40 --start-bar 0 --out calm.wav
py tools/audio/music_loop.py cut tense.mp3 tools/audio/music/tense_56d9cf1a.analysis.json --bpm 70 --bars 40 --group 8 --start-bar 0 --out tense.wav
ffmpeg -i calm.wav -c:a libvorbis -q:a 7 Assets/_Project/Audio/Music/battle_calm.ogg
```
