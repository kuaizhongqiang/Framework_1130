# .github — 协作模板与静态门禁

读者：AI 与维护者
类型：索引
权威：模板与门禁的职责说明；纪律在 `../AGENTS.md`，本文件不复述
状态：2026-11-30 建立（GitHub 文本通道）
依赖：`../AGENTS.md`、`../.agents/README.md`

## 1 结构

```
.github/
├── ISSUE_TEMPLATE/
│   ├── bug.md          # 缺陷，type/bug
│   ├── feature.md      # 功能/任务，type/feature
│   ├── decision.md     # 待拍板，status/pending-decision
│   └── config.yml      # 关闭空白 issue，指向 AGENTS.md / .agents
├── PULL_REQUEST_TEMPLATE.md
├── scripts/check.mjs   # 零依赖静态门禁（唯一判据维护点）
└── workflows/gate.yml  # CI：checkout + node 20 + 调一次 check.mjs
```

## 2 本地运行门禁

```powershell
node .github/scripts/check.mjs
```

判据：输出结尾 `[OK] gate: passed`，exit code 0；任一 `[FAIL]` 即失败。

检查项：

| 项 | 判据 |
|---|---|
| 生成文件 | `Library/` `Temp/` `Logs/` `UserSettings/` `obj/` `.plastic/` `*.csproj` `*.sln` 等不得被 git 跟踪 |
| 编码 | 文本文件 UTF-8 无 BOM |
| asmdef | 每个 `.asmdef` 是合法 JSON |
| `.meta` | `Assets/` 下被跟踪的 Unity 资产有同名 `.meta` |
| 手册指针 | `CLAUDE.md` 只指向 `AGENTS.md`，非空行不超过 6 行 |
| emoji | 文本文件无 emoji（箭头与排版符号允许） |
| 日志 | 除 `Log.cs` 外不直接调用 `Debug.Log*` |
| 技能索引 | `.agents/skills` / `.agents/notes` 与 `.agents/README.md` 双向一致 |
| 密钥 | 无 `ghp_` / `github_pat_` / `AKIA` / 私钥头 |
| ui-mockups | `ui-mockups/tools/check-ui.mjs` 的 `--self-test` 与全量扫描都 exit 0；规则本体在该脚本，`check.mjs` 只调用 |

未初始化 git 时，脚本只扫描 `AGENTS.md` `CLAUDE.md` `README.md` `.agents/` `.github/` `Assets/`，并跳过「被跟踪文件」类检查。

## 3 标签口径

| 标签 | 用途 |
|---|---|
| `type/bug` `type/feature` `type/docs` `type/infra` | 变更类型 |
| `area/framework` `area/unity` `area/docs` `area/tooling` | 影响区域 |
| `status/pending-decision` | 待负责人拍板，结论填入后改 `decision` 并关闭 |
| `decision` | 已拍板的决策记录（编号 `D-YYYYMMDD-NN` 写在标题/正文） |

## 4 维护规则

- GitHub 侧只允许 PR + merge：禁止直接 push `main`；分支合并后删除，详见 `../.agents/skills/01-repo-channels.md`。
- `main` 已启用分支保护：必需 PR + `static-gate`，合并后自动删除源分支；管理员同样受限。
- 新增检查只改 `scripts/check.mjs`；`workflows/gate.yml` 保持「只调用一次」。
- 例外：ui-mockups 的 8 条规则本体在 `ui-mockups/tools/check-ui.mjs`（只扫该目录，故 emoji 规则不会误伤全仓允许的箭头）；`check.mjs` 只负责调用，不复制规则。
- 新增 issue 模板必须同时确认 `labels` 已存在；标签用 `gh label create --force` 维护。
- 本目录归 GitHub 文本通道；Unity 资产与场景仍在 Plastic，不要因为加了 `.github` 就把整个工作区推上 GitHub。
