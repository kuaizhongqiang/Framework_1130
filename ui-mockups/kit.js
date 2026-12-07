/* kit.js：会话类页面的装配器（评审用，不是产品代码）。
   坐标与尺寸取 1920×1080 设计基准，来源见 page-safe / page-bars；样式在 components.css 的 k-* 段。
   分层：z0 Unity 画布，z1 Unity 自绘 HUD，z2 web 浮窗与浮条，z3 弹窗，z4 轻反馈。 */
(function () {
  var LAB = ['z0 · UNITY 画布', 'z1 · UNITY 自绘 HUD', 'z2 · WEB 浮窗与浮条', 'z3 · WEB 弹窗', 'z4 · WEB 轻反馈'];
  var o = function (x, y, w, h, r, k) { return '<i class="o' + (k || '') + '" style="--x:' + x + '%;--y:' + y + '%;--w:' + w + '%;' + (h ? '--h:' + h + '%;' : '') + (r ? '--r:' + r + ';' : '') + '"></i>'; };
  var SCENES = {
    valve: o(50, 58, 44, 11, '6px') + o(50, 44, 15, 20, '48% 48% 40% 40%') + o(50, 33, 2.2, 12, '3px') + o(50, 27, 17, 6, 0, ' o--ring'),
    rack: o(50, 70, 34, 4, '4px') + o(50, 36, 26, 34, '10px') + o(50, 41, 14, 0, '50%', ' o--ring o--sq') + o(73, 60, 16, 3, '2px') + o(73, 64, 16, 3, '2px')
  };
  // own：w 为 web 渲染，u 为 Unity 渲染；角色透镜打开时按它画框
  function box(s, cls, inner, own, lab, at) { return '<div class="k-f ' + cls + '" data-own="' + own + '" ' + (at || '') + ' style="' + s + '"><i class="own own--' + own + '">' + lab + '</i>' + inner + '</div>'; }
  var W = function (s, inner, lab, cls) { return box(s, 'panel k-w ' + (cls || ''), inner, 'w', 'WEB · ' + lab); };
  var CUR = { c: {} };
  var col = function (id, d) { return CUR.c[id] === undefined ? !!d : CUR.c[id]; };
  var head = function (t, tag, c, cid) { return '<div class="k-h">' + t + '<span class="tag tag--' + (c || 'plain') + '">' + tag + '</span>' + (cid ? '<button class="k-x" type="button" title="收起 · Esc" aria-label="收起' + t + '">&#8722;</button>' : '') + '</div>'; };
  // 可收起浮窗的统一壳：展开为面板，收起为 240×60 胶囊，锚点不变；DOM 不重建，选中项与进度不丢
  function CF(id, s, t, tag, tc, body, lab, dflt, up) {
    var cap = '<div class="k-capc" tabindex="0" role="button" aria-label="展开' + t + '"><span>' + t + '</span><span class="tag tag--' + tc + '">' + tag + '</span><i class="k-ar">' + (up ? '&#9650;' : '&#9660;') + '</i></div>';
    return box(s, 'panel k-w' + (col(id, dflt) ? ' is-c' : ''), cap + head(t, tag, tc, id) + body, 'w', 'WEB · ' + lab, 'data-cid="' + id + '"');
  }
  var rail = function (s) {
    var h = '', i, c = s === 'end' ? 7 : 3;
    for (i = 1; i <= 6; i++) {
      var d = i < c;
      h += i === c ? '<b class="cur"' + (s === 'pause' ? ' data-w' : '') + '>' + i + ' 拆卸盖板' + (s === 'pause' ? ' · 已暂停' : '') + '</b>' : '<i class="sd" data-s="' + (d ? 'done' : '') + '">' + (d ? '&#10003;' : i) + '</i>';
      if (i < 6) h += '<u class="sl" data-s="' + (d ? 'done' : '') + '"></u>';
    }
    return h;
  };
  var STEPS = [['done', '识别设备'], ['done', '断电确认'], ['on', '拆卸盖板'], ['', '检查接线'], ['', '复位盖板'], ['', '通电测试']];
  var B = {
    title: function () { return [2, W('left:25px;top:25px;height:48px', '<span class="mk">F</span><b>Framework_1130</b><i class="sp"></i><span>器件展示</span>', '标题条', 'k-bar')]; },
    func: function () { return [2, W('right:40px;top:40px;height:40px', '<span class="fi"><i class="live"></i>桥 12 ms</span><i class="sp"></i><span class="fi" tabindex="0">帮助</span><i class="sp"></i><span class="fi" tabindex="0">设置</span><i class="sp"></i><span class="fi" tabindex="0">退出</span>', '功能条', 'k-bar')]; },
    rail: function (c) { return [2, W('left:580px;top:25px;width:760px;height:60px;padding:0 24px', rail(c.s), '步骤轨，来自 step.enter', 'k-bar')]; },
    view: function () { return [2, W('right:40px;top:150px;height:36px', '<div class="vs"><span data-on tabindex="0">环绕</span><span tabindex="0">漫游</span></div>', '视图控制', 'k-bar k-bar0')]; },
    proc: function (c) {
      var st = c.items || STEPS, n = 0; st.forEach(function (x) { if (x[0] === 'done') n++; });
      var rows = st.map(function (x, i) { return '<div class="k-st" data-s="' + x[0] + '" tabindex="0"><i>' + (x[0] === 'done' ? '&#10003;' : i + 1) + '</i><span>' + x[1] + '</span>' + (x[0] === 'on' ? '<em>进行中</em>' : '') + '</div>'; }).join('');
      return [2, CF('proc', 'left:25px;top:220px;width:320px;height:' + (c.h || 500) + 'px', c.title || '步骤进程', (n + 1) + ' / ' + st.length, 'brand', '<div class="k-b">' + rows + '<div class="k-sk"><i class="sk" style="--w:90%"></i><i class="sk" style="--w:64%"></i></div></div><div class="k-ft"><span>进度</span><div class="bar"><div class="bar__fill" style="--w:' + Math.round(n / st.length * 100) + '%"></div></div></div>', '步骤进程，内容来自 units JSON', c.col)];
    },
    list: function (c) { return [2, CF('list', 'left:25px;top:220px;width:320px;height:' + (c.h || 500) + 'px', '设备组成', '1 / ' + c.items.length, 'plain', '<div class="k-b">' + c.items.map(function (x, i) { return '<div class="k-st" data-s="' + (i ? '' : 'on') + '" tabindex="0"><i>' + (i + 1) + '</i><span>' + x + '</span><em>CAM-0' + (i + 1) + '</em></div>'; }).join('') + '</div>', '设备列表，来自 equipment JSON', c.col)]; },
    detail: function (c) { return [2, CF('detail', 'right:25px;top:220px;width:300px;height:' + (c.h || 440) + 'px', c.name, 'picked', 'info', '<dl class="k-kv">' + c.rows.map(function (r) { return '<dt>' + r[0] + '</dt><dd>' + r[1] + '</dd>'; }).join('') + '</dl><p class="k-rd">' + c.text + '</p>', '详情，对象 id 由 Unity 回传', c.col)]; },
    tool: function (c) { var t = ['扳手', '螺丝刀', '万用表', '压力表', '卷尺', '手套']; return [2, CF('tool', 'right:25px;top:220px;width:240px;height:' + (c.h || 520) + 'px', '工具', '扳手', 'plain', '<div class="k-b"><div class="k-tl">' + t.map(function (x, i) { return '<div' + (i ? '' : ' data-on') + ' tabindex="0">' + x + '</div>'; }).join('') + '</div></div>', '工具，选中项经 command 回 Unity', c.col)]; },
    tips: function (c) { return [2, CF('tips', 'right:25px;bottom:25px;width:720px;height:250px', '提示', '4 条', 'info', '<div class="k-b"><div class="k-tp">按住左键旋转视角，滚轮缩放。</div><div class="k-tp">点击盖板螺丝，逐个拆卸。</div><div class="k-tp" data-w>拆卸前确认已断电并挂牌。</div><div class="k-tp" data-w>不要用手直接接触裸露端子。</div></div>', '提示', !c.open, true)]; },
    cap: function (c) { return [2, W('left:600px;bottom:25px;width:720px;height:64px', c.text, '字幕，来自步骤数据', 'k-sub')]; },
    toast: function () { return [4, W('left:710px;top:100px;width:500px', '<span class="k-ico">&#10003;</span><div><b>步骤完成</b><small>观察手轮与阀杆</small></div>', '轻反馈，不进状态机', 'k-ts')]; },
    modal: function () { return [3, '<div class="k-scrim"></div>' + W('left:620px;top:390px;width:680px;height:300px', '<div class="k-b" style="padding:30px 36px"><b style="font-size:28px;color:var(--fg)">退出实训？</b><p>当前进度会保存，下次可从第 3 步继续。</p></div><div class="k-mf"><button class="btn btn--ghost" type="button">取消</button><button class="btn btn--primary" type="button">退出</button></div>', '弹窗，遮罩锁舞台输入', 'k-md')]; },
    'u-outline': function (c) { return [1, '<div class="u-x k-uo" data-own="u" style="' + (c.s || 'left:790px;top:282px;width:340px;height:84px;border-radius:50%') + '"><i class="own own--u">UNITY · 拾取描边</i></div>']; },
    'u-label': function (c) { return [1, '<div class="u-x k-ul" data-own="u" style="' + (c.s || 'left:1150px;top:262px') + '"><i class="own own--u">UNITY</i>' + c.t + '</div>']; },
    'u-mini': function () { return [1, '<div class="u-x k-um" data-own="u"><i class="own own--u">UNITY · 小地图</i><span>MAP</span></div>']; },
    'u-fps': function () { return [1, '<div class="k-fps">1920×1080 · 60 fps · WebGL2</div>']; }
  };

  // ───── 第 2 批：web 为主角的页面（启动 / 主菜单 / 单元）。Unity 画布退到背景或预览窗，web 的面压在上面 ─────
  var T = function (t, c) { return '<span class="tag tag--' + (c || 'plain') + '">' + t + '</span>'; };
  var sk = function (w, h) { return '<i class="sk" style="--w:' + w + '%;--h:' + (h || 14) + 'px"></i>'; };
  var catChip = function (S) { var m = { ok: ['ok', 'catalog 已加载 · v1 · 6 个片段'], load: ['info', 'catalog 读取中'], empty: ['plain', 'catalog 为空'], fail: ['danger', 'catalog 解析失败'], deg: ['warn', '素材缺失 · 2 项'] }[S.st] || ['ok', 'catalog 已加载']; return T(m[1], m[0]) + T('bridge ok · 12 ms', 'ok'); };
  B.hdr = function (c, S) { return [2, box('left:0;top:0;right:0;height:72px', 'k-hdr', (c.back ? '<span class="k-back" tabindex="0">&#8249; ' + c.back + '</span>' : '') + '<span class="mk">F</span><b>Framework_1130</b>' + (c.sub ? '<i class="sp"></i><span>' + c.sub + '</span>' : '') + '<span class="k-sp"></span>' + (c.chips === 'cat' ? catChip(S) : (c.chips || '')), 'w', 'WEB · 顶栏')]; };
  B.vig = function () { return [2, '<div class="k-vig" data-own="w"><i class="own own--w">WEB · 渐变保可读，不改 Unity 画面</i></div>']; };
  B.pv = function (c) { return [1, '<div class="k-pv u-x" data-own="u" style="' + c.s + '"><i class="own own--u">UNITY · 三维预览，不是 DOM</i></div>']; };

  B.boot = function (c, S) {
    var st = S.st, N = [['DataManager', '读取 catalog.json'], ['AssetsManager', 'manifest 与 sha256 对账'], ['ConnectionManager', '桥握手 bridge.hello'], ['SceneManager', '装载场景'], ['CameraManager', '相机就绪']];
    var seq = { run: 'ddrww', ok: 'ddddd', fail: 'fssss', to: 'ddtss' }[st];
    var det = { run: ['就绪', '就绪', '等待桥握手', '排队', '排队'], ok: ['就绪', '就绪', '握手完成', '就绪', '就绪'], fail: ['404', '已跳过', '已跳过', '已跳过', '已跳过'], to: ['就绪', '就绪', '8 s 无响应', '已跳过', '已跳过'] }[st];
    var ms = ['12 ms', '38 ms', '', '', ''], G = { d: '&#10003;', r: '', w: '', f: '&#215;', t: '!', s: '&#8212;' };
    var pct = { run: 64, ok: 100, fail: 24, to: 52 }[st], bc = { run: '', ok: ' bar__fill--ok', fail: ' bar__fill--danger', to: ' bar__fill--warn' }[st];
    var ttl = { run: '正在加载任务目录与三维资源', ok: '准备就绪', fail: '启动失败', to: '桥握手超时' }[st];
    var rows = N.map(function (n, i) { var s = seq.charAt(i); return '<div class="k-bt" data-s="' + s + '"><i>' + G[s] + '</i><b>' + n[0] + '</b><span>' + n[1] + '</span><em>' + det[i] + '</em><code>' + (s === 'd' ? ms[i] : '') + '</code></div>'; }).join('');
    var act = { run: '', ok: '<div class="k-act"><button class="btn btn--primary btn--lg" type="button">进入</button><span>5 个管理器按序就绪 · 用时 1.8 s</span></div>',
      fail: '<div class="k-err"><div>' + T('Fatal', 'danger') + '<b>任务目录缺少必需文件，启动已中止</b></div><p>页面不白屏，也不「尽量加载」。</p><dl class="k-kv2"><dt>文件</dt><dd>clips/demo.intro.c1.json · 404 Not Found</dd><dt>期望路径</dt><dd>StreamingAssets/Config/clips/</dd><dt>当前来源</dt><dd>StreamingAssetsSource</dd><dt>manifest 记录</dt><dd>sha256 8a3f…c21d</dd></dl><div class="k-act"><button class="btn btn--ghost" type="button">复制诊断信息</button><button class="btn btn--primary" type="button">重试</button></div></div>',
      to: '<div class="k-err k-err--w"><div>' + T('降级', 'warn') + '<b>桥握手 8 s 无响应</b></div><p>可按最小能力集进入：仅 web 内容可用，三维操作暂不可用。</p><div class="k-act"><button class="btn btn--ghost" type="button">重试握手</button><button class="btn btn--primary" type="button">按最小能力集进入</button></div></div>' }[st];
    var left = '<div class="k-bb"><span class="mk k-mk2">F</span><div><b>Framework_1130</b><small>低压电气实训平台 · 第五代框架</small></div></div><h2 class="k-h2">' + ttl + '</h2><div class="k-pg"><div class="bar bar--thick"><div class="bar__fill' + bc + '" style="--w:' + pct + '%"></div></div><span>' + pct + '%</span></div><div class="k-bts">' + rows + '</div>' + act + '<div class="k-bf">build 20261201.1 · schemaVersion 1 · dataVersion 9f3c…a11e</div>';
    var slot = '<div class="k-slot u-x" data-own="u" style="left:1100px;top:170px;width:600px;height:338px"><i class="own own--u">UNITY · 画布槽</i>' + (st === 'ok' || st === 'to' ? '<div class="scene">' + SCENES.valve + '</div>' : '<span>' + (st === 'fail' ? '已中止，画布未装载' : 'Unity 尚未装载') + '</span>') + '</div>';
    var cap = W('left:1100px;top:526px;width:600px', '<b>' + { run: 'Unity 画布 · 装载中', ok: 'Unity 画布 · 已就绪', fail: 'Unity 画布 · 未装载', to: 'Unity 画布 · 已装载，桥未握手' }[st] + '</b><small>Unity 就绪前，这一页完全由 web 承担：目录、对账、错误都在这里说清楚。</small>', '启动说明', 'k-c2');
    return [2, W('left:240px;top:130px;width:800px;height:830px', left, '启动页，Unity 就绪前的唯一界面', 'k-bp') + slot + cap];
  };

  B.home = function (c, S) {
    var st = S.st, first = S.v === 1, L = st === 'load', E = st === 'empty', F = st === 'fail', D = st === 'deg';
    var stat = function (n, u, l) { return '<div class="k-stat">' + (L ? sk(70, 40) : '<b>' + n + (u ? '<i>' + u + '</i>' : '') + '</b>') + '<small>' + l + '</small></div>'; };
    var stats = first ? [['0', '', '本周实训'], ['0.0', 'h', '累计时长'], ['—', '', '完成率']] : [['3', '', '本周实训'], ['4.2', 'h', '累计时长'], ['68', '%', '完成率']];
    var resume = L ? '<div class="panel k-rc">' + sk(26, 16) + sk(54, 30) + sk(70, 16) + sk(100, 6) + '</div>'
      : E ? '<div class="panel k-rc k-emp"><b>暂无课程</b><p>catalog.units 为空。请检查 StreamingAssets/Config/catalog.json，并运行数据门禁。</p><code>units = []</code></div>'
      : F ? '<div class="panel k-rc k-emp k-emp--d">' + T('解析失败', 'danger') + '<b>目录无法读取</b><p>catalog.json:14:9 缺少逗号。已回退到上次成功的缓存，内容可能是旧版。</p><div class="k-btns"><button class="btn btn--ghost" type="button">复制诊断信息</button><button class="btn btn--primary" type="button">重试</button></div></div>'
      : first ? '<div class="panel k-rc"><div class="k-ct">' + T('推荐起点', 'info') + '</div><b class="k-rt">器件展示 · 阀门</b><span class="k-rm">stepped · 3 步 · 约 6 分钟</span><div class="k-btns"><button class="btn btn--primary btn--lg" type="button">开始实训</button><button class="btn btn--ghost btn--lg" type="button">查看全部</button></div></div>'
      : '<div class="panel k-rc"><div class="k-ct">' + T('上次中断', 'brand') + '<span class="k-rm">12 分钟前</span></div><b class="k-rt">器件展示 · 阀门</b><span class="k-rm">第 2 步 / 共 3 步 · 观察手轮与阀杆</span><div class="bar"><div class="bar__fill" style="--w:66%"></div></div><div class="k-btns"><button class="btn btn--primary btn--lg" type="button">继续实训</button><button class="btn btn--ghost btn--lg" type="button">从头开始</button></div></div>';
    var ent = function (n, t, s, a) { return '<div class="panel k-en" tabindex="0"><span class="k-no">' + n + '</span><div><b>' + t + '</b><small>' + (L ? sk(60, 12) : s) + '</small></div>' + T(a) + '</div>'; };
    var C = [['器件展示 · 阀门', 'stepped · 3 步 · 演示片段', '进行中', 'brand', 66, '阀'], ['结构认知 · 断路器', 'static · 2 步 · 用时 03:40', '已完成', 'ok', 100, '断'], ['原理演示 · 接触器', 'browse · 4 项 · 需前置片段', '未开始', 'plain', 0, '接'], ['考核 · 接线判定', 'quiz · 10 题 · 素材缺失降级', '暂未开放', 'warn', 0, '考']];
    var cards = E ? '' : C.map(function (x, i) {
      if (L) return '<div class="panel k-cd"><i class="sk k-cv0"></i><div class="k-ci">' + sk(70, 18) + sk(50, 12) + sk(100, 4) + '</div></div>';
      var off = i === 3 || F;
      return '<div class="panel k-cd' + (off ? ' is-off' : '') + '" tabindex="0">' + (D ? '<span class="k-cv k-cv--t">' + x[5] + '</span>' : '<span class="k-cv" style="--hue:' + (170 + i * 36) + '"></span>') + '<div class="k-ci"><div class="k-ct"><b>' + x[0] + '</b>' + T(F ? '缓存 · 旧版' : x[2], F ? 'plain' : x[3]) + '</div><small>' + x[1] + (D ? ' · 缺封面' : '') + '</small><div class="bar"><div class="bar__fill" style="--w:' + (first ? 0 : x[4]) + '%"></div></div></div></div>';
    }).join('');
    var col = '<div class="k-kick">CONTINUE</div><h1 class="k-h1">' + (first ? '开始你的第一个实训' : '继续你的实训') + '</h1><p class="k-lead">' + (L ? sk(60, 20) : first ? '选择一个入口开始。' : '选择一个入口，或从上次中断的步骤继续。') + '</p>' + resume + '<div class="k-ens">' + ent('01', '单元与项目', E ? '暂无片段' : '6 个片段 · 4 个已完成', '进入') + ent('02', '学习记录', first ? '还没有记录' : '最近一次 2026-11-30', '查看') + '</div>';
    return [2, box('left:96px;top:110px;width:860px;height:690px', 'k-col0', col, 'w', 'WEB · 主菜单，目录来自 catalog.json') + box('left:1060px;top:120px;width:764px', 'k-stats', stats.map(function (s) { return stat(s[0], s[1], s[2]); }).join(''), 'w', 'WEB · 统计，加载前不显示数字') + W('left:1010px;top:690px', '<span class="live"></span>三维预览 · 器件展示 · 阀门', '预览说明', 'k-chip') + (E ? '' : box('left:96px;top:820px;width:1728px;height:190px', 'k-cds', cards, 'w', 'WEB · 片段卡，顺序由 order 字段决定'))];
  };

  B.unit = function (c, S) {
    var st = S.st, L = st === 'load', E = st === 'empty', F = st === 'fail', D = st === 'deg', sel = Math.min(S.sel || 0, 3);
    var U = [['01', '安全用电', 4], ['02', '低压电器', 6], ['03', '控制电路', 5], ['04', '故障排查', 3]];
    var CL = [['02-01', '进行中', 'brand', '器件展示 · 阀门', 'stepped · 3 步 · 约 6 分钟', '第 2 步 / 3', '继续', 66, '认识阀体结构，观察手轮与阀杆，记录阀门当前是开还是关。', '无'], ['02-02', '已完成', 'ok', '结构认知 · 断路器', 'static · 2 步 · 用时 03:40', '满分 100', '重做', 100, '认识断路器的外部结构与各接线端子。', '无'], ['02-03', '未开始', 'plain', '原理演示 · 接触器', 'browse · 4 项 · 约 8 分钟', '需先完成 02-01', '开始', 0, '逐项浏览接触器的吸合与释放过程。', '02-01'], ['02-04', D ? '暂未开放' : '未开始', D ? 'warn' : 'plain', '考核 · 接线判定', D ? 'quiz · 10 题 · 题库未就绪' : 'quiz · 10 题 · 约 12 分钟', D ? 'quiz/q1 缺席' : '须先完成 02-03', D ? '只读' : '开始', 0, '根据所学判定接线是否正确。', '02-03']];
    var side = '<div class="k-ph2">Units · 单元</div>' + U.map(function (u, i) { return '<div class="k-us" data-s="' + (i === 1 ? 'on' : '') + '" tabindex="0"><span>' + u[0] + '</span><b>' + u[1] + '</b>' + (F && i === 1 ? T('悬空', 'danger') : '<em>' + u[2] + '</em>') + '</div>'; }).join('') + '<p class="k-fn">单元与片段都来自 catalog.json；顺序由 order 字段决定，页面不排序。</p>';
    var rows = L ? [0, 1, 2, 3].map(function () { return '<div class="k-ur"><i class="sk k-cv0"></i><div class="k-ui">' + sk(46, 18) + sk(70, 12) + '</div></div>'; }).join('')
      : E ? '<div class="k-emp2"><b>本单元暂无项目</b><p>clips = []，没有可进入的片段。</p><button class="btn btn--ghost" type="button">返回主菜单</button></div>'
      : F ? '<div class="k-emp2 k-emp2--d">' + T('悬空引用', 'danger') + '<b>单元文件缺失</b><p>catalog.json 引用了 units/lv-basic.json，但文件不存在（404）。请运行数据门禁定位。</p><code>dangling ref · units/lv-basic.json</code></div>'
      : CL.map(function (r, i) { var off = D && i === 3; return '<div class="k-ur' + (i === sel ? ' is-sel' : '') + (off ? ' is-off' : '') + '" data-i="' + i + '" tabindex="0"><span class="k-no">' + r[0] + '</span><div class="k-ui"><div class="k-ct"><b>' + r[3] + '</b>' + T(r[1], r[2]) + '</div><small>' + r[4] + ' · ' + r[5] + '</small>' + (r[7] ? '<div class="bar"><div class="bar__fill' + (r[7] === 100 ? ' bar__fill--ok' : '') + '" style="--w:' + r[7] + '%"></div></div>' : '') + '</div><span class="btn btn--sm ' + (i === sel ? 'btn--primary' : 'btn--ghost') + '">' + r[6] + '</span></div>'; }).join('') + '<div class="k-more">还有 2 个片段，向下滚动查看</div>';
    var main = '<div class="k-mh"><div><b>02 · 低压电器</b><small>6 个片段，按推荐顺序排列</small></div><div class="k-sg"><span data-on>全部</span><span>未完成</span></div></div><div class="k-list">' + rows + '</div>';
    var r = CL[sel], det = (E || F) ? '' : W('left:1320px;top:470px;width:504px;height:480px', L ? '<div class="k-dp">' + sk(60, 26) + sk(100, 14) + sk(80, 14) + sk(100, 80) + '</div>' : '<div class="k-dp"><div class="k-ct"><b class="k-rt2">' + r[3] + '</b>' + T(r[1], r[2]) + '</div><p>' + r[8] + '</p><dl class="k-kv2"><dt>形态</dt><dd>' + r[4].split(' · ')[0] + '</dd><dt>规模</dt><dd>' + r[4].split(' · ')[1] + '</dd><dt>前置</dt><dd>' + r[9] + '</dd><dt>数据</dt><dd>units/lv-basic.json</dd></dl><div class="k-btns"><button class="btn btn--primary btn--lg" type="button">' + r[6] + '</button><button class="btn btn--ghost btn--lg" type="button">查看记录</button></div></div>', '详情，选中项随行切换', 'k-dpn');
    return [2, W('left:96px;top:130px;width:360px;height:820px', side, '单元列表，来自 catalog.json', 'k-sd') + W('left:488px;top:130px;width:800px;height:820px', main, '片段列表，来自 catalog.json', 'k-lp') + det + W('left:1320px;top:410px', '<span class="live"></span>三维预览 · ' + ((E || F) ? '无选中片段' : r[3]), '预览说明', 'k-chip')];
  };

  // ───── 第 3 批：纯 web 内容页（题库 / 表格 / 知识 / 图文）。整页覆盖在画布之上，画布仍在底层 ─────
  var MSG = function (k, t, p, code, btn) { return '<div class="k-emp2' + (k === 'fail' ? ' k-emp2--d' : '') + '">' + T(k === 'fail' ? '失败' : '空', k === 'fail' ? 'danger' : 'plain') + '<b>' + t + '</b><p>' + p + '</p>' + (code ? '<code>' + code + '</code>' : '') + (btn ? '<button class="btn btn--ghost" type="button">' + btn + '</button>' : '') + '</div>'; };
  var QZ = {
    zh: { back: '退出考核', sub: '接线判定 · 第 3 题 / 共 10 题', time: '已用时 02:18', type: '单选', pts: '1 分', stem: '在阀门处于关闭状态时，手轮的旋转方向与阀杆的运动关系是？', o: ['顺时针旋转手轮，阀杆上升，阀门打开', '顺时针旋转手轮，阀杆下降，阀芯压紧阀座', '旋转方向与阀杆运动无关，只与介质流向有关', '逆时针旋转手轮，阀杆下降，阀门关闭'], prev: '上一题', flag: '标记待定', next: '提交并下一题', nx2: '下一题', hint: '判定由 Unity 回传 quiz.result，页面只负责展示对错，不自行推断。', ex: '解析', exp: '手轮顺时针旋转时阀杆下降，阀芯压紧阀座，通路关闭。', rail: '题号 · 10 题', lg: ['已答', '当前', '待定', '未答'], ok: '正确答案', bad: '你的选择 · 错误', pend: '待 Unity 判定', st: ['已答', '待定'], keysT: '键位', keys: ['1–4 选择', 'Enter 提交并下一题', '← 上一题', 'F 标记待定'], fail: ['提交未被受理', 'code=E_STEP_MISMATCH · 已选答案已保留，可重试，不会重复计分', '重试'] },
    en: { back: 'Exit exam', sub: 'Wiring Judgment · Question 3 of 10', time: 'Elapsed 02:18', type: 'Single choice', pts: '1 pt', stem: 'With the valve closed, how does the direction of handwheel rotation relate to the movement of the stem?', o: ['Turn the handwheel clockwise: the stem rises and the valve opens', 'Turn the handwheel clockwise: the stem descends and the disc seats against the seat', 'Rotation direction is unrelated to stem movement; it depends only on the flow direction', 'Turn the handwheel counter-clockwise: the stem descends and the valve closes'], prev: 'Previous', flag: 'Flag for review', next: 'Submit and continue', nx2: 'Next', hint: 'Correctness is returned by Unity via quiz.result; this page only displays it and never infers.', ex: 'Explanation', exp: 'Turning the handwheel clockwise lowers the stem, seating the disc against the seat and closing the passage.', rail: 'Questions · 10', lg: ['Answered', 'Current', 'Flagged', 'Unanswered'], ok: 'Correct answer', bad: 'Your choice · wrong', pend: 'Awaiting Unity', st: ['Answered', 'Flagged'], keysT: 'Keys', keys: ['1–4 Select', 'Enter Submit & next', '← Previous', 'F Flag'], fail: ['Submission not accepted', 'code=E_STEP_MISMATCH · your answer is kept; retrying will not double count', 'Retry'] }
  };
  B.quiz = function (c, S) {
    var st = S.st, L = st === 'load', E = st === 'empty', F = st === 'fail', D = st === 'deg', Q = JSON.parse(JSON.stringify(S.v === 3 ? QZ.en : QZ.zh)), fb = S.v === 1 || D, pick = S.v === 1 ? 2 : 1;
    if (S.v === 2) { Q.o[1] += '；阀杆的下降使阀芯与阀座的密封面逐渐贴合，直至完全压紧，此时通路被截断，介质不再流动'; Q.o[2] += '；这是对阀门结构的常见误解，需要回到阀杆与阀芯的连接关系上去理解'; }
    var s10 = ['done', 'flag', 'cur', '', '', '', '', '', '', ''];
    var rail = '<div class="k-ph2">' + Q.rail + '</div><div class="k-qg">' + s10.map(function (s, i) { return '<div class="k-qn" data-s="' + s + '" tabindex="0">' + (i + 1) + '</div>'; }).join('') + '</div><div class="k-lg"><span data-s="done">' + Q.lg[0] + '</span><span data-s="cur">' + Q.lg[1] + '</span><span data-s="flag">' + Q.lg[2] + '</span><span>' + Q.lg[3] + '</span></div>';
    var opts = L ? [0, 1, 2, 3].map(function () { return '<div class="k-op">' + sk(80, 20) + '</div>'; }).join('') : Q.o.map(function (t, i) {
      var pk = i === pick, k = '', tag = '';
      if (fb && !D) { if (i === 1) { k = ' data-k="ok"'; tag = T(Q.ok, 'ok'); } else if (pk) { k = ' data-k="bad"'; tag = T(Q.bad, 'danger'); } } else if (fb && D && pk) tag = T(Q.pend, 'warn');
      return '<div class="k-op" tabindex="0"' + (pk ? ' data-on' : '') + k + '><i>' + 'ABCD'.charAt(i) + '</i><span>' + t + '</span>' + tag + '<em class="k-kbd">' + (i + 1) + '</em></div>';
    }).join('');
    var body = E ? MSG('empty', '题库为空', 'items = []，无法开始作答。请检查 quiz/&lt;id&gt;.json。', 'items = []', '返回单元')
      : '<div class="k-qh">' + T(Q.type) + '<code>demo.quiz.c1.q03</code><span>' + Q.pts + '</span></div><h2 class="k-stem">' + (L ? sk(92, 28) + sk(64, 28) : Q.stem) + '</h2><div class="k-ops">' + opts + '</div>' + (fb && !L && !D ? '<div class="k-exp"><b>' + Q.ex + '</b>' + Q.exp + '</div>' : '') + (F ? '<div class="k-fb"><b>' + Q.fail[0] + '</b><span>' + Q.fail[1] + '</span><button class="btn btn--sm btn--ghost" type="button">' + Q.fail[2] + '</button></div>' : '') + '<div class="k-qf"><span class="k-hint">' + Q.hint + '</span><div class="k-btns"><button class="btn btn--ghost" type="button">' + Q.prev + '</button><button class="btn btn--ghost" type="button">' + Q.flag + '</button><button class="btn btn--primary" type="button"' + (L ? ' disabled' : '') + '>' + (fb ? Q.nx2 : Q.next) + '</button></div></div>';
    var info = '<div class="k-ph2">' + Q.time + '</div><div class="k-qt">02:18</div><dl class="k-kv2" style="padding:0 28px"><dt>' + Q.st[0] + '</dt><dd>2 / 10</dd><dt>' + Q.st[1] + '</dt><dd>1</dd></dl><div class="k-ph2" style="margin-top:20px">' + Q.keysT + '</div><div class="k-keys">' + Q.keys.map(function (x) { var p = x.split(' '); return '<div><span class="k-kbd">' + p[0] + '</span>' + p.slice(1).join(' ') + '</div>'; }).join('') + '</div>';
    return [2, B.hdr({ back: Q.back, sub: Q.sub, chips: T(Q.time) }, S)[1] + W('left:96px;top:110px;width:340px;height:840px', rail, '题号导航', 'k-qr') + W('left:468px;top:110px;width:1000px;height:840px', body, '题干与选项，来自 quiz JSON', 'k-qm') + W('left:1500px;top:110px;width:324px;height:840px', info, '计时与键位', 'k-qr')];
  };

  var TB = {
    zh: { h: ['片段', '形态', '步骤', '得分', '用时', '尝试', '状态', '完成时间'], sub: '6 个片段 · 最近更新 2026-12-01 09:12 · 回填由 Unity 回传后写入', st: [['78', '平均分'], ['4 / 6', '已完成'], ['21 m', '累计用时']], exp: '导出 CSV', prt: '打印', rows: [['器件展示 · 阀门', 'stepped', '2 / 3', '—', '04:12', '1', '进行中', '—', 'brand'], ['结构认知 · 断路器', 'static', '2 / 2', '100', '03:40', '1', '已完成', '11-30 16:22', 'ok'], ['原理演示 · 接触器', 'browse', '0 / 4', '—', '—', '0', '未开始', '—', 'plain'], ['考核 · 接线判定', 'quiz', '10 / 10', '86', '07:55', '2', '已完成', '11-29 10:04', 'ok'], ['故障排查 · 短路', 'stepped', '4 / 5', '62', '05:31', '1', '未通过', '11-28 14:47', 'danger'], ['综合练习 · 配电柜', 'stepped', '—', '—', '—', '0', '暂未开放', '—', 'warn']], foot: ['共 6 条 · 表格只读，写回由 result.form 触发', '打印口径：A4 横向 · 隐藏操作列'], back: '返回单元', next: '进入下一片段' },
    en: { h: ['Clip', 'Type', 'Steps', 'Score', 'Time', 'Attempts', 'Status', 'Completed'], sub: '6 clips · last updated 2026-12-01 09:12 · filled in after Unity returns results', st: [['78', 'Average'], ['4 / 6', 'Completed'], ['21 m', 'Total time']], exp: 'Export CSV', prt: 'Print', rows: [['Valve Display', 'stepped', '2 / 3', '—', '04:12', '1', 'In progress', '—', 'brand'], ['Breaker Structure', 'static', '2 / 2', '100', '03:40', '1', 'Completed', '11-30 16:22', 'ok'], ['Contactor Principle', 'browse', '0 / 4', '—', '—', '0', 'Not started', '—', 'plain'], ['Wiring Quiz', 'quiz', '10 / 10', '86', '07:55', '2', 'Completed', '11-29 10:04', 'ok'], ['Fault: Short Circuit', 'stepped', '4 / 5', '62', '05:31', '1', 'Failed', '11-28 14:47', 'danger'], ['Panel Practice', 'stepped', '—', '—', '—', '0', 'Locked', '—', 'warn']], foot: ['6 rows · read-only table; write-back is triggered by result.form', 'Print: A4 landscape · action column hidden'], back: 'Back to unit', next: 'Next clip' }
  };
  B.table = function (c, S) {
    var st = S.st, L = st === 'load', E = st === 'empty', F = st === 'fail', D = st === 'deg', X = TB[S.v === 1 ? 'en' : 'zh'];
    var head = '<tr>' + X.h.map(function (h, i) { return '<th' + (i === 3 || i === 4 || i === 5 ? ' class="num"' : '') + '>' + h + '</th>'; }).join('') + '</tr>';
    var rows = L ? [0, 1, 2, 3].map(function () { return '<tr>' + X.h.map(function () { return '<td>' + sk(70, 14) + '</td>'; }).join('') + '</tr>'; }).join('')
      : X.rows.map(function (r, i) { return '<tr tabindex="0"><td><b>' + r[0] + '</b></td><td><code>' + r[1] + '</code></td><td>' + r[2] + '</td><td class="num' + (F && i === 4 ? ' bad' : '') + '">' + r[3] + (F && i === 4 ? '<small>field 3 invalid</small>' : '') + '</td><td class="num">' + r[4] + '</td><td class="num">' + r[5] + '</td><td>' + T(r[6], r[8]) + '</td><td class="num">' + r[7] + '</td></tr>'; }).join('');
    var stats = '<div class="k-sts">' + X.st.map(function (s) { return '<div>' + (L ? sk(60, 36) : '<b>' + s[0] + '</b>') + '<small>' + s[1] + '</small></div>'; }).join('') + '</div>';
    var tools = '<div class="k-btns" style="margin:0 0 0 auto"><button class="btn btn--ghost" type="button"' + (E || L ? ' disabled' : '') + '>' + X.exp + '</button>' + (D ? T('打印受限：当前宿主不支持', 'warn') : '') + '<button class="btn btn--ghost" type="button"' + (E || L || D ? ' disabled' : '') + '>' + X.prt + '</button></div>';
    var main = E ? MSG('empty', '暂无结果', '没有可显示的记录。完成一个片段后，结果由 Unity 回传并写入此表；无记录时不显示空表格。', 'rows = 0') : (F ? '<div class="k-fb"><b>回填被拒</b><span>第 5 行 · 得分 · field 3 invalid · 已保留已填内容，逐格标红</span></div>' : '') + '<table class="k-tb"><thead>' + head + '</thead><tbody>' + rows + '</tbody></table>';
    var body = '<div class="k-mh"><div><b>02 · 低压电器</b><small>' + X.sub + '</small></div>' + tools + '</div><div class="k-tw">' + stats + main + '</div><div class="k-tf"><span>' + X.foot[0] + '</span><span>' + X.foot[1] + '</span><div class="k-btns" style="margin:0 0 0 auto"><button class="btn btn--ghost" type="button">' + X.back + '</button><button class="btn btn--primary" type="button">' + X.next + '</button></div></div>';
    return [2, B.hdr({ back: S.v === 1 ? 'Main menu' : '主菜单', sub: (S.v === 1 ? 'Low-voltage basics · Results' : '低压电气基础 · 结果表格'), chips: T('tables/lv-basic.json') }, S)[1] + W('left:96px;top:110px;width:1728px;height:870px', body, '结果表格，来自 tables JSON，只读', 'k-tp2')];
  };

  var KN = {
    zh: { tocT: '目录', toc: ['1 · 阀门的作用', '2 · 阀体与阀座', '3 · 阀杆与手轮', '4 · 开闭方向', '5 · 常见故障'], relT: '关联', rel: ['器件展示 · 阀门', '图文模块 · 结构剖面'], back: '返回实训', sub: '知识库 · 低压电器 / 阀门', tag: '纯前端 · 不经过桥', kick: 'KNOWLEDGE / valve', h1: '阀门：用一块阀芯控制通路', meta: '阅读约 4 分钟 · 更新于 2026-11-28 · 内容 id kb.valve.intro', fig: '图 · 阀体结构剖面', sec: [['1 · 阀门的作用', ['阀门是管路系统里最基本的控制元件。它通过改变阀芯与阀座的相对位置，截断、接通或调节介质流量。低压电气实训里出现阀门，通常是为了讲清楚「机械动作如何被电气信号驱动」这条链路。']], ['2 · 阀体与阀座', ['阀体是承压外壳，阀座是密封面。介质从一侧进入，绕过阀芯后从另一侧流出。阀座与阀芯的接触面越紧密，关闭时的泄漏量越小。'], ['阀体材质决定耐压与耐腐蚀等级', '阀座密封面通常堆焊硬质合金', '法兰用于与管道对接，螺栓预紧力要均匀']], ['3 · 阀杆与手轮', ['阀杆把手轮的旋转变成阀芯的直线运动。梯形螺纹把扭矩转换成推力，因此手轮转一圈，阀杆只移动一个螺距。这也解释了为什么大口径阀门需要转很多圈才能全开。']], ['4 · 开闭方向', ['手轮顺时针旋转时，阀杆下降，阀芯压紧阀座，通路关闭。逆时针则相反。现场操作前要先确认阀门的开关方向标识，避免误操作。']]], call: '在三维画面里点选手轮，右侧「当前对象」会显示节点名与材质；这些字段来自数据文件，不是页面写死的。', infoT: '本篇信息', info: [['内容 id', 'kb.valve.intro'], ['字数', '1 240'], ['更新', '2026-11-28'], ['来源', '本地']], nextT: '接着看', nextP: '回到实训片段，在三维画面里对照阀杆与手轮的连接位置。', go: '回到实训', foot: '知识页不读写业务数据，不占桥通道', prev: '上一篇', nxt: '下一篇' },
    en: { tocT: 'Contents', toc: ['1 · Role of a valve', '2 · Body and seat', '3 · Stem and handwheel', '4 · Opening and closing', '5 · Common faults'], relT: 'Related', rel: ['Valve Display', 'Doc module · Cutaway'], back: 'Back to training', sub: 'Knowledge · Low-voltage devices / Valve', tag: 'Front-end only · no bridge', kick: 'KNOWLEDGE / valve', h1: 'Valve: one disc controls the passage', meta: 'About 4 min read · updated 2026-11-28 · content id kb.valve.intro', fig: 'Figure · valve body cutaway', sec: [['1 · Role of a valve', ['A valve is the most basic control element in a piping system. By changing the position of the disc relative to the seat, it shuts off, opens or throttles the flow of the medium.']], ['2 · Body and seat', ['The body is the pressure-bearing shell and the seat is the sealing surface. The tighter the disc meets the seat, the smaller the leakage when closed.'], ['Body material sets the pressure and corrosion rating', 'Seat faces are usually hard-faced alloy', 'Flanges join the pipe; bolt preload must be even']], ['3 · Stem and handwheel', ['The stem turns handwheel rotation into linear motion of the disc. One turn of the handwheel moves the stem by exactly one thread pitch, which is why large valves need many turns to open fully.']], ['4 · Opening and closing', ['Clockwise rotation lowers the stem and presses the disc onto the seat, closing the passage; counter-clockwise does the opposite. Check the direction marking before operating on site.']]], call: 'Pick the handwheel in the 3D view and the Current Object panel shows its node name and material; those fields come from data files, not from the page.', infoT: 'About this article', info: [['Content id', 'kb.valve.intro'], ['Words', '1,240'], ['Updated', '2026-11-28'], ['Source', 'Local']], nextT: 'Next', nextP: 'Return to the clip and compare the stem and handwheel connection in the 3D view.', go: 'Back to training', foot: 'Knowledge pages do not read or write business data and use no bridge channel', prev: 'Previous', nxt: 'Next article' }
  };
  var article = function (K, long) {
    var h = K.sec.map(function (s) { return '<h3 class="k-h3">' + s[0] + '</h3>' + s[1].map(function (p) { return '<p>' + p + '</p>'; }).join('') + (s[2] ? '<ul>' + s[2].map(function (x) { return '<li>' + x + '</li>'; }).join('') + '</ul>' : ''); }).join('');
    return long ? '<div class="k-scroll">' + h + h + h + '<i class="k-sbar"></i><div class="k-fade"></div></div>' : h + '<div class="k-call">' + K.call + '</div>';
  };
  B.knowledge = function (c, S) {
    var st = S.st, L = st === 'load', E = st === 'empty', F = st === 'fail', D = st === 'deg', K = KN[S.v === 1 ? 'en' : 'zh'], long = S.v === 2;
    var toc = '<div class="k-ph2">' + K.tocT + '</div>' + K.toc.map(function (t, i) { return '<div class="k-us k-toc" data-s="' + (i === 2 ? 'on' : '') + '" tabindex="0"><b>' + t + '</b></div>'; }).join('') + '<div class="k-ph2" style="margin-top:18px">' + K.relT + '</div>' + K.rel.map(function (t) { return '<div class="k-us k-rel" tabindex="0"><b>' + t + '</b><em>&#8250;</em></div>'; }).join('');
    var fig = D ? '<div class="k-ph k-ph--m">' + K.fig + ' · 图片缺失，保留图注</div>' : '<div class="k-ph k-ph--m">' + K.fig + '</div>';
    var art = E ? MSG('empty', '条目未收录', '从对象详情进入，但 knowledge/index.json 中没有 kb.valve.intro。', 'kb.valve.intro 缺', '返回实训')
      : F ? MSG('fail', '条目文件缺失', 'knowledge/index.json 404。不回退到别的条目。', 'knowledge/index.json · 404')
      : '<div class="k-kick">' + K.kick + '</div><h1 class="k-h1k">' + (L ? sk(70, 40) : K.h1) + '</h1><div class="k-meta">' + (L ? sk(50, 14) : K.meta) + '</div>' + (long ? '' : fig) + (L ? sk(100, 16) + sk(92, 16) + sk(96, 16) + sk(60, 16) : article(K, long));
    var side = '<div class="k-ph2">' + K.infoT + '</div><dl class="k-kv2" style="padding:0 28px 18px">' + K.info.map(function (r) { return '<dt>' + r[0] + '</dt><dd>' + r[1] + '</dd>'; }).join('') + '</dl><div class="k-ph2">' + K.nextT + '</div><p class="k-fn" style="margin:0 28px 14px">' + K.nextP + '</p><div class="k-btns" style="padding:0 28px"><button class="btn btn--primary" type="button">' + K.go + '</button></div><div class="k-btns" style="padding:20px 28px 0"><button class="btn btn--ghost btn--sm" type="button">&#8249; ' + K.prev + '</button><button class="btn btn--ghost btn--sm" type="button">' + K.nxt + ' &#8250;</button></div><p class="k-fn">' + K.foot + '</p>';
    return [2, B.hdr({ back: K.back, sub: K.sub, chips: T(K.tag, 'info') }, S)[1] + W('left:96px;top:110px;width:340px;height:840px', toc, '目录与关联', 'k-sd') + W('left:468px;top:110px;width:960px;height:840px', art, '知识正文，来自 knowledge JSON，无桥通信', 'k-art') + W('left:1460px;top:110px;width:364px;height:840px', side, '本篇信息', 'k-sd')];
  };

  var DC = {
    zh: { back: '返回实训', sub: '图文模块 · 阀体结构剖面', chip: '模块 13 / 14', kick: 'Module 13 · 剖面', h1: '阀体剖开之后，能看到什么', meta: '第 2 页 / 共 4 页 · 图 2-1 · 数据模块 demo.doc.valve.section', cap: '图 2-1 · 阀体剖面', capx: '可见阀座、阀芯与阀杆的相对位置', src: '来源：片段资源 model.demo.valve', s: [['阀座与阀芯的配合面', '剖开后最容易看清的是阀座与阀芯的配合面。它是一条环形窄带，宽度只有几毫米，但决定了关闭时的密封效果。配合面磨损后，即使手轮转到底，也会出现内漏。'], ['为什么阀杆要做梯形螺纹', '普通三角螺纹自锁性差，在介质压力反推下容易退回；梯形螺纹牙型强度高、传动效率合适，配合填料函可以同时解决「传动」与「密封」两件事。']], call: '图注与正文里的术语都走文案 key，不在代码里写死中文；换语言只换 i18n/&lt;lang&gt;.json。', prev: '上一页', next: '下一页', toc: '返回目录', go: '回到实训' },
    en: { back: 'Back to training', sub: 'Doc module · Valve cutaway', chip: 'Module 13 / 14', kick: 'Module 13 · Cutaway', h1: 'What you see when the valve is cut open', meta: 'Page 2 of 4 · Fig. 2-1 · data module demo.doc.valve.section', cap: 'Fig. 2-1 · Valve cutaway', capx: 'Shows the relative position of seat, disc and stem', src: 'Source: clip asset model.demo.valve', s: [['The mating surface of seat and disc', 'The clearest feature in the cutaway is the mating surface of seat and disc. It is a narrow ring only a few millimetres wide, yet it decides how well the valve seals when closed. When it wears, the valve leaks internally even with the handwheel fully turned.'], ['Why the stem uses a trapezoidal thread', 'Ordinary triangular threads self-lock poorly and can back off under medium pressure; trapezoidal threads are strong and transmit efficiently, and together with the packing box they handle both transmission and sealing.']], call: 'Terms in captions and text go through copy keys and are never hard-coded; switching language only swaps i18n/&lt;lang&gt;.json.', prev: 'Previous', next: 'Next', toc: 'Contents', go: 'Back to training' }
  };
  B.doc = function (c, S) {
    var st = S.st, L = st === 'load', E = st === 'empty', F = st === 'fail', D = st === 'deg', X = DC[S.v === 1 ? 'en' : 'zh'], noimg = S.v === 2;
    var fig = '<div class="k-figw">' + (D ? '<div class="k-ph k-ph--f">' + X.cap + ' · 图片缺失，保留图注</div>' : '<div class="k-figi" data-own="w"><i class="own own--w">WEB · 静态截图，不是实时画布</i><div class="scene">' + SCENES.valve + '</div></div>') + '<div class="k-capt"><b>' + X.cap + '</b> · ' + X.capx + '<small>' + X.src + '</small></div></div>';
    var text = E ? MSG('empty', '本模块暂无页面', 'pages = []。', 'pages = []', '返回目录') : F ? MSG('fail', '图文模块文件缺失', 'docs/valve-section.json 404，不回退到别的模块。', 'docs/valve-section.json · 404')
      : '<div class="k-kick">' + X.kick + '</div><h1 class="k-h1k">' + (L ? sk(80, 40) : X.h1) + '</h1><div class="k-meta">' + (L ? sk(60, 14) : X.meta) + '</div>' + (L ? sk(100, 16) + sk(94, 16) + sk(98, 16) + sk(70, 16) : X.s.map(function (p) { return '<h3 class="k-h3">' + p[0] + '</h3><p>' + p[1] + '</p>'; }).join('') + '<div class="k-call">' + X.call + '</div>');
    var pager = '<button class="btn btn--ghost" type="button">&#8249; ' + X.prev + '</button><div class="k-dots"><i></i><i class="on"></i><i></i><i></i><span>2 / 4</span></div><button class="btn btn--primary" type="button">' + X.next + ' &#8250;</button><span class="k-sp"></span><button class="btn btn--ghost" type="button">' + X.toc + '</button><button class="btn btn--ghost" type="button">' + X.go + '</button>';
    var two = noimg || E || F;
    return [2, B.hdr({ back: X.back, sub: X.sub, chips: T(X.chip) }, S)[1] + (two ? '' : W('left:96px;top:110px;width:900px;height:760px', fig, '图，来自片段资源', 'k-dfig')) + W(two ? 'left:360px;top:110px;width:1200px;height:760px' : 'left:1028px;top:110px;width:796px;height:760px', text, '图文正文，术语走文案 key', 'k-art') + box('left:96px;top:896px;width:1728px;height:72px', 'k-pager', pager, 'w', 'WEB · 翻页条')];
  };

  // ───── 第 4 批：可观测与壳（学习记录 / 状态页）。web 的“持久”与“可观测”两个角色 ─────
  var RC = [['12-01', '09:12', '器件展示 · 阀门', 'stepped · 中断于第 2 步', '04:12', '—', '进行中', 'brand'], ['11-30', '16:22', '结构认知 · 断路器', 'static · 2 步全通过', '03:40', '100', '已完成', 'ok'], ['11-29', '10:04', '考核 · 接线判定', 'quiz · 10 题 · 第 2 次尝试', '07:55', '86', '已完成', 'ok'], ['11-28', '14:47', '故障排查 · 短路', 'stepped · 第 5 步未通过', '05:31', '62', '未通过', 'danger'], ['11-27', '15:10', '原理演示 · 接触器', 'browse · 浏览 4 项后退出', '02:08', '—', '未完成', 'warn']];
  B.records = function (c, S) {
    var st = S.st, L = st === 'load', E = st === 'empty', F = st === 'fail', D = st === 'deg', flt = S.v === 1;
    var rs = RC.filter(function (r) { return !flt || r[6] === '未通过'; }), none = E || F;
    var heat = [.2, .5, .3, .8, .6, .2, .9, .4, .7, .3, .5, .8, .6, 1].map(function (a) { return '<i style="--a:' + (none ? 0.08 : a) + '"></i>'; }).join('');
    var tile = function (n, u, l) { return '<div class="k-rt3">' + (L ? sk(50, 40) : '<b>' + (none ? '—' : n) + (u && !none ? '<i>' + u + '</i>' : '') + '</b>') + '<small>' + l + '</small></div>'; };
    var ov = '<div class="k-mh"><div><b>本月概览</b><small>11 月</small></div></div><div class="k-ovw">' + tile('14', '', '实训次数') + tile('6.5', 'h', '累计时长') + '<div class="k-goal"><div class="bar"><div class="bar__fill" style="--w:' + (none || L ? 0 : 65) + '%"></div></div><span>目标 10 小时' + (none || L ? '' : ' · 65%') + '</span></div><div class="k-ph2" style="padding:18px 0 8px">活跃度 · 14 周</div><div class="k-heat">' + heat + '</div></div><p class="k-fn">本期只验证写入通路：记录落在本机，不上传、不参与对账。</p>';
    var list = L ? [0, 1, 2, 3, 4].map(function () { return '<div class="k-rr"><i class="sk k-cv0" style="width:60px;height:60px"></i><div class="k-ui">' + sk(46, 18) + sk(70, 12) + '</div></div>'; }).join('')
      : E ? MSG('empty', '还没有记录', '完成或中断一个片段后，这里才会出现记录。记录只存在这台电脑上。', 'records = 0')
      : F ? MSG('fail', '本地存储不可用', '浏览器禁用了 IndexedDB（隐私模式或策略）。本次学习不会被记录，页面明示这一点，而不是静默丢弃。', 'IndexedDB 被禁用')
      : (D ? '<div class="k-fb k-fb--w"><b>桥缺席</b><span>记录只存本地，不上报进度 · progress.update 未发</span></div>' : '') + rs.map(function (r) { return '<div class="k-rr" tabindex="0"><div class="k-dt"><b>' + r[0] + '</b><small>' + r[1] + '</small></div><div class="k-ui"><b>' + r[2] + '</b><small>' + r[3] + '</small></div><div class="k-nm"><b>' + r[4] + '</b><small>用时</small></div><div class="k-nm"><b>' + r[5] + '</b><small>得分</small></div>' + T(r[6], r[7]) + '</div>'; }).join('');
    var main = '<div class="k-mh"><div><b>最近记录</b><small>' + (none || L ? '—' : '共 ' + (flt ? 1 : 14) + ' 条 · 保留 90 天') + '</small></div><div class="k-sg"><span' + (flt ? '' : ' data-on') + '>全部</span><span' + (flt ? ' data-on' : '') + '>未通过</span></div></div><div class="k-list">' + list + '</div><div class="k-tf"><div class="k-btns" style="margin:0 0 0 auto"><button class="btn btn--ghost" type="button"' + (none || L ? ' disabled' : '') + '>导出</button><button class="btn btn--primary" type="button"' + (none || L ? ' disabled' : '') + '>继续上次实训</button></div></div>';
    return [2, B.hdr({ back: '主菜单', sub: '学习记录 · 近 30 天', chips: T('本地存储 · 仅本机', 'info') + '<button class="btn btn--sm btn--danger" type="button"' + (none || L ? ' disabled' : '') + '>清空记录</button>' }, S)[1] + W('left:96px;top:110px;width:520px;height:840px', ov, '本月概览，由本地记录汇总', 'k-lp') + W('left:648px;top:110px;width:1176px;height:840px', main, '记录列表，来自 IndexedDB', 'k-lp')];
  };

  var MX = [['新 web + 旧 Unity', '旧 Unity 对未知下行 type 打 Warning 并忽略，退化到改动前', '通过', 'ok'], ['旧 web + 新 Unity', '新 Unity 不依赖未收到的消息；缺失可选字段按 null，不当作 0', '通过', 'ok'], ['无页面（Editor / PC）或未挂回调', '走空实现 / 回环，只告警一次，不抛', '未触发', 'plain'], ['attach 前下行', '丢弃并计 unattached；boot.ready 后 web 补发期望值', '1 次', 'warn'], ['页面崩溃或刷新', '页面驱动的锁 / 暂停带看门狗，超时自动恢复并告警', '通过', 'ok'], ['未知 type / 畸形', '整条丢弃，unknown / malformed +1，不抛', '通过', 'ok'], ['桥对象缺失', 'SendMessage 静默失败：启动自检打 Error；冒烟用统计暴露', '未触发', 'plain']];
  var FL = [['manifest.json', '612', '3a7f…9c02'], ['task-types.json', '812', '8a3f…c21d'], ['catalog.json', '1 204', 'b10e…447a'], ['clips/demo.intro.c1.json', '2 341', 'e55c…0d19'], ['quiz/demo.quiz.c1.json', '5 980', '77ab…31fe'], ['i18n/zh-CN.json', '3 112', 'c4d8…6b70']];
  var LG = [['09:11:58.771', '下行', 'task.start', 'attach 前发出', '丢弃 · unattached', 'warn'], ['09:12:40.112', '上行', 'bridge.hello', 'schemaVersion 1', '一致', 'ok'], ['09:12:40.640', '上行', 'data.loaded', 'hash 9f3c…a11e', '一致', 'ok'], ['09:12:41.020', '上行', 'boot.ready', '—', 'ok', 'ok'], ['09:12:41.180', '下行', 'task.start', 'clip demo.intro.c1', 'command.result ok', 'ok'], ['09:12:41.901', '上行', 'step.enter', 's01', 'ok', 'ok'], ['09:12:44.003', '下行', 'state.query', '—', 'ok', 'ok'], ['09:12:44.020', '上行', 'state.snapshot', 'phase = ready', 'ok', 'ok'], ['09:12:52.310', '上行', 'step.complete', 's01', 'ok', 'ok'], ['09:12:53.015', '上行', 'step.enter', 's02', 'ok', 'ok']];
  B.status = function (c, S) {
    var st = S.st, L = st === 'load', F = st === 'fail', X = st === 'bad', log = S.v === 1;
    var cn = [['128', 'sent', ''], ['0', 'dropped', ''], ['1', 'unattached', 'w'], ['0', 'malformed', ''], ['0', 'unknown', '']];
    var tiles = cn.map(function (x) { return '<div class="k-cn"' + (x[2] && !L && !F ? ' data-w' : '') + (F ? ' data-d' : '') + ' tabindex="0">' + (L ? sk(50, 46) : '<b>' + x[0] + '</b>') + '<small>' + x[1] + '</small></div>'; }).join('');
    var y = F ? 340 : 280, h = 960 - y, ban = F ? box('left:96px;top:272px;width:1728px;height:56px', 'k-fb', '<b>state.query 超时</b><span>5 s 内没有收到 state.snapshot · 下面是最后一次成功的数据（09:12:44），不代表现在</span><button class="btn btn--sm btn--ghost" type="button">重试</button>', 'w', 'WEB · 查询失败提示') : '';
    var recRows = L ? [0, 1, 2, 3, 4, 5].map(function () { return '<tr><td colspan="4">' + sk(80, 14) + '</td></tr>'; }).join('') : FL.map(function (f, i) { var bad = X && i === 2; return '<tr' + (bad ? ' class="bad2"' : '') + ' tabindex="0"><td><code>' + f[0] + '</code></td><td class="num">' + f[1] + '</td><td><code>' + f[2] + (bad ? ' ≠ 91d2…0be3' : '') + '</code></td><td>' + T(bad ? '不一致' : '一致', bad ? 'danger' : 'ok') + '</td></tr>'; }).join('');
    var rec = '<div class="k-mh"><div><b>数据对账 · manifest + sha256</b><small>schemaVersion 1 · dataVersion 9f3c…a11e · 来源 StreamingAssetsSource</small></div>' + T(L ? '对账中' : X ? '5 / 6 · 1 项不一致' : '6 / 6 一致', L ? 'info' : X ? 'danger' : 'ok') + '</div><div class="k-tw"><table class="k-tb k-tb--s"><thead><tr><th>path</th><th class="num">bytes</th><th>sha256</th><th>结果</th></tr></thead><tbody>' + recRows + '</tbody></table></div>';
    var mx = '<div class="k-mh"><div><b>降级矩阵 · 7 条</b><small>来源 bridge.md §11，每行须有用例</small></div></div><div class="k-mxw">' + MX.map(function (r) { return '<div class="k-mx" tabindex="0"><b>' + r[0] + '</b><span>' + r[1] + '</span>' + T(L ? '—' : r[2], L ? 'plain' : r[3]) + '</div>'; }).join('') + '</div>';
    var lrows = LG.map(function (r) { return '<tr tabindex="0"><td class="num"><code>' + r[0] + '</code></td><td>' + T(r[1] === '上行' ? '↑ 上行' : '↓ 下行', r[1] === '上行' ? 'info' : 'plain') + '</td><td><code>' + r[2] + '</code></td><td>' + r[3] + '</td><td>' + T(r[4], r[5]) + '</td></tr>'; }).join('');
    var lgp = '<div class="k-mh"><div><b>消息日志 · 最近 10 条</b><small>上行 = Unity → web，下行 = web → Unity；示意数据，真实日志来自桥统计</small></div><div class="k-sg"><span data-on>全部</span><span>仅异常</span></div></div><div class="k-tw"><table class="k-tb k-tb--s"><thead><tr><th class="num">时间</th><th>方向</th><th>type</th><th>摘要</th><th>结果</th></tr></thead><tbody>' + (L ? [0, 1, 2, 3, 4, 5].map(function () { return '<tr><td colspan="5">' + sk(80, 14) + '</td></tr>'; }).join('') : lrows) + '</tbody></table></div>';
    var foot = box('left:96px;top:990px;width:1728px;height:44px', 'k-foot', '统计来自 state.snapshot · 每秒最多查询 1 次 · build 20261201.1 · task-types 4 项 · 1 项降级', 'w', 'WEB · 页脚');
    var head = B.hdr({ sub: '运行状态 · 框架调试状态页', chips: T(F ? 'phase = 未知' : 'phase = ready', F ? 'danger' : 'ok') + T('2026-12-01 09:12:44') + '<button class="btn btn--sm btn--ghost" type="button">查询状态</button>' }, S)[1];
    if (log) return [2, head + ban + W('left:96px;top:' + y + 'px;width:1728px;height:' + (h + 0) + 'px', lgp, '消息日志，来自桥统计', 'k-lp') + foot];
    return [2, head + W('left:96px;top:110px;width:1728px;height:150px', tiles, '桥统计，来自 state.snapshot', 'k-cnw') + ban + W('left:96px;top:' + y + 'px;width:1000px;height:' + h + 'px', rec, '数据对账，web 与 Unity 各算一份', 'k-lp') + W('left:1128px;top:' + y + 'px;width:696px;height:' + h + 'px', mx, '降级矩阵，七行各有用例', 'k-lp') + foot];
  };

  function mount(cfg) {
    var root = document.getElementById('k'), ctl = document.getElementById('kc'), nt = document.getElementById('kn');
    var S = { v: 0, st: cfg.states ? cfg.states[0][0] : 'ok', lens: true, kb: false, c: {}, z: [], sel: 0 }; CUR = S;
    function fit() { var d = root.firstChild, s = root.clientWidth / 1920; d.style.transform = 'scale(' + s + ')'; }
    function draw() {
      var v = cfg.variants[S.v], L = [[], [], [], [], []];
      L[0].push(cfg.scene ? '<div class="scene ' + (cfg.sceneCls || '') + '">' + SCENES[cfg.scene] + '</div>' : '<div class="k-bg"></div>');
      v.items.forEach(function (it) { var r = B[it[0]](it[1] || {}, S); L[r[0]].push(r[1]); });
      if (!cfg.states) L[1].push('<div class="k-load u-x" data-own="u"><b>场景装载 62%</b><div class="bar"><div class="bar__fill" style="--w:62%"></div></div><small>loading.start reason=scene</small></div>');
      if (!cfg.states) L[2].push(W('left:660px;top:100px;width:600px;height:56px', '<span class="tag tag--warn">桥断线</span><span>保留最后快照，3 s 后重连</span>', '断线提示', 'k-lost'));
      if (!cfg.states) L[2].push(W('left:560px;top:300px;width:800px;height:460px', '<div class="k-b" style="padding:32px 40px"><b style="font-size:28px;color:var(--fg)">WebGL 不可用，已切换为内容页</b><p style="margin:14px 0 18px">步骤文案与图文照常可读，三维操作暂不可用。</p><div class="k-ph">图 3 / 4 · 盖板螺丝位置示意</div></div>', '内容页降级', 'k-nogl'));
      root.innerHTML = '<div class="k-dsg on-stage"' + (cfg.states ? '' : ' data-st="' + S.st + '"') + (v.x ? ' data-x="1"' : '') + (v.modal ? ' data-modal="1"' : '') + '><div class="k-stack">' + L.map(function (l, z) { return '<div class="k-layer k-z' + z + '"><i class="k-lab">' + LAB[z] + '</i>' + l.join('') + '</div>'; }).join('') + '</div></div>';
      root.classList.toggle('lens-on', S.lens); root.classList.toggle('kb-on', S.kb);
      if (S.kb) [].forEach.call(root.querySelectorAll('[tabindex="0"]'), function (el, i) { var b = document.createElement('i'); b.className = 'k-tab'; b.textContent = i + 1; el.appendChild(b); });
      var rows = v.rows || cfg.notes;
      nt.innerHTML = rows.map(function (r) { return '<div><small>' + r[0] + '</small><span>' + r[1] + '</span></div>'; }).join('');
      fit();
    }
    function ctrls() {
      var seg = function (arr, key, cur) { return '<div class="seg" data-k="' + key + '">' + arr.map(function (a, i) { return '<button type="button" data-i="' + a[0] + '" aria-pressed="' + (String(a[0]) === String(cur)) + '">' + a[1] + '</button>'; }).join('') + '</div>'; };
      ctl.innerHTML = (cfg.variants.length > 1 ? seg(cfg.variants.map(function (x, i) { return [i, x.n]; }), 'v', S.v) : '') + seg(cfg.states || [['ok', '正常'], ['load', '加载'], ['lost', '桥断线'], ['nogl', '无 WebGL']], 'st', S.st) + (cfg.nocol ? '' : '<div class="seg" data-k="col"><button type="button" data-i="open">全部展开</button><button type="button" data-i="shut">全部收起</button></div>') + '<div class="seg" data-k="kb"><button type="button" aria-pressed="' + S.kb + '">键盘顺序</button></div><div class="seg" data-k="lens"><button type="button" aria-pressed="' + S.lens + '">角色透镜</button></div>';
    }
    ctl.addEventListener('click', function (e) {
      var b = e.target.closest('button'); if (!b) return; var k = b.parentNode.getAttribute('data-k');
      if (k === 'col') { [].forEach.call(root.querySelectorAll('.k-f[data-cid]'), function (f) { setC(f, b.getAttribute('data-i') === 'shut'); }); return; }
      if (k === 'v') { S.v = +b.getAttribute('data-i'); S.c = {}; S.z = []; } else if (k === 'st') S.st = b.getAttribute('data-i'); else if (k === 'kb') S.kb = !S.kb; else S.lens = !S.lens;
      ctrls(); draw();
    });
    function setC(f, on) {
      var id = f.getAttribute('data-cid'); f.classList.toggle('is-c', on); S.c[id] = on;
      S.z = S.z.filter(function (x) { return x !== id; }); if (!on) S.z.push(id);
    }
    root.addEventListener('click', function (e) {
      var ur = e.target.closest('.k-ur[data-i]'); if (ur) { S.sel = +ur.getAttribute('data-i'); draw(); return; }
      var f = e.target.closest('.k-f[data-cid]'); if (!f) return;
      if (f.classList.contains('is-c')) { setC(f, false); return; }
      if (e.target.closest('.k-x')) { setC(f, true); return; }
      var t = e.target.closest('.k-tl div'), r = e.target.closest('.k-st'), g = f.querySelectorAll('.tag'), i;
      if (t) { [].forEach.call(f.querySelectorAll('.k-tl div'), function (x) { x.removeAttribute('data-on'); }); t.setAttribute('data-on', ''); [].forEach.call(g, function (x) { x.textContent = t.textContent; }); }
      else if (r && f.getAttribute('data-cid') === 'list') { [].forEach.call(r.parentNode.children, function (x) { x.setAttribute('data-s', ''); }); r.setAttribute('data-s', 'on'); i = [].indexOf.call(r.parentNode.children, r) + 1; [].forEach.call(g, function (x) { x.textContent = i + ' / ' + r.parentNode.children.length; }); }
    });
    root.addEventListener('keydown', function (e) { var f = e.target.closest('.k-f.is-c[data-cid]'); if (f && (e.key === 'Enter' || e.key === ' ')) { e.preventDefault(); setC(f, false); } });
    document.addEventListener('keydown', function (e) {
      if (e.key !== 'Escape') return;
      var open = [].slice.call(root.querySelectorAll('.k-f[data-cid]:not(.is-c)')); if (!open.length) return;
      var top = open.filter(function (f) { return S.z.indexOf(f.getAttribute('data-cid')) >= 0; }).sort(function (a, b) { return S.z.indexOf(a.getAttribute('data-cid')) - S.z.indexOf(b.getAttribute('data-cid')); }).pop() || open[open.length - 1];
      setC(top, true);
    });
    window.addEventListener('resize', fit);
    ctrls(); draw();
  }
  window.Kit = { mount: mount };
})();
