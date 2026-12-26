# E33 — VBA projects

- Status: todo
- Milestones: M5, M7
- Priority: P1
- Spec: [33-vba.md](../spec/33-vba.md)
- Depends on: E06, E21, E22, E32, E38, E39
- Goal: Embedded VBA projects load, edit and save as data per [MS-OVBA] without ever running code, macro-enabled formats keep their projects while macro-free saves drop them with a warning, signatures are preserved or cleanly invalidated, and a static macro risk report plus a read-mostly agent surface let agents and scanners reason about macros safely.

## Scope

The VBA project model, the MS-OVBA compression algorithm, the `dir`, module, `PROJECT` and `PROJECTwm` streams with code pages, designer and protection stream preservation, editing and source-only writing, `vbaProject.bin` placement and PPT storage, removal on macro-free save, legacy/agile/V3 signature recognition and preservation, macro hyperlink validation, the static macro risk report, the agent surface, limits, robustness and tests. CFB containers are E06; PPT storage location is E22; signature cryptographic primitives and the deck-wide signature list are E32; deck-level security scanning and SARIF are E40.

## Exit criteria

1. Every P0 and P1 requirement of chapter 33 is implemented and tested (TR-VBA-009).
2. Macro-enabled fixtures round-trip verbatim when unchanged; edited projects write source-only bytes PowerPoint recompiles and runs.
3. Macro-free saves drop projects and macro hyperlinks with `PS3306`; signatures are preserved or dropped with `PS3308` as specified.
4. The risk scan passes its rule fixtures and false-positive budget; no VBA code executes, compiles or reaches the OS.
5. VBA operations, `DeckView` fields and PSL3301–PSL3305 ship with schemas and catalog entries.

## Stories

### S33.01 — MS-OVBA project parsing

- Status: todo
- Milestone: M5
- Priority: P1
- Depends on: S06.04, S01.07
- Spec: FR-VBA-001..006, FR-VBA-020..026, FR-VBA-040..045, FR-VBA-060..064, IR-VBA-002, SR-VBA-002
- Story: As a content-processing developer, I want VBA projects parsed into modules, references and properties, so that macro content can be inspected and preserved across conversions.
- Acceptance criteria:
  1. Every macro-enabled fixture parses into modules of the right kind with decoded source and typed references.
  2. Designer storages, protection values and host streams are preserved.
  3. The project is parsed only when `VbaProject` is accessed.

#### T33.01.01 — Project storage and lazy load

- Status: done
- Estimate: S
- Depends on: T06.04.01
- Spec: FR-VBA-001, FR-VBA-002, FR-VBA-003, FR-VBA-004, FR-VBA-005
- Files: src/PowerSharp/Vba/VbaProjectLocator.cs, src/PowerSharp/Vba/VbaProjectReader.cs
- Done when: The OOXML `vbaProject.bin` (by relationship and content type) and the PPT storage bytes open as compound files on first `VbaProject` access; unmapped streams and storages are preserved; no project without macros.
- Tests: tests/PowerSharp.Tests/Vba/VbaProjectLocatorTests.cs asserts lazy parsing (a parse counter) and preservation of a custom host stream.

#### T33.01.02 — dir stream records

- Status: done
- Estimate: M
- Depends on: T33.01.01, T33.03.01
- Spec: FR-VBA-020, FR-VBA-021, FR-VBA-025, FR-VBA-026, SR-VBA-002
- Files: src/PowerSharp/Vba/Dir/DirStreamReader.cs, src/PowerSharp/Vba/Dir/DirRecord.cs
- Done when: The decompressed `dir` stream parses the project information records with code-page decoding (unavailable page falls back with `PS3302`), skips and preserves unknown records by size, and reports overruns as `PS3303`.
- Tests: tests/PowerSharp.Tests/Vba/Dir/DirStreamReaderTests.cs covers every record, an unavailable code page, an unknown record and an overrun.

#### T33.01.03 — References

- Status: done
- Estimate: S
- Depends on: T33.01.02
- Spec: FR-VBA-022
- Files: src/PowerSharp/Vba/Dir/ReferenceReader.cs
- Done when: Registered, project, control (twiddled and extended) and original-type-lib references parse into the matching `VbaReference` subclasses with their names.
- Tests: tests/PowerSharp.Tests/Vba/Dir/ReferenceReaderTests.cs covers each reference kind.

#### T33.01.04 — Modules and source

