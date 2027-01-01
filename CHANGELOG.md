# Changelog

Notable user-visible changes are recorded here. The project is pre-release; the development version has no compatibility promise.

## Unreleased — 0.1.0-dev

### Added

- A C# frontend targeting .NET 11, with UTF-8 lexing, parsing, semantic checks, and Blood generation.
- Signed 64-bit integers, booleans, strings, local bindings, functions, conditionals, and loops.
- Named tests and assertions with VM, native, and release commands.
- Windows commands for project creation, checking, source emission, LLVM IR export, native build / run, and environment checks.
- Source maps, JSON diagnostics, bounded backend output, process deadlines, and exclusive generated workspaces.
- English and Chinese getting-started documentation, contribution and security guidance, and public repository tooling.
- Repository-local pinned SDK / backend setup, dependency lock files, Windows CI, and a framework-dependent distribution package without bundled third-party runtimes.

### Fixed

- Tests that call output functions provide a VM-compatible null output service. Test output is discarded consistently across VM and native execution.
- Failed tests use structured backend identities for source locations, preventing assertion strings and similar test names from misdirecting diagnostics.
- Backend deadlines include output draining and controlled descendant cleanup on Windows.
- Windows PowerShell verification handles UTF-8, fresh output directories, arithmetic failure categories, and actual test execution counts.
- The source launcher no longer expands its received arguments a second time through `CALL`.
- Setup selects the first curl application when PATH contains multiple installations, as on GitHub's Windows runners.
- Successful repository script tests return exit code zero even after testing a deliberately failing child process.

No public release has been tagged by this changelog.
