# E31 — Import: PDF, HTML, Excel

- Status: todo
- Milestones: M6, M7
- Priority: P1
- Spec: [31-import.md](../spec/31-import.md)
- Depends on: E03, E05, E06, E07, E09, E10, E11, E12, E13, E14, E16, E25, E32, E36, E38
- Goal: PDF pages, HTML and Excel ranges and charts become editable PowerSharp content through a hardened PDF parser and interpreter, a tolerant HTML/CSS subset and a read-only workbook view, with import operations, source views and lint rules for agents.

## Scope

The PDF parser, decryption, interpreter, fonts and the three page conversion strategies in `PowerSharp.Import.Pdf`; the HTML tokenizer, CSS subset and text and slide conversion in `PowerSharp.Import.Html`; the workbook view, number formats, CSV, and table and chart import in the `PowerSharp` core assembly; atomic import, reports, provenance, limits and fuzzing; import operations, source views, the `mergeTextBoxes` operation and lint rules PSL3101–PSL3106. The image codecs, OpenType/CFF parsing, chart model and ChartML reader, OOXML decryption and rendering are reused from E14, E12, E16, E32 and E24/E25. Markdown-to-deck import and data binding belong to chapter 40.

## Exit criteria

1. Every P1 requirement of chapter 31 is implemented and tested; P2 enhancements are done or explicitly deferred.
2. The round-trip, visual and text-accuracy targets of TR-IMP-006 to TR-IMP-009 hold on the import corpus.
3. Fuzz harnesses for every parser run clean for seven consecutive nightly runs.
4. Every imported fixture opens in PowerPoint without repair, and imports are byte-identical across runs and Tier 1 RIDs.
5. Import operations pass the operation test kit, and lint rules PSL3101–PSL3106 have verified suggested fixes.

## Stories

### S31.01 — Import foundations: reports, provenance, limits, atomicity

- Status: todo
- Milestone: M6
- Priority: P1
- Depends on: S01.07, S01.08, S05.01, S05.02
- Spec: FR-IMP-001..009, FR-IMP-500, FR-IMP-501, FR-IMP-504, FR-IMP-505
- Story: As an import implementer, I want shared report, provenance, limit and transaction infrastructure, so that the three importers behave the same way and never leave a half-imported deck.
- Acceptance criteria:
  1. `ImportReport` round-trips through JSON with a source-generated contract.
  2. Every PS31xx code is registered with severity and remediation text.
  3. A failure injected after the first created shape leaves the target's content unchanged.

#### T31.01.01 — Import report contracts

- Status: done
- Estimate: S
- Depends on: T01.08.01
- Spec: FR-IMP-006
- Files: src/PowerSharp/Importing/ImportReport.cs, src/PowerSharp/Importing/ImportedUnitReport.cs, src/PowerSharp/Importing/FontSubstitution.cs, src/PowerSharp/Importing/ImportJsonContext.cs
- Done when: The records of spec §3.4 exist with a source-generated `JsonSerializerContext`; diagnostic counts serialize sorted by code; the schema is exportable by the schema generator.
- Tests: tests/PowerSharp.Tests/Importing/ImportReportTests.cs asserts JSON round-trip, key ordering and determinism.

#### T31.01.02 — Provenance tags

- Status: done
- Estimate: S
- Depends on: T31.01.01, S07.05
- Spec: FR-IMP-007, FR-IMP-504
- Files: src/PowerSharp/Importing/ProvenanceTags.cs
- Done when: Helpers write, read and remove the `PowerSharp.Import.*` tags on slides and shapes; the source is identified only by SHA-256; nothing is written when provenance is off.
- Tests: tests/PowerSharp.Tests/Importing/ProvenanceTagsTests.cs covers write/read/remove and asserts no path or user name can be stored.

#### T31.01.03 — Import diagnostic codes

- Status: done
- Estimate: S
- Depends on: T05.01.01
- Spec: FR-IMP-004, FR-IMP-505
- Files: src/PowerSharp/Importing/ImportDiagnostics.cs
- Done when: Codes PS3101–PS3157 of spec §8.4 are registered with name, severity and remediation text; a per-page aggregator reports repeated codes once with a count.
- Tests: tests/PowerSharp.Tests/Importing/ImportDiagnosticsTests.cs asserts the registry matches §8.4 and aggregation counts.

#### T31.01.04 — Import limit records and guards

- Status: done
- Estimate: M
- Depends on: T31.01.03, S05.02
- Spec: FR-IMP-003, FR-IMP-500
- Files: src/PowerSharp.Import.Pdf/Api/PdfImportLimits.cs, src/PowerSharp.Import.Html/Api/HtmlImportLimits.cs, src/PowerSharp/Spreadsheets/WorkbookLimits.cs, src/PowerSharp/Importing/LimitGuard.cs
- Done when: Limit records carry the §8.2 defaults and validate; `LimitGuard` implements "throws" (with `ResourceLimitExceededException` naming the limit) and "truncate with PS3119" behaviours; cancellation checks are part of the guard.
- Tests: tests/PowerSharp.Tests/Importing/LimitGuardTests.cs asserts defaults, both behaviours and cancellation.

#### T31.01.05 — Atomic import scope

- Status: done
- Estimate: M
- Depends on: T31.01.01, T38.03.06
- Spec: FR-IMP-002, FR-IMP-501, TR-IMP-017
- Files: src/PowerSharp/Importing/ImportTransaction.cs
- Done when: Importers run inside an operations-engine transaction; an exception rolls back every created slide, shape, part and blob reference; success commits once.
- Tests: tests/PowerSharp.Tests/Importing/ImportTransactionTests.cs injects failures after N created shapes and asserts the saved target is byte-identical to before.

#### T31.01.06 — Import source normalization

- Status: done
- Estimate: S
- Depends on: T01.07.02
- Spec: FR-IMP-008, FR-IMP-009
- Files: src/PowerSharp/Importing/ImportSource.cs
- Done when: `Stream`, `ReadOnlyMemory<byte>` and path inputs become a seekable blob-store source with a SHA-256; non-seekable streams are buffered; no other file or network access exists in the type.
- Tests: tests/PowerSharp.Tests/Importing/ImportSourceTests.cs covers the three inputs, a non-seekable stream and hash stability.

### S31.02 — PDF lexer and object model

- Status: todo
- Milestone: M6
- Priority: P1
- Depends on: S31.01
- Spec: FR-IMP-020..032
- Story: As the PDF importer, I want a tolerant, allocation-light lexer and a lazy object store, so that real-world PDFs parse quickly and safely.
- Acceptance criteria:
  1. Every lexical form of ISO 32000-2 §7.2–7.3 and the tolerated malformed variants parse as specified.
  2. Objects are parsed on first use; missing and cyclic references resolve to null with PS3103.

#### T31.02.01 — Byte lexer

- Status: done
- Estimate: M
- Depends on: T31.01.03
- Spec: FR-IMP-020, FR-IMP-021
- Files: src/PowerSharp.Import.Pdf/Syntax/PdfLexer.cs, src/PowerSharp.Import.Pdf/Syntax/PdfToken.cs
- Done when: The lexer tokenizes white space, delimiters, comments, integers, reals and keywords over `ReadOnlySpan<byte>` without per-token allocation, recovering malformed numbers with PS3104.
- Tests: tests/PowerSharp.Import.Pdf.Tests/Syntax/PdfLexerTests.cs asserts every §7.2 form and each tolerated malformed number.

#### T31.02.02 — Strings and names

- Status: done
- Estimate: S
- Depends on: T31.02.01
- Spec: FR-IMP-022, FR-IMP-023, FR-IMP-024
- Files: src/PowerSharp.Import.Pdf/Syntax/PdfStringDecoder.cs, src/PowerSharp.Import.Pdf/Syntax/PdfName.cs
- Done when: Literal strings (nesting, escapes, octal, continuations, EOL normalization), hex strings (odd digit) and names (`#xx`, byte-wise comparison, per-document interning) decode as specified.
- Tests: tests/PowerSharp.Import.Pdf.Tests/Syntax/PdfStringTests.cs covers each escape, odd hex digits and interning identity.

#### T31.02.03 — Object model types

- Status: done
- Estimate: S
- Depends on: T31.02.02
- Spec: FR-IMP-025
- Files: src/PowerSharp.Import.Pdf/Syntax/PdfObjects.cs, src/PowerSharp.Import.Pdf/Syntax/PdfDictionary.cs
- Done when: Immutable internal types for the ten value kinds of FR-IMP-025 exist; dictionaries resolve duplicate keys to the last occurrence; typed accessors return null for wrong kinds.
- Tests: tests/PowerSharp.Import.Pdf.Tests/Syntax/PdfObjectsTests.cs asserts immutability, duplicate keys and typed accessors.

#### T31.02.04 — Object parser and streams

- Status: done
- Estimate: M
- Depends on: T31.02.03
- Spec: FR-IMP-025, FR-IMP-030
- Files: src/PowerSharp.Import.Pdf/Syntax/PdfObjectParser.cs
- Done when: Arrays, dictionaries, `N G obj`/`endobj` and streams parse with the nesting limit; `/Length` may be indirect; a wrong length is corrected by finding `endstream` with PS3102.
- Tests: tests/PowerSharp.Import.Pdf.Tests/Syntax/PdfObjectParserTests.cs covers nesting at the limit, indirect lengths, lone-CR stream starts and length correction.

#### T31.02.05 — Lazy object store and resolution

- Status: done
- Estimate: M
- Depends on: T31.02.04, T01.07.02
- Spec: FR-IMP-028, FR-IMP-029, FR-IMP-031
- Files: src/PowerSharp.Import.Pdf/Syntax/PdfObjectStore.cs
- Done when: Objects parse on first reference into a bounded cache; stream data stays as blob-store ranges; free, missing and out-of-range references and cycles resolve to null with PS3103.
- Tests: tests/PowerSharp.Import.Pdf.Tests/Syntax/PdfObjectStoreTests.cs asserts lazy parse counts, eviction, null resolution and cycle detection.

#### T31.02.06 — Text strings, dates and file header

- Status: done
- Estimate: S
- Depends on: T31.02.03
- Spec: FR-IMP-026, FR-IMP-027, FR-IMP-032
- Files: src/PowerSharp.Import.Pdf/Syntax/PdfTextString.cs, src/PowerSharp.Import.Pdf/Syntax/PdfDate.cs, src/PowerSharp.Import.Pdf/Syntax/PdfHeader.cs
- Done when: Text strings decode from UTF-16BE, UTF-8 and PDFDocEncoding with language escapes exposed; dates parse with optional parts; the header is found within 1,024 bytes and the catalog version overrides it.
- Tests: tests/PowerSharp.Import.Pdf.Tests/Syntax/PdfTextStringTests.cs and PdfDateTests.cs cover each encoding, escape and date form.

### S31.03 — PDF file structure and repair

- Status: todo
- Milestone: M6
- Priority: P1
- Depends on: S31.02
- Spec: FR-IMP-040..054, TR-IMP-002
- Story: As the PDF importer, I want every cross-reference form and a scanning repair, so that incrementally updated, compressed and damaged files all open.
- Acceptance criteria:
  1. Classic, stream, hybrid and incremental files from the test builder resolve every object.
  2. Each damaged variant opens after one repair with PS3101.

#### T31.03.01 — Test PDF builder

- Status: done
- Estimate: M
- Depends on: T36.01.01
- Spec: TR-IMP-002
- Files: tests/PowerSharp.Import.Pdf.Tests/Fixtures/PdfTestFileBuilder.cs, tests/PowerSharp.Import.Pdf.Tests/Fixtures/PdfDamage.cs
- Done when: Tests can build PDFs with classic tables, cross-reference streams, hybrid references, incremental updates and object streams, and apply damage (truncation, shifted offsets, missing trailer or `startxref`, wrong `/Length`, missing `endobj`), returning the expected object map.
- Tests: tests/PowerSharp.Import.Pdf.Tests/Fixtures/PdfTestFileBuilderTests.cs checks generated files by byte offsets.

#### T31.03.02 — startxref and classic cross-reference tables

- Status: done
- Estimate: M
- Depends on: T31.03.01, T31.02.05
- Spec: FR-IMP-040, FR-IMP-041
- Files: src/PowerSharp.Import.Pdf/FileStructure/StartXrefLocator.cs, src/PowerSharp.Import.Pdf/FileStructure/XrefTableReader.cs
- Done when: The last `startxref` is found in the final 1,024 bytes (or up to the scan limit); subsections, 19/20/21-byte entries and free lists parse; object 0 is ignored when not free.
- Tests: tests/PowerSharp.Import.Pdf.Tests/FileStructure/XrefTableReaderTests.cs covers each entry width and subsection layout.

#### T31.03.03 — Trailer chain and incremental updates

- Status: done
- Estimate: S
- Depends on: T31.03.02
- Spec: FR-IMP-042
- Files: src/PowerSharp.Import.Pdf/FileStructure/TrailerChain.cs
- Done when: `/Prev` chains merge with later sections overriding earlier ones; offset loops stop; `/Root`, `/Info`, `/Encrypt`, `/ID` and `/Size` come from the newest trailer.
- Tests: tests/PowerSharp.Import.Pdf.Tests/FileStructure/TrailerChainTests.cs uses three incremental revisions and a looping `/Prev`.

#### T31.03.04 — Cross-reference streams and hybrid files

- Status: done
- Estimate: M
- Depends on: T31.03.03, T31.04.02, T31.04.04
- Spec: FR-IMP-043, FR-IMP-044
- Files: src/PowerSharp.Import.Pdf/FileStructure/XrefStreamReader.cs
- Done when: `/W`, `/Index`, `/Size` and `/Prev` are honoured with widths 0–8 and default type 1; `/XRefStm` entries override their table section.
- Tests: tests/PowerSharp.Import.Pdf.Tests/FileStructure/XrefStreamReaderTests.cs covers each width combination and a hybrid file.

#### T31.03.05 — Object streams

- Status: done
- Estimate: S
- Depends on: T31.03.04
- Spec: FR-IMP-045
- Files: src/PowerSharp.Import.Pdf/FileStructure/ObjectStreamReader.cs
- Done when: `/N` and `/First` header pairs parse, `/Extends` chains are followed with loop detection, streams inside object streams are rejected, and decoded object streams are cached within the memory limit.
- Tests: tests/PowerSharp.Import.Pdf.Tests/FileStructure/ObjectStreamReaderTests.cs covers `/Extends`, loops and the `/N` limit.

#### T31.03.06 — Repair by scanning

- Status: done
- Estimate: L
- Depends on: T31.03.05
- Spec: FR-IMP-046, FR-IMP-050, FR-IMP-051, FR-IMP-052, FR-IMP-053
- Files: src/PowerSharp.Import.Pdf/FileStructure/Repair/XrefRebuilder.cs, src/PowerSharp.Import.Pdf/FileStructure/Repair/TrailerReconstructor.cs
- Done when: The algorithm of spec §6.2 rebuilds the cross-reference and trailer, tolerates missing `endobj`, repairs single mismatched lookups, runs at most once within the scan limit, and reports PS3101 with the recovered count.
- Tests: tests/PowerSharp.Import.Pdf.Tests/FileStructure/RepairTests.cs runs every damage variant from the builder and compares object maps.

#### T31.03.07 — Linearized files and repair reporting

- Status: done
- Estimate: XS
- Depends on: T31.03.06
- Spec: FR-IMP-047, FR-IMP-054
- Files: src/PowerSharp.Import.Pdf/FileStructure/DocumentOpenResult.cs, src/PowerSharp.Import.Pdf/FileStructure/DocumentOpener.cs
- Done when: Linearized files read as ordinary files with hint streams ignored, and the open result exposes the `Repaired` flag used by `Inspect` and reports.
- Tests: tests/PowerSharp.Import.Pdf.Tests/FileStructure/LinearizedTests.cs opens a linearized fixture and asserts the flag on a repaired one.

### S31.04 — PDF stream filters

- Status: todo
- Milestone: M6
- Priority: P1
- Depends on: S31.02, S14.02, S14.03, S14.04
- Spec: FR-IMP-060..067, FR-IMP-070..073, TR-IMP-003
- Story: As the PDF importer, I want every common filter with bounded output, so that stream data decodes correctly and decompression bombs cannot exhaust memory.
- Acceptance criteria:
  1. Each filter matches its reference vectors, including predictors and abbreviated inline names.
  2. Output beyond the size or ratio limits truncates the stream with PS3119.

#### T31.04.01 — Filter pipeline and parameters

- Status: done
- Estimate: S
- Depends on: T31.02.05, T31.01.04
- Spec: FR-IMP-060, FR-IMP-071, FR-IMP-073
- Files: src/PowerSharp.Import.Pdf/Filters/FilterPipeline.cs, src/PowerSharp.Import.Pdf/Filters/FilterNames.cs
- Done when: Filter arrays apply in order with matching `/DecodeParms`, abbreviated names resolve, unknown filters give PS3105, and every stage enforces the decoded-size and ratio limits while streaming.
- Tests: tests/PowerSharp.Import.Pdf.Tests/Filters/FilterPipelineTests.cs covers chains, abbreviations, unknown filters and a ratio bomb.

#### T31.04.02 — FlateDecode with recovery

- Status: done
- Estimate: S
- Depends on: T31.04.01
- Spec: FR-IMP-061
- Files: src/PowerSharp.Import.Pdf/Filters/FlateFilter.cs
- Done when: `ZLibStream` decodes with fallback to raw deflate, bad Adler-32 is ignored, and partial output before corruption is kept with PS3106.
- Tests: tests/PowerSharp.Import.Pdf.Tests/Filters/FlateFilterTests.cs covers headerless, checksum-damaged and truncated data.

#### T31.04.03 — LZWDecode

- Status: done
- Estimate: S
- Depends on: T31.04.01
- Spec: FR-IMP-062
- Files: src/PowerSharp.Import.Pdf/Filters/LzwFilter.cs
- Done when: 9–12-bit codes, clear and end-of-data codes and both `/EarlyChange` values decode.
- Tests: tests/PowerSharp.Import.Pdf.Tests/Filters/LzwFilterTests.cs uses vectors for both early-change modes and table overflow.

#### T31.04.04 — PNG and TIFF predictors

