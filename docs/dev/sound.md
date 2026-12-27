# 사운드 구현 기록

기획서: docs/audio/sounds.md. 코드: `Assets/_Project/Scripts/Game/Audio/`.

## 구조

| 파일 | 하는 일 |
|---|---|
| `SoundCatalog.cs` | `Cue` (클립 하나 + 볼륨. 한 상황 = 한 소리, sounds.md 1), `UnitSounds` (공격·맞음·파열음·죽음·걸음), `SoundCatalog` (기획서 표의 칸 = 필드 하나) |
| `Sound.cs` | 재생기. 효과음은 UI·전투·유닛 소스 셋의 PlayOneShot (UI 칸 7개면 UI, 나머지 `Play(s => …)` 는 전투, `Play(UnitSounds, …)` 는 유닛), 음악·환경음은 루프 소스 둘 (0.25 초 줄이고 0.25 초 키움), 화로는 그 칸에 3D 루프 소스 |
| `Mixer.mixer` | `Assets/_Project/Audio/`. Master › Music · Ambience · SFX › UI · Battle · Units. 소스마다 `SoundCatalog.groups` 의 그룹으로 나간다 |
| `BattleSounds.cs` | 전투 이벤트 → 칸. 배너·팝업은 Core 의 `BannerKind`·`PopupKind` enum 으로 가른다 |
| `UiSound.cs` | 버튼 올림·누름 (UI Toolkit `VisualElement`, `.disabled` 면 거부음). 버튼 만드는 함수(`ToolkitKit.Click`)가 부른다 |

- 칸은 **필드로 고른다**: `Sound.Play(s => s.click)`. 문자열 키·이름 찾기가 없어서 칸 이름을 바꾸거나 지우면 컴파일 오류로 드러난다.
- 카탈로그 위치: `Assets/_Project/Audio/SoundCatalog.asset`, `ArtCatalog.sound` 에 걸려 있다. 각 화면 Flow 가 `Sound.Use(art.sound)` 를 부른다 (씬에 새 참조를 걸지 않는다).
- 유닛 소리: `UnitLook.sounds` (모습마다). 빈 칸은 `SoundCatalog.unitDefault`. 스폰은 `SoundCatalog.spawn`. BattleView 가 동작 바로 옆에서 부른다 (소리 = 동작 시점). 공격자가 있는 타격은 `BattleView.Swing` 이 닿는 순간보다 `Sound.BurstDelay` 만큼 먼저 세 층을 부른다.
- 층: 맞을 때(`BattleEventKind.Hit`) 공격·파열음(`impact`)·맞음 세 칸을 유닛 소스로 PlayOneShot 하되, 칸마다 `SoundCatalog.hitLayback` 의 ms 만큼 늦춘다(`Sound.Play(own, pick, delayMs)`, 소리 호스트의 코루틴·실제 시간이라 배속과 무관, 한 프레임만큼 어긋날 수 있다). 값은 재생 때마다 카탈로그에서 읽어 플레이 중에 바꿔 들어 볼 수 있다. 칸마다 따로 기본 줄로 물러나서, 모습이 맞음만 갖고 파열음을 비우면 기본 파열음이 깔린다.
- 전투 음악(`SoundCatalog.battle`, `BarMusic`)은 `Sound` 호스트의 소스 둘(믹서 Music)에 잔잔·급함을 걸어 `PlayScheduled` 로 같은 DSP 시각에 함께 루프한다. `Sound.Mood` 는 `Sound.NextBar` 마디선에 `fadeBeats` 박 등전력 크로스페이드를 예약하고, 볼륨은 매 프레임 DSP 시각으로 계산한다. 분위기 규칙은 `BattleSounds.Mood` 한 곳, `BattleFlow` 가 재생된 이벤트(죽음 +1 은 `BattleLight.Played` 를 같이 씀, `Woke`)와 재생이 끝난 뒤 모델로 부른다. 전환마다 `[Music] mood … bar= at= late_ms=` 한 줄(개발 빌드·에디터만). `Sound.Music(…)` 다른 곡이나 null 이면 두 소스도 함께 줄어든다.
- 카탈로그가 없거나 칸이 비면 소리 없이 지나간다.
- 음량 설정(settings.md 7-3)은 믹서의 노출 볼륨 `MusicVolume`·`AmbienceVolume`·`SfxVolume` 을 `Sound.Relevel` 이 dB(`20·log10`, 끔 -80)로 바꾼다. 효과음 줄이 AmbienceVolume·SfxVolume 둘을 맡는다. `Cue.volume` 은 소스에 그대로, 설정은 믹서에서만 곱해진다. 노출 볼륨만 이름(문자열)으로 부른다 (`AudioMixer.SetFloat` 이 이름만 받는다, `SoundTests` 가 이름을 지킨다).
- 효과음 소스 셋(UI·전투·유닛)은 `Sound/Effects` 자식 오브젝트에 있고 거기 `AudioLowPassFilter` 가 붙는다 (필터는 같은 오브젝트의 소스 전부를 거르므로 음악·환경음과 오브젝트를 나눴다). 차단 주파수는 `SoundCatalog.effectsCutoffHz` 를 매 프레임 읽는다.
- 함정: 믹서가 한 프레임 돌기 전의 `SetFloat` 은 버려진다. 그래서 `Sound` 의 호스트가 `Start` 에서 한 번 더 맞춘다.
- 믹서 에셋은 공개 API 가 없어 에디터 내부 `AudioMixerController` 를 리플렉션으로 불러 만들었다. 그룹을 더하려면 Unity 의 Audio Mixer 창에서 고치고 `MixerGroups` 에 칸을 더한다.

