# 스테이지 제작·시험 도구 (#113)

모두 메뉴 없이 Unity CLI `script eval` 이나 시험, `tools/stage` 로 돈다.

## 지도 검증기
- 자리: `Core/DataSet.cs` `ValidateLayout` (`Validate` 가 부른다). `GameDataAssetTests.ShippedDataIsComplete` 가 출하 데이터에 돌린다. `sp validate` 와 도구 모음 "데이터 검사" 도 같은 목록을 보인다.
- 보는 것: 문을 모두 연 상태에서 배치 구역과 안 이어진 칸, 배치 칸 < 인구, 예시 편성 인구 > 장 인구, 트리거 id 겹침·칸·값, 문 칸이 `#` 인지, 증원이 없는 트리거를 가리키는지, 증원 턴과 트리거를 같이 쓰는지, 경계의 깨는 거리, 묶음(`group`)에 경계가 아닌 적이 있는지.
- 손으로 돌리기: `unity command --project-path <트리> script eval --code 'return string.Join("\n", VampireSpawn.Core.GameData.Current.Validate());'`

## 봇 시뮬레이터
- 자리: `Core/StageSim.cs`. 예시 편성과 단순 봇(닿으면 체력 낮은 적부터 치고, 아니면 가장 가까운 깬 적에게 다가감, 방어전은 지킬 칸 근처에 머묾, 길잡이는 가까운 목적지로)으로 끝까지 둔다. 무작위가 없어 장마다 한 번이면 된다.
- `script eval --code 'return VampireSpawn.Core.StageSim.Report();'` → 장마다 끝(Slain·Held·Arrived·Wiped·Overrun·EscortFell·unfinished), 턴, 손실, 변이, 하수인 처치, 최대 적 수.
- 봇은 사람보다 약하다. 너무 빨리 끝남(봇이 3턴 안에 이김), 끝나지 않음, 판이 굳음만 거른다. 재미·난이도 판단은 사람 몫.
- `WavesTerrainTests.EveryShippedStageEndsUnderTheBot` 가 모든 장이 40턴 안에 끝나는지 본다.

## 플레이 기록
- 자리: `Game/PlayLog.cs`, `BattleFlow` 가 전투마다 만든다. 끝나면 `Application.persistentDataPath/playlogs/<장>-<시각>.json` 에 쓰고 콘솔에 경로를 찍는다(Windows: `%USERPROFILE%\AppData\LocalLow\<회사>\<제품>\playlogs`).
- 담는 것: 전체 실제 시간, 배치 시간, 턴마다 아군 생각 시간·적 차례 재생 시간·누적 손실·변이·달, 결과.
- 사용자 플레이 뒤 이 파일을 주제 이슈 댓글에 모은다.

## 배속
- F 로 적 차례 재생 1·2·4배(`BattleView.speed`, PlayerPrefs `battle.speed`). docs/ui/battle-hud.md 4-5.

## 텍스트 플레이 (에이전트가 직접 두기)
- 자리: `Core/StageConsole.cs`. 판을 글자로 보고 명령으로 한 턴씩 둔다. 상태는 에디터에 남는다(도메인 다시 읽기 전까지).
- `script eval --code 'return VampireSpawn.Core.StageConsole.New("s6", "sword@6,4 doctor@9,6");'` (편성을 안 주면 예시 편성), `Do("go; m 13 6,3; a 13 2; h 16 14; b 15 21; end")` (m 이동, a 공격, x 처형, b 수습, h 치료, w 대기, s 자리 교환, g 흙더미, t 함정, l 등불, p 놓기, r 회수, go 전투 개시·증원 배치 완료, end 턴 종료), `State()`, `Map()`, `Reach(id)`, `Threat()`(다음 적 차례에 각 칸을 칠 수 있는 적 수).
- 에이전트는 이것으로 "고민이 생기는가, 할 일 없는 턴이 있는가, 길이·난이도"를 본다. 연출·손맛·실제 걸리는 시간은 사람 몫(플레이 기록).

