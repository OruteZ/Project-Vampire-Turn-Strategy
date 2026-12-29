---
name: verify-desk
description: How Unity Editor checks are handed to the one 확인 담당 (verify desk) session, request and result files under verify-artifacts/_desk, and the desk session's own procedure. Use when a task needs compile, EditMode/PlayMode tests, the UI sweep, screenshots or any Editor eval, when the guard hook blocks an Editor command, and when acting as the desk session.
---

# 확인 담당 (verify desk)

사용자 결정 2026-12-02: Unity 에디터 확인은 "에디터 UI 스윕 확인" 세션 하나가 맡고, 다른 세션은 요청서를 넣고 결과와 증명 스크린샷을 받는다. 기획: `docs/_temp/verify-desk/index.html`.

- 큐·증거 자리: 메인 트리 `verify-artifacts/_desk/` (git 밖). 모든 트리에서 같은 절대경로로 쓴다
- 이 규칙은 메인 트리에 `verify-artifacts/_desk/` 폴더가 있는 컴퓨터에만 있다. 없으면(팀원 컴퓨터) 요청서 없이 각 세션이 verify-unity 로 직접 돌리고, vu.sh 슬롯(최대 2)만 지킨다 (사용자 결정 2026-12-14)
- 훅이 `_desk/OWNER` 의 담당 세션 말고는 에디터 명령(`vu.sh`, `sweep.sh`, `unity ... command`, 에디터를 쓰는 tools 스크립트)을 막는다. `OWNER` 가 없으면 아무 세션도 못 쓴다: 직접 켜거나 스스로 `desk-claim` 하지 않고 요청서를 써 둔 채 사용자에게 알린다 (사용자 결정 2026-12-11). 내가 띄운 에디터를 끄는 `vu.sh close`·`cleanup` 과 매일 빌드(`tools/build/build.sh`)는 막지 않는다
- 담당 세션이 없을 때 컴파일만은 `node tools/build/offcompile.mjs` 로 확인한다(에디터를 띄우지 않아 훅이 막지 않음). 통과해도 보고는 `빌드 미검증(에디터 밖 컴파일만 통과)` 이고 시험·화면 확인은 요청서로 남긴다. 판정 불가(exit 2)는 미검증 그대로 (사용자 결정 2026-12-14)
- 퀄리티 판단(보기 좋은가)은 여전히 사용자 몫이다. 담당은 "돌아가는가"의 증명까지 낸다 (topic-issue 4절)

## 요청 세션

1. 확인할 커밋을 push 한다. 원격에 없는 커밋은 반려된다
2. `_desk/<주제>-<차수>/request.md` 를 쓴다(아래 틀). 준비 스크립트(`.cs` 등)는 같은 폴더에 둔다. 차수는 그 주제에서 1부터
3. 담당 세션에 한 줄: `[확인 요청] 174-2 <request.md 절대경로>`. 담당의 id 는 `ListAgents` 나 `list_sessions` 에서 "에디터 UI 스윕 확인"
4. 기다리는 동안 에디터 없는 일을 한다. 주제 흐름엔 `구현: 검증 (확인 요청 174-2)`. 담당 세션이 목록에 없거나 알림이 전달되지 않거나 답이 없으면, 하염없이 기다리지 말고 사용자에게 "확인 담당 세션 응답 없음(_desk/OWNER)" 이라고 알린다. 사용자가 새 담당을 세운다
5. 회신 `[확인 결과] 174-2 …` 가 오면 `result.md` 를 읽고 단계를 체크한다. `changes.patch` 가 있으면 내 트리에 apply 해서 내가 커밋한다. 사용자 보고에 쓸 그림은 그 폴더에서 가져다 쓴다
- 고친 커밋을 다시 확인받을 땐 같은 파일을 덮어쓰지 않고 새 차수(`174-3`, `supersedes: 174-2`)를 넣는다
- 담당이 아직 `claim` 하지 않은 요청은 `withdrawn` 빈 파일로 취소한다

```markdown
id: 174-2
from: <내 세션 id, mcp__ccd_session_mgmt__get_session "self" 의 sessionId (local_…)>
issue: 174
branch: claude/camp-roster-174
commit: fb84d60
supersedes: 174-1        # 고친 요청일 때만

## 준비
- 씬·해상도·언어·세이브 상태, 이 폴더의 준비 스크립트

## 할 일
1. doctor → 컴파일 오류 0
2. 11장 L2 스샷 `s11-l2` 1920x1080 ko → 아이콘 9개·이름 다 보임, 출정 버튼과 안 겹침
3. sweep ko·en 전체 → PASS, `out-of-slot` 줄 없음

## 돌려줄 것
- 항목마다 PASS/FAIL, 3번은 문제 줄 그대로
```

항목마다 기대 결과를 쓴다. 담당은 기대와 맞는지만 본다.

## 담당 세션

