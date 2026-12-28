# VFX 구현 기록

기획: docs/art/vfx.md. 주제 #161.

## 구조

- `Game/BattleFx.cs`: 몸 높이·먼지·연기 이펙트. 이벤트마다 정적 함수 하나(`MeleeHit`, `RangedHit`, `Wound`, `SilverHit`, `Execute`, `Earth`, `Rise`, `Shift`, `Rite`, `Trap`, `Heal`, `Repel`, `Ring`, `Chain`, `Wake`). 이펙트 = `Burst` 값(개수·퍼짐·속도·수명·크기·중력·색·메쉬) 몇 개. 코드로 `ParticleSystem` 을 만들어 한 번 터뜨리고(`stopAction = Destroy`) 시드를 고정한다(vfx.md 1 무작위 없음). 메쉬는 정이십면체(연기·먼지·섬광, 코드에서 만듦)와 내장 정육면체(파편·불티), 셰이더 `Resources/Shaders/FxUnlit`(입자색 × 고정 빛, 면이 보이게).
- `Burst` 숫자만 고치면 모양이 바뀐다. 새 이펙트는 `Burst` 하나와 함수 한 줄.
- Synty 프리팹을 빌릴 때는 `Play(burst, at, prefab)`: 프리팹을 띄우고 뿜는 법만 `Burst` 로 덮어쓴다(반복·prewarm·범위를 끔). 지금은 박쥐 `ArtCatalog.bats` = `FX_Bats_01` 하나.
- 흡혈 순간이동 박쥐: `BattleFx.BatsOut`(연기 + 박쥐 10마리 위로 흩어짐), `BattleFx.BatsIn`(반지름 1.2 공 표면에서 속도 -반지름/시간·수명 = 시간으로 쏴서 모두 같은 순간 가운데에 닿음, `Burst.Gather`). 박쥐 프리팹 버스트는 모두 날갯짓을 프레임 속도(16 fps)로 고정한다(프리팹은 수명 20초에 맞춘 반복이라 짧은 수명에선 너무 빠르다). 모여듦은 프리팹의 월드 충돌을 끈다(가운데 닿기 전에 멈추지 않게).
- `Game/GroundFx.cs`: 바닥에 눕힌 쿼드 셰이더. 흡혈 소용돌이(`DrainVortex`, 지름 2.6, 회복 3), 육각 고리(`GroundRing`, 치료 금빛 2.2, 흡혈 실패 은빛 2.8). 바닥에서 0.05 띄우고 앞뒤 0.15초 흐려진다. 고리는 `_Progress`(0→1)로 퍼진다.
- 보름달 표적의 낙인 문양(`GroundFx.Sigil`, 셰이더 `PreySigil`): 표적 유닛의 자식이라 걸어도 따라간다. `_Sear`(0→1, 0.3초) 새겨짐, `_Glow` 는 `Fx.PulseK` 박자, `UnitView.Brand`/`Unbrand` 로 켜고 끈다. 둘 다 실시간 시계.
- 셰이더 큐는 모두 `Transparent+20`: 격자 오버레이(`Overlay.shader`, `Transparent+10`)보다 나중에 그려야 칸 채움에 덮이지 않는다.
- glsl-studies 에서 옮긴 소용돌이 함수의 고지: `Resources/Shaders/THIRD_PARTY_NOTICES.md`.

## BattleView 연결 (vfx.md 3)

