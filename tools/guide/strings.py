"""docs/ui/tutorial.md 의 글 표(6-2)와 설정 툴팁(8)을 읽어, 확인 담당이 돌릴 글 넣기 스크립트(text.cs)를 찍는다.

    py tools/guide/strings.py <out/text.cs>

기획서가 글의 한 벌뿐인 원본이다. 글을 고치면 기획서를 고치고 이 도구를 다시 돌린다.
"""
import io
import re
import sys
from pathlib import Path

SPEC = Path(__file__).resolve().parents[2] / "docs" / "ui" / "tutorial.md"
ROW = re.compile(r"^\| `(howto\.[a-z0-9.]+)` \| (.+?) \| (.+?) \|\s*$")
TIP = re.compile(r"`settings\.guideTip`[^\"]*\"([^\"]+)\" / \"([^\"]+)\"")
PARTS = ("title", "1", "2", "3", "now")
# #164 의 왼쪽 안내 카드 글. 새 창이 쓰지 않는다.
OLD = [f"guide.{i}{s}" for i in ("place", "select", "move", "attack", "end") for s in ("", ".desc")]


def cs(s):
    return '"' + s.replace("\\", "\\\\").replace('"', '\\"') + '"'


def read():
    rows, tip = [], None
    for line in io.open(SPEC, encoding="utf-8"):
        m = ROW.match(line)
        if m:
            rows.append(m.groups())
        t = TIP.search(line)
        if t and tip is None:
            tip = t.groups()
    return rows, tip


def check(rows, tip):
    keys = [k for k, _, _ in rows]
    ids = sorted({k.split(".")[1] for k in keys if k.count(".") == 2})
    want = {f"howto.{i}.{p}" for i in ids for p in PARTS} | {"howto.ok", "howto.again"}
    problems = [f"없는 키: {k}" for k in sorted(want - set(keys))]
    problems += [f"표에만 있는 키: {k}" for k in sorted(set(keys) - want)]
    problems += [f"두 번 나온 키: {k}" for k in sorted({k for k in keys if keys.count(k) > 1})]
    for k, ko, en in rows:
        for lang, text in (("ko", ko), ("en", en)):
            if text.count("<b>") != text.count("</b>") or text.count("[") != text.count("]") or "|" in text:
                problems.append(f"표기 깨짐: {k} ({lang})")
    if tip is None:
        problems.append("settings.guideTip 문장을 못 찾음 (8절)")
    return ids, problems


def main():
    rows, tip = read()
    ids, problems = check(rows, tip)
    if problems:
        sys.exit("\n".join(problems))
    out = [
        "using UnityEditor; using UnityEditor.Localization; using UnityEngine.Localization.Tables;",
        'var col = LocalizationEditorSettings.GetStringTableCollection("Text");',
        'var ko = (StringTable)col.GetTable("ko"); var en = (StringTable)col.GetTable("en");',
        "void Set(string key, string k, string e) { ko.AddEntry(key, k); en.AddEntry(key, e); }",
    ]
    out += [f"Set({cs(k)}, {cs(a)}, {cs(b)});" for k, a, b in rows]
    out.append(f'Set("settings.guideTip", {cs(tip[0])}, {cs(tip[1])});')
    out += [f"col.SharedData.RemoveKey({cs(k)});" for k in OLD]
    out += [
        "EditorUtility.SetDirty(ko); EditorUtility.SetDirty(en); EditorUtility.SetDirty(col.SharedData); AssetDatabase.SaveAssets();",
        f'return "ok {len(rows) + 1} set, {len(OLD)} removed";',
    ]
    Path(sys.argv[1]).write_text("\n".join(out) + "\n", encoding="utf-8")
    print(f"{len(ids)} moments, {len(rows) + 1} strings -> {sys.argv[1]}")


if __name__ == "__main__":
    main()
