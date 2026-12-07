#!/usr/bin/env node
// check-ui.mjs：ui-mockups 静态门禁，单一入口。
//   node Docs/ui-mockups/tools/check-ui.mjs              跑全部规则，通过输出 [OK] gate: passed
//   node Docs/ui-mockups/tools/check-ui.mjs --self-test  负例自检：每条规则必须能检出自己的负例
// 退出码：0 通过；1 有阻断项或自检失败；2 缺输入（扫到 0 个文件也算红，不得假绿）。
import fs from 'node:fs';
import path from 'node:path';
import url from 'node:url';
import vm from 'node:vm';

const ROOT = path.resolve(path.dirname(url.fileURLToPath(import.meta.url)), '..');
const decode = (s) => s.replace(/&#x([0-9a-f]+);/gi, (_, h) => String.fromCodePoint(parseInt(h, 16))).replace(/&#(\d+);/g, (_, d) => String.fromCodePoint(+d));
const lineOf = (t, i) => t.slice(0, i).split('\n').length;
const strip = (t) => t.replace(/<!--[\s\S]*?-->/g, (m) => m.replace(/[^\n]/g, ' ')).replace(/<(script|style)[\s\S]*?<\/\1>/gi, (m) => m.replace(/[^\n]/g, ' '));
const hits = (t, re, f) => { const o = []; for (const m of t.matchAll(re)) o.push(f(m)); return o; };

// 每条规则：run(file, text, ctx) -> [{line, msg}]；level: block 阻断 / warn 仅提示
const RULES = [
  { id: 'R-EXT', level: 'block', what: '外链 / CDN', run: (f, t) => hits(t, /(?:(?:src|href)\s*=\s*["']\s*|url\(\s*["']?|@import\s+(?:url\()?["']?)(?:https?:)?\/\/[^\s"')]+/gi, (m) => ({ line: lineOf(t, m.index), msg: m[0].trim().slice(0, 70) })) },
  { id: 'R-EMOJI', level: 'block', what: 'emoji', run: (f, t) => hits(decode(t), /\p{Extended_Pictographic}|\uFE0F/gu, (m) => ({ line: lineOf(decode(t), m.index), msg: 'U+' + m[0].codePointAt(0).toString(16).toUpperCase() })) },
  { id: 'R-PATH', level: 'block', what: '本机绝对路径', run: (f, t) => hits(t, /[A-Za-z]:\\\\?|\/Users\/|\/home\/\w|file:\/\//g, (m) => ({ line: lineOf(t, m.index), msg: m[0] })) },
  { id: 'R-TOKEN', level: 'block', what: '未登记令牌（var 引用了没有定义的变量）', run: (f, t, c) => {
    const own = f.endsWith('.css') ? c.all : new Set(hits(t, /(--[\w-]+)\s*:/g, (m) => m[1]));
    return hits(t, /var\(\s*(--[\w-]+)\s*\)/g, (m) => m[1]).map((n, k) => ({ n, k })).filter(({ n }) => !c.defined.has(n) && !own.has(n))
      .map(({ n }) => ({ line: lineOf(t, t.indexOf('var(' + n)), msg: n })); } },
  { id: 'R-BAL', level: 'block', what: '标签不平衡', run: (f, t) => {
    if (!f.endsWith('.html')) return []; const s = strip(t), o = [];
    for (const g of ['div', 'section', 'aside', 'header', 'footer', 'main', 'nav', 'table', 'ul', 'ol', 'dl', 'button']) {
      const a = (s.match(new RegExp('<' + g + '[\\s>]', 'g')) || []).length, b = (s.match(new RegExp('</' + g + '>', 'g')) || []).length;
      if (a !== b) o.push({ line: 1, msg: `<${g}> 开 ${a} / 闭 ${b}` }); } return o; } },
  { id: 'R-REF', level: 'block', what: '悬空本地引用', run: (f, t, c) => hits(t, /(?:(?:src|href)\s*=\s*["']|url\(\s*["']?)(?!https?:|data:|mailto:|#|%23|\/\/)([^"')\s#?]+)/gi, (m) => m[1]).filter((p) => !c.exists(f, p)).map((p) => ({ line: lineOf(t, t.indexOf(p)), msg: p })) },
  { id: 'R-GLASS', level: 'block', what: '玻璃材质判据（M0）', run: (f, t) => {
    const o = []; if (f === 'tokens.css') { const m = t.match(/--glass-fill:\s*rgba\([^)]*,\s*([.\d]+)\)/); if (!m || parseFloat(m[1]) > 0.55) o.push({ line: 1, msg: '--glass-fill 不透明度须 <= .55，现为 ' + (m ? m[1] : '缺失') }); if (!/--glass-rim:/.test(t)) o.push({ line: 1, msg: '缺 --glass-rim' }); }
    if (f === 'components.css' && !/var\(--glass-rim\)/.test(t)) o.push({ line: 1, msg: '组件未使用 --glass-rim，边缘高光回到多层叠加' }); return o; } },
  { id: 'R-JS', level: 'block', what: '脚本语法错误（.js 与页内内联脚本）', run: (f, t) => {
    const src = f.endsWith('.js') ? [[t, 1]] : f.endsWith('.html') ? [...t.matchAll(/<script(?![^>]*\bsrc=)[^>]*>([\s\S]*?)<\/script>/gi)].map((m) => [m[1], lineOf(t, m.index)]) : [];
    const o = []; for (const [code, line] of src) { try { new vm.Script(code); } catch (e) { o.push({ line, msg: e.message }); } } return o; } },
  { id: 'R-FOOT', level: 'warn', what: '整页缺“桥消息”页脚标注', run: (f, t) => /^page-(?!states|safe|bars|modal|browse|static|stepped)/.test(f) && !/桥消息/.test(t) ? [{ line: 1, msg: '页脚未标注来源 / 数据 / 桥消息' }] : [] }
];

function runAll(files, tokens, exists) {
  const defined = new Set(); for (const [f, t] of files) if (f.endsWith('.css')) for (const m of t.matchAll(/(--[\w-]+)\s*:/g)) defined.add(m[1]);
  const all = new Set(defined); for (const [, t] of files) for (const m of t.matchAll(/(--[\w-]+)\s*:/g)) all.add(m[1]);
  const out = [];
  for (const [f, t] of files) for (const r of RULES) for (const h of r.run(f, t, { defined, all, exists })) out.push({ id: r.id, level: r.level, f, ...h });
  return out;
}

function selfTest() {
  const css = ['tokens.css', ':root{--bg:#000;--glass-fill:rgba(1,1,1,.46);--glass-rim:linear-gradient(red,red);}'];
  const comp = ['components.css', '.a{background:var(--glass-rim)}'];
  const neg = {
    'R-EXT': ['x.html', '<link rel="stylesheet" href="https://cdn.example.com/a.css"><div></div>'],
    'R-EMOJI': ['x.html', '<div>&#9654;</div>'],
    'R-PATH': ['x.html', '<div>C:\\Project\\a</div>'],
    'R-TOKEN': ['x.html', '<div style="color:var(--fg-typo)"></div>'],
    'R-BAL': ['x.html', '<div><div></div>'],
    'R-REF': ['x.html', '<a href="./nope.html">a</a><div></div>'],
    'R-JS': ['x.html', '<div></div><script>var a = ;</script>'],
    'R-FOOT': ['page-x.html', '<div></div>']
  };
  let bad = 0;
  const clean = runAll([css, comp, ['page-ok.html', '<div style="color:var(--bg)">桥消息</div>']], null, () => true);
  if (clean.length) { bad++; console.log('[FAIL] self-test: 干净样例不应有任何命中', clean.map((x) => x.id).join(',')); }
  for (const [id, fx] of Object.entries(neg)) { const r = runAll([css, comp, fx], null, () => false); if (!r.some((x) => x.id === id)) { bad++; console.log('[FAIL] self-test: ' + id + ' 未检出其负例'); } }
  const g1 = runAll([['tokens.css', ':root{--glass-fill:rgba(1,1,1,.74);--glass-rim:x}'], comp], null, () => true);
  if (!g1.some((x) => x.id === 'R-GLASS')) { bad++; console.log('[FAIL] self-test: R-GLASS 未检出高不透明度'); }
  const total = Object.keys(neg).length + 1;
  console.log(bad ? `[FAIL] self-test: ${bad} 项未通过` : `[OK] self-test: ${total}/${total} 负例全部检出，干净样例无命中`);
  return bad ? 1 : 0;
}

function main() {
  if (process.argv.includes('--self-test')) process.exit(selfTest());
  const names = fs.existsSync(ROOT) ? fs.readdirSync(ROOT).filter((n) => /\.(html|css|js)$/.test(n)) : [];
  if (!names.includes('tokens.css') || !names.includes('components.css') || !names.some((n) => n.endsWith('.html'))) { console.log('[FAIL] gate: 缺输入（tokens.css / components.css / 至少一个 html），不得假绿'); process.exit(2); }
  const files = names.map((n) => [n, fs.readFileSync(path.join(ROOT, n), 'utf8')]);
  const exists = (f, p) => fs.existsSync(path.resolve(ROOT, p));
  const res = runAll(files, null, exists), blocks = res.filter((r) => r.level === 'block'), warns = res.filter((r) => r.level === 'warn');
  for (const r of blocks) console.log(`[FAIL] ${r.id} ${r.f}:${r.line} ${r.msg}`);
  for (const r of warns) console.log(`[WARN] ${r.id} ${r.f} ${r.msg}`);
  console.log(`扫描 ${files.length} 个文件，规则 ${RULES.length} 条，阻断 ${blocks.length}，提示 ${warns.length}`);
  if (blocks.length) { console.log('[FAIL] gate: ' + blocks.length + ' 项阻断'); process.exit(1); }
  console.log('[OK] gate: passed');
}
main();
