# knowledge/ — 助手知识资产（编辑者维护）

读者：内容编辑者 / AI
类型：事实（资产根约定）
权威：契约在 `Assets/Framework/Docs/design/assistant.md` §7；本文件只写「怎么放、怎么写」
状态：2026-12-08 建立（P0 占位；样例 `_example.md` 与软检查 `assistant/scripts/lint-knowledge.mjs` 随 P5 落地）
依赖：`contracts/assistant.json`（`knowledge.roots`）、`Assets/Framework/Docs/design/assistant.md`

## 这是什么

运行时 AI 助手回答问题时会检索这里。**框架不规定内容、不替你写文案**，只负责：
按配置的根目录扫描、按关键词检索、把命中的文件与行号交给模型引用。

默认根就是本目录（`knowledge.roots[].path = "knowledge"`）。要放别处，改配置即可，代码不动。

## 五条写法建议（Q-AS-21，不强制）

1. **一文件一主题**：文件名就是主题，例如 `如何开始实验.md`；不要把所有内容塞进一个巨型文件。
2. **首行写标题**：第一行 `# 标题`，与文件名对应。
3. **关键词前置**：想被搜到的词放进前 50 个字（检索先看文件名与开头）。
4. **短句短段**：一节讲一件事，每节不超过 400 字。
5. **常见问法单列**：把「这页能干嘛」「怎么跳到第三步」这类问法单独写出来，命中率最高。

## 不要放什么

- 开发文档与实现细节（`Docs/` 在默认禁止作根的名单里，写了也读不到）。
- 密钥、账号、内部地址、绝对路径。
- 二进制文件与超大文件（默认单文件上限 2 MB）。

## 相关

- 契约与降级：`Assets/Framework/Docs/design/assistant.md` §7。
- 配置键：`contracts/assistant.json` 的 `knowledge.*`。