- Status: done
- Estimate: S
- Depends on: T31.04.01
- Spec: FR-IMP-063
- Files: src/PowerSharp.Import.Pdf/Filters/Predictors.cs
- Done when: PNG types None/Sub/Up/Average/Paeth (per row) and TIFF predictor 2 apply for 1–16 bits and any `/Colors` and `/Columns`.
- Tests: tests/PowerSharp.Import.Pdf.Tests/Filters/PredictorTests.cs covers every PNG type and TIFF predictor 2 at 1, 8 and 16 bits.

#### T31.04.05 — ASCIIHex, ASCII85 and RunLength

- Status: done
- Estimate: S
- Depends on: T31.04.01
- Spec: FR-IMP-064, FR-IMP-065
- Files: src/PowerSharp.Import.Pdf/Filters/AsciiHexFilter.cs, src/PowerSharp.Import.Pdf/Filters/Ascii85Filter.cs, src/PowerSharp.Import.Pdf/Filters/RunLengthFilter.cs
- Done when: End markers, white space, `z` expansion, final partial groups and run-length markers decode as specified.
- Tests: tests/PowerSharp.Import.Pdf.Tests/Filters/AsciiFilterTests.cs and RunLengthFilterTests.cs cover each case.

#### T31.04.06 — CCITTFax and DCT bridges

- Status: done
- Estimate: M
- Depends on: T31.04.01, S14.03, S14.04, S14.21
- Spec: FR-IMP-066, FR-IMP-067
- Files: src/PowerSharp.Import.Pdf/Filters/CcittFilter.cs, src/PowerSharp.Import.Pdf/Filters/DctFilter.cs
- Done when: CCITT parameters map to the TIFF codec's CCITT decoder for Group 3 1D/2D and Group 4; DCT decodes with `/ColorTransform` and APP14 and exposes the raw JPEG for pass-through.
- Tests: tests/PowerSharp.Import.Pdf.Tests/Filters/CcittFilterTests.cs and DctFilterTests.cs compare with fixture bitmaps for each `/K` mode and color transform.

#### T31.04.07 — Crypt filter and external streams

- Status: done
- Estimate: S
- Depends on: T31.04.01, T31.05.03
- Spec: FR-IMP-070, FR-IMP-072
- Files: src/PowerSharp.Import.Pdf/Filters/CryptFilter.cs, src/PowerSharp.Import.Pdf/Filters/ExternalStreams.cs
- Done when: `/Crypt` selects the named crypt filter or `Identity`; streams with `/F` are read only through the resolver and are empty with PS3105 without one.
- Tests: tests/PowerSharp.Import.Pdf.Tests/Filters/CryptFilterTests.cs covers named and identity filters and an external stream with and without a resolver.

#### T31.04.08 — Filter reference-vector suite

- Status: done
- Estimate: S
- Depends on: T31.04.06, T36.02.04, T36.02.06, T36.02.07, T36.02.09
- Spec: TR-IMP-003
- Files: tests/PowerSharp.Import.Pdf.Tests/Filters/FilterVectorTests.cs, corpus/pdf/filters/manifest.json
- Done when: A data-driven suite runs every filter over licensed vectors registered in the corpus manifest, including CCITT fixtures.
- Tests: The suite itself, run in CI on Tier 1 RIDs.

### S31.05 — PDF standard security handler

- Status: todo
- Milestone: M6
- Priority: P1
- Depends on: S31.03
- Spec: FR-IMP-080..089, TR-IMP-004, TR-PDF-022
- Story: As a user importing protected PDFs, I want standard encryption decrypted and permissions handled, so that encrypted documents import when I am entitled to them.
- Acceptance criteria:
  1. Files encrypted with RC4 40/128, AESV2 and AES-256 (revisions 5 and 6) decrypt with user and owner passwords.
  2. Denied permissions stop the import before the target changes.

#### T31.05.01 — RC4 and revisions 2–4

- Status: done
- Estimate: M
- Depends on: T31.03.03
- Spec: FR-IMP-080, FR-IMP-081
- Files: src/PowerSharp.Import.Pdf/Security/LegacyKeyDerivation.cs (RC4 is src/PowerSharp/Security/Ciphers/Rc4.cs)
- Done when: A managed RC4 and Algorithms 2–7 of §7.6.4 derive the file key and authenticate user and owner passwords, trying the empty password first.
- Tests: tests/PowerSharp.Import.Pdf.Tests/Security/LegacyKeyDerivationTests.cs uses published-algorithm test vectors for 40- and 128-bit keys.

#### T31.05.02 — AES-256 revisions 5 and 6

- Status: done
- Estimate: M
- Depends on: T31.05.01, T12.03.08
- Spec: FR-IMP-080, FR-IMP-081
- Files: src/PowerSharp.Import.Pdf/Security/Aes256KeyDerivation.cs, src/PowerSharp.Text/Unicode/SaslPrepProfile.cs
- Done when: Algorithms 2.A and 2.B (iterated SHA-256/384/512) authenticate passwords prepared with SASLprep and truncated to 127 UTF-8 bytes.
- Tests: tests/PowerSharp.Import.Pdf.Tests/Security/Aes256KeyDerivationTests.cs covers non-ASCII passwords; SecurityHandlerFactoryTests.cs asserts that revision 5 is refused with PS3117.

#### T31.05.03 — Crypt filters and per-object decryption

- Status: done
- Estimate: M
- Depends on: T31.05.01
- Spec: FR-IMP-082, FR-IMP-083, FR-IMP-084
- Files: src/PowerSharp.Import.Pdf/Security/CryptFilterSet.cs, src/PowerSharp.Import.Pdf/Security/ObjectDecryptor.cs
- Done when: Strings and streams decrypt with per-object keys and the selected crypt filter; the listed exemptions are skipped; AES padding errors keep data with PS3106.
- Tests: tests/PowerSharp.Import.Pdf.Tests/Security/ObjectDecryptorTests.cs covers each method, `Identity`, metadata exemption and bad padding.

#### T31.05.04 — Handler selection, errors and key hygiene

- Status: done
- Estimate: S
- Depends on: T31.05.02, T31.05.03
- Spec: FR-IMP-085, FR-IMP-086, FR-IMP-089
- Files: src/PowerSharp.Import.Pdf/Security/SecurityHandlerFactory.cs
- Done when: Missing or wrong passwords raise the [01] exceptions before any slide exists; public-key and unknown handlers raise `FeatureNotSupportedException` with PS3117; key buffers are zeroed and never logged.
- Tests: tests/PowerSharp.Import.Pdf.Tests/Security/SecurityHandlerFactoryTests.cs asserts exceptions and scans captured diagnostics and telemetry for password bytes.

#### T31.05.05 — Permission policy

- Status: done
- Estimate: S
- Depends on: T31.05.04
- Spec: FR-IMP-087, FR-IMP-088
- Files: src/PowerSharp.Import.Pdf/Security/PermissionGate.cs
- Done when: Under `Honor` with the user password, editable modes need bit 5 and picture mode bit 3, failing with PS3118 before changes; `Ignore` records overridden bits in the report.
- Tests: tests/PowerSharp.Import.Pdf.Tests/Security/PermissionGateTests.cs covers each mode, owner-password access and the report entry.

#### T31.05.06 — Decryption test matrix

- Status: done
- Estimate: M
- Depends on: T31.05.05, T36.02.04, T36.02.06, T36.02.07, T36.02.09
- Spec: TR-IMP-004
- Files: tests/PowerSharp.Import.Pdf.Tests/Security/DecryptionMatrixTests.cs, corpus/pdf/encrypted/manifest.json
- Done when: Fixtures produced by an external encryption tool cover every method, revision, password kind, `/EncryptMetadata false` and crypt-filter combination, each decrypting to the expected content hash.
- Tests: The matrix itself in CI.

#### T31.05.07 — Parser half of the PDF encryption interop suite

- Status: done
- Estimate: S
- Depends on: T31.05.05, T27.18.06
- Spec: TR-PDF-022
- Files: tests/PowerSharp.Export.Pdf.Tests/Security/EncryptionInteropTests.cs
- Done when: `ChapterThirtyOneParser_OpensEveryAlgorithmWithBothPasswords` opens PowerSharp's own encrypted exports of every algorithm with the user and the owner password through the chapter 31 parser and reads the permissions back, replacing its Inconclusive placeholder.
- Tests: The interop test itself on Tier 1 CI legs.

### S31.06 — PDF document structure

- Status: todo
- Milestone: M6
- Priority: P1
- Depends on: S31.03
- Spec: FR-IMP-100..107, FR-IMP-111, FR-IMP-502
- Story: As the PDF importer, I want pages, boxes, destinations, optional content and metadata resolved, so that conversion receives correct page geometry and context.
- Acceptance criteria:
  1. Inherited attributes, rotation and user units resolve on the structure fixtures.
  2. `Inspect` reports every field of `PdfSourceInfo` without decoding images.

#### T31.06.01 — Page tree and inherited attributes

- Status: done
- Estimate: M
- Depends on: T31.03.06
- Spec: FR-IMP-100, FR-IMP-104
- Files: src/PowerSharp.Import.Pdf/Document/PageTree.cs, src/PowerSharp.Import.Pdf/Document/PdfPage.cs, src/PowerSharp.Import.Pdf/Document/PdfDocument.cs
- Done when: Depth-first traversal with cycle detection and node limit, inheritance of resources, boxes and rotation, and concatenation of content-stream arrays work; `/Count` is never trusted for allocation.
- Tests: tests/PowerSharp.Import.Pdf.Tests/Document/PageTreeTests.cs covers deep trees, cycles, inheritance and missing contents.

#### T31.06.02 — Page boxes, rotation and user unit

- Status: done
- Estimate: S
- Depends on: T31.06.01
- Spec: FR-IMP-101, FR-IMP-102, FR-IMP-103
- Files: src/PowerSharp.Import.Pdf/Document/PageGeometry.cs, src/PowerSharp.Import.Pdf/Document/PdfMatrix.cs
- Done when: Boxes normalize, intersect the media box and fall back as specified; rotations normalize to multiples of 90; `/UserUnit` scales.
- Tests: tests/PowerSharp.Import.Pdf.Tests/Document/PageGeometryTests.cs covers swapped corners, empty boxes, odd rotations and user units.

#### T31.06.03 — Name trees and destinations

- Status: done
- Estimate: S
- Depends on: T31.06.01
- Spec: FR-IMP-105
- Files: src/PowerSharp.Import.Pdf/Document/NameTree.cs, src/PowerSharp.Import.Pdf/Document/Destinations.cs
- Done when: Name trees (kids, limits, names) and the legacy `/Dests` dictionary resolve named and explicit destinations to page indices with loop protection.
- Tests: tests/PowerSharp.Import.Pdf.Tests/Document/DestinationTests.cs covers both mechanisms and a cyclic name tree.

#### T31.06.04 — Optional content

- Status: done
- Estimate: M
- Depends on: T31.06.01
- Spec: FR-IMP-106
- Files: src/PowerSharp.Import.Pdf/Document/OptionalContent.cs
- Done when: The default configuration, membership policies and visibility expressions evaluate visibility per group; hidden content is reported with PS3116.
- Tests: tests/PowerSharp.Import.Pdf.Tests/Document/OptionalContentTests.cs covers `/BaseState`, `/ON`/`/OFF`, each `/P` policy and nested `/VE` expressions.

#### T31.06.05 — Document information and XMP

- Status: done
- Estimate: S
- Depends on: T31.06.01, S06.02
- Spec: FR-IMP-107, FR-IMP-502
- Files: src/PowerSharp.Import.Pdf/Document/DocumentInfo.cs, src/PowerSharp.Import.Pdf/Document/XmpReader.cs
- Done when: `/Info` and XMP fields are read with the safe XML reader, XMP taking precedence.
- Tests: tests/PowerSharp.Import.Pdf.Tests/Document/DocumentInfoTests.cs covers precedence and an XMP packet with a DTD (rejected safely).

#### T31.06.06 — Inspect and PdfSourceInfo

- Status: done
- Estimate: M
- Depends on: T31.06.02, T31.06.05, T31.05.04
- Spec: FR-IMP-111, FR-IMP-478
- Files: src/PowerSharp.Import.Pdf/Api/PdfInspector.cs, src/PowerSharp.Import.Pdf/Api/PdfSourceInfo.cs, src/PowerSharp.Import.Pdf/Api/PdfJsonContext.cs, src/PowerSharp.Import.Pdf/Api/PdfImporter.cs, src/PowerSharp.Import.Pdf/Api/PdfInspectOptions.cs, src/PowerSharp.Import.Pdf/Content/ContentScanner.cs
- Done when: `PdfImporter.Inspect` fills every field of spec §3.5 by scanning content operators only, never decoding images, and serializes deterministically with a source-generated contract.
- Tests: tests/PowerSharp.Import.Pdf.Tests/Api/InspectTests.cs asserts fields on generated files and that no image filter ran.

#### T31.06.07 — Page-to-slide transform

- Status: done
- Estimate: S
- Depends on: T31.06.02, S04.02
- Spec: SR-IMP-001, FR-IMP-273
- Files: src/PowerSharp.Import.Pdf/Conversion/PageToSlideTransform.cs
- Done when: The transform of spec §6.1 (box, user unit, rotation, the four fit modes) is a `double` affine per page with a single EMU rounding helper.
- Tests: tests/PowerSharp.Import.Pdf.Tests/Conversion/PageToSlideTransformTests.cs maps page corners for every rotation and fit mode.

### S31.07 — Content-stream interpreter and graphics state

- Status: todo
- Milestone: M6
- Priority: P1
- Depends on: S31.04, S31.06
- Spec: FR-IMP-120..131
- Story: As the PDF importer, I want a robust content interpreter that emits page content marks, so that both conversion strategies see exactly what a page paints.
- Acceptance criteria:
  1. Every operator of the graphics and marked-content groups updates state or emits marks as specified.
  2. Malformed content (unknown operators, bad operands, unbalanced `q`/`Q`) degrades with diagnostics, never exceptions.

#### T31.07.01 — Content tokenizer and operator dispatch

- Status: done
- Estimate: M
- Depends on: T31.02.01
- Spec: FR-IMP-120, FR-IMP-131
- Files: src/PowerSharp.Import.Pdf/Content/ContentParser.cs, src/PowerSharp.Import.Pdf/Content/Operators.cs
- Done when: Operands accumulate on a bounded stack, operators dispatch through a static table, unknown operators give PS3107 except inside `BX`/`EX`, and bad operand sets skip the operator.
- Tests: tests/PowerSharp.Import.Pdf.Tests/Content/ContentParserTests.cs covers every operator name, `BX`/`EX` and operand errors.

#### T31.07.02 — Graphics state, q/Q and cm

- Status: done
- Estimate: M
- Depends on: T31.07.01
- Spec: FR-IMP-121, FR-IMP-122, FR-IMP-123
- Files: src/PowerSharp.Import.Pdf/Content/GraphicsState.cs, src/PowerSharp.Import.Pdf/Content/GraphicsStateStack.cs, src/PowerSharp.Import.Pdf/Content/ContentInterpreter.cs, src/PowerSharp.Import.Pdf/Content/StateValues.cs
- Done when: The full state of §8.4 saves and restores; extra `Q` are ignored, open `q` are closed at stream end, the depth limit stops the page with PS3119, and non-invertible CTMs hide painting.
- Tests: tests/PowerSharp.Import.Pdf.Tests/Content/GraphicsStateTests.cs covers save/restore of every field and each anomaly.

#### T31.07.03 — ExtGState

- Status: done
- Estimate: S
- Depends on: T31.07.02
- Spec: FR-IMP-124
- Files: src/PowerSharp.Import.Pdf/Content/ExtGState.cs
- Done when: Every listed ExtGState entry is applied and ignored entries are skipped silently.
- Tests: tests/PowerSharp.Import.Pdf.Tests/Content/ExtGStateTests.cs asserts each entry's effect on the state.

#### T31.07.04 — Paths and painting marks

- Status: done
- Estimate: M
- Depends on: T31.07.02
- Spec: FR-IMP-125, FR-IMP-126, FR-IMP-128
- Files: src/PowerSharp.Import.Pdf/Content/PathBuilder.cs, src/PowerSharp.Import.Pdf/Content/PageContent.cs
- Done when: Path construction operators build subpaths in page space; each painting operator emits one path mark with rule, paints, stroke parameters and alpha; zero widths become hairlines and invalid dashes solid.
- Tests: tests/PowerSharp.Import.Pdf.Tests/Content/PathMarkTests.cs covers every construction and painting operator and the dash anomalies.

#### T31.07.05 — Clipping chain

- Status: done
- Estimate: S
- Depends on: T31.07.04
- Spec: FR-IMP-127
- Files: src/PowerSharp.Import.Pdf/Content/ClipChain.cs
- Done when: `W` and `W*` intersect at the next painting operator; marks reference an immutable shared clip chain in page space with a conservative bounding box.
- Tests: tests/PowerSharp.Import.Pdf.Tests/Content/ClipChainTests.cs covers nested clips, `n`-only clipping and restore by `Q`.

#### T31.07.06 — Marked content and XObject dispatch

- Status: done
- Estimate: S
- Depends on: T31.07.04, T31.06.04
- Spec: FR-IMP-129, FR-IMP-130
- Files: src/PowerSharp.Import.Pdf/Content/MarkedContent.cs, src/PowerSharp.Import.Pdf/Content/XObjectDispatch.cs
- Done when: Marked-content properties (`/OC`, `/Artifact`, `/ActualText`, `/Alt`, `/E`, `/Lang`, `/MCID`) attach to marks; `Do` dispatches images and forms; `sh` emits clipped shading marks.
- Tests: tests/PowerSharp.Import.Pdf.Tests/Content/MarkedContentTests.cs covers nesting, unbalanced `EMC` and optional-content hiding.

### S31.08 — PDF color spaces and functions

- Status: todo
- Milestone: M6
- Priority: P1
- Depends on: S31.07, S04.03, S14.02, S14.14
- Spec: FR-IMP-140..149
- Story: As the PDF importer, I want every color space and function type converted to sRGB, so that imported colors match the source.
- Acceptance criteria:
  1. Each color space converts reference colors within 1/255 per channel.
  2. Type 4 functions are bounded by the stack and operation limits.

#### T31.08.01 — Device and CIE-based spaces

