# UI 화면 검사 (#33)

모든 화면을 여러 화면비로 띄워, 화면 밖으로·자기 틀 밖으로·글자 상자 밖으로 나간 UI 를 찾는다.

```bash
VU_RUN=<id> bash tools/ui-audit/sweep.sh
```

- 에디터가 열려 있어야 한다 (`.claude/skills/verify-unity`). 재생을 켜고 모든 화면 × 화면비 6개(1920x1080, 1280x720, 1920x1200, 1440x1080, 1280x1024, 2560x1080)를 돈다. 단계 목록과 단계별 준비·순서(규칙 카드, 저장 창 임시 폴더, 튜토리얼 안내 창)는 `tools/ui-audit/sweep.sh` 주석
- 결과: `verify-artifacts/<id>/audit.txt` 와 화면마다 스크린샷. 문제가 하나라도 있으면 exit 1
- 화면비는 `UiAudit.Resize` (`PlayModeWindow.SetCustomRenderingResolution`) 로 바꾼다. `capture game_view` 의 크기 인자는 그림을 늘일 뿐 다시 배치하지 않는다
- 검사 (`Assets/_Project/Scripts/Editor/UiAudit.cs`)
  - off-screen: 그려진 영역이 화면 밖
  - text>box: 한 줄 글이 자기 라벨 폭보다 넓다(R), 줄바꿈된 글이 줄이 늘어 라벨 높이를 넘는다(B)
  - text-hidden: "…" 로 자르는 라벨이 글자 두 개 폭도 안 남았다 (긴 꼬리표가 이름을 밀어낸 경우, #129)
  - no-card: 호버 단계(8b 증원, 8c 적, 8e 칸 정보)나 창 단계(설정·저장·규칙·메뉴·확인 창 1b~1d·2f·5~5e, 상세 창 2e2·4b·8d, 규칙 카드 2z), 튜토리얼 단계(8f 안내 창, 8g 안내 글)가 카드·창을 띄우지 못했다
  - out-of-frame: "Frame" 이미지를 가진 가장 가까운 조상(패널·버튼) 밖
  - out-of-slot: 흐름(flow) 요소가 가장 가까운 `position: absolute` 조상 칸(장 정보 칸의 `.roster`·`.foes` 같은) 밖. 틀 안이라 out-of-frame 은 못 보고, 다음 칸 아래로 깔린다. 스스로 absolute 인 요소(번호 고리 −2px, 단축키 칸 `.key`)는 일부러 내민 것이라 뺀다. ScrollView 안, 크기 0 인 칸도 뺀다
  - in-padding: 글이 틀(card·panel·unit·box·window·paper·mat-*)의 안쪽 여백까지 들어왔다 (docs/art/ui-style.md 5-5, #129). 여백 안에 일부러 놓는 것(병종 카드의 비용)이 있으면 그 자리는 틀의 `padding` 이 아니라 아래 그림의 `margin` 으로 비운다
  - 여유: 그림 2px, 글자는 옆 4px·위아래 글자 크기의 40% (OS 글꼴 정점이 줄 상자보다 크다. 영어 g·p·y 꼬리가 가장 길다. 눈에 보이는 튀어나감은 옆 넘침이라 옆은 엄격하게 둔다)

영어는 `LOCALE=en` 으로 돈다.

튜토리얼(docs/ui/tutorial.md 9): 스윕 내내 `HowtoWindow.HasClip` 을 꺼서 어느 단계에서도 안내 창이 저절로 뜨지 않는다. `8f-guide` 는 그 언어에서 번호 줄이 가장 긴 순간의 안내 창(영상 칸 포함, 한 쪽), `8f2-guide-pages` 는 같은 창을 두 쪽 묶음의 첫 쪽으로(버튼 `card.next`, 쪽 표시 "1/2", 창이 가장 높은 꼴), `8g-guide-now` 는 아군 턴에, `8g-guide-now-deploy` 는 병종 14종 편성의 배치 단계에 가장 긴 안내 글(왼쪽 위 묶음 아래)을 띄운다. 번호 줄과 안내 글의 글 칸은 두 줄 높이로 막혀 있어(`card` 틀) 세 줄로 접히면 out-of-frame 으로 잡힌다.

움직이는 중간 모습은 `Motion.Speed` 를 낮추고(예: 0.05) 찍는다. 화면 안의 움직임(docs/art/ui-style.md 12)이 모두 그만큼 느려진다. 스윕은 `Motion.Speed` 를 100 으로 두어 끝난 모습만 본다 (#213).

못 하는 것: 툴팁(`.tip`, 호버 지연 뒤 생긴다), 흐름 밖으로 빠져 다른 줄과 겹친 요소(그림을 봐야 한다, #213). 호버 카드는 8b·8c·8e 가 포인터를 옮겨 본다. 8e 는 8a 장에서 유닛·증원이 없는 칸 가운데 칸 정보 카드 글이 가장 긴 칸을 고른다 (#156).

## 밝기 재기 (`tools/ui-audit/luma.py`, #150)

`py -3 -I tools/ui-audit/luma.py <png>... [--box x0,y0,x1,y1]` 은 PNG 마다 회색조 밝기(0~255)의 평균·p50·p90·p99 와 평균 R·G·B 를 탭으로 한 줄씩 낸다. `--box` 는 그림 픽셀 좌표(왼쪽 위가 0,0)로 그 영역만 잰다. 전투 조명(docs/art/battle-terrain.md "전투 조명")의 목표는 sweep 이 찍은 `4-turn-1920x1080.png` 같은 HUD 포함 전체 프레임 값이고, 바닥·화톳불 옆 같은 색 비교는 `--box` 로 그 칸 둘레만 잰다. `--selftest` 는 스스로를 확인한다(Pillow 필요).
