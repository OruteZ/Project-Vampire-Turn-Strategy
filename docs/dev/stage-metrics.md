# 스테이지 재미·성취 정량 지표 리서치 (#162)

> 목적: 장의 재미·성취를 숫자로 재는 측정기를 만들기 전에, 어떤 지표가 중요한지와 지금 도구(`tools/stage`)로 잴 수 있는지를 정한다. 2026-12-01 조사. 측정기 구현은 사용자가 지표를 고른 뒤.

## 1. 문헌이 말하는 것

1. **사람 선호와 맞춰 본 지표만 믿을 수 있다.** Browne 은 보드게임 79개에 지표 57개를 자가 대국으로 재고 사람의 선호 순위와 견줘 16~17개만 남겼다. 가장 무거운 여섯은 결과의 불확실성(+), 선두 바뀜 횟수(−), 좋은 수의 지속성(+), 결정타(killer move), 끝까지 가는 비율, 길이였다. 논문의 요약은 "결과가 끝까지 안 정해지고, 알맞은 길이에 끝나고, 좋은 수의 효과가 남는 안정된 게임" 이다. 규칙만 보고 재는 정적 지표는 따로 쓰면 예측을 거의 못 했고, 플레이에서 나오는 지표가 잘 맞았다 [1].
2. **아슬아슬한 승부가 낙승보다 재미있다.** 크게 이기면 유능감은 가장 높지만 재미는 근소한 승부 쪽이 높았고, 그 효과를 긴장(서스펜스)이 매개했다 [2]. 체스 실험에서도 접전이 더 즐거웠다 [3].
3. **긴장과 놀람은 식이 있다.** 긴장 = 다음 시점 승리 확률의 분산(앞으로 크게 갈릴 수 있음), 놀람 = 이번 시점에 승리 확률이 실제로 움직인 크기 [4]. 턴별 승리 확률 곡선만 있으면 둘 다 나온다.
4. **AI 플레이로 사람 난이도를 예측할 수 있다.** 168개 레벨·9만 5천 명 자료에서 AI 통과율이 사람 통과율과 순위 상관 0.80 이었다. 남은 수 같은 여유 지표는 AI 의 잘 둔 상위 5~15% 판만 볼 때 더 잘 맞았다 [5]. 통과율과 이탈은 "못 깨고 떠난 사람" 으로 세면 −0.59 로 묶였다 [6]. 난이도는 "깰 때까지 시도 수" 로 재는 것이 표준이고, 사람 자료와 시뮬레이션을 섞은 모델이 가장 정확했다 [7].
5. **깊이는 실력 사다리로 잰다.** 계산을 더 쓰는 플레이어가 덜 쓰는 플레이어를 이기는 단계가 몇 단인가 [8]. 봇의 능력을 일부러 묶어(탐색 깊이, 특정 선택지 금지) 승률이 얼마나 떨어지는지로 그 요소의 값어치를 잰다 [9]. (8·9 는 초록·발표 자료만 확인했다.)
6. **성향이 다른 봇을 돌린다.** 효용 함수만 다른 봇(전투형·탐험형·빨리 끝내기형)으로 같은 레벨을 돌려 플레이 방식별로 평가한다 [10]. 사람 없이 규칙에서 뽑는 히트맵도 같은 계열이다 [11].
7. **정적 지형 수치는 약하다.** 소코반에서 해법 길이는 사람 풀이 시간과 상관 0.47 에 그쳤다 [12]. 1번의 Browne 결과와 같은 방향이다.

## 2. 우리 게임에 옮긴 지표

무작위가 없는 1인용 전술 게임이라 "상대와의 균형" 지표는 빼고, 한 장을 여러 편성·여러 실력의 봇으로 돌린 판에서 뽑는다. 중요도는 문헌 근거의 세기와 docs/design 과의 거리로 매겼다.