- Status: done
- Estimate: M
- Depends on: T31.07.02
- Spec: FR-IMP-140, FR-IMP-141
- Files: src/PowerSharp.Import.Pdf/Color/DeviceSpaces.cs, src/PowerSharp.Import.Pdf/Color/CieSpaces.cs, src/PowerSharp.Import.Pdf/Color/PdfColorSpace.cs, src/PowerSharp.Import.Pdf/Color/PdfNumbers.cs
- Done when: Gray, RGB and CMYK (formula of spec §6.3) and CalGray, CalRGB and Lab (Bradford to D65) convert to 8-bit sRGB.
- Tests: tests/PowerSharp.Import.Pdf.Tests/Color/CieSpacesTests.cs compares with reference values computed from the CIE formulas.

#### T31.08.02 — ICCBased spaces and output intents

- Status: done
- Estimate: S
- Depends on: T31.08.01
- Spec: FR-IMP-140, FR-IMP-142
- Files: src/PowerSharp.Import.Pdf/Color/IccBasedSpace.cs, src/PowerSharp.Import.Pdf/Color/OutputIntent.cs
- Done when: ICC profiles convert through the imaging ICC support with fallback to `/Alternate` and `/N`; the output-intent profile drives CMYK when present.
- Tests: tests/PowerSharp.Import.Pdf.Tests/Color/IccBasedSpaceTests.cs covers a valid, a broken and a missing profile.

#### T31.08.03 — Special spaces and color operators

- Status: done
- Estimate: M
- Depends on: T31.08.01, T31.08.04
- Spec: FR-IMP-143, FR-IMP-144, FR-IMP-145, FR-IMP-146, FR-IMP-150
- Files: src/PowerSharp.Import.Pdf/Color/SpecialSpaces.cs, src/PowerSharp.Import.Pdf/Color/ColorOperators.cs, src/PowerSharp.Import.Pdf/Color/ColorSpaceReader.cs
- Done when: Indexed, Separation (with `All` and `None`), DeviceN/NChannel and Pattern spaces work; all twelve color operators set space and initial color and clamp operands.
- Tests: tests/PowerSharp.Import.Pdf.Tests/Color/SpecialSpacesTests.cs covers each space and operator, and Color/DefaultColorSpaceTests.cs the default color spaces.

#### T31.08.04 — Functions of types 0, 2 and 3

- Status: done
- Estimate: M
- Depends on: T31.04.01
- Spec: FR-IMP-147
- Files: src/PowerSharp.Import.Pdf/Color/Functions/SampledFunction.cs, src/PowerSharp.Import.Pdf/Color/Functions/ExponentialFunction.cs, src/PowerSharp.Import.Pdf/Color/Functions/StitchingFunction.cs, src/PowerSharp.Import.Pdf/Color/Functions/PdfFunction.cs, src/PowerSharp.Import.Pdf/Color/Functions/FunctionReader.cs
- Done when: Sampled (1–32 bits, encode/decode, interpolation), exponential and stitching functions evaluate with domain and range clipping and the sample limit.
- Tests: tests/PowerSharp.Import.Pdf.Tests/Color/FunctionTests.cs compares with hand-computed values at boundaries.

#### T31.08.05 — PostScript calculator functions

- Status: done
- Estimate: M
- Depends on: T31.08.04
- Spec: FR-IMP-148
- Files: src/PowerSharp.Import.Pdf/Color/Functions/PostScriptCalculator.cs
- Done when: All §7.10.5 operators compile to a bounded instruction array; stack overflow, underflow and budget exhaustion return the range minimum with PS3104.
- Tests: tests/PowerSharp.Import.Pdf.Tests/Color/PostScriptCalculatorTests.cs covers every operator and each failure mode.

#### T31.08.06 — Tint-transform cache

- Status: done
- Estimate: XS
- Depends on: T31.08.05
- Spec: FR-IMP-149
- Files: src/PowerSharp.Import.Pdf/Color/Functions/FunctionCache.cs
- Done when: Function results cache per input with at least 4,096 entries per function, used by image conversion.
- Tests: tests/PowerSharp.Import.Pdf.Tests/Color/FunctionCacheTests.cs counts evaluations for a repeated-value image.

### S31.09 — PDF images, inline images and masks

- Status: todo
- Milestone: M6
- Priority: P1
- Depends on: S31.08, S14.01, S14.02
- Spec: FR-IMP-160..169
- Story: As a user importing PDFs, I want images decoded with their masks and placement, so that pictures look as in the source.
- Acceptance criteria:
  1. Every bit depth and color space decodes; masks become alpha channels.
  2. Eligible JPEG images are stored byte-for-byte; duplicates are stored once.

#### T31.09.01 — Sample unpacking and decode arrays

- Status: done
- Estimate: M
- Depends on: T31.08.03
- Spec: FR-IMP-160
- Files: src/PowerSharp.Import.Pdf/Images/SampleReader.cs, src/PowerSharp.Import.Pdf/Images/ImageDecoder.cs, src/PowerSharp.Import.Pdf/Images/RowConverter.cs
- Done when: Samples of 1, 2, 4, 8 and 16 bits unpack with `/Decode` arrays into sRGB rows using SIMD where available.
- Tests: tests/PowerSharp.Import.Pdf.Tests/Images/SampleReaderTests.cs covers each depth and inverted decode arrays.

#### T31.09.02 — Inline images

- Status: done
- Estimate: S
- Depends on: T31.09.01, T31.07.01
- Spec: FR-IMP-161
- Files: src/PowerSharp.Import.Pdf/Images/InlineImageParser.cs
- Done when: `BI`/`ID`/`EI` parse with abbreviated keys, the `EI` heuristic and computed lengths.
- Tests: tests/PowerSharp.Import.Pdf.Tests/Images/InlineImageTests.cs includes data containing `EI` byte sequences.

#### T31.09.03 — Masks

- Status: done
- Estimate: M
- Depends on: T31.09.01
- Spec: FR-IMP-162, FR-IMP-163
- Files: src/PowerSharp.Import.Pdf/Images/ImageMasks.cs
- Done when: Stencil, explicit, color-key and soft masks (with `/Matte`) become alpha, resampled when sizes differ.
- Tests: tests/PowerSharp.Import.Pdf.Tests/Images/ImageMaskTests.cs compares alpha planes for each mask kind.

#### T31.09.04 — Image placement

- Status: done
- Estimate: S
- Depends on: T31.06.07
- Spec: FR-IMP-164
- Files: src/PowerSharp.Import.Pdf/Images/ImagePlacement.cs
- Done when: The decomposition of spec §6.6.4 yields bounds, rotation and flip, and sheared images are resampled into their bounding box with PS3120.
- Tests: tests/PowerSharp.Import.Pdf.Tests/Images/ImagePlacementTests.cs covers rotations of 0/90/180/270, mirrors and shear.

#### T31.09.05 — Storage, JPEG pass-through and deduplication

- Status: done
- Estimate: S
- Depends on: T31.09.03, T31.04.06
- Spec: FR-IMP-165, FR-IMP-166, FR-IMP-167
- Files: src/PowerSharp.Import.Pdf/Images/ImageStore.cs
- Done when: Images become PNG blobs (with alpha when masked), eligible JPEGs keep their bytes, and equal decoded content is stored once.
- Tests: tests/PowerSharp.Import.Pdf.Tests/Images/ImageStoreTests.cs asserts JPEG byte equality, eligibility rules and dedupe counts.

#### T31.09.06 — Downsampling and placeholders

- Status: done
- Estimate: S
- Depends on: T31.09.05
- Spec: FR-IMP-168, FR-IMP-169
- Files: src/PowerSharp.Import.Pdf/Images/ImageFallbacks.cs, src/PowerSharp.Import.Pdf/Images/BoxReducer.cs
- Done when: Oversized images downsample while decoding with PS3119, and undecodable images become gray placeholders with alt text and PS3113.
- Tests: tests/PowerSharp.Import.Pdf.Tests/Images/ImageFallbackTests.cs asserts peak memory for an oversized image and the placeholder properties.

### S31.10 — JPEG 2000 and JBIG2 decoders

- Status: todo
- Milestone: M6
- Priority: P2
- Depends on: S31.09
- Spec: FR-IMP-068, FR-IMP-069, TR-IMP-003
- Story: As a user importing scanned and print-production PDFs, I want JPX and JBIG2 images decoded, so that they import instead of becoming placeholders.
- Acceptance criteria:
  1. The JPEG 2000 and JBIG2 fixture sets decode bit-exactly (lossless) or within the reference tolerance (lossy).
  2. Decoding to a reduced resolution keeps memory within the pixel budget.

#### T31.10.01 — JPEG 2000 boxes and codestream headers

- Status: done
- Estimate: M
- Depends on: T31.09.01
- Spec: FR-IMP-068
- Files: src/PowerSharp.Import.Pdf/Codecs/Jpx/JpxBoxes.cs, src/PowerSharp.Import.Pdf/Codecs/Jpx/CodestreamHeader.cs
- Done when: JP2 boxes (`jp2h`, `ihdr`, `colr`, `pclr`, `cmap`, `cdef`) and SIZ, COD, COC, QCD, QCC, RGN, POC, TLM and PLT markers parse with tiles and tile-parts.
- Tests: tests/PowerSharp.Import.Pdf.Tests/Codecs/Jpx/JpxHeaderTests.cs over the fixture set.

#### T31.10.02 — MQ decoder and tier-1 decoding

- Status: done
- Estimate: L
- Depends on: T31.10.01
- Spec: FR-IMP-068
- Files: src/PowerSharp.Import.Pdf/Codecs/Jpx/MqDecoder.cs, src/PowerSharp.Import.Pdf/Codecs/Jpx/Tier1Decoder.cs
- Done when: The MQ decoder and the three coding passes decode code-blocks with every code-block style flag.
- Tests: tests/PowerSharp.Import.Pdf.Tests/Codecs/Jpx/Tier1Tests.cs decodes code-block vectors.

#### T31.10.03 — Tier-2 packets and progression

- Status: done
- Estimate: L
- Depends on: T31.10.02
- Spec: FR-IMP-068
- Files: src/PowerSharp.Import.Pdf/Codecs/Jpx/Tier2Decoder.cs, src/PowerSharp.Import.Pdf/Codecs/Jpx/Progression.cs
- Done when: Packet headers, tag trees, precincts, the five progression orders and POC changes decode, with early stop at a target resolution level.
- Tests: tests/PowerSharp.Import.Pdf.Tests/Codecs/Jpx/Tier2Tests.cs covers each progression order.

#### T31.10.04 — Wavelets and component transforms

- Status: done
- Estimate: M
- Depends on: T31.10.03
- Spec: FR-IMP-068
- Files: src/PowerSharp.Import.Pdf/Codecs/Jpx/Wavelet.cs, src/PowerSharp.Import.Pdf/Codecs/Jpx/ComponentTransforms.cs
- Done when: Dequantization, inverse 5/3 and 9/7 DWT, RCT, ICT, ROI max-shift, sub-sampling and palettes produce component planes.
- Tests: tests/PowerSharp.Import.Pdf.Tests/Codecs/Jpx/JpxDecodeTests.cs compares full decodes with reference images.

#### T31.10.05 — JBIG2 generic and refinement regions

- Status: done
- Estimate: L
- Depends on: T31.04.06
- Spec: FR-IMP-069
- Files: src/PowerSharp.Import.Pdf/Codecs/Jbig2/Jbig2Segments.cs, src/PowerSharp.Import.Pdf/Codecs/Jbig2/GenericRegion.cs, src/PowerSharp.Import.Pdf/Codecs/Jbig2/RefinementRegion.cs
- Done when: Segment headers, page information, end of stripe, generic regions (templates 0–3, typical prediction, MMR via the Group 4 decoder) and refinement regions decode with the combination operators.
- Tests: tests/PowerSharp.Import.Pdf.Tests/Codecs/Jbig2/GenericRegionTests.cs over fixtures.

#### T31.10.06 — JBIG2 symbols, text and halftone regions

- Status: done
- Estimate: L
- Depends on: T31.10.05
- Spec: FR-IMP-069
- Files: src/PowerSharp.Import.Pdf/Codecs/Jbig2/SymbolDictionary.cs, src/PowerSharp.Import.Pdf/Codecs/Jbig2/TextRegion.cs, src/PowerSharp.Import.Pdf/Codecs/Jbig2/HalftoneRegion.cs, src/PowerSharp.Import.Pdf/Codecs/Jbig2/HuffmanTables.cs
- Done when: Symbol dictionaries, text regions, pattern dictionaries and halftone regions decode with standard tables B.1–B.15 and custom tables, including `/JBIG2Globals`.
- Tests: tests/PowerSharp.Import.Pdf.Tests/Codecs/Jbig2/SymbolTextTests.cs over fixtures.

#### T31.10.07 — Decoder integration

- Status: done
- Estimate: S
- Depends on: T31.10.04, T31.10.06
- Spec: FR-IMP-068, FR-IMP-069
- Files: src/PowerSharp.Import.Pdf/Filters/JpxFilter.cs, src/PowerSharp.Import.Pdf/Filters/Jbig2Filter.cs
- Done when: Both filters plug into the pipeline, honour `/SMaskInData` and the pixel budget, and fall back to placeholders with PS3113.
- Tests: tests/PowerSharp.Import.Pdf.Tests/Filters/JpxJbig2FilterTests.cs covers success, failure and budget-reduced decoding.

### S31.11 — Simple fonts and Type 1 programs

- Status: todo
- Milestone: M6
- Priority: P1
- Depends on: S31.07, S12.01, S12.02
- Spec: FR-IMP-180..188, FR-IMP-200
- Story: As the PDF importer, I want simple fonts decoded to glyphs, widths and Unicode, so that text from most PDFs is extractable and renderable.
- Acceptance criteria:
  1. Every base encoding, `/Differences` and glyph-name form maps to the expected Unicode.
  2. Type 1 programs in PFB and PFA form produce outlines matching reference glyphs.

#### T31.11.01 — Font factory and name normalization

- Status: done
- Estimate: S
- Depends on: T31.07.01
- Spec: FR-IMP-180, FR-IMP-181, FR-IMP-200
- Files: src/PowerSharp.Import.Pdf/Fonts/PdfFontFactory.cs, src/PowerSharp.Import.Pdf/Fonts/FontNames.cs, src/PowerSharp.Import.Pdf/Fonts/FontDescriptor.cs, src/PowerSharp.Import.Pdf/Fonts/PdfFont.cs, src/PowerSharp.Import.Pdf/Fonts/SimpleFont.cs
- Done when: Font dictionaries of every subtype create font objects (unknown subtypes as Type 1 with PS3108); names lose subset tags and split into family, weight and slant; descriptor flags, weight and angle are exposed.
- Tests: tests/PowerSharp.Import.Pdf.Tests/Fonts/FontNamesTests.cs covers subset tags, `,Bold`, `-BoldItalicMT` and flag decoding.

#### T31.11.02 — Encodings and glyph names

- Status: done
- Estimate: M
- Depends on: T31.11.01
- Spec: FR-IMP-184, FR-IMP-185
- Files: src/PowerSharp.Import.Pdf/Fonts/Encodings.cs, src/PowerSharp.Import.Pdf/Fonts/GlyphNames.cs, src/PowerSharp.Import.Pdf/Fonts/GlyphList.g.cs, tools/PdfDataGen/PdfDataGen.cs, src/PowerSharp.Import.Pdf/Fonts/EncodingTables.g.cs, eng/adobe/versions.json, eng/adobe/encodings.txt
- Done when: The four base encodings and PDFDocEncoding (Annex D) and `/Differences` work; the AGL table is generated at build time by `tools/PdfDataGen`; `uni`, `u` and ligature names and `.suffix` stripping map to Unicode.
- Tests: tests/PowerSharp.Import.Pdf.Tests/Fonts/EncodingTests.cs checks each base encoding's 256 entries and the glyph-name rules.

#### T31.11.03 — Widths and standard 14 substitutes

- Status: done
- Estimate: S
- Depends on: T31.11.01, S12.02
- Spec: FR-IMP-182, FR-IMP-183
- Files: src/PowerSharp.Import.Pdf/Fonts/FontMetrics.cs, src/PowerSharp.Import.Pdf/Fonts/StandardFonts.cs
- Done when: Widths come from `/Widths`, the program or substitute metrics in that order; the standard 14 map to metric-compatible substitutes, Symbol and ZapfDingbats to Unicode.
- Tests: tests/PowerSharp.Import.Pdf.Tests/Fonts/StandardFontsTests.cs asserts widths and Unicode for each of the 14 fonts.

#### T31.11.04 — Simple TrueType code-to-glyph mapping

- Status: done
- Estimate: S
- Depends on: T31.11.02, S12.01
- Spec: FR-IMP-186
- Files: src/PowerSharp.Import.Pdf/Fonts/TrueTypeSimpleMapping.cs
- Done when: Symbolic and nonsymbolic fonts map codes through the (3,1), (3,0) at 0xF000 and (1,0) subtables in the §9.6.5.4 order, falling back to code as glyph index.
- Tests: tests/PowerSharp.Import.Pdf.Tests/Fonts/TrueTypeSimpleMappingTests.cs uses fixture fonts for each cmap layout.

#### T31.11.05 — Type 1 program parser

- Status: done
- Estimate: M
- Depends on: T31.11.01
- Spec: FR-IMP-187
- Files: src/PowerSharp.Import.Pdf/Fonts/Type1/Type1Parser.cs, src/PowerSharp.Import.Pdf/Fonts/Type1/Eexec.cs, src/PowerSharp.Import.Pdf/Fonts/Type1/Type1Program.cs, fuzz/PowerSharp.Fuzz/Targets/PdfType1Target.cs
- Done when: PFB segments and raw programs with `/Length1–3` parse; eexec and charstring decryption (lenIV) work; `/Subrs`, `/CharStrings`, `/Encoding` and `/FontMatrix` are extracted with bounds checks.
- Tests: tests/PowerSharp.Import.Pdf.Tests/Fonts/Type1ParserTests.cs covers PFB, PFA, custom lenIV and truncated programs.

#### T31.11.06 — Type 1 charstring interpreter

- Status: done
- Estimate: M
- Depends on: T31.11.05, S03.03
- Spec: FR-IMP-188
- Files: src/PowerSharp.Import.Pdf/Fonts/Type1/Type1Charstrings.cs, src/PowerSharp.Import.Pdf/Fonts/Type1/Type1Converter.cs
- Done when: All path operators, subroutines, `seac`, `div`, flex and hint replacement through OtherSubrs produce outlines and advance widths; hints are ignored; recursion is bounded.
- Tests: tests/PowerSharp.Import.Pdf.Tests/Fonts/Type1CharstringTests.cs compares outlines with reference point lists, including accented `seac` glyphs.

