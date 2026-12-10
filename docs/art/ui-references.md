# UI 레퍼런스 — 달과 피

작품마다 가져오는 것만 적는다. 결론(수치·배치 규칙)은 `docs/art/ui-style.md` 15·16 과 각 절에 있다. 조사 기록은 #24(요소별)·#43(화면 배치).

| 작품 | 가져오는 것 | 쓰인 곳 |
|---|---|---|
| Desperados III | 지도 한 장이 바탕, 고른 지점은 지도 위 표식, 버튼은 아래 모서리에 작게. 글 대신 아이콘 + 툴팁. 가운데 UI 는 장 제목 띠 같은 순간만 | ui-style 14·16, stage-select |
| Civilization VI | 네 모서리만 쓴다. 고르면 오른쪽에 고정 폭 칸이 열리고 카메라가 고른 곳을 남은 가운데로. 모서리 하나에 묶음 하나. 원거리 공격 곡선 화살표(동작만) | ui-style 8-6·16, stage-select |
| Civilization VII (반면교사) | UI 크기는 화면 전체 한 비율로만, 글·칸을 따로 키우지 않는다. 지도 위 글은 바탕 칸 위에 | ui-style 15 |
| Baldur's Gate 3 | 전투 HUD 를 아래 가운데 한 덩어리로. 야영지는 메뉴가 아니라 3D 장소 | battle-hud, upgrade |
| 소녀전선 2 | 3D 가 가운데, 메뉴·수치는 가장자리. 재화는 쓰는 화면에만 | ui-style 16-5, upgrade |
| 파이어 엠블렘 인게이지·풍화설월 | 축소 모형 3D 세계 지도, 지점 표식 + 땅 위 길. 지도는 고르는 곳이지 걷는 곳이 아니다(정한 시점만) | campaign-map, stage-select |
| Unity CanvasScaler 문서 | Expand(기준 1920×1080 보다 작아지지 않음), 모서리 앵커 | ui-style 15-1 |
| Into the Breach | 체력은 칸(pip), 피해 미리 보기는 보드 위에서 잃을 칸 깜빡임 | ui-style 8-1·8-3 |
| Gloomhaven (디지털판) | 적 스펙을 아이콘 + 숫자 줄로. 이동 칸은 테두리만. 보스 체력은 머리 위 자기 자리에서, 틀만 크게 | ui-style 8-2·8-5, unit-detail |
| Darkest Dungeon | 게이지 하나가 화면 분위기를 바꾼다(보름달). 제목만 장식 글꼴, 수치는 굵은 읽기 글꼴 | ui-style 4·7 |
| Darkest Dungeon II | 장식 없이 글자 위계로 정리 | ui-style 4 |
| Frostpunk | 화면 위 가운데 원형 게이지 + 숫자 하나 | ui-style 7 |
| XCOM 2 | 머리 위 칸 체력 막대(진영 색), 행동은 아래 가운데 한 줄 + 단축키 | ui-style 8-1, battle-hud |
| The Banner Saga | 원정대가 지나온 길로 장을 고른다 | campaign-map |
| Diablo IV | 메뉴는 문장·장식을 크게 써도 된다(전투 밖) | ui-style 11 |

가져오지 않는다: 확률·명중률 표시, 위협 범위 상시 표시, 화면 위 긴 보스 막대, 그림 한 장 지도(Synty 3D 로 짓는다), 로비 인물·광고 띠, UI 크기 켜고 끄기.
