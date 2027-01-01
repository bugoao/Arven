# Arven

[简体中文](README.zh-CN.md)

Arven is a small, experimental programming language for Windows x64. It combines a C# frontend with pinned Blood v0.0.30 for checking, tests, and native executables. Source files use **`.arven`**. The current version is **0.1.0-dev**.

```text
Arven source → C# parsing and type checking → Blood source → Windows executable
```

The project focuses on a small set of explicit rules and short feedback cycles. It is an early language prototype: syntax and command behavior may change before a stable release.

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

## Start from source on Windows

Open PowerShell in the repository root. Set up the pinned .NET SDK and Blood backend in the repository's local tools directory:

```powershell
powershell -NoProfile -ExecutionPolicy Bypass -File .\eng\setup.ps1

.\eng\dotnet.cmd restore Arven.sln --locked-mode
.\eng\dotnet.cmd build Arven.sln --no-restore
.\eng\dotnet.cmd test Arven.sln --no-build

.\arven.cmd check examples\hello.arven
.\arven.cmd test examples\hello.arven
```

Setup installs the SDK under `.tools/dotnet` and Blood under `.tools/blood/v0.0.30`. It supports `-SkipDotNet`, `-SkipBlood`, and `-CacheDirectory` for a separate download cache. An already populated cache can be used to supply the pinned archives without downloading them again.

The compiler, CLI, and tests target **.NET 11**. The SDK version is pinned in [global.json](global.json). `eng/dotnet.cmd` checks `ARVEN_DOTNET`, the repository SDK, then a PATH `dotnet` that can resolve the current SDK selection. `ARVEN_DOTNET` selects a `dotnet.exe` explicitly. NuGet restore uses the official source in `NuGet.Config` and committed `packages.lock.json` files.

Building the C# solution and emitting Blood source do not require Blood. VM tests require the backend, but do not require Clang or Windows native compiler libraries. Setup downloads tools; it does not install the native toolchain system-wide.

## Build and run a Windows executable

Native `build`, `run`, and native tests additionally require:

- LLVM Clang and `lld-link.exe`.
- Visual Studio Build Tools with the **Desktop development with C++** workload.
- A Windows 10 or Windows 11 SDK with x64 headers and libraries.

Check the environment, then run or build a sample:

```powershell
.\arven.cmd doctor
.\arven.cmd run examples\hello.arven
.\arven.cmd build examples\hello.arven -o artifacts\hello.exe
.\arven.cmd test examples\counter.arven --native
.\arven.cmd test examples\counter.arven --release
```

`doctor` reports VM and native readiness separately. It returns exit code 2 when native prerequisites are missing, even if VM tests can run. Keep Blood's `bin` and `share` release layout together. `--blood PATH` or `ARVEN_BLOOD` can select the pinned backend explicitly.

## Commands

| Command | Behavior |
|---|---|
| `arven new DIRECTORY` | Creates `main.arven` and a descriptive `arven.json`; refuses an existing destination. |
| `arven check [SOURCE]` | Checks Arven source, then the generated Blood package. |
| `arven emit [SOURCE] [-o DIRECTORY]` | Writes Blood source and a source map without running Blood. |
| `arven test [SOURCE]` | Runs named tests in the Blood VM. |
| `arven test [SOURCE] --native` | Runs tests as Windows native code. |
| `arven test [SOURCE] --release` | Runs tests using a native optimized build. |
| `arven build [SOURCE] [-o OUTPUT.exe]` | Builds a Windows x64 executable. |
| `arven build [SOURCE] --emit-ir [-o DIRECTORY]` | Exports LLVM IR. |
| `arven run [SOURCE] [--release]` | Builds and runs a native program. |
| `arven doctor` | Reports toolchain readiness. |
| `arven --help` / `arven --version` | Shows usage or version information. |

`SOURCE` is one `.arven` file or a directory containing `main.arven`. With no source argument, the CLI reads `main.arven` from the current directory. The initial CLI does not use `arven.json` to choose another entry file. Commands that return structured results accept `--json`.

Generated workspaces live under `.arven` beside the source. An explicit `emit -o` destination must be empty or marked as Arven-generated. Source diagnostics include a file, line, column, and `AV` code.

## Language scope

The initial language supports signed 64-bit `int`, `bool`, `string`, `let` and `var`, functions, `if` / `else`, `while`, and named `test` blocks with `assert`. Arithmetic overflow and division errors are failures rather than valid wrapped integer results. `let` bindings and parameters cannot be reassigned.

Programs can print strings. **Inside tests, `print` output is discarded**, including output from called functions, so the same tests can execute in VM and native modes. There is no stdout assertion API yet.

Source must be valid UTF-8 and is limited to 65,536 UTF-16 code units. The current language compiles one file and has no modules, arrays, floating point, user-defined types, generics, async, or arbitrary Blood source embedding. See the [language reference (Chinese)](docs/language.md) and [design notes](docs/design.md).

## Verify changes and build a package

```powershell
# C# tests, sample checks, VM tests, and negative cases
powershell -NoProfile -ExecutionPolicy Bypass -File .\eng\verify.ps1

# Also native / release tests, EXE build, and actual execution
powershell -NoProfile -ExecutionPolicy Bypass -File .\eng\verify.ps1 -Native

# Create a Windows x64 distribution ZIP
powershell -NoProfile -ExecutionPolicy Bypass -File .\eng\package.ps1
```

The ZIP is written to `artifacts/packages/arven-0.1.0-dev-win-x64.zip`, with a sibling SHA-256 checksum file. It is framework-dependent: install the Windows x64 .NET 11 runtime or SDK with `dotnet` on PATH, or set `ARVEN_DOTNET` to that installation's executable. Extract the archive and invoke its `arven.cmd`. The package contains Arven assemblies, examples, documentation, and license notices; it does not contain the .NET SDK, runtime, Blood, or the repository's `eng` scripts. Select a separately installed Blood backend with `--blood`, `ARVEN_BLOOD`, or PATH. The archive has its own usage README; the setup, restore, verification, and packaging commands above apply to a source checkout.

Verification disables Blood's verdict cache and checks how many tests actually ran. Each run uses a new output directory. Logs, test results, and summary JSON are written under `artifacts/verification` and are not committed. The Windows CI workflow runs setup, locked restore, script checks, native verification, and packaging; a workflow file in source does not imply a hosted run has passed. See [verification notes](docs/verification.md) for the baseline and its limits.

## Repository guide

```text
src/Arven.Compiler/   Lexer, parser, semantic checks, Blood generation
src/Arven.Cli/        Commands, workspaces, backend process management
tests/Arven.Tests/    Frontend, CLI, diagnostics, and process regressions
examples/            Small .arven programs and tests
eng/                 Setup, verification, and packaging scripts
docs/                Language, design, and verification notes
```

Read [CONTRIBUTING.md](CONTRIBUTING.md), [SECURITY.md](SECURITY.md), and [CHANGELOG.md](CHANGELOG.md) for contribution, reporting, and change information.

Arven is licensed under the [MIT License](LICENSE). Blood and other dependencies retain their own terms; see [THIRD_PARTY_NOTICES.md](THIRD_PARTY_NOTICES.md).
