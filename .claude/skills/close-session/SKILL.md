---
name: close-session
description: Close out a finished task end to end, in order — close its topic issue, remove its worktree and branch, give the user the Remove-Item line for any folder git could not delete, and archive the session only after the user confirms. Use when the user says the work is confirmed and asks to close the issue, clean up the worktree, or archive the session ("이슈 닫고 워크트리 닫고 세션 아카이빙"), or when another session asks this one to clean itself up.
---

# 세션 마무리 (이슈 → 작업 트리 → 남은 폴더 → 아카이빙)

사용자 결정 2026-12-02. 순서대로 하고, 막히면 그 단계에서 멈추고 보고한다.

## 1. 이슈 닫기
- 이 세션이 맡은 주제 이슈가 없으면 건너뛴다
- topic-issue 3절대로: `## 요청` 원문과 `## 흐름` 을 한 줄씩 대조하고, 사용자가 확인한 `사용자:` 단계와 `## 확인` 항목을 체크한다. 체크 못 할 단계가 남아 있으면 닫지 않고 보고한다
- `gh issue close <#> --comment "사용자 확인 완료 (<날짜>). <dev 커밋>. 작업 트리·브랜치 정리."`

## 2. 작업 트리·브랜치 지우기 (worktree 스킬, 훅이 순서를 강제)
1. 확인: `git -C <트리> status --short` 가 비어 있고 `git -C <트리> fetch -q origin && git merge-base --is-ancestor <브랜치> origin/dev`. 아니면 지우지 말고 남은 커밋·변경을 보고한다 (세션도 남긴다)
2. 그 트리를 연 에디터가 있으면 확인 담당(verify-desk)에게 닫아 달라고 한다. 직접 끄지 않는다
3. junction 끊기는 **따로 한 명령**으로: `cmd //c rmdir "<트리>\Assets\Synty"`, `cmd //c rmdir "<트리>\UPackage"`. 뒤에 메인 트리 `Assets/Synty`·`UPackage` 가 그대로인지 `ls` 로 본다
4. 지우기는 **한 명령**으로(훅이 브랜치를 안 지우는 remove 를 막는다):
   `git worktree remove --force "<트리>" && git branch -d <브랜치> && git push origin --delete <브랜치>`
5. `Filename too long` 으로 remove 가 실패하면 등록은 풀리고 폴더만 남는다. 그때는 `git branch -d`·`git push origin --delete` 를 따로 마저 하고, `git worktree prune`, `find "<트리>" -type l | head` 로 링크가 없는지 확인한 뒤 3단계로 간다

## 3. 남은 폴더는 사용자에게 명령줄로
- 트리 폴더가 디스크에 남아 있으면(`ls .claude/worktrees`) 에이전트는 지우지 않는다. 자동 모드 권한 검사가 대량 삭제·`\\?\` 경로를 막고, 다시 시도하면 우회로 판정된다
- 남은 폴더 크기(`du -sh`)와 "git 이 추적하지 않고 junction 도 없음" 을 함께 알리고, 사용자가 Run 할 수 있게 한 줄짜리 블록으로 준다:

```powershell
Remove-Item -LiteralPath '\\?\C:\Unity Projects\Project Vampire Spawn\.claude\worktrees\<트리 이름>' -Recurse -Force
```

- 폴더가 남지 않았으면 이 단계는 "남은 폴더 없음" 한 줄로 끝낸다

## 4. 사용자 확인 뒤 아카이빙
- 3단계 명령을 줬으면 wrap_up 질문으로 "지웠어, 아카이빙" / "그대로 둬" 를 묻고 기다린다. 답 전에는 아카이빙하지 않는다
- 사용자가 지웠다고 하면 `ls .claude/worktrees` 로 폴더가 없어졌는지 보고, 정리 결과를 먼저 보고한 뒤 `mcp__ccd_session_mgmt__archive_session` 에 `session_id: "self"` (호출 결과 뒤로 대화가 끝나므로 보고가 먼저)
- 다른 세션이 정리를 요청했으면 결과를 한 줄로 회신한다: "닫음" / "유지: #번호 (이유)" / "보류: (남은 커밋 등)". 맡은 이슈가 열려 있으면(사용자 대기 포함) "유지" 하고 아무것도 지우지 않는다
