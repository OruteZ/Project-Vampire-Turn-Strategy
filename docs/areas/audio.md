# 사운드

## 경로
- 기획: docs/design 에 아직 없음 (생기면 1순위)
- 기획서: docs/audio/sounds.md
- 코드: Assets/_Project/Scripts/Game/Audio/ (재생), Core/BattleEvent.cs (`BannerKind`·`PopupKind`)
- 구현 기록: docs/dev/sound.md
- 데이터: Assets/_Project/Audio/SoundCatalog.asset (ArtCatalog.sound 에 걸려 있음), UnitLook.sounds, Mixer.mixer. 손본 소리(자르기·어둡게)는 Audio/Edited. 사운드 파일도 Assets/_Project/Audio/ 아래에 둔다 (팩은 모두 Packs/<팩>: 400 Sounds Pack·Free Pack·Free UI Click Sound Effects Pack·Shapeforms CASSETTE·UI SFX Mega Pack. 팩은 .gitignore 하지 않고 커밋한다)
- 메타데이터: `py tools/audio/scan.py` (약 50초) → `tools/audio/sounds.tsv`(측정, 통째로 다시 씀)·`tools/audio/tags.tsv`(재질·동작·강도)·`docs/_temp/sound-meta-176/browse.html`(찾아보기, git 밖). 한 파일 공진 진단은 `--diagnose <wav>`, 자체 검사는 `--selftest`. 팩을 넣거나 칸을 바꾸면 다시 돌려 커밋한다. 사운드를 찾을 때의 순서는 `sound-catalog` 스킬
- 믹싱: `py tools/audio/mix.py` (들리는 대로 재고 볼륨 제안, 믹서 페이지 `docs/_temp/sound-201/index.html`) → `tools/audio/mix.tsv` → 에디터 도구 모음 › 사운드 › "mix.tsv 볼륨 넣기". 쓰는 법은 docs/dev/sound.md "믹싱"

## 결정
| 결정 | 상태(시험 중/확정 후보) | 날짜 | 출처(이슈) |
|---|---|---|---|
| 사운드는 카탈로그의 타입 있는 필드로 고르고, 이름(문자열)으로 찾지 않는다 | 확정 후보 | 2026-11-09 | #105 |
| 한 상황 = 한 소리. 칸마다 클립 하나, 변형을 돌리지 않는다. 여러 개였던 칸은 첫 클립을 남겼다 (docs/audio/sounds.md 1) | 시험 중 | 2026-12-01 | #105 |
| 믹서 하나(Master › Music · Ambience · SFX › UI · Battle · Units). 그룹은 `SoundCatalog.groups` 타입 칸으로 잇고, 설정 창 음량은 믹서 볼륨으로 (곱하던 것을 옮김) | 시험 중 | 2026-12-02 | #105 |
| 효과음(UI·전투·유닛)은 한 저역 통과를 지난다, 처음 4 kHz, `SoundCatalog.effectsCutoffHz` 로 플레이 중에 맞춘다. 쨍한 칸을 하나씩 어둡게 만들던 것(Audio/Edited)을 일반 규칙으로 | 시험 중 | 2026-12-03 | #105 |
| 맞을 때는 층을 쌓는다: 공격(휘두름, 기본 whoosh_1) + 파열음(`UnitSounds.impact`, 기본 punch_3) + 맞음. 칸은 여전히 클립 하나, 층 = 같은 순간에 늘 같이 나는 칸 | 시험 중 | 2026-12-08 | #176 |
| 맞을 때 층마다 늦춤(레이백): 공격 0 · 파열음 80 · 맞음 40 ms 로 시작(whoosh_1 꼭대기 약 80 ms 에 파열음을 맞춤), `SoundCatalog.hitLayback` 에서 플레이 중에 맞춘다 | 시험 중 | 2026-12-08 | #176 |
| 사운드 메타데이터는 저장소 TSV 두 장(측정표·태그표)에 둔다. Unity 에셋 라벨은 쓰지 않는다 | 시험 중 | 2026-12-08 | #176 |
| 사람 태그는 이름 낱말 추정 + 지금 쓰는 소리·고를 후보만 손으로. 고친 줄은 `by` 를 `사람` 으로 하면 측정기가 덮어쓰지 않는다 | 시험 중 | 2026-12-08 | #176 |
| 측정기는 보고만. 경고(앞 무음·저역 통과)가 걸려도 지금 쓰는 소리는 그대로 두고, 12-08 재점검 후보도 쓰지 않는다. 사용자가 바꾸자고 한 칸만 바꾼다. 손볼 때는 Audio/Edited 에 복사본으로, 원본 팩은 그대로 | 시험 중 | 2026-12-22 | #201 |
| 사운드를 찾을 때는 항상 측정표·태그표를 먼저 본다 (`sound-catalog` 스킬). 폴더를 뒤지거나 이름으로 짐작하지 않는다 | 시험 중 | 2026-12-08 | #176 |
| 전투 음악은 같은 BPM·같은 길이의 두 곡(잔잔·급함)을 늘 함께 돌리고, 분위기가 바뀌면 다음 마디선에서 반 박(`BarMusic.fadeBeats`) 등전력 크로스페이드. 급함 = 달이 관 열리는 달 - 1 이상이거나 뱀파이어가 깨어 있음 (docs/audio/sounds.md 2) | 시험 중 | 2026-12-11 | #185 |
| 수노로 만든 곡은 원본을 Packs/Suno(mp3, 수노에서 받은 그대로)에, 잘라 쓰는 조각을 Audio/Edited 에 둔다. 조각은 -20 LUFS 로 맞추고 가져오기 normalize 를 끈다(켜면 피크 0 dB 로 다시 올라가 팩 소리보다 약 10 dB 커진다) | 시험 중 | 2026-12-16 | #195 |
| 칸 크기는 게임에서 들리는 대로(저역 통과·칸 볼륨 뒤) 순간 라우드니스로 재 묶음마다 목표에 맞춘다. 목표 표는 sounds.md 7, 칸 볼륨은 `tools/audio/mix.tsv` 그대로 쓴다. 맞을 때 세 층 합은 피크 -1 dBFS 아래 | 확정 후보 | 2026-12-22 | #201 |
| 결과 창 전용 칸 셋: 두루마리(`reportUnroll`, 종이 구기는 소리) · 불(`reportBurn`, 셋을 합친 조각) · 피(`reportBlood`, 철퍽 + 물방울 셋). 피에 때리는 소리는 쓰지 않는다. 조각은 Audio/Edited/ending_*.wav, 큰 피와 작은 방울이 떨어지는 시각(battle-hud.md 5-7)에 맞춰 잘랐다. 시각을 바꾸면 조각도 다시 만든다 | 시험 중 | 2026-12-22 | #207 |
| 관 열림은 돌 뚜껑 대신 박쥐 날갯짓 칸(뱀파이어가 박쥐로 나온다), 아군 처형은 소리 없음 | 시험 중 | 2026-12-19 | #201 |
| 증원 부름·증원 배치 턴 소리는 수노 곡 하나(Packs/Suno/reinforce_calls.mp3, 무료 요금제)에서 자른 두 조각. 증원 부름은 아군 증원을 여는 트리거가 켜질 때의 `ReinforcementCalled` 이벤트로 난다 | 시험 중 | 2026-12-19 | #201 |
| 원본 재배포만 막는 무료 팩(400 Sounds Pack)은 git 에 올린다 (Assets/_Project/Audio/Packs/). Asset Store 팩은 UPackage 로 git 밖 | 확정 후보 | 2026-11-10 | #105 |

