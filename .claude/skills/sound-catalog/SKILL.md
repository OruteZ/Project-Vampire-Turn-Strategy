---
name: sound-catalog
description: Find, compare or pick sounds through the measured sound catalog (tools/audio/sounds.tsv + tags.tsv, made by tools/audio/scan.py) instead of browsing pack folders or guessing from file names. Use whenever a task searches the sound packs, picks or replaces a clip for a SoundCatalog/UnitLook cue, proposes sound candidates, checks why a sound is late/harsh/quiet, or adds a sound pack.
---

# 사운드 카탈로그로 찾기

사용자 결정 2026-12-08 (#176): 사운드를 찾을 때는 항상 이 카탈로그를 먼저 본다. 칸 뜻·경고 기준·함정은 `docs/areas/audio.md` 의 "맡길 때".

- 측정표 `tools/audio/sounds.tsv`: 파일마다 한 줄. `path guid pack folder dur_s lead_ms attack_ms tail_ms lufs centroid_hz` 대역 몫 7칸(`sub`~`air`) `above_cut role bright used used_vol eff_lufs warn`
- 태그표 `tools/audio/tags.tsv`: `guid path material action intensity by`. `by` 가 `사람` 인 줄은 손으로 고친 것
- 둘 다 UTF-8(BOM)·탭 구분이다. guid 로 잇는다

## 순서

1. 카탈로그가 최신인지 본다. `Assets/_Project/Audio/Packs`·`Edited` 의 wav 수와 측정표 줄 수가 다르거나 팩·SoundCatalog·UnitLook 이 바뀌었으면 `py tools/audio/scan.py`(약 50초)를 돌리고 TSV 를 같이 커밋한다
2. 폴더를 뒤지거나 파일 이름으로 짐작하지 않는다. 표를 걸러 후보를 고른다:
   ```bash
   py -X utf8 -c "
   import csv
   rd=lambda f: csv.DictReader(open(f,encoding='utf-8-sig'),delimiter='\t')
   tag={r['guid']:r for r in rd('tools/audio/tags.tsv')}
   rows=[r|tag[r['guid']] for r in rd('tools/audio/sounds.tsv')]
   hit=[r for r in rows if r['action']=='타격' and not r['warn'] and float(r['above_cut'] or 1)<0.3 and float(r['dur_s'])<0.6]
   for r in sorted(hit,key=lambda r:float(r['lead_ms']))[:10]: print(r['path'],r['lead_ms'],r['lufs'],r['material'],r['role'])"
   ```
3. 고를 때 보는 칸
   - 효과음(UI·전투·유닛)은 `effectsCutoffHz`(4 kHz) 저역 통과를 지난다. `above_cut` 이 크면 게임에서 거의 안 들린다
   - 바로 나야 하는 소리(맞음·공격·클릭)는 `lead_ms` 가 작은 것. `warn` 에 `앞 무음`·`빈 파일` 이 있으면 뺀다
   - 크기는 `lufs`(쓰는 소리는 볼륨을 곱한 `eff_lufs`)로 비교한다. 피크로 비교하지 않는다
   - 지금 쓰는 소리는 `used` 칸(`SoundCatalog.<칸>`, `<유닛>.<칸>`)에 있다. 같은 순간에 날 소리와 `role`·대역이 겹치지 않게
   - 태그는 이름 낱말 추정이라 비어 있거나 틀릴 수 있다(UI SFX Mega Pack 은 재질이 거의 비어 있다). 태그로 못 찾으면 `path`·`folder` 검색과 측정값으로 거른다
4. 하나가 쨍하거나 울리면 `py tools/audio/scan.py --diagnose <wav>` 로 공진 봉우리와 스펙트럼 그림을 본다
5. 후보는 사용자가 들어 보고 고른다(퀄리티 판단). 보고에 경로·칸 값을 적고, 찾아보기 페이지(메인 트리 `docs/_temp/sound-meta-176/browse.html`, scan.py 가 만듦)에서 이름 검색으로 들어 볼 수 있다고 알린다
6. 후보를 쓰기로 했거나 태그가 틀린 것을 알았으면 `tags.tsv` 그 줄을 고치고 `by` 를 `사람` 으로 바꿔 커밋한다

## 하지 않는 것

- 원본 팩 파일을 고치지 않는다. 손볼 것은 `Audio/Edited` 에 복사본으로 (기획안 7-3)
- 한 칸에 여러 클립·피치 흔들기를 넣지 않는다 (한 상황 = 한 소리)
- Unity 에셋 라벨에 메타데이터를 적지 않는다 (기획안 7-1)
