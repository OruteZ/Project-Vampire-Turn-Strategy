# lab.py <tag>... [--json file]: reads scratch/<tag>.tsv written by lab.sh and prints stage difficulty by upgrades owned, and what each upgrade is worth.
#   Stage: win rate of the same formations with no upgrades / those a player could have bought by then / with every bonus gold too.
#     good quarter: the best quarter of the formations, picked by their "clear" games and scored on "again" (the same upgrades, another bot seed), so luck does not pick them.
#   Upgrade: from the "half" games (each upgrade by a coin toss) minus the same formation's game without upgrades, least squares over all upgrades at once.
#     left = population alive at the end, 0 for a loss. It still moves on stages the bot always wins, where the win rate cannot.
import sys, os, json, collections
import numpy as np
T = os.path.dirname(os.path.abspath(__file__))
sys.stdout.reconfigure(encoding='utf8')
args = sys.argv[1:]
out = args.pop(args.index('--json') + 1) if '--json' in args else None
args = [a for a in args if a != '--json']
d = json.load(open(os.path.join(T, '..', '..', 'Assets', '_Project', 'Data', 'GameData.json'), encoding='utf8'))
UPS = {u['Id']: u for u in d['Upgrades']}
ARMS = ('none', 'clear', 'bonus')

builds = collections.defaultdict(dict)  # (stage, tag, build) -> arm -> row
for tag in args:
    for l in open(os.path.join(T, 'scratch', tag + '.tsv'), encoding='utf8'):
        c = l.rstrip('\r\n').split('\t')
        if len(c) < 13: continue
        builds[c[0], tag, c[1]][c[2]] = dict(team=c[3], ups=[x for x in c[4].split(',') if x], won=int(c[6]), left=float(c[7]), turns=int(c[9]), drained=int(c[10]))
builds = {k: v for k, v in builds.items() if len(v) == 5}
stages = sorted({k[0] for k in builds}, key=lambda s: int(s[1:]))
mean = lambda xs: float(np.mean(xs)) if len(xs) else float('nan')
err = lambda xs: float(np.std(xs) / max(1, len(xs)) ** 0.5)  # standard error

def fit(rows, y):
    """Least squares without intercept: with no upgrades both games are the same game. Returns {id: (effect, standard error, games with it)}."""
    ids = sorted({u for r in rows for u in r['half']['ups']}, key=list(UPS).index)
    X = np.array([[u in r['half']['ups'] for u in ids] for r in rows], float)
    Y = np.array([r['half'][y] - r['none'][y] for r in rows], float)
    inv = np.linalg.pinv(X.T @ X)
    b = inv @ X.T @ Y
    e = Y - X @ b
    se = np.sqrt(np.diag(inv @ (X.T * e ** 2) @ X @ inv))  # each game its own spread: a stage always won or lost has none
    return {u: (float(b[i]), float(se[i]), int(X[:, i].sum())) for i, u in enumerate(ids)}

res = dict(games=5 * len(builds), stages=[], upgrades=[])
print(f'games {res["games"]}, formations {len(builds)}\n')
print('| 장 | 편성 수 | 승률: 강화 없음 | 클리어 금화만큼 | 추가 목표 금화까지 | 오차(±) | 좋은 편성 1/4 | 남은 인구: 없음 | 클리어 | 추가 목표 | 이긴 턴 |\n' + '|---' * 11 + '|')
for s in stages:
    rs = [v for k, v in builds.items() if k[0] == s]
    top = sorted(rs, key=lambda r: -r['clear']['left'])[:max(1, len(rs) // 4)]
    r = dict(id=s, n=len(rs), win=[mean([x[a]['won'] for x in rs]) for a in ARMS], left=[mean([x[a]['left'] for x in rs]) for a in ARMS],
             err=max(err([x[a]['won'] for x in rs]) for a in ARMS), good=mean([x['again']['won'] for x in top]), goodLeft=mean([x['again']['left'] for x in top]),
             turns=mean([x['bonus']['turns'] for x in rs if x['bonus']['won']]))
    res['stages'].append(r)
    print(f'| {s} | {r["n"]} | ' + ' | '.join(f'{w:.2f}' for w in r['win']) + f' | {r["err"]:.2f} | {r["good"]:.2f} | ' + ' | '.join(f'{w:.2f}' for w in r['left']) + f' | {r["turns"]:.0f} |')

rows = list(builds.values())
win, left = fit(rows, 'won'), fit(rows, 'left')
print('\n| 강화 | 값 | 승률 | 오차(±) | 남은 인구 | 오차(±) | 금화 100 에 남은 인구 | 넣은 판 |\n' + '|---' * 8 + '|')
for u in sorted(left, key=lambda u: -left[u][0]):
    r = dict(id=u, unit=UPS[u]['Unit'], cost=UPS[u]['Cost'], win=win[u][0], winErr=win[u][1], left=left[u][0], leftErr=left[u][1], n=left[u][2])
    res['upgrades'].append(r)
    print(f'| {u} | {r["cost"]} | {r["win"]:+.3f} | {r["winErr"]:.3f} | {r["left"]:+.3f} | {r["leftErr"]:.3f} | {r["left"] / r["cost"] * 100:+.3f} | {r["n"]} |')
if out: json.dump(res, open(out, 'w', encoding='utf8'), ensure_ascii=False)
