# Arven

[English](README.md)

Arven 是面向 Windows x64 的小型实验性编程语言，使用 C# 实现前端，由固定版本的 Blood v0.0.30 完成检查、测试和原生编译。源码后缀为 **`.arven`**，当前版本为 **0.1.0-dev**。

```text
Arven 源码 → C# 解析与类型检查 → Blood 源码 → Windows EXE
```

项目专注于少量、明确的语言规则和容易重复的开发验证。目前仍是早期原型，稳定版本前语法和命令行为可能调整。

```arven
fn add(a: int, b: int) -> int {
    return a + b;
}

fn main() {
    print("Hello, Arven!");
}

test "adds two numbers" {
    assert add(20, 22) == 42;
}
```

## 在 Windows 从源码开始

在仓库根目录打开 PowerShell，把固定版本的 .NET SDK 与 Blood 安装到仓库本地工具目录：

```powershell
powershell -NoProfile -ExecutionPolicy Bypass -File .\eng\setup.ps1

.\eng\dotnet.cmd restore Arven.sln --locked-mode
.\eng\dotnet.cmd build Arven.sln --no-restore
.\eng\dotnet.cmd test Arven.sln --no-build

.\arven.cmd check examples\hello.arven
.\arven.cmd test examples\hello.arven
```

setup 将 SDK 安装到 `.tools/dotnet`，Blood 安装到 `.tools/blood/v0.0.30`。支持 `-SkipDotNet`、`-SkipBlood` 和单独下载缓存目录 `-CacheDirectory`；预填缓存可以提供固定版本压缩包，避免重复下载。

编译器、CLI 和测试项目均使用 **.NET 11**，SDK 由 [global.json](global.json) 固定。`eng/dotnet.cmd` 按 `ARVEN_DOTNET`、仓库 SDK、能解析当前 SDK 选择的 PATH `dotnet` 顺序查找。可用 `ARVEN_DOTNET` 显式指定 `dotnet.exe`。NuGet 还原使用 `NuGet.Config` 中的官方源和已提交的 `packages.lock.json`。

C# 解决方案构建和 Blood 源码导出不依赖 Blood。VM 测试需要后端，但不需要 Clang 或 Windows 原生编译库。setup 下载工具，不会在系统范围安装原生工具链。

## 构建与运行 Windows EXE

原生 `build`、`run` 和原生测试还需要：

- LLVM Clang 与 `lld-link.exe`。
- Visual Studio Build Tools 的 **使用 C++ 的桌面开发**工作负载。
- Windows 10 或 Windows 11 SDK 的 x64 头文件和链接库。

先检查环境，再运行样例：

```powershell
.\arven.cmd doctor
.\arven.cmd run examples\hello.arven
.\arven.cmd build examples\hello.arven -o artifacts\hello.exe
.\arven.cmd test examples\counter.arven --native
.\arven.cmd test examples\counter.arven --release
```

`doctor` 分别报告 VM 与原生条件。缺少原生依赖时退出码为 2，即使 VM 测试可用。Blood 发布包原有的 `bin` 与 `share` 布局应保持完整；可用 `--blood PATH` 或 `ARVEN_BLOOD` 显式指定固定版本后端。

## 命令

| 命令 | 行为 |
|---|---|
| `arven new DIRECTORY` | 创建 `main.arven` 和描述用的 `arven.json`，拒绝覆盖已有目标。 |
| `arven check [SOURCE]` | 检查 Arven 源码，再检查生成的 Blood 包。 |
| `arven emit [SOURCE] [-o DIRECTORY]` | 写入 Blood 源码和源码映射，不调用 Blood。 |
| `arven test [SOURCE]` | 使用 Blood VM 运行具名测试。 |
| `arven test [SOURCE] --native` | 使用 Windows 原生代码运行测试。 |
| `arven test [SOURCE] --release` | 使用原生优化构建运行测试。 |
| `arven build [SOURCE] [-o OUTPUT.exe]` | 构建 Windows x64 EXE。 |
| `arven build [SOURCE] --emit-ir [-o DIRECTORY]` | 导出 LLVM IR。 |
| `arven run [SOURCE] [--release]` | 原生构建并运行程序。 |
| `arven doctor` | 检查工具链条件。 |
| `arven --help` / `arven --version` | 显示帮助或版本。 |

