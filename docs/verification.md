# Verification notes

This document records a reproducible Windows x64 baseline. It describes executed checks and their limits. A local result is not a GitHub Actions result or a guarantee for every installation. Generated evidence lives in ignored `artifacts` directories and is not required to clone or build the repository.

## Run the checks

From the repository root on Windows:

```powershell
powershell -NoProfile -ExecutionPolicy Bypass -File .\eng\setup.ps1

# C# tests, Blood checks, and VM integration
powershell -NoProfile -ExecutionPolicy Bypass -File .\eng\verify.ps1

# Also native / release tests, IR, EXE build, and actual execution
powershell -NoProfile -ExecutionPolicy Bypass -File .\eng\verify.ps1 -Native

.\eng\dotnet.cmd build Arven.sln --configuration Release --no-restore --nologo
```

Native checks need Clang / lld-link, Visual Studio C++ build tools, and a Windows SDK. `arven.cmd doctor` reports readiness. Public repository preparation adds checks; generated results from each run are authoritative for that run's counts.

## Public repository acceptance

Rechecked on **2027-01-01** after adding the public repository files and backend-response regressions:

| Check | Observed result |
|---|---|
| Complete xUnit suite | **134 passed, 0 failed, 0 skipped.** |
| Complete native integration | **36 scenarios passed, 0 failed.** |
| Installer and source-launcher script tests | **25 passed, 0 failed.** |
| Source-launcher regression, red → green | **20 passed / 1 failed → 21 passed / 0 failed.** |
| Multiple-curl download regression, red → green | **23 passed / 2 failed → 25 passed / 0 failed.** |
| Clean source export | All tracked source files exported without `.git`, `.tools`, `bin`, or `obj`; setup, locked restore, 134 xUnit tests, and all 36 native scenarios passed. |
| Distribution ZIP | **12 package checks passed, 0 failed**: checksum, contents, relative documentation links, isolated runtime-only startup, help/version, caller-relative source/output, error exits, PATH fallback, backend checking, and actual VM execution. |
| Additional package path check | Startup from a directory containing Chinese characters and spaces passed. |

The clean source export installed the pinned SDK and Blood from previously downloaded official archives. Setup rechecked their fixed hashes before extracting them into the new checkout. This verifies cached installation and source independence; it does not count as a fresh network download or a clean Windows installation. Native integration reused the host's installed C++ toolchain.

The package checks copied only `dotnet.exe`, `host`, `shared`, and runtime notices into an isolated installation: `dotnet --list-sdks` returned no SDKs. They called the extracted launcher from an unrelated working directory with a restricted PATH and verified two VM tests actually executed and passed. Package archives and all generated evidence remain ignored by Git.

The source launcher previously used `CALL`, which expanded literal `%WINDIR%` text in an argument a second time. Its regression passes the literal text at the launcher's boundary and verifies ordinary arguments, Unicode and spaces, the caller directory, and delegated failure exit codes. Directly transferring to the SDK wrapper removes that extra expansion. Normal Windows shell quoting still applies: a calling shell can expand `%...%` before the launcher receives an argument.

The first hosted CI run exposed a download path that cached installation did not exercise: `Get-Command curl.exe` returned both the Windows and Git installations, and invoking their combined paths failed before any request. Setup now selects the first application in PATH order. Four local fixture regressions cover multiple candidates, a single candidate, cleanup after the preferred downloader fails, and the web-request fallback when no curl exists. They make no network requests.

The next hosted run downloaded and installed both pinned archives successfully. It also exposed a script-entrypoint issue: all 25 script tests passed, but an intentional child failure left a nonzero native exit code for GitHub's PowerShell wrapper. The suite now returns zero explicitly after its assertions and cleanup succeed. Reproducing the wrapper locally changed its result from exit 1 to exit 0 with the same 25 passing tests.

## Baseline before public repository preparation

Recorded on **2027-01-01**, with final integration timestamp **2027-01-01T08:12:04.9670203+00:00**. The environment used .NET SDK 11.0.101, .NET Runtime 11.0.1, C# 15.0, fixed Blood v0.0.30, and Windows x64. The complete script ran with Windows PowerShell 5.1.26100.10248.

| Check | Observed result |
|---|---|
| Initial C# regression baseline | 99 passed, 0 failed, 0 skipped. |
| Diagnostic location, red → green | 4 failed and 4 passed → 8 passed. |
| Test output, red → green | 2 failed and 1 passed → 3 passed. |
| Complete xUnit suite | **110 passed, 0 failed, 0 skipped.** |
| Debug and Release builds | 0 warnings and 0 errors each. |
| Complete native integration | **36 scenarios passed, 0 failed.** |
| hello / counter / strings | 2 / 9 / 3 tests executed and passed respectively in each of VM, native, and release modes. |
| Direct and transitive output calls | 2 executed and passed per mode; 0 cached and 0 refused. |
| Failed assertion after printing | 1 test executed and failed as intended per mode; diagnostic points to source line 2. |
| Integer overflow | Each mode executed the test and reported `integer_overflow`. |
| LLVM IR | 32 non-empty `.ll` files totaling 3,123,057 bytes. |
| Standalone Windows EXE | 107,008 bytes; exit 0; output `Hello, Arven! 你好，Windows！`. |

Deliberately rejected inputs count as successful integration scenarios when the expected failure, execution count, and diagnostics match; they are not successful language tests. Verification disables Blood's verdict cache and checks actual execution and refusal counts. Every run writes generated artifacts to a fresh directory.

## Regressions covered by the baseline

- Tests calling output functions were missing a standard-output provider. They now use a VM-compatible null output layer. A pure test stays pure when an unused output function exists in the same file.
- Details resembling `main.blood:999:1`, prefix-related names, and text naming another test could misdirect source positions. Exact structured test identities now determine locations; ordinary compiler coordinates still use source maps.
- A backend parent could exit while a descendant held an output pipe. Deadlines cover process exit and stream draining, with controlled Windows descendant cleanup.
- Windows PowerShell verification handles UTF-8 source and output, checks multilingual sample output and actual arithmetic failure categories, and creates fresh artifact directories.

The overflow scenario distinguishes a real arithmetic trap from an ordinary failed comparison. A silently wrapped value would pass its language assertion and fail the expected-failure scenario. A normal assertion failure fails the required `integer_overflow` detail check.

VM assertions report `assertion_failed`; native assertions report `blood failure: assert failed`. Verification checks each mode's observed format along with execution, exit status, and source location.

## Evidence produced locally

- `artifacts/verification/latest/integration-summary.json`: scenario results, expected and actual exit codes, and executable path.
- `artifacts/verification/latest/arven.trx`: complete xUnit results.
- Scenario JSON and generated workspaces under `artifacts/verification`: backend details and reproducing sources.

C# warnings are treated as errors. Compiler builds supply the type and warning checks; there is no separately configured linter or type checker.

## Coverage limits

The baseline covers one Windows x64 installation with fixed Blood. It did not validate clean-machine setup, other operating systems or architectures, complete fuzzing, large-program performance, disk-failure injection, restricted Windows Job environments, or every hand-built AST accepted by lower-level APIs.

Public preparation added automated regressions for malformed backend JSON schema handling and preserving partial logs after cancellation. Process-runner cancellation has automation, but an interactive Ctrl+C session was not part of these checks.

Windows Job assignment happens after process start. It manages trusted toolchain processes and does not isolate hostile executables. Test `print` output is discarded, and stdout-content assertions are not implemented.
