# 从源码构建 R47

在 Windows x64 下打开 PowerShell，进入仓库根目录。请使用可写目录，与游戏安装目录分开。构建无需启动游戏或提供存档。

## 工具

- PowerShell 7，.NET Framework 4.8（包含 WPF 及 64 位 csc.exe）。
- 将 MinGW-w64 的 64 位 `g++` 加入 PATH。已测试 GCC 13.2.0，`g++ -dumpmachine` 应显示 `x86_64-w64-mingw32`。
- 下载源码时保留文件编码和目录层级。无需 Python、NuGet 或游戏资源。

```powershell
.\build.ps1 -RunTests
```

程序输出到 `build\伊苏8修改器-R47`。将其整体复制到游戏目录。请先备份个人键位，不要覆盖运行中的旧版本。

省略 `-RunTests` 可跳过控制模块与更新、迁移、诊断的额外回归测试。单独运行 tests/run.ps1 可离线检查这三项功能。副本编辑器会运行独立测试，产生的模拟文件位于系统临时目录的 `Ys8MaterialTests-R47-*` 中。构建不会自动运行修改器。WPF 的 `CharacterTests.cs` 依赖匹配版本的本地游戏数据，不在默认构建或 `-RunTests` 范围内。

## 目录

- `src/equipment-editor` 包含 WPF 主窗口与游戏功能。
- `src/difficulty-app`、`src/vitals-module-v2`、`src/ui-common` 包含控制库与共享组件。
- `src/material-editor` 包含独立的存档副本工具。
- `src/difficulty-backend-tests` 包含当前构建所需的测试。
- `defaults` 和 `docs` 包含分发用默认键位及说明。

R47 的控制库、主程序和副本工具可通过本仓库重新构建。编译时间、编译器与路径可能导致本地编译哈希不同。SHA-256 校验文件只对应发布的 ZIP。

本项目自有软件代码采用 GNU GPL 第 3 版（仅此版本，GPL-3.0-only），按现状提供，不作担保。完整条款见 LICENSE。游戏本体、资源、商标及第三方组件的权利归各自权利人所有。