| 이벤트 | 이펙트 |
|---|---|
| `Popup Drain` 다음 같은 표적의 `Hit` | `BattleView.Bite`: `Blink`(= `Vanish` 박쥐 흩어짐 + 뷰 끄기, 동시에 `Appear` 표적 옆에 박쥐 모여듦 → 뷰 켜기 + 연기, 0.25 × Pace) → `Swing`(공격 동작, 뱀파이어의 전조 `UnitView.WindUp` × Pace) → 닿는 순간 표적 맞음·피 튐·`GroundFx.Drain`(0.5 × Pace). 표적 `Died` 에서 0.4 × Pace 쓰러짐을 보인 뒤 `BlinkHome`(같은 `Blink` 로 제자리) |
| `Popup Feed` / `Heal` / `DrainFailed` | `GroundFx.Feed` / `BattleFx.Heal` / `BattleFx.Repel` (0.5 × Pace) |
| `Popup Bell` / `Chain` | `BattleFx.Ring` / `BattleFx.Chain` (0.5 × Pace). `Chain` 은 이어서 두 유닛이 서로의 자리로 간다(`BattleView.TradeSeconds` × Pace). 걸음 이벤트는 따로 없다 |
| `Hit` (흡혈 아님) | `HitFx`: 공격자 없음 → 휩쓸기 또는 함정, 같은 편 → 처형 연기, 칸 거리 2 이상 → 원거리 파편, 아니면 근접 섬광. 더해서 은탄(이벤트 `Silver`) 은빛, 피해 `BattleCamera.BigDamage`(4) 이상 피 튐(하수인은 뼛가루). 자리는 `Body(표적)` 에서 때린 쪽으로 `FrontOfBody` 만큼 나온 곳 |
| `Died`, `Buried`, `Heaped`, `Arrived`, `Opened` | `BattleFx.Earth` (흙먼지) |
| `Rose` | `BattleFx.Rise` (검붉은 안개) |
| `Woke` | `BattleFx.Wake` (큰 흙먼지 + 박쥐) |
| `Blinked` (값 1 = 물러나기) | `BattleView.Fly`: `Vanish` → `BattleFx.BatsFly`(모두 같은 속도 `Burst.Drift` + 중력으로 활 모양, 0.5 × Pace) → `Appear`. 꺼 둔 모델을 함께 옮겨 카메라와 체력 막대가 떼를 따라간다. 값 0(춤)은 `Blink` 그대로 |
| `Rallied` 다음 `Roused` 여럿 | `BattleView.Rally`: 여유(`LeadFor`) → `Swing` → `popup.rally`·`SoundCatalog.rally`·흔들림 → 0.25 × Pace → `BattleCamera.Gather`(무리까지 담는 샷)·`BattleFx.Rally`(깨우는 거리까지 퍼지는 고리) + 누운 칸마다 `BatsFly`(0.4 × Pace) → `BattleFx.Called`(고리 + 안개). `Path` 가 누운 칸이다. 일어나는 것은 이어지는 `Roused` 묶음이 한다. 카메라는 `BattleCamera.rallying` 동안 이 샷들을 놓지 않는다 |
| `PreyMarked` | 찍기 동작(`Swing`) → `BattleFx.MarkPrey`(0.5 × Pace) → `BattleFx.Sear` 불티 + `Brand(true)`. 배속 0(불러오기 따라잡기)이면 `Brand(false)` 만. 물기(`Bite`)에서 0.15초, `Died` 에서 0.3초에 `Unbrand`. 불러온 판은 `BattleView.Begin` 이 `EatTarget` 에 바로 `Brand(false)` |

- 죽은 유닛도 공격자·표적의 편·칸·종류를 알아야 해서 `BattleView.models` 에 뷰를 만들 때의 `Unit` 을 둔다(죽어도 지우지 않음).
- 공격자 없는 `Hit` 판정: `striker` = 마지막으로 친 유닛, 걷기가 나오면 0. `striker` 가 휩쓸기(`Ability.Sweep`)면 근접 섬광, 아니면 함정.
- 입자는 실시간 초로 돈다(재생 배속 `speed`·`Pace` 를 따르지 않는다). 바닥 판은 `Wait()` 로 늘어난다.

## 확인하는 법

- 디버그 창(도구 모음 > 디버그 창) "VFX" > 이펙트 고르고, 플레이 중 전투에서 "VFX 보기". 표적은 뱀파이어와 가장 가까운 아군.
- 에이전트 스크린샷: 이펙트가 0.2~1.4초라 eval 한 번(약 1.7초)이면 끝난다. 게임이 `Time.timeScale` 을 1 로 되돌리므로 느리게 할 수 없다. 이펙트를 띄우는 eval 안에서 `WaitForSeconds(t)` 뒤 `EditorApplication.isPaused = true` 하는 코루틴을 걸고, 멈춘 뒤 `vu.sh shot`, 다시 `isPaused = false`.
- 이벤트 재생 경로는 리플렉션으로 `BattleView.Play(BattleEvent, true)` 를 코루틴으로 부른다.
- 흡혈 순간이동은 모두 `Play` 안에서 기다린다(`IsBusy` 에 따로 더하지 않음). 뱀파이어가 표적 옆에 있는 동안(`biter`) 표적의 체력·쓰러짐 말고 다른 이벤트가 오면 그 전에 `BlinkHome`. 카메라: `BattleCamera.BiteShot`(Cinemachine 흡혈 샷 켜기, 섞는 시간 = 순간이동) → `Blow`(흔들기·멈춤) → `EndBiteShot`.

## 함정

- Synty FX 프리팹은 환경용이라(수명 5~30초, 범위 3~20칸, prewarm) 그대로 띄우면 판 전체에 깔린다.
- 입자 정점색은 Unity 가 리니어 공간에서 이미 바꿔 준다. 셰이더에서 `GammaToLinearSpace` 를 또 하면 거의 검게 나온다. 바닥 판(쿼드)의 셰이더 안 색 상수는 감마라 바꿔야 한다.
- 에디터에서 `GetComponent<T>()` 는 없을 때 가짜 null 을 돌려줘 `??` 가 안 먹는다. `TryGetComponent`.