| 순위 | 지표 | 재는 것 | 뿌리 | 문헌 | 지금 도구 |
|---|---|---|---|---|---|
| 1 | **승률 띠와 아슬함** | 승률, 이긴 판 가운데 아슬아슬했던 판의 비율(가장 낮았던 승리 확률, 남은 인구) | 성취: 난이도 체감 | 2·3·5 | 승률·손실·턴은 있음(`sp mc`, `tension.py`). 아슬함 없음 |
| 2 | **결정의 무게** | 턴마다 봇이 뽑아 본 수백 가지 수의 점수 퍼짐(가장 좋은 수 − 중간 수). 퍼짐이 큰 턴의 비율, 좋은 수가 하나뿐인 턴(결정타), 아무거나 둬도 같은 턴 | 재미: combat.md "거의 모든 턴에 깊은 생각" | 1 (결정타) | 봇이 이미 턴마다 100~200수를 채점한다. 버리는 값을 적기만 하면 됨. 지금 `idle` 은 "안 싸운 턴" 만 셈 |
| 3 | **뒷정리 꼬리** | 승리 확률이 0.9 를 넘어 굳은 뒤 남은 턴 / 전체 턴 | 재미: 긴장의 흐름 | 1 (불확실성, 길이) | 없음. 턴별 승리 확률이 필요(아래 3절) |
| 4 | **긴장 곡선** | 턴별 승리 확률의 모양: 불확실성(끝까지 0.5 근처에 머문 정도), 고비 위치(가장 크게 움직인 턴이 판의 몇 % 지점인가), 역전(0.3 아래로 갔다가 이긴 판) | 재미: 국면, 긴장 | 1·4 | 없음 |
| 5 | **실력 사다리** | 봇 세기별 승률: 단순 봇 → 한 수 앞 10수 → 50 → 200. 기울기가 없으면 "받은 승리", 맨 위만 이기면 "벽" | 성취: 해낸 느낌 | 8·9 | 있음(`sp bot`, `SP_SAMPLES`). 표로 묶기만 |
| 6 | **편성의 보람** | 편성별 승률의 퍼짐, 이길 수 있는 편성 수, 최고 편성 − 중간 편성, 새로 열린 병종을 넣은 판 − 뺀 판 | overview.md 핵심 경험 | 9 | 거의 있음(`loop.sh`, `analyze.py`, `tut.sh`). 장별 요약 숫자 하나로 |
| 7 | **퇴화 전략** | 성향 봇 승률: 버티기(배치 구역에서 안 나감), 안 잡기, 돌진. 버티기가 정상 봇만큼 이기면 경고 | 재미: 싸울 까닭 | 10 | 없음. 봇 점수식에 성향 가중치 |
| 8 | **판 사용** | 아군이 밟은 칸 비율, 한 번도 안 싸운 적·안 열린 문·안 쓴 횃불 | map.md 방·광원 | 11 | 없음. 판마다 칸 기록 |
| 9 | **물림의 무게** | 흡혈·변이·보름달이 일어난 판 비율과 그 판의 승률 차 | overview.md 정체성 | — | 있음(`firstSpawn`, `drained`, `tension.py`) |
| 10 | **사람 기록** | 턴별 생각 시간, 다시 시작·무르기 횟수, 그만둔 턴, 깰 때까지 시도 수 | 전부의 정답지 | 5·6·7 | 생각 시간은 있음(`PlayLog`). 나머지 없음 |

뺀 것: 길목 수·방 수 같은 정적 지형 수치(문헌 1·7), 선두 바뀜 횟수(상대가 대칭이 아니라 뜻이 약하다. 긴장 곡선의 역전으로 대신).

6장 리뷰(docs/content/stage-reviews/s6.md)가 글로 짚은 흠이 지표로는 이렇게 잡힌다: "뒷부분이 걷기" = 3, "왼쪽 골목·횃불을 안 씀" = 8, "안 잡는 쪽이 낫다" = 7, "둘째 판 12턴 무손실" = 1. 6장 실력 사다리를 예시 편성으로 4판씩 재 보니 단순 봇은 3턴에 지고, 10수 봇 0/4, 100수 봇 1/4 였다(리뷰어는 제 편성으로 2/2).

## 3. 재는 값과 한계