- Status: done
- Estimate: M
- Depends on: T33.01.02
- Spec: FR-VBA-023, FR-VBA-024, FR-VBA-040, FR-VBA-041, FR-VBA-042, FR-VBA-043, FR-VBA-045, IR-VBA-002
- Files: src/PowerSharp/Vba/Modules/ModuleReader.cs, src/PowerSharp/Vba/Modules/ModuleKindResolver.cs
- Done when: Module records build modules; source decompresses from `TextOffset`, decodes with the code page, normalizes to CRLF and keeps attribute lines; kind is resolved from `MODULETYPE` and the `PROJECT` stream; name mismatches are repaired with `PS3304`.
- Tests: tests/PowerSharp.Tests/Vba/Modules/ModuleReaderTests.cs covers all four kinds, non-ASCII source and a name mismatch.

#### T33.01.05 — Designer storages

- Status: done
- Estimate: S
- Depends on: T33.01.04
- Spec: FR-VBA-044
- Files: src/PowerSharp/Vba/Modules/DesignerStoragePreserver.cs
- Done when: `UserForm` storages are preserved verbatim as the module's designer storage and re-emitted unchanged.
- Tests: tests/PowerSharp.Tests/Vba/Modules/DesignerStoragePreserverTests.cs round-trips a form with controls byte-identically.

#### T33.01.06 — PROJECT and PROJECTwm streams

- Status: done
- Estimate: S
- Depends on: T33.01.04
- Spec: FR-VBA-060, FR-VBA-061, FR-VBA-062, FR-VBA-063, FR-VBA-064
- Files: src/PowerSharp/Vba/ProjectStreamReader.cs, src/PowerSharp/Vba/ProjectWmReader.cs
- Done when: The `PROJECT` stream parses into properties and module lists with `CMG`/`DPB`/`GC` and host sections preserved and `IsLocked` set; `PROJECTwm` confirms names; document module cookies are set.
- Tests: tests/PowerSharp.Tests/Vba/ProjectStreamReaderTests.cs covers a locked project, host-extender sections and name confirmation.

### S33.02 — Model types and collections

- Status: todo
- Milestone: M5
- Priority: P1
- Depends on: T01.01.01
- Spec: IR-VBA-001, IR-VBA-003, FR-VBA-003
- Story: As a document-generation developer, I want a typed VBA model, so that macros are editable through a clean API that matches the rest of PowerSharp.
- Acceptance criteria:
  1. The model types of spec §3.2 exist with `IReadOnlyList<T>` plus mutation methods and are API-baselined.
  2. Options records validate.

#### T33.02.01 — Project, module and reference types

- Status: done
- Estimate: M
- Depends on: T01.01.01
- Spec: IR-VBA-001, IR-VBA-002
- Files: src/PowerSharp/Vba/VbaProject.cs, src/PowerSharp/Vba/VbaModule.cs, src/PowerSharp/Vba/VbaReference.cs, src/PowerSharp/Vba/VbaModuleCollection.cs, src/PowerSharp/Vba/VbaReferenceCollection.cs
- Done when: The types exist with the members of spec §3.2, sealed module subclasses per kind, CRLF source handling, and typed add and remove methods; public API is baselined.
- Tests: tests/PowerSharp.Tests/Vba/VbaModelTests.cs covers collection mutation, CRLF normalization and the API shape.

#### T33.02.02 — Options and wiring

- Status: done
- Estimate: XS
- Depends on: T33.02.01, T01.08.01
- Spec: IR-VBA-003, FR-VBA-003
- Files: src/PowerSharp/Vba/VbaReadOptions.cs, src/PowerSharp/Vba/VbaWriteOptions.cs, src/PowerSharp/Presentation.cs
- Done when: `VbaReadOptions` and `VbaWriteOptions` compose into load and save options; `Presentation.VbaProject` exposes and can create or clear the project.
- Tests: tests/PowerSharp.Tests/Vba/VbaOptionsTests.cs covers defaults and creating a project on a deck without one.

### S33.03 — Compression

- Status: todo
- Milestone: M5
- Priority: P1
- Depends on: T01.01.01
- Spec: FR-VBA-010..014, TR-VBA-001
- Story: As a format implementer, I want the MS-OVBA compression algorithm, so that project streams read and write correctly and safely.
- Acceptance criteria:
  1. The specification's worked examples decompress and recompress exactly.
  2. Malformed streams fail with `PS3301`, never hang or overrun.