## 새 사운드 더하기

1. docs/audio/sounds.md 표에 줄을 더한다.
2. 전역 사운드: `SoundCatalog` 에 `Cue` 필드 하나 → 재생 자리에서 `Sound.Play(s => s.<필드>)`.
   - 전투 이벤트로 나는 소리는 `BattleSounds.Of` 의 switch 에 한 줄. 새 배너·팝업 종류는 Core 의 enum 에 더한다 (`SoundTests` 가 매핑을 확인).
3. 유닛마다 다른 소리: `UnitSounds` 에 필드 → BattleView 의 그 동작 옆에서 `Sound.Play(view.Sounds, s => s.<필드>)`.
4. 새 버튼 함수: 버튼을 만든 뒤 `UiSound.Add(button)`.

## 믹싱

기준은 docs/audio/sounds.md 7.

1. `py tools/audio/mix.py` — 쓰는 칸마다(SoundCatalog·UnitLook, 코드에서 지운 칸은 뺀다) 들리는 대로(효과음은 `AudioLowPassFilter` 를 Q 1 의 2극 저역 통과로 흉내) 크기·피크·2–5 kHz 몫·앞 무음을 재고, 목표에 맞는 볼륨을 낸다. 맞을 때 층은 모습마다 공격·파열음·맞음을 레이백대로 겹쳐 잰다. 믹서 페이지(기본 `docs/_temp/sound-201/index.html`, `--out <폴더>`)와 거른 사본(`heard/`)을 만든다. 브라우저는 file:// 소리를 WebAudio 로 거를 수 없어서 사본을 미리 거른다.
2. 페이지에서 칸마다 막대로 듣고 고친다(▶ 막대 값, ▷ 지금 값, 배경 음악을 깔고 들을 수 있다). "TSV 복사" 를 `tools/audio/mix.tsv` 에 붙인다. 제안값 그대로면 `py tools/audio/mix.py --write`.
3. 에디터 VampireSpawn › 도구 모음 › 사운드 › "mix.tsv 볼륨 넣기" (`SoundMix.Apply`) 가 `asset · property · volume` 줄을 SerializedObject 로 넣고 저장한다. 그 뒤 `py tools/audio/scan.py` 로 측정표의 `used_vol` 을 맞춘다.

## 검증

- `SoundTests` (EditMode): 이벤트 → 칸 매핑, 배너·팝업 style 이 enum 도입 전과 같음, 칸은 클립 하나만 갖고 늘 그 소리를 낸다, 카탈로그 믹서가 그룹 다섯·노출 볼륨 셋을 갖고 dB 바꾸기가 맞다, 전투 분위기 표(달 0~4 × 깸), 다음 마디선 계산.
- 소리는 사람이 듣고 확인한다 (이슈 #105 `## 확인`).
