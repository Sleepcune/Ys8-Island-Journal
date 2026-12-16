# 从源码构建 R51

在 Windows x64 下打开 PowerShell，进入仓库根目录。请使用可写目录，与游戏安装目录分开。构建无需启动游戏或提供存档。

## 工具

- PowerShell 7，.NET Framework 4.8（包含 WPF 及 64 位 csc.exe）。
- 将 MinGW-w64 的 64 位 `g++` 加入 PATH。已测试 GCC 13.2.0，`g++ -dumpmachine` 应显示 `x86_64-w64-mingw32`。
- 下载源码时保留文件编码和目录层级。无需 Python、NuGet 或游戏资源。

```powershell
.\build.ps1 -RunTests
```

程序输出到 `build\伊苏8修改器-R51`。将其整体复制到游戏目录。请先备份个人键位，不要覆盖运行中的旧版本。

省略 `-RunTests` 可跳过控制模块与更新、迁移、诊断的额外回归测试。单独运行 tests/run.ps1 可离线检查这三项功能。副本编辑器会运行独立测试，产生的模拟文件位于系统临时目录的 `Ys8MaterialTests-R51-*` 中。构建不会自动运行修改器。WPF 的 `CharacterTests.cs` 依赖匹配版本的本地游戏数据，不在默认构建或 `-RunTests` 范围内。

## 目录

- `src/equipment-editor` 包含 WPF 主窗口与游戏功能。
- `src/difficulty-app`、`src/vitals-module-v2`、`src/ui-common` 包含控制库与共享组件。
- `src/material-editor` 包含独立的存档副本工具。
- `src/difficulty-backend-tests` 包含当前构建所需的测试。
- `defaults` 和 `docs` 包含分发用默认键位及说明。

R51 的控制库、主程序和副本工具可通过本仓库重新构建。编译时间、编译器与路径可能导致本地编译哈希不同。SHA-256 校验文件只对应发布的 ZIP。

本项目自有软件代码采用 GNU GPL 第 3 版（仅此版本，GPL-3.0-only），按现状提供，不作担保。完整条款见 LICENSE。游戏本体、资源、商标及第三方组件的权利归各自权利人所有。

## 一键更新的发布约定

- 保持仓库地址不变。同步提升 PublicRelease.Current、Revision、主窗口与互斥锁版本、原生控制库及构建目录的版本号。保留旧版升级握手使用的环境变量名称和事件协议。
- 发布标签使用 v主.次.补丁 或带 -rc.序号 等测试后缀的版本号。附件 SHA256SUMS.txt 须包含唯一的程序包行，格式为十六进制 SHA-256、两个空格、Ys8-Island-Journal-R数字.zip。源码 ZIP 使用 -source.zip 后缀。
- 压缩包根目录须为「伊苏8修改器-R数字」，下含 Update.cs 中指定的八个文件。程序包和解压内容各限 32 MiB。更改包结构前需考虑旧版兼容。
- 从 R51 更新到后续版本时，程序先用内置公钥验证发布清单的 RSA-3072 签名和版本标签，再核对程序包的 SHA-256。早期版本升级到 R51 仍沿用原有校验。项目签名不提供 Windows 发布者认证。
- 维护者在原 Windows 用户下运行 `pwsh -File ./sign-release.ps1 -Directory <存放两个ZIP的目录> -Tag v1.0.0-rc.6 -Revision 51`。每次替换为实际标签和修订号。上传两份 ZIP、SHA256SUMS.txt 和 SHA256SUMS.txt.sig 到同一个 GitHub Release。签名覆盖完整 ASCII 清单，首行含标签，每行以 LF 结尾。
- 私钥仅保存在原发布电脑的 Windows 用户密钥库，无法导出。更换密钥或机器前，先用当前密钥签发包含新公钥的过渡版本。若密钥丢失，旧客户端无法自动接受新签名。第三方分支须自行更换公钥和发布地址。

## 发布说明写法

建议用版本号和简短标题开头，随后按重要程度排列三条独立改动，每条尽量不超过 30 个汉字。「下载与升级」另起小节。程序读取 Markdown 和 GitHub 订阅正文，仅展示纯文本，不会运行其中的代码或直接打开其中的链接。