## 에디터 없이 두기 (`tools/stage`)
- 규칙 코드(`Scripts/Core`)는 Unity 를 참조하지 않아서 .NET 콘솔 프로그램으로 그대로 돈다. 에디터 왕복(한 수에 3~5초) 없이 0.2초에 한 수, 여러 프로세스로 동시에 돌릴 수 있다.
- 데이터: 게임과 같은 `Assets/_Project/Data/GameData.json` 을 읽는다(`SP_DATA=<파일>` 로 바꿔 끼우기). 장을 고치면 JSON 을 바로 고치고 `sp validate`.
- `tools/stage/sp` (소스가 실행 파일보다 새것이면 스스로 Release 로 다시 빌드). `builds`·`mc`·`lab` 은 판들을 코어에 나눠 돌린다(둘은 남겨 둔다. `SP_CORES=4` 로 바꾸기). 여러 프로세스로 따로 띄우지 않는다:
  - `sp new <판> <장> ["sword@3,6 ..."] [강화 id,...]`, `sp play <판> "go; m 6 3,5; a 6 4; auto; end"`: 한 수씩 두기. 판은 `plays/<판>.play` 글 파일(첫 줄 장|편성|강화, 그 뒤 명령)이고 부를 때마다 처음부터 다시 재생한다. `auto` 는 아직 안 친 아군이 닿는 가장 약한 적을 친다.
  - `sp replay <판>...`: 기록을 다시 돌려 결과 한 줄(끝, 턴, 손실, 변이, 추가 목표).
  - `sp bot [장|all] [편성] [강화]`: 단순 봇(`StageSim`).
  - `sp mc <장,장|all> [편성|comp:명세] [강화]`: **한 수 앞 봇.** 턴마다 무작위 수 순서 `SP_SAMPLES`(200)가지를 적 차례까지 돌려 보고 가장 나은 턴을 고른다. `SP_SEEDS`(8)판의 승수·평균 손실을 낸다. `SP_SAVE=<머리말>` 이면 가장 손실이 적은 이긴 판을 `plays/` 에 남긴다(이긴 판이 없으면 첫 판, 어디서 멈췄는지 보려고). 봇은 걸어가는 거리로 적에게 다가가고(방책·바위·기름통은 3칸으로 쳐서 부수면 가까워진다), 남은 적이 모두 제자리를 지키면 다가가는 값을 크게 친다. 호위 장에서는 길잡이를 다음 적 턴에 닿는 칸으로 보내지 않고, 길잡이가 보름달 표적이 되는 수를 진 것으로 친다.
  - `comp:knight:2 archer:1 pspear:* parcher:*`: 편성 만들기. 숫자는 그 수만큼, `*` 는 인구가 찰 때까지 번갈아. 근접은 적 쪽 배치 칸부터 선다.
  - `sp lab <장,장|all> <n> [씨앗]`: 강화와 장을 함께 재는 시험(아래 "강화·난이도 시험").
  - `sp trace <장> <편성> <강화> <씨앗> ...`: 판을 봇이 본 그대로 JSON 으로. `watch.sh` 가 넘겨 보는 화면으로 만든다.
  - `sp validate`, `sp form <장> <명세>`, `sp info <판> threat|reach <id>`.
- `tools/stage/matrix.sh <이름> <장,...>`: 편성 여섯 가지(예시, 검사 쌓기, 궁수 쌓기, 기사 쌓기, 연금술사 둘 + 섞기, 고르게 섞기)를 한꺼번에 돌려 `scratch/<이름>.tsv`. `tools/stage/doc.py <이름>` 이 장별 표(수치·봇 결과)를 낸다.
- 한 수 앞 봇은 잠든 뱀파이어도 깬 것과 같은 위협으로 센다. 달이 죽음으로만 차서(full-moon.md), 잠든 쪽을 0 으로 세면 마지막 하나를 안 잡고 버틴다. `builds` 줄 끝 칸은 흡혈 횟수.
- 한 수 앞 봇은 두 턴 뒤를 계획하지 못한다(경계 무리를 하나씩 낚기, 미끼로 흡혈을 헛되게 하기 같은 수). 사람 대신이 아니라 장·편성·봇끼리 견주는 잣대다. 긴 맵의 승률은 낮게 나온다.
- 긴 맵용: 턴 상한 `SP_CAP`(기본 30, 긴 맵은 45). 거리는 모두 걷는 거리(`Board.DistField`). 보스 장은 가장 가까운 적까지 4칸을 넘는 만큼 세게 끌리고(칸당 1, 안쪽은 0.15), 방어전은 지킬 칸에서 2칸 밖이면 같은 세기로, 호위는 아군이 호위 대상 쪽으로 약하게 끌린다. 수 뽑기에 "목표 쪽으로 가장 가까워지는 칸"(열에 둘)이 들어 있다.
- `tools/stage/loop.sh <이름> [20] [씨앗]`: 장마다 무작위 빌드(병종 2~4가지 + 강화 갈래)를 만들어 한 판씩(`sp builds <장> <n> <씨앗>`, `SP_FORCE=<병종>`·`SP_BAN=<병종>` 으로 넣기·빼기, `STAGES="4 6 7"` 로 몇 장만). `tools/stage/analyze.py <이름>...` 이 장 안에서 견준 병종·강화·조합별 승률 차를 낸다. `tools/stage/tut.sh <이름>` 은 해금 장에서 그 병종을 넣은 빌드와 뺀 빌드를 견준다. 400판 한 번의 오차는 ±0.2 쯤이라 같은 값으로 여러 번 모은다.
- `builds` 줄 끝 두 칸: `idle` = 아군 턴 가운데 그 턴과 뒤따르는 적 턴에 아무도 죽지 않고 아군이 공격(`a`)하지 않은 턴 수, `firstSpawn` = 첫 스폰이 일어난 턴(없으면 0). 도구가 턴마다 판을 보고 센다(규칙 코드는 그대로). `tools/stage/tension.py <이름>...` 이 장마다 승률, 스폰 판 비율, 스폰 판 / 없는 판 승률, 이긴 판 평균 턴, 대기 턴과 그 비율을 표로 내고, 둘째 표로 기사가 든 판 / 안 든 판 승률을 낸다(docs/dev/stage-metrics.md)(`tools/stage/<이름>.tsv` 를 먼저, 없으면 `scratch/`). 결과 읽는 법은 `docs/systems/spawn.md`·`full-moon.md` 의 측정 절.

