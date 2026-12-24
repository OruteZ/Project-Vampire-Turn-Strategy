# UI

## 경로
- 기획: docs/design/ui.md, docs/design/art.md
- 기획서: docs/ui/ (화면별. 장 선택 3 레이어 docs/ui/stage-select.md, 병영 docs/ui/upgrade.md, 설정 창 docs/ui/settings.md, 유닛 상세 창 docs/ui/unit-detail.md, 장별 규칙 카드 docs/ui/rule-cards.md, 튜토리얼(맥락 안내·서장) docs/ui/tutorial.md), docs/art/ui-style.md (UI 스타일: 색·글꼴·틀·버튼·배치 토큰, 15 고정 크기, 16 화면 배치 원칙), docs/art/ui-references.md (작품 → 가져오는 것 표), docs/art/campaign-map.md (장 선택 바탕 3D 원정 지도: 세계 씬 위 지도 층, 두 면)
- 코드 배치: docs/dev/architecture.md. 화면 코드는 Assets/_Project/Scripts/Game/Screens/, 배치·크기는 Assets/_Project/UI/ 의 UXML·USS (`Theme.uss` 공용, `Menu`·`Camp`·`Battle`·`Detail` 화면별, `Panel.asset` 패널 비율), 팩에 없는 그림은 `UI/<묶음>/*.svg`
- 저장 자리(#177): `Game/CampaignStore.cs` 의 `SaveSlots`(자리 0 = F5 `quicksave.json`, 1~8 = `save<n>.json`, 9~18 = `auto1.json`(가장 최근)~`auto10.json`, `WriteAuto` 가 밀어 씀, 쓰는 때는 `BattleFlow.OnBattleChanged` 의 재생이 끝난 아군 턴)와 `SlotFile`(줄 값 + 판). 창 줄은 `Screens/SaveRows.cs` 순수 함수(시험 `SaveRowsTests`), 창은 `Screens/SaveWindowView.cs`(`SlotPicker`). 다른 장 저장은 `App.GoBattle(Battle, Message)` → `BattleFlow.Start` 가 `App.TakeResume`
- UI 스프라이트: `ArtCatalog.ui`, 장식 프리팹: `ArtCatalog.uiPrefabs` (이름으로 찾는다). 새 스프라이트는 이 배열에 더하고 `node tools/assets/scan.mjs`
- 아트: Assets/Synty/InterfaceDarkFantasyMenus, Assets/Synty/InterfaceDarkFantasyHUD, Assets/Synty/InterfaceCore (분류는 art-assets.md)
- 튜토리얼 예시 영상 녹화: `tools/guide/record.sh`, `Scripts/Editor/Storyboard.cs`·`HowtoRecorder.cs`, 기록 docs/dev/howto-clips.md
- 화면 검사: `tools/ui-audit/sweep.sh`, `Scripts/Editor/UiAudit.cs`, 기록 docs/dev/ui-audit.md. 화면 밝기는 `tools/ui-audit/luma.py`(평균·p90·R·G·B, `--box` 로 영역)

## SVG 그림
- 팩에 없는 그림은 SVG 로 그려 `Assets/_Project/UI/<묶음>/` 에 둔다. 이 Unity(6000.3)는 내장 모듈 `com.unity.modules.vectorgraphics` 가 .svg 를 바로 UI Toolkit `VectorImage` 로 들인다(설정 없음). USS 에서 `background-image: url("Bar/slot.svg")` 로 쓰고, 색은 흰 실루엣을 `-unity-background-image-tint-color` 로 물들인다
- 그러데이션은 쓰지 않는다: 에디터에서는 맞게 나오지만 빌드에서는 밝은 회색으로 나온다(Linear 색공간, #166). 단색만 쓰고 `SvgGradientTests` 가 막는다

## 결정
| 결정 | 상태(시험 중/확정 후보) | 날짜 | 출처(이슈) |
|---|---|---|---|
| 테마는 에이전트가 후보를 먼저 내고 사용자가 고른다 | 확정 후보 | 2026-11-06 | #24 |
| UI 바탕은 Synty Dark Fantasy UI 키트, 색·글꼴로 맞춘다 | 확정 후보 | 2026-11-06 | #24 |
| UI 테마는 "달과 피": 아군은 달빛·쇠, 적은 피·악마 장식, 보름달 게이지가 화면 상징 (후보 A·B 는 커밋 851bfe8) | 확정 후보 | 2026-11-06 | #24 |
| 보름달 직전 비네트는 8%·폭 80px (보름달 턴 15%) | 확정 후보 | 2026-11-06 | #24 |
| 보드 위에 글자 라벨을 두지 않는다 (게이지·표적 아이콘·패널이 대신) | 확정 후보 | 2026-11-06 | #24 |
| 화면에는 이름·숫자·아이콘만, 설명 문장은 툴팁으로. 레퍼런스 Desperados III 임무 선택 (ui-style.md 14) | 확정 후보 | 2026-11-07 | #33 |
| 모든 화면은 6개 화면비(16:9, 16:10, 4:3, 5:4, 21:9, 720p)에서 화면 밖·틀 밖·글자 넘침 0 (`tools/ui-audit/sweep.sh`) | 확정 후보 | 2026-11-07 | #33 |
| 머리 위 방어는 체력 막대 가운데에 걸친 방패 아이콘 개수(0 이면 막대만), 공격은 보드에 표시하지 않는다 (ui-style.md 8-1 7) | 확정 후보 | 2026-11-09 | #100 |
| 머리 위 체력 막대는 늘 같은 길이(72px), 최대 체력이 크면 칸이 촘촘해진다. 숫자는 붙이지 않는다 (ui-style.md 8-1 1) | 확정 후보 | 2026-11-09 | #100 |
| 호버·선택할 때만 체력 숫자를 막대 위에 겹친다. 머리 위 이름은 없다(#166). 보스도 같다 (ui-style.md 8-1 3, 8-5 6) | 확정 후보 | 2026-11-10 | #110, #166 |
| 화면 위 보스 막대 없이 보스 체력은 머리 위 전용 막대로 (Gloomhaven 참고, ui-style.md 8-5) | 확정 후보 | 2026-11-10 | #110 |
| 농민 궁수·궁수 아이콘은 활 (`Inventory_Bows_01_Clean`) | 확정 후보 | 2026-11-09 | #100 |
| 장 선택 지도(L1)의 지역 이름 띠는 마우스를 올린 표식만, 키보드 초점은 배지만 커진다. L2 에서는 고른 장 이름 고정 (stage-select.md 4-2) | 확정 후보 | 2026-11-08 | #47 |
| 잠긴 장은 장 정보(L2)로 가지 않는다: 표식 클릭·Enter 무시, L2 ↑/↓ 는 잠긴 장 앞에서 멈춤 (stage-select.md 3-3) | 확정 후보 | 2026-11-08 | #48 |
| 원정 지도 장 번호 표식: 깬 장 흰 버튼, 열렸지만 안 깬 장 검은 버튼, 잠긴 장은 없음. L1 ↑/↓ 도 잠긴 장 앞에서 멈춘다 (stage-select.md 4-2·4-3·5-2) | 시험 중 | 2026-12-02 | #168 |
| 용어: 챕터 1 = 1~10장(원정 길 면), 챕터 2 = 11~20장(성 안 면). 11장이 열리기 전에는 성 안 면을 볼 수 없다 (stage-select.md 5-4) | 시험 중 | 2026-12-02 | #168 |
| 원정 길은 한 화면에 열 장을 담는다. 전경의 기울기는 성채 외부 43°, 1층 46°, 원정 길·지하·2층 52°다. 장 정보에서는 건물 높이에 맞춰 거리와 각도를 조절한다 (campaign-map.md 5) | 시험 중 | 2026-12-12 | #167, 사용자 요청 |
| 11장이 열리면 지도에서 Tab 으로 원정 길과 성채를 오간다. 성채 지도 상단의 층 버튼 또는 ←/→ 로 아직 열린 장이 없는 층도 둘러볼 수 있다. 잠긴 장은 표식·장 정보·출정이 모두 막힌다 (stage-select.md 5-4) | 시험 중 | 2026-12-12 | 사용자 요청 |
| 원정 길에서 잠긴 장과 그 주변을 안개로 덮는다. 성채 안개는 10장이 열리면 걷힌다. 성 안에서는 잠긴 장의 표식만 숨긴다 (campaign-map.md 6-1) | 시험 중 | 2026-12-12 | #167, 사용자 요청 |
| 잠금 안개는 건물까지 가릴 만큼 짙게(짙기 0.7), 바닥보다 밝은 연보라로 지도와 어울리게, 장 둘레를 넓게 덮는다 (campaign-map.md 6-1) | 시험 중 | 2026-12-16 | #199, 사용자 요청 |
| 적응형 비율 없음: UI 는 px 고정 크기, 한 점 앵커. 패널만 한 비율로 커지고 작아진다(Expand, 1920×1080 아래로 안 줄어듦). 화면을 채우는 것은 바탕뿐 (ui-style.md 15) | 확정 후보 | 2026-11-07 | #43 |
| 화면 가운데는 게임(3D), UI 는 모서리·가장자리. 가운데 UI 는 결과·확인·규칙 창 같은 순간만. 한 레이어 UI 넓이 ≤ 30% (ui-style.md 16) | 확정 후보 | 2026-11-07 | #43 |
| 장 선택은 3 레이어: L1 지도 → L2 장 정보 → L3 병영. 오른쪽 칸과 카메라만 바뀌고 Esc 는 한 레이어 뒤로 (stage-select.md) | 확정 후보 | 2026-11-07 | #43 |
| 정보는 그 레이어 결정에 필요할 때만: 금화는 병영(L3)에서만, 지도·장 정보에는 병영 버튼의 "고를 수 있는 병종 수" 배지만 (stage-select.md 6) | 확정 후보 | 2026-11-07 | #43, #99 |
| 모든 게임 UI 는 UI Toolkit(UXML·USS). 3D 를 따라가는 표시도 패널 좌표로. Synty uGUI 프리팹은 `ToolkitKit.Prefab` 이 그림 정보만 읽는다 | 확정 후보 | 2026-11-09 | #106 |
| 병영 강화 구매 확인은 화면 가운데 작은 확인 창 (upgrade.md 6) | 확정 후보 | 2026-11-08 | #87 |
| 장 선택 칸 나타남·사라짐은 감속(ease-out) | 확정 후보 | 2026-11-08 | #87 |
| 전투 주 버튼(전투 개시·배치 완료·턴 종료)은 큰 원형 버튼, 고른 아군의 행동은 아래 가운데 행동 바 판의 큰 칸(아이콘만, 이름은 툴팁). 턴 종료 원은 판 안 오른쪽 끝, 배치 중에는 판 없이 큰 "전투 개시" 원. 레퍼런스 Baldur's Gate 3·Desperados III (battle-hud.md 3-4·3-6) | 확정 후보 | 2026-11-11 | #118 |
| 메인 메뉴 바탕은 Synty `Demo_Cathedral_01` 실시간 장면, 메뉴는 왼쪽 세로 글자 목록 + 왼쪽 그늘. 레퍼런스 Desperados III·The Witcher 3 (main-menu.md 8~11) | 확정 후보 | 2026-11-11 | #116 |
| 원정 지도는 실행 중 씬만 읽는다. 장 자리·표식·화로·야영지·시점은 Camp 씬 `World Map` 의 점 (campaign-map.md 8) | 확정 후보 | 2026-11-09 | #104 |
| 원정 지도 카메라 이동은 Cinemachine(구운 시점 + 브레인 블렌드). 시점은 Camp 씬에서 손으로 고친다 | 확정 후보 | 2026-11-08 | #57 |
| 장 선택 지도(L1)에서 WASD 로 카메라를 땅과 나란히 옮긴다. 속도·범위는 `CampaignMapView` 인스펙터 (campaign-map.md 5-3) | 확정 후보 | 2026-11-14 | #137 |
| 배치 단계의 인구·은·배치 수는 "전투 개시" 원 바로 위에 큰 숫자로 (battle-hud.md 2-1) | 확정 후보 | 2026-11-18 | #141 |
| 아군 증원 칸 화살표는 배치 단계에 숨기고 전투가 시작되면 보인다. 배치 구역과 겹치면 놓을 수 없는 칸처럼 보인다 (ui-style.md 8-2) | 확정 후보 | 2026-11-14 | — |
| 원거리 아군을 고른 채 적을 호버하면 대상까지 굵고 조금 휜 붉은 화살표, 쏠 수 없으면 반투명 회색 (ui-style.md 8-6, `OverlayView`, `BattleSession.AimAt`) | 확정 후보 | 2026-11-27 | #147 |
| 유닛 상세 창에는 풀어 쓴 설명 줄이 없다. 상태는 용어 칩, 설명은 칩 툴팁 (unit-detail.md 7) | 확정 후보 | 2026-11-20 | #127 |
| 유닛 발밑에 진영 색 받침 고리. 관 속 뱀파이어·시신에는 없다 (ui-style.md 8-1 8) | 시험 중 | 2026-11-27 | #150 |
| 머리 위 막대는 모양으로도 진영을 가른다: 적은 양 끝 마름모, 스폰은 왼쪽 송곳니 (ui-style.md 8-1 9) | 시험 중 | 2026-11-27 | #150 |
| 머리 위 체력 숫자는 막대를 키우지 않고 작게 막대 가운데에 겹친다 (ui-style.md 8-1 3) | 시험 중 | 2026-11-28 | #154 |
| 전투 맞춤 시점은 칸 꼭짓점에 맞춘다. 맞춤 영역은 위 320·아래 380(판 기준) (battle-camera.md 1) | 시험 중 | 2026-11-27 | #150 |
| 아군 배치·증원 구역은 바깥 윤곽선 + 10% 채움 (ui-style.md 8-2) | 시험 중 | 2026-11-27 | #150 |
| 아군 턴의 고른(없으면 호버한) 아군 정보는 행동 바 판 위에 붙은 탭 한 줄. 왼쪽 아래 아군 패널은 없다. 행동 바는 가운데 고정 크기 (battle-hud.md 3-4) | 시험 중 | 2026-12-02 | #150, #166 |
| 전투 HUD 글자 하한(1080p 화면 px): 체력·이동 24, 이름·공격·방어·사거리·전황 18. 크기 설정은 전투 HUD 만 (battle-hud.md 1-1, settings.md 7-1) | 시험 중 | 2026-11-27 | #150 |
| 드물게 보는 화면의 수치는 이름표를 늘 보인다: 결과 창 집계, 장 정보의 보상·전투 묶음·적 종류 줄 (stage-select.md 3-1, battle-hud.md 5-4) | 시험 중 | 2026-11-27 | #150 |
| 안내 문구는 알약 바탕 위, 턴 배너는 보름달 게이지 글 아래, 병영 규칙 문장은 이름 툴팁 (battle-hud.md 2-1·4-1, upgrade.md) | 시험 중 | 2026-11-27 | #150 |
| 장의 배치 시작에 처음 만나는 것을 카드 한 장씩, 본 카드는 다시 띄우지 않는다. 규칙 요약 창은 용어 줄 (rule-cards.md, battle-hud.md 6-1) | 시험 중 | 2026-11-27 | #150 |
| 병영 강화 카드: 능력치 "전 → 후", 물려받는 강화는 `spawn` 띠 + 꼬리표, 금화 부족은 붉은 가격 (upgrade.md 5) | 시험 중 | 2026-11-27 | #150 |
| Camp 씬이 지도 전용 `Scenes/World.unity` 를 겹쳐 부른다. 이 씬 안에 대륙을 굽이도는 원정 길(`Expedition`)과 성채(`Stronghold`)를 독립적으로 배치한다. 성채의 외부(11~13장), 지하(14장), 1층(15·16·18장), 2층(17·19·20장) 중 선택한 구역만 풍경과 표식·화로를 보인다 (campaign-map.md 3·4) | 시험 중 | 2026-12-12 | 사용자 요청 |
| 전투 중 "이 전투 처음부터 다시": 메뉴 창 줄, 확인 창. 단축키 없음 (battle-hud.md 6-2) | 시험 중 | 2026-11-27 | #150, #178 |
| 전투 구석 아이콘 셋을 글자 있는 메뉴 버튼 하나(Esc)와 가운데 창으로. 나가기 아이콘은 집, 설정은 넣지 않는다 (battle-hud.md 6-3) | 시험 중 | 2026-11-28 | #154 |
| 장 정보 칸(L2)은 오른쪽 세로 띠 760×1032, 덩어리 넷에 이름표 (stage-select.md 2-2·3-1) | 시험 중 | 2026-11-28 | #154 |
| 병영 칸(L3)도 760×1032. 병종 탭 64×64 두 줄, 갈래 줄 아래 병종 세계관 글 자리 (upgrade.md 1-4·3) | 시험 중 | 2026-12-02 | #170 |
| 배치 화면 작전 개요는 폭 840 큰 패널, 전투 중에는 전황 아래 목표 칸. "관이 열림" 글자는 없다 (battle-hud.md 2-5·3-9) | 시험 중 | 2026-11-28 | #154 |
| 아직 나타나지 않은 적 증원 칸·닫힌 문·아군 증원 구역에는 늘 보이는 증원 패(남은 턴 숫자·조건 그림), 작전 개요에 물결별 증원 줄 (ui-style.md 8-7, battle-hud.md 2-4, waves.md 4) | 시험 중 | 2026-11-27 | #153 |
| 행동 바 판은 1891×273, 칸과 턴 종료 원은 바깥 고리까지 204. 칸·원·아이콘은 SVG(`UI/Bar`). 저절로 듣는 기술은 유닛 탭의 작은 원 (battle-hud.md 3-4·3-6) | 시험 중 | 2026-12-18 | #153, #166, 빌드 리뷰 |
| 행동 바 판 테두리·바탕은 Synty `SPR_DarkFantasy_Frame_Hotbar_03`, SVG 는 단색만 | 시험 중 | 2026-12-02 | #166 |
| 전투 HUD 의 유닛 이름은 자르지도 줄여 쓰지도 않고 낱말 사이에서 접는다. 유닛 패널 폭 400 (battle-hud.md 3-2 3·3-4 8) | 시험 중 | 2026-11-28 | #153 |
| 행동 바 함정·등불·흙더미 칸에 "남은/한 판 수" 딱지, 유닛마다 센다 (battle-hud.md 3-4 2) | 시험 중 | 2026-11-28 | #153 |
| 전투 메뉴 창에 "편성부터 다시" 줄(확인 창) (battle-hud.md 6-3) | 시험 중 | 2026-11-30 | #156 |
| 되돌릴 수 없는 일의 확인은 두 번 누르기가 아니라 가운데 확인 창 하나 (ui-style.md 6 확인 창, battle-hud.md 6-6) | 시험 중 | 2026-12-10 | #178 |
| 전투 조작은 문명식: 아군을 고르면 기본 상태(오른쪽 클릭이 대상에 맞는 행동), 1 이동·2 공격·3 아군 공격 칸을 켜면 왼쪽 클릭으로 대상, 오른쪽 클릭은 기본 상태로. 아군 공격은 3 칸에서만 (battle-hud.md 3-4 5) | 시험 중 | 2026-12-16 | #180 |
| 누를 수 있는 버튼 글은 종류와 상관없이 늘 `text.1`. 흐린 글은 비활성뿐 (ui-style.md 6) | 시험 중 | 2026-12-10 | #178 |
| 쏠 수 없는 까닭을 가른다: 벽·관 속은 X, 사거리 밖은 X 없는 회색 화살표. 판 위 알약에 까닭 한 줄 (ui-style.md 8-6 4, battle-hud.md 3-7 5) | 시험 중 | 2026-11-30 | #156 |
| 특별한 칸에 커서를 올리면 칸 정보 카드(폭 640, 줄 높이 같음). 평지·배치 구역은 없다 (battle-hud.md 3-10) | 시험 중 | 2026-11-30 | #156 |
| 칸 정보·증원 카드는 커서 옆에서 따라간다. 빛만 있는 칸은 오른쪽 아래 그대로 (battle-hud.md 3-10 1) | 시험 중 | 2026-12-10 | #179 |
| 고른 아군의 이동 칸에 커서를 올리면 걸어갈 길을 `ally` 실선으로 (ui-style.md 8-2, battle-hud.md 3-7 10) | 시험 중 | 2026-12-01 | #163 |
| 사거리 2 이상인 아군을 고르면 사거리 칸 묶음을 붉은 흐르는 점선 윤곽으로. 근접 아군·적에는 없다 (ui-style.md 8-6 6) | 시험 중 | 2026-12-01 | #156 |
| 병영(L3) 바탕은 유닛 스튜디오(뒷막·받침·두 빛, 끌어 돌려 봄) (upgrade.md 9) | 시험 중 | 2026-11-27 | #153 |
| 튜토리얼은 처음 겪는 순간마다 가운데 영상 안내 창(입력을 막고 처음 1.0초는 안 닫힘, 닫으면 본 것) + 닫은 뒤 왼쪽에 늘 보이는 안내 글 한 줄 + 짧은 서장(캠페인 밖 전투 `intro`). #164 의 왼쪽 카드를 바꿈 (tutorial.md) | 시험 중 | 2026-12-12 | #192 |
| 튜토리얼 안내 창은 단계(첫 배치·증원 배치·아군 턴)마다 한 번, 맞는 순간을 3쪽까지 한 묶음으로 넘겨 본다(쪽마다 1.0초 잠금, Esc 는 남은 쪽 건너뜀). 조건은 고른 아군이 아니라 판 전체. `end` 만 도중에 혼자(모든 아군이 행동을 마친 때), 턴 종료를 해 봤으면 건너뜀. 안내 글은 묶음의 줄이 차례로. 앞 줄의 "순간마다 창 하나" 를 바꿈 (tutorial.md 1·3-4·4) | 시험 중 | 2026-12-15 | #192 |
| 튜토리얼 글(`howto.*`)은 사용자가 쓴다. 에이전트는 tutorial.md 6-2 표의 글을 그대로 넣기만 한다 | 확정 | 2026-12-15 | #192 |
| 게임 창 안 커서는 게임 커서 하나(Synty 화살표 + 외곽선, 모양 하나), 예시 영상의 커서도 같은 그림 (ui-style.md 17) | 시험 중 | 2026-12-15 | #192 |
| 튜토리얼 예시 영상은 녹화 도구가 콘티 표(`Editor/Storyboard.cs`)대로 진짜 전투 화면을 가상 마우스·키보드로 돌려 찍는다. VP8 864x486 30 fps 1.2M, 소리 없음, 되풀이 끝(0.6초 멈춤 + 0.2초 섞기)은 인코딩에서. 한국어로만 찍는다 (docs/dev/howto-clips.md) | 시험 중 | 2026-12-12 | #192 |
| 1080p 보다 큰 화면에서 모든 화면 UI 를 최대 0.8 배(`ToolkitKit.Fit`), 전투 HUD 크기에도 곱한다. 아군 이동력은 "남은/최대" (ui-style.md 15-1, battle-hud.md 3) | 시험 중 | 2026-12-02 | #171 |
| 전투 중 F5 빠른 저장·F8 빠른 불러오기(확인 없이, 판만) (battle-hud.md 6-4) | 시험 중 | 2026-12-08 | #177 |
| 저장 자리 목록: 빠른 저장 1 + 번호 8 + 자동 10, 전투 메뉴·메인 메뉴에서. 진행 초기화가 저장도 지움 (battle-hud.md 6-5, main-menu.md 14) | 시험 중 | 2026-12-09 | #177 |
| 보름달 게이지는 지름 224(전의 2배), 전투 행동 바 전체는 0.6 배 (battle-hud.md 2-1·3-4) | 시험 중 | 2026-12-11 | #189 |
| 보름달 게이지는 틀 없는 저폴리 달 그림. 게이지가 가득 찬 순간 달과 분수가 핏빛으로 물들며 뒤로 연기 (ui-style.md 7) | 시험 중 | 2026-12-18 | #196, 빌드 리뷰 |
| 소리 크기는 0~100 슬라이더(5 단위), 설정 창은 전투 메뉴에서도 연다 (settings.md 4·7-3) | 시험 중 | 2026-12-11 | #187 |
| 병영 강화를 사면 유닛에 레벨업 이펙트, 금화는 0.8초에 걸쳐 세어 내려간다 (upgrade.md 6-3·6-4) | 시험 중 | 2026-12-15 | #194 |
| 전투 결과 창은 연출로 채운다: 가운데 큰 제목이 붓 띠·불티·흔들림과 함께 내려찍힘(다키스트 던전 화풍) → 보고서가 놓임 → 목표·추가 목표·스켈레톤·직접 처치한 아군 줄이 번쩍임·쇳소리와 차례로 → 보상 금화가 0 부터 올라감. 누르면 건너뜀. 전사·스폰·흡혈 집계는 뺌 (battle-hud.md 5, ui-style.md 12 예외) | 시험 중 | 2026-12-15 | #195 |
| 전투 결과 창은 양피지에 쓴 원정 보고서: 세로 문서, 거친 붓 손글씨(East Sea Dokdo), 고무도장 대신 서명과 리본 밀랍 인장. 제목 내려찍기·줄 넷·보상 오름은 #195 그대로, 줄은 번쩍임 대신 왼쪽부터 써짐 (battle-hud.md 5-4·5-6, ui-style.md 2-3·4) | 시험 중 | 2026-12-22 | #207 |
| 종료 연출: 붓 띠는 색이 아니라 밤의 로우폴리 테이블(달빛, 구석의 작은 촛불 하나)을 보여 주는 창이고, 큰 제목은 제자리에서 사라지며 창만 화면 전체로 넓어진다. 종이는 Synty 두루마리: 승리는 굴러 펴지고, 패배는 결과 문구 아래가 다 타고 테이블에 윤기 없는 피가 튄다 (battle-hud.md 5-1 ~ 5-5) | 시험 중 | 2026-12-22 | #207 |
| 떠오르는 글(피해·치료·흡혈)은 3D 기본 글꼴 대신 전투 HUD 글자(Hahmlet Black·외곽선)로, 튀어나왔다 떠오르는 1초 움직임, 큰 피해는 크게 흔들림 (ui-style.md 8-8) | 시험 중 | 2026-12-19 | #200, 빌드 리뷰 |
| 피해 숫자는 맞는 순간(공격·맞음 동작·이펙트·파열음과 같이) 나고 머리 위 체력도 그때 준다. 맞음의 기다림은 숫자 뒤로 (ui-style.md 8-8 6) | 시험 중 | 2026-12-21 | #200 |
| 턴 바뀜 표시는 글자만이 아니라 결과 창 화풍의 가로 붓 띠(턴 띠), 길이 1.3초 그대로 (battle-hud.md 4-1) | 시험 중 | 2026-12-19 | #200, 빌드 리뷰 |
| 흡혈 예고는 두 단계: 찍기 전 찍힐 아군 머리 위 주시 눈(달 MoonMax−1 부터), 찍은 뒤 발밑 핏빛 낙인 문양. 뱀파이어→표적 점선·칸 테두리는 없앤다 (ui-style.md 8-9, battle-hud.md 3-7 1·11) | 시험 중 | 2026-12-19 | #200, 빌드 리뷰 |
| 글만 있는 버튼(확인·취소·닫기·다음·출정·알겠다·전투 메뉴)에는 단축키 칸을 그리지 않고 글을 한가운데 둔다. 키는 그대로 듣는다. 아이콘 버튼의 칸은 남긴다 (ui-style.md 14-3 3, `ToolkitKit.Btn` 에 키 인자 없음) | 확정 후보 | 2026-12-13 | #192 |

## 맡길 때
- 모델: 테마·스타일·화면 기획서와 방향 검토는 opus, 목업·화면 구현은 sonnet
- 함정: Synty 키트 글꼴(LT Museum, Markazi, Pirata One)은 라틴 문자만 있다. 한글은 `Resources/Fonts` 의 Hahmlet(+ Source Han Serif K 대체)로 그린다(ui-style.md 4)
- 함정: 키트 장식은 대부분 악마 상징(해골, 오망성, 촉수)이다. 플레이어는 토벌대라서 어디에 쓸지는 테마가 정한다. 문장(Crest) 28개 중 해골이 없는 것은 Large_03(마름모)·Banner_02(천) 정도다
- 함정: Synty 틀 스프라이트의 9-slice 테두리가 180~380px 라 그대로 쓰면 두껍다. USS `-unity-slice-scale` 로 줄인다(0.111px = 옛 ppu 9, 0.0714px = ppu 14) (ui-style.md 5절)
- 함정: UIDocument 의 뿌리와 템플릿 칸은 화면 전체를 덮고 기본으로 클릭을 받는다. 그대로 두면 EventSystem 이 늘 "UI 위" 라고 해 지도·보드 클릭이 안 된다. `ToolkitKit.Document` 가 Ignore 로 둔다
- 함정: 투영 옮김(`BoardView.FitCamera`)은 `p[0,2] = -(2·cx − 1)`. 부호가 반대면 화면 가운데에서 반대쪽으로 간다
- 함정: 원정 지도 카메라는 Cinemachine 이다. 빈 곳 맞춤에 컴포저 화면 위치를 쓰면 옆으로 덜 간다. 렌즈 시프트를 쓰고, 그러려면 Unity 카메라가 물리 카메라여야 한다 (campaign-map.md 구현 메모)
- 함정: 전투 HUD 는 상태가 바뀌면 통째로 다시 짓는다. 호버(칸·유닛·시체)만 바뀌면 `BattleHud.RebuildHover` 로 `Hover`·`Heads` 층만 다시 짓는다. 호버에 따라 달라지는 것(유닛·시체 패널, 머리 위 표시, 행동 막대)은 `DeployHover`/`FightHover` 에 둔다. 다른 곳에 두면 호버 때 갱신되지 않는다 (#104)
- 함정: 적 턴은 모델이 먼저 끝나고 화면이 나중에 재생된다. 재생 중 상태(보름달 턴)는 `BattleView.Played` 배너로 안다 (`BattleFlow.OnPlayed`)
- 함정: 결과 창의 `.over-stage` 안은 판 px 가 아니라 화면 px 이다(HUD 배율을 되돌린다). 제목·종이·버튼의 움직임은 `StageEnding.Track` 에 넣는다. 스케줄러나 USS transition 으로 따로 움직이면 건너뛰기가 끝 상태로 못 데려간다 (#207)
- 함정: HUD 를 다시 지어도 끊기면 안 되는 것(떠오르는 글, 턴 띠)은 `hud` 층이 아니라 Battle.uxml 의 형제 층(`floaters`, `banner`)에 둔다. 주시 눈처럼 `hud` 안에 있으면서 시작 시각이 필요한 것은 `BattleHud` 필드(`gazeId`·`gazeT0`)에 둔다 (#200)
- 함정: 주시(`Battle.Watched`)는 적 차례와 같은 함수(`Destination`·`Prey`)로 센다. 뱀파이어 이동·찍기 규칙을 바꾸면 `MeleeAct` 와 같이 바뀌니 따로 맞추지 않는다 (battle-hud.md 3-7 11)
- 함정: Synty 틀 스프라이트에는 붉은·녹색 기가 구워져 있다. 색(tint)으로 물들이면 곱해져 남는다
- 함정: 모든 화면이 같은 `Panel.asset`(Expand, 1920×1080)을 쓴다. 바꾸면 모든 화면이 함께 바뀌니 sweep 은 모든 화면에 돌린다. 레이아웃 전에도 패널 크기가 필요하면 `ToolkitKit.PanelSize()` 로 계산한다(첫 프레임엔 UI Toolkit 레이아웃이 아직 없다)
- 함정: 지도·보드 클릭을 막는 판단(`PointerBlocked`, `CampFlow.PointerOverUi`)은 `ToolkitKit.PointerOverUi` 하나로 본다. 화면 전체를 덮는 뿌리·층(`.layer`)은 picking-mode Ignore 여야 한다
- 함정: Input System 만 켠 이 프로젝트에서 UI Toolkit 런타임 패널은 EventSystem(+`InputSystemUIInputModule`)이 있어야 포인터를 받는다. 없으면 클릭·호버가 전혀 안 온다. `ToolkitKit.Document` 가 없으면 만든다
- 함정: USS 는 선택자 구체성으로 이긴다. `.battle Label { margin: 0 }` 같은 넓은 규칙이 `.hint { margin-left }` 를 덮어 가운데 정렬이 깨졌다. 공용 초기화 규칙은 클래스 하나짜리보다 구체적이면 안 된다
- 함정: UI Toolkit 은 둥근 채움(Image.fillMethod Radial)이 없다. 보름달 위상은 달 그림 위에 밤 면 텍스처(160px)를 픽셀마다 계산해 덮는다(`BattleHud.PaintShade`: 줄마다 반타원 명암 경계, 고정 폭으로 부드럽게, 달 그림의 알파로 잘라 각진 외곽 밖으로 안 나가게. 가져온 그림은 CPU 로 못 읽어 RenderTexture 로 한 번 읽는다). Painter2D 도형으로 그리면 극 쪽 뿔 끝에 머리카락 같은 어두운 선이 남았다. 게이지는 HUD 와 같이 다시 지어지므로 움직임 상태는 `BattleHud` 필드에 두고 `Tick` 에서 돌린다
- 함정: 다른 씬을 겹쳐(additive) 불러도 하늘·안개·주변광은 활성 씬 것만 쓴다. 메인 메뉴는 데모 씬을 `SetActiveScene` 한다. UI Toolkit 화면 뿌리에 `background-color` 가 있으면 뒤의 3D 가 전부 가려진다(USS 를 바꾼 뒤 에디터가 다시 읽지 않으면 `AssetDatabase.Refresh`)
- 함정: `BoardView.LateUpdate` 는 `Board` 가 남아 있으면 카메라를 보드에 다시 맞춘다(`Clear()` 뒤에도 남는다). 원정 지도가 카메라를 쓰는 동안 막아야 한다 (campaign-map.md 구현 메모)
- 함정: UI Toolkit 기본 테마는 Label 을 한 줄(nowrap)로 그린다. 상자 폭보다 긴 글은 줄을 바꾸지 않고 상자 밖으로 나가고, 상자(라벨) 자체는 틀 안에 있어 "틀 밖" 검사에 안 걸린다. 그래서 `white-space: normal` 을 깜빡한 라벨마다 새 문구(조건·설명·경고)가 들어올 때 다시 깨졌다(#129, 정예 증원 카드). `Theme.uss` 의 `Label { white-space: normal }` 이 기본을 줄바꿈으로 바꾼다. "…" 로 자르는 라벨만 `white-space: nowrap` 을 같이 쓴다. 한 줄(row)에 이름과 꼬리표를 같이 두면 긴 꼬리표가 이름을 0 폭까지 밀어낸다. 그런 줄은 `flex-wrap: wrap` (`.unit-head`)
- 함정: 호버 카드(유닛·증원·시체)는 포인터 밑에서만 생긴다. sweep 은 `8b-arrival`·`8c-enemy` 에서 포인터를 옮겨 띄우고, 카드가 안 뜨면 `no-card` 로 실패한다(검사 안 한 것을 통과로 보이지 않게). 새 호버 카드를 만들면 sweep 단계도 더한다 (docs/dev/ui-audit.md)
- 함정: 전투 유닛 패널은 호버 층(`Hover`)에 있어 포인터가 보드 칸을 떠나면 사라진다. 호버한 유닛의 패널에 둔 버튼은 마우스로 누를 수 없다(선택한 아군·배치 중 살펴본 유닛의 패널만 남는다). 호버 대상에 거는 기능은 키로도 열리게 한다 (유닛 상세 창의 `I`, #127)
- 함정: 화면 위에 따로 뜨는 창(유닛 상세 창)은 자기 UIDocument·PanelSettings 사본을 쓴다. 전투 문서의 `PointerOverUi` 는 그 창을 모르므로, 뒤 화면 입력(보드 클릭, 단축키, `BattleCamera` 키)은 `UnitDetail.IsOpen` 을 따로 본다
- 함정: `FX_*`, `SM_Bld_Base_*` 프리팹은 PolygonDarkFantasy 와 PolygonGeneric 에 같은 이름이 있다. 이름으로 찾을 때 PolygonDarkFantasy 쪽을 쓴다
- 함정: 행동 바를 화면 퍼센트 폭으로 두면 전투 HUD 크기를 키울 때 판이 좁아져 칸이 안 들어간다. 고정 폭으로 둔다. 편성 패널은 제목 아래(위 96)까지만 자라고 넘치면 목록이 스크롤한다(#174)
- 함정: 병영 스튜디오는 활성 씬(세계 씬)의 `RenderSettings` 와 방향광을 병영에 있는 동안만 바꾼다(`CampaignMapView.Studio`). 들어올 때 값을 통째로 담아 두고 나갈 때 되돌리므로, 병영에 있는 동안 세계 씬의 안개·주변광을 따로 고치면 나갈 때 덮인다. 병영으로 바로 시작하면(스윕 `2e-camp-l3`) 세계 씬이 한 프레임 늦게 들어오므로 `UseWorld` 가 스튜디오 값을 다시 입힌다 (#153)
- 함정: 줄바꿈하는 Label 은 한 낱말이 칸보다 넓으면 낱말 안에서 끊는다("Reinforcement / s"). 숫자도 `/` 와 `−` 뒤에서 끊는다("2/ / 2", "−1 / 0", #202): 숫자 Label 은 `nowrap` 으로 둔다. 이름이 들어가는 칸은 그 이름들의 가장 긴 낱말보다 넓게 잡는다. `flex-wrap: wrap` 줄 안에서 아이콘 옆 글이 접히게 하려면 둘을 줄바꿈 없는 묶음에 넣는다(`unit-title`): 그냥 두면 긴 글이 통째로 아이콘 아래 줄로 내려간다. 말줄임(`text-overflow: ellipsis`)은 스윕이 통과시키므로 잘려도 드러나지 않는다 (#153)
- 함정: USS `-unity-text-auto-size: best-fit` 은 Advanced Text Generator 에서만 듣는다. 이 게임이 쓰는 Standard 에서는 글자를 줄이지 않고 경고만 되풀이한다("TextAutoSize is not supported with the Standard TextGenerator"). 칸에 맞춰 글자를 줄이려면 `GeometryChangedEvent` 에서 `MeasureTextSize` 로 재서 `fontSize` 를 낮춘다(`BattleHud.RosterRow`, #202)
- 함정: 고정 칸 안 목록(장 정보 칸 출전 병종처럼 개수가 장마다 다른 것)은 자리 수를 가장 많은 장에 맞춘다. 넘친 줄은 패널 틀 안이라 out-of-frame 에 안 걸리고 다음 칸(출정 버튼) 아래 깔린다. sweep 의 out-of-slot 이 칸 밖으로 넘친 것을 잡는다. 서로 다른 두 칸이 각자 제 자리 안에서 겹치는 것(#150 편성 패널 ↔ 장 제목)은 아직 못 잡는다 (#174, docs/dev/ui-audit.md)
- 함정: `flex-wrap` 줄의 칸 폭 합이 부모 폭과 꼭 같으면(330+10 둘 = 680) 화면을 1 보다 작게 줄일 때(1280x720 등) 반올림으로 마지막 칸이 다음 줄로 밀린다. 1920 에서는 멀쩡해 눈에 안 띈다. 그리드 폭에 여유를 둔다(`.foe-grid`·`.unit-grid` 700, #174)
- 함정: 전투를 여는 스윕 단계는 규칙 카드의 막이 보드 호버를 막으니 카드를 먼저 닫는다. 튜토리얼 안내 창도 같은 막이라 스윕은 처음에 `HowtoWindow.HasClip` 을 꺼서 아예 뜨지 않게 한다. 안내 창 단계는 `8f-guide`(한 쪽)와 `8f2-guide-pages`(두 쪽 묶음, 쪽 표시가 붙은 다음 버튼) (docs/dev/ui-audit.md, #150, #192)
- 함정: 에디터의 PlayerPrefs 는 같은 컴퓨터의 모든 작업 트리 에디터가 함께 쓴다. 전투에서 안내 창을 닫으면 본 기록(`howto:<id>`)이 캠페인 저장에 남으니, 검증으로 캠페인 전투를 돌린 뒤에는 저장 문자열(`Campaign.SaveKey`)을 돌려놓는다 (#164)
- 함정: 턴 종료 원의 숫자와 튜토리얼 `end` 조건은 `Battle.AlliesToAct` 하나를 함께 쓴다. 세는 법은 HUD 가 아니라 거기서 고친다 (#192)
- 함정: `Tutorial.Step` 은 안내 설정이 꺼져 있어도 돈다(조용함 = 거짓으로). 턴 종료 명령을 읽어 `howto:end` 를 본 것으로 남겨야 해서다. `GameSettings.Guide` 검사로 다시 감싸지 않는다 (#192)
- 함정: 게임 커서 그림은 `GameCursor` 가 실행 중에 만든다(Synty 원본은 읽기 불가라 Blit + ReadPixels). 녹화기도 같은 함수를 쓰니 커서 모양은 `ArtCatalog.cursor` 칸 하나로 바꾼다. Synty 팩의 커서 PNG 는 텍스처 종류가 Cursor 라 스프라이트가 없어 `ArtCatalog.ui` 에 못 넣는다 (#192)
- 함정: 튜토리얼 안내 창은 따로 둔 문서(`HowtoWindow`, 줌 1)라 전투 문서를 보는 `ToolkitKit.PointerOverUi(doc)` 가 창을 못 본다. 그래서 창이 떠 있는 동안의 입력 막기는 `BattleFlow.Frozen` 하나가 맡고, Game 의 `Keyboard.current`·`Mouse.current` 를 읽는 파일은 모두 이것을 본다(`InputGateTests` 가 지킨다). 창이 떠 있을 때 시작한 누름은 창이 먼저 닫혀도 보드 클릭이 되지 않는다(`BoardInput`) (#192)
- 함정: 튜토리얼 영상은 `Assets/_Project/Resources/Howto/<순간 id>` 에 둔다(`Resources.Load<VideoClip>`). 없는 순간은 창이 뜨지 않고 본 기록도 남지 않는다. 디코딩 오류가 난 영상도 그 실행 동안 없는 것으로 친다 (tutorial.md 3-1 4, #192)
- 함정: 단축키는 `KeyEdges.Pressed` 로 읽는다. 화면이 바뀔 때 이미 눌려 있던 키를 새 입력으로 치면, 원정 지도에서 Enter 로 출정한 그 누름이 전투 화면의 규칙 카드를 보이기도 전에 넘기고 본 카드로 저장한다. 처음 읽을 때 눌려 있던 키는 누름이 아니다 (#150)
- 원정 지도는 Dark Fantasy 성당 데모의 노을빛과 붉은 거리 안개를 살린다. `World.unity` 의 `Dusk` 와 Camp 씬의 `World Map/Fill Light` 에서 조명을 조정한다. `Cathedral colour` 는 데모와 후처리 프로필을 공유한다. `CampaignMapView` 는 지도 카메라를 그릴 때만 그림자 거리를 늘리고 병영에서는 후처리를 끈다 (campaign-map.md 7).
- `Expedition` 과 `Stronghold` 는 같은 좌표 공간을 쓴다. `CampaignMapView.ApplyFace` 가 선택한 면의 풍경과 클리어 화로만 켠다. 잠금 안개는 Camp 씬에 있고 색과 걷히는 속도는 `CampaignMapView` 에서 조정한다 (campaign-map.md 3·6-1). 안개 알갱이는 깊이 검사를 받아 건물보다 뒤에 있으면 가리지 못하니, 안개 높이는 덮을 건물 지붕까지 쌓는다(`RoadFogLayers`). 굽기는 안개를 매번 다시 지으므로 안개 값은 코드를 고치고 굽는다 (#199).
- 장 자리의 y 는 화로가 놓이는 바닥 높이에 맞춘다. 다리와 계단에서는 지형 위에 깐 발판 높이까지 포함한다 (campaign-map.md 4).
- 함정: 저장 창 줄은 판을 되살리지 않고 파일의 줄 값만 그린다. 망가진 저장은 누를 때(`SlotPicker.Load`) 알게 되고 그 자리를 지운다. 저장을 새로 넣거나 F5·F8 을 바꿀 때 파일을 따로 쓰지 말고 `SaveSlots` 하나로 쓴다
- 함정: 저장 창이 열린 동안 ↑/↓ 는 창 것이다. `BattleCamera` 는 `BattleFlow.SlotsOpen` 이면 키 이동을 멈춘다(`UnitDetail.IsOpen` 과 같은 자리)
- 함정: UI 스윕의 저장 창 단계는 `SaveSlots.Folder` 를 임시 폴더로 돌려 모든 자리를 채우고 끝에 되돌린다. 에디터의 `persistentDataPath` 는 같은 컴퓨터의 작업 트리 에디터가 함께 쓰니 검증으로 진짜 자리에 쓰지 않는다
- 함정: 메인 메뉴 `App.MenuSel` 은 위에서부터 0 캠페인·1 불러오기·2 데모다
- 함정: 같은 크기 값에서 UI Toolkit(TextCore) 글자가 uGUI 보다 약 10% 크게 나온다
- 함정: OS 글꼴은 uGUI `Font.CreateDynamicFontFromOSFont` 로 넘기면 안 그려진다. `FontAsset.CreateFontAsset(family, "Regular")` 로, 가변 글꼴이면 글꼴 파일로 만든다(`ToolkitKit.OsFont`)
- 함정: USS `url()` 로 Synty 그림 경로를 쓰면 `tools/assets/scan.mjs` 가 참조를 못 본다. Synty 그림은 C# 에서 `ArtCatalog` 이름으로 찾아 넣는다
- 함정: UIDocument 는 OnEnable 에서 트리를 만든다. 꺼진 오브젝트에 붙이고 에셋을 넣은 뒤 켠다
- 함정: 런타임 UI Toolkit 에는 tooltip 이 없다. `ToolkitKit.Tip` 으로 만든다
- 함정: Synty INTERFACE uGUI 프리팹(Crest, Section_Break 등)은 그대로 못 넣는다. `ToolkitKit.Prefab` 이 그 Image 묶음(스프라이트·색·크기·위치·반전)을 읽어 VisualElement 로 다시 쌓는다
- 함정: `Time.captureFramerate` 로 프레임 시계를 묶어도 `Time.unscaledDeltaTime` 은 실제 시간을 따른다(192-1 측정). 전투 카메라·배너·Fx 가 이 시계라서 예시 영상 녹화는 프레임마다 실제 33 ms 안에 끝내고 `targetFrameRate` 도 30 으로 둔다. 프레임 안에서 PNG 를 만들면(21 ms 넘게) 영상 속 카메라가 빨라진다 (docs/dev/howto-clips.md, #192)