#### T33.03.01 — Decompression

- Status: done
- Estimate: M
- Depends on: none
- Spec: FR-VBA-010, FR-VBA-011, FR-VBA-012, FR-VBA-014
- Files: src/PowerSharp/Vba/Compression/VbaDecompressor.cs
- Done when: Decompression implements MS-OVBA 2.4.1 with chunk headers, literal and copy tokens and position-dependent bit splits, bounds-checked on every read and copy, on pooled buffers, failing with `PS3301`.
- Tests: tests/PowerSharp.Tests/Vba/Compression/VbaDecompressorTests.cs runs the specification examples, a stored chunk and three corruption cases.

#### T33.03.02 — Compression

- Status: done
- Estimate: M
- Depends on: T33.03.01
- Spec: FR-VBA-013, TR-VBA-001
- Files: src/PowerSharp/Vba/Compression/VbaCompressor.cs
- Done when: Compression produces output the decompressor restores exactly, choosing copy or stored chunks for size, deterministically.
- Tests: tests/PowerSharp.Tests/Vba/Compression/VbaCompressorTests.cs round-trips random and worst-case inputs and asserts determinism.

### S33.04 — Editing and writing

- Status: todo
- Milestone: M5
- Priority: P1
- Depends on: S33.01, S33.03, S21.02
- Spec: FR-VBA-080..091, IR-VBA-004, SR-VBA-001, SR-VBA-003..009, FR-VBA-087
- Story: As a document-generation developer, I want to add, change and remove modules and references and write a valid project, so that generated decks can carry macros that PowerPoint runs.
- Acceptance criteria:
  1. Edited projects write source-only bytes PowerPoint recompiles and runs.
  2. Unchanged projects are copied verbatim.

#### T33.04.01 — Module and reference editing

- Status: done
- Estimate: S
- Depends on: T33.02.01
- Spec: FR-VBA-080, FR-VBA-081, FR-VBA-082, FR-VBA-083, FR-VBA-103
- Files: src/PowerSharp/Vba/VbaModuleCollection.cs, src/PowerSharp/Vba/VbaReferenceCollection.cs
- Done when: Adding modules creates valid attribute headers; names are validated and unique; document modules cannot be removed; references update; `VbaProject = null` and `RemoveVbaProject()` clear the project.
- Tests: tests/PowerSharp.Tests/Vba/VbaEditingTests.cs covers add, remove, invalid and duplicate names and the document-module refusal.

#### T33.04.02 — Project writer

- Status: done
- Estimate: L
- Depends on: T33.04.01, T33.03.02, T33.01.06
- Spec: FR-VBA-084, FR-VBA-085, FR-VBA-087, FR-VBA-088, FR-VBA-089, SR-VBA-001, SR-VBA-003..006, SR-VBA-009
- Files: src/PowerSharp/Vba/Writer/VbaProjectWriter.cs, src/PowerSharp/Vba/Writer/DirStreamWriter.cs, src/PowerSharp/Vba/Writer/ProjectStreamWriter.cs
- Done when: The writer builds the compound file with `PROJECT`, `PROJECTwm`, compressed `dir`, the `VBA` storage with `_VBA_PROJECT`, `dir` and module streams (source-only `PerformanceCache`, correct `MODULEOFFSET`), preserved designer and host streams, code-page handling and deterministic bytes; `ToBinary`/`FromBinary` round-trip.
- Tests: tests/PowerSharp.Tests/Vba/Writer/VbaProjectWriterTests.cs reads written projects back equal, asserts determinism and the recompile stub; the interop job (T33.11.01-style manual) confirms PowerPoint runs an added macro.

#### T33.04.03 — Verbatim copy on no change

- Status: done
- Estimate: S
- Depends on: T33.04.02
- Spec: FR-VBA-086, IR-VBA-004
- Files: src/PowerSharp/Vba/Writer/VbaWriteDecision.cs
- Done when: An unchanged project is copied byte for byte (cache and signatures kept); any edit switches it to source-only.
- Tests: tests/PowerSharp.Tests/Vba/Writer/VbaWriteDecisionTests.cs asserts byte-identical output for a loaded-and-saved project and a rebuild after one edit.

#### T33.04.04 — Part placement and PPT storage

