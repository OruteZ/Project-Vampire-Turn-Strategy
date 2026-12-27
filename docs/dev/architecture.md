# 코드 지도 (architecture)

코드를 읽기 전에 고칠 파일을 고르는 지도. 규칙·수치는 기획서(`docs/systems`·`docs/content`·`docs/ui`), 분야 함정은 `docs/areas/<분야>.md`. 경로는 `Assets/_Project/` 아래.

## 1. 층

| 층 | asmdef | 참조 | 맡은 것 |
|---|---|---|---|
| `Scripts/Core` | `VampireSpawn.Core` | 없음 | 규칙·데이터·저장 모양. Unity 없음, 무작위·시계 없음 |
| `Scripts/Game` | `VampireSpawn.Game` | Core | MonoBehaviour·ScriptableObject·화면 그리기·소리·저장 파일 |
| `Scripts/Game/Screens` | (Game 안) | Core | 씬 컨트롤러(`*Flow`)와 UI Toolkit 화면 |
| `Scripts/Editor` | `VampireSpawn.Editor` (Editor 전용) | Core, Game | 굽기·검사·빌드 진입점 |
| `Tests/EditMode` | `VampireSpawn.Tests.EditMode` | Core, Game | EditMode 시험 |
| `tools/` | 없음 | `tools/stage` 만 Core `*.cs` 를 직접 컴파일 | Unity 밖 도구 |

방향은 Editor → Game → Core 한쪽. `SmokeTests.CoreAssemblyHasNoUnityReference` 가 Core 의 UnityEngine 참조를 막는다. Core 에 필요한 바깥 것은 Game 이 주입한다(`GameData.Loader`, 시간은 `SlotFile`).

## 2. 흐름

- 씬: `Scenes/Menu.unity`(Build 0) `Camp.unity` `Battle.unity`, `World.unity` 는 Camp 위에 겹쳐 부르는 풍경. 컨트롤러 `MenuFlow`·`CampFlow`·`BattleFlow` 가 `Start` 에서 먼저 `App.Ensure(data)`(데이터·캠페인 1회 싣기, 어느 씬에서 Play 해도 됨).
- 전환: `App.GoMenu / GoCamp(CampNav) / GoBattle(stage, demo, …)`, 저장 불러오기는 `App.GoBattle(Battle, Message)` → `App.TakeResume`. 씬을 넘는 상태는 `App` 정적 필드뿐.
- 원정: `CampFlow` 가 키·클릭을 `CampKey` 로 만들어 `CampNav.Step(campaign, input)` → `(CampNav, CampDo)`. `CampDo.March` 가 `App.GoBattle`. 그리기는 `CampToolkit.Fill`, 3D 지도는 `CampaignMapView`.
- 전투 한 수: `BoardInput`(포인터) 또는 `BattleActions`(HUD 버튼) → `BoardInput.Run(s => s.Click(h))` → `BattleSession` → `Battle` 명령 → `CommandResult{Ok, Events}`. 모델은 적 턴까지 즉시 끝낸다. `BattleView.Run` 이 `BattleEvent` 목록을 큐에 넣고 코루틴으로 재생(`UnitView` 애니메이션, `BattleFx`, `Sound`+`BattleSounds`) 하며 `Played` 를 쏜다 → `BattleCamera`·`BattleLight`·`BattleFlow` 가 듣는다. 재생이 끝나면 `BoardInput.Redraw` → `OverlayView.Show(session)`, `Changed` → `BattleFlow.RenderBattle` → `BattleHud`.
- 결과: `BattleFlow.Update` 가 `Phase.Over && !View.IsBusy` 에서 `Finish` → `OverInfo.From` → `Campaign.Finish`(보상) → `CampaignStore.Save` → `App.GoCamp(CampNav.FromBattle…)`.
- 문장: Core 는 `Message(key, args)` 만 만든다. 화면이 `Loc.T`/`Loc.Text` 로 표 `Text` 에서 꺼낸다.

## 3. 파일 지도

