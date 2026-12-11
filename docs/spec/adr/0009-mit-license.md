# ADR-0009: MIT license

Status: Accepted (2026-11-07, owner decision)

## Context

The license was open question D-001 ([02](../02-platform-build-packaging.md#10-open-questions)). It determines which dependencies and corpus files PowerSharp can use and how others can use PowerSharp.

## Decision

PowerSharp is released under the MIT License. Every package carries `PackageLicenseExpression` = `MIT`, and the repository root has a `LICENSE` file with the MIT text.

## Consequences

- Runtime dependencies (the .NET shared framework and the Microsoft packages in the allow-list) are MIT-licensed or compatible.
- Rust crates must be under licenses compatible with MIT distribution of binaries (MIT, Apache-2.0, BSD, Zlib, ISC, Unicode-3.0); `cargo-deny` enforces this ([02](../02-platform-build-packaging.md#23-rust-dependencies)). Third-party notices ship with the native package.
- Data generated from third-party sources (Unicode Character Database, Unicode-licensed; ECMA-376 preset definitions; HTML entity tables) needs its notice in `THIRD-PARTY-NOTICES.md`.
- Test corpus files keep their own licenses (manifest per file, [36](../36-testing-conformance.md)); copyleft-licensed test files (for example MPL-2.0 LibreOffice documents) may be used for testing but are not redistributed inside packages.
- The clean-room process (ADR-0006) and the legal review before the first public release (FR-GEN-006) still apply; the license choice does not change them.
