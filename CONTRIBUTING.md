# Contributing to Arven

Arven is an early Windows x64 language prototype. Small changes that make its documented behavior clearer, more reproducible, or more reliable are useful contributions. Discuss changes to syntax, runtime semantics, or the toolchain in an issue before investing in a large implementation.

## Development environment

Use Windows x64 and the SDK pinned in `global.json`. Process infrastructure tests use Windows PowerShell. From the repository root:

```powershell
powershell -NoProfile -ExecutionPolicy Bypass -File .\eng\setup.ps1
.\eng\dotnet.cmd restore Arven.sln --locked-mode
.\eng\dotnet.cmd build Arven.sln --no-restore
.\eng\dotnet.cmd test Arven.sln --no-build
```

The C# suite does not require a working Blood installation. Backend integration needs the pinned Blood release. Native integration additionally needs Clang / lld-link, Visual Studio C++ build tools, and a Windows SDK. Run `arven.cmd doctor` to check those prerequisites.

## Making a change

1. Keep the change focused on one behavior. Describe the input or state demonstrating the problem.
2. Read callers and source mappings when changing a compiler or CLI contract. Preserve documented errors and exit behavior.
3. Add a regression test for a bug. Demonstrate red before the implementation change and green after it. Exercise normal, boundary, and failure behavior where relevant.
4. Update the language reference and both READMEs when changing user-visible behavior. Add an Unreleased changelog entry.
5. Run the appropriate checks and report actual results in the pull request. State missing prerequisites when a check cannot run.

Tests use xUnit and scenario-based names such as `test_<scenario>_when_<condition>_returns_<outcome>`. Prefer compiler or CLI behavior over tests that repeat implementation details.

## Verification

```powershell
# Exercise installer and archive checks using local fixtures
powershell -NoProfile -ExecutionPolicy Bypass -File .\eng\test-scripts.ps1

# Full local validation, including native and release execution
powershell -NoProfile -ExecutionPolicy Bypass -File .\eng\verify.ps1 -Native

# Build the C# solution in Release configuration
.\eng\dotnet.cmd build Arven.sln --configuration Release --no-restore
```

The script tests use local fixture archives and temporary directories to check cached hashes, installation layout, repeat installs, protected existing destinations, and malformed or traversal-containing ZIP files. The integration script performs a locked dependency restore before building. Keep committed lock files consistent with intentional package changes.

For a frontend change, the xUnit suite is the starting point. Changes to emitted Blood, backend invocation, arithmetic, effects, strings, or source mapping should also exercise the relevant VM and native scenarios. A successful VM test does not verify a native executable.

C# warnings are errors. Follow surrounding formatting, naming, and error handling. Avoid unrelated reformatting, a second configuration system, or incidental language expansion in a bug fix.

Generated `.arven`, `bin`, `obj`, tool downloads, logs, results, and `artifacts` content belong in ignored directories. Distribution archives and downloaded NuGet packages are also ignored; keep the Git repository limited to source, tests, documentation, and configuration. Never include credentials, private keys, or private sample data.

## Issues and pull requests

A useful bug report includes the smallest source sample, exact command, expected and actual behavior, and versions from `arven --version` and `doctor`. Review output before posting: diagnostics and environment logs can contain absolute paths or source text.

A useful pull request explains the trigger, resulting behavior, scope, and exact checks run. Link the related issue when one exists. Follow [SECURITY.md](SECURITY.md) for sensitive vulnerability reports.

Contributions are made under the [MIT License](LICENSE). Preserve third-party notices and describe new dependencies in [THIRD_PARTY_NOTICES.md](THIRD_PARTY_NOTICES.md).
