// node --test .claude/hooks/guard.test.mjs : feeds commands to guard.mjs as text; none of them runs.
import assert from 'node:assert';
import { spawnSync } from 'node:child_process';
import { mkdirSync, mkdtempSync, rmdirSync, rmSync, symlinkSync } from 'node:fs';
import { tmpdir } from 'node:os';
import { join } from 'node:path';
import { after, test } from 'node:test';

const guard = join(import.meta.dirname, 'guard.mjs');
const root = mkdtempSync(join(tmpdir(), 'guard test-')).replace(/\\/g, '/');
const linked = `${root}/linked`, clean = `${root}/clean`, link = `${linked}/Assets/Synty`;
for (const d of [`${root}/paid`, `${linked}/Assets`, clean]) mkdirSync(d, { recursive: true });
symlinkSync(`${root}/paid`, link, 'junction');
after(() => { rmdirSync(link); rmSync(root, { recursive: true }); });

const run = command => spawnSync(process.execPath, [guard], { input: JSON.stringify({ tool_name: 'Bash', tool_input: { command } }), encoding: 'utf8' });
const msys = p => p.replace(/^([A-Za-z]):/, (_, d) => '/' + d.toLowerCase());

const blocked = {
  'literal path': `git worktree remove "${linked}"`,
  'msys path': `git worktree remove "${msys(linked)}"`,
  'flags': `git -C "${root}" worktree remove --force -f '${linked}' 2>&1`,
  'variable': `T="${linked}"; git worktree remove "$T"`,
  'path ending in a variable': `t=linked; git worktree remove "${root}/$t"`,
  'relative after cd': `cd "${root}" && git worktree remove linked`,
  'after a commit': `git commit -m x && git worktree remove "${linked}"`,
  'loop': `for t in linked clean; do git worktree remove "${root}/$t"; done`,
  'second of two': `git worktree remove "${clean}" && git worktree remove "${linked}"`,
  'xargs': `echo "${linked}" | xargs git worktree remove`,
  'nested shell': `bash -c 'git worktree remove "${linked}"'`,
};
const allowed = {
  'no junction left': `git worktree remove "${clean}"`,
  'commit message': `git commit -m "worktree remove 를 막는다"`,
  'commit heredoc': `git commit -m "$(cat <<'EOF'\nit's "git worktree remove $T"\nEOF\n)"`,
  'search': `grep -rn "git worktree remove" docs`,
  'other worktree commands': 'git worktree list && git worktree prune',
};
for (const [name, cmd] of Object.entries(blocked)) test(`blocks: ${name}`, () => { const r = run(cmd); assert.strictEqual(r.status, 2, cmd); assert.match(r.stderr, /worktree/); });
for (const [name, cmd] of Object.entries(allowed)) test(`allows: ${name}`, () => { const r = run(cmd); assert.strictEqual(r.status, 0, r.stderr); });
