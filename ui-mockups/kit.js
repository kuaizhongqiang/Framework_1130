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

  function mount(cfg) {
    var root = document.getElementById('k'), ctl = document.getElementById('kc'), nt = document.getElementById('kn');
    var S = { v: 0, st: cfg.states ? cfg.states[0][0] : 'ok', lens: true, c: {}, z: [], sel: 0 }; CUR = S;
    function fit() { var d = root.firstChild, s = root.clientWidth / 1920; d.style.transform = 'scale(' + s + ')'; }
    function draw() {
      var v = cfg.variants[S.v], L = [[], [], [], [], []];
      L[0].push(cfg.scene ? '<div class="scene ' + (cfg.sceneCls || '') + '">' + SCENES[cfg.scene] + '</div>' : '<div class="k-bg"></div>');
      v.items.forEach(function (it) { var r = B[it[0]](it[1] || {}, S); L[r[0]].push(r[1]); });
      if (!cfg.states) L[1].push('<div class="k-load u-x" data-own="u"><b>场景装载 62%</b><div class="bar"><div class="bar__fill" style="--w:62%"></div></div><small>loading.start reason=scene</small></div>');
      if (!cfg.states) L[2].push(W('left:660px;top:100px;width:600px;height:56px', '<span class="tag tag--warn">桥断线</span><span>保留最后快照，3 s 后重连</span>', '断线提示', 'k-lost'));
      if (!cfg.states) L[2].push(W('left:560px;top:300px;width:800px;height:460px', '<div class="k-b" style="padding:32px 40px"><b style="font-size:28px;color:var(--fg)">WebGL 不可用，已切换为内容页</b><p style="margin:14px 0 18px">步骤文案与图文照常可读，三维操作暂不可用。</p><div class="k-ph">图 3 / 4 · 盖板螺丝位置示意</div></div>', '内容页降级', 'k-nogl'));
      root.innerHTML = '<div class="k-dsg on-stage"' + (cfg.states ? '' : ' data-st="' + S.st + '"') + (v.x ? ' data-x="1"' : '') + (v.modal ? ' data-modal="1"' : '') + '><div class="k-stack">' + L.map(function (l, z) { return '<div class="k-layer k-z' + z + '"><i class="k-lab">' + LAB[z] + '</i>' + l.join('') + '</div>'; }).join('') + '</div></div>';
      root.classList.toggle('lens-on', S.lens);
      var rows = v.rows || cfg.notes;
      nt.innerHTML = rows.map(function (r) { return '<div><small>' + r[0] + '</small><span>' + r[1] + '</span></div>'; }).join('');
      fit();
    }
    function ctrls() {
      var seg = function (arr, key, cur) { return '<div class="seg" data-k="' + key + '">' + arr.map(function (a, i) { return '<button type="button" data-i="' + a[0] + '" aria-pressed="' + (String(a[0]) === String(cur)) + '">' + a[1] + '</button>'; }).join('') + '</div>'; };
      ctl.innerHTML = (cfg.variants.length > 1 ? seg(cfg.variants.map(function (x, i) { return [i, x.n]; }), 'v', S.v) : '') + seg(cfg.states || [['ok', '正常'], ['load', '加载'], ['lost', '桥断线'], ['nogl', '无 WebGL']], 'st', S.st) + (cfg.nocol ? '' : '<div class="seg" data-k="col"><button type="button" data-i="open">全部展开</button><button type="button" data-i="shut">全部收起</button></div>') + '<div class="seg" data-k="lens"><button type="button" aria-pressed="' + S.lens + '">角色透镜</button></div>';
    }
    ctl.addEventListener('click', function (e) {
      var b = e.target.closest('button'); if (!b) return; var k = b.parentNode.getAttribute('data-k');
      if (k === 'col') { [].forEach.call(root.querySelectorAll('.k-f[data-cid]'), function (f) { setC(f, b.getAttribute('data-i') === 'shut'); }); return; }
      if (k === 'v') { S.v = +b.getAttribute('data-i'); S.c = {}; S.z = []; } else if (k === 'st') S.st = b.getAttribute('data-i'); else S.lens = !S.lens;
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