- **턴별 승리 확률**(3·4·1 의 아슬함)이 새로 필요한 유일한 큰 재료다. 판의 매 턴에서 봇으로 끝까지 여러 번 돌려 이긴 비율로 구한다. 지금 속도는 100수 봇 한 판에 4~5초라, 한 판(15턴) × 턴마다 8번이면 5분쯤, 장마다 20판이면 한 장에 1~2시간(여러 프로세스로 나누면 줄어든다). 싼 대용으로 봇 점수(`Mc.Score`)를 그대로 곡선으로 쓸 수 있지만 점수식이 손으로 짠 것이라 먼저 승리 확률과 맞는지 봐야 한다.
- **결정의 무게**(2)는 추가 비용이 없다. 다만 봇이 뽑는 수가 무작위 순서라, 사람이라면 안 둘 수가 많이 섞인다. 상위 절반 안에서만 퍼짐을 보는 식으로 다듬어야 한다.
- **봇은 사람이 아니다.** 한 수 앞 봇은 두 턴 계획을 못 세운다(6장: 봇 1/4, 리뷰어 2/2). 문헌 4대로 승률 같은 평균은 모든 판에서, 여유·아슬함은 잘 둔 상위 판에서 본다.
- **맞춰 보기 전에는 가설이다.** 문헌 1의 방법 그대로, 사용자가 장을 해 본 뒤 매긴 재미·성취 점수(또는 "둘 중 어느 장이 더 재미있었나")와 20장의 지표 순위를 견줘 안 맞는 지표는 버린다. 리뷰어 에이전트 점수는 사람 점수가 모이기 전의 싼 대용이다. 장이 20개뿐이라 상관은 거칠게만 나온다.

## 4. 권하는 첫 묶음

1. 결정의 무게(2)와 실력 사다리(5): 지금 봇에서 값만 꺼내면 되고, "고민"과 "성취"를 하나씩 맡는다.
2. 턴별 승리 확률을 붙여 뒷정리 꼬리(3)·아슬함(1)·고비 위치(4).
3. 판 사용(8), 퇴화 전략(7).
4. 편성의 보람(6)·물림의 무게(9)는 있는 표를 장별 한 줄 요약으로 묶기.
5. 사람 기록(10)은 플레이 기록에 다시 시작·무르기 횟수를 더하고, 20장 점수를 받아 3절의 맞춰 보기에 쓴다.

출력은 장마다 한 줄(지표 열)인 표 하나와, 띠를 벗어난 칸의 표시.

## 출처

1. Browne, Maire. Evolutionary Game Design. IEEE TCIAIG 2(1), 2010. https://eprints.qut.edu.au/31909/ (원문 확인)
2. Abuhamdeh, Csikszentmihalyi, Jalal. Enjoying the possibility of defeat: Outcome uncertainty, suspense, and intrinsic motivation. Motivation and Emotion 39(1), 2015. https://scholar.usuhs.edu/en/publications/enjoying-the-possibility-of-defeat-outcome-uncertainty-suspense-a/ (초록)
3. Abuhamdeh, Csikszentmihalyi. The Importance of Challenge for the Enjoyment of Intrinsically Motivated, Goal-Directed Activities. PSPB 38(3), 2012. https://scholar.usuhs.edu/en/publications/the-importance-of-challenge-for-the-enjoyment-of-intrinsically-mo/ (초록)
4. Ely, Frankel, Kamenica. Suspense and Surprise. Journal of Political Economy, 2015. https://ideas.repec.org/h/wsi/wschap/9789819802982_0008.html (요약)
5. Roohi 외. Predicting Game Engagement and Difficulty Using AI Players. CHI PLAY 2021. https://arxiv.org/abs/2107.12061 (본문)
6. Roohi 외. Predicting Game Difficulty and Churn Without Players. CHI PLAY 2020. https://arxiv.org/abs/2008.12937 (본문)
7. Kristensen, Burelli. Difficulty Modelling in Mobile Puzzle Games. 2024. https://arxiv.org/abs/2401.17436 (초록)
8. Lantz, Isaksen, Jaffe, Nealen, Togelius. Depth in Strategic Games. AAAI Workshop 2017. https://researchr.org/publication/LantzIJNT17 (서지·발표 자료만)
9. Jaffe 외. Evaluating Competitive Game Balance with Restricted Play. AIIDE 2012. https://ojs.aaai.org/index.php/AIIDE/article/view/12513 (초록만)
10. Holmgård, Green, Liapis, Togelius. Automated Playtesting with Procedural Personas through MCTS with Evolved Heuristics. 2018. https://arxiv.org/abs/1802.06881 (초록)
11. Nelson. Game Metrics Without Players: Strategies for Understanding Game Artifacts. 2011. https://www.kmjn.org/publications/Metrics_IDP11.pdf (요약)
12. Bento 외. Procedural Generation of Initial States of Sokoban (Jarušek·Pelánek 의 결과 인용). 2019. https://arxiv.org/abs/1907.02548 (요약)
