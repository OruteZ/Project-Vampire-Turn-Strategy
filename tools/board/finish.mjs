// 단계 마무리 한 번에: 커밋 → 브랜치 push → dev·메인 트리 반영 → 이슈 본문·댓글 → 보드 상태.
//   node tools/board/finish.mjs <이슈#> [--dry] <<'E'      필요한 칸만 쓴다. {h} 는 커밋 해시로 바뀐다
//   ## 커밋      메시지 그대로. stage 한 것이 있으면 그것만, 없으면 작업 트리의 변경 모두 (메인 트리에서는 stage 한 것만)
//   ## dev       (내용 없음) origin/dev 와 메인 트리까지 빨리 감기. 검증이 끝난 커밋에만 쓴다
//   ## 요청      그 절 끝에 더할 줄
//   ## 흐름      그 절 끝에 더할 줄
//   ## 체크      한 줄에 하나: 열린 칸의 글 일부 [=> 뒤에 붙일 글]
//   ## 확인      그 절 맨 위에 넣을 묶음
//   ## 댓글      이슈 댓글
//   ## 상태      미작업 | 작업 중 | 사용자 대기 | 작업 완료
// 이슈에 못 넣을 것이 있으면 커밋 전에 멈춘다. 중간에 멈추면 끝난 칸을 빼고 다시 돌린다.
import { execFileSync } from 'node:child_process';
import { readFileSync } from 'node:fs';
import { dirname, resolve } from 'node:path';
import { OWNER, REPO, STATES, setStatus } from './board.mjs';

const NAMES = ['커밋', 'dev', '요청', '흐름', '체크', '확인', '댓글', '상태'];

