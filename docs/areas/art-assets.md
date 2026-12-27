# 아트 에셋

유료 에셋이라 git 에 없다. 새 클론은 `docs/guides/asset-setup.md` 대로 `bash tools/assets/setup.sh` 를 돌린다(필요한 패키지만 임포트하고 확인). 게임이 참조하는 에셋 목록은 `tools/assets/required.tsv`. worktree 는 메인 트리의 `Assets/Synty` 를 junction 으로 잇는다 (`.claude/skills/verify-unity/SKILL.md` Launch).

## 분류·경로

| 분류 | 경로 | 원본 패키지 | 내용 |
|---|---|---|---|
| 다크 판타지 환경·소품·캐릭터 | Assets/Synty/PolygonDarkFantasy | POLYGON_Dark_Fantasy | 프리팹 647. 스켈레톤 `SM_Chr_Skeleton_01`, 뱀파이어 `SM_Chr_DarkLord_Male_01`, 석궁병 `SM_Chr_Hunter_Male_01`, 종지기 손종의 종 `SM_Prop_Bell_Large_01`(0.2배, `Art/Units/HandBell.prefab`), 바위 `SM_Env_Rock_0*`, 화로 `SM_Prop_Brazier_01`, 불 `FX_Fire_01` |
| 공용 | Assets/Synty/PolygonGeneric | POLYGON_Dark_Fantasy | 프리팹 495 |
| 기사 캐릭터 | Assets/Synty/SidekickCharacters/Characters/FantasyKnights | SIDEKICK_Fantasy_Knights | `FantasyKnights_01`~`06` 완성 프리팹 |
| 마을 사람 캐릭터 | Assets/Synty/SidekickCharacters/Characters/FantasyVillagers | SIDEKICK_Fantasy_Villagers | `FantasyVillagers_01`~`05` 완성 프리팹 |
| 사람 몸 바탕 | Assets/Synty/SidekickCharacters/Characters/HumanSpecies | SIDEKICK 둘 다 | `HumanSpecies_01`~`04` |
| 웨어울프 캐릭터 | Assets/Synty/PolygonWerewolf | POLYGON_Werewolf | `SM_Chr_Werewolf_01`·`SM_Chr_Werewolf_Undead_01`, 꼬리 부착물. 사람 모습 캐릭터는 없다. 웨어울프 병종은 없앴고(#132) 모습 에셋도 지웠다(#190). 이제 `PolygonWerewolf` 폴더의 에셋은 아무 데도 쓰지 않는다(`required.tsv` 에 이 팩으로 잡힌 것은 여러 팩에 같이 든 PolygonGeneric 공용 파일) |
| 어두운 성 소품 | Assets/Synty/PolygonDarkFortress | POLYGON_Dark_Fortress | 심문관 `SM_Chr_Inquisitor_01`, 바닥 함정 `SM_Prop_Trap_Floor_01`, 망루 `SM_Prop_Scaffolding_04`(테마 5개의 `tower`, 아군이 널 높이 0.6 에 선다. `BoardView.TowerTop`). 데모 씬 `Scenes/Demo_Buildings` 의 방(`Keep/*`)을 장 꾸밈에 통째로 옮겨 쓸 수 있다. `SM_Prop_Rug_0*`·`SM_Prop_Chandelier_01` 등은 PolygonDarkFantasy 와 이름이 같아 경로로 고른다 |
| 왕국 성 건물 | Assets/Synty/PolygonFantasyKingdom | POLYGON_Fantasy_Kingdom | 성 벽 `SM_Bld_Castle_Wall_*`, 스테인드글라스 창 `SM_Bld_Castle_Wall_Window_Fancy_Tall_01`, 둥근 기둥 `SM_Bld_Castle_Pillar_Stone_Round_01`, 돌바닥 5m `SM_Bld_Castle_Floor_Stone_01`. 캐릭터 `SM_Chr_Peasant_Female_01`+`SM_Item_Candlestick_01`(Lamp)·`SM_Chr_Soldier_Male_01`(Shield)·`SM_Chr_Monk_01`(Bell, 손종 손잡이는 `SM_Prop_Bar_Tap_Handle_04`) |
| 활·석궁 무기 | Assets/Synty/PolygonBowCrossbow | POLYGON_Bow_Crossbow | 리깅된 활 `SM_Wep_Rigged_Bow_01`·`_NativeAmerican_01`(시위 뼈 `bowString`), 화살 `SM_Prop_Arrow_01`, 리깅된 석궁 `SM_Wep_Rigged_CrossBow_01`, 석궁 화살 |
| 기본 이동 애니메이션 | Assets/Synty/AnimationBaseLocomotion | ANIMATION_Base_Locomotion | |
| 활 전투 애니메이션 | Assets/Synty/AnimationBowCombat | ANIMATION_Bow_Combat | |
| 검 전투 애니메이션 | Assets/Synty/AnimationSwordCombat | ANIMATION_Sword_Combat | |
| HUD | Assets/Synty/InterfaceDarkFantasyHUD | INTERFACE_Dark_Fantasy_HUD | uGUI 프리팹 327 |
| 메뉴 UI | Assets/Synty/InterfaceDarkFantasyMenus | INTERFACE_Dark_Fantasy_Menus | uGUI 프리팹 228 |
| 메인 메뉴 바탕 | Assets/Synty/PolygonDarkFantasy/Scenes/Demo_Cathedral_01.unity | POLYGON_Dark_Fantasy | 백작성·큰 달 데모 씬. Build Settings 에 있고 `MenuFlow` 가 겹쳐 불러 그 씬 카메라로 그린다 (#116). |
| UI 공용 스프라이트·셰이더 | Assets/Synty/InterfaceCore | INTERFACE 둘 다 | |
| 행동 그림 | Assets/_Project/UI/Bar | 자작 SVG (#153 기획안 HTML 의 그림을 옮김, #166) | 24 격자 흰 아이콘: `mov` `atk` `skull` `hp` `def` `rng` 은 HTML 그대로, `heal` `trap` `lamp` `mound` `bury` 는 새로 그림. `movink`·`atkink` 는 머리 위 표시용으로 어두운 테두리를 두른 것(30 격자, #213). 태세는 `guard`·`charge`, 규칙 요약과 규칙 카드의 달은 `moon`(팩에 달 그림이 없다, #213). 가져오기 설정의 Viewport Options 는 Preserve Viewport: 격자의 빈 둘레까지 그려 크기가 서로 맞는다 (battle-hud.md 3-4 6) |
| 종이·나무판·봉인 그림 | Assets/_Project/UI/Paper | 자작 PNG (#213, 서명만 아래 줄) | 9-slice 로 까는 `night`(밤 종이) `page`(읽는 창의 밝은 종이) `black`(검은 종이) `card`(고른 카드) `plank`(나무판) `board`(창의 나무판, 그늘은 `board-shadow`)는 화면의 2배로 그렸다(`Theme.uss` `.mat-*`). `seal`(봉인) `ribbon`(리본) `pole`(두루마리 축)은 그림 그대로. 새 9-slice 그림은 `night` 의 가져오기 설정을 베낀다 |
| 결과 창의 종이와 서명(승리 종이는 출정 명령서도 쓴다) | Assets/_Project/Resources/Ending, 서명은 UI/Paper/sign.png | 자작 렌더(`tools/ui/ending/`, #207) | Synty 모델을 위에서 내려다본 그림: `SM_Item_Parchment_04`(PolygonFantasyKingdom), `SM_Prop_Scroll_Open_01`(PolygonDarkFortress). 마른 얼룩은 그려서 종이에 겹친다 |
| 블록아웃 (회색 블록·격자) | Assets/Synty/PolygonPrototype | POLYGON_Prototype | 블록아웃 전장의 바닥 재질 `PolygonPrototype_Grid_06`, 테마 `Themes/Prototype` (#138·#175, docs/art/stage-dressing.md 6) |
| 다크 판타지 장원 맵 | (임포트 안 함) | POLYGON_Maps_Dark_Fantasy_Manor | `UPackage/` 에 받아만 둠. 자기 파일은 `PolygonMapsDarkFantasyManor` 183개, 나머지 `PolygonGeneric`·`SyntyPackageHelper` 1326개는 이미 있는 것과 같은 GUID 라 Prototype 처럼 자기 폴더만 남겨 임포트한다 |

## 결정
| 결정 | 상태 | 날짜 | 출처(이슈) |
|---|---|---|---|
| 길의 포장석과 마루는 유지하고 연결된 돌바닥은 격자 밖까지 같은 크기의 정사각 판석으로 잇는다. 거친 땅은 칸에 맞춘 자갈밭으로, 미는 바위는 둥근 돌구슬로 표시한다 (docs/art/stage-dressing.md 1-1) | 시험 중 | 2026-12-21 | #203 |
| 보드 둘레를 장별 Synty 소품으로 꾸미고, 카메라가 화면 전체를 그린다 | 확정 후보 | 2026-11-07 | #34 |
| 전투 보드 꾸미기는 장별 프리팹(`Assets/_Project/Art/Stages/<장 id>.prefab`)으로 굽고, 구운 뒤엔 프리팹이 기준(사람·에이전트가 직접 고침). 장별 조명도 프리팹 안에 두고, 베이크 조명이 필요한 장만 나중에 씬으로 | 확정 후보 | 2026-11-09 | #101 |
| 1~20장은 `Stages/<장 id>.prefab`과 `<장 id> Terrain.asset`을 쓴다. 벽은 유닛보다 높게, 틈은 낮은 소품이나 물길로 구분한다. 블록아웃 테마는 새 장을 시험할 때 쓴다 (docs/art/stage-dressing.md 6) | 시험 중 | 2026-12-12 | #175 |
| 전투 VFX 의 판 모양(소용돌이·고리·줄기)은 유닛 앞에 세우지 않고 바닥에 깐다. 몸 높이엔 작은 입자만 (docs/art/vfx.md 1) | 시험 중 | 2026-12-01 | #161 |
| glsl-studies 는 플립북으로 굽지 않고 함수만 실시간 셰이더로 옮긴다(D). 흡혈 소용돌이도 D (docs/art/vfx.md 2) | 시험 중 | 2026-12-01 | #161 |
| 보름달 흡혈은 뱀파이어가 박쥐(Synty `FX_Bats_01` 2D 날갯짓 플립북)와 함께 표적 옆으로 순간이동해 공격 동작으로 쓰러뜨리고, 쓰러지는 것을 보인 뒤 다시 박쥐 순간이동으로 돌아온다. 카메라는 Cinemachine 흡혈 샷으로 섞어 들어갔다 나온다. 3D 박쥐 모델은 들이지 않는다. 날갯짓 소리는 whoosh_2 로 대신 (docs/art/vfx.md 4, battle-camera.md 5) | 시험 중 | 2026-12-14 | #188 |
| 전투 맵 꾸밈 피드백은 exe 툴(`tools/stage-review`)로 모으고, 반영은 세션에서 에이전트가 한다. 블록아웃을 넘어 실제 꾸미기까지 (docs/art/stage-dressing.md 7) | 확정 후보 | 2026-11-17 | #143 |
| 긴 벽은 각도를 조금씩 바꿔 이어 붙이고 모퉁이는 사선으로 잇는다. 떨어진 한두 칸에는 구역에 어울리는 나무나 석상을 놓는다 | 시험 중 | 2026-12-12 | #143 |
| 틈(`_`) 칸을 땅처럼 메우고 싶으면 모습 칸 `-`(평지)를 쓴다 | 확정 후보 | 2026-11-17 | #143 |
| 주상절리(`SM_Env_Basalt_*`, `SM_Env_Cliff_Basalt_*`)는 협곡 벽 같은 대형 오브젝트로만 쓴다. 한 칸 막힌 칸·작은 둘레 소품으로 줄여 쓰지 않는다 | 확정 후보 | 2026-11-17 | #143 |
| 무기는 쥐는 법(`Hold`: 칼날·창·자루·그대로)으로 붙이고, 루트 모션은 모델만 움직인다(칸 자리·걷기는 코드) | 확정 후보 | 2026-11-07 | #42 |
| 배치 때 아군은 북쪽, 적은 남쪽을 본다. 잠든 뱀파이어는 관만 보인다 | 확정 후보 | 2026-11-07 | #42 |
| 검사·기사·궁수·농민은 그대로, 특수 직업만 판타지로: 역병 의사 → 성녀, 사냥꾼 → 연금술사(2026-12-25 #202 에서 종지기로 바꿈), 웨어울프는 새 병종(#132 에서 뺌). key 는 그대로 | 확정 후보 | 2026-11-11 | #111 |
| 등에 진 새장·꾸러미·배낭처럼 싸움에 안 어울리는 장식은 뺀다(검사, 기사, 농민 창병). 기사는 검사보다 크게, 더 넓은 검 (unit-visuals.md) | 시험 중 | 2026-12-27 | #202, 빌드 리뷰 |
| 관은 석관 `SM_Prop_Tomb_01`, 색칠 없이 | 확정 후보 | 2026-11-08 | #82 |
| 원정 지도 풍경 `Assets/_Project/Scenes/World.unity` 와 원정 길·성 안의 지형 데이터는 git 에 올린다. 지도에는 각 장의 Synty 프리팹을 배치하고 메인 메뉴는 원본 `Demo_Cathedral_01` 을 그대로 쓴다 | 시험 중 | 2026-12-12 | #152 |

## 맡길 때
- 유료 에셋(`Assets/Synty/`, `UPackage/`)은 git 에 올리지 않는다(공개 저장소, 라이선스, .gitignore). 새 클론은 docs/guides/asset-setup.md 대로 `bash tools/assets/setup.sh`. 팀원의 패키지 받기는 NestResources(회사 드라이브)가 맡고 `setup.sh` 가 부른다. 이 프로젝트에선 nestresources 스킬의 기본 폴더(`Assets/Synty`)가 아니라 `UPackage/` 로 받는다(`.unitypackage` 는 Assets 밖에). Synty 참조를 더하거나 빼면 `node tools/assets/scan.mjs` 로 목록을 다시 뽑아 같이 커밋한다
- 새 3D 에셋은 애니메이션에 거슬릴 부분(관절, 턱, 눈, 회전부, 튀어나오는 부분 등)을 무조건 별도 파츠로 나누고, 파츠 분해표에 분리 이유(어떤 애니메이션 때문인지)·피벗·미러·재사용 여부를 적는다
- 생성 API 키는 환경변수(OPENAI_API_KEY, MESHY_API_KEY)에서 읽는다. 프록시가 키를 넣는 환경(클라우드)에선 헤더 없이 보낸다. 프로세스에 키가 없으면(세션 재시작 전) 실행 직전 사용자 범위 환경변수에서 읽어 넣는다(값은 출력하지 않는다)
- 생성 API 가 모델 이름을 거부하면(예: "does not exist") 쓸 수 있는 모델을 확인해 보고한 뒤 바꾼다
- 함정: 유닛·칸 표시·마우스 고르기 높이는 모두 `BoardView.OnGround`/`Stand` 를 거친다. 새로 칸 위에 무언가 세울 때 `TileTop` 을 더하지 말고 이것을 쓴다 (battle-terrain.md 4)
- 함정: `TerrainData` 는 `heightmapResolution` 을 먼저 정하고 `size` 를 정한다. 거꾸로 하면 크기가 되돌아간다
- 함정: `POLYGON_Prototype` 패키지에는 이미 있는 `PolygonGeneric`·`SyntyPackageHelper` 1303개가 같은 GUID 로 들어 있어 통째로 임포트하면 다른 판으로 덮인다. #138 은 `PolygonPrototype` 1073개만 남긴 패키지로 다시 묶어 임포트했다
- 함정: 꾸미기 프리팹 굽기는 프리팹이 없는 장만 짓는다(손맞춤 보존). 한 장을 규칙대로 다시 보려면 그 프리팹을 지우고 누른다. 맵 칸을 바꾸면 `StageDressingTests` 가 그 장을 잡는다 (docs/art/stage-dressing.md 4)
- 함정: 애니메이션 팩마다 Sidekick 전용판 클립(`A_MOD_*`)이 따로 있다. Sidekick 캐릭터에는 그쪽을 쓴다. 무기 자리 뼈는 Sidekick `prop_r`/`prop_l`, Polygon 캐릭터 `Hand_R`/`Hand_L`. 단 Sidekick 판 검 클립은 `prop_r` 도 움직여서, 찌르기(`HeavyStab01`)는 비스듬히 쥔 무기가 뒤로 뒤집힌다. 그 클립만 Polygon 판을 쓴다(대기·걷기는 그 뼈를 안 움직인다, #210)
- 함정: `SM_Chr_PlagueDoctor_01` 은 죽마(`Stilt`) 부착물이 발밑으로 뻗어 키 맞추기(`FitHeight`)에서 몸이 작아지고 죽마가 바닥 아래로 내려간다 (#111 확인 목록)
- 함정: Sidekick 프리셋은 메시 하나라 모자 같은 부품만 끌 수 없다. 부품을 고르려면 Sidekick 도구로 새로 만든다 (`.claude/skills/synty-reload`) 등 장식만은 뼈로 뺄 수 있다: `UnitLook.bareBack` (unit-visuals.md 3-5, #202)
- 함정: Synty `Sidekick Character Tool` 창(ModularCharacterWindow)이 열려 있으면 플레이 중 에디터 창 갱신(`HostView.SendUpdate`)이 한 프레임 8~10초 멈춘다(보름달 적 턴 끝 무렵에 잘 걸림). 게임이 아니라 에디터 문제라 빌드엔 없다. 도구를 다 쓰면 창을 닫는다. 확인 도구는 플레이 전에 닫는다 (#197)
- 함정: 구운 캐릭터는 굽기마다 GUID·fileID 가 새로 정해진다. 에셋 참조로 가리키지 말고 `UnitLook.recipe` 이름으로 찾는다
- 함정: 애니메이션 패키지 임포트 때 `Rig Error: Copied Avatar Rig Configuration mis-match` 경고가 수백 개 나온다. Synty 쪽 설정이라 오류가 아니다. 이 클립을 PolygonDarkFantasy 캐릭터에 쓸 때 자세가 맞는지는 P7 에서 본다.
- 함정: SIDEKICK 패키지의 에디터 스크립트가 Synty 서버에서 Sidekick 도구를 스스로 내려받아 `Assets/DownloadCache/` 에 둔다 (gitignore 됨). 도구 데이터는 `Failed to load tool data` 로 불러오지 못했다. 완성 프리팹만 쓰고 도구는 들이지 않았다.
- 함정: Dark Fantasy 무기를 `prop_r` 에 회전 0 으로 붙이면 날이 몸 뒤로 간다(역수). 쥐는 법이 `AsIs` 인 칼·창이 그렇다. 새 무기는 쥐는 법을 꼭 고른다. `UnitLookTests` 가 몸 뒤로 뻗은 무기를 잡는다
- 함정: Sidekick `prop_l` 에 맞춘 Dark Fantasy 방패(`SM_Wep_Shield_01`)·소품을 Polygon 손에 `AsIs` 로 붙이면 방향이 틀어진다. 방패는 왼손 회전 (270, 0, 0) 을 더해 Sidekick 과 같은 모습으로(방패병·중장 해골, #191). 촛대는 칼처럼 밑동을 쥔다(`Blade`)
- 함정: `Animator.Update(0)` 로 에디터에서 자세를 잡을 때 화면 밖이면 컬링돼 T 자세로 남는다. `cullingMode = AlwaysAnimate` 를 먼저 준다
- 함정: Sidekick 뼈대의 `ik_*` 보조 뼈(`ik_hand_gun` 등)는 클립이 움직이지 않아 기본 자세 자리에 남는다. 자세를 뼈 위치로 잴 때 뺀다 (#155 `UnitLookTests`)
- 함정: 애니메이션 패키지끼리 같은 파일이 있어 `Overriding existing asset with new GUID from package` 경고가 3건 나왔다. 그 파일을 참조할 때 GUID 가 나중 패키지 것이다.

## 보드·유닛에 쓰는 것

- 장별 프리팹의 `Roads`에는 바닥재와 길 소품이 함께 있다. 6장 마을길의 `SM_Prop_Path_Brick_Group`은 포장석 소품이다. 성 안 석재 크기는 19장 남동쪽 방을 기준으로 전투 시점에서 비교한다.
- 3장과 10~20장의 연결된 판석은 `Art/Shaders/StoneFloor.shader`로 월드 XZ 좌표에 맞춘다. `Floor_Tiles_01`의 4×4 색·요철 무늬가 8×8에 반복돼 바닥 조각의 폭·길이·회전과 무관하게 한 장이 2×2다. `SM_Bld_Base_Floor_Combined_01`은 윗면(재질 슬롯 1)에만 `LargeFloorTiles.mat`을, `SM_Bld_Floor_Tile_01·02·03`은 `FortressSlate.mat`을 쓴다. 11·12·19장은 같은 높이로 이어지는 `Props` 쪽 석재까지 맞춘다. 벽 윗면과 다른 층의 방은 별도다.
- 거친 땅은 `ArtCatalog.gravel`의 `Art/Setpieces/Gravel.prefab`을 쓴다. Polygon Generic의 `SM_Gen_Env_Rock_Pebbles_01·03·04`를 한데 모아 03에 밝은 `Gravel.mat`을 입혔다. 자갈 윗면은 지면에서 0.048칸으로, 19장 계단참(0.037) 위와 진영 고리(0.05) 사이에 둔다.
- 미는 바위는 Cemetery·Wall·Gate·Castle 테마의 `boulder`에 Polygon Fantasy Kingdom의 `SiegeEngines/SM_Wep_Rock_01`을 연결한다. 가로·세로·높이 중 가장 짧은 축이 가장 긴 축의 97%인 돌구슬이다.
- 장의사 흙더미는 `ArtCatalog.mound`에 연결한 Polygon Fantasy Kingdom의 `SM_Prop_Gravestone_Dirt_01`을 쓴다. 가장 높은 지점이 칸 반지름의 0.53배라 낮은 장애물 높이 안에 든다.
- 보드: docs/art/battle-terrain.md·stage-dressing.md (테마 `Assets/_Project/Art/Themes/<테마>.asset`, 목록 `ArtCatalog.asset`). 원정 지도: docs/art/campaign-map.md.
- 유닛: `Assets/_Project/Art/Units/*.asset`(`UnitLook`)과 docs/art/unit-visuals.md. 모델 바꾸기(Sidekick 레시피) 절차는 `.claude/skills/synty-reload`.

## 전투 VFX (#161, docs/art/vfx.md)

이벤트마다 낼 VFX 목록과 만드는 방식은 docs/art/vfx.md, 코드는 docs/dev/vfx.md. glsl-studies 셰이더는 화면 전체 레이마칭이라 실행 중에 그대로 돌리지 않는다.

- Synty FX 프리팹은 거의 다 판 전체에 계속 깔리는 환경용(수명 5~30초, 범위 3~20칸, prewarm)이라 전투 한 번 터지는 이펙트로 그대로 못 쓴다. 쓰려면 뿜는 법을 통째로 바꾼다(`BattleFx` 의 prefab 인자). 지금은 박쥐 `FX_Bats_01`(`ArtCatalog.bats`)만 모습을 빌린다(관 열림, 흡혈 순간이동 `BattleFx.BatsOut`·`BatsIn`)
- 입자 색은 감마 값 그대로 쓴다. Unity 가 리니어 공간에서 입자 정점색을 이미 바꿔 주므로 셰이더에서 또 바꾸면 거의 검게 나온다
- 전투 카메라 맞춤 시점에서 유닛 키가 화면 60px 남짓이다(1080p). 몸 높이 이펙트는 0.1~0.6 크기, 땅·바탕(밝은 회청색)과 대비되는 색이어야 읽힌다
