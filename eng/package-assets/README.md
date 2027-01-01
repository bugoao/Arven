# Arven 0.1.0-dev for Windows x64

[简体中文](README.zh-CN.md)

This archive contains an experimental Arven CLI, examples, and documentation. Arven source files use `.arven`. This is a framework-dependent package: .NET and Blood are installed separately.

## Requirements

1. Install the **Windows x64 .NET 11 runtime** from Microsoft. A .NET 11 SDK also includes a suitable runtime. Put that installation's `dotnet` on PATH, or set `ARVEN_DOTNET` to its full `dotnet.exe` path. `dotnet --list-runtimes` should show `Microsoft.NETCore.App 11.x`.
2. Install the complete **Blood v0.0.30 Windows x64 release** separately. Keep its `bin` and `share` directories together. Select `blood.exe` with `--blood PATH`, set `ARVEN_BLOOD` to its full path, or add its `bin` directory to PATH. Use a trusted backend executable.

The archive does not include the .NET SDK or runtime, Blood, or source-repository setup scripts. You do not need a .NET SDK to run this package.

## Try the CLI

Open PowerShell in the extracted directory. After setting up the dependencies:

```powershell
.\arven.cmd --version
.\arven.cmd check examples\hello.arven
.\arven.cmd test examples\hello.arven
.\arven.cmd --help
```

You can call `arven.cmd` by its full path from another working directory. Source and output arguments remain relative to your current directory unless you pass absolute paths. With no source argument, commands read `main.arven` from that current directory.

`emit` writes Blood source and a source map without invoking Blood. `check` and default VM tests require Blood but do not need Clang or Windows C++ libraries.

## Native programs and tests

Native `build`, `run`, and tests additionally need LLVM Clang, `lld-link.exe`, Visual Studio Build Tools with the Desktop development with C++ workload, and a Windows 10 or 11 SDK with x64 headers and libraries. Then run:

```powershell
.\arven.cmd doctor
.\arven.cmd run examples\hello.arven
.\arven.cmd build examples\hello.arven -o hello.exe
.\arven.cmd test examples\counter.arven --native
.\arven.cmd test examples\counter.arven --release
```

`doctor` returns 2 when native prerequisites are missing, even if VM testing is available. Test `print` output is discarded in all test modes; ordinary program output is written to the terminal.

See the [language reference (Chinese)](docs/language.md), [design notes](docs/design.md), and [verification notes](docs/verification.md). Commands in those verification notes that mention `eng` apply to a separate source checkout, not this archive.

Arven is licensed under the [MIT License](LICENSE). External dependencies retain their own terms; see [THIRD_PARTY_NOTICES.md](THIRD_PARTY_NOTICES.md).