### S31.12 — Composite fonts, CMaps, Unicode and font faces

- Status: todo
- Milestone: M6
- Priority: P1
- Depends on: S31.11
- Spec: FR-IMP-189..199, FR-IMP-201, FR-IMP-202
- Story: As a user importing CJK and complex PDFs, I want composite fonts, CMaps and ToUnicode handled and fonts usable for rendering, so that text imports correctly in every script.
- Acceptance criteria:
  1. CJK fixtures with embedded and predefined CMaps decode to the expected Unicode text.
  2. Every embedded font kind renders through `IFontFaceRef` in picture mode.

#### T31.12.01 — CMap parser

- Status: done
- Estimate: M
- Depends on: T31.02.04
- Spec: FR-IMP-193
- Files: src/PowerSharp.Import.Pdf/Fonts/Cid/CMapParser.cs, src/PowerSharp.Import.Pdf/Fonts/Cid/CMap.cs, src/PowerSharp.Import.Pdf/Fonts/Cid/CMapLoader.cs, src/PowerSharp.Import.Pdf/Fonts/RangeTable.cs, fuzz/PowerSharp.Fuzz/Targets/PdfCMapTarget.cs
- Done when: Codespace, CID, notdef and bf sections (with array destinations and last-byte increments), `usecmap` with loop detection and `/WMode` parse into a compact range table within the range limit.
- Tests: tests/PowerSharp.Import.Pdf.Tests/Fonts/CMapParserTests.cs covers each section, overlapping ranges and a `usecmap` loop.

#### T31.12.02 — Type0 decoding and CIDFont metrics

- Status: done
- Estimate: M
- Depends on: T31.12.01
- Spec: FR-IMP-192, FR-IMP-195, FR-IMP-196
- Files: src/PowerSharp.Import.Pdf/Fonts/Cid/Type0Font.cs, src/PowerSharp.Import.Pdf/Fonts/Cid/CidFontMetrics.cs
- Done when: Codes of 1–4 bytes decode to CIDs by codespace; `/W`, `/DW`, `/W2`, `/DW2` and `/CIDToGIDMap` apply.
- Tests: tests/PowerSharp.Import.Pdf.Tests/Fonts/Type0FontTests.cs covers mixed-length codespaces and both `/W` forms.

#### T31.12.03 — Predefined CMaps and character collections

- Status: done
- Estimate: M
- Depends on: T31.12.01
- Spec: FR-IMP-194, FR-IMP-198
- Files: src/PowerSharp.Import.Pdf/Fonts/Cid/PredefinedCMaps.cs, src/PowerSharp.Import.Pdf/Resources/CMaps/README.md, tools/PdfDataGen/CMapCompiler.cs, src/PowerSharp.Import.Pdf/Resources/CMaps/cmaps.bin
- Done when: `Identity-H` and `Identity-V` are built in; when the owner approves bundling (spec open question 2), the predefined CMaps and UCS2 collection maps are compiled at build time into compact embedded resources loaded on demand; otherwise PS3109 and the outline fallback apply.
- Tests: tests/PowerSharp.Import.Pdf.Tests/Fonts/PredefinedCMapTests.cs decodes samples for Adobe-GB1, CNS1, Japan1 and Korea1.

#### T31.12.04 — ToUnicode and the fallback chain

- Status: done
- Estimate: M
- Depends on: T31.12.02, T31.11.02
- Spec: FR-IMP-197, FR-IMP-198
- Files: src/PowerSharp.Import.Pdf/Fonts/UnicodeMapper.cs
- Done when: ToUnicode wins except for invalid targets, multi-code-point mappings work, and the encoding, collection and program-name fallbacks run in order, unmapped codes becoming U+FFFD with a per-page PS3109 count.
- Tests: tests/PowerSharp.Import.Pdf.Tests/Fonts/UnicodeMapperTests.cs covers ligature mappings, invalid entries and each fallback level.

#### T31.12.05 — Embedded CFF, OpenType and TrueType programs

- Status: done
- Estimate: M
- Depends on: T31.11.04, T12.01.08, T12.28.01, T12.28.02
- Spec: FR-IMP-189, FR-IMP-190
- Files: src/PowerSharp.Import.Pdf/Fonts/EmbeddedPrograms.cs
- Done when: `FontFile2` and `FontFile3` programs (bare CFF, CID-keyed CFF with FDSelect and FDArray, OpenType) load through the [12] parsers, tolerating missing tables, with failures isolated to the font.
- Tests: tests/PowerSharp.Import.Pdf.Tests/Fonts/EmbeddedProgramTests.cs uses subset fixtures lacking `cmap`, `name`, `OS/2` and `post`.

#### T31.12.06 — Type 3 fonts

- Status: done
- Estimate: M
- Depends on: T31.11.01, T31.07.04
- Spec: FR-IMP-191
- Files: src/PowerSharp.Import.Pdf/Fonts/Type3Font.cs, src/PowerSharp.Import.Pdf/Content/ContentInterpreter.cs
- Done when: Glyph procedures interpret as content under `/FontMatrix` with `d0`/`d1` semantics, font or page resources, and the Type 3 depth limit.
- Tests: tests/PowerSharp.Import.Pdf.Tests/Fonts/Type3FontTests.cs covers colored and uncolored glyphs and a self-referencing glyph.

#### T31.12.07 — PDF font faces for the display list

- Status: done
- Estimate: M
- Depends on: T31.12.05, T31.11.06, T31.12.06, S03.07
- Spec: FR-IMP-199
- Files: src/PowerSharp.Import.Pdf/Fonts/PdfFontFace.cs
- Done when: Every font kind implements `IFontFaceRef` with outlines by glyph ID, advances and ascent/descent; Type 3 glyphs provide sub-lists.
- Tests: tests/PowerSharp.Import.Pdf.Tests/Fonts/PdfFontFaceTests.cs compares outlines and metrics for each font kind.

#### T31.12.08 — Font substitution and hybrid decision

- Status: done
- Estimate: M
- Depends on: T31.11.03, S12.02
- Spec: FR-IMP-201, FR-IMP-202
- Files: src/PowerSharp.Import.Pdf/Fonts/FontSubstitution.cs
- Done when: Editable text picks a family-matching or classification-based substitute through the font provider, records each substitution with one PS3108, and computes the 3% width-deviation test used by `Hybrid` mode.
- Tests: tests/PowerSharp.Import.Pdf.Tests/Fonts/FontSubstitutionTests.cs uses a fake font provider with and without the requested family.

### S31.13 — Text interpretation and text marks

- Status: todo
- Milestone: M6
- Priority: P1
- Depends on: S31.12
- Spec: FR-IMP-220..228
- Story: As the PDF importer, I want text operators turned into positioned Unicode text marks, so that reconstruction and rendering work from exact glyph geometry.
- Acceptance criteria:
  1. Glyph positions match reference coordinates within 0.01 pt for the text-operator fixtures.
  2. ActualText, render modes and vertical writing behave as specified.

#### T31.13.01 — Text state and operators

- Status: done
- Estimate: M
- Depends on: T31.07.02, T31.12.02
- Spec: FR-IMP-220, FR-IMP-221
- Files: src/PowerSharp.Import.Pdf/Text/TextState.cs, src/PowerSharp.Import.Pdf/Text/TextOperators.cs
- Done when: Text state persists in the graphics state; all positioning and showing operators update the matrices with the §9.4.4 displacement, `Tw` only on single-byte code 32.
- Tests: tests/PowerSharp.Import.Pdf.Tests/Text/TextOperatorTests.cs compares glyph origins with hand-computed values for `TJ` adjustments, `'` and `"`.

#### T31.13.02 — Text marks

- Status: done
- Estimate: M
- Depends on: T31.13.01, T31.12.04
- Spec: FR-IMP-222
- Files: src/PowerSharp.Import.Pdf/Text/TextMarkBuilder.cs, src/PowerSharp.Import.Pdf/Content/PageContent.cs
- Done when: Each showing operator emits a mark with per-glyph Unicode, glyph ID, origin and advance, and per-mark font, size, angle, shear, paints, render mode, rise, alpha, clip and marked-content context.
- Tests: tests/PowerSharp.Import.Pdf.Tests/Text/TextMarkTests.cs asserts mark fields for rotated, scaled and clipped text.

#### T31.13.03 — Render modes and invisible text

- Status: done
- Estimate: S
- Depends on: T31.13.02
- Spec: FR-IMP-223
- Files: src/PowerSharp.Import.Pdf/Text/RenderModes.cs
- Done when: Modes 0–7 set fill, stroke, invisibility and clip flags; clipping modes report PS3111.
- Tests: tests/PowerSharp.Import.Pdf.Tests/Text/RenderModeTests.cs covers all eight modes.

#### T31.13.04 — ActualText, artifacts and vertical writing

- Status: done
- Estimate: M
- Depends on: T31.13.02, T31.07.06
- Spec: FR-IMP-224, FR-IMP-225, FR-IMP-226
- Files: src/PowerSharp.Import.Pdf/Text/MarkedText.cs, src/PowerSharp.Import.Pdf/Text/VerticalText.cs
- Done when: ActualText replaces text across spanned marks, artifact text is flagged, and vertical fonts use vertical displacement.
- Tests: tests/PowerSharp.Import.Pdf.Tests/Text/MarkedTextTests.cs covers ActualText across `TJ` boundaries and a vertical Japanese fixture.

#### T31.13.05 — Simulated bold, horizontal scaling and shear

- Status: done
- Estimate: S
- Depends on: T31.13.02
- Spec: FR-IMP-227, FR-IMP-228
- Files: src/PowerSharp.Import.Pdf/Text/TextNormalization.cs
- Done when: Overprinted simulated bold merges into one bold run, `Tz` becomes spacing that keeps line width, and shear maps to italic within 5°–20° or PS3120.
- Tests: tests/PowerSharp.Import.Pdf.Tests/Text/TextNormalizationTests.cs covers each case.

### S31.14 — Shadings, patterns, transparency, forms and annotations

- Status: todo
- Milestone: M6
- Priority: P1
- Depends on: S31.08, S31.06
- Spec: FR-IMP-240..245, FR-IMP-260..264, FR-IMP-266, FR-IMP-503
- Story: As the PDF importer, I want paints, transparency, forms and annotations interpreted, so that pages with gradients, overlays, stamps and links import faithfully.
- Acceptance criteria:
  1. Shading, pattern, transparency and form fixtures produce the expected marks.
  2. Links become hyperlinks; printable annotation appearances are flattened; scripts are ignored.

#### T31.14.01 — Shadings and mesh data

- Status: done
- Estimate: M
- Depends on: T31.08.04
- Spec: FR-IMP-240
- Files: src/PowerSharp.Import.Pdf/Paint/Shadings.cs, src/PowerSharp.Import.Pdf/Paint/MeshReader.cs
- Done when: Shading types 1–7 parse with their dictionaries and mesh streams (coordinates, components, flags, decode arrays) into immutable shading objects.
- Tests: tests/PowerSharp.Import.Pdf.Tests/Paint/ShadingTests.cs parses each type, including edge-flag reuse in types 4, 6 and 7.

#### T31.14.02 — Tiling patterns

- Status: done
- Estimate: S
- Depends on: T31.14.01, T31.07.04
- Spec: FR-IMP-241, FR-IMP-242
- Files: src/PowerSharp.Import.Pdf/Paint/TilingPatterns.cs
- Done when: Colored and uncolored tiling patterns interpret one cell as content with step and matrix relative to the default space of the page or form.
- Tests: tests/PowerSharp.Import.Pdf.Tests/Paint/TilingPatternTests.cs covers both paint types and a pattern used inside a form.

#### T31.14.03 — Alpha, blend modes and soft masks

- Status: done
- Estimate: M
- Depends on: T31.07.03
- Spec: FR-IMP-243
- Files: src/PowerSharp.Import.Pdf/Paint/Transparency.cs
- Done when: Constant alpha, the 16 blend modes (including `Compatible` and arrays) and alpha and luminosity soft masks with backdrop attach to marks and groups.
- Tests: tests/PowerSharp.Import.Pdf.Tests/Paint/TransparencyTests.cs asserts mark parameters for each mode and mask type.

#### T31.14.04 — Transparency groups and form XObjects

- Status: done
- Estimate: M
- Depends on: T31.14.03, T31.07.06
- Spec: FR-IMP-244, FR-IMP-245, FR-IMP-503
- Files: src/PowerSharp.Import.Pdf/Paint/FormXObjects.cs
- Done when: Forms apply matrix, bounding-box clip, resources and group attributes, recurse with depth limit and visited set, and knockout groups become non-knockout with PS3112.
- Tests: tests/PowerSharp.Import.Pdf.Tests/Paint/FormXObjectTests.cs covers nesting, recursion loops and resource fallback.

#### T31.14.05 — Link annotations and actions

- Status: done
- Estimate: M
- Depends on: T31.06.03
- Spec: FR-IMP-260, FR-IMP-262
- Files: src/PowerSharp.Import.Pdf/Annotations/LinkAnnotations.cs
- Done when: URI, GoTo, `/Dest` and Named actions become link targets (external, slide jump, show jump); disallowed schemes drop with PS3121; links to pages outside the selection drop with PS3115.
- Tests: tests/PowerSharp.Import.Pdf.Tests/Annotations/LinkAnnotationTests.cs covers every action kind and scheme rule.

#### T31.14.06 — Link placement on runs or shapes

- Status: done
- Estimate: S
- Depends on: T31.14.05, T31.13.02
- Spec: FR-IMP-261
- Files: src/PowerSharp.Import.Pdf/Annotations/LinkPlacement.cs
- Done when: Links covering at least half of each glyph box of a run sequence attach to those runs; others produce transparent link-shape requests.
- Tests: tests/PowerSharp.Import.Pdf.Tests/Annotations/LinkPlacementTests.cs covers `/QuadPoints`, partial coverage and image links.

#### T31.14.07 — Appearance flattening

- Status: done
- Estimate: M
- Depends on: T31.14.04
- Spec: FR-IMP-263, FR-IMP-264
- Files: src/PowerSharp.Import.Pdf/Annotations/AppearanceFlattener.cs
- Done when: Normal appearances selected by `/AS` are placed by the §12.5.5 algorithm for annotations that pass the flag tests of the active policy, including widgets.
- Tests: tests/PowerSharp.Import.Pdf.Tests/Annotations/AppearanceFlattenerTests.cs covers each policy, rotated rectangles and hidden or non-printing annotations.

#### T31.14.08 — Ignored actions

- Status: done
- Estimate: XS
- Depends on: T31.14.05
- Spec: FR-IMP-266
- Files: src/PowerSharp.Import.Pdf/Annotations/Actions.cs
- Done when: JavaScript, Launch, form, rendition and other actions, `/OpenAction` and `/AA` are ignored with one PS3121 per kind.
- Tests: tests/PowerSharp.Import.Pdf.Tests/Annotations/ActionTests.cs asserts no action has an effect and the diagnostic counts.

### S31.15 — Page content to display list and picture mode

- Status: todo
- Milestone: M6
- Priority: P1
- Depends on: S31.13, S31.14, S03.02, S03.04, S03.05, S03.08, S25.06, S25.07
- Spec: FR-IMP-275, FR-IMP-279, RR-IMP-001..016
- Story: As a user who needs exact page appearance, I want pages imported as pictures rendered through the PowerSharp display list, so that every PDF looks right even when it cannot be made editable.
- Acceptance criteria:
  1. Picture-mode renders reach SSIM 0.98 or more against the reference renders on the visual corpus.
  2. Without a rasterizer, picture mode fails before the target changes.

#### T31.15.01 — Display list adapter for paths, images and groups

- Status: done
- Estimate: M
- Depends on: T31.14.04, S03.02
- Spec: RR-IMP-001, RR-IMP-003, RR-IMP-004, RR-IMP-005, RR-IMP-009, RR-IMP-010, RR-IMP-011
- Files: src/PowerSharp.Import.Pdf/Conversion/Picture/DisplayListAdapter.cs
- Done when: Path, image, group and clip marks become display-list commands and resources with fill rules, hairlines, layers, masks and blend modes, ignoring the listed state.
- Tests: tests/PowerSharp.Import.Pdf.Tests/Conversion/DisplayListAdapterTests.cs snapshots display lists with the debug serializer of [03].

#### T31.15.02 — Text and Type 3 glyphs in the display list

- Status: done
- Estimate: S
- Depends on: T31.15.01, T31.12.07
- Spec: RR-IMP-006
- Files: src/PowerSharp.Import.Pdf/Conversion/Picture/GlyphRunAdapter.cs
- Done when: Text marks become glyph runs with cluster maps, Type 3 glyphs become sub-lists, invisible text is skipped and clip modes draw as plain modes.
- Tests: tests/PowerSharp.Import.Pdf.Tests/Conversion/GlyphRunAdapterTests.cs snapshots each render mode.

#### T31.15.03 — Shadings and patterns in the display list

- Status: done
- Estimate: M
- Depends on: T31.15.01, T31.14.02
- Spec: RR-IMP-007, RR-IMP-008
- Files: src/PowerSharp.Import.Pdf/Conversion/Picture/ShadingAdapter.cs
- Done when: Axial and radial shadings become gradient paints within 1/255; function-based and mesh shadings subdivide into patches by the size and color tolerances; tiling patterns become pattern paints.
- Tests: tests/PowerSharp.Import.Pdf.Tests/Conversion/ShadingAdapterTests.cs measures stop error and patch tolerances.

#### T31.15.04 — Page rasterization and picture shapes

- Status: done
- Estimate: M
- Depends on: T31.15.02, T31.15.03, T31.06.07, S25.07
- Spec: FR-IMP-275, RR-IMP-002, RR-IMP-012, RR-IMP-015, RR-IMP-016
- Files: src/PowerSharp.Import.Pdf/Conversion/Picture/PagePictureStrategy.cs, src/PowerSharp.Import.Pdf/Conversion/Picture/PageRenderer.cs
- Done when: Pages rasterize at the DPI within the pixel cap on a white background, encode to PNG or JPEG with DPI and sRGB metadata, and become picture shapes with alt text and link shapes.
- Tests: tests/PowerSharp.Import.Pdf.Tests/Conversion/PagePictureStrategyTests.cs asserts pixel sizes, metadata and alt text.

#### T31.15.05 — Raster approximation service

