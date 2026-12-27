# 튜토리얼: 안내 창과 서장

> 출처: docs/design/overview.md, combat.md, vampire.md, ui.md, campaign.md (커밋 40bcaae8). 이슈 #192 (앞 판 #164: 왼쪽 안내 카드 + 서장)
> 함께 보는 기획서: docs/ui/battle-hud.md (조작 3-4·6, 규칙 요약 6-1, 확인 창 6-6), docs/ui/rule-cards.md (장별 규칙 카드), docs/ui/settings.md, docs/content/stages.md (서장 지도), docs/systems/full-moon.md, docs/systems/props.md
> 스타일: docs/art/ui-style.md (6 버튼, 11-5 구분선, 14-3 번호 배지, 15 고정 크기, 16 화면 배치)
> 목적: 처음 하는 플레이어가 행동 하나하나를 그 일이 처음 벌어지는 순간에 배운다. 그 순간 화면 가운데에 실제 플레이 예시 영상과 번호 붙은 안내를 띄우고, 창을 닫은 뒤에도 그 일을 해낼 때까지 "지금 할 일" 을 HUD 에 남긴다. 수는 플레이어가 둔다. 대본으로 끌고 가거나 배울 행동만 누르게 잠그지 않는다.

## 요구사항

### 1. 언제 뜨는가

1. 캠페인 전투(서장 포함)에서 설정의 안내(8절)가 켜져 있을 때만 본다. 데모 전투에는 없다.
2. **단계가 시작될 때 한 번 본다.** 단계는 첫 배치, 증원 배치, 아군 턴이다. 그 단계의 첫 조용한 때(3)에 2절 표에서 조건이 참이고 아직 안 본 **순간**을 표 순서로 모아 **안내 묶음** 하나를 만든다. 묶음은 **안내 창**(3절) 하나에서 쪽을 넘기며 이어 본다(3-4). 한 묶음은 **3쪽**까지다. 넘친 순간은 본 것이 아니므로 다음 단계가 시작될 때 다시 모인다. 영상(5절)이 아직 없는 순간은 모으지 않는다(3-1 4).
3. **조용한 때에만 뜬다.** 아래가 모두 참일 때 본다. 하나라도 거짓이면 참이 될 때까지 기다린다.
   - 배치 단계(첫 배치·증원 배치) 또는 아군 턴이다. 적 턴 재생 중이 아니다. 전투가 끝나지 않았다.
   - 다른 창이 없다: 규칙 카드, 규칙 요약, 메뉴, 저장·불러오기, 설정, 확인 창, 유닛 상세, 결과.
   - 연출이 없다: 유닛 이동·공격·쓰러짐 재생, 카메라 연출, 턴·증원 배너, 배치 끌기 중.
4. **단계 도중에는 뜨지 않는다.** 묶음은 단계마다 한 번이다. 모을 때 맞는 순간이 없으면 그 단계에는 창이 없다. 단계 도중에 조건이 참이 된 순간은 다음 단계가 시작될 때 모인다. 행동 하나마다 창이 끼어드는 일이 없다.
   - 전투를 불러왔거나(F8, 불러오기, 다시 하기) 단계 도중에 안내 설정을 켰으면, 그 단계의 묶음을 아직 모으지 않은 것이라 첫 조용한 때에 모은다.
   - 예외는 `end` 하나다. 아군 턴 도중, 모든 아군이 행동을 마친 조용한 때에 혼자 뜬다(2절 도중 순간). 그 턴에 할 일이 끝난 자리라 플레이를 끊지 않는다.
5. 배치 단계가 열릴 때 규칙 카드(rule-cards.md)가 있으면 카드가 먼저다. 마지막 카드를 닫으면 바로 그 단계의 묶음을 본다.
6. 조건은 묶음을 모으는 그때(첫 조용한 때)의 판으로 본다.
7. **본 것으로 치는 때: 그 쪽을 넘기거나 닫았을 때**(3-3 의 입력). 캠페인 저장 `seen` 에 id `howto:<id>` 로 남고 다시 저절로 뜨지 않는다. 아직 넘기지 않은 쪽은 본 것이 아니다: Esc 로 건너뛴 쪽, 창이 떠 있는 채로 전투를 떠났을 때 보던 쪽과 그 뒤 쪽은 다음 단계 시작에 다시 모인다. 진행 초기화는 이 기록도 지운다.
8. **규칙 카드와 겹치는 것.** 아래 안내 창을 닫으면 짝인 규칙 카드 id 도 `seen` 에 넣는다. 그래서 서장에서 배운 규칙은 1장 배치 때 카드로 다시 뜨지 않는다. 카드를 먼저 본 플레이어(서장을 건너뜀)에게는 안내 창이 그대로 뜬다(카드는 규칙, 창은 하는 법과 영상).

| 안내 창 | 같이 본 것으로 치는 규칙 카드 |
|---|---|
| `corpse` | `rule:turn` (변이) |
| `wake` | `rule:light` (빛) |
| `moon` | `rule:moon` (달) |

