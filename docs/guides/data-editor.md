# 게임 데이터 (GameData.json)

병종 능력치·강화, 하수인, 달·흡혈·치료 규칙 수치, 장(지도·적·예시 편성·보상)은 코드도 ScriptableObject 도 아닌 JSON 한 파일 **`Assets/_Project/Data/GameData.json`** 에 있다. 게임, EditMode 시험, 봇 도구(`tools/stage/sp`)가 모두 이 파일을 읽는다. 텍스트 편집기로 고치면 되고 Unity 에디터는 필요 없다.

출처: 요청 001, 이슈 #19, JSON 으로 옮김 #172 (2026-12-02)

## 고치고 확인하기

1. `GameData.json` 을 텍스트 편집기로 고친다.
2. 확인: `tools/stage/sp validate` (에디터 없이, "valid" 가 나와야 한다). 에디터에서는 `VampireSpawn > 도구 모음 > 데이터 검사` 가 콘솔에 같은 목록을 찍는다.
3. 게임은 다음 재생부터 새 값으로 돈다. Unity 창이 뒤에 있으면 파일 변경을 아직 못 봤을 수 있다: 창을 한 번 앞으로 가져오거나 `AssetDatabase.Refresh()`.
4. 줄 맞춤을 처음 모양으로 되돌리려면(손으로 크게 고친 뒤) 에디터에서 `unity command --project-path <트리> script eval --file tools/data/dump.cs`. 지금 데이터를 같은 모양으로 다시 쓴다.

읽다 틀리면(쉼표 빠짐, 모르는 칸 이름, 없는 기술 이름) 게임 콘솔과 `sp` 가 `GameData.json 12행: ...` 또는 `GameData.json .Stages[3].Enemies[2]: 모르는 칸 "Atck"` 처럼 자리를 알려 준다. 칸 이름이 틀리면 조용히 넘어가지 않는다.

## 파일 모양

칸 이름은 규칙 코드(`Core/GameDataTypes.cs`, `Core/DataSet.cs`)의 필드 이름 그대로다. 빠진 칸은 0·없음·빈 목록이 된다. 기술·등급·목표 같은 선택지는 이름으로 쓴다.

| 칸 | 내용 |
|---|---|
| `Rules` | 흡혈 회복 `DrainHeal`, 보름달 `MoonMax`, 관 열림 `MoonWake`, 치료 거리 `MendRange` |
| `Types` | 병종. 한 줄에 하나. 목록 순서가 병영 카드·편성 목록 순서. `Tier`(`Peasant` `Regular` `Knight` `Hunter`), `Pop` 인구, `Hp` `Atk` `Def` `Mov` `Rng`, `Bane` 은탄(`Bolt`)을 쏠 때 더하는 공격, `Heal` 치료량, `UnlockAt` 처음 쓰는 장 번호, `Skills` 처음부터 가진 기술 이름 목록 |
| `Upgrades` | 강화. `Unit` 병종 key, `Id`, `Cost`, `Mod`(더하는 능력치), `Ability`(주는 기술, 없으면 `None`). 한 병종의 강화 순서가 갈래 순서 |
| `Minions` | 하수인. `Key`, `Hp` `Atk` `Def` `Mov` `Rng` |
| `Stages` | 장. 목록 순서가 캠페인 순서, 0번은 데모. 아래 표 |

장 칸:

