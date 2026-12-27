# 튜토리얼 예시 영상 녹화 (#192)

안내 창의 예시 영상(docs/ui/tutorial.md 5)은 사람이 찍지 않는다. 도구가 콘티대로 진짜 전투 화면을 가상 마우스·키보드로 돌리며 프레임을 잡고, 인코딩해서 `Assets/_Project/Resources/Howto/<id>.webm` 에 넣는다.

```bash
bash tools/guide/record.sh <출력 폴더> move end camera
```

- 에디터를 쓰므로 확인 담당 세션만 돌린다(verify-desk). 게임 뷰는 16:9 여야 한다(기본 1280x720). 아니면 그 영상은 FAIL
- 하는 일: `vu.sh play` → 영상마다 `HowtoRecorder.Record` eval 한 번 → `vu.sh stop` → `tools/guide/encode.sh` → 통과한 영상만 `Resources/Howto/` 에 복사 → 에디트 모드에서 import 확인(864x486, 프레임 수, 30 fps, 소리 없음)
- 출력 폴더에 영상마다 `<id>.txt`(보고), `<id>.webm`, `<id>-sheet.png`(고르게 8장 밑그림), `<id>.eval.txt`(eval 원문), 그리고 `import.txt`. 원본 프레임 `<id>.rgb`(프레임당 1.26 MB)는 인코딩 뒤 지운다
- 보고의 `FAIL` 줄이 하나라도 있으면 그 영상은 `Resources` 에 들어가지 않고 스크립트는 exit 1. 다시 돌려도 된다(덮어쓴다)

## 콘티

`Assets/_Project/Scripts/Editor/Storyboard.cs` 의 표 한 줄이 영상 하나다(id = 순간 id).

