# Codex Highlighter

[English](README.md) | 简体中文

<p align="center">
  <img src="assets/hero.png" alt="Codex Highlighter 五色高亮宣传图" width="100%">
</p>

<p align="center"><strong>给 Codex 对话配一支荧光笔。</strong><br>
划出重点，写下笔记，随时找回来。</p>

<p align="center">
  <a href="https://github.com/andyxueanan-dot/codex-highlighter/releases/latest"><img alt="Latest release" src="https://img.shields.io/github/v/release/andyxueanan-dot/codex-highlighter?color=ffca28&label=release"></a>
  <a href="https://github.com/andyxueanan-dot/codex-highlighter/releases"><img alt="Downloads" src="https://img.shields.io/github/downloads/andyxueanan-dot/codex-highlighter/total?color=0078D4"></a>
  <a href="https://github.com/andyxueanan-dot/codex-highlighter/actions/workflows/tests.yml"><img alt="Tests" src="https://img.shields.io/github/actions/workflow/status/andyxueanan-dot/codex-highlighter/tests.yml?branch=main&label=tests"></a>
  <img alt="Windows" src="https://img.shields.io/badge/Windows-10%20%7C%2011-0078D4?logo=windows">
  <img alt="License" src="https://img.shields.io/badge/license-MIT-2ea44f">
</p>

和 Codex 聊久了，那条关键命令、那个重要决定、那段终于讲明白的解释，很快就被淹没在长长的对话里。选中文字、点一个颜色，它就一直亮着：滚动之后、重启之后、第二天打开，都还在。

<p align="center">
  <img src="assets/demo-palette.png" alt="主对话与侧边聊天中的五色高亮调色板" width="100%">
</p>

## 能做什么

- **五种颜色**：黄、绿、青、粉、紫，思路、待办、注意事项一眼分开。
- **划了就不丢**：滚动、重启 Codex、Codex 更新之后都会自动恢复。
- **随手笔记**：点高亮上的铅笔，写下它为什么重要。
- **一键回到原文**：双击保存的高亮，Codex 直接滚到那一句。
- **导出 Markdown**：高亮和笔记一键变成复习提纲或会议纪要。
- **哪里都能划**：主对话、侧边对话、代码块、表格、数学公式。
- **不用改习惯**：像平时一样打开 Codex 就行。
- **数据只在你电脑上**：不用注册账号，也不经过任何服务器。

<details>
  <summary><strong>看看悬停删除</strong></summary>
  <br>
  <img src="assets/demo-hover-delete.png" alt="鼠标悬停高亮后显示删除按钮" width="100%">
</details>

> 截图来自演示页面，不含任何真实对话。

## 一分钟装好

需要 Windows 10/11 和 Codex 桌面版。

1. 从[最新发行版](https://github.com/andyxueanan-dot/codex-highlighter/releases/latest)下载 `codex-highlighter-vX.Y.Z-windows-x64.zip` 并解压。
2. 右键 `install.ps1`，选“使用 PowerShell 运行”。不需要管理员权限。
3. 完全退出 Codex，再像平时一样打开。系统托盘出现黄色荧光笔图标，就说明高亮已生效。

以后安装新版本，已有的高亮都会保留。

## 怎么用

| 想做什么 | 怎么做 |
| --- | --- |
| 划高亮 | 选中文字，点一个颜色（或按 `Ctrl+Shift+H`） |
| 改色或取消 | 重新选中这段高亮，换个颜色或点垃圾桶 |
| 快速删除 | 鼠标悬停在高亮上，点垃圾桶 |
| 写笔记 | 鼠标悬停在高亮上，点铅笔（`Ctrl+Enter` 保存） |
| 搜索、导出、备份 | 右键托盘图标，选“管理高亮数据” |

## 常见问题

**托盘图标是灰色的？** 说明当前这个 Codex 窗口还没开启高亮，通常是因为高亮器启动前 Codex 就已经开着了。完全退出 Codex 再重新打开即可。

**打开 Codex 时它关掉又重开了一次？** 这是高亮器在刚启动的那几秒里为它开启高亮，只会发生一次，不影响你的对话。不想要这一步的话，在托盘菜单取消勾选“从任意入口打开 Codex 都自动启用高亮”，改从开始菜单的“Codex（带高亮）”打开。

**双击“定位原文”没反应？** 先在 Codex 里打开这条高亮所在的对话。Codex 不会告诉页面当前是哪个对话，所以只能在屏幕上这个对话里定位。

**会改动 Codex 吗？** 不会。它不改 Codex 的文件、登录状态和设置；退出高亮器后 Codex 照常使用。

**安全吗？** 运行期间，Codex 只接受本机发起的本地连接。不要在不信任的共享 Windows 账户里使用。详见 [SECURITY.md](SECURITY.md)。

## 卸载

运行 `%LOCALAPPDATA%\CodexHighlighter` 里的 `uninstall.ps1`。高亮数据默认保留，加 `-PurgeData` 才会一起删除。

## 欢迎参与

- **macOS 版**：目前只支持 Windows。如果你在 Mac 上用 Codex，[#1](https://github.com/andyxueanan-dot/codex-highlighter/issues/1) 里有个 2 分钟的小测试，能决定 Mac 版做不做得出来。
- **问题和建议**：欢迎[提 issue](https://github.com/andyxueanan-dot/codex-highlighter/issues/new/choose)；如果是 Codex 更新后出的问题，请附上 Codex 版本号。

如果它帮你少翻了几屏对话，点个 ⭐ 能让更多 Codex 用户看到它。

## 开发者

用 `.\build.ps1` 构建，用 `npm ci` 和 `.\tests\run-tests.ps1` 测试。工作原理、设计取舍和安全规则见 [docs/INTERNALS.md](docs/INTERNALS.md)，已验证的版本见[兼容性矩阵](docs/COMPATIBILITY.md)。

## 许可

[MIT](LICENSE)。非官方社区项目，与 OpenAI 无隶属或背书关系；Codex、ChatGPT 和 OpenAI 是其各自权利人的商标。Codex 更新偶尔可能暂时影响兼容性，需要等高亮器跟进。实现参考了 [CodeFace](https://github.com/sundy-li/CodeFace)（MIT）和 [Hypothesis client](https://github.com/hypothesis/client)（BSD-2-Clause），详见[第三方声明](licenses/THIRD_PARTY_NOTICES.md)。
