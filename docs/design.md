# Design notes

Arven is a small, experimental language for Windows x64 programs and tests. Source uses `.arven`; the command and directory name are `arven`. The name is a chosen name, without a claim of worldwide uniqueness or trademark clearance.

## Architecture

```text
UTF-8 source
  → C# lexer and parser
  → semantic analysis and explicit diagnostics
  → generated Blood source and source map
  → pinned Blood CLI
  → VM tests or native Windows output
```

The frontend, CLI, and xUnit suite target .NET 11. The backend is fixed at Blood v0.0.30. Arven uses its public CLI rather than constructing internal BIR or depending on private compiler object layouts. The first implementation does not integrate CLR objects or call a Blood DLL.

The generated package is an implementation detail. Arven validates its source first, then preserves a map from generated lines to source spans for backend diagnostics. Failed tests use structured identities, so assertion strings do not choose a source position.

## A small first language

Initial values are signed 64-bit `int`, `bool`, and `string`. Functions, local bindings, branches, loops, and named tests exercise the complete development path. The first compiler handles one file; modules, user-defined types, floating point, async, and a package manager are outside the current implementation.

Integers have an explicit range. Overflow, division by zero, short-circuit behavior, and native execution need targeted checks; accepting a typed program alone does not establish runtime behavior.

Strings are used by value. Generation clones owned string values where necessary to avoid borrowed values escaping their owner. This has copying costs; changing that choice should be supported by measurements and ownership regressions.

`print` requires Blood's standard-output service, and that requirement propagates through calls. Tests using output provide `std.sys.Stdio.Null`, allowing the same tests to execute in VM and native modes. Test output is discarded. Ordinary programs use real standard output. There is no stdout assertion API in this version.

## Familiar syntax and tools

| Reference | Choice in Arven |
|---|---|
| Rust-style function and parameter syntax | `fn add(a: int, b: int) -> int` and immutable `let`. |
| Explicit mutable bindings | `var` identifies a local that can be reassigned. |
| Named tests alongside code | `test "description"` and `assert`. |
| C# / .NET tooling | SDK builds, xUnit, and `dotnet test` maintain the frontend. |
| Blood checking and compilation | Generate ordinary Blood source and invoke the pinned toolchain. |

These are limited syntax and workflow choices, not source compatibility or another language's full type system or safety guarantees.

## Verification layers

1. Frontend and CLI tests cover parsing, types, error locations, maps, input bounds, workspaces, and process behavior.
2. Generated packages run through Blood checks and VM tests to exercise translation.
3. Native and release tests, executable construction, and actual Windows execution cover separate backend paths.

The adapter uses argument arrays, captures both output streams, retains exit status, bounds output and duration, and manages controlled descendants on Windows. Generated directories are locked while in use. These measures serve a trusted local toolchain and do not isolate hostile programs from the operating system.

Changing Blood versions requires repeating all relevant verification layers. Small examples do not establish large-program performance or general compiler correctness. See [verification.md](verification.md) for the recorded baseline and limits.