- 판: 장 id, 편성(없으면 그 장 기본), `StageConsole` 명령으로 미리 둔 수(`go; m 4 2,4; w 4` …), 시작 배속
- 박자(초): `Go`(커서가 목표로 미끄러짐, 부드럽게 가속·감속), `Press`(마우스 버튼), `Hold`(키, Input System 이름: `F`, `Digit3`, `LeftAlt`), `Wheel`(눈금 수, + 가 당기기). 최소 누름(마우스 0.4초, 키 0.5초)은 모델이 지킨다
- 목표: 칸 `Cell(열, 행)`, 유닛 `Unit(id)`, HUD 요소 `Ui(이름 또는 클래스)`, 화면 `Screen(x, y)`(왼쪽 위에서 비율). 픽셀은 녹화 중 그 프레임에 구한다. 커서는 미끄러진 뒤 화면 자리에 멈춰 있다(카메라가 돌아도 따라가지 않는다)
- 끝 조건: 영상이 더한 명령(`Orders`), 끝 배속(`speedAfter`), 카메라가 움직였다가 맞춤 시점으로 돌아왔는지(`cameraHome`). 안 맞으면 FAIL
- 끝 조건 셋을 더했다(#192 1차). `shown`: 이름(없으면 클래스)의 HUD 요소가 어느 한 프레임에라도 보였는지(`Corpse 3`, `Panel 9`, `head-mov`). `detail`: 유닛 상세 창이 열렸다가 끝에 닫혀 있는지. `idle`: 마지막 프레임에 적 차례 재생이 끝나 아군 턴인지(적 차례가 든 영상)
- 편성 줄은 `Ui("Roster <병종>")` 으로 가리킨다(편성 줄 요소 이름이 `Roster pspear` 꼴이다)
- 적 차례가 든 영상은 배속 2(`speed: 2f`)로 찍는다. 그때 `BattleView` 의 지연은 1배 초와 같다: 배너 0.5, 걸음 칸당 0.12, 타격 전조 0.2~0.3 + 닿은 뒤 0.2, 일어남 0.6, 관이 열림 0.6+0.7+카메라 1.3
- 시험: `StoryboardTests`(4~8.5초, 최소 누름, 커서가 튀지 않음, 클릭은 멈춘 커서에서, Core 로 판을 두고 클릭·끌기·Space·3·편성 줄을 재생하면 기대 명령이 나옴, 1차 13개 순간에 영상이 하나씩)

## 녹화기 (`Assets/_Project/Scripts/Editor/HowtoRecorder.cs`)

- 임시로 바꾸고 끝나면(실패해도) 되돌리는 것: 캠페인 저장 문자열, 저장 폴더(출력 폴더의 `saves-tmp`), `Time.captureFramerate`, `Application.targetFrameRate`, 언어(ko), `HowtoWindow.HasClip`(안내 창이 안 뜨게), 배속·HUD 크기(작게)·카메라 연출·흔들림 설정, 진짜 마우스·키보드(전투를 열기 전에 끄고 가상 장치. 다른 창에서 끄는 마우스도 게임 화면에 들어온다). 전투에서 메뉴로 나간 뒤 되돌린다
- 프레임 n 의 끝(`WaitForEndOfFrame`)에서 화면을 잡고(`ScreenCapture.CaptureScreenshotAsTexture`), GPU 에서 864x486 으로 줄여 원본 바이트를 파일에 붙인 뒤, n+1 의 입력과 덮개를 넣는다
- 덮개(5-1 4~7): 게임 커서와 같은 그림(`GameCursor.Make`, 화면 높이의 5%, 누르는 점이 가상 마우스 자리, ui-style.md 17), 클릭 고리, 왼쪽 가운데 마우스 그림(누른 버튼 `moon`)과 그 오른쪽 키 그림(네 구석은 게임이 쓴다, tutorial.md 5-1 6). 녹화 동안만 있는 UI Toolkit 문서라 화면 캡처에 함께 찍힌다. 마우스 그림은 `UI/Guide/*.svg` 모양을 Painter2D 로 다시 그린다(SVG 는 채움 색이 박혀 있고 아무것도 안 누른 모양이 없다)
- 보고: 프레임 수, 행 방향과 첫 프레임 대조, `udt`·`realMs`·`captureMs` 평균·최소·최대, 박자가 걸린 프레임과 픽셀, 명령, 배속, 카메라 값, `restored:` 줄. 재생이 바빠지고 끝나는 프레임마다 `busy f<n>`·`idle f<n>` 줄 (마지막 적 차례가 영상 안에 안 끝나면 얼마나 앞당길지 본다, #200 wake)

## 잰 값과 정한 것

- 192-1: `captureFramerate` 아래에서도 `unscaledDeltaTime` 은 실제 시간을 따른다. 카메라·배너·Fx 가 이 시계라서 녹화 프레임은 실제 33 ms 안에 끝나야 한다. 그래서 프레임 안에서 PNG 를 만들지 않고 `targetFrameRate` 도 30 으로 둔다. 보고의 `udt` 평균이 0.0333 에서 멀면 영상 속 카메라가 빨라진 것이다
- 192-4: 시작 연출이 끝난 뒤에도 카메라가 2초쯤 더 돌아오므로 녹화기는 판이 3초 동안 조용한 뒤에 0번 프레임을 잡는다. 재생을 켜고 처음 찍는 영상은 앞쪽 프레임 하나가 8.6초 멈췄으므로 버리는 프레임 5장을 먼저 돌린다. 그래도 어느 프레임이 실제 250 ms 를 넘으면 그 영상은 FAIL 이고, `record.sh` 가 같은 재생 안에서 그 영상을 한 번 더 찍는다(192-5: 멈춤은 재생을 켜고 처음 찍는 영상에서만 났고 버리는 프레임으로는 안 없어졌다. 첫 시도 보고는 `<id>.first-try.txt`)
- 비트레이트 1.2M: 192-1 프레임으로 인코딩해 프레임 60 을 원본과 견주면 PSNR 37.5 dB(2M 은 38.5 dB), 눈으로 차이 없음. 4.5초 영상이 656 KB
- 되풀이 끝(5-1 1): 마지막 프레임 18장(0.6초) + 마지막→첫 프레임 섞기 6장(0.2초). 인코딩 프레임 수 = 녹화 프레임 + 24
