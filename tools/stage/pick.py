# pick.py <tag>...: reads scratch/<tag>.tsv written by `sp pick` and prints, per stage, a random build against the one the bot picked, and which kinds the picked builds use.
import sys, os, json, collections
T = os.path.dirname(os.path.abspath(__file__))
sys.stdout.reconfigure(encoding='utf8')
d = json.load(open(os.path.join(T, '..', '..', 'Assets', '_Project', 'Data', 'GameData.json'), encoding='utf8'))
TYPE, UP, STAGE = ({x[k]: x for x in d[n]} for n, k in (('Types', 'Key'), ('Upgrades', 'Id'), ('Stages', 'Id')))
rows = collections.defaultdict(list)  # stage -> (tag, what, games, wins, left, left won, turns, places, upgrades)
for tag in sys.argv[1:]:
    for l in open(os.path.join(T, 'scratch', tag + '.tsv'), encoding='utf8'):
        c = l.rstrip('\r\n').split('\t')
        rows[c[0]].append((tag, c[1], int(c[2]), int(c[3]), float(c[4]), float(c[5]), float(c[6]), c[8].split(), [u for u in c[9].split(',') if u]))
stages = sorted(rows, key=lambda s: int(s[1:]))
gold = 0
pop = collections.Counter(); used = collections.Counter(); seen = collections.Counter(); bought = collections.Counter()
for s in stages:
    gold = sum(x['Reward'] for k, x in STAGE.items() if k[1:].isdigit() and int(k[1:]) < int(s[1:]))
    rnd = [r for r in rows[s] if r[1] == 'random']
    print(f"{s}\trandom win {sum(r[3] for r in rnd) / sum(r[2] for r in rnd):.2f} left {sum(r[5] * r[3] for r in rnd) / max(1, sum(r[3] for r in rnd)):.2f}")
    for r in (r for r in rows[s] if r[1] == 'best'):
        kinds = [p.split('@')[0] for p in r[7]]
        assert sum(TYPE[k]['Pop'] for k in kinds) <= STAGE[s]['Pop'] and sum(TYPE[k]['Silver'] for k in kinds) <= STAGE[s]['Silver'], (s, kinds)
        assert sum(UP[u]['Cost'] for u in r[8]) <= gold and len(set(r[7])) == len(set(p.split('@')[1] for p in r[7])), (s, r[8])
        team = collections.Counter(kinds)
        print(f"\t{r[0]} win {r[3] / r[2]:.2f} left {r[5]:.2f} turns {r[6]:.0f}\t{' '.join(f'{k}{n}' for k, n in team.most_common())}\t{','.join(r[8])}")
        for k, n in team.items(): pop[k] += n * TYPE[k]['Pop'] / STAGE[s]['Pop']; used[k] += 1
        for k, t in TYPE.items(): seen[k] += k in kinds or any(k == p.split('@')[0] for q in rows[s] for p in q[7])
        bought.update(r[8])
print('kind\tin picked builds\tshare of their population')
for k, _ in pop.most_common(): print(f"{k}\t{used[k]}\t{pop[k] / sum(pop.values()):.2f}")