| 파일 | 맡은 것 | 같이 볼 곳 |
|---|---|---|
| Core/`Hex.cs` `Board.cs` | 육각 좌표(odd-q)·거리, 지형·통행·시야 | `docs/systems/hex-grid.md`, `RegionOutlineTests` |
| Core/`Battle.cs` | 전투 모델: `Unit`·`Trap`·`Corpse`, 단계, 플레이어 명령 | `BattleRulesTests` 등 규칙 시험, `areas/battle.md` |
| Core/`Battle.Enemy.cs` | 적 단계 AI, 흡혈·부활·보름달·증원 도착 | `TargetReasonTests`, `docs/systems/ai.md` |
| Core/`BattleSave.cs` | 저장 = 입력 + 받은 명령 문자열, `Replay` 표로 다시 두기 | `QuickSaveTests` |
| Core/`BattleEvent.cs` | `BattleEvent`(뷰가 재생), `CommandResult` | `BattleView`, `BattleSounds`, `SoundTests` |
| Core/`BattleSession.cs` | 전투 화면 클릭·선택 상태, 여럿 고르기(`Gather`)와 함께 이동(`GroupPath`, 도착 칸은 `Battle.GroupPlan`), 칸 표시(`Mark`), 조준(`AimAt`) | `GroupMoveTests` `AimTests` `SplitMoveTests` `SwapTests` `ActionBarTests` |
| Core/`Campaign.cs` | 은화·클리어·강화·본 규칙 카드, `Finish`, JSON 저장 모양 | `RuleCardTests` `DebugCheatsTests` |
| Core/`CampNav.cs` | 원정 화면 상태 기계(`CampLayer`·`CampKey`·`CampDo`) | `CampNavTests` |
| Core/`GameDataTypes.cs` `DataSet.cs` `GameDataJson.cs` `Rules.cs` | 데이터 타입, `GameData.Current`·검사, JSON 읽기, 규칙 수치 바로가기 | `Data/GameData.json`, `GameDataAssetTests` |
| Core/`Meeting.cs` | 처음 만난 적과 물건의 카드와 때. 본 것은 `Campaign` 이 기억한다 | `MeetingTests` `RuleCardTests`, `ui/rule-cards.md` 5 |
| Core/`Guide.cs` `Message.cs` | 맥락 안내 순서, 번역 키+값 | `GuideTests`, `areas/localization.md` |
| Core/`StageConsole.cs` `StageSim.cs` | 에이전트용 텍스트 전투, 봇 시뮬 | `tools/stage`, `docs/dev/stage-tools.md` |
| Game/Screens/`App.cs` | 씬 전환·씬 넘는 상태, `KeyEdges` | `KeyEdgesTests`, `docs/dev/scene-split.md` |
| Game/Screens/`Menu*.cs` `SettingsToolkit.cs` | 메인 메뉴·설정 창 | `UI/Menu.uxml/.uss`, `GameSettings` |
| Game/Screens/`Camp*.cs`, Game/`CampaignMap*.cs` | 원정(장 선택·병영), 3D 지도·굽기 표 | `UI/Camp.*`, `CampaignMap*Tests`, `BarracksCardTests` |
| Game/Screens/`StageEnding.cs` | 결과 창의 연출 (battle-hud.md 5): 시간표(`Track`·`Pose(t)`), 어두워짐, 구르는 축, 불. 건너뛰기·버튼은 `BattleHud.Over`, HUD·칸 표시 걷기와 카메라 비켜섬은 `BattleFlow`(`FadeBattle`·`StepAside`) | `UI/Battle.uss`(`.over-*`), `Resources/Ending/`(`tools/ui/ending/`) |
| Game/Screens/`ReportPaper.cs` | 종이에 적는 글·줄·세 숫자·서명. 줄 바탕·표시 칸·점선(`Band`·`Mark`·`Dots`)은 출정 명령서(`CampToolkit`)도 쓴다 | `UI/Battle.uss`(`.report` `.rp-*`) |
| Game/Screens/`BattleFlow.cs` `BattleHud.cs` `BattleScreen.cs` | 전투 씬 진행, HUD(`HudState`), 메뉴 줄과 창(`OpenMenu` `MenuRows` `BattleHud.Windows`), 버튼 묶음·결과(`BattleActions` `OverInfo` `ActionSlot`) | `UI/Battle.*`, `RestartTests` `TileTermsTests` |
| Game/Screens/`SaveRows.cs` `SaveWindowView.cs` | 저장·불러오기 창 줄·선택(`SlotPicker`) | `SaveRowsTests` |
| Game/Screens/`UnitDetail*.cs` | 유닛 상세 창(`DetailModel` → 그리기) | `UI/Detail.*`, `UnitDetailTests` |
| Game/Screens/`ToolkitKit.cs` `Ui.cs` `Kit.cs` `Fx.cs` | UI Toolkit 공용 부품(창 `Window`·`Veil`, 확인 종이 `AskPaper`, 칸 `Cell`), 색 토큰, 아이콘 이름, 화면 움직임 | `UI/Theme.uss`, `areas/ui.md`, `SvgGradientTests` |
| Game/`BoardInput.cs` `BattleView.cs` | 입력 → 명령, 이벤트 재생 | 2절 흐름 |
| Game/`BoardView.cs` `OverlayView.cs` `HexLines.cs` `RegionOutline.cs` | 보드 타일·지형, 칸 표시 그리기 | `BoardViewTests`, `docs/art/battle-terrain.md` |
| Game/`UnitView.cs` `UnitMotion.cs` `Popup.cs` | 유닛 모델·애니메이션·낙인 문양, 떠오르는 글(전투 HUD `floaters` 층) | `docs/art/unit-visuals.md`, `ui-style.md` 8-8·8-9 |
| Game/`BattleCamera.cs` `BattleLight.cs` `SeeThrough.cs` | 전투 카메라 연출, 빛, 가림 구멍 | `BattleLightTests` `StageDressingTests` |
| Game/`BattleFx.cs` `GroundFx.cs` | 이벤트별 입자·바닥 셰이더 효과 | `docs/dev/vfx.md` |
| Game/`ArtCatalog.cs` `BoardTheme.cs` `UnitLook.cs` `StageDressing.cs` | 모습 SO: 전체 카탈로그, 장 테마, 유닛 모습·쥐기, 장 장식 루트 | `Art/ArtCatalog.asset`, `UnitLookTests` `SidekickRecipeTests` |
| Game/Audio/`*.cs` | `Sound` 재생기, `SoundCatalog` 칸, 이벤트→칸, 버튼 소리 | `Audio/SoundCatalog.asset`, `SoundTests`, `areas/audio.md` |
| Game/`CampaignStore.cs` `GameSettings.cs` `PlayLog.cs` | 캠페인·슬롯 저장(`SaveSlots` `SlotFile`), 설정, 플레이 기록 | 4절 |
| Game/`Loc.cs` | `Loc.T`, 조사 `JosaFormatter` | `LocalizationTableTests` |
| Game/Data/`GameDataAsset.cs` | 씬이 거는 JSON TextAsset 래퍼 | `Data/GameData.asset` |
| Game/`DebugCheats.cs` `DebugPanel.cs` | 치트(에디터·개발 빌드) | `DebugCheatsTests` |
| Editor/`ToolsWindow.cs` `DebugWindow.cs` | 유일한 메뉴 `VampireSpawn/도구 모음`, 디버그 창 | 새 도구는 여기 버튼 한 줄 |
| Editor/`DataAssetsBuilder.cs` | 에디터·시험의 `GameData.Loader`(디스크에서 읽음) | |
| Editor/`*Baker.cs` `SetpieceExtractor.cs` `StageShots.cs` `UnitLineup.cs` | 지도 층·장 장식 굽기, 소품 프리팹 뽑기, 장·유닛 사진 | `docs/art/stage-dressing.md`, `campaign-map.md` |
| Editor/`SyntyReload.cs` | 유료 에셋 다시 넣기·Sidekick 굽기 | `tools/assets`, `areas/art-assets.md` |
| Editor/`UiAudit.cs` `BuildScript.cs` | 화면 넘침 검사, 빌드 진입점 | `tools/ui-audit`, `tools/build` |

