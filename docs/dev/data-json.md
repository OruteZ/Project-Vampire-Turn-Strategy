# 게임 데이터 JSON (#172)

게임 수치·장 데이터의 원본은 `Assets/_Project/Data/GameData.json` 한 파일. 고치는 법은 docs/guides/data-editor.md, 누가 어디서 읽는지는 docs/dev/architecture.md 4절.

## 구조

- 읽기: `Core/GameDataJson.cs`. 작은 JSON 파서 + 리플렉션으로 Core 타입(`DataSet` 아래 모두)의 public 필드에 이름 그대로 넣는다. 생성자를 거치지 않는다(빠진 배열은 빈 배열, 빠진 숫자는 0). 모르는 칸·틀린 선택지 이름·문법 오류는 자리(행 또는 `.Stages[3].Enemies[2]`)와 함께 `FormatException`.
- 에디터·EditMode 시험의 `GameData.Loader` 는 파일을 디스크에서 바로 읽어 다시 임포트 없이 고친 값이 `GameData.Use(null)` 뒤에 보인다. py 도구(`doc.py`, `analyze.py`, `metrics.py`)도 이 파일을 읽는다.
- 모양 맞추기: `tools/data/dump.cs`(Unity `script eval --file`)가 지금 데이터(`GameData.Current`)를 정해진 줄 맞춤으로 다시 쓴다. 병종·강화는 한 줄에 하나(200자까지 한 줄), 지도는 한 행에 한 줄, 적·예시 편성은 기본값(`Arrive` 0, `Stance` Charge 등)을 뺀다.