`SOURCE` 是单个 `.arven` 文件，或包含 `main.arven` 的目录。省略时读取当前目录的 `main.arven`。首版 CLI 不通过 `arven.json` 选择其它入口。返回结构化结果的命令支持 `--json`。

默认生成目录位于源码旁的 `.arven` 下。显式 `emit -o` 目录必须为空，或带有 Arven 生成目录标记。源码诊断包含文件、行、列和 `AV` 开头的代码。

## 当前语言范围

支持有符号 64 位 `int`、`bool`、`string`、`let` / `var`、函数、`if` / `else`、`while`，以及带 `assert` 的具名 `test`。算术溢出和除法错误视为失败，不把静默整数回绕视为合法结果。`let` 绑定和参数不能重新赋值。

程序可以打印字符串。**测试块及其调用函数中的 `print` 输出会被丢弃**，以便同一测试在 VM 和原生模式执行；首版尚无标准输出内容断言 API。

源码必须是有效 UTF-8，单文件最多 65,536 个 UTF-16 代码单元。首版只编译一个文件，不提供模块、数组、浮点数、用户定义类型、泛型、异步或任意 Blood 源码嵌入。详见[语言说明](docs/language.md)和[设计说明](docs/design.md)。

## 验证修改与生成分发包

```powershell
# C# 测试、样例检查、VM 测试和负向场景
powershell -NoProfile -ExecutionPolicy Bypass -File .\eng\verify.ps1

# 额外执行原生 / Release 测试、EXE 构建与实际运行
powershell -NoProfile -ExecutionPolicy Bypass -File .\eng\verify.ps1 -Native

# 生成 Windows x64 分发 ZIP
powershell -NoProfile -ExecutionPolicy Bypass -File .\eng\package.ps1
```

ZIP 默认写入 `artifacts/packages/arven-0.1.0-dev-win-x64.zip`，同目录另有 SHA-256 校验文件。它依赖 Windows x64 .NET 11 运行时或 SDK：让 `dotnet` 位于 PATH，或用 `ARVEN_DOTNET` 指向该安装中的可执行文件。解压后运行包内的 `arven.cmd`。分发包包含 Arven 程序集、样例、文档和许可声明，不包含 .NET SDK、运行时、Blood 或仓库的 `eng` 脚本；使用 `--blood`、`ARVEN_BLOOD` 或 PATH 选择单独安装的 Blood 后端。ZIP 内有单独的使用说明；上面的安装、还原、验收和打包命令仅用于源码仓库。

验收禁用 Blood 结果缓存，并核对实际执行数；每轮使用独立生成目录。日志、测试结果和汇总 JSON 位于 `artifacts/verification`，不提交到仓库。Windows CI 工作流执行安装、锁定依赖还原、脚本检查、完整原生验收和打包；仓库包含工作流文件不代表已通过 GitHub 托管运行。实测基线与覆盖范围见[验收说明](docs/verification.md)。

## 仓库结构

```text
src/Arven.Compiler/   词法、语法、语义检查与 Blood 代码生成
src/Arven.Cli/        命令、工作目录和后端进程管理
tests/Arven.Tests/    前端、CLI、诊断与进程回归
examples/            .arven 小程序与测试
eng/                 安装、验收与打包脚本
docs/                语言、设计与验收说明
```

贡献方式见 [CONTRIBUTING.md](CONTRIBUTING.md)，安全报告见 [SECURITY.md](SECURITY.md)，变更见 [CHANGELOG.md](CHANGELOG.md)。

Arven 使用 [MIT 许可证](LICENSE)。Blood 等依赖保留各自条款，见 [THIRD_PARTY_NOTICES.md](THIRD_PARTY_NOTICES.md)。