- Status: done
- Estimate: S
- Depends on: T31.15.04
- Spec: RR-IMP-014, FR-IMP-279
- Files: src/PowerSharp.Import.Pdf/Conversion/RasterApproximation.cs
- Done when: Selected marks render alone with a transparent background into a cropped PNG with alpha; without a rasterizer the service reports unavailability so callers use vector fallbacks.
- Tests: tests/PowerSharp.Import.Pdf.Tests/Conversion/RasterApproximationTests.cs covers cropping, alpha and the unavailable path.

#### T31.15.06 — Picture-mode visual tests

- Status: todo
- Estimate: S
- Depends on: T31.15.04, S36.04
- Spec: RR-IMP-001, TR-IMP-007
- Files: tests/PowerSharp.Export.Pdf.Tests/Interop/PdfPictureModeVisualTests.cs
- Done when: The visual harness compares picture-mode renders with the reference renders of the import corpus at the SSIM threshold.
- Tests: The suite itself in the nightly visual job.

### S31.16 — Editable conversion of graphics

- Status: todo
- Milestone: M6
- Priority: P1
- Depends on: S31.15, S09.02, S09.04, S10.01, S10.02, S14.01
- Spec: FR-IMP-290..301, SR-IMP-003..010, SR-IMP-019
- Story: As a user editing imported pages, I want vector graphics and images as real shapes and pictures, so that I can restyle and rearrange them in PowerPoint.
- Acceptance criteria:
  1. Paths, gradients, images and clipped content become shapes whose renders match the page within the editable SSIM target.
  2. Saved XML matches spec §5.1 for every mark kind.

#### T31.16.01 — Path shapes

- Status: done
- Estimate: M
- Depends on: T31.06.07, S09.04
- Spec: FR-IMP-290, FR-IMP-291, SR-IMP-003, SR-IMP-019
- Files: src/PowerSharp.Import.Pdf/Conversion/Editable/PathConverter.cs
- Done when: Path marks become freeforms with local coordinates, and rectangles, ellipses and straight strokes become `rect`, `ellipse` and connector shapes, named by kind and ID.
- Tests: tests/PowerSharp.Import.Pdf.Tests/Conversion/PathConverterTests.cs asserts geometry and saved XML for each shape kind.

#### T31.16.02 — Fill and line mapping

- Status: done
- Estimate: M
- Depends on: T31.16.01, S10.01, S10.02
- Spec: FR-IMP-292, FR-IMP-293, SR-IMP-004, SR-IMP-005, SR-IMP-006
- Files: src/PowerSharp.Import.Pdf/Conversion/Editable/PaintMapper.cs
- Done when: Solid paints with alpha, scaled widths, caps, joins, miter limits, preset and custom dashes map as specified; anisotropic strokes become outlines.
- Tests: tests/PowerSharp.Import.Pdf.Tests/Conversion/PaintMapperTests.cs covers every cap, join and dash case and the anisotropy threshold.

#### T31.16.03 — Fill-rule normalization

- Status: done
- Estimate: M
- Depends on: T31.16.01, S03.03
- Spec: FR-IMP-292
- Files: src/PowerSharp.Import.Pdf/Conversion/Editable/FillRuleNormalizer.cs
- Done when: Even-odd subpaths are re-oriented by nesting depth, nonzero nested or self-intersecting subpaths are unioned, and the remaining case reports PS3122, as spec §6.6.2 describes.
- Tests: tests/PowerSharp.Import.Pdf.Tests/Conversion/FillRuleNormalizerTests.cs renders donuts, overlapping squares and stars under both rules and compares coverage.

#### T31.16.04 — Path merging

- Status: done
- Estimate: S
- Depends on: T31.16.02
- Spec: FR-IMP-294
- Files: src/PowerSharp.Import.Pdf/Conversion/Editable/PathMerger.cs
- Done when: Consecutive compatible marks merge up to 2,000 segments, translucent marks only when disjoint.
- Tests: tests/PowerSharp.Import.Pdf.Tests/Conversion/PathMergerTests.cs asserts shape counts and rendering equality before and after merging.

#### T31.16.05 — Gradient and pattern fills

- Status: done
- Estimate: M
- Depends on: T31.16.02, T31.15.05
- Spec: FR-IMP-295, FR-IMP-296, FR-IMP-297, SR-IMP-007, SR-IMP-008
- Files: src/PowerSharp.Import.Pdf/Conversion/Editable/GradientConverter.cs, src/PowerSharp.Import.Pdf/Conversion/Editable/PatternFillConverter.cs
- Done when: Axial and concentric radial shadings become gradients per spec §6.6.5; other shadings become picture fills and axis-aligned tiling patterns tiled picture fills; without a rasterizer average colors with PS3110.
- Tests: tests/PowerSharp.Import.Pdf.Tests/Conversion/GradientConverterTests.cs checks stop positions, angles and the no-extend pads.

#### T31.16.06 — Pictures and clip-shaped pictures

- Status: done
- Estimate: M
- Depends on: T31.09.05, T31.16.01, S14.01
- Spec: FR-IMP-298, SR-IMP-009, SR-IMP-010
- Files: src/PowerSharp.Import.Pdf/Conversion/Editable/PictureConverter.cs
- Done when: Image marks become pictures with rotation, flips and `srcRect` crops for rectangular clips, or freeforms with picture fills for other clips; media parts are named and deduplicated.
- Tests: tests/PowerSharp.Import.Pdf.Tests/Conversion/PictureConverterTests.cs asserts XML for rotated, mirrored, cropped and path-clipped images.

#### T31.16.07 — Clip approximation

- Status: done
- Estimate: M
- Depends on: T31.16.03, T31.07.05
- Spec: FR-IMP-299
- Files: src/PowerSharp.Import.Pdf/Conversion/Editable/ClipApproximator.cs
- Done when: Marks inside the clip ignore it, marks outside are dropped, filled paths are intersected with the flattened clip, strokes are outlined first, and partially clipped text keeps its glyphs with PS3111.
- Tests: tests/PowerSharp.Import.Pdf.Tests/Conversion/ClipApproximatorTests.cs covers each case with coverage comparisons.

#### T31.16.08 — Transparency groups, z-order and naming

- Status: done
- Estimate: S
- Depends on: T31.16.05, T31.16.07
- Spec: FR-IMP-300, FR-IMP-301
- Files: src/PowerSharp.Import.Pdf/Conversion/Editable/GroupConverter.cs, src/PowerSharp.Import.Pdf/Conversion/Editable/EditableStrategy.cs
- Done when: Blend, soft-mask and knockout groups become one rendered picture (or drop the effect with PS3112); shapes keep painting order with sequential IDs and kind names.
- Tests: tests/PowerSharp.Import.Pdf.Tests/Conversion/EditableStrategyTests.cs asserts z-order, names and group fallbacks on fixtures.

### S31.17 — Text reconstruction

- Status: todo
- Milestone: M6
- Priority: P1
- Depends on: S31.13, S11.01, S11.02, S12.03
- Spec: FR-IMP-310..322, SR-IMP-011..015
- Story: As a user editing imported pages, I want text rebuilt into words, lines, paragraphs and text boxes in reading order, so that I can edit it like native PowerPoint text.
- Acceptance criteria:
  1. Character error rate of 0.5% or less and paragraph F1 of 0.90 or more on the born-digital corpus.
  2. Text boxes keep positions within 1 pt of the source lines at their first baseline.

#### T31.17.01 — Glyph boxes, words and deduplication

- Status: done
- Estimate: M
- Depends on: T31.13.02
- Spec: FR-IMP-310, FR-IMP-311
- Files: src/PowerSharp.Import.Pdf/Conversion/Text/GlyphBoxes.cs, src/PowerSharp.Import.Pdf/Conversion/Text/WordGrouper.cs
- Done when: Glyph boxes use font metrics, words form by the τw threshold of spec §6.5, spaces are inserted or collapsed, and overprinted glyphs are deduplicated.
- Tests: tests/PowerSharp.Import.Pdf.Tests/Conversion/Text/WordGrouperTests.cs covers kerned text, missing spaces and duplicates.

#### T31.17.02 — Lines with bidirectional ordering

- Status: done
- Estimate: M
- Depends on: T31.17.01, S12.03
- Spec: FR-IMP-312
- Files: src/PowerSharp.Import.Pdf/Conversion/Text/LineBuilder.cs
- Done when: Lines group by direction, angle and baseline with superscript overlap and gap splitting, and RTL lines order through UAX #9.
- Tests: tests/PowerSharp.Import.Pdf.Tests/Conversion/Text/LineBuilderTests.cs covers rotated, superscripted, Arabic and Hebrew lines.

#### T31.17.03 — XY-cut blocks and reading order

- Status: done
- Estimate: M
- Depends on: T31.17.02
- Spec: FR-IMP-313
- Files: src/PowerSharp.Import.Pdf/Conversion/Text/XyCut.cs
- Done when: Recursive cuts by the widest band with the spec thresholds produce blocks in reading order, right to left for RTL-majority pages.
- Tests: tests/PowerSharp.Import.Pdf.Tests/Conversion/Text/XyCutTests.cs covers one-, two- and three-column pages and sidebars.

#### T31.17.04 — Paragraphs, alignment, indents and spacing

- Status: done
- Estimate: M
- Depends on: T31.17.03
- Spec: FR-IMP-314, FR-IMP-318
- Files: src/PowerSharp.Import.Pdf/Conversion/Text/ParagraphBuilder.cs
- Done when: Paragraph breaks, alignment, first-line and hanging indents, exact or single spacing and line joining (spaces, CJK, soft hyphens) follow spec §6.5.
- Tests: tests/PowerSharp.Import.Pdf.Tests/Conversion/Text/ParagraphBuilderTests.cs covers each break rule and alignment kind.

#### T31.17.05 — Bullet and numbering detection

- Status: done
- Estimate: S
- Depends on: T31.17.04
- Spec: FR-IMP-315
- Files: src/PowerSharp.Import.Pdf/Conversion/Text/BulletDetector.cs
- Done when: Bullet glyphs and numbering patterns become bullets or auto-numbers with start values and levels from indentation clusters, removed from the text.
- Tests: tests/PowerSharp.Import.Pdf.Tests/Conversion/Text/BulletDetectorTests.cs covers each pattern and nested levels.

#### T31.17.06 — Run attributes

- Status: done
- Estimate: M
- Depends on: T31.17.04, T31.07.04
- Spec: FR-IMP-316, SR-IMP-014
- Files: src/PowerSharp.Import.Pdf/Conversion/Text/RunAttributes.cs
- Done when: Runs split on property changes; underline and strikethrough rules are detected and consumed; superscript, subscript and character spacing are measured.
- Tests: tests/PowerSharp.Import.Pdf.Tests/Conversion/Text/RunAttributesTests.cs covers underlined, struck, superscripted and letter-spaced text.

#### T31.17.07 — Text boxes and run serialization

- Status: done
- Estimate: M
- Depends on: T31.17.06, T31.12.08
- Spec: FR-IMP-317, FR-IMP-319, FR-IMP-320, FR-IMP-322, SR-IMP-011, SR-IMP-012, SR-IMP-013, SR-IMP-015
- Files: src/PowerSharp.Import.Pdf/Conversion/Text/TextBoxBuilder.cs, src/PowerSharp.Import.Pdf/Conversion/Text/TextConverter.cs, src/PowerSharp.Import.Pdf/Conversion/Text/TextConversionOptions.cs, src/PowerSharp.Import.Pdf/Conversion/Text/TextPaint.cs
- Done when: Text boxes get bounds, wrap, insets, rotation and vertical mode; runs get fonts, sizes, fills, outlines and transparent invisible text per policy; the saved XML matches spec §5.1.
- Tests: tests/PowerSharp.Import.Pdf.Tests/Conversion/Text/TextBoxBuilderTests.cs asserts saved XML and first-baseline positions; tests/PowerSharp.Export.Pdf.Tests/Interop/PdfTextRoundTripTests.cs compares text and line places after a deck went through a PDF file.

#### T31.17.08 — Outline text mode

- Status: done
- Estimate: S
- Depends on: T31.17.02, T31.12.07
- Spec: FR-IMP-321
- Files: src/PowerSharp.Import.Pdf/Conversion/Text/OutlineText.cs
- Done when: Each line becomes one freeform of glyph outlines with the line's text as alt text, and no text boxes are created.
- Tests: tests/PowerSharp.Import.Pdf.Tests/Conversion/Text/OutlineTextTests.cs compares outline coverage with picture-mode renders.

### S31.18 — Ruled-table detection

- Status: todo
- Milestone: M6
- Priority: P1
- Depends on: S31.17, S13.01
- Spec: FR-IMP-330..332, SR-IMP-018, TR-IMP-009
- Story: As a user importing reports, I want ruled tables recognized as PowerPoint tables, so that their cells stay editable and aligned.
- Acceptance criteria:
  1. Cell-level precision of 0.90 and recall of 0.80 on the ruled-table corpus.
  2. Rejected candidates import as ordinary shapes and text boxes.

#### T31.18.01 — Rule collection

- Status: done
- Estimate: S
- Depends on: T31.07.04
- Spec: FR-IMP-330
- Files: src/PowerSharp.Import.Pdf/Conversion/Tables/RuleCollector.cs
- Done when: Axis-aligned stroked segments and thin filled rectangles become rules, merged when collinear within 1 pt.
- Tests: tests/PowerSharp.Import.Pdf.Tests/Conversion/Tables/RuleCollectorTests.cs covers dashed rules, double rules and near-axis lines.

#### T31.18.02 — Grid construction and merged cells

- Status: done
- Estimate: M
- Depends on: T31.18.01
- Spec: FR-IMP-330, FR-IMP-331
- Files: src/PowerSharp.Import.Pdf/Conversion/Tables/GridBuilder.cs, src/PowerSharp.Import.Pdf/Conversion/Tables/WorkBudget.cs
- Done when: Intersecting rules form components, coordinates cluster within 1 pt, grids of at least 3 × 3 lines yield cells, and missing interior rules merge cells.
- Tests: tests/PowerSharp.Import.Pdf.Tests/Conversion/Tables/GridBuilderTests.cs covers regular, merged and irregular grids.

#### T31.18.03 — Text assignment and rejection

- Status: done
- Estimate: S
- Depends on: T31.18.02, T31.17.04
- Spec: FR-IMP-332
- Files: src/PowerSharp.Import.Pdf/Conversion/Tables/CellAssigner.cs
- Done when: Lines go to the cell containing their center; grids are rejected when a line crosses a grid line, fewer than half the cells hold text, or the cell limit is exceeded.
- Tests: tests/PowerSharp.Import.Pdf.Tests/Conversion/Tables/CellAssignerTests.cs covers each rejection rule.

#### T31.18.04 — Table shapes with borders and fills

- Status: done
- Estimate: M
- Depends on: T31.18.03, S13.01
- Spec: FR-IMP-331, SR-IMP-018
- Files: src/PowerSharp.Import.Pdf/Conversion/Tables/DetectedTableBuilder.cs, src/PowerSharp.Import.Pdf/Conversion/Tables/TableDetector.cs
- Done when: Accepted grids become tables with column widths, row heights, cell paragraphs, borders, fills, margins, anchoring and merges, consuming the rules and fills.
- Tests: tests/PowerSharp.Import.Pdf.Tests/Conversion/Tables/DetectedTableBuilderTests.cs asserts saved XML and that consumed marks produce no shapes; tests/PowerSharp.Export.Pdf.Tests/Interop/PdfTableRoundTripTests.cs compares a table with the one that comes back from a PDF file.

#### T31.18.05 — Table detection accuracy benchmark

- Status: done
- Estimate: S
- Depends on: T31.18.04, T36.02.04, T36.02.06, T36.02.07, T36.02.09
- Spec: TR-IMP-009
- Files: tests/PowerSharp.Import.Pdf.Tests/Accuracy/TableDetectionAccuracyTests.cs, corpus/pdf/tables/manifest.json
- Done when: Cell-level precision and recall are computed against ground-truth annotations and gated at 0.90 and 0.80.
- Tests: The accuracy suite in the nightly job.

### S31.19 — PDF import entry points and slide creation

- Status: todo
- Milestone: M6
- Priority: P1
- Depends on: S31.16, S31.17, S31.14, S07.01, S07.02
- Spec: FR-IMP-270..274, FR-IMP-278, FR-IMP-280, SR-IMP-002, SR-IMP-016, SR-IMP-017, SR-IMP-022
- Story: As a developer, I want one call that imports selected PDF pages as slides, so that converting PDFs to decks is trivial and predictable.
- Acceptance criteria:
  1. `ImportPages` and `CreatePresentation` produce decks that open in PowerPoint without repair for the whole PDF corpus.
  2. Page selection, fit, slide size and background follow the options exactly.

#### T31.19.01 — Options and page selection

- Status: done
- Estimate: S
- Depends on: T31.01.04
- Spec: FR-IMP-271
- Files: src/PowerSharp.Import.Pdf/Api/PdfImportOptions.cs, src/PowerSharp.Import.Pdf/Api/PageSelection.cs
- Done when: The options record of spec §3.4 validates itself; `PageSelection.Parse` keeps order and duplicates and rejects malformed items.
- Tests: tests/PowerSharp.Import.Pdf.Tests/Api/PageSelectionTests.cs covers lists, open ranges and every rejection.

#### T31.19.02 — Slide factory: layout, insertion, size and fit

- Status: done
- Estimate: M
- Depends on: T31.19.01, T31.06.07, S07.01, S07.02
- Spec: FR-IMP-270, FR-IMP-272, FR-IMP-273
- Files: src/PowerSharp.Import.Pdf/Conversion/PageSlideFactory.cs
- Done when: Slides are inserted in selection order with the chosen or created blank layout, the slide size is set from page 1 within the allowed range, and each page uses its fit mode.
- Tests: tests/PowerSharp.Import.Pdf.Tests/Conversion/SlideFactoryTests.cs covers insertion positions, missing blank layouts and size clamping.

#### T31.19.03 — Background detection

- Status: done
- Estimate: S
- Depends on: T31.19.02
- Spec: FR-IMP-274, SR-IMP-002
- Files: src/PowerSharp.Import.Pdf/Conversion/BackgroundDetector.cs
- Done when: Slides get a white background or the detected full-page color, whose mark then creates no shape.
- Tests: tests/PowerSharp.Import.Pdf.Tests/Conversion/BackgroundDetectorTests.cs covers white, colored and 97%-coverage pages.

#### T31.19.04 — PdfImporter entry points