## 맡길 때
- 모델: 칸 더하기·연결은 sonnet, 사운드 방향·목록은 opus
- 함정: 한 상황 = 한 소리 — 칸(`Cue`)은 클립 하나뿐이다. 변형·피치 흔들기를 다시 넣지 않는다
- 측정표 칸: `lead_ms` 피크-30 dB 에 닿기까지(팩 파일 앞은 디지털 무음이 아니라 피크보다 40~50 dB 낮은 잡음이다), `attack_ms` 거기서 피크-6 dB 까지, `tail_ms` 피크에서 -40 dB 까지, `lufs` BS.1770 0.4초 창 최대(더 짧으면 전체 평균), `above_cut` effectsCutoffHz 위 에너지 몫, `eff_lufs` = lufs + Cue 볼륨. 경고 기준은 scan.py 맨 위 상수(`LEAD_WARN_MS`·`CUT_WARN`·`LOUD_WARN_DB`·`ONSET_DB`)
- 함정: 공진 의심을 칸으로 두지 않는다. 전체에 돌리면 40% 가 걸린다(하프시코드·물방울처럼 음정 있는 소리의 배음). `--diagnose` 로 한 파일씩 본다
- 함정: 피크 칸은 없다. 팩 파일 86% 가 0 dB 바로 밑으로 맞춰져 있어 크기 비교는 LUFS 로만
- 함정: 같은 순간에 두 소리가 겹치지 않게(정해 둔 층만 예외: 맞을 때 공격·파열음·맞음, 대역·역할을 나눠 고른다). 피해 팝업·뱀파이어 회복 팝업은 소리가 없다 (맞음·흡혈 소리가 이미 난다)
- 함정: 믹싱은 들리는 대로 잰다. 팩 파일 측정값(`lufs`)만 보면 저역 통과에 깎이는 소리(구매 Pop_Coin: 원본 -16, 게임에서 -36)를 놓친다. 맞을 때 세 층은 따로는 멀쩡해도 합치면 피크가 0 dBFS 를 넘었다(+4.8, #201)
- 함정: 수노 무료(Basic) 요금제로 만든 곡은 수노 약관상 비상업용만 된다. 출시 빌드에 넣으려면 유료 요금제로 다시 만든다. 무료 요금제는 WAV 를 못 받고 mp3 한 곡에 다운로드 크레딧 1개(월 5개), 3~5초 효과음(Sounds)·제외 스타일도 안 된다