9. 옛 `guide:<id>` 기록(#164 의 왼쪽 카드)은 읽지 않는다. 옛 저장에서도 안내 창은 처음부터 뜬다. 서장 기록 `intro` 는 그대로 쓴다.

### 2. 순간 표

- "뜨는 조건" 이 참이고, 아직 안 봤고, 영상이 있는 순간이 그 단계의 묶음에 든다(1-2, 3-1 4). 3번부터는 아군 턴에만 본다(1·2번은 배치 단계).
- **도중 순간:** 표에 "도중" 이라 적힌 순간(`end` 하나)은 묶음에 들지 않고, 아군 턴 도중 조건이 참인 조용한 때에 혼자 뜬다(1-4). 그 밖의 순간은 모두 단계가 시작될 때만 본다.
- "글이 끝나는 때" 는 늘 보이는 안내 글(4절)이 사라지는 때다. 적힌 일이 없어도 그 단계(배치 단계, 그 아군 턴)가 끝나면 사라진다.
- "가리키는 칸" 이 있으면 글이 떠 있는 동안 그 칸에 맥박 고리(4-5).
- 조건은 고른 아군이 아니라 판 전체로 본다(단계가 시작될 때는 고른 아군이 없다). "행동 전 아군" = 아직 행동하지 않은 아군. 쓸 수 있다 = 그 아군을 골랐을 때 행동 판의 그 칸이 흐리지 않다(battle-hud.md 3-4 3).

| 순서 | id | 뜨는 조건 | 글이 끝나는 때 | 가리키는 칸 |
|---|---|---|---|---|
| 1 | `place` | 첫 배치 단계 (증원 배치 아님) | 전투 개시 | |
| 2 | `reinforce` | 증원 배치 단계 (reinforce.md 2) | 배치 완료 | |
| 3 | `move` | 아직 이동도 행동도 안 한 아군이 있다 | 아군 하나가 이동하거나 자리를 바꿈 | |
| 4 | `shoot` | 사거리 2 이상인 행동 전 아군이 있다 | 원거리 아군이 적을 공격함 | |
| 5 | `attack` | 행동 전 아군이 있고 깨어 있는 적이 있다 | 아군이 적을 공격함 | |
| 6 | `target` | 보름달 표적이 찍혀 있고 살아 있다 | 아군 공격을 했거나 아군 턴이 끝남 | 표적 |
| 7 | `wake` | 뱀파이어가 깨어 있고 찍힌 표적이 없다 | 아군 턴이 끝남 | 뱀파이어 |
| 8 | `corpse` | 판에 시신이 있다 | 그 시신이 일어나거나 수습됨 | 그 시신 |
| 9 | `spawn` | 판에 스폰이 있다 | 그 스폰이 쓰러짐 | 그 스폰 |
| 10 | `moon` | 뱀파이어가 있는 장이고 달이 1 이상 | 아군 턴이 끝남 | |
| 11 | `end` | 도중: 모든 아군이 행동을 마쳤다(턴 종료의 달이 환하다, battle-hud.md 3-6). 턴 종료를 한 번이라도 했으면 본 것으로 쳐서 뜨지 않는다 | 턴 종료 | |
| 12 | `look` | 2턴 이상이고 깨어 있는 적이 있다 | Alt 를 누름 | |
| 13 | `camera` | 긴 판이다 (세로 12줄 초과, battle-camera.md 1) | 휠·Q·E·휠 클릭 끌기·WASD·방향키·R 중 하나를 씀 | |
| 14 | `brazier` | 행동 전 아군이 지금 불을 붙일 수 있는 화로가 있다 | 화로에 불이 붙음 | 그 화로 |
| 15 | `tower` | 사거리 2 이상인 행동 전 아군의 이동 칸에 망루가 있다 | 원거리 아군이 망루에 섬 | 그 망루 |
| 16 | `rock` | 행동 전 아군이 지금 밀 수 있는 바위가 있다 | 바위를 밈 | 그 바위 |
| 17 | `fence` | 행동 전 아군이 지금 칠 수 있는 방책이 있다 | 방책이 부서짐 | 그 방책 |
| 18 | `barrel` | 행동 전 아군이 지금 칠 수 있는 기름통이 있다 | 기름통이 터짐 | 그 기름통 |
| 19 | `bury` | 수습 칸을 쓸 수 있는 행동 전 아군이 있다 | 수습함 | 그 시신 |
| 20 | `mound` | 흙더미 칸을 쓸 수 있는 행동 전 아군이 있다(흙더미 강화를 산 장의사) | 흙더미를 쌓음 | |
| 21 | `trap` | 함정 칸을 쓸 수 있는 행동 전 아군이 있다 | 함정을 깖 | |
| 22 | `mend` | 치료 칸을 쓸 수 있는 행동 전 아군이 있고 다친 다른 아군이 있다 | 치료함 | |
| 23 | `lamp` | 등불 칸을 쓸 수 있는 행동 전 아군이 있다(등불 강화를 산 등불지기) | 등불을 놓음 | |

- `end` 는 아군 턴 종료 명령이 처음 들어갈 때 `howto:end` 를 `seen` 에 넣는다(안내 설정이 꺼져 있어도, 창을 본 적이 없어도). 스스로 턴을 넘길 줄 아는 플레이어에게는 뜨지 않는다. 안내 다시 보기(8절)는 이 기록도 지운다.
- 뒤 장에서 처음 나오는 행동(14~23)은 장 목록이 아니라 이 조건으로 뜬다. 그 장에서 처음 쓸 수 있게 된 뒤 첫 아군 턴 시작이 그 순간이다(2차 영상을 낼 때 조건을 다시 본다). 다시 하는 장이든 처음 장이든 같다.
- 저절로 듣는 기술(방패벽·도발·관통 등), 은과 은 기술(#202. 안내 창과 영상은 아직 없다), 목표 종류(방어전·호위), 새 적은 규칙 카드가 맡는다(rule-cards.md 2). 문·밟는 칸·거친 땅·벽·틈은 칸 정보 카드가 맡는다(battle-hud.md 3-10).

### 3. 안내 창

#### 3-1. 모양과 자리

화면 px (1920×1080 기준). 다른 창처럼 전투 HUD 크기 설정을 따르지 않고 늘 이 크기다(ui-style.md 5-3 1).

1. **막:** 화면 전체 `bg.night` 92%. 전투 창들의 85% 보다 짙다. 틀 없이 막 위에 바로 글을 놓으므로 보드의 붉은 표시가 글에 비치지 않게 한다. 다른 창처럼 보드와 머리 위 표시, 보름달 게이지만 그 뒤에 흐리게 보인다(ui-style.md 5-3 7). 막 위에 틀 없이 아래 것들을 놓는다.
2. **세로 묶음:** 폭 960, 화면 가운데 한 점 앵커, 높이는 내용대로이고 위아래 가운데. 위에서부터:

| 요소 | 크기·모양 | 다음 요소까지 |
|---|---|---|
| 영상 칸 | 864×486 (16:9), 모서리 둥글기 16, 테두리 3 `ally.dim`, 안 `bg.night`. 영상(5절)이 칸을 채운다 | 28 |
| 제목 | 본명조 900 40px `text.1`, 가운데, 한 줄 | 12 |
| 구분선 | `Component_DarkFantasyMenus_Section_Break` 600×24, 가운데 | 16 |
| 번호 줄 1~3 | 폭 800 묶음, 가운데. 줄마다 왼쪽 번호 배지(`Frame_Ring_01` 지름 36, 숫자 22px Bold `text.1`, ui-style.md 14-3) + 사이 14 + 글. 글은 본명조 700 28px `text.1`, 줄 간격 1.35, 왼쪽 맞춤, 두 줄까지 접는다. 줄 사이 10 | 28 |
| 확인 버튼 | `btn.cell` 300×72, 안쪽 3px `light` 테두리, 글 `howto.ok` 30px Bold `text.1`, 버튼 한가운데. 단축키 칸은 없다(ui-style.md 14-3 3) | |

3. 가장 큰 때(두 줄로 접힌 번호 줄 셋) 높이 968 이라 1080 의 안전 여백 24 안에 든다. 6개 화면비 모두 캔버스 높이가 1080 이상(ui-style.md 15-1 3)이라 화면 밖으로 나가지 않는다.
4. **영상이 없는 순간은 창이 뜨지 않는다.** 영상 칸 없이 글만 있는 꼴은 없다. 순간을 고르는 코드(`Guide`)가 영상이 없는 순간을 후보에서 뺀다. 그 순간은 본 기록도 남지 않으므로, 영상이 들어온 뒤 처음 그 순간이 오면 그때 뜬다. 영상은 두 차례로 낸다.
   - 1차 13개: 서장과 1장에서 오는 순간, 2절 표 1~13 (`place` ~ `camera`).
   - 2차 10개: 뒤 장의 타일 요소·기술, 2절 표 14~23 (`brazier` `tower` `rock` `fence` `barrel` `bury` `mound` `trap` `mend` `lamp`). 영상과 함께 켜진다.
5. 글 속의 강조와 키·마우스 그림은 6-1 의 표기대로 그린다.
6. 이 창은 ui-style.md 16-2 의 원칙 "가운데 UI 는 특정한 순간만" 에 드는 순간 창이라 16-1 2 의 30% 셈에서 빠진다. 영상이 주인공이라 종이에 올리지 않고 어두운 막 위에 그대로 둔다.

#### 3-2. 떠 있는 동안

1. 게임 입력을 모두 받지 않는다: 보드 클릭·호버, 숫자 키, Space(턴 종료·전투 개시), I, T, Alt, F, F5, F8, 카메라(휠·Q·E·휠 클릭·WASD·방향키·R), 메뉴 버튼. 규칙 카드 창과 같은 방식이다.
2. 저절로 뜬 창은 쪽마다 처음 **1.0초** 동안 넘어가지도 닫히지도 않는다. 확인 버튼은 비활성 모양(ui-style.md 6 상태)이고 넘기는 키·닫는 키도 듣지 않는다. 1.0초가 지나면 버튼이 기본 상태가 된다. 4절의 글을 눌러 다시 연 창에는 이 기다림이 없다.
3. 창이 뜰 때 이미 눌려 있던 키는 누름이 아니다(`KeyEdges`, rule-cards.md 4).

#### 3-3. 닫기

| 입력 | 동작 |
|---|---|
| 확인 버튼 클릭, Space, Enter | 그 쪽을 본 것으로 친다(1-7). 다음 쪽이 있으면 넘기고, 마지막 쪽이면 창을 닫는다. 닫으면 4절의 글이 남는다 |
| Esc | 그 쪽을 본 것으로 치고 남은 쪽을 건너뛰어 창을 닫는다. 4절의 글은 본 쪽의 것만 남는다 |
| 막 클릭 | 아무 일도 없다 |

- 창을 닫은 그 키 누름은 게임에 넘기지 않는다. 창을 닫은 Space 가 턴 종료나 전투 개시가 되지 않는다.

#### 3-4. 묶음 넘기기

1. 묶음이 2쪽 이상이면 쪽마다 영상·제목·번호 줄이 그 순간의 것으로 바뀐다. 새 글은 오른쪽에서 들어온다 (ui-style.md 12-4).
2. 확인 버튼 글은 마지막 쪽 전까지 `card.next` "다음"(규칙 카드의 글 그대로) 뒤에 쪽 표시를 붙인 "다음 (n/전체)", 마지막 쪽은 `howto.ok` 다. 한 쪽짜리 창은 `howto.ok` 뿐이다.
3. 쪽 표시를 버튼 밖에 따로 두지 않는다. 창 아래쪽은 막 너머로 HUD 명령 막대가 비쳐 작은 글이 묻힌다(192-9 스윕 그림). 창 높이는 3-1 그대로다.
4. 앞 쪽으로 돌아가는 버튼은 없다. 다시 보려면 닫은 뒤 4절의 글을 누른다.

### 4. 늘 보이는 안내 글

px 은 HUD 크기 "작게" 에서 1920×1080 화면에 보이는 값이다 (battle-hud.md 1절 1).

1. 안내 창을 닫으면 본 쪽들의 `howto.<id>.now` 를 표 순서로 줄 세우고 **첫 줄 하나만** HUD 에 보인다. 보이는 줄이 2절의 "글이 끝나는 때" 를 맞으면 다음 줄로 바뀐다. 아직 안 보인 줄도 끝나는 때를 맞으면 빠진다(이동보다 공격을 먼저 해도 된다). 그 단계가 끝나면 모두 사라진다.
2. 보이는 줄은 한 번에 하나다. 새 안내 창을 닫으면 그 줄들이 앞 줄들을 바꾼다. 앞 줄들은 돌아오지 않는다.
3. **자리:** 왼쪽 위 묶음(장, 목표, 추가 목표, 전황. battle-hud.md 3-9) 아래 20, 왼쪽 끝 40, 폭 352. 배치 단계와 아군 턴이 같다 (#213).
4. **모양:** 바탕 `bg.panelDeep` 85%, 테두리 1 `ally.dim`, 모서리 둥글기 4, 안쪽 여백 8·11. 왼쪽에 다시 보기 그림 24 `ally`(`UI/Guide/replay.svg`: 원 안 오른쪽 세모, 단색), 사이 9, 글 18px 본명조 700 `text.1`, 두 줄까지. 강조·키 그림은 6-1.
5. **가리키는 칸:** 2절 표에 칸이 있으면 글이 떠 있는 동안 그 칸에 맥박 고리를 그린다(지름 150, 테두리 5 `#e3a84b`, 1.2초 주기, 칸을 따라간다. #164 의 고리 그대로). 글자는 없다.
6. **누르면:** 보이는 줄의 순간 하나만 안내 창으로 다시 연다(한 쪽, 3-2 2 의 1.0초 없음). 닫아도 `seen` 은 바뀌지 않고 글은 그대로 남는다. 호버하면 테두리 `ally`, 0.5초 뒤 툴팁 `howto.again`.
7. 적 턴 재생 중, 결과가 난 뒤에는 없다. 설정에서 안내를 끄면 바로 사라진다. 다시 하기·불러오기 뒤에도 없다(창 상태는 저장하지 않는다).

### 5. 예시 영상

#### 5-1. 공통

1. 순간 하나에 영상 하나(23개). id 는 순간 id 와 같다. 1차·2차로 나눠 낸다(3-1 4). 소리 없음, 4~8.5초, 끝없이 되풀이. 마지막 장면을 0.6초 멈춘 뒤 0.2초에 첫 장면으로 넘어간다.
2. 실제 게임 화면을 도구가 아래 콘티(5-2)의 대본대로 돌려 녹화한다. 1920×1080 화면을 HUD 째 찍고 16:9 로 줄인다. 카메라는 콘티의 칸들이 화면 가운데 절반에 들게 당긴다. 적 턴이 들어가는 영상은 배속 ×2 로 찍는다.
3. 아트·규칙·조작이 바뀌면 다시 찍는다. 재생 방식(파일 영상인지 등)은 구현이 정한다. 이 절은 무엇이 보이는지만 정한다.
4. **커서:** 게임 커서(ui-style.md 17)와 같은 그림을 화면 높이의 5% 크기로 그린다. 줄여 넣는 영상에서도 보이게 게임 안(높이의 3.7%)보다 조금 크다.
5. **클릭 표시:** 누른 자리에 `text.1` 고리가 0.3초 동안 지름 0 → 64 로 퍼진다. 왼쪽·오른쪽은 고리로 가르지 않고 마우스 그림으로 가른다.
6. **마우스 그림:** 영상 왼쪽 끝(가장자리에서 4%), 높이의 47% 자리에 지름 = 영상 높이의 22% 인 원(`bg.night` 70%) 안에 마우스 그림. 누르는 동안(최소 0.4초) 그 버튼을 `moon` 으로 채운다. 휠은 휠 칸에 위아래 화살표, 휠 클릭 끌기는 휠 칸을 채우고 좌우 화살표. 마우스를 쓰지 않는 영상에는 없다. 네 구석은 게임이 쓴다: 아래는 편성의 카드 줄과 턴 종료의 달, 위는 목표와 전투 기록이다(192-5 의 `look` 영상에서 구석에 둔 그림이 게임 글을 가렸다).
7. **키 표시:** 키를 누르는 동안(최소 0.5초) 마우스 그림 오른쪽에 키 그림(6-1 의 키 칸 모양, 높이 = 영상 높이의 11%). 마우스 그림이 없으면 그 자리에.

#### 5-2. 콘티

서장 지도(GameData `intro`, 7×7)의 칸은 (열, 행)이다: 배치 구역 행 5 의 열 1~5·행 6 의 열 2~4, 화톳불 (3,4), 관 속 뱀파이어 (3,0), 시신 (3,1), 스켈레톤 (3,2). 예시 편성은 창병 (2,5)·(4,5)·(3,6), 궁수 (1,5)·(5,5) 이고 인구가 가득 차 있다. 다른 장은 그 장의 지도에서 콘티에 맞는 자리를 도구가 고른다.

| id | 판 | 일어나는 일 (초) | 입력 표시 |
|---|---|---|---|
| `place` | 서장 배치, 예시 편성 | 0~1.5 창병 (3,6)을 [RMB], 사라짐(회수). 1.5~3 편성의 궁수 줄 [LMB], (3,6) [LMB], 궁수가 섬. 3~5 창병 (2,5)를 (2,6)으로 끌어 옮김. 5~6.5 Space, 전투 개시 봉인이 눌림 | 마우스, 끌기는 왼쪽 버튼을 누른 채, 끝에 키 Space |
| `reinforce` | 1장, 증원 배치 단계(`camp`) | 0~2 편성 줄 [LMB], 파란 증원 칸 [LMB], 아군이 섬. 2~4 한 번 더. 인구 숫자가 오름. 4~6 Space, 배치 완료 봉인이 눌리고 새 아군에 행동 남음 표시 | 마우스, 키 Space |
| `move` | 서장 1턴 | 0~1.5 창병 (2,5) [LMB], 파란 칸이 보임. 1.5~3 (2,3)에 커서, 걸어갈 길 선. 3~4.5 [RMB], 걸어감. 4.5~7 창병 (4,5) [LMB], 곁의 궁수 (5,5) [RMB], 둘이 자리를 바꿈(docs/systems/turn.md 1). 예시 편성에서 (3,6) 곁에는 아군이 없다 | 마우스 |
| `shoot` | 서장 2턴, 궁수 (1,5), 스켈레톤 (1,3) | 0~1.5 궁수 [LMB], 붉은 점선 사거리. 1.5~3 스켈레톤에 커서, 조준 화살표와 피해 미리 보기. 3~5 [RMB], 화살이 날아가 맞음 | 마우스 |
| `attack` | 서장 1턴, 창병 (3,3)이 다친 스켈레톤 (3,2)(체력 2) 곁 | 0~1.5 창병 [LMB], 스켈레톤이 붉게. 1.5~3 커서를 올려 피해 미리 보기. 3~5 [RMB], 쳐서 쓰러뜨림, 달 게이지 0 → 1 | 마우스 |
| `target` | 서장 6턴, 달 4, 뱀파이어 깨어 있음 (1,2), 창병 (1,3)이 빛 밖이고 다침(체력 2)이며 표적으로 찍혀 있음, 궁수 (2,5), 나머지는 화톳불 둘레 | 0~1.5 궁수 [LMB]. 1.5~2.2 키 3, 3 칸이 켜지고 표적 칸이 `enemy` 점선. 2.2~4.9 표적 [LMB], 쓰러지고 시신 없음, 발밑 낙인 문양이 사라짐. 4.9~8 턴 종료, 적 차례: 흡혈 실패, 뱀파이어가 쉬지 않고 다가와 침(헛물기). 표적이 찍히는 장면은 `wake` 끝에 나온다 | 마우스, 키 3·Space |
| `wake` | 서장 4턴 끝, 달 4, 뱀파이어 잠듦, 창병 (5,3)·(1,3)(체력 2)이 빛 밖, 나머지는 화톳불 둘레 | 0~4.5 턴 종료, 관이 열리고 뱀파이어가 일어남, 아군 턴 띠, 빛 밖 아군 하나의 머리 위에 주시 눈. 4.4~5.5 턴 종료, 이동이 남았다는 물음(battle-hud.md 3-6)에 Space 한 번 더. 5.5~8.5 적 차례: 뱀파이어가 그 아군 쪽으로 움직여 찍고 발밑에 낙인 문양이 새겨짐 (깨어남 4.4초 + 찍는 차례 2.6초 넘게라 그 사이에 아군을 옮기면 8.5초를 넘는다, #200) | 키 Space |
| `corpse` | 서장 1턴(스켈레톤은 쓰러짐), 시신 (3,1) | 0~2 시신에 커서, 시신 패널(일어날 스폰의 수치). 2~3 턴 종료. 3~6 적 차례 시작: 시신이 스폰으로 일어나 곧바로 걸어 나옴 | 마우스, 키 Space |
| `spawn` | 서장 1턴 끝(스켈레톤은 쓰러짐), 시신 (3,1), 창병 (2,3)·(3,3) | 0~2.5 턴 종료, 적 차례: 시신이 스폰으로 일어나 (2,2)로 걸어와 창병 (2,3)을 침. 2.5~3 아군 턴 배너. 3~4.6 스폰에 커서, 패널의 방어 0. 4.6~5.6 창병 (2,3) [LMB]. 5.6~7.5 스폰 [RMB], 침 | 마우스, 키 Space |
| `moon` | 서장 2턴, 달 0, 다친 스켈레톤 (1,3)(체력 2) 곁에 창병 (2,4), 다친 궁수 (3,3)(체력 2) 곁에 스폰 (4,3) | 0~3 창병 [LMB], 스켈레톤 [RMB], 쓰러뜨림, 게이지 0 → 1. 3.4~6.5 턴 종료, 적 차례: 스폰이 궁수를 쓰러뜨림, 게이지 1 → 2 | 마우스, 키 Space |
| `end` | 서장 1턴, 모든 아군이 움직이고 대기함(고리가 모두 꺼지고 달이 환하다) | 0~2 커서가 턴 종료의 달로. 2~3 [LMB]. 3~4.5 적 차례 배너, 커서는 달 위로 비켜 선다(달의 글자를 가리지 않게). 4.5~6.5 키 F, 달의 글자 "×2" | 마우스, 키 F |
| `look` | 서장 3턴, 스켈레톤 둘과 스폰 | 0~2 스켈레톤 (1,2)에 커서, 그 적 옆에 검은 카드. 2~4.3 Alt를 누르는 동안 모든 적 머리 위에 이동력과 호버한 적의 행동 범위 표시. 4.6~6.5 키 T 두 번, 유닛 상세 창이 열렸다 닫힘 | 마우스, 키 Alt·T |
| `camera` | 1장 1턴 | 0~2 휠을 굴려 아군 쪽으로 당김. 2~3.5 Q 를 누른 채 돎. 3.5~5 휠 클릭 끌기로 돎. 5~6.5 W 를 누른 채 앞으로. 6.5~8 R, 아군 쪽 맞춤 시점 | 마우스, 키 Q·W·R |
| `brazier` | 3장, 아군이 꺼진 화로 곁 | 0~1.5 아군 [LMB], 화로에 점선 테. 1.5~3.5 화로 [RMB], 불이 붙고 둘레에 빛 테두리 | 마우스 |
| `tower` | 4장, 궁수, 이동 칸 안에 망루 | 0~1.5 궁수 [LMB], 붉은 점선 사거리. 1.5~3.5 망루 [RMB], 올라섬. 3.5~5.5 사거리 윤곽이 한 칸 넓어짐 | 마우스 |
| `rock` | 5장, 아군이 바위 곁, 바위 앞 줄에 적 둘 | 0~1.5 아군 [LMB]. 1.5~5 바위 [RMB], 반대쪽으로 굴러 적 둘에 피해 4, 바위 칸이 길이 됨 | 마우스 |
| `fence` | 6장, 아군이 방책에 닿는 자리 | 0~1.5 아군 [LMB]. 1.5~3.5 방책 [RMB], 휘둘러 치고 남은 체력이 뜸 | 마우스 |
| `barrel` | 7장, 기름통 둘레에 적 셋, 궁수 | 0~1.5 궁수 [LMB]. 1.5~4.5 기름통 [RMB], 터져 둘레 적에게 피해 3 | 마우스 |
| `bury` | 6장, 장의사에서 2칸 떨어진 시신 | 0~1.5 장의사 [LMB], 5 칸이 밝음. 1.5~4 시신 [RMB], 시신이 묻혀 사라짐 | 마우스 |
| `mound` | 흙더미 강화를 산 6장 다시 하기, 장의사 곁에 빈 칸, 그 너머 적 | 0~1.5 장의사 [LMB]. 1.5~2.5 키 6. 2.5~4.5 빈 칸 [LMB], 흙더미가 섬, 딱지 2/2 → 1/2 | 마우스, 키 6 |
| `trap` | 8장, 정찰병, 적이 오는 길 | 0~1.5 정찰병 [LMB]. 1.5~2.5 키 5. 2.5~4 곁의 빈 칸 [LMB], 함정. 4~7.5 적 차례: 적이 밟고 멈춰 피해 | 마우스, 키 5 |
| `mend` | 10장, 성녀, 다친 아군 | 0~1.5 성녀 [LMB]. 1.5~2.5 키 5, 다친 아군에 `ally` 점선. 2.5~4 그 아군에 커서, 체력 줄에 "+{회복량}". 4~5.5 [LMB], 체력이 오름 | 마우스, 키 5 |
| `lamp` | 등불 강화를 산 11장 다시 하기, 등불지기, 어두운 길목 | 0~1.5 등불지기 [LMB]. 1.5~2.5 키 5. 2.5~5 곁의 칸 [LMB], 등불이 서고 둘레에 빛 테두리 | 마우스, 키 5 |

### 6. 글

**이 절의 글(6-2 표)은 사용자가 직접 쓴다.** 에이전트는 글을 짓거나 고치지 않고, 표에 적힌 글을 그대로 게임에 넣기만 한다(`tools/guide/strings.py`, 사용자 결정 2026-12-15). 지금 표의 글은 사용자가 고쳐 쓰기 전의 초안이다.

#### 6-1. 표기

1. **강조:** `<b>낱말</b>`. 지금 기술 설명 글(`skill.*.desc`)과 같은 표기다. 안내 창과 안내 글은 그 사이를 Bold + `ally` 로 그린다.
2. **키·마우스 그림:** `[이름]`. 대괄호 안이 아래 넷이면 마우스 그림, 그 밖은 그 글자를 쓴 키 칸이다. 글 줄 안에 글자 높이에 맞춰 넣는다.

| 표기 | 그림 |
|---|---|
| `[LMB]` | 마우스, 왼쪽 버튼 채움 (`UI/Guide/lmb.svg`) |
| `[RMB]` | 마우스, 오른쪽 버튼 채움 (`UI/Guide/rmb.svg`) |
| `[MMB]` | 마우스, 휠 채움 + 좌우 화살표 (`UI/Guide/mmb.svg`) |
| `[WHEEL]` | 마우스, 휠 + 위아래 화살표 (`UI/Guide/wheel.svg`) |
| 그 밖 (`[Space]`, `[2]`, `[Alt]`, `[WASD]` …) | 키 칸: 높이 = 글자 크기 × 1.2, 좌우 여백 8, 바탕 `bg.panelDeep`, 테두리 2 `line`, 둥글기 6, 글자 Bold `text.1` (글자 크기 × 0.72) |

   - 마우스 그림은 흰 단색 SVG 에 채운 칸만 `ally` 로 물들인다(그러데이션 금지, docs/areas/ui.md SVG). 크기는 글자 높이 × 1.2.
3. 숫자 자리 `{0}` 은 지금처럼 `string.Format` 이다. 대괄호와 겹치지 않는다.
4. 한 줄(번호 줄 하나)은 창의 글 폭(750)에서 두 줄 안, 안내 글은 글 폭(540)에서 두 줄 안이어야 한다(9 검사).

#### 6-2. 키

- 순간마다 `howto.<id>.title`, `howto.<id>.1`, `.2`, `.3`, `.now`. 그 밖에 `howto.ok` (확인 버튼), `howto.again` (안내 글 툴팁).
- 값은 `Assets/_Project/Localization/Tables/Text_*.asset`. 옛 키 `guide.<id>`·`guide.<id>.desc` (`place`·`select`·`move`·`attack`·`end`) 는 지운다.
- `moon` 의 `{0}` = `Rules.MoonWake`.

| 키 | 한국어 | English |
|---|---|---|
| `howto.ok` | 알겠다 | Got it |
| `howto.again` | 누르면 다시 본다 | Click to watch again |
| `howto.place.title` | 배치 | Deployment |
| `howto.place.1` | 편성에서 <b>병종</b>을 고르고 빈 <b>배치 칸</b>을 [LMB] | Pick a <b>unit type</b> in the roster, then [LMB] an empty <b>deployment hex</b>. |
| `howto.place.2` | 놓인 아군은 <b>끌어</b> 옮기고, [RMB]하면 <b>회수</b>한다 | <b>Drag</b> a placed ally to move it. [RMB] it to <b>recall</b> it. |
| `howto.place.3` | 준비가 끝나면 <b>전투 개시</b> [Space] | When ready, <b>Begin Battle</b> [Space]. |
| `howto.place.now` | 아군을 놓고 <b>전투 개시</b> [Space] | Deploy, then <b>Begin Battle</b> [Space] |
| `howto.reinforce.title` | 증원 | Reinforcements |
| `howto.reinforce.1` | <b>증원</b>이 왔다. 파란 칸에 새 아군을 놓는다 | <b>Reinforcements</b> have come. Place new allies on the blue hexes. |
| `howto.reinforce.2` | 쓸 수 있는 <b>인구</b>는 이번 증원 몫뿐이다. 남기면 사라진다 | Only this wave's <b>population</b> can be spent. Whatever is left is lost. |
| `howto.reinforce.3` | <b>배치 완료</b> [Space]. 새 아군도 이 턴에 바로 움직인다 | <b>Done deploying</b> [Space]. New allies act this very turn. |
| `howto.reinforce.now` | 증원을 놓고 <b>배치 완료</b> [Space] | Place them, then <b>Done deploying</b> [Space] |
| `howto.move.title` | 이동 | Moving |
| `howto.move.1` | 아군을 [LMB]하면 갈 수 있는 <b>파란 칸</b>이 보인다 | [LMB] an ally to see the <b>blue hexes</b> it can reach. |
| `howto.move.2` | 파란 칸을 [RMB]하면 간다. 곁의 아군을 [RMB]하면 <b>자리를 바꾼다</b> | [RMB] a blue hex to move there. [RMB] an adjacent ally to <b>swap places</b>. |
| `howto.move.3` | 나눠 걸을 수 있지만 <b>무를 수 없다</b> | You may split a move, but it <b>cannot be undone</b>. |
| `howto.move.now` | 아군 [LMB] 하고 파란 칸 [RMB] | [LMB] an ally, then [RMB] a blue hex |
| `howto.shoot.title` | 원거리 공격 | Shooting |
| `howto.shoot.1` | 붉은 <b>점선</b> 안이 사거리다. 그 안의 적을 [RMB]하면 쏜다 | The red <b>dotted line</b> marks the range. [RMB] an enemy inside to shoot. |
| `howto.shoot.2` | <b>벽</b>은 화살을 막고, 낮은 <b>틈</b>은 넘겨 쏜다 | <b>Walls</b> block shots. Low <b>gaps</b> can be shot over. |
| `howto.shoot.3` | <b>바로 옆</b> 적을 쏘면 피해가 절반이다 | Shooting an <b>adjacent</b> enemy deals half damage. |
| `howto.shoot.now` | 사거리 안의 적을 [RMB] | [RMB] an enemy in range |
| `howto.attack.title` | 공격 | Attacking |
| `howto.attack.1` | 칠 수 있는 적은 <b>붉게</b> 보인다. [RMB]하면 친다 | Enemies you can hit show <b>red</b>. [RMB] one to attack. |
| `howto.attack.2` | 적에 커서를 올리면 <b>피해</b>를 미리 본다. 무작위는 없다 | Hover an enemy to preview the <b>damage</b>. Nothing is random. |
| `howto.attack.3` | 치고 나면 더 걷지 못한다. 걸을 것은 <b>먼저</b> 걷는다 | After attacking, an ally cannot move. Do any walking <b>first</b>. |
| `howto.attack.now` | 붉은 적을 [RMB] | [RMB] a red enemy |
| `howto.target.title` | 보름달 표적 | Moon's Prey |
| `howto.target.1` | 붉은 선이 이어진 아군이 <b>표적</b>이다. 다음 적 차례에 <b>어디에 서도</b> 물린다 | The ally at the end of the red line is the <b>prey</b>. Next enemy turn it is bitten <b>wherever it stands</b>. |
| `howto.target.2` | [3]을 누르고 표적을 [LMB]해 <b>제 손으로</b> 쓰러뜨리면 흡혈은 실패한다. 뱀파이어는 쉬지 않고 <b>덤벼든다</b> | Press [3] and [LMB] the prey to fell it <b>yourself</b>: the drain fails, but the vampire still <b>attacks</b>. |
| `howto.target.3` | 그렇게 쓰러진 아군은 <b>시신을 남기지 않는다</b> | An ally felled this way <b>leaves no body</b>. |
| `howto.target.now` | <b>표적</b>을 물리게 둘지, [3]으로 칠지 정한다 | Let the <b>prey</b> be bitten, or strike it with [3]? |
| `howto.wake.title` | 뱀파이어가 깨어났다 | The Vampire Wakes |
| `howto.wake.1` | <b>뱀파이어</b>가 관에서 나왔다. 이제 칠 수 있다 | The <b>vampire</b> has left its coffin. It can be struck now. |
| `howto.wake.2` | 달이 가득 차 있으면 다음 적 차례에 가장 가까운 아군을 <b>표적</b>으로 찍는다 | While the Moon is full, next enemy turn it marks the nearest ally as <b>prey</b>. |
| `howto.wake.3` | <b>빛</b> 속에서 물린 아군은 스폰이 되지 않는다. 누가 어디서 물릴지 자리로 정한다 | An ally bitten in the <b>light</b> does not rise. Position decides who is bitten, and where. |
| `howto.wake.now` | <b>뱀파이어</b>를 칠 수 있다. 찍힐 아군은 <b>자리</b>로 정한다 | Strike the <b>vampire</b>. Choose the prey by <b>position</b> |
| `howto.corpse.title` | 시신 | Body |
| `howto.corpse.1` | 뱀파이어·스폰에게 쓰러진 아군은 <b>스폰</b>이 된다. 누워 있는 <b>시신</b>도 그렇다 | Allies felled by the vampire or spawn become <b>spawn</b>. So does a <b>body</b> lying on the field. |
| `howto.corpse.2` | 시신은 다음 적 차례가 시작될 때 <b>스폰</b>으로 일어나 바로 움직인다 | The body rises as <b>spawn</b> when the next enemy turn begins, and acts at once. |
| `howto.corpse.3` | <b>빛</b> 속에서, 또는 하수인에게 쓰러진 아군은 일어나지 않는다 | Allies who fall in the <b>light</b>, or to minions, never rise. |
| `howto.corpse.now` | 시신이 다음 적 차례에 <b>스폰</b>으로 일어난다 | The body rises as <b>spawn</b> next enemy turn |
| `howto.spawn.title` | 스폰 | Spawn |
| `howto.spawn.1` | 스폰은 원본의 <b>체력·공격·이동</b>을 물려받는다 | Spawn keep the original's <b>HP, ATK and MOV</b>. |
| `howto.spawn.2` | 방어는 <b>0</b>이고 근접 공격만 한다 | Their DEF is <b>0</b> and they fight only in melee. |
| `howto.spawn.3` | 일어난 적 차례에 <b>바로</b> 움직이고 친다 | They move and strike <b>the very turn</b> they rise. |
| `howto.spawn.now` | 스폰은 방어 <b>0</b> | Spawn have DEF <b>0</b> |
| `howto.moon.title` | 달 | Moon |
| `howto.moon.1` | 아군이든 적이든 쓰러질 때마다 <b>달</b>이 1 찬다 | Each time anyone falls, ally or enemy, the <b>Moon</b> fills by 1. |
| `howto.moon.2` | 달이 {0}이 되면 다음 적 차례에 <b>뱀파이어</b>가 깨어난다 | At {0}, the <b>vampire</b> wakes on the next enemy turn. |
| `howto.moon.3` | 달이 가득 차면 뱀파이어가 <b>표적</b>을 찍는다. 누구를 언제 쓰러뜨릴지 정한다 | At full Moon it marks its <b>prey</b>. Choose who falls, and when. |
| `howto.moon.now` | 쓰러질 때마다 <b>달</b>이 찬다 | Every death fills the <b>Moon</b> |
| `howto.end.title` | 턴 종료 | Ending the Turn |
| `howto.end.1` | 할 일을 마쳤으면 <b>턴 종료</b> [Space] | When you are done, <b>End Turn</b> [Space]. |
| `howto.end.2` | 아직 행동할 아군 수가 달 둘레의 <b>고리</b>로 보인다. [4]는 한 아군을 쉬게 한다 | The <b>ring</b> counts allies yet to act. [4] makes one ally wait. |
| `howto.end.3` | 적 차례는 [F]로 빠르게 본다 | Press [F] to speed up the enemy turn. |
| `howto.end.now` | 할 일을 마쳤으면 <b>턴 종료</b> [Space] | Done? <b>End Turn</b> [Space] |
| `howto.look.title` | 적 살피기 | Reading the Enemy |
| `howto.look.1` | 적에 커서를 올리면 <b>체력·공격·이동</b>이 보인다 | Hover an enemy to see its <b>HP, ATK and MOV</b>. |
| `howto.look.2` | [Alt]를 누르면 적의 <b>이동력</b>이 보인다. 적에 커서를 올려 범위를 확인한다 | Hold [Alt] to see enemy <b>movement</b>. Hover over an enemy to see its range. |
| `howto.look.3` | [T]로 유닛 정보를 <b>자세히</b> 본다 | Press [T] for <b>unit details</b>. |
| `howto.look.now` | [Alt]를 누른 채 적에 커서를 올려 범위 확인 | Hold [Alt] and hover over an enemy to see its range |
| `howto.camera.title` | 시점 | Camera |
| `howto.camera.1` | [WHEEL]로 당기고 밀고, [Q] [E]나 [MMB] 끌기로 돈다 | [WHEEL] to zoom. [Q] [E] or drag [MMB] to rotate. |
| `howto.camera.2` | [WASD]나 방향키로 판을 따라 옮긴다 | [WASD] or the arrow keys to pan. |
| `howto.camera.3` | [R]이면 아군이 모인 자리로 돌아온다 | [R] returns to your allies. |
| `howto.camera.now` | [WHEEL] [Q] [E] [WASD]: 시점 | [WHEEL] [Q] [E] [WASD]: camera |
| `howto.brazier.title` | 화로 | Brazier |
| `howto.brazier.1` | 화로 곁에서 화로를 [RMB]하면 <b>불</b>을 붙인다. 행동을 쓴다 | [RMB] a brazier from beside it to <b>light</b> it. Uses the action. |
| `howto.brazier.2` | 화로와 둘레 여섯 칸이 <b>빛</b>이 된다. 꺼지지 않는다 | It and its six neighbours become <b>light</b> for good. |
| `howto.brazier.3` | <b>빛</b> 속에서 죽은 아군은 스폰으로 일어나지 않는다. 물려 죽어도 같다 | Allies who die in the <b>light</b> do not rise as spawn, even when bitten. |
| `howto.brazier.now` | 화로를 [RMB]: 불 붙이기 | [RMB] the brazier to light it |
| `howto.tower.title` | 망루 | Watchtower |
| `howto.tower.1` | 사거리 2 이상인 아군이 <b>망루</b>에 서면 사거리가 1 는다 | A ranged ally on a <b>watchtower</b> gains 1 range. |
| `howto.tower.2` | 망루에 오르는 것은 보통 이동이다. 망루 칸을 [RMB] | Climbing is a normal move. [RMB] the tower hex. |
| `howto.tower.3` | <b>적 궁수</b>도 망루에서 같은 덕을 본다 | <b>Enemy archers</b> gain the same. |
| `howto.tower.now` | 원거리 아군을 <b>망루</b>에 세운다 | Put a ranged ally on the <b>watchtower</b> |
| `howto.rock.title` | 바위 | Boulder |
| `howto.rock.1` | 바위 곁에서 바위를 [RMB]하면 <b>민다</b>. 행동을 쓴다 | [RMB] a boulder from beside it to <b>push</b> it. Uses the action. |
| `howto.rock.2` | 바위는 반대쪽으로 <b>3칸</b>까지 구르며 길 위의 모두에게 피해 4 | It rolls up to <b>3 hexes</b> away, dealing 4 damage to everyone in its path. |
| `howto.rock.3` | <b>아군</b>도 맞는다. 바위가 있던 칸은 길이 된다 | <b>Allies</b> are hit too. Its hex becomes open ground. |
| `howto.rock.now` | 바위를 [RMB]: 밀기 | [RMB] the boulder to push it |
| `howto.fence.title` | 방책 | Barricade |
| `howto.fence.1` | 방책은 길을 막고 원거리 공격만 넘어간다. 길이 다 막히면 <b>적</b>도 부순다 | A barricade blocks the way; only shots pass over. <b>Enemies</b> break it when every way is blocked. |
| `howto.fence.2` | 공격이 닿는 곳에서 방책을 [RMB]하면 <b>친다</b>. 체력이 다하면 부서진다. 행동을 쓴다 | [RMB] it from within reach to <b>hit</b> it. It breaks when its HP runs out. Uses the action. |
| `howto.fence.3` | 부수면 지름길이 열리지만 <b>적</b>도 그 길로 온다 | Breaking it opens a shortcut, for the <b>enemy</b> too. |
| `howto.fence.now` | 방책을 [RMB]: 치기 | [RMB] the barricade to hit it |
| `howto.barrel.title` | 기름통 | Oil Barrel |
| `howto.barrel.1` | 공격이 닿는 곳에서 기름통을 [RMB]하면 <b>터뜨린다</b>. 행동을 쓴다 | [RMB] an oil barrel from within reach to <b>blow it up</b>. Uses the action. |
| `howto.barrel.2` | 둘레 여섯 칸의 모두에게 피해 3. <b>아군</b>도 맞는다 | Everyone on the six hexes around takes 3 damage, <b>allies</b> too. |
| `howto.barrel.3` | 곁의 기름통도 함께 터진다. 막혀 있던 길이 열린다 | Nearby barrels go off with it, and the way it blocked opens. |
| `howto.barrel.now` | 적이 모이면 기름통을 [RMB] | [RMB] the barrel when enemies gather |
| `howto.bury.title` | 수습 | Bury |
| `howto.bury.1` | <b>2칸</b> 안의 <b>시신</b>을 [RMB]하면 묻는다. 행동을 쓴다 | [RMB] a <b>body</b> within <b>2 hexes</b> to bury it. Uses the action. |
| `howto.bury.2` | 묻은 시신은 <b>스폰</b>으로 일어나지 않는다 | A buried body never rises as <b>spawn</b>. |
| `howto.bury.3` | [5] 칸이 밝으면 묻을 수 있는 시신이 2칸 안에 있다 | When slot [5] is lit, a body is within 2 hexes. |
| `howto.bury.now` | 시신을 [RMB]: 수습 | [RMB] the body to bury it |
| `howto.mound.title` | 흙더미 | Earth Mound |
| `howto.mound.1` | [6]을 누르고 곁의 빈 칸을 [LMB]하면 <b>흙더미</b>를 쌓는다 | Press [6], then [LMB] an adjacent empty hex to heap an <b>earth mound</b>. |
| `howto.mound.2` | 아무도 지나가지 못하고 원거리 공격은 <b>넘어간다</b> | No one can pass, but shots <b>fly over</b>. |
| `howto.mound.3` | 한 판에 쓸 수 있는 수는 칸 아래 <b>숫자</b>다. 행동을 쓴다 | The <b>count</b> under the slot is all you get per battle. Uses the action. |
| `howto.mound.now` | [6] 하고 빈 칸 [LMB]: 흙더미 | [6], then [LMB] a hex: mound |
| `howto.trap.title` | 함정 | Trap |
| `howto.trap.1` | [5]를 누르고 곁의 빈 칸을 [LMB]하면 <b>함정</b>을 깐다 | Press [5], then [LMB] an adjacent empty hex to lay a <b>trap</b>. |
| `howto.trap.2` | 밟은 적은 멈춰 피해를 입고 그 차례에 <b>더 아무것도 못 한다</b> | An enemy that steps on it stops, takes damage and <b>can do nothing more</b> that turn. |
| `howto.trap.3` | 적은 함정을 보지 못한다. 수는 칸 아래 <b>숫자</b>만큼이다 | Enemies cannot see traps. You have only the <b>count</b> under the slot. |
| `howto.trap.now` | [5] 하고 빈 칸 [LMB]: 함정 | [5], then [LMB] a hex: trap |
| `howto.mend.title` | 치료 | Treat |
| `howto.mend.1` | [5]를 누르고 다친 아군을 [LMB]하면 <b>치료</b>한다 | Press [5], then [LMB] a wounded ally to <b>treat</b> it. |
| `howto.mend.2` | 고칠 수 있는 아군은 <b>푸른 점선</b>으로 보인다. 자기 자신은 못 고친다 | Allies you can treat show a <b>blue dotted</b> outline. Never yourself. |
| `howto.mend.3` | 커서를 올리면 되찾을 <b>체력</b>을 미리 본다. 행동을 쓴다 | Hover to preview the <b>HP</b> restored. Uses the action. |
| `howto.mend.now` | [5] 하고 다친 아군 [LMB] | [5], then [LMB] a wounded ally |
| `howto.lamp.title` | 등불 | Lamp |
| `howto.lamp.1` | [5]를 누르고 곁의 칸을 [LMB]하면 <b>등불</b>을 놓는다 | Press [5], then [LMB] an adjacent hex to set a <b>lamp</b>. |
| `howto.lamp.2` | 등불 둘레가 <b>빛</b>이 된다. 판이 끝날 때까지 남는다 | The hexes around it become <b>light</b> for the rest of the battle. |
| `howto.lamp.3` | <b>빛</b> 속에서 죽은 아군은 스폰으로 일어나지 않는다. 물려 죽어도 같다 | Allies who die in the <b>light</b> do not rise as spawn, even when bitten. |
| `howto.lamp.now` | [5] 하고 칸 [LMB]: 등불 | [5], then [LMB] a hex: lamp |

- 바위 3칸·피해 4, 기름통 피해 3 은 props.md 의 값이다. 데이터로 옮겨지면 `{0}` 자리로 바꾼다.

### 7. 서장

1. 캠페인 장 목록 밖의 전투 하나 (id `intro`, 제목 "서장", 번호 없음). 원정 지도에 표식이 없고 클리어·금화·해금에 들어가지 않는다.
2. 뜨는 때: 메인 메뉴의 토벌 원정 줄로 들어갈 때, 안내가 켜져 있고 서장을 본 기록(`seen` 의 `intro`)이 없으면 원정 지도 대신 서장 전투로 간다.
3. 본 것으로 치는 때: 서장에서 이겼을 때, 서장을 건너뛰었을 때. 그 뒤로는 원정 지도로 간다.
4. 서장은 대본이 없는 보통 전투다. 배치부터 직접 하고, 안내 창이 여기서 처음 뜬다. 규칙 카드는 뜨지 않는다(1장에서 뜨되, 1-8 로 서장에서 배운 것은 빠진다).
5. 지도·적·수치는 docs/content/stages.md 3절 intro. 뜻: 스켈레톤 하나를 먼저 잡고(배치·이동·공격·턴 종료) → 쓰러져 있던 마을 사람이 첫 적 차례에 스폰으로 일어나고(시신·스폰) → 증원 둘을 잡아 달이 차면 뱀파이어가 깨고, 찍기 전 차례에 자리로 누가 찍힐지 정한다(달, 깨어남·빛) → 찍히면 그때 표적을 물리게 둘지 제 손으로 쓰러뜨릴지 배운다(표적). 찍힌 표적은 피할 수 없다(full-moon.md 5).
   - 1턴 묶음은 이동·원거리·공격 셋이라(1-2 의 3쪽) 시신 안내는 그 턴에 들지 못한다. 쓰러져 있던 마을 사람은 안내 없이 일어나고, 2턴 묶음이 스폰을 알린다. 시신 안내는 그 뒤 시신이 생긴 다음 아군 턴에 온다.
   - 표적은 서장에서 못 겪을 수도 있다. 뱀파이어는 체력 6·방어 0 이고 농민 다섯이 2씩 쳐서, 찍기 전에 쓰러뜨리면 서장이 끝난다. 그때 `target` 은 뒤 장에서 처음 표적이 찍힐 때 뜬다.
6. 메뉴의 나가기 줄은 서장에서 "서장 건너뛰기" 다 (아군 턴이면 확인 창, battle-hud.md 6-6). 누르면 원정 지도로 간다.
7. 결과 창: 승리면 "귀환"(봉인)·"편성부터 다시". 패배면 "편성부터 다시"(봉인)·"서장 건너뛰기" (battle-hud.md 5-8). 보상 칸은 없고 추가 목표 줄의 표시만 있다.
8. 서장의 추가 목표는 "흡혈 0회", 금화 0.

### 8. 설정 (docs/ui/settings.md 의 줄 둘)

| 줄 | 값 | 동작 |
|---|---|---|
| 안내 | 켬(기본) / 끔 | 끄면 안내 창·안내 글·서장이 뜨지 않는다. 떠 있던 안내 글도 바로 사라진다. 규칙 카드는 그대로 뜬다 |
| 안내 다시 보기 | 다시 보기 | 본 기록(`seen`)을 모두 지운다: 안내 창·규칙 카드가 다시 뜨고, 다음에 캠페인으로 들어갈 때 서장이 다시 뜬다. 전투 중에 누르면 지금 전투에서는 다음 단계가 시작될 때(다음 아군 턴)부터 다시 뜬다(1-4). 진행·금화·강화는 그대로 |

- 툴팁 글 `settings.guideTip` 을 바꾼다: "전투에서 처음 하는 일마다 뜨는 영상 안내와 서장. 끄면 뜨지 않는다" / "Video guides the first time you do something in battle, and the prologue. Off hides both".

### 9. 검사

- EditMode `GuideTests`:
  - 2절의 모든 순간에 조건이 참인 판과 거짓인 판 하나씩(서장·데모 지도로 만든 판).
  - 단계 시작에 맞는 순간이 표 순서로 한 묶음이 됨(1-2). 3쪽을 넘는 순간은 다음 단계 시작에 모임. 묶음을 닫은 뒤 그 단계에는 행동을 해도 다음 묶음이 뜨지 않음(1-4).
  - 쪽을 넘길 때마다 그 쪽만 `seen` 에 들어가고, Esc 로 건너뛴 쪽은 다음 단계 시작에 다시 모임(1-7). 쪽마다 1.0초 잠금.
  - `end` 는 모든 아군이 행동을 마친 때에만, 묶음이 이미 뜬 턴에도 뜸. 턴 종료 명령이 들어가면 `howto:end` 가 `seen` 에 들어가 뜨지 않음(2절).
  - 닫은 뒤 안내 글은 본 쪽들의 줄이 차례로 보이고, 안 보인 줄도 끝나는 때를 맞으면 빠짐(4-1).
  - 영상이 없는 순간은 조건이 참이어도 `Guide` 가 후보에서 빼고 `seen` 이 바뀌지 않음. 영상을 넣으면 그때 뜸(3-1 4).
  - 턴 도중에 조건이 참이 된 순간(`moon`, `corpse` 등)은 그 턴에 뜨지 않고 다음 아군 턴 시작의 묶음에 듦(1-4).
  - `target` 의 글은 아군 공격을 하면 사라짐.
  - 창이 뜨는 것만으로는 `seen` 이 바뀌지 않고, 닫을 때 `howto:<id>` 와 1-8 의 짝 카드 id 가 들어감. 옛 `guide:<id>` 기록이 있어도 창이 뜸.
  - 모든 순간에 한국어·영어 `title`·`1`·`2`·`3`·`now` 가 있음. `<b>` 가 짝이 맞음. `[이름]` 이 6-1 표의 마우스 넷이거나 키 글자임.
  - 행동 칸을 말하는 글의 번호가 행동 판의 그 칸 번호와 같음. 그 글에는 `[RMB]` 가 없음: 칸을 켠 뒤에는 왼쪽 클릭이 대상이고 오른쪽 클릭은 취소다 (battle-hud.md 3-4 5).
  - 서장이 캠페인 장 목록 밖. 다시 보기가 기록을 지움.
- `WavesTerrainTests.EveryShippedStageEndsUnderTheBot` 가 서장도 돈다.
- `tools/ui-audit/sweep.sh`:
  - `8f-guide`: 안내 창을 영상 칸과 함께, 번호 줄이 가장 긴 순간(한국어·영어 각각)으로 띄워 6개 화면비에서 화면 밖·틀 밖·글자 넘침 0. 영상 칸 없는 꼴은 없으므로(3-1 4) 찍지 않는다.
  - `8g-guide-now`: 아군 턴과 배치 단계(병종이 가장 많은 14종 편성)에 가장 긴 `.now` 글을 띄워 왼쪽 위 묶음과 병종 종이에 겹치지 않음.
  - 전투를 여는 다른 단계는 규칙 카드처럼 안내 창을 먼저 닫는다.
- 영상: 23개 id 마다 영상이 있는지 도구가 확인한다. 없으면 실패가 아니라 1차·2차로 나눈 목록으로 알린다. 그 순간의 창은 뜨지 않는다(3-1 4).
- 직접 둔 판: `tools/stage/plays/intro-1.play`.

## 정한 세부 (docs/design 에 없는 것)

- **순간은 23개, 행동 단위로.** 근거: 처음 하는 행동마다 알려 달라는 요청. 고르기와 이동은 한 흐름이라 `move` 하나로 합쳤다(고르자마자 창이 또 뜨지 않게). 늘 같은 때에 함께 참인 짝(`target`·`exec`, `light`·`wake`)도 하나로 합쳤다(아래). 대기·배속은 턴 종료 창의 줄로, 자리 교환은 이동 창의 줄로 넣었다. 뒤 장의 기술·타일 요소는 처음 쓸 수 있게 되는 순간에 뜬다. 같은 장의 규칙 카드가 "무엇" 을, 안내 창이 "어떻게" 를 맡는다. 저절로 듣는 기술·목표·적은 누를 것이 없어 카드에 둔다.
- **창은 단계마다 한 번, 맞는 순간을 한 묶음으로(1-2, 1-4).** 근거: 앞 판은 창 사이에 게임 행동 하나를 두었는데, 행동 하나에 창 하나가 끼어들어 플레이가 끊긴다는 리뷰를 받았다(2026-12-15). 비슷한 때 뜰 안내는 한 번에 이어 본다. 서장 1턴은 이동·원거리·공격이 한 묶음이다. 조건을 "고른 아군" 에서 "판 전체" 로 바꾼 것도 이 때문이다: 단계가 시작될 때는 고른 아군이 없다.
- **한 묶음은 3쪽까지.** 근거: 쪽마다 영상과 세 줄이라, 그보다 길면 읽지 않고 넘긴다. 서장을 건너뛴 플레이어의 뒤 장 첫 턴처럼 많이 겹치는 때는 급한 순서(표 순서)로 셋만 보이고 나머지는 다음 턴에 온다. 치르는 값: 서장 1턴에 시신 안내가 빠져 첫 시신은 안내 없이 일어난다(7-5). 4쪽이면 1턴에 시신까지 들지만 3쪽으로 둔다(사용자 결정 2026-12-15, `Tutorial.MostPages`).
- **`end` 는 모든 아군이 행동을 마친 때, 턴을 넘겨 본 적이 있으면 건너뜀.** 근거: 사용자 결정(2026-12-15). 턴 종료는 스스로 찾는 플레이어가 많아, 못 찾고 멈춘 플레이어에게만 알린다. 기록은 따로 두지 않고 `howto:end` 를 본 것으로 넣는다.
- **쪽 표시는 버튼 글 안에(3-4 2).** 근거: 버튼 아래 따로 둔 작은 숫자는 막 너머 HUD 명령 막대와 겹쳐 읽히지 않았다. 버튼은 바탕이 불투명하고 눈이 가는 자리다.
- **쪽마다 1.0초 잠금, 앞 쪽으로 가는 버튼 없음.** 근거: 잠금이 첫 쪽에만 있으면 Space 연타로 묶음 전체가 읽히지 않은 채 본 것이 된다. 되돌아가기는 닫은 뒤 안내 글로 한다(버튼 하나인 참고 화면 그대로).
- **튜토리얼 글은 사용자가 쓴다(6절).** 근거: 사용자 결정(2026-12-15).
- **순서는 급한 것이 먼저.** 근거: 표적(아군 공격)과 깨어남(빛)은 그 아군 턴 안에 정해야 의미가 있다. 시신·스폰·달은 알면 좋지만 한 행동 늦어도 잃는 것이 없다. 살피기·시점·턴 종료는 언제 알아도 된다.
- **영상이 없는 순간은 창이 뜨지 않는다(3-1 4).** 근거: 글만 있는 막는 창은 앞 판에서 불친절하다고 한 글 안내와 같다. 그래서 순간 표는 그대로 두고 영상을 1차(서장·1장에서 오는 13개)와 2차(뒤 장의 타일 요소·기술 10개)로 나눠 낸다. 2차는 영상과 함께 켜진다. 앞 판의 "영상 칸 없이 글만으로 뜬다" 는 버렸다.
- **`target` 과 `exec` 를 `target` 한 창으로 합친다.** 근거: 둘은 같은 턴 시작에 함께 참인데 `exec` 는 행동 하나를 기다린다. 그 행동이 턴 종료나 표적 처리면 흡혈(또는 헛물기)이 일어나 달이 0 이 되고 `exec` 는 굶는다(full-moon.md 6·7). 찍힌 표적은 피할 수 없고(full-moon.md 5), 남은 수는 물리게 두기·제 손으로 쓰러뜨리기(시신 없음, spawn.md 2)·그 전에 뱀파이어 잡기뿐이라 한 창에 둔다. 서장의 추가 목표 "흡혈 0회" 도 이 수를 알아야 이룰 수 있다.
- **`light` 와 `wake` 를 `wake` 한 창으로 합친다.** 근거: GameData `Rules` 의 `MoonWake` = `MoonMax` = 4 라 달로 깨는 판에서는 둘이 늘 같은 턴에 참이고, 앞 판 순서로는 "찍는다" 가 "깼다" 보다 먼저 떴다. 빛은 이제 "피하는 곳" 이 아니라 "물려도 스폰이 되지 않는 자리" 라(light.md 2) 찍기 전 차례인 깨어난 턴에 알린다. 규칙 카드 짝 `rule:light` 도 `wake` 로 옮겼다(1-8). 달이 덜 찼는데 다른 적이 없어 깬 판(full-moon.md 8)도 있어 번호 줄 ② 는 "달이 가득 차 있으면" 으로 쓴다.
- **서장에서 표적을 못 겪을 수 있다(7-5).** 근거: 뱀파이어가 체력 6·방어 0 이고 농민 다섯이 2씩 쳐서, 찍기 전에 잡는 것도 바른 수다. 표적은 찍히면 그때 배우고, 못 겪으면 뒤 장에서 처음 찍힐 때 뜬다. 서장을 표적까지 끌고 가는 대본은 두지 않는다.
- **본 것은 창을 닫을 때.** 근거: 창이 게임을 막으니 닫는 것이 곧 읽었다는 뜻이다. 앞 판의 "뜨면 바로 본 것" 은 막지 않는 카드였기 때문이다.
- **처음 1.0초는 닫히지 않는다, 막 클릭도 닫지 않는다.** 근거: 창은 플레이어가 보드를 누르거나 Space 를 치는 도중에 뜬다. 그 누름으로 읽지도 않은 창이 닫히고 본 것으로 남으면 안 된다. 1.0초는 영상 첫 동작이 보이는 시간이다.
- **닫는 키는 Space·Enter·Esc 모두.** 근거: 규칙 카드와 같은 손. Space 를 한 번 더 쳐서 턴을 넘기는 일은 "닫은 누름은 넘기지 않는다" 로 막는다.
- **확인 버튼 글 "알겠다" / "Got it".** 근거: 참고 화면의 버튼 뜻(이해했다)에 가깝고 이 게임 말투다. 확인 창의 "하는 일 동사" 규칙(ui-style.md 6)은 되돌릴 수 없는 일의 창 것이라 여기에는 쓰지 않는다.
- **본 기록 id 를 `howto:` 로 바꾼다(1-9).** 근거: 앞 판의 카드를 본 저장에서도 새 창(영상·막음)을 한 번은 보게. 서장 기록은 그대로라 서장은 다시 뜨지 않는다.
- **규칙 카드와 겹치는 것은 안내 창 쪽으로 친다(1-8).** 근거: 서장을 한 사람에게 1장 배치에서 같은 규칙을 글로 또 보이면 군말이다. 거꾸로 카드를 본 사람에게 창을 빼지는 않는다: 카드는 규칙 한 문장이고, 창은 그 순간의 하는 법과 영상이다. 규칙 카드 기획서는 바꾸지 않는다(이미 `seen` 에 있는 카드는 뜨지 않는다).
- **안내 글은 왼쪽 위 묶음 바로 아래.** 근거: 앞 판 카드 자리라 보드 밖 왼쪽 띠고, 무엇을 할지(목표) 다음에 어떻게 할지(안내)가 이어 읽힌다. 배치와 아군 턴에 같은 자리라 단계가 바뀌어도 찾지 않는다 (#213). 오른쪽은 나오는 적·전투 기록 자리라 피했다.
- **안내 글은 한 번에 하나만 보이고, 묶음의 줄은 차례로 온다(4-1).** 근거: 글이 쌓이면 왼쪽 띠가 HUD 가 된다. 지금 할 일은 하나다.
- **창 크기 960×최대 968, 영상 864×486.** 근거: 영상이 화면 폭의 45% 라 HUD 째 줄인 화면에서도 칸·유닛이 읽히고, 번호 줄 셋이 두 줄씩 접혀도 1080 안에 든다. 16:9 보다 좁은 화면은 캔버스가 위아래로 늘어나 그대로 든다.
- **강조는 `<b>`, 색은 `ally` 하나.** 근거: 지금 글에 이미 쓰는 표기라 구현이 하나만 읽으면 된다. `light` 는 광원·재화 색(ui-style.md 2-2 4), `enemy` 는 적 정보 색이라 글 강조에 쓰지 않는다.
- **영상은 HUD 째 찍는다.** 근거: 턴 종료의 달, 행동 칸, 달 게이지처럼 HUD 가 배울 것의 일부다. 작은 글은 읽히지 않아도 되고, 번호 줄이 낱말을 맡는다.
- **이번 범위 밖:** 병영(강화) 안내, 패배 화면 조언, HUD 버튼을 화살표로 가리키는 표시(영상이 대신 보인다), 안내 목록을 모아 다시 보는 창.

## 함께 바꿀 문서

구현 커밋이 이 기획서와 같이 고친다.

- docs/ui/battle-hud.md
  - 6절 표의 "안내 카드 클릭" 줄: 안내 글을 누르면 안내 창을 다시 연다(4-6). 안내 창이 떠 있으면 게임 입력을 받지 않는다(3-2).
  - 6절 표의 Esc 줄: 맨 앞에 "안내 창 닫기"(3-3).
  - 7절 `guide.attack.desc` 줄: 옛 키라 지운다(6-2).
  - 6-6 표 서장 건너뛰기 줄의 "tutorial.md 6" → "tutorial.md 7-6".
  - 3-2 경고 ③ "방금 일어남 · 이번 적 페이즈에 행동하지 않는다": 스폰은 일어난 적 차례에 바로 움직인다(spawn.md 8, #131).
  - 3-4 표 수습 칸의 "거리 1" → 2 (spawn.md 6, `Battle.BuryRange`).
- docs/ui/rule-cards.md: 머리의 목적 줄(안내 카드 → 안내 창)과 1절에 "안내 창을 닫으면 짝인 카드도 본 것" (1-8, `corpse`·`wake`·`moon`).
- docs/art/ui-style.md: 16-2 표에 안내 창 줄(가운데 960 폭, 막 `bg.night` 92%), 14-1 1 의 문장 예외에 안내 창·안내 글.
- docs/ui/settings.md: 4-2 의 "지금 전투에 카드가 다시 뜨지는 않는다" 를 8절대로(지금 전투에서는 다음 단계 시작부터 다시 뜬다), `settings.guideTip` 글(8절).
- docs/content/stages.md: 3절 intro "고민" 줄(깨어남·빛, 표적은 못 겪을 수 있음, 7-5), 2절 2와 intro 컨셉 줄의 "tutorial.md 3" → 7.
- docs/areas/ui.md: 결정 표 #164 줄(왼쪽 카드 → 가운데 영상 안내 창 + 안내 글, #192), 함정 줄의 "안내를 본 기록"(`howto:<id>`).
- docs/dev/ui-audit.md: `8f-guide`·`8g-guide-now` 단계(9절).
