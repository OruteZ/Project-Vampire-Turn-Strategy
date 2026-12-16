# metrics.py <tag>: fun and achievement metrics per stage from metrics.sh output (tools/stage/<tag>*.tsv, else scratch/). docs/dev/stage-metrics.md.
#   <tag>-<samples>.tsv  skill ladder: win rate by bot strength. The strongest level also gives:
#     decision weight (share of turns that are not flat, killer turns, longest flat run) from its won games (all games, marked *, under 5 wins),
#     board use (hexes stood on per game / over all games, enemies left untouched, ally turns begun on a lit hex),
#     build gap (the unit kind whose builds win most differently from the rest, 5 or more builds each side), spawn games and their win-rate gap.
#   <tag>.hold.tsv, <tag>.nokill.tsv  restricted bots (SP_PERSONA): never leaves the deployment zone / attacks only the vampire.
#   <tag>.curve.tsv  win probability per turn of won games (SP_CURVE): tail = share of turns after the win was settled (stays at 0.9 or more),
#     close wins = wins still at 0.5 or below in the second half, peak = where the biggest swing fell (0 start, 1 end), open = how near 0.5 the curve stayed.
import sys, os, re, glob, json, collections
T = os.path.dirname(os.path.abspath(__file__))
TAG = sys.argv[1]
def find(name):
    for d in (T, os.path.join(T, 'scratch')):
        if os.path.exists(os.path.join(d, name)): return os.path.join(d, name)
def read(path):
    by = collections.defaultdict(list)
    for l in open(path, encoding='utf8') if path else []:
        c = l.rstrip('\r\n').split('\t')
        if len(c) < 20: continue
        r = dict(build=c[1], won=int(c[4]), spawn=int(c[13]) > 0, turns=int(c[16]), flat=int(c[17]), killer=int(c[18]), run=int(c[19]),
                 curve=[float(x) for x in c[20].split(',')] if len(c) > 20 and c[20] else None)
        if len(c) >= 26: r.update(cells=set(c[21].split()), untouched=int(c[22]), seen=int(c[23]), lit=int(c[24]), ally=int(c[25]))
        by[c[0]].append(r)
    return by
files = glob.glob(os.path.join(T, TAG + '-*.tsv')) or glob.glob(os.path.join(T, 'scratch', TAG + '-*.tsv'))
levels = sorted((int(os.path.basename(f)[len(TAG) + 1:-4]), f) for f in files)
ladder = [read(f) for _, f in levels]
top = ladder[-1]
hold, nokill, curve = (read(find(f'{TAG}.{x}.tsv')) for x in ('hold', 'nokill', 'curve'))
walk = {s['Id']: sum(ch not in '#_X' for row in s['Map'] for ch in row) for s in json.load(open(os.path.join(T, '..', '..', 'Assets', '_Project', 'Data', 'GameData.json'), encoding='utf8'))['Stages']}
rate = lambda rs: sum(r['won'] for r in rs) / len(rs) if rs else None
num = lambda x, f='{:.2f}': '-' if x is None else f.format(x)
avg = lambda xs: sum(xs) / len(xs) if xs else None
def curve_cols(gs):
    wins = [r['curve'] for r in gs if r['curve']]
    if not wins: return ['-'] * 4
    def tail(w):
        d = len(w)
        while d > 0 and w[d - 1] >= 0.9: d -= 1
        return (len(w) - d) / len(w)
    def peak(w):
        v = w + [1.0]
        return max(range(len(w)), key=lambda t: abs(v[t + 1] - v[t])) / max(1, len(w) - 1)
    return [num(avg([tail(w) for w in wins])) + f' ({len(wins)})', num(avg([float(min(w[len(w) // 2:]) <= 0.5) for w in wins])),
            num(avg([peak(w) for w in wins])), num(avg([sum(1 - abs(2 * x - 1) for x in w) / len(w) for w in wins]))]
def build_gap(rs):
    best = None
    for k in {m for r in rs for m in re.findall(r'([a-z]+)\d+', r['build'])}:
        a = [r for r in rs if re.search(rf'(^|\+){k}\d', r['build'])]; b = [r for r in rs if r not in a]
        if len(a) >= 5 and len(b) >= 5 and (best is None or abs(rate(a) - rate(b)) > abs(best[1])): best = (k, rate(a) - rate(b))
    return f'{best[0]} {best[1]:+.2f}' if best else '-'
# ponytail: bands are first guesses, to be refit against the user's own stage scores (stage-metrics.md 3).
def flags(w, think, h, nk):
    f = []
    if w[0] >= 0.7: f.append('가만히 있어도 이김')
    elif len(w) > 2 and w[1] >= 0.9: f.append('쉬움')
    if w[-1] <= 0.15: f.append('벽')
    elif w[-1] - w[0] < 0.15: f.append('실력이 안 갈림')
    if think < 0.5: f.append('고민 적음')
    if h is not None and h >= max(0.3, w[-1] - 0.1): f.append('버텨도 이김')
    if nk is not None and nk >= max(0.3, w[-1] - 0.1): f.append('안 잡아도 이김')
    return ', '.join(f)
head = ['장', '판', f'승률 ({" / ".join(str(l) + "수" for l, _ in levels)})', '사다리 (센 봇 − 약한 봇)', '고민 턴', '결정타 턴', '가장 긴 무풍 구간',
        '뒷정리 꼬리 (이긴 판)', '아슬한 승리', '고비 위치', '열린 정도', '판 사용 (판 평균 / 모든 판)', '안 건드린 적', '빛 칸 턴', '버티기 봇', '안 잡기 봇', '편성 차', '스폰 판 (비율, 승률 차)', '표시']
sys.stdout.reconfigure(encoding='utf8')
print('| ' + ' | '.join(head) + ' |')
print('|' + '---|' * len(head))
for s in sorted(top, key=lambda x: int(x[1:])):
    rs = top[s]
    w = [rate(l[s]) or 0 for l in ladder]
    g = [r for r in rs if r['won']]
    star = '' if len(g) >= 5 else '*'
    if star: g = rs
    turns = max(1, sum(r['turns'] for r in g))
    think = 1 - sum(r['flat'] for r in g) / turns
    use = [r for r in rs if 'cells' in r]
    board = ['-'] * 3 if not use else [f'{avg([len(r["cells"]) for r in use]) / walk[s]:.2f} / {len(set().union(*(r["cells"] for r in use))) / walk[s]:.2f}',
                                        num(sum(r['untouched'] for r in use) / max(1, sum(r['seen'] for r in use))), num(sum(r['lit'] for r in use) / max(1, sum(r['ally'] for r in use)))]
    sp = [r for r in rs if r['spawn']]; no = [r for r in rs if not r['spawn']]
    spawn = f'{len(sp) / len(rs):.2f}, ' + (f'{rate(sp) - rate(no):+.2f}' if sp and no else '-')
    h, nk = rate(hold[s]), rate(nokill[s])
    cells = [s, str(len(rs)), ' / '.join(f'{x:.2f}' for x in w), f'{w[-1] - w[0]:+.2f}', f'{think:.2f}{star}', f'{sum(r["killer"] for r in g) / turns:.2f}', f'{avg([r["run"] for r in g]):.1f}',
             *curve_cols(curve[s]), *board, num(h), num(nk), build_gap(rs), spawn, flags(w, think, h, nk)]
    print('| ' + ' | '.join(cells) + ' |')
