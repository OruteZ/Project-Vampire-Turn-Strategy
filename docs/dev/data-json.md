# 게임 데이터 JSON (#172)

2026-12-02 게임 수치·장 데이터의 원본을 ScriptableObject 에셋(`Rules.asset`, `Units/*.asset`, `Enemies/*.asset`, `Stages/*.asset`)에서 JSON 한 파일 `Assets/_Project/Data/GameData.json` 으로 옮겼다. 고치는 법은 docs/guides/data-editor.md.

## 구조

- 읽기: `Core/GameDataJson.cs`. 작은 JSON 파서 + 리플렉션으로 Core 타입(`DataSet` 아래 모두)의 public 필드에 이름 그대로 넣는다. 생성자를 거치지 않는다(빠진 배열은 빈 배열, 빠진 숫자는 0). 모르는 칸·틀린 선택지 이름·문법 오류는 자리(행 또는 `.Stages[3].Enemies[2]`)와 함께 `FormatException`.
- 게임: 씬의 `BattleFlow`·`CampFlow`·`MenuFlow` → `Data/GameData.asset`(`GameDataAsset`, 필드 `json` 하나) → `GameData.json` TextAsset. `App.UseData` 가 읽고 검사한다.
- 에디터·EditMode 시험: `Editor/DataAssetsBuilder` 가 `GameData.Loader` 로 파일을 디스크에서 바로 읽는다(다시 임포트 없이 고친 값이 `GameData.Use(null)` 뒤에 보인다).
- 봇 도구: `tools/stage/sp` 가 같은 파일을 같은 `GameDataJson` 으로 읽는다(`SP_DATA` 로 다른 파일). 예전의 내보내기(`tools/stage/export.cs` → `data.json`)·넣기(`import.py`) 단계와 `Reflect.cs` 는 지웠다. py 도구(`doc.py`, `analyze.py`, `metrics.py`)도 이 파일을 읽는다.
- 모양 맞추기: `tools/data/dump.cs`(Unity `script eval --file`)가 지금 데이터(`GameData.Current`)를 정해진 줄 맞춤으로 다시 쓴다. 병종·강화는 한 줄에 하나(200자까지 한 줄), 지도는 한 행에 한 줄, 적·예시 편성은 기본값(`Arrive` 0, `Stance` Charge 등)을 뺀다.
- 지운 것: 데이터 SO 클래스(`RulesData`, `UnitTypeData`, `EnemyData`, `StageData`)와 에셋, 게임 데이터 편집기 창(`GameDataWindow`, 지도 칠하기·문장 칸 `SourceText`). 지도는 JSON 의 글자 행을 고치고, 문장은 Localization Tables 창에서 고친다. 모습 참조(UnitLook, ArtCatalog)는 SO 그대로다.

## 옮길 때 값 확인

- `GameData.json` 은 옮기기 직전 에셋에서 `dump.cs` 로 썼다.
- 견주기: 옛 에셋으로 만든 `DataSet` 과 JSON 으로 읽은 `DataSet` 을 모든 필드(리플렉션)로 펼쳐 문자열로 견줘 같았다. 옛 `tools/stage/data.json` 을 옛 `Reflect` 로 읽은 것과도 같았다.

## 다른 브랜치가 dev 를 받을 때

옮긴 커밋(M)은 데이터 SO 와 `.asset` 을 지운다. M 전에 갈라진 브랜치가 장·병종 `.asset` 을 고쳤다면 dev 를 받을 때 "modify/delete" 충돌이 난다. 그 브랜치의 데이터 변경을 JSON 으로 옮긴다.

```bash
M=$(git log origin/dev --diff-filter=A --format=%H -1 -- Assets/_Project/Data/GameData.json)   # 옮긴 커밋
git diff $(git merge-base HEAD $M)..HEAD --stat -- Assets/_Project/Data                        # 이 브랜치가 고친 데이터 에셋
```

**고친 값이 몇 개뿐이면 (손으로):**
1. `git merge origin/dev`. 충돌 난 데이터 `.asset`·SO `.cs` 는 지운다(`git rm <파일>`).
2. `git diff $(git merge-base HEAD^1 $M)..HEAD^1 -- Assets/_Project/Data` 로 이 브랜치가 바꾼 값을 보고 `GameData.json` 의 같은 자리에 넣는다. 이름은 첫 글자만 대문자로: `hp`→`Hp`, `reward`→`Reward`, `map`→`Map`, `enemies`→`Enemies`(`kind/col/row/arrive/wave/stance/alert/group` → `Kind/Col/Row/...`), `sample`→`Sample`. 다른 이름: `bonusType/bonusValue/bonusGold` → `Bonus.Type/Value/Gold`, `bossHp…bossHeal` → `Boss.Hp…Heal`, `escortHp/Def/Mov/At` → `Escort.Hp/Def/Mov/Start`, `spots` → `Spots`, 병종 `upgrades` → 맨 위 `Upgrades` 목록(`Unit` 칸에 병종 key), `skills`·`ability`·`tier`·`goal`·`stance` 는 YAML 의 숫자 대신 이름(`Core/GameDataTypes.cs` enum 순서).
3. `tools/stage/sp validate` 가 valid, EditMode `GameDataAssetTests` 통과.

**고친 것이 많으면 (지도·새 장 등, 그 브랜치의 에디터가 필요):**
1. `git merge $M^1` — 옮기기 바로 전 dev 까지만 받는다(평소처럼 `.asset` 충돌을 푼다).
2. 그 트리의 에디터에서 `git show $M:tools/data/dump.cs > Temp/dump.cs` 뒤 `unity command --project-path <트리> script eval --file Temp/dump.cs`. 옛 에셋(이 브랜치 값 + 옮기기 전 dev 값)이 `Assets/_Project/Data/GameData.json` 으로 써진다. 그 파일을 `Temp/GameData.mine.json` 으로 옮기고 생긴 `.meta` 는 지운다.
3. `git merge $M`. 충돌 난 데이터 `.asset`·SO `.cs` 는 `git rm`. 그다음 `cp Temp/GameData.mine.json Assets/_Project/Data/GameData.json` (M 의 JSON 과 이 브랜치 변경만 다르다), `sp validate` 뒤 merge 커밋.
4. `git merge origin/dev` 로 나머지. 이제 JSON 은 글자 줄 단위로 합쳐진다.

`tools/data/dump.cs` 는 옛 에셋 방식 브랜치에서도 돈다(`GameData.Current` 와 리플렉션만 쓴다). 2026-12-02 에 옛 에셋을 고치던 브랜치: #158(장 보상), #160(밸런스), #165(맵 대개편), #159(병종).
