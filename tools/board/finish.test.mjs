// node --test tools/board/finish.test.mjs
import test from 'node:test';
import assert from 'node:assert/strict';
import { edit, parse } from './finish.mjs';

const BODY = '## 요청\r\n- 가\r\n\r\n## 흐름\r\n- [x] 하나\r\n- [ ] 구현: 검증 (1-1)\r\n- [ ] 사용자: 보기\r\n\r\n## 관련\r\n- 끝';

test('every section lands in its place', () => {
  const s = parse('## 요청\n- 나\n\n## 체크\n검증 (1-1) => 통과. {h}\n## 흐름\n- [ ] 사용자: 확인\n## 확인\n묶음\n- [ ] 보기 좋다\n## 상태\n사용자 대기\n');
  assert.equal(edit(BODY, s), '## 요청\n- 가\n- 나\n\n## 흐름\n- [x] 하나\n- [x] 구현: 검증 (1-1) 통과. {h}\n- [ ] 사용자: 보기\n- [ ] 사용자: 확인\n\n## 확인\n\n묶음\n- [ ] 보기 좋다\n\n## 관련\n- 끝');
});

test('a new check goes above the ones already there', () => {
  assert.equal(edit('## 흐름\n- [ ] 가\n\n## 확인\n\n옛것\n', { 확인: '새것' }), '## 흐름\n- [ ] 가\n\n## 확인\n\n새것\n\n옛것\n');
});

test('a box that is missing, done already or in two places stops it', () => {
  for (const find of ['없는 글', '하나', '- [ ]']) assert.throws(() => edit(BODY, { 체크: find }), /군데/);
});

test('typos in the input stop it', () => {
  assert.throws(() => parse('## 커밋글\nx'), /모르는 칸/);
  assert.throws(() => parse('글\n## 커밋\nx'), /앞에 글/);
  assert.throws(() => parse('## 댓글\n\n## dev\n'), /비었다/);
  assert.throws(() => parse('## 상태\n대기'), /상태는/);
  assert.deepEqual(parse('## dev\n'), { dev: '' });
});
