# Arven 0.1.0-dev — Windows x64

[English](README.md)

此分发包包含实验性 Arven CLI、样例和文档。源码后缀为 `.arven`。它依赖单独安装的 .NET 和 Blood。

## 运行条件

1. 从 Microsoft 安装 **Windows x64 .NET 11 运行时**；.NET 11 SDK 也包含可用运行时。让该安装的 `dotnet` 位于 PATH，或将 `ARVEN_DOTNET` 设为它的完整 `dotnet.exe` 路径。`dotnet --list-runtimes` 应显示 `Microsoft.NETCore.App 11.x`。
2. 单独安装完整的 **Blood v0.0.30 Windows x64 发布包**，保留 `bin` 和 `share` 的相对布局。用 `--blood PATH` 指定 `blood.exe`，将 `ARVEN_BLOOD` 设为它的完整路径，或把其 `bin` 加入 PATH。请使用可信的后端可执行文件。

本包不包含 .NET SDK、运行时、Blood 或源码仓库的安装脚本。运行本包不要求安装 .NET SDK。

## 试用 CLI

在解压目录打开 PowerShell。准备好依赖后执行：

```powershell
.\arven.cmd --version
.\arven.cmd check examples\hello.arven
.\arven.cmd test examples\hello.arven
.\arven.cmd --help
```

也可以从其它工作目录通过完整路径调用 `arven.cmd`。源码和输出参数相对于当前目录解析，除非传入绝对路径。省略源码参数时读取当前目录的 `main.arven`。

`emit` 不调用 Blood，直接导出 Blood 源码和源码映射。`check` 与默认 VM 测试需要 Blood，但不需要 Clang 或 Windows C++ 库。

## 原生程序和测试

原生 `build`、`run` 和测试还需要 LLVM Clang、`lld-link.exe`、Visual Studio Build Tools 的“使用 C++ 的桌面开发”工作负载，以及 Windows 10 或 11 SDK 的 x64 头文件和库。准备后执行：

```powershell
.\arven.cmd doctor
.\arven.cmd run examples\hello.arven
.\arven.cmd build examples\hello.arven -o hello.exe
.\arven.cmd test examples\counter.arven --native
.\arven.cmd test examples\counter.arven --release
```

缺少原生依赖时，`doctor` 返回 2，即使 VM 测试可用。所有测试模式中的 `print` 输出都会被丢弃；普通程序输出仍写入终端。

详见[语言说明](docs/language.md)、[设计说明](docs/design.md)和[验收说明](docs/verification.md)。验收说明中引用 `eng` 的命令用于单独的源码仓库，不适用于此分发包。

Arven 使用 [MIT 许可证](LICENSE)。外部依赖保留各自条款，见 [THIRD_PARTY_NOTICES.md](THIRD_PARTY_NOTICES.md)。
