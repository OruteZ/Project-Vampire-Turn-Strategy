# 사운드

## 경로
- 기획: docs/design 에 아직 없음 (생기면 1순위)
- 기획서: docs/audio/sounds.md
- 코드: Assets/_Project/Scripts/Game/Audio/ (재생), Core/BattleEvent.cs (`BannerKind`·`PopupKind`)
- 구현 기록: docs/dev/sound.md
- 데이터: Assets/_Project/Audio/SoundCatalog.asset (ArtCatalog.sound 에 걸려 있음), UnitLook.sounds, Mixer.mixer. 손본 소리(자르기·어둡게)는 Audio/Edited. 사운드 파일도 Assets/_Project/Audio/ 아래에 둔다 (팩은 모두 Packs/<팩>: 400 Sounds Pack·Free Pack·Free UI Click Sound Effects Pack·Shapeforms CASSETTE·UI SFX Mega Pack. 팩은 .gitignore 하지 않고 커밋한다)

## 결정
| 결정 | 상태(시험 중/확정 후보) | 날짜 | 출처(이슈·사용자 원문) |
|---|---|---|---|
| 사운드는 카탈로그의 타입 있는 필드로 고르고, 이름(문자열)으로 찾지 않는다 | 시험 중 | 2026-11-09 | #105 "확장 가능하게 이름으로 부르는 짓거리같은거 하지말고" |
| 한 상황 = 한 소리. 칸마다 클립 하나, 변형을 돌리지 않는다. 여러 개였던 칸은 첫 클립을 남겼다 (docs/audio/sounds.md 1) | 시험 중 | 2026-12-01 | #105 "효과음이 여러개가 랜덤으로 나오는거 별로야. 정해진 상황에서는 하나의 소리만 나게 해줘" |
| 믹서 하나(Master › Music · Ambience · SFX › UI · Battle · Units). 그룹은 `SoundCatalog.groups` 타입 칸으로 잇고, 설정 창 음량은 믹서 볼륨으로 (곱하던 것을 옮김) | 시험 중 | 2026-12-02 | #105 "믹서 작업 진행해줄 수 있나?" → 그룹 나누기·음량 설정을 믹서로 |
| 효과음(UI·전투·유닛)은 한 저역 통과를 지난다, 처음 4 kHz, `SoundCatalog.effectsCutoffHz` 로 플레이 중에 맞춘다. 쨍한 칸을 하나씩 어둡게 만들던 것(Audio/Edited)을 일반 규칙으로 | 시험 중 | 2026-12-03 | #105 "일정 HZ 이상이면 다 하이를 깎는 방향으로 가자" |
| 원본 재배포만 막는 무료 팩(400 Sounds Pack)은 git 에 올린다 (Assets/_Project/Audio/Packs/). Asset Store 팩은 UPackage 로 git 밖 | 시험 중 | 2026-11-10 | #105 "깃에 넣은건 정확히는 배포가 아니지" |

## 맡길 때
- 모델: 칸 더하기·연결은 sonnet, 사운드 방향·목록은 opus
- 함정: 한 상황 = 한 소리 — 칸(`Cue`)은 클립 하나뿐이다. 변형·피치 흔들기를 다시 넣지 않는다
- 함정: 같은 순간에 두 소리가 겹치지 않게. 피해 팝업·뱀파이어 회복 팝업은 소리가 없다 (맞음·흡혈 소리가 이미 난다)
