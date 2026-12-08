import assert from 'node:assert/strict';
import { mkdirSync, mkdtempSync, rmSync, symlinkSync, writeFileSync } from 'node:fs';
import { tmpdir } from 'node:os';
import { join } from 'node:path';
import test from 'node:test';
import { createKnowledge } from '../src/knowledge.mjs';
import { loadConfig } from '../src/config.mjs';

function makeWorkspace({ maxFileBytes = 4096 } = {}) {
  const root = mkdtempSync(join(tmpdir(), 'assistant-kb-'));
  const kb = join(root, 'kb');
  mkdirSync(join(kb, 'sub'), { recursive: true });
  writeFileSync(join(kb, 'a.md'), '# 步骤\n\n第一次进入实验时记录进度。\n', 'utf8');
  writeFileSync(join(kb, 'b.txt'), '# 术语\n\n记录 进度 步骤\n', 'utf8');
  writeFileSync(join(kb, 'sub', 'c.json'), '{"title":"子目录"}\n', 'utf8');
  writeFileSync(join(kb, 'secret.env'), 'TOKEN=abc\n', 'utf8');
  writeFileSync(join(kb, 'bin.md'), Buffer.from([0x23, 0x00, 0x01, 0x02]), 'utf8');
  writeFileSync(join(kb, 'huge.md'), `# 大文件\n\n${'x'.repeat(maxFileBytes + 10)}`, 'utf8');
  mkdirSync(join(root, 'outside'), { recursive: true });
  writeFileSync(join(root, 'outside', 'leak.md'), '# 外部\n\n不应读到\n', 'utf8');

  let linked = false;
  try {
    symlinkSync(join(root, 'outside'), join(kb, 'link'), process.platform === 'win32' ? 'junction' : 'dir');
    linked = true;
  } catch {
    linked = false;
  }

  const config = loadConfig({ LOCALAPPDATA: root });
  config.knowledge = {
    roots: [{ id: 'main', path: 'kb', include: ['**/*.md', '**/*.txt', '**/*.json'], maxFileBytes }],
    maxSnippetBytes: 1024,
    maxReadBytes: 512,
  };
  return { root, kb, config, linked };
}

function withKnowledge(run, options) {
  const workspace = makeWorkspace(options);
  const knowledge = createKnowledge({ config: workspace.config, baseDir: workspace.root });
  try {
    return run({ knowledge, ...workspace });
  } finally {
    rmSync(workspace.root, { recursive: true, force: true });
  }
}

test('kb.list returns relative paths only and skips excluded/banned entries', () => {
  withKnowledge(({ knowledge }) => {
    const list = knowledge.list({ root: 'main' });
    const paths = list.entries.map((entry) => entry.path).sort();
    // bin.md is listed (extension matches, size is small) but rejected on read;
    // secret.env / huge.md never appear.
    assert.deepEqual(paths, ['a.md', 'b.txt', 'bin.md', 'sub/c.json']);
    assert.equal(list.truncated, false);
    assert.equal(JSON.stringify(list).includes('assistant-kb-'), false, 'absolute paths must never leak');
  });
});

test('kb.search requires all terms, prefers name hits and returns line numbers', () => {
  withKnowledge(({ knowledge }) => {
    const both = knowledge.search({ query: '记录 进度' });
    assert.deepEqual(both.hits.map((hit) => hit.path).sort(), ['a.md', 'b.txt']);
    for (const hit of both.hits) assert.ok(hit.line >= 1, 'every hit carries a line number');

    const nameOnly = knowledge.search({ query: 'b.txt' });
    assert.equal(nameOnly.hits[0].path, 'b.txt', 'name hits outrank content hits');

    const miss = knowledge.search({ query: '完全不存在的词' });
    assert.deepEqual(miss.hits, [], 'a miss must not return low-score noise');
  });
});

test('kb.read honours byte limits and reports truncation', () => {
  withKnowledge(({ knowledge }) => {
    const full = knowledge.read({ path: 'a.md' });
    assert.match(full.text, /第一次进入实验/);
    assert.equal(full.truncated, false);

    const clipped = knowledge.read({ path: 'a.md', limit: 10 });
    assert.equal(clipped.truncated, true);
    assert.ok(Buffer.byteLength(clipped.text) <= 10);
  });
});

test('path traversal is denied', () => {
  withKnowledge(({ knowledge }) => {
    assert.throws(() => knowledge.read({ path: '../../outside/leak.md' }), (error) => error.code === 'assistant.kb_denied');
    assert.throws(() => knowledge.read({ path: 'C:/Windows/win.ini' }), (error) => error.code === 'assistant.kb_denied');
  });
});

test('symlink or junction escape is denied', (t) => {
  const workspace = makeWorkspace();
  try {
    if (!workspace.linked) {
      t.skip('platform refuses to create links in this environment');
      return;
    }
    const knowledge = createKnowledge({ config: workspace.config, baseDir: workspace.root });
    assert.throws(
      () => knowledge.read({ path: 'link/leak.md' }),
      (error) => error.code === 'assistant.kb_denied',
    );
  } finally {
    rmSync(workspace.root, { recursive: true, force: true });
  }
});

test('extension outside the include list is denied even when the file exists', () => {
  withKnowledge(({ knowledge }) => {
    assert.throws(() => knowledge.read({ path: 'secret.env' }), (error) => error.code === 'assistant.kb_denied');
  });
});

test('oversized and binary files are denied', () => {
  withKnowledge(({ knowledge }) => {
    assert.throws(() => knowledge.read({ path: 'huge.md' }), (error) => error.code === 'assistant.kb_denied');
    assert.throws(() => knowledge.read({ path: 'bin.md' }), (error) => error.code === 'assistant.kb_denied');
  });
});

test('no usable root answers kb_miss instead of throwing an internal error', () => {
  const root = mkdtempSync(join(tmpdir(), 'assistant-kb-empty-'));
  try {
    const config = loadConfig({ LOCALAPPDATA: root });
    config.knowledge = { roots: [{ id: 'main', path: 'missing-dir', include: ['**/*.md'] }], maxSnippetBytes: 1024, maxReadBytes: 512 };
    const knowledge = createKnowledge({ config, baseDir: root });
    assert.equal(knowledge.roots()[0].fileCount, 0);
    assert.throws(() => knowledge.search({ query: 'x' }), (error) => error.code === 'assistant.kb_miss');
  } finally {
    rmSync(root, { recursive: true, force: true });
  }
});