시작(또는 기록을 비우고 새로 시작)할 때 `bash .claude/skills/verify-unity/scripts/vu.sh desk-claim` 를 한 번 돌린다. 훅이 이 세션 id 를 `OWNER` 에 적는다. 사용자가 담당으로 정한 세션만 돌린다. 에디터는 `VU_PROJECT=<메인>/.claude/worktrees/verify` 하나만 켜 두고, 큐가 비어도 끄지 않는다.

하지 않는 것: 코드·데이터 고치기, 커밋, 남의 트리에 apply, dev 반영, 퀄리티 판단, 새 세션 시작. 다른 버그를 보면 결과서 "덤으로 본 것" 에 적고 요청 세션에 넘긴다.

**공용 도구** `bash .claude/skills/verify-desk/scripts/desk.sh <id> <명령> , <명령> …` (사용자 결정 2026-12-29). 준비·되돌리기·장 열기·클릭·스크린샷 코드를 요청마다 새로 쓰지 않는다. 명령 목록은 파일 머리말. 이어지는 동작은 쉼표로 한 번에 돌리고, 그림은 `sheet` 로 모아 한 장만 본다. 도구에 없는 확인만 `.cs` 로 써서 `run` 으로 돌린다. 두 번 쓰게 된 것은 결과서 "덤으로 본 것" 에 "도구에 넣을 것" 으로 적는다

```bash
D=.claude/skills/verify-desk/scripts/desk.sh
bash $D 202-49 begin                                   # background 로. 트리·에디터·컴파일·저장 떠 두기
bash $D 202-49 run fill.cs , patch , test
bash $D 202-49 play 19 500 , go 7 ko , hexhover 11 8 , shot s7-hover , key Escape , shot s7-menu , sheet s7 s7-hover s7-menu
bash $D 202-49 sweep                                   # background 로
bash $D 202-49 console , end
```

요청 하나:
1. `_desk/` 에서 `result.md`·`withdrawn` 이 없는 폴더 중 `request.md` 가 가장 오래된 것을 고른다(같은 커밋 요청은 몰아도 된다). `claim` 빈 파일을 만든다. 기록이 끊긴 뒤라면 `claim` 은 있고 `result.md` 없는 것부터
2. 요청서가 모호하거나(기대 결과 없음) 커밋이 원격에 없으면 돌리지 않고 `result.md` 에 `반려: <이유>` 를 쓰고 회신한다
3. verify 트리 맞추기 (`begin` 이 아래를 모두 한다):
   - `git status --porcelain` 이 비어 있어야 한다. 아니면 결과서에 남은 파일 이름을 적고 `git add -A && git reset --hard -q` 로 되돌린다(정션 `Assets/Synty`·`UPackage` 는 .gitignore 라 안 건드린다). `git clean` 은 쓰지 않는다(정션을 따라 유료 에셋을 지운다)
   - `git fetch` → `git checkout --detach <commit>` → `git checkout -- Packages` → `unity --no-banner command --project-path "<verify>" script recompile` → `vu.sh doctor`. doctor 가 실패하면 FAIL + 오류 줄로 바로 회신하고 나머지는 돌리지 않는다
4. `VU_ART=<_desk/id 절대경로>` 로 돌린다(스크린샷·eval.log·console 이 그 폴더에 쌓인다). 스윕은 언어마다 `VU_ART=<id>/sweep-ko` 처럼 하위 폴더. play 는 요청마다 새로 시작한다(`UiAudit.Resize` 뒤 입력이 멈추는 함정). 조작은 verify-unity 스킬대로, eval 로 상태를 바꾼 것은 준비일 뿐 증명이 아니다
5. (`patch` 와 `end` 가 한다) 트리에 바뀌거나 새로 생긴 파일이 있으면 `git add -A && git diff --cached --binary > <id>/changes.patch && git reset --hard -q`. 요청 세션은 `git apply --binary` 로 받는다
6. `result.md` 를 쓰고(아래 틀), 요청서의 `from` 세션에 `[확인 결과] 174-2 PASS 3 · FAIL 1 <result.md 경로>` 한 줄, 주제 이슈에 같은 한 줄 댓글

```markdown
id: 174-2
commit: fb84d60   at: 2026-12-02 13:40

| # | 결과 | 증거 |
|---|------|------|
| 1 | PASS | doctor.txt |
| 2 | FAIL | s11-l2.png — 9번째 이름이 칸 밖 |
| 3 | PASS | sweep-ko/audit.txt, sweep-en/audit.txt |

콘솔: 새 오류 0 (console-error.json)
바뀐 파일: 없음 | changes.patch
덤으로 본 것: 없음
트리: git status 깨끗
```

결과는 PASS · FAIL · 막힘(에디터·환경 문제, 이유 한 줄) 셋 중 하나다. 앞 차수를 대체하는 요청이 오면 앞 차수는 `막힘: <새 id> 로 대체` 로 닫는다.

담당 세션 기록은 요청마다 메시지 두 줄만 늘게 둔다. 길어지면 사용자에게 알리고 새로 시작해도 상태는 `_desk/` 에 다 있다.
