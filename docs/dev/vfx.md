# VFX 구현 기록

기획: docs/art/vfx.md. 주제 #161.

## 흡혈 (vfx.md 3 #1·#2)

- `Game/DrainFx.cs`: 표적 발밑 바닥에 눕힌 소용돌이 쿼드(지름 2.6, 회복은 3) + 바닥을 따라 표적 → 뱀파이어 피 줄기 쿼드(폭 0.6). 바닥에서 0.05 띄우고 앞뒤 0.15초 흐려진다. 세운 판은 유닛 모델이 뚫고 나와 바닥에 깐다(#161).
- 셰이더 큐는 `Transparent+20`: 격자 오버레이(`Overlay.shader`, `Transparent+10`)보다 나중에 그려야 칸 채움에 덮이지 않는다.
- `BattleView`: `Popup Drain` 다음 같은 표적의 `Hit` 에서 `DrainFx.Drain` (0.78 × Pace = 약 1.56초, 타격 대기 + 카메라 흡혈 멈춤), `Popup Feed` 에서 `DrainFx.Feed` (뱀파이어 소용돌이, 약 1초).
- 셰이더 `Resources/Shaders/`: `DrainVortex`(`_BAKED` 켜면 플립북 `Resources/Vfx/DrainVortex.png` 4×4 16장, 끄면 같은 함수를 실시간), `DrainStream`(흐르는 노이즈 띠, 실시간), 공용 `VfxNoise.hlsl`(노이즈·피 색 띠). 머티리얼은 실행 중 `Resources.Load` 로 만든다.
- 견주기(#161): 디버그 창 "VFX" > 흡혈 소용돌이 플립북(C) / 셰이더(D), 플레이 중 "흡혈 VFX 보기". 피 줄기는 두 판이 같다(구울 까닭이 없는 단순 노이즈).

## glsl-studies 플립북 굽기 (vfx.md 2 C)

1. `tools/vfx/shaders/<이름>.glsl` 에 glsl-studies 셰이더를 옮기고 바닥·배경을 빼 알파를 내보내게 고친다(`uResolution`, `uTime` 만 받는다). 파일 머리에 출처·라이선스.
2. 메인 트리 `.claude/launch.json` 의 `vfx-bake`(`py -I tools/vfx/serve.py --out <폴더>`, 포트 8766)를 브라우저 창으로 띄운다. launch.json 은 메인 트리 것만 읽히고 git 에 없다(경로는 작업 트리 절대경로).
3. `http://localhost:8766/bake.html?src=shaders/<이름>.glsl&out=<이름>.png&frames=16&cols=4&size=256&loop=3` 을 연다. 화면 맨 위에 `saved <경로>` 가 뜨면 끝.
4. 임포트 설정: 밉맵 끔, Clamp (칸 경계 번짐 방지).
- 고지: 옮긴 코드는 `tools/vfx/THIRD_PARTY_NOTICES.md` 에 glsl-studies MIT 와 그 셰이더가 쓴 조각의 고지를 둔다.
- 함정: 2D 캔버스를 거쳐 PNG 로 저장하므로 알파가 아주 낮은 픽셀은 색이 조금 뭉개진다. 지금 소용돌이는 가장자리가 또렷해 문제없다.