## 강화·난이도 시험 (`lab.sh`, #208)
- `tools/stage/lab.sh <이름> [100] [씨앗]` (`STAGES="4 6 7"` 로 몇 장만). 장마다 무작위 편성 n 개를 뽑아, **같은 편성·같은 씨앗으로 강화만 바꿔 네 판**을 두고, 씨앗을 바꿔 한 판을 더 둔다.
  - `none` 강화 없음 / `clear` 앞 장들의 클리어 금화만큼 / `bonus` 추가 목표 금화까지: 장의 난이도. 금화는 모두 그 편성의 병종에 쓴다(주력에 몰아 산 플레이어). 새로 열린 병종은 그 장에서는 강화가 없다.
  - `half` 강화마다 동전 던지기(금화 무시): 강화의 성능. 같은 편성의 `none` 판과의 차이를 모든 강화로 한꺼번에 푼다(최소제곱). 금화로 산 판은 비싼 강화와 싼 강화가 엮여 있어 성능을 재는 데 쓰지 않는다.
- `lab.py <이름>...` 은 여러 번 돌린 것을 합쳐 다시 읽는다(씨앗을 다르게). `--json <파일>` 로 값만 뺀다.
- 읽는 법: "남은 인구" 는 이긴 판 끝에 산 인구 / 내보낸 인구(진 판은 0). 봇이 늘 이기는 장에서도 움직여서 승률보다 먼저 본다. 강화 효과는 오차의 2배를 넘는 것만 믿는다. "좋은 편성 1/4" 은 `clear` 판으로 고르고 `again` 판(같은 강화, 다른 씨앗)으로 잰다. 후반 장은 `clear` 와 `bonus` 가 강화까지 같은 똑같은 판이라 `bonus` 로 재면 운으로 뽑힌 편성이 값을 올린다.
- 마지막 칸(두 번째 행동 횟수)이 0 에 가까운 강화는 약한 것이 아니라 봇이 못 쓰는 것일 수 있다.
- **봇이 보는 판은 복제본이다**(`Battle.Fork`, `BattleSave.cs`). `Battle`·`Unit`·`Board` 에 전투 중 바뀌는 필드를 더하면 `Fork` 에도 옮긴다. 빠뜨리면 봇이 판마다 끝에 하는 재생 대조에서 멈추고 `QuickSaveTests.AForkPlaysOnLikeItsBattleAndLeavesItAlone` 이 실패한다.
- 규칙 코드를 빠르게만 고칠 때(결과가 같아야 할 때)는 고치기 전후로 `sp builds all 2 7` 출력이 바이트까지 같은지 본다.

## 봇 들여다보기 (`watch.sh`, #208)
- `tools/stage/watch.sh <나갈.html> <장> <편성> <강화> <씨앗> [<장> ...]`: 봇이 턴마다 떠올린 수의 점수 분포, 고른 수·중간 수·가장 나쁜 수, 점수가 나온 까닭을 판 위에서 넘겨 보는 한 장짜리 화면. 같은 편성을 강화만 바꿔 나란히 넣으면 강화가 무엇을 바꿨는지 보인다.

## 리뷰어 (재미·성취 리뷰)
- `.claude/agents/stage-reviewer.md`. Agent 도구 `subagent_type: stage-reviewer` 에 장 id 하나(`s6`)를 주면 첫 플레이어처럼 `sp` 로 두고 `docs/content/stage-reviews/<장>.md` 를 쓴다. 장마다 동시에 돌려도 된다.
- 장을 짠 에이전트가 직접 두면 답을 알고 두니 넘기기 전 플레이는 리뷰어에게 맡긴다. "고칠 것" 은 그 장 주제 이슈의 다음 `구현:` 단계로 옮긴다.

## 재미·성취 지표 측정기
- `tools/stage/metrics.sh <이름> [30] [씨앗]` (`CURVE=16` 이면 턴별 승리 확률까지). 2026-12-22 부터 봇이 수십 배 빨라져 전에 적힌 시간(30판 40분)보다 훨씬 짧다. 지표 정의는 `tools/stage/metrics.sh`·`metrics.py` 머리 주석, 근거·읽은 것은 `docs/dev/stage-metrics.md`.