- Status: done
- Estimate: M
- Depends on: T31.19.03, T31.15.04, T31.16.08, T31.17.07, T31.01.05
- Spec: FR-IMP-009, FR-IMP-107, FR-IMP-280, SR-IMP-022
- Files: src/PowerSharp.Import.Pdf/Api/PdfImporter.cs, src/PowerSharp.Import.Pdf/Api/PdfImportRun.cs, src/PowerSharp.Import.Pdf/Conversion/PageConverter.cs, src/PowerSharp.Import.Pdf/Conversion/PageText.cs
- Done when: `ImportPages` (stream, path, memory, async) and `CreatePresentation` run the strategies per page inside the import transaction, honour cancellation and progress, and import document information into new decks.
- Tests: tests/PowerSharp.Import.Pdf.Tests/Api/PdfImporterTests.cs covers each overload, cancellation mid-document and document properties.

#### T31.19.05 — Shape-limit fallback and mode availability

- Status: done
- Estimate: S
- Depends on: T31.19.04
- Spec: FR-IMP-278, FR-IMP-279
- Files: src/PowerSharp.Import.Pdf/Conversion/ModeFallbacks.cs
- Done when: Pages above `MaxShapesPerSlide` fall back to `PictureWithText` with PS3114 (or truncate with PS3119 without a rasterizer), and picture modes without a rasterizer fail before changes.
- Tests: tests/PowerSharp.Import.Pdf.Tests/Conversion/ModeFallbackTests.cs covers both fallbacks and the failure.

#### T31.19.06 — Report assembly and link round trip

- Status: done
- Estimate: S
- Depends on: T31.19.04, T31.14.06, S36.03
- Spec: FR-IMP-006, SR-IMP-016, SR-IMP-017
- Files: src/PowerSharp.Import.Pdf/Api/PdfReportBuilder.cs, tests/PowerSharp.Import.Pdf.Tests/RoundTrip/LinkRoundTripTests.cs
- Done when: Each page yields a report unit with counts and fallbacks; external, slide-jump and show-jump links and link shapes round-trip through PPTX save and load.
- Tests: tests/PowerSharp.Import.Pdf.Tests/RoundTrip/LinkRoundTripTests.cs asserts relationships and actions after reload.

### S31.20 — Enhancements: hybrid modes, OCR, fidelity and workbook refresh

- Status: todo
- Milestone: M6
- Priority: P2
- Depends on: S31.19, S31.27, T31.01.02
- Spec: FR-IMP-229, FR-IMP-276, FR-IMP-277, FR-IMP-282, RR-IMP-013, FR-IMP-449, FR-IMP-461, SR-IMP-116
- Story: As a user who wants the best result per page and live data, I want hybrid page modes, OCR for scans, fidelity scores and refreshable workbook imports, so that imports beat a plain one-shot conversion.
- Acceptance criteria:
  1. `Auto` picks the expected mode for each page of the mixed corpus and records the reason.
  2. Refreshing an imported table or chart from an updated workbook changes data but keeps slide formatting.

#### T31.20.01 — PictureWithText with both text layers

- Status: done
- Estimate: M
- Depends on: T31.19.04
- Spec: FR-IMP-276, RR-IMP-013
- Files: src/PowerSharp.Import.Pdf/Conversion/PictureWithTextStrategy.cs
- Done when: Transparent layers sit over full page pictures and visible layers over pictures without text marks, with text boxes from the reconstruction pipeline.
- Tests: tests/PowerSharp.Import.Pdf.Tests/Conversion/PictureWithTextTests.cs asserts text alpha, picture content and searchability through text extraction.

#### T31.20.02 — Auto mode selector

- Status: done
- Estimate: S
- Depends on: T31.20.01
- Spec: FR-IMP-277
- Files: src/PowerSharp.Import.Pdf/Conversion/AutoModeSelector.cs
- Done when: Shape count, raster-area fraction and image-only detection choose the mode per spec §6.8 and record `ModeUsed` and `FallbackReason`.
- Tests: tests/PowerSharp.Import.Pdf.Tests/Conversion/AutoModeSelectorTests.cs covers each reason with synthetic pages.

#### T31.20.03 — OCR hook for image-only pages

- Status: done
- Estimate: M
- Depends on: T31.20.01
- Spec: FR-IMP-229
- Files: src/PowerSharp.Import.Pdf/Api/ITextRecognizer.cs, src/PowerSharp.Import.Pdf/Conversion/OcrTextLayer.cs
- Done when: Image-only pages are rendered and passed to the recognizer; recognized lines become invisible text marks that flow into text reconstruction.
- Tests: tests/PowerSharp.Import.Pdf.Tests/Conversion/OcrTextLayerTests.cs uses a fake recognizer and asserts text boxes and positions.

#### T31.20.04 — Fidelity probe

- Status: done
- Estimate: S
- Depends on: T31.19.06
- Spec: FR-IMP-282
- Files: src/PowerSharp.Import.Pdf/Api/IImportFidelityProbe.cs, src/PowerSharp.Conversion/Import/RenderingFidelityProbe.cs
- Done when: When a probe is supplied, report units carry the SSIM between the slide render and the page render; `PowerSharp.Conversion` provides the default probe.
- Tests: tests/PowerSharp.Conversion.Tests/Import/RenderingFidelityProbeTests.cs asserts scores for an exact and a degraded page.

#### T31.20.05 — Provenance on imported tables and charts

- Status: done
- Estimate: S
- Depends on: T31.01.02, T31.27.06
- Spec: FR-IMP-007, SR-IMP-116
- Files: src/PowerSharp/Spreadsheets/Import/WorkbookProvenance.cs
- Done when: Imported tables and charts record source hash, range or chart name and importer version on their graphic frames when requested.
- Tests: tests/PowerSharp.Tests/Spreadsheets/WorkbookProvenanceTests.cs asserts tags after save and reload.

#### T31.20.06 — Table refresh

- Status: done
- Estimate: M
- Depends on: T31.20.05
- Spec: FR-IMP-449
- Files: src/PowerSharp/Spreadsheets/Import/TableRefresh.cs
- Done when: `Refresh` re-reads the recorded range, updates text and values, adds or removes trailing rows and columns, and keeps slide formatting unless `ReapplyStyles`.
- Tests: tests/PowerSharp.Tests/Spreadsheets/TableRefreshTests.cs covers changed values, grown and shrunk ranges and user-modified formatting.

#### T31.20.07 — Chart refresh

- Status: done
- Estimate: M
- Depends on: T31.20.05
- Spec: FR-IMP-461
- Files: src/PowerSharp/Spreadsheets/Import/ChartRefresh.cs
- Done when: Series data is re-read into the embedded workbook and caches, series-count changes are reported, and chart formatting is kept.
- Tests: tests/PowerSharp.Tests/Spreadsheets/ChartRefreshTests.cs covers changed values, an added series and a removed category.

### S31.21 — Tagged PDF, language and semantic placeholders

- Status: todo
- Milestone: M6
- Priority: P2
- Depends on: S31.19
- Spec: FR-IMP-108, FR-IMP-109, FR-IMP-281, FR-IMP-302, FR-IMP-333, SR-IMP-020
- Story: As a user importing accessible PDFs, I want the logical structure, languages and alt text reused, so that imported decks keep reading order, headings, tables and accessibility metadata.
- Acceptance criteria:
  1. Tagged fixtures import in structure order with headings, lists, tables and figure alt text from the structure tree.
  2. With `SemanticPlaceholders`, the detected title lands in the title placeholder and PSL3801 does not fire.

#### T31.21.01 — Structure tree reader

- Status: done
- Estimate: M
- Depends on: T31.06.03
- Spec: FR-IMP-109
- Files: src/PowerSharp.Import.Pdf/Document/StructureTree.cs, src/PowerSharp.Import.Pdf/Document/ParentTree.cs
- Done when: `/StructTreeRoot`, `/RoleMap` (8-step limit, cycle stop), PDF 2.0 namespaces, standard types and `/ParentTree` are read, mapping MCIDs and object references to structure elements.
- Tests: tests/PowerSharp.Import.Pdf.Tests/Document/StructureTreeTests.cs covers role maps, namespaces and a cyclic map.

#### T31.21.02 — Structure-driven grouping and order

- Status: done
- Estimate: M
- Depends on: T31.21.01, T31.17.04
- Spec: FR-IMP-109
- Files: src/PowerSharp.Import.Pdf/Conversion/Text/StructureOrder.cs, src/PowerSharp.Import.Pdf/Conversion/Text/BlockAssembler.cs
- Done when: Headings, paragraphs and lists follow spec §6.7, untagged content is appended in XY-cut order, and reading order equals structure order.
- Tests: tests/PowerSharp.Import.Pdf.Tests/Conversion/Text/StructureOrderTests.cs compares reading order with the tagged fixtures' structure.

#### T31.21.03 — Language tags

- Status: done
- Estimate: S
- Depends on: T31.21.01, T31.13.04
- Spec: FR-IMP-108
- Files: src/PowerSharp.Import.Pdf/Conversion/Text/LanguageTags.cs, src/PowerSharp.Import.Pdf/Document/LanguageTag.cs
- Done when: Catalog, structure and marked-content `/Lang` values become run language tags with the nearest scope winning.
- Tests: tests/PowerSharp.Import.Pdf.Tests/Conversion/Text/LanguageTagsTests.cs covers nested scopes and invalid tags.

#### T31.21.04 — Figures, artifacts and decorative marks

- Status: done
- Estimate: S
- Depends on: T31.21.01, T31.16.06
- Spec: FR-IMP-302, SR-IMP-020
- Files: src/PowerSharp.Import.Pdf/Conversion/Editable/AccessibilityMapper.cs
- Done when: Figure alt text goes to pictures, artifact graphics and untagged rules are marked decorative.
- Tests: tests/PowerSharp.Import.Pdf.Tests/Conversion/AccessibilityMapperTests.cs asserts `descr` and decorative flags in saved XML.

#### T31.21.05 — Tagged tables

- Status: done
- Estimate: S
- Depends on: T31.21.01, T31.18.04
- Spec: FR-IMP-333
- Files: src/PowerSharp.Import.Pdf/Conversion/Tables/TaggedTableBuilder.cs
- Done when: `Table`, `TR`, `TH` and `TD` with spans define tables, overriding rule detection, with `TH` rows as header rows.
- Tests: tests/PowerSharp.Import.Pdf.Tests/Conversion/Tables/TaggedTableTests.cs covers spans and unruled tagged tables.

#### T31.21.06 — Title detection and semantic placeholders

- Status: done
- Estimate: M
- Depends on: T31.21.02, T31.19.02
- Spec: FR-IMP-281
- Files: src/PowerSharp.Import.Pdf/Conversion/TitleDetector.cs, src/PowerSharp.Import.Pdf/Conversion/SemanticPlaceholderMapper.cs
- Done when: Titles are detected by structure or by the size rule of spec §6.7 and placed into title and body placeholders as specified.
- Tests: tests/PowerSharp.Import.Pdf.Tests/Conversion/SemanticPlaceholderTests.cs asserts placeholder contents and that structural lint finds titles.

### S31.22 — Import extras: outlines, notes, groups, unruled tables, fonts, structured references

- Status: todo
- Milestone: M6
- Priority: P3
- Depends on: S31.19
- Spec: FR-IMP-110, FR-IMP-203, FR-IMP-265, FR-IMP-303, FR-IMP-334, FR-IMP-425, SR-IMP-023, SR-IMP-113
- Story: As a power user, I want bookmarks, sticky notes, grouped forms, borderless tables, original fonts and Excel table references carried over, so that imports need less clean-up.
- Acceptance criteria:
  1. Each option is off by default and, when on, produces the documented model content.
  2. Rebuilt fonts are embedded only when `fsType` permits.

#### T31.22.01 — Outlines to sections

- Status: done
- Estimate: S
- Depends on: T31.06.03, S07.03
- Spec: FR-IMP-110, SR-IMP-023
- Files: src/PowerSharp.Import.Pdf/Conversion/OutlineSections.cs
- Done when: Top-level outline items pointing into imported pages become sections named by their titles.
- Tests: tests/PowerSharp.Import.Pdf.Tests/Conversion/OutlineSectionsTests.cs covers items outside the selection and duplicates.

#### T31.22.02 — Sticky notes to comments

- Status: done
- Estimate: S
- Depends on: T31.14.05, S07.04
- Spec: FR-IMP-265, SR-IMP-023
- Files: src/PowerSharp.Import.Pdf/Annotations/NoteAnnotations.cs
- Done when: Text annotations become modern comments with author, time, text, position and reply chains.
- Tests: tests/PowerSharp.Import.Pdf.Tests/Annotations/NoteAnnotationTests.cs asserts comment fields and threading.

#### T31.22.03 — Form XObject grouping

- Status: done
- Estimate: XS
- Depends on: T31.16.08
- Spec: FR-IMP-303
- Files: src/PowerSharp.Import.Pdf/Conversion/Editable/FormGrouping.cs
- Done when: With `GroupFormXObjects`, each form invocation's shapes are wrapped in a group shape.
- Tests: tests/PowerSharp.Import.Pdf.Tests/Conversion/FormGroupingTests.cs asserts group structure.

#### T31.22.04 — Unruled table detection

- Status: done
- Estimate: M
- Depends on: T31.18.04
- Spec: FR-IMP-334
- Files: src/PowerSharp.Import.Pdf/Conversion/Tables/UnruledTableDetector.cs
- Done when: Aligned text of at least 3 rows and 2 columns with consistent gaps becomes borderless tables when the option is on.
- Tests: tests/PowerSharp.Import.Pdf.Tests/Conversion/Tables/UnruledTableTests.cs covers aligned columns and false-positive prose.

#### T31.22.05 — Rebuilt embedded fonts

- Status: todo
- Estimate: L
- Depends on: T31.12.05, S12.06
- Spec: FR-IMP-203
- Files: src/PowerSharp.Import.Pdf/Fonts/FontRebuilder.cs
- Done when: Embedded TrueType and CFF subsets are rebuilt with `cmap` from the Unicode mapping and `name` tables and embedded through [12] when `fsType` allows.
- Tests: tests/PowerSharp.Import.Pdf.Tests/Fonts/FontRebuilderTests.cs validates rebuilt fonts with the [12] parser and asserts `fsType` refusals.

#### T31.22.06 — Structured references to Excel tables

- Status: done
- Estimate: M
- Depends on: T31.26.02
- Spec: FR-IMP-425, SR-IMP-113
- Files: src/PowerSharp/Spreadsheets/StructuredReferences.cs
- Done when: Table parts are read and structured references with `#All`, `#Data`, `#Headers` and column ranges resolve to cell ranges.
- Tests: tests/PowerSharp.Tests/Spreadsheets/StructuredReferenceTests.cs covers each specifier.

### S31.23 — PDF hardening: limits and fuzzing

- Status: todo
- Milestone: M6
- Priority: P1
- Depends on: S31.19, S36.06
- Spec: FR-IMP-500, FR-IMP-503, FR-IMP-506, TR-IMP-010, TR-IMP-016
- Story: As an operator of a conversion service, I want the PDF importer proven safe on hostile files, so that malicious uploads cannot crash or exhaust the service.
- Acceptance criteria:
  1. Every PDF limit has an exceeding test with bounded time and memory.
  2. All PDF fuzz harnesses run clean nightly.

#### T31.23.01 — PDF limit tests

- Status: done
- Estimate: M
- Depends on: T31.19.04
- Spec: FR-IMP-500, TR-IMP-016
- Files: tests/PowerSharp.Import.Pdf.Tests/Limits/PdfLimitTests.cs
- Done when: Each PDF limit of spec §8.2 has a generated input that exceeds it, asserting the stated behaviour, a time bound and a peak-memory bound.
- Tests: The suite itself.

#### T31.23.02 — Fuzzing syntax, cross-reference, object streams and filters

- Status: done
- Estimate: M
- Depends on: T31.23.01
- Spec: TR-IMP-010
- Files: fuzz/PowerSharp.Fuzz/Targets/PdfObjectTarget.cs, fuzz/PowerSharp.Fuzz/Targets/PdfDocumentTarget.cs, fuzz/PowerSharp.Fuzz/Targets/PdfFilterTarget.cs, fuzz/PowerSharp.Fuzz/Targets/PdfImportTarget.cs, fuzz/seeds/
- Done when: Harness targets exist for the lexer, object parser, cross-reference reader, repair, object streams and each filter, with seed corpora, wired into the nightly fuzz job.
- Tests: Nightly fuzz runs; a known crash reproducer is added for every finding.

#### T31.23.03 — Fuzzing content, fonts, CMaps and functions

- Status: done
- Estimate: M
- Depends on: T31.23.02
- Spec: TR-IMP-010, FR-IMP-506
- Files: fuzz/PowerSharp.Fuzz/Targets/PdfContentTarget.cs, fuzz/PowerSharp.Fuzz/Targets/PdfPageTarget.cs, fuzz/PowerSharp.Fuzz/Targets/PdfCMapTarget.cs, fuzz/PowerSharp.Fuzz/Targets/PdfType1Target.cs
- Done when: Targets cover the content interpreter, Type 1, CFF and CMap parsers, ToUnicode and type 4 functions, isolating failures to the font or function concerned.
- Tests: Nightly fuzz runs with regression reproducers.

#### T31.23.04 — Fuzzing JPEG 2000 and JBIG2

- Status: done
- Estimate: S
- Depends on: T31.23.02, T31.10.07
- Spec: TR-IMP-010
- Files: fuzz/PowerSharp.Fuzz/Targets/PdfJbig2Target.cs, fuzz/PowerSharp.Fuzz/Targets/PdfJpxTarget.cs
- Done when: Both decoders have targets with seed codestreams and pixel-budget enforcement checks.
- Tests: Nightly fuzz runs.

#### T31.23.05 — Recursion guard audit

- Status: done
- Estimate: S
- Depends on: T31.23.01
- Spec: FR-IMP-503
- Files: tests/PowerSharp.Import.Pdf.Tests/Limits/RecursionGuardTests.cs
- Done when: Every recursive structure listed in FR-IMP-503 has a depth-limit test and a cycle test.
- Tests: The suite itself.

### S31.24 — HTML and CSS parsing

- Status: todo
- Milestone: M6
- Priority: P1
- Depends on: S31.01
- Spec: FR-IMP-340..358, TR-IMP-011
- Story: As the HTML importer, I want a WHATWG-conformant tokenizer, a tolerant tree builder and a CSS subset, so that real-world HTML, including clipboard content, parses predictably.
- Acceptance criteria:
  1. The html5lib tokenizer tests for the implemented states pass at 98% or more.
  2. Style resolution matches the expected computed values for every supported property.