export function parse(text) {
  const out = {};
  let name;
  for (const line of text.replace(/\r\n/g, '\n').split('\n')) {
    const head = line.match(/^## (.+?)\s*$/);
    if (head) {
      name = head[1];
      if (!NAMES.includes(name)) throw new Error(`모르는 칸 "## ${name}" (${NAMES.join(' / ')})`);
      if (name in out) throw new Error(`"## ${name}" 이 두 번 있다`);
      out[name] = [];
    } else if (name) out[name].push(line);
    else if (line.trim()) throw new Error(`칸 이름(## …) 앞에 글이 있다: ${line}`);
  }
  for (const k in out) {
    out[k] = out[k].join('\n').trim();
    if (!out[k] && k !== 'dev') throw new Error(`"## ${k}" 이 비었다`);
  }
  if (out['상태'] && !STATES.includes(out['상태'])) throw new Error(`상태는 ${STATES.join(' / ')}`);
  return out;
}

export function edit(body, s) {
  const lines = body.replace(/\r\n/g, '\n').split('\n');
  const section = (name) => {
    const at = lines.findIndex((l) => l.trim() === `## ${name}`);
    if (at < 0) throw new Error(`이슈에 "## ${name}" 절이 없다`);
    const next = lines.findIndex((l, i) => i > at && l.startsWith('## '));
    return [at, next < 0 ? lines.length : next];
  };
  for (const row of (s['체크'] ?? '').split('\n').filter((l) => l.trim())) {
    const [find, add] = row.split(/\s*=>\s*(.*)/s).map((x) => x.trim());
    const hits = lines.flatMap((l, i) => (/^\s*- \[ \]/.test(l) && l.includes(find) ? [i] : []));
    if (hits.length !== 1) throw new Error(`열린 칸에서 "${find}" 이 ${hits.length}군데다 (하나여야 한다)`);
    lines[hits[0]] = lines[hits[0]].replace('- [ ]', '- [x]') + (add ? ` ${add}` : '');
  }
  for (const name of ['요청', '흐름']) {
    if (!s[name]) continue;
    let [at, end] = section(name);
    while (end > at + 1 && !lines[end - 1].trim()) end--;
    lines.splice(end, 0, ...s[name].split('\n'));
  }
  if (s['확인']) {
    if (!lines.some((l) => l.trim() === '## 확인')) lines.splice(section('흐름')[1], 0, '## 확인', '');
    lines.splice(section('확인')[0] + 1, 0, '', ...s['확인'].split('\n'));
  }
  return lines.join('\n');
}

const run = (cmd, args, input) => execFileSync(cmd, args, { encoding: 'utf8', input, stdio: [input === undefined ? 'ignore' : 'pipe', 'pipe', 'pipe'] }).trim();
const ok = (...args) => { try { run('git', args); return true; } catch { return false; } };

function main(number, dry) {
  const s = parse(readFileSync(0, 'utf8'));
  const git = (...a) => run('git', a);
  const repo = ['-R', `${OWNER}/${REPO}`];
  const body = () => run('gh', ['issue', 'view', number, ...repo, '--json', 'body', '-q', '.body']);
  const touches = ['요청', '흐름', '체크', '확인'].some((k) => s[k]);
  const before = touches ? body() : '';
  const planned = touches ? edit(before, s) : '';

  const top = git('rev-parse', '--show-toplevel');
  const home = dirname(git('rev-parse', '--path-format=absolute', '--git-common-dir'));
  const inMain = resolve(top).toLowerCase() === resolve(home).toLowerCase();
  if ('커밋' in s) {
    if (!s['커밋'].includes(`#${number}`)) throw new Error(`커밋 메시지에 #${number} 이 없다`);
    if (ok('diff', '--cached', '--quiet')) {
      if (inMain) throw new Error('메인 트리에서는 커밋할 파일을 먼저 git add 한다 (사용자 변경이 섞이지 않게)');
      if (!git('status', '--porcelain')) throw new Error('커밋할 변경이 없다');
    }
  }
  if ('dev' in s) {
    git('fetch', '-q', 'origin');
    if (!ok('merge-base', '--is-ancestor', 'origin/dev', 'HEAD')) throw new Error('origin/dev 에 이 브랜치에 없는 커밋이 있다. dev 를 먼저 merge 하고 시험한 뒤 다시 돌린다');
  }
  if (dry) {
    const old = new Set(before.replace(/\r\n/g, '\n').split('\n'));
    console.log(planned.split('\n').filter((l) => l.trim() && !old.has(l)).map((l) => `+ ${l}`).join('\n'));
    console.log(`(시험만 함: ${Object.keys(s).join(', ')})`);
    return;
  }

  if ('커밋' in s) {
    if (ok('diff', '--cached', '--quiet')) git('-C', top, 'add', '-A');
    console.log(git('diff', '--cached', '--stat').split('\n').slice(-12).join('\n'));
    run('git', ['commit', '-q', '-F', '-'], s['커밋']);
  }
  const h = git('rev-parse', '--short=8', 'HEAD');
  if ('커밋' in s || 'dev' in s) {
    git('push', '-q', '-u', 'origin', 'HEAD');
    console.log(`${h} → origin/${git('branch', '--show-current')}`);
  }
  if ('dev' in s) {
    git('push', '-q', 'origin', 'HEAD:dev');
    git('fetch', '-q', 'origin');
    const moved = git('-C', home, 'branch', '--show-current') === 'dev' && ok('-C', home, 'merge', '--ff-only', 'origin/dev');
    console.log(`${h} → dev${moved ? ', 메인 트리' : '  (메인 트리는 못 옮김: dev 가 아니거나 고친 파일이 겹친다)'}`);
  }
  const fill = (t) => t.replaceAll('{h}', h);
  if (touches) {
    run('gh', ['issue', 'edit', number, ...repo, '--body-file', '-'], edit(body(), Object.fromEntries(Object.entries(s).map(([k, v]) => [k, fill(v)]))));
    console.log(`#${number} 본문 고침`);
  }
  if (s['댓글']) console.log(run('gh', ['issue', 'comment', number, ...repo, '--body-file', '-'], fill(s['댓글'])));
  if (s['상태']) setStatus(Number(number), s['상태']);
}

if (process.argv[1]?.replace(/\\/g, '/').endsWith('tools/board/finish.mjs')) {
  const args = process.argv.slice(2), number = args.find((a) => /^#?\d+$/.test(a))?.replace('#', '');
  if (!number) { console.log(readFileSync(new URL(import.meta.url), 'utf8').split('\nimport ')[0]); process.exit(1); }
  try { main(number, args.includes('--dry')); } catch (e) { console.error(`멈춤: ${(e.stderr || e.message).toString().trim()}`); process.exit(1); }
}
