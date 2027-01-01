# Security policy

Arven 0.1.0-dev is experimental. Security fixes are developed on the current development branch; older development snapshots are not maintained separately.

## Reporting a vulnerability

If GitHub private vulnerability reporting is enabled for this repository, use **Security → Report a vulnerability** to contact maintainers privately.

If that option is unavailable, open an issue containing only a non-sensitive summary and ask the maintainer for a private route. Do not put credentials, private source, exploit payloads exposing other users, or sensitive system details in a public issue. The project does not claim a dedicated security email, response-time guarantee, or bug bounty.

When a private route is available, include the affected version, platform, smallest reproducing input, expected and actual results, and impact. Review logs before sharing: source diagnostics and `doctor` can contain local paths and environment details.

## Execution boundaries

`check` and `test` invoke the configured Blood executable. Native tests and `run` execute generated native code. Use a trusted Blood installation; `--blood` or an environment variable selects an executable with the user's normal process permissions.

Source-size limits, output bounds, deadlines, and Windows process groups protect the normal workflow from some accidental failures. They are not a sandbox for hostile source, native programs, or backends and do not provide operating-system isolation.

Report third-party vulnerabilities to the respective maintainers when appropriate. Dependencies are described in [THIRD_PARTY_NOTICES.md](THIRD_PARTY_NOTICES.md).
