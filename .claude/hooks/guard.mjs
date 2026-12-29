// PreToolUse: blocks what CLAUDE.md forbids. Exit 2 sends the message back to the session.
import { execFileSync } from 'node:child_process';
import { existsSync, lstatSync, mkdirSync, readFileSync, statfsSync, writeFileSync } from 'node:fs';
import { dirname, isAbsolute, resolve } from 'node:path';

const VU = 'bash .claude/skills/verify-unity/scripts/vu.sh';
// 작업 트리 하나가 Unity Library 로 1~9GB. 크기 합은 du 가 몇 분 걸려 훅에서 못 재니 개수와 디스크 남은 양으로 막는다.
const MAX_TREES = 12, MIN_FREE_GB = 40;
const UNITY_YAML = /\.(unity|prefab|asset|mat|anim|controller|overrideController)$/i;

const EDITOR = `Unity 에디터·batchmode 를 직접 띄우지 않는다. 이 컴퓨터는 동시에 최대 2개이고, 세션끼리 vu.sh 의 슬롯 잠금으로 순서를 정한다.
- 에디터: VU_PROJECT=<작업 트리> ${VU} launch
- batchmode(시험·빌드): VU_PROJECT=<작업 트리> ${VU} batch <unity 인자...>
- 열린 에디터에 보내는 시험은 vu.sh test 를 쓴다.
- vu.sh 가 exit 3 "WAIT" 를 내면 자리가 빌 때까지 기다린다: 같은 명령을 VU_WAIT=1800 을 붙여 run_in_background 로 돌리고, 그동안 에디터 없이 되는 일을 한다. 남의 에디터는 끄지 않는다. 끝까지 자리가 없으면 그 단계는 체크하지 않고 댓글 "에디터 대기(2개 한도)" + 라벨 에디터 필요, 보고엔 "빌드 미검증(에디터 한도)".
- 에디터 일이 끝나면(마지막 보고 전, 작업 트리를 지우기 전) vu.sh cleanup 으로 내가 띄운 에디터를 끄고 자리를 돌려준다. 사용자 에디터는 그대로 둔다.`;

function checkNewTree() {
  const dir = process.env.CLAUDE_PROJECT_DIR ?? '.';
  let n = 0;
  try { n = execFileSync('git', ['-C', dir, 'worktree', 'list', '--porcelain'], { encoding: 'utf8', stdio: ['ignore', 'pipe', 'ignore'] }).split('\n').filter(l => l.startsWith('worktree ')).length - 1; } catch {}
  const { bavail, bsize } = statfsSync(dir);
  const free = bavail * bsize / 2 ** 30;
  if (n < MAX_TREES && free >= MIN_FREE_GB) return;
  return `새 worktree 를 만들지 않는다: 지금 ${n}개(한도 ${MAX_TREES}), 디스크 남은 ${free.toFixed(0)}GB(최소 ${MIN_FREE_GB}GB). 메인 트리나 이미 있는 내 작업 트리에서 하거나, 사용자에게 알리고 dev 에 다 들어간 트리 정리를 허락받는다 (worktree 스킬의 제거 절차). 남의 세션이 쓰는 트리는 지우지 않는다.`;
}

