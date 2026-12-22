# watch.py <trace.json> <out.html>: fills watch.html with games written by `sp trace` (see watch.sh).
import json, os, re, sys
T = os.path.dirname(os.path.abspath(__file__))
L = os.path.join(T, '..', '..', 'Assets', '_Project', 'Localization', 'Tables')
ID = {k: i for i, k in re.findall(r'm_Id: (\d+)\n\s+m_Key: (\S+)', open(os.path.join(L, 'Text Shared Data.asset'), encoding='utf8').read())}
KO = dict(re.findall(r'm_Id: (\d+)\n\s+m_Localized: (.*)', open(os.path.join(L, 'Text_ko.asset'), encoding='utf8').read()))
def ko(key): v = KO.get(ID.get(key), key); return json.loads(v) if v.startswith('"') else v
d = json.load(open(os.path.join(T, '..', '..', 'Assets', '_Project', 'Data', 'GameData.json'), encoding='utf8'))
names = {u['Key']: ko(f"unit.{u['Key']}.name") for u in d['Types']}
names.update({m['Key']: ko(f"{m['Key']}.name") for m in d['Minions']}, vampire='뱀파이어', spawn='스폰', corpse='시신', escort='호위 대상')
if __name__ == '__main__':
    games = json.load(open(sys.argv[1], encoding='utf8'))
    for g in games:
        up = [ko(f'upgrade.{u}.name') for u in g['up']]
        g['title'] = f"{g['stage'][1:]}장 · " + (f"강화 {len(up)}개" if up else '강화 없음')
    page = open(os.path.join(T, 'watch.html'), encoding='utf8').read()
    fill = lambda x: json.dumps(x, ensure_ascii=False).replace('</', '<\\/')
    open(sys.argv[2], 'w', encoding='utf8').write(page.replace('/*DATA*/', fill(games)).replace('/*NAMES*/', fill(names)))