#### T31.24.01 — Encoding sniffing and decoding

- Status: done
- Estimate: S
- Depends on: T31.01.03
- Spec: FR-IMP-340, FR-IMP-341
- Files: src/PowerSharp.Import.Html/Encoding/EncodingSniffer.cs, src/PowerSharp.Import.Html/Encoding/EncodingLabels.cs
- Done when: BOM, meta prescan and fallback select the encoding through the WHATWG label table and code-pages provider; invalid sequences become U+FFFD and NULs are removed.
- Tests: tests/PowerSharp.Import.Html.Tests/Encoding/EncodingSnifferTests.cs covers each BOM, both meta forms and unknown labels.

#### T31.24.02 — Tokenizer

- Status: done
- Estimate: L
- Depends on: T31.24.01
- Spec: FR-IMP-342, FR-IMP-343, FR-IMP-345
- Files: src/PowerSharp.Import.Html/Tokenizer/HtmlTokenizer.cs, src/PowerSharp.Import.Html/Tokenizer/HtmlToken.cs
- Done when: The listed states of WHATWG §13.2.5 run as a state machine over `ReadOnlySpan<char>`, with RCDATA, RAWTEXT and PLAINTEXT switching by element and lowercased names.
- Tests: tests/PowerSharp.Import.Html.Tests/Tokenizer/HtmlTokenizerTests.cs covers each state transition and error recovery.

#### T31.24.03 — Character references

- Status: done
- Estimate: M
- Depends on: T31.24.02
- Spec: FR-IMP-344
- Files: src/PowerSharp.Import.Html/Tokenizer/CharacterReferences.cs, src/PowerSharp.Import.Html/Tokenizer/NamedEntities.g.cs, tools/HtmlEntitiesGen/HtmlEntitiesGen.cs
- Done when: The named table is generated by `tools/HtmlEntitiesGen` from the cached WHATWG standard (the same data as `entities.json`) into a checked-in sorted table searched by binary search, as the Markdown importer's table is; numeric references follow the replacement rules; attribute-value rules apply.
- Tests: tests/PowerSharp.Import.Html.Tests/Tokenizer/CharacterReferenceTests.cs covers longest-match names, missing semicolons and every numeric replacement.

#### T31.24.04 — Tree builder subset

- Status: done
- Estimate: M
- Depends on: T31.24.02
- Spec: FR-IMP-346, FR-IMP-347, FR-IMP-348, FR-IMP-350
- Files: src/PowerSharp.Import.Html/TreeBuilder/HtmlTreeBuilder.cs, src/PowerSharp.Import.Html/TreeBuilder/HtmlNode.cs
- Done when: Insertion modes behave per spec §6.12 with implied tags, formatting-element reconstruction, void elements, skipped foreign content and depth flattening.
- Tests: tests/PowerSharp.Import.Html.Tests/TreeBuilder/HtmlTreeBuilderTests.cs covers misnested formatting, implied tags and the depth limit.

#### T31.24.05 — CSS tokenizer and declarations

- Status: done
- Estimate: M
- Depends on: T31.24.04
- Spec: FR-IMP-351, FR-IMP-353
- Files: src/PowerSharp.Import.Html/Css/CssTokenizer.cs, src/PowerSharp.Import.Html/Css/DeclarationParser.cs
- Done when: CSS Syntax Level 3 tokens and declaration lists parse with per-declaration recovery, `!important` and one diagnostic per unsupported or invalid property.
- Tests: tests/PowerSharp.Import.Html.Tests/Css/DeclarationParserTests.cs covers recovery, comments, escapes and `!important`.

#### T31.24.06 — CSS values

- Status: done
- Estimate: M
- Depends on: T31.24.05
- Spec: FR-IMP-355, FR-IMP-356, FR-IMP-357
- Files: src/PowerSharp.Import.Html/Css/CssLengths.cs, src/PowerSharp.Import.Html/Css/CssColors.cs, src/PowerSharp.Import.Html/Css/FontSizes.cs
- Done when: Lengths convert by the spec table, CSS Color 4 forms (including OKLab and OKLCh) convert to sRGB with gamut clipping, and font-size keywords and `<font size>` map by the CSS Fonts 4 factors.
- Tests: tests/PowerSharp.Import.Html.Tests/Css/CssValueTests.cs compares each form with reference values.

#### T31.24.07 — UA style sheet, inheritance and the cascade

- Status: done
- Estimate: M
- Depends on: T31.24.06
- Spec: FR-IMP-352, FR-IMP-354, FR-IMP-358
- Files: src/PowerSharp.Import.Html/Css/UserAgentStyles.cs, src/PowerSharp.Import.Html/Css/Selectors.cs, src/PowerSharp.Import.Html/Css/Cascade.cs
- Done when: The UA sheet, simple-selector `<style>` rules with `@media` filtering, specificity and order, and inheritance with `inherit`, `initial` and `unset` produce computed styles per node.
- Tests: tests/PowerSharp.Import.Html.Tests/Css/CascadeTests.cs asserts computed values for selector, specificity and inheritance cases.

#### T31.24.08 — Clipboard fragments and conformance run

- Status: todo
- Estimate: S
- Depends on: T31.24.07, T36.02.04, T36.02.06, T36.02.07, T36.02.09
- Spec: FR-IMP-349, TR-IMP-011
- Files: src/PowerSharp.Import.Html/Api/ClipboardFragment.cs, tests/PowerSharp.Import.Html.Tests/Conformance/Html5LibTokenizerTests.cs
- Done when: CF_HTML headers and fragment comments limit import to the fragment with inherited ancestor styles, and the html5lib tokenizer suite runs with a known-deviation list.
- Tests: The conformance suite and tests/PowerSharp.Import.Html.Tests/Api/ClipboardFragmentTests.cs with team-captured clipboard samples.

### S31.25 — HTML into text bodies and slides

- Status: todo
- Milestone: M6
- Priority: P1
- Depends on: T31.24.07, S11.01, S11.02, S11.03, S05.04
- Spec: FR-IMP-360..386, FR-IMP-400..404, SR-IMP-060..082
- Story: As a document-generation developer, I want HTML turned into formatted paragraphs or whole slides, so that content from web pages, editors and models lands in decks with its formatting.
- Acceptance criteria:
  1. Every supported element and property produces the run and paragraph properties of spec §5.2.
  2. Long content splits across continuation slides without overflow.

#### T31.25.01 — Blocks and white space

- Status: done
- Estimate: M
- Depends on: T31.24.07
- Spec: FR-IMP-360, FR-IMP-361, FR-IMP-362
- Files: src/PowerSharp.Import.Html/Conversion/BlockBuilder.cs, src/PowerSharp.Import.Html/Conversion/WhiteSpace.cs
- Done when: Blocks produce paragraph boundaries, anonymous inline content forms paragraphs, the six `white-space` values behave per CSS Text 3, and `<br>`, `<wbr>` and `&shy;` map as specified.
- Tests: tests/PowerSharp.Import.Html.Tests/Conversion/BlockBuilderTests.cs covers nesting, empty blocks and each white-space value.

#### T31.25.02 — Run and paragraph property mapping

- Status: done
- Estimate: M
- Depends on: T31.25.01, S11.03
- Spec: SR-IMP-060..075, SR-IMP-077..080, FR-IMP-369, FR-IMP-370
- Files: src/PowerSharp.Import.Html/Conversion/StyleMapper.cs
- Done when: Computed styles map to run and paragraph properties per spec §5.2, honouring `InheritTargetFormatting`, the base size and `ChooseFontFamily`.
- Tests: tests/PowerSharp.Import.Html.Tests/Conversion/StyleMapperTests.cs asserts properties for every SR row.

#### T31.25.03 — Lists, links, languages and hidden content

- Status: done
- Estimate: M
- Depends on: T31.25.02
- Spec: FR-IMP-363, FR-IMP-365, FR-IMP-366, FR-IMP-367, SR-IMP-076, SR-IMP-078
- Files: src/PowerSharp.Import.Html/Conversion/ListMapper.cs, src/PowerSharp.Import.Html/Conversion/LinkMapper.cs
- Done when: Nested lists map to levels and bullet schemes, links resolve with WHATWG preprocessing and the scheme allow-list, languages and directions apply, and hidden content is skipped.
- Tests: tests/PowerSharp.Import.Html.Tests/Conversion/ListAndLinkTests.cs covers each list type, relative links, rejected schemes and `hidden`.

#### T31.25.04 — Text-body tables and images

- Status: done
- Estimate: S
- Depends on: T31.25.02
- Spec: FR-IMP-364, FR-IMP-368
- Files: src/PowerSharp.Import.Html/Conversion/InlineTables.cs
- Done when: Tables become tab-separated paragraphs with bold headers, and images follow the image policy with PS3136.
- Tests: tests/PowerSharp.Import.Html.Tests/Conversion/InlineTablesTests.cs covers nested tables and each image policy.

#### T31.25.05 — External resources

- Status: done
- Estimate: S
- Depends on: T31.25.01, S05.04
- Spec: FR-IMP-400, FR-IMP-401, FR-IMP-402, FR-IMP-403, FR-IMP-404
- Files: src/PowerSharp.Import.Html/Conversion/ResourceLoader.cs, src/PowerSharp/Importing/DataUrl.cs
- Done when: Resources resolve only through the caller's resolver or the `data:` URL processor, with base-URI rules, size and count limits and redacted PS3135 diagnostics.
- Tests: tests/PowerSharp.Import.Html.Tests/Conversion/ResourceLoaderTests.cs uses a recording fake resolver and malformed data URLs.

#### T31.25.06 — ImportParagraphs entry points

- Status: done
- Estimate: S
- Depends on: T31.25.03, T31.25.04, T31.01.05
- Spec: FR-IMP-380, FR-IMP-381
- Files: src/PowerSharp.Import.Html/Api/HtmlImporter.cs, src/PowerSharp.Import.Html/Api/HtmlImportOptions.cs
- Done when: The string, reader and stream overloads append, replace or insert paragraphs atomically, replacing a lone empty paragraph.
- Tests: tests/PowerSharp.Import.Html.Tests/Api/ImportParagraphsTests.cs covers each mode and index errors.

#### T31.25.07 — ImportSlides flow and splitting

- Status: done
- Estimate: M
- Depends on: T31.25.06, S07.02
- Spec: FR-IMP-382, FR-IMP-383, FR-IMP-384
- Files: src/PowerSharp.Import.Html/Conversion/SlideFlow.cs, src/PowerSharp.Import.Html/Api/HtmlSlideImportOptions.cs
- Done when: Layout selection, heading splits, `StartSlide`, and the three overflow policies follow spec §6.10 with a text-fit service or the capacity estimate.
- Tests: tests/PowerSharp.Import.Html.Tests/Conversion/SlideFlowTests.cs uses a fake `ITextFitService` and asserts slide counts, titles and continuation slides.

#### T31.25.08 — Tables and pictures in slide import

- Status: done
- Estimate: M
- Depends on: T31.25.07, T31.25.05, S13.01, S14.01
- Spec: FR-IMP-385, FR-IMP-386, SR-IMP-081, SR-IMP-082
- Files: src/PowerSharp.Import.Html/Conversion/HtmlTableBuilder.cs, src/PowerSharp.Import.Html/Conversion/SlideFlow.cs
- Done when: Top-level tables and images become table and picture shapes with spans, headers, cell styles, alt text, decorative marks and captions, placed or moved to continuation slides.
- Tests: tests/PowerSharp.Import.Html.Tests/Conversion/HtmlTableAndPictureTests.cs asserts saved XML and placement.

### S31.26 — Workbook view and number formats

- Status: todo
- Milestone: M6
- Priority: P1
- Depends on: T16.03.04, T16.03.05, T16.03.06, S06.02, S08.01, S32.01
- Spec: FR-IMP-410..424, FR-IMP-426, FR-IMP-430..436, SR-IMP-100..104, SR-IMP-109, SR-IMP-115
- Story: As a reporting developer, I want to read workbook cells with their values, formats and styles, so that tables and charts can be built from Excel data exactly as Excel shows it.
- Acceptance criteria:
  1. Formatted cell text equals Excel's display for the 500-case number-format suite.
  2. Sheets, defined names, hidden rows and columns, sizes and merges match the team fixtures.

#### T31.26.01 — Workbook and worksheet listing

- Status: done
- Estimate: M
- Depends on: T16.03.04, T16.03.05, T16.03.06, S32.01
- Spec: FR-IMP-410, FR-IMP-411, SR-IMP-100
- Files: src/PowerSharp/Spreadsheets/Workbook.cs, src/PowerSharp/Spreadsheets/Worksheet.cs, src/PowerSharp/Spreadsheets/DefinedName.cs
- Done when: `Workbook.Open` reads the four package kinds in both namespaces, decrypts with a password, lists worksheets and chart sheets with visibility, defined names and the date system, and parses worksheets lazily.
- Tests: tests/PowerSharp.Tests/Spreadsheets/WorkbookOpenTests.cs covers strict and transitional files, an encrypted file and macro and dialog sheets.

#### T31.26.02 — Reference parser

- Status: done
- Estimate: M
- Depends on: T31.26.01
- Spec: FR-IMP-412, FR-IMP-413
- Files: src/PowerSharp/Spreadsheets/CellReference.cs
- Done when: A1 cells, `$` forms, quoted sheet names, ranges, whole rows and columns, defined names and multi-area detection parse with bounds checks and case-insensitive sheet lookup.
- Tests: tests/PowerSharp.Tests/Spreadsheets/CellReferenceTests.cs covers every form and invalid input.

#### T31.26.03 — Cell values, shared strings, formulas and dates

- Status: done
- Estimate: M
- Depends on: T31.26.01
- Spec: FR-IMP-414, FR-IMP-415, FR-IMP-416, FR-IMP-417, SR-IMP-101, SR-IMP-102, SR-IMP-103
- Files: src/PowerSharp/Spreadsheets/CellValue.cs, src/PowerSharp/Spreadsheets/WorkbookCell.cs, src/PowerSharp/Spreadsheets/SharedStrings.cs, src/PowerSharp/Spreadsheets/DateSerial.cs
- Done when: Every cell type, rich shared strings, shared-formula expansion, cached values with optional recalculation, and both date systems with the serial-60 rule work.
- Tests: tests/PowerSharp.Tests/Spreadsheets/CellValueTests.cs and DateSerialTests.cs cover each type and date boundary.

#### T31.26.04 — Hidden rows and columns, sizes and merges

- Status: todo
- Estimate: S
- Depends on: T31.26.03, S12.02
- Spec: FR-IMP-418, FR-IMP-419, FR-IMP-420
- Files: src/PowerSharp/Spreadsheets/ColumnWidths.cs, src/PowerSharp/Spreadsheets/RowAndColumnInfo.cs
- Done when: Hidden, collapsed and filtered rows and columns are reported, widths and heights convert by spec §6.11, and merges are exposed.
- Tests: tests/PowerSharp.Tests/Spreadsheets/ColumnWidthTests.cs compares with sizes measured in Excel for the fixtures.

#### T31.26.05 — Cell styles and colors

- Status: done
- Estimate: M
- Depends on: T31.26.03, S08.01
- Spec: FR-IMP-421, FR-IMP-422, SR-IMP-104, SR-IMP-109
- Files: src/PowerSharp/Spreadsheets/CellStyles.cs, src/PowerSharp/Spreadsheets/WorkbookColors.cs
- Done when: `cellXfs` resolve to fonts, fills, borders, alignment and formats; colors resolve RGB, theme (with the index swap), tint, indexed and auto.
- Tests: tests/PowerSharp.Tests/Spreadsheets/CellStyleTests.cs covers tints, indexed palettes and the theme swap.

#### T31.26.06 — Number format engine

- Status: todo
- Estimate: L
- Depends on: T31.26.03
- Spec: FR-IMP-430, FR-IMP-431, FR-IMP-432, FR-IMP-434, FR-IMP-436
- Files: src/PowerSharp/Spreadsheets/NumberFormats/FormatParser.cs, src/PowerSharp/Spreadsheets/NumberFormats/FormatEvaluator.cs, src/PowerSharp/Spreadsheets/NumberFormats/BuiltInFormats.cs
- Done when: Format codes compile once into evaluators covering sections, conditions, colors, placeholders, scaling, percent, scientific, fractions, literals, dates, times and elapsed times, with Excel rounding and General rules, invariant by default.
- Tests: tests/PowerSharp.Tests/Spreadsheets/NumberFormatTests.cs runs the 500-case suite with Excel's displayed strings.

#### T31.26.07 — Locale tags and unsupported tokens

- Status: done
- Estimate: S
- Depends on: T31.26.06
- Spec: FR-IMP-433, FR-IMP-435
- Files: src/PowerSharp/Spreadsheets/NumberFormats/LcidTable.cs
- Done when: Currency and locale tags apply through a built-in LCID table, and unsupported tokens degrade with PS3151.
- Tests: tests/PowerSharp.Tests/Spreadsheets/LocaleTagTests.cs covers `[$€-407]`, `[$-F800]` and `[DBNum1]`.

#### T31.26.08 — GetRange, Describe and CSV

- Status: done
- Estimate: M
- Depends on: T31.26.02, T31.26.05, T31.26.06
- Spec: FR-IMP-423, FR-IMP-424, FR-IMP-426, SR-IMP-115
- Files: src/PowerSharp/Spreadsheets/CellRange.cs, src/PowerSharp/Spreadsheets/WorkbookView.cs, src/PowerSharp/Spreadsheets/Csv/CsvReader.cs
- Done when: `GetRange` returns row-major cells with hidden filtering, `Describe` returns the JSON view, and `FromCsv` parses RFC 4180 with delimiter detection.
- Tests: tests/PowerSharp.Tests/Spreadsheets/WorkbookViewTests.cs and CsvReaderTests.cs cover each behaviour.

### S31.27 — Excel table and chart import

- Status: todo
- Milestone: M6
- Priority: P1
- Depends on: S31.26, S13.01, S16.01, S16.02, T16.03.04, T16.03.05, T16.03.06
- Spec: FR-IMP-440..448, FR-IMP-450..460, SR-IMP-105..108, SR-IMP-110..112, SR-IMP-114
- Story: As a reporting developer, I want Excel ranges and charts on slides as native tables and charts, so that decks show workbook data with Excel's formatting and stay editable.
- Acceptance criteria:
  1. Imported tables match the source formatting per spec §5.3 and open in PowerPoint without repair.
  2. Imported charts open with an editable embedded workbook and match Excel's chart images at SSIM 0.95.