| 칸 | 내용 |
|---|---|
| `Id` | 저장이 클리어를 기억하는 id. 첫 장은 `demo` |
| `Units` | 데모·서장·시험 장만: 출전 병종 key, 배치 화면 목록 순서. 원정 장(1~20장)은 두지 않는다: 해금한 병종(`Types[].UnlockAt`)이 모두 출전한다 |
| `Pop` `Silver` `Reward` | 인구, 처음 주는 은(은 기술에 쓴다), 클리어 금화 |
| `Goal` | `Boss` `Defense` `Escort` (docs/systems/goals.md). `Spots` 지킬 칸·목적지, `Hold` 버틸 턴, `Escort` 호위 유닛(`Hp` `Def` `Mov` `Start`) |
| `Bonus` | 추가 목표 `Type`(`Turns` `NoEat` `AllMinions` `Losses`), `Value`, `Gold` 금화 |
| `Boss` | 뱀파이어 `Hp` `Atk` `Def` `Mov` `Heal`, 체력 칸마다 기믹 하나 `Bars`(예: `["Shield", "Shield"]`, `Hp` 는 한 칸의 체력. 비면 한 칸에 기믹 없음), 칸이 빌 때 물러날 자리 `Perches`, 마지막 자리에서 버티는지 `Stands`(예 `true`), 무덤 자리 `Graves` (docs/systems/boss-gimmicks.md) |
| `Demand` | 피의 요구량, 첫 보름달의 인구. 비우면 한 명 (docs/systems/full-moon.md 11) |
| `Map` | 지도. 한 행에 한 줄. `.` 평지, `#` 벽(이동·사격 막음), `_` 틈(이동만 막음), `X` 전장 밖(울타리·경계벽 너머의 배경), `T` 화톳불, `S` 햇빛, `d` 배치 구역, `,` 거친 땅 |
| `Looks` | 틈 칸의 꾸미기 모습(`.` 기본, `~` 물, `_` 낭떠러지, `=` 낮은 담, `-` 평지). 비우면 모두 기본. 규칙은 안 바뀐다 (docs/art/stage-dressing.md 8) |
| `Enemies` | 적. `{"Kind": "skeleton", "Col": 2, "Row": 1}`. `Kind` 는 하수인 key 또는 `vampire`. 목록 순서가 하수인 행동 순서. 더 쓸 수 있는 칸: `Arrive` 증원 턴, `Wave` 트리거 id, `Stance`(`Charge` 기본, `Guard` 경계, `Hold`), `Alert` 깨는 거리, `Group` 경계 묶음, `Horn` 나팔로 깨울 묶음 (docs/systems/waves.md, triggers.md) |
| `Sample` | 배치 화면의 예시 편성 `{"Kind": "sword", "Col": 4, "Row": 6}`. 배치 구역 안 |
| `Triggers` `Doors` `Reinforcements` | 트리거(`Id`, `Kind` `Turn`/`Reach`/`Kills`, `Value`, `Hexes`), 문(`Hexes`, `Trigger`), 증원 배치(`Trigger`, `Pop`, `Silver` 가져오는 은, `Hexes`). 칸은 `{"Col": 3, "Row": 5}` (docs/systems/triggers.md, reinforce.md) |

검사(`Core/DataSet.cs` `Validate`)가 보는 것: 지도 행 길이·모르는 칸, 뱀파이어 수, 벽·틈 위의 적, 모습 칸, 없는 병종·적 key, 배치 구역 밖이나 못 쓰는 병종의 예시 편성, 겹치는 칸·id·key, 첫 장 데모, 체력 0, 관 열림 > 보름달, 치료 거리 0, 경계가 아닌 묶음 적, 지도 연결·트리거·문·증원(docs/dev/stage-tools.md "지도 검증기").

## 문장과 모습은 따로

- **문장.** 병종 이름·글자·설명, 강화 이름·설명, 하수인 이름·카드 설명, 장 번호·제목·소개·보스 이름은 JSON 이 아니라 문자열 표 `Text` 에 있다(`Assets/_Project/Localization/Tables/`). 키는 key·id 에서 만든다: `unit.<key>.name|glyph|desc`, `upgrade.<id>.name|desc`, `<minion key>.name|glyph`, `unit.card.<minion key>Note`, `stage.<id>.label|title|brief|boss|place|escort`. 고치는 곳은 `Window > Asset Management > Localization Tables` (docs/ui/localization.md).
- **모습.** 병종·하수인의 모델·무기·아이콘은 ScriptableObject 에 남아 있다: `Assets/_Project/Art/Units/*.asset` (UnitLook), `Assets/_Project/Art/ArtCatalog.asset` 의 `allyLooks`·`minionLooks`.
- 씬은 `Assets/_Project/Data/GameData.asset` 을 가리키고, 그 에셋이 `GameData.json` 을 가리킨다. 숫자는 이 에셋에 없다.