- Status: done
- Estimate: S
- Depends on: T33.04.02, T21.02.01
- Spec: FR-VBA-090, FR-VBA-091, SR-VBA-007, SR-VBA-008
- Files: src/PowerSharp/Formats/Pptx/Writer/VbaPartWriter.cs, src/PowerSharp/Formats/Ppt/Writer/VbaStorageWriter.cs
- Done when: The PPTX writer emits `vbaProject.bin` with its content type and relationship and sets the macro-enabled main content type; writing a project into PPTX (macro-free) is refused; the PPT writer embeds the storage.
- Tests: tests/PowerSharp.Tests/Formats/Pptx/Writer/VbaPartWriterTests.cs covers PPTM output and the PPTX refusal; validated by a content-type conformance check.

#### T33.04.05 — Read the project fully on first access

- Status: done
- Estimate: S
- Depends on: T33.04.02
- Spec: FR-VBA-001, FR-VBA-003
- Files: src/PowerSharp/Vba/VbaProjectReader.cs, src/PowerSharp/Vba/VbaProjectLoader.cs
- Done when: Opening a presentation maps the compound file only, and the first access to modules, references or project properties reads the `dir` stream and modules through `VbaProjectLoader`, reporting damage as diagnostics then, so the writer no longer has to force a full read before writing.
- Tests: tests/PowerSharp.Tests/Vba/VbaProjectLoaderTests.cs covers a lazily read project, its first access and a damaged `dir` stream found on access.

### S33.05 — Removal on macro-free save

- Status: todo
- Milestone: M5
- Priority: P1
- Depends on: S33.04
- Spec: FR-VBA-100, FR-VBA-101, FR-VBA-102
- Story: As a server developer, I want macros dropped with a clear warning when I save to a macro-free format, so that I never ship a "clean" file that still carries code or dangling macro links.
- Acceptance criteria:
  1. PPTX, PPSX, POTX and ODP saves of a macro-enabled deck drop the project and macro hyperlinks with `PS3306`.
  2. PPTM saves keep them.

#### T33.05.01 — Removal policy

- Status: done
- Estimate: S
- Depends on: T33.04.04
- Spec: FR-VBA-100, FR-VBA-102
- Files: src/PowerSharp/Vba/MacroFreeSavePolicy.cs
- Done when: `RemoveWithWarning` drops the project, `vbaProject.bin`, `vbaData.xml` and reports `PS3306`; `Fail` raises before output; macro-enabled targets keep the project.
- Tests: tests/PowerSharp.Tests/Vba/MacroFreeSavePolicyTests.cs covers each target format and both policies.

#### T33.05.02 — Macro hyperlink cleanup

- Status: done
- Estimate: S
- Depends on: T33.05.01, T33.06.01
- Spec: FR-VBA-101
- Files: src/PowerSharp/Vba/MacroHyperlinkCleanup.cs
- Done when: Macro hyperlinks and macro action-button actions are reset to no action when the project is dropped, each reported in `PS3306`.
- Tests: tests/PowerSharp.Tests/Vba/MacroHyperlinkCleanupTests.cs covers a shape macro link and a macro action button.

### S33.06 — Macro hyperlinks and enumeration

- Status: todo
- Milestone: M5
- Priority: P1
- Depends on: S33.01, S09.01
- Spec: FR-VBA-140, FR-VBA-141, FR-VBA-142
- Story: As a content-processing developer, I want macro hyperlinks validated against the project, so that broken macro links are visible and macros are enumerable.
- Acceptance criteria:
  1. Macro links resolving to public procedures validate; unknown ones report `PS3309`.
  2. `Macros` lists public procedures with auto-run flags.

#### T33.06.01 — Macro enumeration

- Status: done
- Estimate: S
- Depends on: T33.01.04
- Spec: FR-VBA-142
- Files: src/PowerSharp/Vba/MacroEnumerator.cs
- Done when: A lightweight source scan lists public `Sub`/`Function` procedures of standard modules with module, parameter count and auto-run match, without compiling.
- Tests: tests/PowerSharp.Tests/Vba/MacroEnumeratorTests.cs covers public and private procedures and continuation lines.

#### T33.06.02 — Hyperlink resolution

- Status: done
- Estimate: S
- Depends on: T33.06.01
- Spec: FR-VBA-140, FR-VBA-141
- Files: src/PowerSharp/Vba/MacroHyperlinkResolver.cs
- Done when: Macro hyperlink names resolve to procedures, unknown ones report `PS3309`, and removal updates links.
- Tests: tests/PowerSharp.Tests/Vba/MacroHyperlinkResolverTests.cs covers a valid and an unknown target.

