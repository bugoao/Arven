# Third-party software

Arven's original source is licensed under the MIT license in LICENSE. External tools keep their own licenses. This repository and the Arven framework-dependent ZIP do not redistribute the Blood executable, .NET SDK/runtime, LLVM, Visual Studio Build Tools, or Windows SDK.

## Blood 0.0.30

Blood is an independent compiler and runtime project by Anomaly. Arven invokes its public CLI.

- Project: https://github.com/anomalyco/blood
- Pinned release: https://github.com/anomalyco/blood/releases/tag/v0.0.30
- License: MIT; copyright (c) 2026 Anomaly.

The optional setup script downloads the complete unmodified official Windows release into ignored `.tools/blood/v0.0.30`. Its `LICENSE`, `THIRD-PARTY-NOTICES.md`, and `UNICODE-LICENSE.txt` remain with that distribution; those files govern its own included dependencies. The download checksum is pinned in `eng/toolchain.json`.

## .NET

The optional setup script downloads Microsoft's .NET SDK, keeping its LICENSE.txt and ThirdPartyNotices.txt. Published Arven archives require a separately installed .NET 11 runtime. See https://github.com/dotnet/core and the notices included in your .NET installation.

## Test dependencies

These NuGet packages are development/test dependencies and are not included in the Arven CLI ZIP. Exact direct and transitive versions and content hashes are recorded in packages.lock.json files.

| Direct package | Version | Declared license |
|---|---|---|
| xunit | 2.9.3 | Apache-2.0 |
| xunit.runner.visualstudio | 3.1.4 | Apache-2.0 |
| Microsoft.NET.Test.Sdk | 17.14.1 | MIT |
| coverlet.collector | 6.0.4 | MIT |

Package metadata and bundled license files remain the authoritative terms for each package.