// Scripts that drive an open Editor. tools/build/build.sh is not here: the daily build takes the second slot in its own tree.
const DRIVES_EDITOR = /vu\.sh|desk\.sh|sweep\.sh|stage-review\/capture\.sh|sidekick-bake\.sh|assets\/setup\.sh|import-unitypackage\.sh|recompile-ms\.sh|(^|[\s;&|(`])unity(\.exe)?\s+(--?[\w-]+\s+)*command\b/;

// verify-desk: only the session in _desk/OWNER drives an Editor; with no OWNER nobody does until the user sets up a desk (사용자 결정 2026-12-11).
// A clone without _desk (teammates' PCs) has no desk rule, only the vu.sh slots (사용자 결정 2026-12-14).
function checkDesk(cmd, sid) {
  if (!DRIVES_EDITOR.test(cmd) || !sid || /^\s*(cd\s+("[^"]*"|\S+)\s*[;&]+\s*)?(grep|rg|cat|sed|head|tail|less|ls|wc|diff|git|bash\s+-n)\b/.test(cmd)) return;
  let desk;
  try { desk = resolve(dirname(execFileSync('git', ['-C', process.env.CLAUDE_PROJECT_DIR ?? '.', 'rev-parse', '--path-format=absolute', '--git-common-dir'], { encoding: 'utf8', stdio: ['ignore', 'pipe', 'ignore'] }).trim()), 'verify-artifacts/_desk'); } catch { return; }
  if (/^\s*bash\s+("[^"]*vu\.sh"|\S*vu\.sh)\s+desk-claim\s*$/.test(cmd)) { mkdirSync(desk, { recursive: true }); writeFileSync(resolve(desk, 'OWNER'), sid); return; }
  if (/vu\.sh"?\s+(close|cleanup)\s*$/.test(cmd)) return;
  if (!existsSync(desk)) return;
  let owner = '';
  try { owner = readFileSync(resolve(desk, 'OWNER'), 'utf8').trim(); } catch {}
  if (!owner) return `확인 담당 세션이 없다(${desk.replace(/\\/g, '/')}/OWNER 없음). 에디터를 직접 켜지 않고, desk-claim 으로 스스로 담당이 되지도 않는다(담당은 사용자가 정한 세션만). 커밋을 push 하고 request.md 를 써 둔 뒤(verify-desk 스킬) 사용자에게 "확인 담당 세션 없음(_desk/OWNER)" 이라고 알리고 그 단계는 체크하지 않는다.`;
  if (owner !== sid) return `Unity 에디터는 확인 담당 세션만 쓴다 (verify-desk 스킬). 컴파일·시험·스윕·스크린샷이 필요하면 커밋을 push 하고 ${desk.replace(/\\/g, '/')}/<주제>-<차수>/request.md 를 쓴 뒤 담당 세션에 "[확인 요청] <id> <경로>" 한 줄을 보낸다. 형식은 .claude/skills/verify-desk/SKILL.md. 담당 세션이 없거나 알림에 답이 없으면 기다리지 말고 사용자에게 "확인 담당 세션 응답 없음(_desk/OWNER)" 이라고 알리고 그 단계는 체크하지 않는다.`;
}

// Quoted words and heredocs (commit messages, greps) are not commands. Same length, so places still match cmd.
const mask = s => '_'.repeat(s.length);
const unquoted = cmd => cmd.replace(/<<-?\s*(['"]?)(\w+)\1[\s\S]*?\n\s*\2(?=\s|$)/g, mask).replace(/"(?:\\.|[^"\\])*"|'[^']*'/g, mask);

// On 2026-12-09 the tree was in a shell variable, so the junction went unseen and the main tree's paid assets were deleted: a path that can't be looked at is refused.
function checkRemove(cmd) {
  const bare = unquoted(cmd);
  const nested = /\b(eval|powershell|pwsh|cmd)\b|\b(ba)?sh\s+(-\w*c\b|<<)/.test(bare);
  for (const m of (nested ? cmd : bare).matchAll(/\bworktree\s+remove\b/g)) {
    const from = m.index + m[0].length, end = bare.slice(from).search(/[;&|\n)]/);
    const arg = cmd.slice(from, end < 0 ? undefined : from + end).match(/^\s*(?:--?[\w-]*\s+)*("[^"]*"|'[^']*'|\S+)/)?.[1] ?? '';
    const path = arg.replace(/["']/g, '').replace(/^\/([a-zA-Z])(?=\/)/, '$1:');
    if (!isAbsolute(path) || !existsSync(path))
      return `git worktree remove 에는 지금 있는 작업 트리의 절대 경로를 따옴표로 그대로 적는다 (변수·상대 경로·반복문·xargs 는 안 됨). 훅이 유료 에셋 junction 이 남았는지 볼 수 있어야 한다. 폴더가 이미 없으면 git worktree prune.`;
    const tree = resolve(path);
    const linked = ['Assets/Synty', 'UPackage'].filter(j => { try { return lstatSync(resolve(tree, j)).isSymbolicLink(); } catch { return false; } });
    if (linked.length) return `worktree 를 지우기 전에 junction 부터 끊는다. Windows 의 git worktree remove 는 junction 을 따라가 메인 트리의 유료 에셋을 지운다.
${linked.map(j => `cmd //c rmdir "${resolve(tree, j)}"`).join('\n')}`;
    let branch = '';
    try { branch = execFileSync('git', ['-C', tree, 'branch', '--show-current'], { encoding: 'utf8', stdio: ['ignore', 'pipe', 'ignore'] }).trim(); } catch {}
    const b = branch.replace(/[.*+?^${}()|[\]\\]/g, '\\$&');
    if (branch && !(new RegExp(`branch\\s+(-[dD]|--delete)\\s+(\\S+\\s+)*${b}(\\s|$)`).test(cmd) &&
                    new RegExp(`push\\s+\\S+\\s+(--delete|-d)\\s+(\\S+\\s+)*${b}(\\s|$)`).test(cmd)))
      return `worktree 를 지울 때 그 브랜치(${branch})도 같은 명령에서 로컬·원격 모두 지운다. 먼저 git merge-base --is-ancestor ${branch} origin/dev 로 dev 에 다 들어갔는지 보고, 아니면 사용자에게 알린다.
git worktree remove "${tree}" && git branch -d ${branch} && git push origin --delete ${branch}`;
  }
}

function checkCommand(cmd, sid) {
  const remove = checkRemove(cmd);
  if (remove) return remove;
  if (/^\s*git\s+commit\b/.test(cmd)) return;
  const desk = checkDesk(cmd, sid);
  if (desk) return desk;
  if (/\bgit\b.*\bworktree\s+add\b/s.test(cmd)) { const w = checkNewTree(); if (w) return w; }
  if (!/vu\.sh/.test(cmd)) {
    const cliLaunch = /(^|[\s;&|(`])unity(\.exe)?\s+(--?[\w-]+\s+)*(open|test|build)\b/i.test(cmd);
    const rawLaunch = /-batchmode\b/i.test(cmd) ||
      (/Unity\.exe/i.test(cmd) && /-projectpath/i.test(cmd) && !/Win32_Process|Get-CimInstance|Get-Process|tasklist/i.test(cmd));
    if (cliLaunch || rawLaunch) return EDITOR;
  }
  const other = cmd.match(/git\s+-C\s+("[^"]+"|\S+)\s+(checkout|switch)\b/);
  if (other && resolve(other[1].replace(/"/g, '')).toLowerCase() !== resolve(process.env.CLAUDE_PROJECT_DIR ?? '.').toLowerCase())
    return '다른 작업 트리의 브랜치를 바꾸지 않는다. 그 트리를 쓰는 에이전트가 있다. merge 는 git -C <트리> merge --no-ff 로 한다.';
}

function checkFile(path, text) {
  const p = path.replace(/\\/g, '/');
  if (/(^|\/)docs\/design\//.test(p))
    return 'docs/design/ 은 사람이 쓰는 기획 방향이라 에이전트는 읽기만 한다(새 파일·수정·이동·삭제 모두 안 함). 바꿀 방향이면 기획서(docs/ 의 다른 폴더)에 쓰거나 사용자에게 docs/design 수정을 부탁한다.';
  if (UNITY_YAML.test(p))
    return '씬·프리팹·에셋 YAML 은 직접 고치지 않는다. Unity CLI 로 고친다 (unity command ... 또는 vu.sh eval, verify-unity 스킬 참고).';
  if (/\.cs$/i.test(p) && /\[MenuItem\s*\(/.test(text) && !/\/ToolsWindow\.cs$/.test(p))
    return '새 [MenuItem] 을 만들지 않는다. 프로젝트 메뉴엔 도구 모음 창(Assets/_Project/Scripts/Editor/ToolsWindow.cs) 하나만 두고, 그 창에 분야별 버튼 한 줄로 더한다.';
}

let input = '';
process.stdin.on('data', d => (input += d)).on('end', () => {
  const { tool_name: tool = '', tool_input: ti = {}, session_id: sid = '' } = JSON.parse(input);
  let why;
  if (tool.startsWith('mcp__unityMCP__')) why = 'Unity MCP 는 쓰지 않는다. 에디터 작업은 Unity CLI(unity) 와 verify-unity 스킬의 vu.sh 로 한다.';
  else if (tool === 'EnterWorktree') why = checkNewTree();
  else if (tool === 'Agent' || tool === 'Task') {
    if (ti.isolation === 'worktree') why = checkNewTree();
    if (!why && /^pstack:/.test(ti.subagent_type ?? '') && !/pstack-unity/.test(ti.prompt ?? ''))
      why = 'pstack 에이전트 지시에 .claude/skills/pstack-unity/SKILL.md 의 절대경로를 넣고 "pstack 보다 이 파일 먼저" 라고 쓴다 (검증·PR·커밋 방식이 이 저장소와 다르다).';
  }
  else if (tool === 'Bash' || tool === 'PowerShell') why = checkCommand(ti.command ?? '', sid);
  else if (ti.file_path || ti.notebook_path) {
    const text = [ti.content, ti.new_string, ...(ti.edits ?? []).map(e => e.new_string)].filter(Boolean).join('\n');
    why = checkFile(ti.file_path ?? ti.notebook_path, text);
  }
  if (!why) return;
  process.stderr.write(`차단 (CLAUDE.md 규칙, .claude/hooks/guard.mjs): ${why}\n`);
  process.exit(2);
});