#### T31.27.01 — Table geometry from ranges

- Status: done
- Estimate: S
- Depends on: T31.26.08, S13.01
- Spec: FR-IMP-440, FR-IMP-448
- Files: src/PowerSharp/Spreadsheets/Import/WorkbookImporter.cs, src/PowerSharp/Spreadsheets/Import/TableImport.cs
- Done when: `ImportTable` builds rows and columns for visible cells, positions and scales them, rejects oversized ranges, and runs atomically.
- Tests: tests/PowerSharp.Tests/Spreadsheets/TableImportTests.cs covers hidden filtering, scaling and the cell limit.

#### T31.27.02 — Cell text, fonts and alignment

- Status: done
- Estimate: M
- Depends on: T31.27.01
- Spec: FR-IMP-441, FR-IMP-442, SR-IMP-105, SR-IMP-106, SR-IMP-114
- Files: src/PowerSharp/Spreadsheets/Import/CellTextMapper.cs
- Done when: Formatted text with rich runs, fonts, alignment (including `general`), indents, rotation and margins map to cells per spec §5.3.
- Tests: tests/PowerSharp.Tests/Spreadsheets/CellTextMapperTests.cs asserts saved XML for each alignment and rotation.

#### T31.27.03 — Fills, borders, merges and headers

- Status: done
- Estimate: M
- Depends on: T31.27.02
- Spec: FR-IMP-443, FR-IMP-444, FR-IMP-445, FR-IMP-446, FR-IMP-447, SR-IMP-107, SR-IMP-108
- Files: src/PowerSharp/Spreadsheets/Import/CellFormatMapper.cs
- Done when: Fills, borders by the §5.4 tables, merges clipped to the range, header detection and the table-style alternative apply.
- Tests: tests/PowerSharp.Tests/Spreadsheets/CellFormatMapperTests.cs covers every border style, every pattern and merge clipping.

#### T31.27.04 — Chart enumeration and anchors

- Status: done
- Estimate: S
- Depends on: T31.26.01
- Spec: FR-IMP-450, FR-IMP-451, FR-IMP-453, SR-IMP-110, SR-IMP-111
- Files: src/PowerSharp/Spreadsheets/WorkbookDrawings.cs
- Done when: Drawings list charts and chartex charts per worksheet and chart sheet with index, name, kind and anchor bounds; selectors resolve by name or index.
- Tests: tests/PowerSharp.Tests/Spreadsheets/WorkbookDrawingsTests.cs covers the three anchor kinds and chart sheets.

#### T31.27.05 — Chart part import

- Status: done
- Estimate: M
- Depends on: T31.27.04, S16.02
- Spec: FR-IMP-452, FR-IMP-459, FR-IMP-460
- Files: src/PowerSharp/Spreadsheets/Import/ChartImport.cs
- Done when: Chart parts load through the ChartML reader with style, color-style and user-shape parts; pivot and external-link charts degrade as specified; unsupported types fail with PS3153.
- Tests: tests/PowerSharp.Tests/Spreadsheets/ChartImportTests.cs imports each chart type fixture and asserts model equality with the source.

#### T31.27.06 — Embedded workbook policies

- Status: done
- Estimate: M
- Depends on: T31.27.05, T16.03.04, T16.03.05, T16.03.06
- Spec: FR-IMP-454, FR-IMP-455, FR-IMP-456, SR-IMP-112
- Files: src/PowerSharp/Spreadsheets/Import/EmbeddedWorkbookBuilder.cs
- Done when: `Full` re-packages the source without VBA and external links, `ReferencedRangesOnly` writes a minimal workbook keeping sheet names and used names, and `None` embeds nothing.
- Tests: tests/PowerSharp.Tests/Spreadsheets/EmbeddedWorkbookTests.cs reopens each embedded workbook and checks that formulas still resolve.

#### T31.27.07 — Cache refresh and theme colors

- Status: done
- Estimate: M
- Depends on: T31.27.06, T31.26.05
- Spec: FR-IMP-457, FR-IMP-458
- Files: src/PowerSharp/Spreadsheets/Import/ChartCacheRefresher.cs, src/PowerSharp/Spreadsheets/Import/ThemeColorResolver.cs
- Done when: Caches recompute from current values with source-linked formats, and the two theme policies keep or resolve scheme colors, style-matrix references and theme fonts.
- Tests: tests/PowerSharp.Tests/Spreadsheets/ChartThemeTests.cs renders charts under both policies against a contrasting presentation theme.

### S31.28 — AI surface: import operations, source views and lint

- Status: todo
- Milestone: M6
- Priority: P1
- Depends on: S31.19, S31.27, T38.03.02, T38.03.08, T38.02.01, T38.04.01
- Spec: FR-IMP-470..480, TR-IMP-018, TR-IMP-019
- Story: As an AI agent, I want to import PDFs, HTML and workbook data through validated operations and inspect sources first, so that I can build decks from documents the user provides.
- Acceptance criteria:
  1. Every import operation passes the operation test kit (valid apply, each error code, dry run, rollback).
  2. Lint rules PSL3101–PSL3106 fire on fixtures and their suggested operations resolve them.

#### T31.28.01 — importPdfPages operation

- Status: done
- Estimate: M
- Depends on: T31.19.04, T38.03.08
- Spec: FR-IMP-470, FR-IMP-471, FR-IMP-476, FR-IMP-477
- Files: src/PowerSharp.Import.Pdf/Operations/PdfImportOperationModule.cs, src/PowerSharp.Import.Pdf/Operations/ImportPdfPagesOperation.cs
- Done when: The operation record, schema constraints, validator (PSA3101–PSA3105, PSA3110, PSA3113) and applier exist in an explicitly registered module, sources resolve as specified, passwords are never accepted, and dry runs return the report.
- Tests: tests/PowerSharp.Import.Pdf.Tests/Operations/ImportPdfPagesOperationTests.cs uses the operation test kit.

#### T31.28.02 — importHtml and importHtmlSlides operations

- Status: done
- Estimate: M
- Depends on: T31.25.07, T38.03.08
- Spec: FR-IMP-470, FR-IMP-472, FR-IMP-476, FR-IMP-477
- Files: src/PowerSharp.Import.Html/Operations/HtmlImportOperationModule.cs, src/PowerSharp.Import.Html/Operations/ImportHtmlOperations.cs
- Done when: Both operations validate targets (PSA3803, PSA3804, PSA3806), sizes (PSA3110) and layouts (PSA3111) and equal the typed API results.
- Tests: tests/PowerSharp.Import.Html.Tests/Operations/ImportHtmlOperationTests.cs uses the operation test kit.

#### T31.28.03 — importWorkbookTable and importWorkbookChart operations

- Status: done
- Estimate: M
- Depends on: T31.27.07, T38.03.08
- Spec: FR-IMP-470, FR-IMP-473, FR-IMP-476, FR-IMP-477
- Files: src/PowerSharp/Spreadsheets/Operations/WorkbookImportOperationModule.cs, src/PowerSharp/Spreadsheets/Operations/ImportWorkbookOperations.cs
- Done when: Both operations validate sources, sheets, ranges, sizes and charts (PSA3103, PSA3106–PSA3109) with expected names in errors and equal the typed API results.
- Tests: tests/PowerSharp.Tests/Spreadsheets/Operations/ImportWorkbookOperationTests.cs uses the operation test kit.

#### T31.28.04 — refreshImported and mergeTextBoxes operations

- Status: done
- Estimate: M
- Depends on: T31.28.03, T31.20.07
- Spec: FR-IMP-474, FR-IMP-475
- Files: src/PowerSharp/Importing/Operations/RefreshImportedOperation.cs, src/PowerSharp/Importing/Operations/MergeTextBoxesOperation.cs
- Done when: Refresh validates provenance (PSA3114) and merging validates targets (PSA3112), merging in reading or given order with union bounds.
- Tests: tests/PowerSharp.Tests/Importing/Operations/RefreshAndMergeOperationTests.cs uses the operation test kit.

#### T31.28.05 — Source views and schemas

- Status: done
- Estimate: S
- Depends on: T31.06.06, T31.26.08, T38.10.01
- Spec: FR-IMP-478
- Files: schemas/agent/import/pdf-source-info.schema.json, schemas/agent/import/workbook-view.schema.json, src/PowerSharp.Import.Pdf/Api/PdfJsonContext.cs
- Done when: Both views have generated schemas, deterministic output and source text escaped per [38] §5.4.
- Tests: tests/PowerSharp.Import.Pdf.Tests/Api/SourceViewSchemaTests.cs validates outputs against the schemas and runs the injection strings of TR-AIX-003.

#### T31.28.06 — DeckView origin field

- Status: done
- Estimate: S
- Depends on: T31.01.02, T38.02.01
- Spec: FR-IMP-479
- Files: src/PowerSharp/Importing/ImportDeckViewContributor.cs
- Done when: A registered contributor adds `origin` at the `Full` level for tagged slides and shapes and nothing at other levels.
- Tests: tests/PowerSharp.Tests/Importing/ImportDeckViewContributorTests.cs snapshots `Full` and `Content` views.

#### T31.28.07 — Lint rules PSL3101–PSL3106

- Status: done
- Estimate: M
- Depends on: T31.28.04, T38.04.01, T38.04.08
- Spec: FR-IMP-480, TR-IMP-019
- Files: src/PowerSharp/Importing/Lint/ImportLintRules.cs
- Done when: The six rules run as core rules with configurable thresholds and the suggested operations of spec §12.5.
- Tests: tests/PowerSharp.Tests/Importing/Lint/ImportLintRuleTests.cs uses the lint fixture harness with positive, negative and fix-verification cases.

### S31.29 — Round-trip, visual and accuracy suites

- Status: todo
- Milestone: M6
- Priority: P1
- Depends on: S31.19, S31.27, T36.02.04, T36.02.06, T36.02.07, T36.02.09, S36.03, S36.04
- Spec: TR-IMP-005..008, TR-IMP-012..015, FR-IMP-005
- Story: As the project owner, I want measurable import quality on licensed corpora, so that fidelity regressions are caught and release claims are backed by data.
- Acceptance criteria:
  1. The round-trip, visual and accuracy gates of TR-IMP-006 to TR-IMP-008 run nightly with trend output.
  2. Imports are byte-identical across runs and Tier 1 RIDs.

#### T31.29.01 — PDF import corpus and ground truth

- Status: todo
- Estimate: M
- Depends on: T36.02.04, T36.02.06, T36.02.07, T36.02.09
- Spec: TR-IMP-007, TR-IMP-008
- Files: corpus/pdf/import/manifest.json, tools/CorpusTools/PdfGroundTruth.cs
- Done when: The licensed corpus categories of TR-IMP-007 are registered with reference renders from the chosen external renderer and text ground truth.
- Tests: tests/PowerSharp.Conformance/Import/CorpusManifestTests.cs checks licensing fields and file hashes.

#### T31.29.02 — PPTX to PDF to PPTX round trip

- Status: todo
- Estimate: M
- Depends on: T31.29.01, S27.01
- Spec: TR-IMP-006
- Files: tests/PowerSharp.Conformance/Import/PdfRoundTripTests.cs
- Done when: The PPTX corpus is exported to PDF and re-imported, gating character recovery, slide and picture counts and SSIM.
- Tests: The suite in the nightly conformance job.

#### T31.29.03 — Visual comparison of editable imports

- Status: todo
- Estimate: M
- Depends on: T31.29.01, S36.04
- Spec: TR-IMP-007
- Files: tests/PowerSharp.Import.Pdf.Tests/Visual/PdfEditableVisualTests.cs
- Done when: Editable imports render and compare with reference renders at the median SSIM gate, with per-category reports.
- Tests: The suite in the nightly visual job.

#### T31.29.04 — Text accuracy scorer

- Status: todo
- Estimate: M
- Depends on: T31.29.01
- Spec: TR-IMP-008
- Files: tests/PowerSharp.Conformance/Import/TextAccuracyTests.cs, tests/PowerSharp.Conformance/Import/TextAccuracyScorer.cs
- Done when: Character error rate, paragraph F1 and block reading order are computed against ground truth and gated.
- Tests: Scorer unit tests with synthetic cases plus the nightly corpus run.

#### T31.29.05 — Font fixture suite

- Status: todo
- Estimate: S
- Depends on: T31.29.01
- Spec: TR-IMP-005
- Files: tests/PowerSharp.Import.Pdf.Tests/Fonts/FontFixtureSuiteTests.cs
- Done when: Every font kind and mapping case of TR-IMP-005 is covered by a fixture with expected Unicode text.
- Tests: The suite itself.

#### T31.29.06 — HTML snapshots and Excel fixture suites

- Status: todo
- Estimate: M
- Depends on: T31.25.08
- Spec: TR-IMP-012, TR-IMP-013, TR-IMP-014
- Files: tests/PowerSharp.Import.Html.Tests/Snapshots/HtmlStyleSnapshotTests.cs, tests/PowerSharp.Tests/Spreadsheets/ExcelFixtureSuiteTests.cs
- Done when: Style-level DeckView snapshots exist for each supported element and property; Excel fixtures cover formats, styles and charts; a manual PowerPoint and Excel open check is recorded per release.
- Tests: The snapshot and fixture suites; the manual check log in docs/compat/import-open-checks.md.

#### T31.29.07 — Determinism across runs and RIDs

- Status: todo
- Estimate: S
- Depends on: T31.29.02
- Spec: TR-IMP-015, FR-IMP-005
- Files: tests/PowerSharp.Conformance/Import/ImportDeterminismTests.cs
- Done when: Each corpus source is imported twice per RID and the PPTX hashes are compared across Tier 1 legs.
- Tests: The suite in CI with cross-leg hash comparison.

### S31.30 — Performance, documentation and samples

- Status: todo
- Milestone: M7
- Priority: P2
- Depends on: S31.19, S31.27, T35.02.03, T35.02.05, T35.02.06, T35.02.07
- Spec: NFR-IMP-001..010, NFR-NFR-260, NFR-NFR-261
- Story: As a server developer, I want import budgets measured and documented with samples, so that I can size services and adopt the importers quickly.
- Acceptance criteria:
  1. Every NFR-IMP budget is measured in the benchmark suite with regression gates.
  2. Guides and compiling samples exist for PDF, HTML and Excel import.

#### T31.30.01 — PDF benchmarks

- Status: todo
- Estimate: S
- Depends on: T35.02.03, T35.02.05, T35.02.06, T35.02.07
- Spec: NFR-IMP-001, NFR-IMP-002, NFR-IMP-003
- Files: benchmarks/PowerSharp.Benchmarks/Import/PdfImportBenchmarks.cs
- Done when: Editable page, picture page and large-document open benchmarks report time and allocations against their budgets.
- Tests: Benchmark run in the nightly performance job.

#### T31.30.02 — Memory and parallel page interpretation

- Status: todo
- Estimate: M
- Depends on: T31.30.01
- Spec: NFR-IMP-004, NFR-IMP-005
- Files: src/PowerSharp.Import.Pdf/Api/ParallelPageInterpreter.cs, benchmarks/PowerSharp.Benchmarks/Import/PdfMemoryBenchmarks.cs
- Done when: Pages interpret in parallel up to the degree of parallelism with ordered slide creation, output equals sequential import, and peak memory stays within budget for 500 pages.
- Tests: tests/PowerSharp.Import.Pdf.Tests/Api/ParallelImportTests.cs compares outputs; the memory benchmark gates the budget.

#### T31.30.03 — HTML and workbook benchmarks

- Status: in-progress (HTML: an import of 100 KB takes 21.5 ms in the median and 13.1 ms at best on a busy computer, it was 59.5 and 43.5; the budget of 15 ms has to be measured on a quiet one)
- Estimate: S
- Depends on: T35.02.03, T35.02.05, T35.02.06, T35.02.07, T31.25.07
- Spec: NFR-IMP-006, NFR-IMP-007, NFR-IMP-008
- Files: benchmarks/PowerSharp.Benchmarks/Import/HtmlImportBenchmarks.cs, benchmarks/PowerSharp.Benchmarks/Import/WorkbookBenchmarks.cs
- Done when: HTML import, tokenizer throughput, workbook open and describe, table and chart import and number formatting are measured against budgets.
- Tests: Benchmark run in the nightly performance job.

#### T31.30.04 — AOT and cancellation checks

- Status: done
- Estimate: S
- Depends on: T02.04.03, T31.25.07
- Spec: NFR-IMP-009, NFR-IMP-010
- Files: tests/PowerSharp.Aot.Smoke/ImportSmoke.cs, tests/PowerSharp.Import.Pdf.Tests/Api/CancellationLatencyTests.cs
- Done when: The AOT smoke app imports a PDF, HTML and a workbook with zero AOT warnings, and cancellation latency is under 50 ms in the three importers.
- Tests: The AOT smoke job and the latency tests.

#### T31.30.05 — Import guides

- Status: done
- Estimate: S
- Depends on: T31.19.04, T31.25.07, T31.27.07
- Spec: NFR-NFR-260
- Files: docs/guides/import-pdf.md, docs/guides/import-html.md, docs/guides/import-excel.md
- Done when: Guides explain modes, options, limits, diagnostics and agent operations for each importer, with links to the spec.
- Tests: The docs build with link checking.

#### T31.30.06 — Samples

- Status: done
- Estimate: S
- Depends on: T31.30.05
- Spec: NFR-NFR-261
- Files: samples/Import/PdfToDeck/Program.cs, samples/Import/HtmlToSlides/Program.cs, samples/Import/ExcelReport/Program.cs
- Done when: Three samples compile in CI and produce decks from bundled sample inputs.
- Tests: The samples build and run in CI with output hash checks.

#### T31.30.07 — Code catalog entries

- Status: todo
- Estimate: XS
- Depends on: T31.01.03, T31.28.07
- Spec: FR-IMP-505, FR-AIX-091
- Files: docs/agents/codes/PS31xx.md, docs/agents/codes/PSA31xx.md, docs/agents/codes/PSL31xx.md
- Done when: Every PS31xx, PSA31xx and PSL31xx code has a catalog entry with remediation text, and the catalog completeness test passes.
- Tests: The catalog completeness test of E38.