## 새 병종·하수인·장 더하기

병종·하수인은 코드가 아니라 문자열 `key` 로 찾는다. 기존 기술·능력치로 되는 병종이면 코드 없이 더할 수 있다.

1. 비슷한 병종(하수인, 장) 줄을 복사해 `key`(장은 `Id`)를 새 이름으로 고친다(영문). 병종이면 강화 셋도 복사해 `Unit` 과 `Id`(`<key>_...`)를 고친다.
2. 수치·등급·인구·해금 장·기술·강화를 고친다. `Types` 순서가 병영 카드·편성 목록 순서다.
3. 문장 표에 이름·글자·설명(강화 이름·설명, 장 제목·소개)을 쓴다.
4. 모습: `Assets/_Project/Art/Units/` 의 UnitLook 하나를 복제해 `key` 를 같게, 모델·무기·`icon`(Synty UI 스프라이트 이름)을 고르고, `ArtCatalog.asset` 의 `allyLooks`(하수인은 `minionLooks`)에 넣는다. 아이콘 스프라이트는 `ArtCatalog.ui` 에도 있어야 한다. Synty 참조가 바뀌면 `node tools/assets/scan.mjs`.
5. 병종은 `UnlockAt` 장부터 원정 장 모두에 저절로 나온다. 하수인은 장의 `Enemies` 에 적는다.
6. 새 기술(`Ability`)이 필요하면 코드 작업이다(`Core/Battle*.cs`). JSON 은 기술을 이름으로 적으니 enum 순서는 상관없지만, 이름을 바꾸면 JSON 도 같이 고친다.

## 조심할 것

- **id 는 바꾸지 않는다.** 강화 `Id` 와 장 `Id` 가 그렇다. 캠페인 저장이 id 로 산 강화와 클리어한 장을 기억한다. 바꾸면 플레이어 저장에서 그 기록이 사라진다. 병종 `Key` 도 바꾸지 않는다(장·UnitLook·문장 키·저장이 모두 끊긴다).
- **스폰 계승 표시는 계산된다.** 체력·공격·이동만 더하는 강화가 물려받고, 방어·사거리·은탄·치료량·기술 강화는 물려받지 않는다(docs/systems/progression.md 15).
- **강화 순서가 갈래 번호다(#99).** 병종마다 강화 3개, 1번은 물려받는 갈래(docs/content/units.md 2절). 순서를 바꾸면 병영 줄 순서와 디버그 창 "갈래 받기" 번호가 바뀐다.
- **장 순서.** `Stages` 순서가 캠페인 순서다. 병종의 `UnlockAt` 은 이 순서의 장 번호를 가리킨다.
- **규칙 시험은 지금 데이터로 돈다.** 기대값을 데이터에서 읽으므로 수치를 바꿔도 대개 깨지지 않는다. 깨지면 규칙이 바뀌었거나 시험 장면이 기대하는 성질(예: 궁수 사거리 2 이상)이 사라진 것이다.
- **데이터가 깨지면** `GameDataAssetTests.ShippedDataIsComplete` 가 실패한다. 커밋 전에 `sp validate` 를 비운다.
- **기획서와의 관계.** 데이터는 데이터 기획서(`docs/content/`)를 구현한 것이다. 기획서와 데이터가 다르면 데이터를 기획서에 맞춘다. 찾은 값을 남기려면 `docs/design/` 에 방향을 적거나 기획 에이전트에게 기획서 반영을 맡긴다.