## 4. 데이터

- 게임 데이터: `Data/GameData.json` 한 파일(병종·강화·하수인·규칙·장 지도). 텍스트로 고친다. 읽기 `GameDataJson.Read` → `DataSet` → `GameData.Use`. 게임은 `GameDataAsset`(씬 참조) → `App.UseData`, 에디터·시험은 `DataAssetsBuilder` 의 Loader, 봇은 `tools/stage/sp`. 검사 `DataSet.Validate`(`sp validate`, 도구 모음 "데이터 검사"). 줄 맞춤 복구 `tools/data/dump.cs`. 안내 `docs/guides/data-editor.md`.
- 모습·소리: ScriptableObject. `Art/ArtCatalog.asset`(테마·장식 프리팹·`UnitLook`·UI 문서·`sound`), `Audio/SoundCatalog.asset` + `Mixer.mixer`. Sidekick 구운 결과 `Assets/_Generated/Resources/Characters/`(git 밖). UI 배치는 `UI/*.uxml/.uss`, 패널 `UI/Panel.asset`.
- 문장: Unity Localization, 표 하나 `Localization/Tables/Text*`(ko 기준, en). 키 더하기는 `areas/localization.md`.
- 저장: 캠페인 PlayerPrefs `pvs-campaign-v2`(`CampaignStore`), 설정 PlayerPrefs(`GameSettings`), 전투 슬롯 `persistentDataPath/quicksave.json`·`save1~8.json`·`auto1~10.json`, 마지막 전투가 끝난 시각 `ended.txt`(`SaveSlots`), 플레이 기록 `persistentDataPath/playlogs`.