### S33.07 — Signatures

- Status: todo
- Milestone: M5
- Priority: P1
- Depends on: S33.01, S32.05
- Spec: FR-VBA-120..125, FR-VBA-127, SR-VBA-009
- Story: As a compliance engineer, I want VBA signatures recognized, verified and never left stale, so that signed macro projects are reported truthfully and edits do not masquerade as signed.
- Acceptance criteria:
  1. Legacy, agile and V3 signatures parse and verify on PowerPoint-signed fixtures.
  2. Unchanged projects keep signatures; edited ones drop them with `PS3308`.

#### T33.07.01 — Signature stream recognition and preservation

- Status: done
- Estimate: S
- Depends on: T33.01.01
- Spec: FR-VBA-120, FR-VBA-121, FR-VBA-124
- Files: src/PowerSharp/Vba/Signatures/VbaSignatureSet.cs, src/PowerSharp/Vba/Signatures/VbaSignatureLocator.cs
- Done when: The three signature streams and OOXML signature parts are located by name, relationship and content type, preserved verbatim, and re-emitted on verbatim write.
- Tests: tests/PowerSharp.Tests/Vba/Signatures/VbaSignatureLocatorTests.cs round-trips all three streams byte-identically.

#### T33.07.02 — Signature parsing and verification

- Status: done
- Estimate: M
- Depends on: T33.07.01, T32.05.05
- Spec: FR-VBA-122, FR-VBA-123, FR-VBA-127
- Files: src/PowerSharp/Vba/Signatures/VbaSignatureVerifier.cs
- Done when: Certificates and signers parse ([MS-OSHARED] 2.3.2), content hashes are computed per scheme, verification uses the E32 primitives, results surface as `DigitalSignature` of kind `VbaProject` in `Presentation.Security.Signatures`, and SHA-1 use reports `PS3307`.
- Tests: tests/PowerSharp.Tests/Vba/Signatures/VbaSignatureVerifierTests.cs covers each scheme and a tampered project.

#### T33.07.03 — Invalidation on edit

- Status: done
- Estimate: XS
- Depends on: T33.07.01, T33.04.03
- Spec: FR-VBA-125
- Files: src/PowerSharp/Vba/Signatures/VbaSignatureInvalidation.cs
- Done when: Any project edit drops all signature streams and parts on write with `PS3308`.
- Tests: tests/PowerSharp.Tests/Vba/Signatures/VbaSignatureLocatorTests.cs edits a module and asserts no signatures remain.

### S33.08 — Macro risk report

- Status: todo
- Milestone: M5
- Priority: P1
- Depends on: S33.01
- Spec: FR-VBA-160..170, TR-VBA-006
- Story: As a security engineer, I want a static report of suspicious macro patterns as data, so that scanners and agents can assess risk without running or compiling code.
- Acceptance criteria:
  1. Every rule has positive and negative fixtures and a documented ID.
  2. A corpus of ordinary macros stays within the false-positive budget.

#### T33.08.01 — Rule table and scanner

- Status: done
- Estimate: M
- Depends on: T33.01.04
- Spec: FR-VBA-160, FR-VBA-167, FR-VBA-169, FR-VBA-170, FR-VBA-203
- Files: src/PowerSharp/Vba/Risk/MacroRuleTable.cs, src/PowerSharp/Vba/Risk/MacroScanner.cs, docs/vba/macro-rules.md
- Done when: A versioned, documented rule table (`VBAR001`…) drives a comment-aware, non-executing line scanner producing deterministic findings with category, severity, module, line and matched text, documented as heuristic.
- Tests: tests/PowerSharp.Tests/Vba/Risk/MacroScannerTests.cs covers comment handling, determinism and rule-table versioning.

#### T33.08.02 — Capability rules

