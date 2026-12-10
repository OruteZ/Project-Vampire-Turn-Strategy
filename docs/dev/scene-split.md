# 화면별 씬과 원정 지도 굽기 (#46)

화면마다 씬 하나, 원정 지도는 Unity 에서 손으로 옮길 수 있게 굽는다. 화면 요구사항은 각 기획서(docs/ui/*, docs/art/campaign-map.md), 전환 흐름은 docs/dev/architecture.md 2절.

## 1. 씬

| 씬 | Build | 들어 있는 것 | 컨트롤러 |
|---|---|---|---|
| `Assets/_Project/Scenes/Menu.unity` | 0 (시작) | Main Camera, Directional Light, Board (흐린 바탕용), Menu | `MenuFlow` |
| `Assets/_Project/Scenes/Camp.unity` | 1 | Main Camera, Campaign Map View (구운 지도 층 `World Map`), Camp. 실행 중 `World.unity`(풍경)를 겹쳐 부른다 | `CampFlow` |
| `Assets/_Project/Scenes/Battle.unity` | 2 | Main Camera, Directional Light, Board, Game (BattleView·BoardInput), Overlay | `BattleFlow` |

- 어느 씬에서 Play 를 눌러도 돈다. `Battle` 에서 바로 누르면 데모 1장으로 시작한다. `Camp` 는 지금 저장된 캠페인으로 L1 을 연다.

## 2. 씬을 넘는 것 (`Game/Screens/App.cs`)

- 캠페인 저장(`App.Campaign`), 장 선택의 마지막 상태(`App.Nav`)와 다음에 열 상태(`App.CampStart`), 시작할 전투(`BattleStage`·`Demo`·`Formation`·`StartNow`).
- 씬이 바뀌면 앞 화면의 카메라·안개·보드·UI 가 같이 사라지므로 손 정리가 없다.

## 3. 원정 지도

- 풍경은 `Scenes/World.unity` (Synty `Demo_Cathedral_01` 복사본)다. `CampaignMapView.Show` 가 겹쳐 불러 활성 씬으로 두고 그 씬의 카메라·AudioListener 를 끈다 (메인 메뉴의 `MenuFlow` 와 같은 방식). 기획서는 docs/art/campaign-map.md.
- 지도 층은 `Camp.unity` 의 `World Map` 이다. `CampaignMapLayout`(C# 굽기 표)을 도구 모음 > 지도 > **지도 층 굽기** 로 굽는다 (`Editor/CampaignMapBaker.cs`). 없는 것만 더하므로 손으로 옮긴 점·시점이 남는다. 처음부터 다시 지으려면 `World Map` 을 지우고 누른다.
- 장은 이름(`Region s1` … `Region s20`)으로 찾는다. 자식 점 `Marker`(표식)·`Brazier`(클리어 화로)·`View`(가까운 시점이 보는 점). 지역 오브젝트를 옮기면 모두 따라간다.
- 카메라 시점은 `World Map` > `Cameras` 아래 Cinemachine 카메라다(전경 `Shot Road`·`Shot Castle`, 장마다 `Shot s1`…`s20`. `Shot Camp` 은 야영지를 보는 시점으로 씬에 있지만 #153 부터 병영이 쓰지 않는다). 각도는 시점마다 Follow 오프셋이 정한다. `CampaignMapView.Look` 은 쓸 시점 하나만 켜고 렌즈 시프트로 빈 곳 가운데에 맞춘다. 이동은 `Main Camera` 의 `CinemachineBrain` 블렌드다 (#57).
- 성 안 면(11~20장)에서는 `CampaignMapView` 가 세계 씬 `Cathedral` 의 렌더러 가운데 높이 5 위의 것을 끈다 (campaign-map.md 3).
- 실행 중에 짓는 것: 클리어한 장의 화로(`World Map/Progress`), 고른 장 스폿광, 병영의 유닛 스튜디오와 그 병종(`CampaignMapView.BuildStudio`: 지도에서 멀리 떨어진 바닥·받침·뒷막·스폿 둘과 시점 `Shot Studio`. 병영에 있는 동안 세계 씬의 방향광·안개·주변광을 스튜디오 값으로 바꿨다가 나갈 때 되돌린다. docs/ui/upgrade.md 9, #153).

