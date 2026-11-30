## 变更内容

<!-- 一句话说清本次做了什么、为什么 -->

Closes #

## 变更类型

- [ ] feat — 新功能
- [ ] fix — 缺陷修复
- [ ] refactor — 重构（不改变行为）
- [ ] docs — 只改文档
- [ ] chore — 配置 / 工具 / 依赖

## 验收证据

<!-- 编译日志路径、MCP read_console 输出、截图、Plastic cs:N、命令输出；口头完成不算 -->

## 检查项

- [ ] 本次通过分支 + PR 合并，未直接 push `main`；合并后删除源分支
- [ ] PR 目标分支为 `main`，标题与提交标题一致，说明含 `cs:N`
- [ ] 已读 `AGENTS.md`，本次改动未越过开发红线
- [ ] 编译校验通过：批处理日志无 `: error CS`，或 MCP `read_console` 无 error
- [ ] 新增 / 改动类有类头与成员 `/// <summary>`；新增代码目录有 `README.md`
- [ ] 未提交 `Library/` `Temp/` `Logs/` `UserSettings/` `obj/` `*.csproj` `*.sln` `.plastic/`
- [ ] 未手写 `.meta`、未手编场景 / 预制体 / `EditorBuildSettings.asset`
- [ ] 无 emoji；日志使用 `[OK]` `[WARN]` `[FAIL]`
- [ ] 本地门禁通过：`node .github/scripts/check.mjs`
- [ ] 若涉及 Unity 改动：已在 Plastic 提交并回读 `cm log cs:N --xml`