## 5. 시험·도구

- 규칙: `BattleRules` `ExpansionRules` `NewUnits` `WavesTerrain` `SplitMove` `Swap` `TargetReason` `Guide` `RuleCard` `Meeting` `QuickSave` `GameDataAsset`
- 화면 모델: `Aim` `ActionBar` `CampNav` `SaveRows` `UnitDetail` `BarracksCard` `TileTerms` `Restart` `KeyEdges` `DebugCheats`
- 뷰·에셋: `BoardView` `BattleLight` `RegionOutline` `StageDressing` `UnitLook` `SidekickRecipe` `CampaignMapLayout` `CampaignMapScene` `RequiredAssets` `Sound`
- 구조 지킴: `Smoke`(Core 무참조, Core·Screens 한글 문자열 금지), `LocalizationTable`, `SvgGradient`. `KoreanLocale.cs` 는 시험을 한국어 표로 돌리는 설정
- `tools/stage`: 에디터 없는 전투(`sp`), 봇 대량 실행(`loop.sh` `matrix.sh` `metrics.sh` `tut.sh`), 표 만들기(`*.py`)
- `tools/stage-review`: 장 장식 피드백 도구(사진 `capture.sh`, 서버 `server.cs`)
- `tools/ui-audit`: 모든 화면·비율 검사(`sweep.sh`), 밝기(`luma.py`)
- `tools/assets`: 유료 에셋 GUID 검사·가져오기(`check.mjs` `scan.mjs` `setup.sh`), Sidekick 굽기(`SidekickBaker.cs` 는 Assets/Synty 로 복사돼 컴파일)
- `tools/audio`: 사운드 측정표(`scan.py` → `sounds.tsv` `tags.tsv`, `sound-catalog` 스킬)
- `tools/build`: 빌드(`build.sh`), 에디터 없이 컴파일만 확인(`offcompile.mjs`: 작업 트리 Library 의 csc 응답 파일 재사용, 0 통과·1 오류·2 판정 불가), `tools/data`: `dump.cs`, `tools/board`: 주제 보드(`board.mjs`), `tools/perf`: 재컴파일 시간, `tools/import-unitypackage.sh`

## 6. 함정

- 새 `Battle` 명령은 `Kept(...)` 로 끝내고 `BattleSave.Replay` 표에 넣는다. 안 넣으면 저장이 다시 두어지지 않는다(`QuickSaveTests`).
- `Hex` 이웃 순서가 BFS 동점, 곧 적 이동을 정한다. 바꾸지 않는다.
- 모델은 즉시 끝나고 뷰는 나중에 재생한다. 재생 중 화면 값은 모델이 아니라 `Played` 이벤트로 센다(`BattleLightTests`).
- `GameData` 는 캐시된다. 데이터를 바꾸는 시험은 `[TearDown] GameData.Use(null)`(`BackToShipped`).
- Core·`Game/Screens` 의 한글 문자열 리터럴은 `SmokeTests` 가 막는다. `Message`/`Loc.T` 로.
- 키는 `wasPressedThisFrame` 대신 `KeyEdges`(에디터가 뒤에 있으면 놓친다).
- 소리 칸은 필드로 고른다(`Sound.Play(s => s.x)`). 믹서 노출 볼륨 이름만 문자열(`SoundTests`).
- 새 `[MenuItem]` 은 훅이 막는다. `ToolsWindow` 에 버튼을 더한다.

## 갱신 규칙

새 폴더·asmdef·씬, 새 `*Flow`·씬 전환, 새 저장·데이터 파일, 위 표에 맞는 줄이 없는 새 `.cs` 를 더하거나 2절 흐름의 진입 클래스를 바꾸면 이 문서를 같이 고친다.