- Status: done
- Estimate: M
- Depends on: T33.08.01
- Spec: FR-VBA-161, FR-VBA-162, FR-VBA-163, FR-VBA-164, FR-VBA-165, FR-VBA-166
- Files: src/PowerSharp/Vba/Risk/Rules/*.cs
- Done when: Auto-exec, shell and process, network and download, dynamic-code and evasion, file-system and registry, and `Declare` rules are implemented with their patterns.
- Tests: tests/PowerSharp.Tests/Vba/Risk/CapabilityRuleTests.cs has positive and negative fixtures per rule.

#### T33.08.03 — Report and summary

- Status: done
- Estimate: S
- Depends on: T33.08.02
- Spec: FR-VBA-168
- Files: src/PowerSharp/Vba/Risk/MacroRiskReport.cs, src/PowerSharp/Vba/Risk/MacroRiskReportJsonContext.cs
- Done when: The report exposes findings and a summary (counts per category, highest severity, auto-exec-with-capability flag), is JSON-serializable for chapter 40's scanner and agents, and feeds a false-positive-budget test.
- Tests: tests/PowerSharp.Tests/Vba/Risk/MacroRiskReportTests.cs asserts the summary and runs the budget over a benign-macro corpus.

### S33.09 — VBA agent surface

- Status: todo
- Milestone: M5
- Priority: P1
- Depends on: S33.04, S33.08, T38.02.05, T38.02.08, S38.03, S38.04, S39.01
- Spec: FR-VBA-200..205
- Story: As an AI agent, I want to describe and analyse macros and edit them only with approval, so that I can act on macro-related requests without ever executing code or leaking a deck's instructions.
- Acceptance criteria:
  1. `DeckView` shows macro presence and, at `Full`, the summary and risk report, but never source unless asked.
  2. Write operations require approval and never run code.

#### T33.09.01 — DeckView fields and untrusted source

- Status: done
- Estimate: S
- Depends on: T33.08.03
- Spec: FR-VBA-200, FR-VBA-201
- Files: src/PowerSharp/Agent/Views/VbaDeckViewContributor.cs
- Done when: `deck.vba.present`, the `deck.vba` summary, risk and macro list appear at the right levels, and source is returned only by `getMacroSource` wrapped as untrusted content.
- Tests: tests/PowerSharp.Tests/Agent/Views/VbaDeckViewContributorTests.cs snapshots a macro deck and asserts no source at `Full`.

#### T33.09.02 — Read and write operations

- Status: done
- Estimate: M
- Depends on: T33.09.01, T33.04.01
- Spec: FR-VBA-202, FR-VBA-203
- Files: src/PowerSharp/Agent/Operations/Vba/MacroOperations.cs
- Done when: `describeMacros`, `analyzeMacros`, `getMacroSource`, `setMacroSource`, `removeModule`, `removeVbaProject`, `setMacroReference` and `removeMacroReference` have schemas, validators and appliers; write operations are destructive and require approval (`PSA3303`), with the error codes of spec §12.2.
- Tests: tests/PowerSharp.Tests/Agent/Operations/Vba/MacroOperationsTests.cs covers each operation, approval denial and every error.

#### T33.09.03 — Lint rules and catalog

- Status: done
- Estimate: S
- Depends on: T33.09.02
- Spec: FR-VBA-204, FR-VBA-205
- Files: src/PowerSharp/Agent/Lint/VbaLintRules.cs, docs/codes/PS33.md, docs/codes/PSA33.md, docs/codes/PSL33.md, docs/codes/VBAR.md
- Done when: PSL3301–PSL3305 run in the core package with `LintOptions.Vba` thresholds, and every `PS33`, `PSA33`, `PSL33` and `VBAR` code has a catalog entry (the macro rules documented as heuristic).
- Tests: tests/PowerSharp.Tests/Agent/Lint/VbaLintRulesTests.cs has fixtures per rule; CodeCatalogCoverageTests covers the codes.

### S33.10 — Limits, robustness and conformance

- Status: todo
- Milestone: M5
- Priority: P1
- Depends on: S33.03, S33.04, T36.02.04, T36.02.06, T36.02.07, T36.02.09, S36.06
- Spec: FR-VBA-180..185, TR-VBA-002..008, NFR-VBA-001..005
- Story: As the project owner, I want VBA handling bounded, safe and proven on a corpus, so that macro files cannot harm users and round-trips are reliable.
- Acceptance criteria:
  1. Limit breaches fail fast; only documented exceptions escape fuzzing.
  2. The corpus round-trips verbatim and edited projects open in PowerPoint.

#### T33.10.01 — Limits and bounds

- Status: done
- Estimate: S
- Depends on: T33.03.01
- Spec: FR-VBA-180, FR-VBA-181, FR-VBA-185
- Files: src/PowerSharp/Vba/VbaLimits.cs
- Done when: The limits of FR-VBA-180 exist and are enforced at parse sites; no allocation uses an unchecked length; cancellation is honoured per module.
- Tests: tests/PowerSharp.Tests/Vba/VbaLimitsTests.cs has one breach fixture per limit, including a 2000:1 decompression bomb.

#### T33.10.02 — No-execution audit

- Status: done
- Estimate: XS
- Depends on: T33.02.01
- Spec: FR-VBA-182, FR-VBA-183, TR-VBA-008
- Files: tests/PowerSharp.Architecture.Tests/VbaNoExecutionTests.cs
- Done when: An architecture test proves VBA code references no process, automation, COM, reflection-emit or network APIs.
- Tests: The architecture test with a bad sample.

#### T33.10.03 — Corpus and round-trip

- Status: todo
- Estimate: M
- Depends on: T33.04.02, T36.02.04, T36.02.06, T36.02.07, T36.02.09
- Spec: TR-VBA-002, TR-VBA-004
- Files: corpus/vba/manifest.json, tests/PowerSharp.Conformance/Vba/VbaRoundTripTests.cs
- Done when: A corpus of macro-enabled PPTM and PPT fixtures (all module kinds, reference kinds, non-ASCII, locked, all signature schemes) round-trips verbatim unchanged and drops macros correctly on macro-free save.
- Tests: The suite itself with per-file reports.

#### T33.10.04 — PowerPoint recompile check

- Status: todo
- Estimate: S
- Depends on: T33.04.04
- Spec: TR-VBA-003
- Files: tests/PowerSharp.Interop/VbaRecompileTests.cs, eng/interop/run-macro-in-powerpoint.ps1
- Done when: The interop job opens edited projects in PowerPoint, confirms recompilation and runs a probe macro that writes a detectable artifact.
- Tests: The interop job.

#### T33.10.05 — Fuzzers and benchmarks

- Status: review (first nightly run on GitHub)
- Estimate: M
- Depends on: T33.10.01
- Spec: FR-VBA-184, TR-VBA-007, NFR-VBA-001, NFR-VBA-002, NFR-VBA-003, NFR-VBA-004
- Files: fuzz/Vba/VbaFuzzer.cs, fuzz/Vba/seeds/, benchmarks/PowerSharp.Benchmarks/Vba/VbaBenchmarks.cs
- Done when: Structure-aware fuzzers for compression, `dir`, `PROJECT` and signature streams run nightly; parse, decompress and scan benchmarks meet the budgets.
- Tests: The fuzz and benchmark jobs; tests/PowerSharp.Tests/Vba/FuzzRegressionTests.cs replays seeds.

#### T33.10.06 — AOT smoke and docs

- Status: done
- Estimate: S
- Depends on: T33.04.02, T33.09.03
- Spec: NFR-VBA-005, TR-VBA-009
- Files: tests/PowerSharp.Aot.Smoke/VbaSmoke.cs, docs/guide/vba.md, samples/VbaMacros/Program.cs
- Done when: The AOT smoke app loads, edits and saves a VBA project with zero warnings; the guide covers the model, source-only write, removal and the risk report; samples add a macro and print a risk report.
- Tests: The AOT and samples jobs; DocsCodeReferenceTests covers the guide's codes.

### S33.11 — VBA signing

- Status: todo
- Milestone: M7
- Priority: P3
- Depends on: S33.07, T32.06.02, T32.06.05, T32.06.06
- Spec: FR-VBA-126
- Story: As an enterprise user, I want PowerSharp to sign VBA projects, so that macro-enabled decks can be distributed signed without PowerPoint.
- Acceptance criteria:
  1. A project signs with a caller certificate using SHA-256 or stronger and the agile and V3 streams.
  2. PowerPoint shows the VBA signature as valid.

#### T33.11.01 — Agile and V3 signing

- Status: review (compare with a macro project that Office signed)
- Estimate: L
- Depends on: T33.07.02, T32.06.04
- Spec: FR-VBA-126
- Files: src/PowerSharp/Vba/Signatures/VbaSigner.cs
- Done when: Signing computes the scheme content hashes, builds the CMS with the E32 primitives, writes the agile and V3 signature streams with SHA-256 or stronger. The legacy stream is not written: [MS-OSHARED] requires an MD5 hash in it, which FR-VBA-126 rules out.
- Tests: tests/PowerSharp.Tests/Vba/Signatures/VbaSignerTests.cs verifies signed projects with the reader; the interop job confirms PowerPoint validity.
