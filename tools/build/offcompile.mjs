// Compiles the project's asmdef assemblies (Assets/_Project) with Unity's own Roslyn and the csc response files an
// Editor last wrote under Library/Bee, without starting an Editor. Same defines, references and analyzers as Unity.
// The response files come from the checked tree's Library, else from any worktree's Library whose packages and asmdef
// references still match. usage: node tools/build/offcompile.mjs [tree]   (default: the git tree of the cwd)
// exit 0 = no errors, 1 = compile errors, 2 = 판정 불가 (no matching response files)
import { execFileSync, spawnSync } from 'node:child_process';
import { existsSync, mkdtempSync, readdirSync, readFileSync, rmSync, statSync, writeFileSync } from 'node:fs';
import { tmpdir } from 'node:os';
import { dirname, join, resolve } from 'node:path';

// Unity adds these to editor-dag assemblies without them being in the asmdef.
const IMPLICIT = ['UnityEditor.UI', 'UnityEngine.TestRunner', 'UnityEditor.TestRunner'];

const slash = p => p.replace(/\\/g, '/');
const git = (dir, ...a) => execFileSync('git', ['-C', dir, ...a], { encoding: 'utf8' }).trim();
const tree = slash(resolve(process.argv[2] ?? git('.', 'rev-parse', '--show-toplevel')));
const version = readFileSync(`${tree}/ProjectSettings/ProjectVersion.txt`, 'utf8').match(/m_EditorVersion:\s*(\S+)/)[1];

const walk = (dir, out = []) => {
  for (const e of readdirSync(dir, { withFileTypes: true })) {
    const p = `${dir}/${e.name}`;
    if (e.isDirectory()) walk(p, out); else out.push(p);
  }
  return out;
};
const files = walk(`${tree}/Assets/_Project`);
const asms = files.filter(f => f.endsWith('.asmdef')).map(f => ({ ...JSON.parse(readFileSync(f, 'utf8')), dir: dirname(f) + '/', src: [] }));
for (const f of files.filter(f => f.endsWith('.cs')))
  asms.filter(a => f.startsWith(a.dir)).sort((a, b) => b.dir.length - a.dir.length)[0]?.src.push(f);
const byName = new Map(asms.map(a => [a.name, a]));
const order = [], seen = new Set();
const visit = a => { if (seen.has(a.name)) return; seen.add(a.name); a.references.forEach(r => byName.has(r) && visit(byName.get(r))); order.push(a); };
asms.forEach(visit);

const refRe = /^-r:"Library\/Bee\/artifacts\/[^/]+\/(.+)\.ref\.dll"$/;
const lock = r => { try { return JSON.stringify(JSON.parse(readFileSync(`${r}/Packages/packages-lock.json`, 'utf8'))); } catch { return ''; } };

// Returns why this dag can't stand in for the checked tree, or stores the response lines on each assembly.
function mismatch(root, dagDir) {
  if (lock(root) !== lock(tree)) return 'Packages/packages-lock.json 이 다르다';
  for (const a of order) {
    const rsp = `${dagDir}/${a.name}.rsp`;
    if (!existsSync(rsp)) return `${a.name}.rsp 없음`;
    const lines = readFileSync(rsp, 'utf8').split(/\r?\n/).filter(Boolean);
    if (!lines.some(l => l.includes(`/${version}/Editor/Data/`))) return `${a.name}.rsp 가 ${version} 이 아닌 에디터로 쓰였다`;
    const got = lines.map(l => l.match(refRe)?.[1]).filter(Boolean);
    const lost = a.references.filter(r => !got.includes(r)), extra = got.filter(r => !a.references.includes(r) && !IMPLICIT.includes(r));
    if (lost.length || extra.length) return `${a.name} 참조가 asmdef 와 다르다 (응답 파일에 없음: ${lost.join(', ') || '-'} / 더 있음: ${extra.join(', ') || '-'})`;
    const names = lines.filter(l => l.startsWith('-r:')).map(l => l.replace(/"$/, '').split('/').pop());
    const pre = (a.precompiledReferences ?? []).filter(p => !names.includes(p));
    if (pre.length) return `${a.name} precompiledReferences ${pre.join(', ')} 없음`;
    a.lines = lines;
  }
}

const roots = [...new Set([tree, ...git(tree, 'worktree', 'list', '--porcelain').split('\n').filter(l => l.startsWith('worktree ')).map(l => slash(l.slice(9)))])];
const candidates = roots.flatMap(root => {
  const art = `${root}/Library/Bee/artifacts`;
  if (!existsSync(art)) return [];
  return readdirSync(art).filter(d => d.endsWith('.dag') && existsSync(`${art}/${d}/${order.at(-1).name}.rsp`))
    .map(d => ({ root, dagDir: `${art}/${d}`, t: statSync(`${art}/${d}/${order.at(-1).name}.rsp`).mtimeMs }));
}).sort((a, b) => (b.root === tree) - (a.root === tree) || b.t - a.t);

const why = [];
const pick = candidates.find(c => { const w = mismatch(c.root, c.dagDir); if (w) why.push(`  ${c.dagDir}: ${w}`); return !w; });
if (!pick) {
  console.log(`판정 불가: 이 트리의 asmdef·패키지와 맞는 응답 파일이 어느 작업 트리 Library 에도 없다. 에디터가 이 커밋을 한 번 컴파일해야 한다\n${why.join('\n')}`);
  process.exit(2);
}
const { root, dagDir } = pick;
const editorData = order[0].lines.map(l => l.match(new RegExp(`"([^"]*/${version.replace(/\./g, '\\.')}/Editor/Data)/`))?.[1]).find(Boolean);
const csc = `${editorData}/DotNetSdkRoslyn/csc.dll`, dotnet = `${editorData}/NetCoreRuntime/dotnet.exe`;
if (!existsSync(csc)) { console.log(`판정 불가: ${csc} 없음`); process.exit(2); }

const out = slash(mkdtempSync(join(tmpdir(), 'offcompile-')));
let failed = false;
try {
  for (const a of order) {
    const rsp = a.lines.filter(l => !/^("Assets|-out:|-refout:)/.test(l)).map(l => {
      const m = l.match(refRe);
      return m && byName.has(m[1]) ? `-r:"${out}/${m[1]}.dll"` : l.replace(/"Library\//g, `"${root}/Library/`);
    });
    rsp.push(`-out:"${out}/${a.name}.dll"`, ...a.src.map(f => `"${f}"`));
    writeFileSync(`${out}/${a.name}.rsp`, rsp.join('\n'));

    const r = spawnSync(dotnet, ['exec', csc, `@${out}/${a.name}.rsp`], { encoding: 'utf8', maxBuffer: 1 << 26 });
    const log = slash(r.stdout + r.stderr).split(/\r?\n/);
    const errors = [...new Set(log.filter(l => / error CS/.test(l)).map(l => l.replace(`${tree}/`, '')))];
    const warnings = new Set(log.filter(l => / warning CS/.test(l))).size;
    const ok = r.status === 0 && !errors.length;
    console.log(`${ok ? 'ok  ' : 'FAIL'} ${a.name} (${a.src.length} files, warnings ${warnings})`);
    errors.forEach(e => console.log(`  ${e}`));
    if (!ok && !errors.length) console.log(log.join('\n').trim() || r.error);
    if (!ok) { failed = true; break; }
  }
} finally {
  rmSync(out, { recursive: true, force: true });
}
console.log(failed ? 'FAIL: 컴파일 오류' : `PASS: 에디터 밖 컴파일 (응답 파일 ${dagDir})`);
process.exit(failed ? 1 : 0);
