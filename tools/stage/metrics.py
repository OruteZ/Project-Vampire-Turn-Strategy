# metrics.py <tag>: per stage from metrics.sh output (scratch/<tag>-<samples>.tsv or tools/stage/<tag>-<samples>.tsv):
# skill ladder (win rate by bot strength) and decision weight (share of turns that are not flat, killer turns, longest flat run).
# Decision columns come from the strongest bot's won games (all games, marked *, when it won fewer than 5).
# With <tag>.curve.tsv (win probability per turn of won games, SP_CURVE): tail = share of the game's turns after the win was settled (probability stays at 0.9 or more),
# close wins = share of wins still at 0.5 or below in the second half, peak = where in the game the biggest swing fell (0 start, 1 end), open = how near 0.5 the curve stayed.
import sys, os, glob, collections
T = os.path.dirname(os.path.abspath(__file__))
files = glob.glob(os.path.join(T, sys.argv[1] + '-*.tsv')) or glob.glob(os.path.join(T, 'scratch', sys.argv[1] + '-*.tsv'))
levels = sorted((int(os.path.basename(f)[len(sys.argv[1]) + 1:-4]), f) for f in files)
rows = collections.defaultdict(lambda: collections.defaultdict(list))
for lv, f in levels:
    for l in open(f, encoding='utf8'):
        c = l.rstrip('\r\n').split('\t')
        if len(c) >= 20: rows[c[0]][lv].append(dict(won=int(c[4]), turns=int(c[16]), flat=int(c[17]), killer=int(c[18]), run=int(c[19])))
top = levels[-1][0]
curves = collections.defaultdict(list)
cf = [f for f in (os.path.join(T, sys.argv[1] + '.curve.tsv'), os.path.join(T, 'scratch', sys.argv[1] + '.curve.tsv')) if os.path.exists(f)]
for l in open(cf[0], encoding='utf8') if cf else []:
    c = l.rstrip('\r\n').split('\t')
    if len(c) >= 21 and c[20]: curves[c[0]].append((int(c[4]), [float(x) for x in c[20].split(',')]))
def curve_cols(gs):
    if not gs: return ['-'] * 4
    wins = [w for won, w in gs if won]
    def tail(w):
        d = len(w)
        while d > 0 and w[d - 1] >= 0.9: d -= 1
        return (len(w) - d) / len(w)
    def peak(won, w):
        v = w + [float(won)]
        return max(range(len(w)), key=lambda t: abs(v[t + 1] - v[t])) / max(1, len(w) - 1)
    avg = lambda xs: f'{sum(xs) / len(xs):.2f}' if xs else '-'
    return [avg([tail(w) for w in wins]) + f' ({len(wins)})', avg([float(min(w[len(w) // 2:]) <= 0.5) for w in wins]),
            avg([peak(1, w) for w in wins]), avg([sum(1 - abs(2 * x - 1) for x in w) / len(w) for w in wins])]
# ponytail: bands are first guesses, to be refit against the user's own stage scores (stage-metrics.md 3).
def flags(w, think):
    f = []
    if w[0] >= 0.7: f.append('가만히 있어도 이김')
    elif len(w) > 2 and w[1] >= 0.9: f.append('쉬움')
    if w[-1] <= 0.15: f.append('벽')
    elif w[-1] - w[0] < 0.15: f.append('실력이 안 갈림')
    if think < 0.5: f.append('고민 적음')
    return ', '.join(f)
sys.stdout.reconfigure(encoding='utf8')
print(f'| 장 | 판 | 승률 ({" / ".join(str(l) + "수" for l, _ in levels)}) | 사다리 (센 봇 − 약한 봇) | 고민 턴 | 결정타 턴 | 가장 긴 무풍 구간 | 뒷정리 꼬리 (이긴 판) | 아슬한 승리 | 고비 위치 | 열린 정도 | 표시 |')
print('|---|---|---|---|---|---|---|---|---|---|---|---|')
for s in sorted(rows, key=lambda x: int(x[1:])):
    w = [sum(r['won'] for r in rows[s][l]) / max(1, len(rows[s][l])) for l, _ in levels]
    g = [r for r in rows[s][top] if r['won']]
    star = '' if len(g) >= 5 else '*'
    if star: g = rows[s][top]
    turns = max(1, sum(r['turns'] for r in g))
    think = 1 - sum(r['flat'] for r in g) / turns
    print(f'| {s} | {len(rows[s][top])} | {" / ".join(f"{x:.2f}" for x in w)} | {w[-1] - w[0]:+.2f} | {think:.2f}{star} | {sum(r["killer"] for r in g) / turns:.2f} | {sum(r["run"] for r in g) / max(1, len(g)):.1f} | {' | '.join(curve_cols(curves[s]))} | {flags(w, think)} |')
