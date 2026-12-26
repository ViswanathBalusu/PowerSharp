# E06 — Packaging: OPC, ZIP, CFB, MCE

- Status: todo
- Milestones: M0, M1, M2
- Priority: P0
- Spec: [06-packaging.md](../spec/06-packaging.md)
- Depends on: E04, E05, E36
- Goal: Every format reader and writer sits on a safe, deterministic packaging layer: ZIP and compound files read defensively and written byte-identically, OPC parts, content types and relationships handled per ECMA-376-2:2021, markup compatibility processed and preserved per ECMA-376-3, Strict and Transitional mapped to one model, and every input format detected from its content.

## Scope

ZIP pre-scan, reading on `ZipArchive`, deterministic writing and recovery; OPC part names, content types, relationships, the package model and save pipeline, core properties, thumbnails and signature structure; MCE reading and writing with the understood-namespace table; Strict and Transitional mapping; CFB read and write; flat OPC; format detection and media sniffing; safe XML factories; package inspection; write options; the AI surface; round-trip, interoperability, fuzzing, performance and documentation. PresentationML part semantics are E21; ODF manifests E23; encryption and signing E32; PPT records E22.

## Exit criteria

1. Every M0 and M1 requirement of chapter 06 is implemented with ≥ 90% line coverage of `PowerSharp.Packaging`.
2. The package round-trip of the M1 corpus and the Strict comparison pass (TR-PKG-009, TR-PKG-010).
3. ZIP differential tests and all packaging fuzz targets run nightly without unexplained findings.
4. Written packages pass `ZipArchive`, `unzip -t` and PowerPoint checks and are byte-identical across Tier 1 RIDs.
5. CFB read and write pass the independent-reader tests.

## Stories

### S06.01 — ZIP container on ZipArchive

- Status: todo
- Milestone: M0
- Priority: P0
- Depends on: S05.02, S05.03
- Spec: FR-PKG-001..067, SR-PKG-012, SR-PKG-013
- Story: As a format implementer, I want a ZIP layer that reads any real-world archive safely and writes byte-identical archives, so that OPC and ODF packages are robust against corruption and attacks and saved files are deterministic.
- Acceptance criteria:
  1. The pre-scan reads end records, Zip64 records and the central directory, and rejects inconsistent, overlapping and oversized structures with the specified codes.
  2. Entries read through `ZipArchive` with CRC verification and size and ratio monitoring; raw entries are available for verbatim copy.
  3. The deterministic writer supports every `Zip64Mode`, levels 0 to 9, buffered and streaming modes and raw copy, and produces identical bytes on all Tier 1 RIDs.

#### T06.01.01 — End records and Zip64 locator

- Status: done
- Estimate: M
- Depends on: T05.03.04, T36.21.01
- Spec: FR-PKG-001, FR-PKG-002, FR-PKG-008, FR-PKG-030, FR-PKG-039
- Files: src/PowerSharp.Packaging/Zip/ZipEndRecords.cs, src/PowerSharp.Packaging/Zip/ZipSignatures.cs
- Done when: The backward scan finds the end record over at most 65,557 bytes with the comment-length check, reads the Zip64 locator and end record when markers or the locator require it, validates offsets, sizes and counts against the source length, and rejects multi-disk archives (PS0605).
- Tests: tests/PowerSharp.Packaging.Tests/Zip/ZipEndRecordTests.cs with builder-made archives: comments containing a fake signature, Zip64 with 70,000 entries, a directory offset past the end, an entry count that cannot fit, and a split archive.

#### T06.01.02 — Central directory parsing and name decoding

- Status: done
- Estimate: M
- Depends on: T06.01.01
- Spec: FR-PKG-003, FR-PKG-004, FR-PKG-016, FR-PKG-017, FR-PKG-031
- Files: src/PowerSharp.Packaging/Zip/ZipDirectory.cs, src/PowerSharp.Packaging/Zip/ZipEntryInfo.cs, src/PowerSharp.Packaging/Zip/ZipNameDecoder.cs
- Done when: Every central directory header is parsed into `ZipEntryInfo` with Zip64 extra-field values, `MaxPackageEntries` is checked first, names decode as UTF-8 (bit 11 or a valid 0x7075 field) or code page 437 with PS0602, and comments are skipped.
- Tests: tests/PowerSharp.Packaging.Tests/Zip/CentralDirectoryTests.cs (Zip64 extra field with partial fields, Unicode Path field with a bad CRC ignored, CP437 names, entry-count limit).

#### T06.01.03 — Local headers, overlap detection and entry validity

- Status: done
- Estimate: M
- Depends on: T06.01.02
- Spec: FR-PKG-005..007, FR-PKG-013, FR-PKG-032..035, FR-PKG-038
- Files: src/PowerSharp.Packaging/Zip/ZipLocalHeaders.cs, src/PowerSharp.Packaging/Zip/ZipOverlapDetector.cs, src/PowerSharp.Packaging/Zip/ZipEntryValidity.cs
- Done when: Local headers are read once each in offset order, data offsets come from local lengths, the overlap algorithm of spec 06 §6.2 marks overlapping entries unreadable (PS0611), out-of-range data is unreadable (PS0610), encrypted and unsupported-method entries are unreadable (PS0604, PS0603), and data descriptors are recognized.
- Tests: tests/PowerSharp.Packaging.Tests/Zip/ZipValidityTests.cs with an overlapping-entry bomb, an entry overlapping the central directory, an encrypted entry, a BZIP2 entry and descriptor variants (signed, unsigned, 64-bit).

#### T06.01.04 — Entry reading with monitoring and CRC

- Status: done
- Estimate: M
- Depends on: T06.01.03, T05.02.05
- Spec: FR-PKG-009..013, FR-PKG-015
- Files: src/PowerSharp.Packaging/Zip/ZipReader.cs, src/PowerSharp.Packaging/Zip/Crc32VerifyingStream.cs, src/PowerSharp.Packaging/Zip/RawDeflateEntryStream.cs
- Done when: `OpenEntry` decompresses through `ZipArchive` (mapped by index) or, when `ZipArchive` rejects the archive, through `DeflateStream` over the raw range; streams pass through `DecompressionMonitorStream` and a CRC-verifying wrapper (PS0606, strict failure), report size mismatches (PS0607), and support concurrent entry streams over independent source views.
- Tests: tests/PowerSharp.Packaging.Tests/Zip/ZipReaderTests.cs (CRC flip, size lie both ways, ratio bomb, Deflate64 entry, eight threads reading different entries).

#### T06.01.05 — Raw entry access

- Status: done
- Estimate: S
- Depends on: T06.01.03
- Spec: FR-PKG-014
- Files: src/PowerSharp.Packaging/Zip/RawZipEntry.cs
- Done when: `OpenRawEntry` returns a bounded stream over the compressed bytes with method, CRC, sizes and a flag telling whether the CRC was already verified.
- Tests: tests/PowerSharp.Packaging.Tests/Zip/RawEntryTests.cs comparing raw bytes with the builder's input for stored and deflated entries.

#### T06.01.06 — Deterministic ZIP writer: buffered mode and Zip64

- Status: done
- Estimate: L
- Depends on: T06.01.02, T01.07.02
- Spec: FR-PKG-050..055, FR-PKG-057..059, FR-PKG-062, FR-PKG-065, FR-PKG-066, SR-PKG-012, SR-PKG-013
- Files: src/PowerSharp.Packaging/Zip/DeterministicZipWriter.cs, src/PowerSharp.Packaging/Zip/ZipWriteOptions.cs, src/PowerSharp.Packaging/Zip/ZipRecordWriter.cs
- Done when: Entries are compressed into blob-store temporary storage with `ZLibCompressionOptions` levels, then written with final CRC and sizes; headers follow SR-PKG-012 with fixed versions, flags, timestamp and attributes; Zip64 fields and end records follow the three modes (PS0620 for `Never`); duplicate names are rejected; progress and checkpoints per entry and 64 KiB.
- Tests: tests/PowerSharp.Packaging.Tests/Zip/ZipWriterTests.cs reads back with `ZipArchive` and with the pre-scan, checks header bytes against expected fields, Zip64 `Always` on a small archive, `Never` failure on a 70,000-entry archive, and a golden SHA-256 for a fixed input set.

#### T06.01.07 — Streaming mode, incompressible content and empty entries

- Status: done
- Estimate: M
- Depends on: T06.01.06
- Spec: FR-PKG-056, FR-PKG-057, FR-PKG-060, FR-PKG-064
- Files: src/PowerSharp.Packaging/Zip/DeterministicZipWriter.Streaming.cs, src/PowerSharp.Packaging/Zip/IncompressibleContent.cs
- Done when: Streaming mode writes bit 3 and signed data descriptors (64-bit when needed) without seeking; incompressible content types and signatures are stored under the `Store` policy; empty entries are stored; an ODF `mimetype` first entry can be written stored without extra fields.
- Tests: tests/PowerSharp.Packaging.Tests/Zip/ZipStreamingTests.cs writes to a non-seekable stream wrapper and verifies with `ZipArchive` and `unzip -t` (Linux leg), and asserts the stored method for JPEG and MP4 content.

#### T06.01.08 — Verbatim raw copy and cross-RID determinism

- Status: done
- Estimate: M
- Depends on: T06.01.05, T06.01.07
- Spec: FR-PKG-061, FR-PKG-063, FR-PKG-067
- Files: src/PowerSharp.Packaging/Zip/DeterministicZipWriter.RawCopy.cs, src/PowerSharp.Packaging/PublicAPI.Unshipped.txt, tests/PowerSharp.Packaging.Tests/Zip/Determinism/zip-golden.sha256
- Done when: `CopyRawEntry` (public, `[EditorBrowsable(Advanced)]`) copies an entry opened with `ZipReader.OpenRawEntry` from another archive, writing its compressed data with method, CRC and sizes unchanged after a single CRC verification of unverified entries and adding Zip64 fields only when the destination offset needs them; a CI test writes a fixed archive set on every Tier 1 RID and compares hashes with the golden file.
- Tests: tests/PowerSharp.Packaging.Tests/Zip/RawCopyTests.cs (copied entries byte-equal to the source, corrupted source CRC detected) and tests/PowerSharp.Packaging.Tests/Zip/Determinism/ZipDeterminismTests.cs.

#### T06.01.09 — Package limits before allocation

- Status: done
- Estimate: S
- Depends on: T06.01.04
- Spec: FR-PKG-520..522, FR-PKG-527
- Files: src/PowerSharp.Packaging/Zip/ZipLimitChecks.cs, src/PowerSharp.Packaging/Zip/ZipReader.cs
- Done when: `MaxInputBytes` is checked against the source length (or the spooled length of a non-seekable source) before the pre-scan reads anything, `MaxPackageEntries` before any per-entry allocation (the ZIP side of FR-PKG-521; the CFB directory and flat OPC sides are covered by S06.04 and T06.05.01), and `MaxEntryUncompressedBytes`, `MaxTotalUncompressedBytes` and `MaxCompressionRatio` on decompressed output through `DecompressionMonitorStream`; every failure names the entry in the exception location and leaves the process and the caches usable.
- Tests: tests/PowerSharp.Packaging.Tests/Zip/PackageLimitsTests.cs with builder-made hostile archives under the `Untrusted` preset: input over the limit, an end record that declares more entries than the limit, a bomb over the ratio, an entry over its size limit and a total over its limit, each asserting the limit ID, the entry name and that a following load succeeds.

#### T06.01.10 — Entry names never reach the file system

- Status: done
- Estimate: S
- Depends on: T06.01.03
- Spec: FR-PKG-036, NFR-NFR-172
- Files: tests/PowerSharp.Packaging.Tests/Zip/EntryNameSafetyTests.cs
- Done when: No public member of `PowerSharp.Packaging` creates, opens or writes a file or directory from an entry name or a part name, and an extraction helper, if one is ever added, is required by the test to map names through `PartName` and to reject results outside the target directory.
- Tests: tests/PowerSharp.Packaging.Tests/Zip/EntryNameSafetyTests.cs reflects over the public surface of the assembly for file-system-writing members and feeds hostile names (`../x`, absolute and drive paths, backslashes, NUL, reserved device names) through the entry-validity check of T06.01.03, asserting that they are ignored with PS0613 and never reach a path API.

### S06.02 — OPC part names, content types and relationships

- Status: todo
- Milestone: M0
- Priority: P0
- Depends on: S06.01, S04.05
- Spec: FR-PKG-100..163, FR-PKG-200..209, SR-PKG-001..009
- Story: As a format implementer, I want OPC part names, content types, relationships, core properties, thumbnails and signature parts handled exactly as ECMA-376-2:2021 specifies, so that every package resolves the same way as in Office and round-trips faithfully.
- Acceptance criteria:
  1. `PartName` enforces the syntax, canonical form, equivalence and ZIP mapping rules.
  2. Content types and relationships parse leniently with the specified diagnostics and write deterministically in PowerPoint's style.
  3. Core properties, thumbnails and signature-origin parts are located, read and written as specified.

#### T06.02.01 — PartName syntax and canonical form

- Status: done
- Estimate: M
- Depends on: T01.01.03
- Spec: FR-PKG-100..103, FR-PKG-110
- Files: src/PowerSharp.Packaging/Opc/PartName.cs, src/PowerSharp.Packaging/Opc/PartNameError.cs
- Done when: `Parse` and `TryParse` enforce every syntax rule, produce the canonical form (UTF-8 percent-encoding of non-ASCII, uppercase hex), and equality and hashing are ASCII case-insensitive on the canonical form without allocation for ASCII names.
- Tests: tests/PowerSharp.Packaging.Tests/Opc/PartNameTests.cs with a table of at least 60 valid and invalid names (each rule), equivalence pairs differing in case and hex-digit case, and non-ASCII names.

#### T06.02.02 — ZIP item mapping and relationships-part names

- Status: done
- Estimate: S
- Depends on: T06.02.01, T06.01.02
- Spec: FR-PKG-034, FR-PKG-035, FR-PKG-104..107
- Files: src/PowerSharp.Packaging/Opc/PartName.Zip.cs, src/PowerSharp.Packaging/Opc/PartName.Relationships.cs
- Done when: Item names map to part names and back, `[Content_Types].xml` and folder items are recognized, invalid names and prefix conflicts are reported (PS0613, PS0621), duplicates keep the first (PS0612), and relationships-part names are computed in both directions.
- Tests: tests/PowerSharp.Packaging.Tests/Opc/PartNameMappingTests.cs (folder entries, `a.xml` versus `a.xml/b.xml`, `/_rels/.rels`, a part under `_rels` that is not a relationships part).

#### T06.02.03 — Relative references

- Status: done
- Estimate: S
- Depends on: T06.02.01
- Spec: FR-PKG-108, FR-PKG-109, FR-PKG-162
- Files: src/PowerSharp.Packaging/Opc/PartName.Resolve.cs
- Done when: `TryResolve` applies RFC 3986 §5.2 against the source part with fragment separation and validates the result; `MakeRelative` returns the shortest "../" form deterministically.
- Tests: tests/PowerSharp.Packaging.Tests/Opc/RelativeReferenceTests.cs (sibling, parent, root-relative, "../../" beyond root rejected, percent-encoded segments, fragments, round-trip `TryResolve(MakeRelative(x)) == x` for 1,000 random pairs).

#### T06.02.04 — Content-types stream reader and inference

- Status: done
- Estimate: M
- Depends on: T06.02.02, T06.06.06
- Spec: FR-PKG-130..136, FR-PKG-139, SR-PKG-001
- Files: src/PowerSharp.Packaging/Opc/ContentType.cs, src/PowerSharp.Packaging/Opc/ContentTypeMap.cs, src/PowerSharp.Packaging/Opc/ContentTypesReader.cs, src/PowerSharp.Packaging/Opc/ConventionalContentTypes.cs
- Done when: The reader builds `ContentTypeMap` with media-type parsing, applies override-then-default lookup, reports PS0623 to PS0627, infers missing types with the sniffer and the §6.5 table, and handles a missing stream per FR-PKG-136.
- Tests: tests/PowerSharp.Packaging.Tests/Opc/ContentTypesReaderTests.cs (case-insensitive extensions, parameters, duplicates, overrides for missing parts, a part with no type, a package without the stream).

#### T06.02.05 — Content-types stream writer

- Status: done
- Estimate: S
- Depends on: T06.02.04, T06.06.07
- Spec: FR-PKG-137, FR-PKG-138, SR-PKG-002, SR-PKG-003
- Files: src/PowerSharp.Packaging/Opc/ContentTypesWriter.cs
- Done when: The writer emits `Default` entries for `rels`, `xml` and every extension whose parts all use the conventional type, sorted by extension, then `Override` entries sorted by canonical part name, writing unchanged content types as read.
- Tests: tests/PowerSharp.Packaging.Tests/Opc/ContentTypesWriterTests.cs compares output with golden XML for mixed-extension packages.

#### T06.02.06 — Relationships parts reader and writer

- Status: done
- Estimate: M
- Depends on: T06.02.03, T06.06.06, T06.06.07
- Spec: FR-PKG-150..161, FR-PKG-163, SR-PKG-004, SR-PKG-005
- Files: src/PowerSharp.Packaging/Opc/Relationship.cs, src/PowerSharp.Packaging/Opc/RelationshipCollection.cs, src/PowerSharp.Packaging/Opc/RelationshipsReader.cs, src/PowerSharp.Packaging/Opc/RelationshipsWriter.cs
- Done when: Relationships parse with ID, target-mode and target validation (PS0630 to PS0636), dangling and external targets are kept, `NextId` follows FR-PKG-159, `MaxRelationshipsPerPart` is enforced, and the writer emits relationships in order with fixed attribute order and unchanged targets as read.
- Tests: tests/PowerSharp.Packaging.Tests/Opc/RelationshipsTests.cs (duplicate IDs, `TargetMode="external"` lowercase, dangling target, wrong namespace, ID allocation after `rId7` and `rIdFoo`, golden output).

#### T06.02.07 — Core properties codec

- Status: done
- Estimate: M
- Depends on: T06.02.06, T04.05.07
- Spec: FR-PKG-200..205, SR-PKG-006, SR-PKG-007
- Files: src/PowerSharp.Packaging/Opc/CorePropertiesData.cs, src/PowerSharp.Packaging/Opc/CorePropertiesCodec.cs
- Done when: The codec locates the part (normative and legacy relationship types), reads the 15 elements in any order with W3CDTF dates and `xml:lang`, keeps unknown elements, ignores MCE and DTDs with PS0640, and writes in the fixed order with `xsi:type="dcterms:W3CDTF"` and values unchanged unless modified.
- Tests: tests/PowerSharp.Packaging.Tests/Opc/CorePropertiesTests.cs (each element, date precisions kept, unknown element preserved, reordered input, legacy relationship type, golden output).

#### T06.02.08 — Thumbnail and digital-signature structure

- Status: done
- Estimate: S
- Depends on: T06.02.06
- Spec: FR-PKG-206..209, SR-PKG-008, SR-PKG-009
- Files: src/PowerSharp.Packaging/Opc/PackageThumbnail.cs, src/PowerSharp.Packaging/Opc/PackageSignatureInfo.cs
- Done when: The thumbnail part is found, read and replaceable (created at `/docProps/thumbnail.jpeg` when absent); the signature origin, signature and certificate parts are recognized into `PackageSignatureInfo` with the signed part list, and a hook reports to chapter 32's policy when signed content changes.
- Tests: tests/PowerSharp.Packaging.Tests/Opc/ThumbnailSignatureTests.cs with a builder-made signed package (structure only) and a package without a thumbnail.

#### T06.02.09 — Sniffer use for missing and contradicting content types

- Status: done
- Milestone: M1
- Estimate: S
- Depends on: T06.02.04, T06.06.05
- Spec: FR-PKG-422, FR-PKG-132
- Files: src/PowerSharp.Packaging/Opc/ContentTypeSniffing.cs, src/PowerSharp.Packaging/Opc/ContentTypes.cs
- Done when: A part without a declared content type gets one inferred from the media sniffer, then from the extension table (PS0623), and a part whose declared content type contradicts its signature is reported with PS0681; the declared type is never changed and readers still parse by their own validation.
- Tests: tests/PowerSharp.Packaging.Tests/Opc/ContentTypeSniffingTests.cs with a PNG part declared as `image/jpeg`, a part with no type and no known extension, a part whose bytes the sniffer does not know (no PS0681), and an assertion that saving writes the declared type unchanged.

### S06.03 — Markup compatibility processing and Strict/Transitional mapping

- Status: todo
- Milestone: M1
- Priority: P0
- Depends on: S06.06, S01.05
- Spec: FR-PKG-230..285, FR-PKG-300..303, FR-PKG-306, FR-PKG-308, SR-PKG-010
- Story: As a format implementer, I want markup compatibility handled once for every XML reader, with all ignored and alternate content preserved, and Strict packages read through the same readers, so that newer Office content round-trips and Strict files open like Transitional ones.
- Acceptance criteria:
  1. The MCE reader implements Ignorable, ProcessContent, MustUnderstand and AlternateContent and passes the ECMA-376-3 examples.
  2. Ignored content and `mc:AlternateContent` blocks reach the preservation framework with their positions and are re-emitted on write.
  3. Strict packages are detected and normalized to Transitional namespaces and relationship types.

#### T06.03.01 — MCE attributes and context stack

- Status: done
- Estimate: M
- Depends on: T06.06.06
- Spec: FR-PKG-230, FR-PKG-231, FR-PKG-240, FR-PKG-242, FR-PKG-244
- Files: src/PowerSharp.Packaging/Mce/MceXmlReader.cs, src/PowerSharp.Packaging/Mce/MceContextStack.cs, src/PowerSharp.Packaging/Mce/McePartContext.cs, src/PowerSharp.Packaging/Mce/MceNamespace.cs
- Done when: The reader wrapper maintains per-element contexts with inherited ignorable and process-content sets, resolves prefixes in scope (PS0650), records part-level MCE values in `McePartContext`, carries `xml:lang` and `xml:space`, and counts depth against `MaxXmlDepth`.
- Tests: tests/PowerSharp.Packaging.Tests/Mce/MceContextTests.cs (inheritance across levels, prefix redefinition in a child, undeclared prefix, depth limit).

#### T06.03.02 — Ignorable and ProcessContent

- Status: done
- Estimate: M
- Depends on: T06.03.01
- Spec: FR-PKG-232, FR-PKG-233, FR-PKG-243
- Files: src/PowerSharp.Packaging/Mce/MceXmlReader.Ignorable.cs
- Done when: Ignorable non-understood elements and attributes are removed from the processed view and reported to the sink with their child index; elements named by `mc:ProcessContent` (qualified names and `prefix:*`) are unwrapped with their children lifted.
- Tests: tests/PowerSharp.Packaging.Tests/Mce/IgnorableTests.cs with the ECMA-376-3 examples and nested ProcessContent wrappers.

#### T06.03.03 — AlternateContent selection

- Status: done
- Estimate: M
- Depends on: T06.03.02
- Spec: FR-PKG-235, FR-PKG-237, FR-PKG-238
- Files: src/PowerSharp.Packaging/Mce/MceXmlReader.AlternateContent.cs
- Done when: The first `mc:Choice` whose `Requires` prefixes are all understood is selected, else `mc:Fallback`, else nothing; malformed blocks are reported (PS0652); nested blocks inside a selected branch are processed in the branch's scope.
- Tests: tests/PowerSharp.Packaging.Tests/Mce/AlternateContentTests.cs (multiple choices, multi-prefix `Requires`, missing fallback, fallback first, nested blocks).

#### T06.03.04 — MustUnderstand and unknown namespaces

- Status: done
- Estimate: S
- Depends on: T06.03.02
- Spec: FR-PKG-234, FR-PKG-239
- Files: src/PowerSharp.Packaging/Mce/MceOptions.cs, src/PowerSharp.Packaging/Mce/MceXmlReader.Unknown.cs
- Done when: `mc:MustUnderstand` with a non-understood namespace fails with `UnsupportedFormatException` and PS0651 unless recovery treats it as ignorable; non-ignorable unknown content follows `NonIgnorableUnknownPolicy` (PS0653).
- Tests: tests/PowerSharp.Packaging.Tests/Mce/MustUnderstandTests.cs for both policies and the recovery flag.

#### T06.03.05 — Preservation records

- Status: done
- Estimate: M
- Depends on: T06.03.03, T01.05.01
- Spec: FR-PKG-236, FR-PKG-240, FR-PKG-241
- Files: src/PowerSharp.Packaging/Mce/IMcePreservationSink.cs, src/PowerSharp.Packaging/Mce/AlternateContentRecord.cs, src/PowerSharp/Formats/Pptx/McePreservationAdapter.cs
- Done when: Ignored elements, attributes, ProcessContent wrappers and whole `mc:AlternateContent` blocks (raw XML with required namespace declarations and the selected index) are delivered to the sink, and an adapter in the core assembly turns them into `PreservedContent` payloads with MCE context anchored to the current model node.
- Tests: tests/PowerSharp.Packaging.Tests/Mce/PreservationSinkTests.cs (positions and namespace declarations of captured payloads) and tests/PowerSharp.Tests/Formats/Pptx/McePreservationAdapterTests.cs.

#### T06.03.06 — Understood-namespace table

- Status: done
- Estimate: S
- Depends on: T06.03.01
- Spec: FR-PKG-260..263
- Files: eng/data/understood-namespaces.json, tools/CodeGen/UnderstoodNamespaces.cs, src/PowerSharp.Packaging/Mce/UnderstoodNamespaces.g.cs, src/PowerSharp.Packaging/Mce/UnderstoodNamespaces.cs
- Done when: The JSON source lists each namespace with prefix, owning chapter and enabling milestone (spec 06 §6.8); the generator emits the default set for the current milestone flags; `With` and `Without` create custom sets.
- Tests: tests/PowerSharp.Packaging.Tests/Mce/UnderstoodNamespacesTests.cs and a generator golden test.

#### T06.03.07 — MCE-aware writing

- Status: done
- Estimate: M
- Depends on: T06.03.05, T06.06.07
- Spec: FR-PKG-280..285
- Files: src/PowerSharp.Packaging/Mce/MceWriter.cs, src/PowerSharp.Packaging/Mce/AlternateContentWritePolicy.cs
- Done when: Writers can declare `mc` and emit `mc:Ignorable` with ordered prefixes, re-emit unchanged `AlternateContentRecord`s verbatim, apply the regenerate, keep or drop policies for edited branches (PS0654), and wrap new extension content in `mc:AlternateContent` or under `mc:Ignorable`.
- Tests: tests/PowerSharp.Packaging.Tests/Mce/MceWriterTests.cs (unchanged block byte-identical, edited choice with kept fallback, edited fallback dropping choices, prefix order).

#### T06.03.08 — Strict namespaces and conformance detection

- Status: done
- Estimate: M
- Depends on: T06.03.01
- Spec: FR-PKG-300..303, FR-PKG-306, FR-PKG-308
- Files: src/PowerSharp.Packaging/Namespaces/OoxmlNamespaces.cs, src/PowerSharp.Packaging/Namespaces/NamespaceNormalizingReader.cs, src/PowerSharp.Packaging/Namespaces/ConformanceDetector.cs
- Done when: The table of spec 06 §6.9 maps Strict URIs and relationship types to Transitional ones in a reader wrapper and in relationship parsing; detection uses the main part's root namespace or `conformance="strict"`; the detected class selects the value syntax passed to chapter 04's codecs.
- Tests: tests/PowerSharp.Packaging.Tests/Namespaces/StrictMappingTests.cs (every table row, mixed Strict and Transitional parts, 1st-edition package classified Transitional), with the table verified against the Strict XSD target namespaces.

### S06.04 — Compound File Binary read and write

- Status: todo
- Milestone: M0
- Priority: P0
- Depends on: S05.02, S05.03
- Spec: FR-PKG-330..367, SR-PKG-014, SR-PKG-015
- Story: As an implementer of PPT, OLE, VBA and encryption support, I want a compound-file reader and writer that tolerate real-world damage and write deterministic files, so that every binary format builds on one tested container.
- Acceptance criteria:
  1. Version 3 and 4 files read with FAT, DIFAT, mini FAT and directory validation, cycle detection and limits.
  2. The writer produces deterministic, [MS-CFB]-valid files that an independent reader accepts.
  3. Unchanged files rewrite with every storage, stream and metadata preserved.

#### T06.04.01 — Header and sector access

- Status: done
- Estimate: S
- Depends on: T05.03.04, T36.21.01
- Spec: FR-PKG-330, FR-PKG-339
- Files: src/PowerSharp.Packaging/Cfb/CfbHeader.cs, src/PowerSharp.Packaging/Cfb/CfbSectorReader.cs, src/PowerSharp.Packaging/Cfb/CfbConstants.cs
- Done when: The header is parsed and validated (hard failures versus PS0670 deviations), sector offsets are computed for both versions, and a file ending inside a sector reads as zero-padded (PS0675).
- Tests: tests/PowerSharp.Packaging.Tests/Cfb/CfbHeaderTests.cs (bad signature, version 4 with shift 9, non-standard cutoff, truncated last sector).

#### T06.04.02 — FAT, DIFAT and chain walking

- Status: done
- Estimate: M
- Depends on: T06.04.01
- Spec: FR-PKG-331, FR-PKG-332, FR-PKG-525
- Files: src/PowerSharp.Packaging/Cfb/CfbFat.cs, src/PowerSharp.Packaging/Cfb/CfbChainWalker.cs
- Done when: The FAT is assembled from header and chained DIFAT sectors with loop detection, and chain walking uses a visited bitmap bounded by the sector count, failing on loops, out-of-range sectors and special sectors (PS0671).
- Tests: tests/PowerSharp.Packaging.Tests/Cfb/CfbChainTests.cs (DIFAT beyond 109 entries, DIFAT loop, FAT chain loop, chain into FATSECT).

#### T06.04.03 — Directory entries and tree traversal

- Status: done
- Estimate: M
- Depends on: T06.04.02
- Spec: FR-PKG-333..336, FR-PKG-341
- Files: src/PowerSharp.Packaging/Cfb/CfbDirectoryEntry.cs, src/PowerSharp.Packaging/Cfb/CfbDirectoryReader.cs, src/PowerSharp.Packaging/Cfb/CfbNameComparer.cs
- Done when: Entries parse with all fields (upper size bits ignored for version 3), the tree is traversed with cycle detection and `MaxCfbDirectoryEntries`, unreachable entries are reported (PS0672), duplicates keep the first (PS0673), entries are ordered by the comparison of spec 06 §6.11 using generated Unicode 17.0 simple uppercase data, and names keep control characters.
- Tests: tests/PowerSharp.Packaging.Tests/Cfb/CfbDirectoryTests.cs (red-black violations accepted, sibling cycle, unreachable entry, "\u0005SummaryInformation", comparison of names differing in length and case).

#### T06.04.04 — Stream reading

- Status: done
- Estimate: M
- Depends on: T06.04.03, T01.07.02
- Spec: FR-PKG-337, FR-PKG-338, FR-PKG-340, FR-PKG-342
- Files: src/PowerSharp.Packaging/Cfb/CfbStreamReader.cs, src/PowerSharp.Packaging/Cfb/CfbMiniStream.cs
- Done when: Streams below the cutoff read through the mini FAT and mini stream, others through regular sectors, lazily via blob sources; short chains are reported (PS0674) and long chains cut; `MaxCfbStreamBytes` applies; range-lock and user-defined sectors are ignored.
- Tests: tests/PowerSharp.Packaging.Tests/Cfb/CfbStreamTests.cs (4,095- and 4,096-byte streams, short chain, version 4 file, a stream over the limit).

#### T06.04.05 — Storage API

- Status: done
- Estimate: S
- Depends on: T06.04.04
- Spec: FR-PKG-341, FR-PKG-364
- Files: src/PowerSharp.Packaging/Cfb/CompoundFile.cs, src/PowerSharp.Packaging/Cfb/CfbStorage.cs, src/PowerSharp.Packaging/Cfb/CfbStreamEntry.cs, src/PowerSharp.Packaging/Cfb/CfbEntry.cs
- Done when: `CompoundFile.Open` and `Create`, storage navigation, stream open, add, remove and content replacement work, with name validation on add (length 1 to 31, forbidden characters, uniqueness under the CFB comparison).
- Tests: tests/PowerSharp.Packaging.Tests/Cfb/CfbStorageApiTests.cs.

#### T06.04.06 — Deterministic writer layout

- Status: done
- Estimate: L
- Depends on: T06.04.05
- Spec: FR-PKG-360, FR-PKG-361, FR-PKG-363, FR-PKG-365, FR-PKG-366, SR-PKG-014, SR-PKG-015
- Files: src/PowerSharp.Packaging/Cfb/CfbWriter.cs, src/PowerSharp.Packaging/Cfb/CfbLayout.cs
- Done when: The writer computes the layout of spec 06 FR-PKG-361 (header, FAT, DIFAT, directory, mini FAT, mini stream, streams), writes headers and entries per SR-PKG-014 and SR-PKG-015, streams content from blobs, switches to version 4 above the version 3 limit (PS0676), and produces identical bytes for identical input.
- Tests: tests/PowerSharp.Packaging.Tests/Cfb/CfbWriterTests.cs reads output back with the PowerSharp reader and with the independent reference reader in the test project, and compares a golden SHA-256.

#### T06.04.07 — Red-black directory tree

- Status: done
- Estimate: S
- Depends on: T06.04.03
- Spec: FR-PKG-362
- Files: src/PowerSharp.Packaging/Cfb/CfbTreeBuilder.cs
- Done when: Sorted siblings are linked as a balanced binary search tree with a deterministic valid red-black coloring (black height equal on all paths, no red parent of a red child).
- Tests: tests/PowerSharp.Packaging.Tests/Cfb/CfbTreeBuilderTests.cs checks the red-black invariants and determinism for 0 to 1,000 siblings.

#### T06.04.08 — Rewrite fidelity and independent reader

- Status: done
- Estimate: M
- Depends on: T06.04.06, T06.04.07
- Spec: FR-PKG-367, TR-PKG-011
- Files: tests/PowerSharp.Packaging.Tests/Cfb/ReferenceCfbReader.cs, tests/PowerSharp.Packaging.Tests/Cfb/CfbRewriteTests.cs
- Done when: An independent minimal CFB reader written in the test project (from [MS-CFB], sharing no code with the library) reads written files; opening and saving corpus compound files without changes keeps every storage, stream, CLSID, state bit and time.
- Tests: The rewrite test over every CFB file in the corpus (PPT, OLE objects, `vbaProject.bin`, encrypted packages).

### S06.05 — Flat OPC XML packages

- Status: todo
- Milestone: M1
- Priority: P1
- Depends on: S06.02, S06.09, S04.05
- Spec: FR-PKG-380..387, SR-PKG-011, SR-PKG-016
- Story: As a user of PowerPoint's single-file XML format, I want flat OPC files to load and save like PPTX, so that XML-based pipelines can process presentations.
- Acceptance criteria:
  1. PowerPoint-written flat XML files load into the same package model as their PPTX form.
  2. Saved flat XML files open in PowerPoint and round-trip without semantic differences.

#### T06.05.01 — Flat OPC reader

- Status: done
- Estimate: M
- Depends on: T06.02.06, T04.05.07
- Spec: FR-PKG-380..383, FR-PKG-386, FR-PKG-387
- Files: src/PowerSharp.Packaging/FlatOpc/FlatOpcReader.cs
- Done when: `pkg:part` elements become `OpcPart`s with names, content types and relationships; `pkg:xmlData` children are serialized with in-scope namespaces; `pkg:binaryData` streams through the base64 decoder into blobs; duplicates and limits are handled.
- Tests: tests/PowerSharp.Packaging.Tests/FlatOpc/FlatOpcReaderTests.cs with builder-made and PowerPoint-saved flat files.

#### T06.05.02 — Flat OPC writer

- Status: done
- Estimate: M
- Depends on: T06.05.01, T06.09.03
- Spec: FR-PKG-384, FR-PKG-385, SR-PKG-011, SR-PKG-016
- Files: src/PowerSharp.Packaging/FlatOpc/FlatOpcWriter.cs
- Done when: The writer emits the declaration, the `mso-application` instruction and `pkg:package` with parts in the ZIP order, XML parts as `pkg:xmlData` without declarations, binary parts as 76-character base64 lines, and preserved `pkg:compression`/`pkg:padding` values.
- Tests: tests/PowerSharp.Packaging.Tests/FlatOpc/FlatOpcWriterTests.cs (golden output, reading the output back gives the same package model).

#### T06.05.03 — Detection and entry-point integration

- Status: done
- Estimate: S
- Depends on: T06.05.01, T06.06.04
- Spec: FR-PKG-381, FR-PKG-407
- Files: src/PowerSharp.Packaging/Opc/OpcPackage.Open.cs
- Done when: `OpcPackage.Open` dispatches flat OPC input detected by the detector to the flat reader, and `PackageFormat.FlatOpc` is preserved so that saving defaults to the same format.
- Tests: tests/PowerSharp.Packaging.Tests/FlatOpc/FlatOpcDispatchTests.cs.

#### T06.05.04 — Flat OPC round-trip against PPTX

- Status: done
- Estimate: S
- Depends on: T06.05.02, S36.03
- Spec: TR-PKG-012
- Files: tests/PowerSharp.Conformance/Packaging/FlatOpcRoundTripTests.cs
- Done when: For corpus decks available in both forms, the flat and ZIP package models are equal and each round-trips with zero semantic differences.
- Tests: The conformance test.

### S06.06 — Format detection and safe XML factories

- Status: todo
- Milestone: M0
- Priority: P0
- Depends on: S05.02, S05.03
- Spec: FR-PKG-400..448, FR-PKG-523
- Story: As an application developer, I want every input recognized from its content and every XML part read safely, so that wrong extensions, hostile XML and unsupported formats produce precise results instead of failures.
- Acceptance criteria:
  1. Every format of spec 00 §5 and the non-presentation formats of FR-PKG-408 are classified per spec 06 §6.12 without throwing.
  2. XML readers prohibit DTDs and external entities and enforce the XML limits; writers are deterministic.
  3. Invalid XML characters can be recovered with a diagnostic.

#### T06.06.01 — Detector core and replay stream

- Status: done
- Estimate: M
- Depends on: T05.03.04
- Spec: FR-PKG-400..403, FR-PKG-409
- Files: src/PowerSharp.Packaging/Detection/FormatDetector.cs, src/PowerSharp.Packaging/Detection/DetectionResult.cs, src/PowerSharp.Packaging/Detection/DetectedFormat.cs, src/PowerSharp.Packaging/Detection/ReplayStream.cs
- Done when: Detection reads at most 64 KiB of prefix (plus directory structures for seekable input), restores seekable positions, returns a replay stream for non-seekable input, never throws, records evidence, applies the extension rule (PS0680), and dispatches to container classifiers.
- Tests: tests/PowerSharp.Packaging.Tests/Detection/DetectorCoreTests.cs (empty input, random bytes, non-seekable replay equality, `.ppt` extension on a PPTX).

#### T06.06.02 — ZIP-based classification

- Status: done
- Estimate: M
- Depends on: T06.06.01, T06.02.04, T06.02.06
- Spec: FR-PKG-404, FR-PKG-405, FR-PKG-408, FR-PKG-410
- Files: src/PowerSharp.Packaging/Detection/ZipClassifier.cs
- Done when: OPC packages are classified by the officeDocument relationship's target content type (Transitional and Strict relationship types), ODF by the stored `mimetype` entry or the manifest, Keynote by its index items, other ZIPs as `OtherZip`; non-seekable input uses `[Content_Types].xml` from the local headers in the prefix.
- Tests: tests/PowerSharp.Packaging.Tests/Detection/ZipClassifierTests.cs with one builder-made sample per OOXML presentation type, Docx, Xlsx, ODP, OTP, ODT and Keynote, plus the non-seekable path.

#### T06.06.03 — CFB-based classification

- Status: done
- Estimate: M
- Depends on: T06.06.01, T06.04.04
- Spec: FR-PKG-406
- Files: src/PowerSharp.Packaging/Detection/CfbClassifier.cs
- Done when: PPT is recognized by `PowerPoint Document` and `Current User` with the CurrentUserAtom header token (0xE391C05F plain, 0xF3D1C4DF encrypted), PowerPoint 95 by the absence of `Current User` or a pre-97 container, encrypted OOXML by `EncryptionInfo` and `EncryptedPackage` with its version, and DOC and XLS by their streams.
- Tests: tests/PowerSharp.Packaging.Tests/Detection/CfbClassifierTests.cs with builder-made compound files for each case.

#### T06.06.04 — XML-based classification

- Status: done
- Estimate: S
- Depends on: T06.06.01, T06.06.06
- Spec: FR-PKG-407, FR-PKG-408
- Files: src/PowerSharp.Packaging/Detection/XmlClassifier.cs
- Done when: After BOM and encoding detection, flat OPC is recognized by `pkg:package` or the `mso-application` instruction, FODP by `office:document` with a presentation `office:mimetype`, and HTML, RTF and PDF by their prefixes.
- Tests: tests/PowerSharp.Packaging.Tests/Detection/XmlClassifierTests.cs (UTF-16 flat OPC, FODP, HTML with BOM, an SVG file classified as image).

#### T06.06.05 — Media sniffer

- Status: done
- Estimate: M
- Depends on: T01.01.03
- Spec: FR-PKG-420, FR-PKG-421
- Files: src/PowerSharp.Packaging/Detection/MediaSniffer.cs, src/PowerSharp.Packaging/Detection/MediaSignatures.cs
- Done when: Every signature of spec 06 §6.13 is recognized from at most 4 KiB with a media type and confidence, without throwing.
- Tests: tests/PowerSharp.Packaging.Tests/Detection/MediaSnifferTests.cs with one minimal sample per format, truncated samples and look-alike prefixes.

#### T06.06.06 — Safe XML reader factory and limits

- Status: done
- Estimate: M
- Depends on: T05.02.03, T05.03.04
- Spec: FR-PKG-440..443, FR-PKG-445, FR-PKG-523
- Files: src/PowerSharp.Packaging/Xml/SafeXml.cs, src/PowerSharp.Packaging/Xml/SafeXmlReaderOptions.cs, src/PowerSharp.Packaging/Xml/LimitedXmlReader.cs, src/PowerSharp.Packaging/Xml/XmlEncodingPolicy.cs
- Done when: Readers prohibit (or ignore) DTDs, have no resolver, bound document characters by `MaxXmlPartBytes`, enforce depth, attribute count, name and value lengths through `LimitedXmlReader`, accept UTF-8 and UTF-16 and leniently other encodings (PS0690), report XML 1.1 (PS0691), keep whitespace, and check cancellation every 1,024 nodes.
- Tests: tests/PowerSharp.Packaging.Tests/Xml/SafeXmlReaderTests.cs (DOCTYPE rejected, external entity never fetched, entity-expansion payload rejected, depth and attribute limits, windows-1252 part, UTF-16 BE with BOM).

#### T06.06.07 — Safe XML writer factory

- Status: done
- Estimate: S
- Depends on: T01.01.03
- Spec: FR-PKG-446..448
- Files: src/PowerSharp.Packaging/Xml/SafeXml.Writer.cs, src/PowerSharp.Packaging/Xml/SafeXmlWriterOptions.cs, src/PowerSharp.Packaging/Xml/NamespaceDeclarations.cs
- Done when: Writers produce UTF-8 without BOM, the standalone declaration followed by CRLF, no indentation, character references for CR, LF and tab in attributes, fail on forbidden characters, and declare root namespaces in deterministic order without duplicates.
- Tests: tests/PowerSharp.Packaging.Tests/Xml/SafeXmlWriterTests.cs (golden bytes, forbidden character exception, namespace order, identical output across cultures).

#### T06.06.08 — Invalid-character recovery

- Status: done
- Estimate: S
- Depends on: T06.06.06
- Spec: FR-PKG-444
- Files: src/PowerSharp.Packaging/Xml/InvalidCharacterRecovery.cs
- Done when: When reading fails on a forbidden character and recovery is enabled, the part is re-read with character checking off through a filter that replaces forbidden characters in text and attribute values with U+FFFD, reporting PS0692 with the count.
- Tests: tests/PowerSharp.Packaging.Tests/Xml/InvalidCharacterRecoveryTests.cs (U+0001 in text and in an attribute, recovery off fails with `CorruptDocumentException`).

#### T06.06.09 — Safe XML attack test suite

- Status: done
- Estimate: S
- Depends on: T06.06.06, T06.06.08
- Spec: TR-PKG-014, NFR-NFR-171
- Files: tests/PowerSharp.Packaging.Tests/Xml/XmlAttackTests.cs, tests/PowerSharp.Packaging.Tests/Xml/XmlAttackFixtures.cs
- Done when: The suite shows that a DOCTYPE with an internal or external subset, an external entity (file and http targets), a billion-laughs and a quadratic-blow-up payload, nesting beyond `MaxXmlDepth`, too many attributes and over-long names or values are rejected with the limit or XML error and never read a file or open a connection, and that invalid-character recovery still works on benign input.
- Tests: tests/PowerSharp.Packaging.Tests/Xml/XmlAttackTests.cs; the external-entity payloads point at a canary file and a loopback listener and the test asserts that neither was touched.

### S06.07 — ZIP recovery

- Status: todo
- Milestone: M1
- Priority: P1
- Depends on: S06.01
- Spec: FR-PKG-080..084
- Story: As a user with a damaged presentation, I want PowerSharp to recover what the archive still contains, so that a truncated download or a broken central directory does not lose the whole deck.
- Acceptance criteria:
  1. Archives with missing, truncated or inconsistent central directories open in recovery mode with PS0615.
  2. Recovery obeys all limits and stops cleanly at undelimitable data.

#### T06.07.01 — Local-header recovery scan

- Status: done
- Estimate: M
- Depends on: T06.01.04
- Spec: FR-PKG-080, FR-PKG-081
- Files: src/PowerSharp.Packaging/Zip/ZipRecovery.cs
- Done when: The scan of spec 06 §6.4 rebuilds `ZipDirectory` from local headers, delimiting Deflate data by decompression and stored data by size, honouring limits and checkpoints.
- Tests: tests/PowerSharp.Packaging.Tests/Zip/ZipRecoveryTests.cs with an archive whose central directory was removed and one with a zeroed directory.

#### T06.07.02 — Truncation and header mismatches

- Status: done
- Estimate: S
- Depends on: T06.07.01
- Spec: FR-PKG-083, FR-PKG-084
- Files: src/PowerSharp.Packaging/Zip/ZipRecovery.Policies.cs
- Done when: A truncated final entry is dropped (PS0616), and local/central mismatches are resolved per FR-PKG-084 (PS0617).
- Tests: tests/PowerSharp.Packaging.Tests/Zip/ZipRecoveryPolicyTests.cs.

#### T06.07.03 — Recovery options and reporting

- Status: done
- Estimate: S
- Depends on: T06.07.01
- Spec: FR-PKG-082
- Files: src/PowerSharp.Packaging/Zip/ZipReadOptions.cs, src/PowerSharp.Packaging/Zip/ZipDirectory.cs
- Done when: `Off`, `OnFailure` and `Always` behave as specified and `ZipDirectory.WasRecovered` is set for inspection.
- Tests: tests/PowerSharp.Packaging.Tests/Zip/ZipRecoveryOptionTests.cs.

#### T06.07.04 — Damaged-archive corpus

- Status: done
- Estimate: S
- Depends on: T06.07.02, T36.02.04
- Spec: FR-PKG-080, FR-PKG-083
- Files: tools/bombs/GenerateDamagedZips.cs, corpus/damaged/manifest.json, tests/PowerSharp.Conformance/Packaging/DamagedArchiveTests.cs
- Done when: Generated damaged variants of corpus decks (truncated at 10 offsets, central directory removed, a garbage prefix before the first header, one corrupted local header) are recovered with the expected surviving parts.
- Tests: The conformance test asserts surviving part lists against the manifest.

### S06.08 — Strict conformance writing

- Status: todo
- Milestone: M1
- Priority: P1
- Depends on: S06.03, S21.02
- Spec: FR-PKG-304, FR-PKG-305, FR-PKG-307, FR-PKG-309, TR-PKG-010
- Story: As a compliance engineer, I want to save presentations in ISO/IEC 29500 Strict, so that archives that require Strict accept PowerSharp output.
- Acceptance criteria:
  1. Strict output uses Strict namespaces, relationship types and value syntax and validates against the Strict schemas.
  2. Transitional-only content is omitted with PS0660, and preserved payloads are mapped to Strict.

#### T06.08.01 — Strict namespace mapping writer

- Status: done
- Estimate: M
- Depends on: T06.03.08, T06.06.07
- Spec: FR-PKG-304
- Files: src/PowerSharp.Packaging/Namespaces/NamespaceMappingWriter.cs
- Done when: An `XmlWriter` wrapper maps canonical Transitional namespaces to Strict on output, relationship types are mapped by the relationships writer, and the value syntax switches to Strict.
- Tests: tests/PowerSharp.Packaging.Tests/Namespaces/StrictWriterTests.cs (every table row, prefixes unchanged, percent strings written).

#### T06.08.02 — Transitional-only content omission

- Status: done
- Estimate: S
- Depends on: T06.08.01
- Spec: FR-PKG-305
- Files: src/PowerSharp.Packaging/Namespaces/TransitionalOnlyContent.cs
- Done when: A registry of Transitional-only namespaces and elements (VML and the ECMA-376-4 migration features listed by owning chapters) drives omission on Strict output with PS0660 once per kind.
- Tests: tests/PowerSharp.Packaging.Tests/Namespaces/TransitionalOnlyTests.cs.

#### T06.08.03 — Preserved payload namespace mapping

- Status: done
- Estimate: S
- Depends on: T06.08.01, T06.03.05
- Spec: FR-PKG-307
- Files: src/PowerSharp.Packaging/Namespaces/PayloadNamespaceMapper.cs
- Done when: Preserved payloads record their original namespace URIs and are rewritten (declarations only, never text) when written in the other conformance class.
- Tests: tests/PowerSharp.Packaging.Tests/Namespaces/PayloadMappingTests.cs.

#### T06.08.04 — Strict corpus comparison

- Status: done
- Estimate: M
- Depends on: T06.08.02, T36.02.04, T36.05.02, S21.01
- Spec: TR-PKG-010
- Files: tests/PowerSharp.Conformance/Packaging/StrictComparisonTests.cs
- Done when: Strict versions of corpus decks (saved as Strict by PowerPoint) load to the same models as their Transitional originals, and PowerSharp's Strict output validates against the ECMA-376-1:2016 Strict schemas.
- Tests: The conformance test in the nightly run.

#### T06.08.05 — Namespace table consistency with the spec

- Status: done
- Estimate: S
- Depends on: T06.03.08
- Spec: FR-PKG-309
- Files: tests/PowerSharp.Packaging.Tests/Namespaces/NamespaceTableSpecTests.cs
- Done when: A test parses the table of spec 06 §6.9 and compares it row by row with the generated `OoxmlNamespaces` mapping, and scans every `docs/spec/*.md` chapter (including chapter 21's SR-PPTX-004 namespaces) for Strict URIs (`http://purl.oclc.org/ooxml/…`) and Transitional vocabulary URIs (`http://schemas.openxmlformats.org/…`), excluding the OPC (`…/package/2006/…`) and markup-compatibility namespaces, which are identical in both classes, and matching relationship types through the `<name>` pattern row; it fails when a URI is missing from the table or paired with a different counterpart.
- Tests: The spec test plus fixture chapters with a missing URI and a mismatched pair.

### S06.09 — Package model, editing and save pipeline

- Status: todo
- Milestone: M1
- Priority: P0
- Depends on: S06.02, S01.07, S05.03
- Spec: FR-PKG-180..191, FR-PKG-480, FR-PKG-481
- Story: As the PPTX reader and writer, I want an editable OPC package with lazy parts, deterministic save order and verbatim copy, so that loading is cheap and saving is fast and faithful.
- Acceptance criteria:
  1. Packages open lazily, parts and relationships can be added, deleted and renamed consistently, and orphans can be found.
  2. Saving writes the specified order with content types first and copies unchanged parts verbatim.
  3. `PackageWriteOptions` validates and maps to the ZIP writer.

#### T06.09.01 — Package open with lazy parts

- Status: done
- Estimate: M
- Depends on: T06.02.05, T06.02.06, T01.07.02
- Spec: FR-PKG-180, FR-PKG-183, FR-PKG-188
- Files: src/PowerSharp.Packaging/Opc/OpcPackage.cs, src/PowerSharp.Packaging/Opc/OpcPart.cs, src/PowerSharp.Packaging/Opc/PackageReadOptions.cs
- Done when: `OpcPackage.Open` reads the directory, content types and package relationships, exposes parts in package order backed by source-entry blobs, and loads part relationships on first access.
- Tests: tests/PowerSharp.Packaging.Tests/Opc/PackageOpenTests.cs asserts with blob-store counters that no part content is read at open.

#### T06.09.02 — Part editing

- Status: done
- Estimate: M
- Depends on: T06.09.01
- Spec: FR-PKG-181, FR-PKG-182, FR-PKG-187
- Files: src/PowerSharp.Packaging/Opc/OpcPackage.Editing.cs
- Done when: `AddPart`, `DeletePart`, `RenamePart` and `OpenWrite` keep content types, relationships parts and inbound targets consistent and set `IsModified`.
- Tests: tests/PowerSharp.Packaging.Tests/Opc/PackageEditingTests.cs (rename rewrites relative targets from three source folders, delete keeps inbound relationships dangling, equivalent-name add rejected).

#### T06.09.03 — Save pipeline and part order

- Status: done
- Estimate: M
- Depends on: T06.09.02, T06.01.06, T05.03.05
- Spec: FR-PKG-185, FR-PKG-161, FR-PKG-191
- Files: src/PowerSharp.Packaging/Opc/PackageWriter.cs
- Done when: Saving writes `[Content_Types].xml`, `/_rels/.rels`, then parts in the caller's order with each relationships part after its source and the rest in package order, omits empty relationships parts, and saves to the source path atomically.
- Tests: tests/PowerSharp.Packaging.Tests/Opc/PackageWriterTests.cs (entry order, no empty rels, saving over the opened file keeps the source readable until replaced).

#### T06.09.04 — Verbatim copy on save

- Status: done
- Estimate: S
- Depends on: T06.09.03, T06.01.08
- Spec: FR-PKG-186, FR-PKG-067
- Files: src/PowerSharp.Packaging/Opc/PackageWriter.Verbatim.cs
- Done when: Unchanged parts are copied with `CopyRawEntry` unless `ForceRecompress`, and changed parts are recompressed.
- Tests: tests/PowerSharp.Packaging.Tests/Opc/VerbatimSaveTests.cs compares raw entry bytes of unchanged parts before and after save.

#### T06.09.05 — Orphan detection

- Status: done
- Estimate: S
- Depends on: T06.09.01
- Spec: FR-PKG-184
- Files: src/PowerSharp.Packaging/Opc/OpcPackage.Orphans.cs
- Done when: `FindOrphanParts` walks internal relationships from the package relationships and returns unreachable parts other than relationships parts.
- Tests: tests/PowerSharp.Packaging.Tests/Opc/OrphanTests.cs (cycle between two parts, dangling target, unreachable media).

#### T06.09.06 — PackageWriteOptions

- Status: done
- Estimate: S
- Depends on: T06.01.07
- Spec: FR-PKG-480, FR-PKG-481
- Files: src/PowerSharp.Packaging/Opc/PackageWriteOptions.cs
- Done when: The record holds every member of FR-PKG-480, `Validate` rejects levels outside 0 to 9 and timestamps outside 1980 to 2107, and the options map to `ZipWriteOptions`.
- Tests: tests/PowerSharp.Packaging.Tests/Opc/PackageWriteOptionsTests.cs.

#### T06.09.07 — Interleaved parts and growth hint

- Status: done
- Estimate: S
- Depends on: T06.09.01
- Spec: FR-PKG-189, FR-PKG-190
- Files: src/PowerSharp.Packaging/Opc/InterleavedParts.cs
- Done when: Piece items are reassembled into parts when complete and ignored with PS0637 otherwise; growth-hint padding is ignored and never written.
- Tests: tests/PowerSharp.Packaging.Tests/Opc/InterleavedPartTests.cs (three pieces in shuffled item order, a missing piece, two last pieces).

#### T06.09.08 — Nested packages only on request

- Status: done
- Estimate: S
- Depends on: T06.09.01
- Spec: FR-PKG-037, FR-PKG-526
- Files: src/PowerSharp.Packaging/Opc/NestedPackageOpener.cs, src/PowerSharp.Packaging/Opc/OpcPackage.Nested.cs
- Done when: Opening a package never opens a package nested in a part (embedded presentation, OLE package, CFB stream); a caller opens one explicitly through the opener, which carries the current nesting depth and fails with the `MaxEmbeddedPackageDepth` limit when a nested package exceeds it.
- Tests: tests/PowerSharp.Packaging.Tests/Opc/NestedPackageTests.cs: a deck with embedded packages loads with zero nested reads (a counting source proves it), explicit opens succeed up to the depth limit, and a package that embeds itself fails at the limit with the limit ID and the part name.

### S06.10 — Package inspection

- Status: todo
- Milestone: M1
- Priority: P1
- Depends on: S06.09, S06.06
- Spec: FR-PKG-460..462
- Story: As a server developer, I want to inspect a package's format, parts and risks without loading it, so that I can route, reject or report files cheaply.
- Acceptance criteria:
  1. Inspection returns the fields of FR-PKG-460 reading only directory and metadata parts.
  2. `Presentation.Inspect` uses it.

#### T06.10.01 — PackageInspector

- Status: done
- Estimate: M
- Depends on: T06.09.01, T06.06.02
- Spec: FR-PKG-460, FR-PKG-461
- Files: src/PowerSharp.Packaging/Opc/PackageInspector.cs, src/PowerSharp.Packaging/Opc/PackageInfo.cs
- Done when: Inspection returns format, conformance, parts with sizes and methods, external relationships, signature presence, Zip64 and recovery flags and diagnostics, for ZIP, flat OPC and CFB containers.
- Tests: tests/PowerSharp.Packaging.Tests/Opc/PackageInspectorTests.cs asserts results and that no part content is read.

#### T06.10.02 — Presentation.Inspect integration

- Status: done
- Estimate: S
- Depends on: T06.10.01, T01.09.02
- Spec: FR-PKG-462
- Files: src/PowerSharp/Presentation.Inspect.cs
- Done when: `Presentation.Inspect` fills its package fields from `PackageInspector` and maps `DetectedFormat` to `DocumentFormat`.
- Tests: tests/PowerSharp.Tests/PresentationInspectTests.cs.

#### T06.10.03 — Inspection JSON contract

- Status: done
- Estimate: S
- Depends on: T06.10.01
- Spec: FR-PKG-460
- Files: src/PowerSharp.Packaging/Opc/PackageInfoJsonContext.cs
- Done when: `PackageInfo` serializes with a source-generated contract used by the CLI `inspect` command and agent tools.
- Tests: tests/PowerSharp.Packaging.Tests/Opc/PackageInfoJsonTests.cs with golden JSON.

### S06.11 — AI surface: package view, save options and lint

- Status: todo
- Milestone: M1
- Priority: P1
- Depends on: T38.02.05, T38.02.08, S38.03, S38.04, S06.10
- Spec: FR-PKG-500..502
- Story: As an AI agent, I want to see a deck's package facts, choose save options safely and learn about orphan parts, repairs and signatures, so that I can save decks correctly and explain risks.
- Acceptance criteria:
  1. `DeckView` at `Full` level has the `package` object.
  2. The package save-options schema validates with PSA0601 to PSA0604.
  3. PSL0601 to PSL0603 have positive and negative fixtures.

#### T06.11.01 — DeckView package object

- Status: done
- Estimate: S
- Depends on: T06.10.01, T38.02.05, T38.02.08
- Spec: FR-PKG-500
- Files: src/PowerSharp/Agent/View/PackageView.cs
- Done when: `Describe` at `Full` level emits the `package` object of spec 06 §12.1 from the presentation's source package information.
- Tests: tests/PowerSharp.Tests/Agent/View/PackageViewTests.cs snapshot tests.

#### T06.11.02 — Package save-options schema and errors

- Status: done
- Estimate: S
- Depends on: T06.09.06, S38.03
- Spec: FR-PKG-501
- Files: src/PowerSharp/Agent/Schemas/powersharp.package-options.schema.json, src/PowerSharp/Agent/Options/PackageOptionsParser.cs
- Done when: The schema and parser accept `zip64`, `compressionLevel` and `conformance`, map to `PackageWriteOptions`, and report PSA0601 to PSA0604 with expected values and hints.
- Tests: tests/PowerSharp.Tests/Agent/Options/PackageOptionsParserTests.cs (one case per code).

#### T06.11.03 — Package lint rules

- Status: done
- Estimate: M
- Depends on: T06.09.05, S38.04
- Spec: FR-PKG-502
- Files: src/PowerSharp/Agent/Lint/Rules/PackageRules.cs
- Done when: PSL0601 (orphans), PSL0602 (repairs at load from the load summary) and PSL0603 (signed and modified) produce findings with refs or part names.
- Tests: tests/PowerSharp.Tests/Agent/Lint/PackageRuleTests.cs with positive and negative fixtures.

#### T06.11.04 — Catalog entries for packaging codes

- Status: done
- Estimate: S
- Depends on: T05.01.05
- Spec: FR-PKG-500..502
- Files: eng/diagnostics/registry.json
- Done when: Every PS06xx, PSA06xx and PSL06xx code of chapter 06 has a registry entry with message template and remediation text, and the registry validation passes.
- Tests: Registry validation (T05.01.06) in CI.

### S06.12 — Round-trip and interoperability

- Status: todo
- Milestone: M1
- Priority: P0
- Depends on: S06.09, S36.03
- Spec: TR-PKG-002..004, TR-PKG-009, TR-PKG-015, TR-PKG-017
- Story: As the owner of lossless round-trip (goal G1), I want evidence that the packaging layer changes nothing it should not, so that PPTX round-trip failures can never come from packaging.
- Acceptance criteria:
  1. Every corpus package round-trips at package level with zero semantic differences and verbatim bytes for unchanged parts.
  2. The pre-scan agrees with `ZipArchive` on the corpus and on fuzzed archives.
  3. Written archives pass external verification and are byte-identical across Tier 1 RIDs.

#### T06.12.01 — Package-level corpus round-trip

- Status: done
- Estimate: M
- Depends on: T06.09.04, T36.03.04, T36.02.04
- Spec: TR-PKG-009
- Files: tests/PowerSharp.Conformance/Packaging/PackageRoundTripTests.cs
- Done when: Every corpus package is opened and saved without changes; part sets, content types, relationships and MCE content are compared with the semantic XML diff, and unchanged parts are byte-compared.
- Tests: The conformance test in the nightly run, with a per-file report.

#### T06.12.02 — ZipArchive differential tests

- Status: done
- Estimate: M
- Depends on: T06.01.04, T36.06.02
- Spec: TR-PKG-002
- Files: tests/PowerSharp.Conformance/Packaging/ZipDifferentialTests.cs, fuzz/PowerSharp.Fuzz/Targets/ZipDifferentialTarget.cs
- Done when: For every corpus file and 100,000 fuzzed archives, entry lists and contents from the pre-scan reader and from plain `ZipArchive` are compared; every difference must match a documented rule (overlap, duplicates, invalid names, CRC) or the test fails.
- Tests: The differential test and fuzz target.

#### T06.12.03 — External verification of written archives

- Status: todo
- Milestone: M2
- Estimate: M
- Depends on: T06.09.03, T36.13.01, T36.15.01
- Spec: TR-PKG-003, TR-PKG-017
- Files: tests/PowerSharp.Conformance/Packaging/ExternalVerificationTests.cs
- Done when: Written archives pass `ZipArchive` extraction and `unzip -t` on Linux; nightly, a sample of written PPTX files opens in LibreOffice headless and in PowerPoint on the reference runner without repair prompts.
- Tests: The verification test plus the nightly interoperability job report.

#### T06.12.04 — Cross-RID package determinism

- Status: done
- Estimate: S
- Depends on: T06.09.03
- Spec: TR-PKG-015
- Files: tests/PowerSharp.Packaging.Tests/Determinism/PackageDeterminismTests.cs, tests/PowerSharp.Packaging.Tests/Determinism/package-golden.sha256
- Done when: A fixed set of packages (ZIP, flat OPC, CFB) is written on every Tier 1 RID and the SHA-256 hashes match the golden file.
- Tests: The determinism test on all Tier 1 CI legs.

#### T06.12.05 — Zip64 large-archive tests

- Status: done
- Estimate: M
- Depends on: T06.01.07
- Spec: TR-PKG-004
- Files: tests/PowerSharp.Packaging.Tests/Zip/Zip64LargeTests.cs
- Done when: Tests write and read an entry above 4 GiB (sparse temporary file, nightly only), an archive with 70,000 entries, and each `Zip64Mode`, verifying with `ZipArchive`.
- Tests: The large tests in the nightly run; small variants in every PR run.

### S06.13 — Packaging fuzz targets

- Status: todo
- Milestone: M1
- Priority: P0
- Depends on: S36.06, S06.03, S06.04, S06.06
- Spec: TR-PKG-005, TR-PKG-016
- Story: As a server operator, I want every packaging parser fuzzed continuously, so that hostile containers cannot crash or stall PowerSharp.
- Acceptance criteria:
  1. Fuzz targets exist for every parser listed in TR-PKG-016 with structure-aware mutators.
  2. Nightly fuzzing reports no crashes, hangs or limit escapes.

#### T06.13.01 — ZIP targets

- Status: done
- Estimate: S
- Depends on: T06.01.04, T36.06.02
- Spec: TR-PKG-005, TR-PKG-016
- Files: fuzz/PowerSharp.Fuzz/Targets/ZipTargets.cs, fuzz/seeds/zip/
- Done when: Targets cover the pre-scan, entry reading and recovery with the ZIP mutator of chapter 36, seeded from corpus packages and the bomb corpus.
- Tests: One million iterations per target in the fuzz smoke job without findings.

#### T06.13.02 — OPC parser targets

- Status: done
- Estimate: S
- Depends on: T06.02.07, T36.06.02
- Spec: TR-PKG-016
- Files: fuzz/PowerSharp.Fuzz/Targets/OpcTargets.cs, fuzz/seeds/opc/
- Done when: Targets cover part names, content types, relationships and core properties with the XML mutator.
- Tests: One million iterations per target in the fuzz smoke job.

#### T06.13.03 — MCE target

- Status: done
- Estimate: S
- Depends on: T06.03.07, T36.06.02
- Spec: TR-PKG-016
- Files: fuzz/PowerSharp.Fuzz/Targets/MceTarget.cs, fuzz/seeds/mce/
- Done when: The target reads mutated parts through the MCE reader with random understood sets, checking that the processed view is well-formed and preservation records re-serialize.
- Tests: One million iterations in the fuzz smoke job.

#### T06.13.04 — CFB target

- Status: done
- Estimate: S
- Depends on: T06.04.04, T36.06.02
- Spec: TR-PKG-016
- Files: fuzz/PowerSharp.Fuzz/Targets/CfbTarget.cs, fuzz/seeds/cfb/
- Done when: The target opens mutated compound files with the CFB mutator (FAT chains, directory links, sizes) and reads every stream.
- Tests: One million iterations in the fuzz smoke job.

#### T06.13.05 — Flat OPC and detector targets

- Status: done
- Estimate: S
- Depends on: T06.05.01, T06.06.04, T36.06.02
- Spec: TR-PKG-016
- Files: fuzz/PowerSharp.Fuzz/Targets/FlatOpcTarget.cs, fuzz/PowerSharp.Fuzz/Targets/DetectorTarget.cs
- Done when: Targets cover flat OPC reading and format detection with random container mixtures.
- Tests: One million iterations per target in the fuzz smoke job.

### S06.14 — Performance

- Status: todo
- Milestone: M2
- Priority: P1
- Depends on: S06.09, S06.04, S06.03, T35.02.03, T35.02.05, T35.02.06, T35.02.07
- Spec: NFR-PKG-001..011, TR-PKG-018
- Story: As a server developer, I want packaging to be fast and memory-flat, so that huge decks convert without memory spikes.
- Acceptance criteria:
  1. Benchmarks cover every NFR of chapter 06 and meet their budgets on the reference runner.
  2. A 2 GB package loads and saves within 256 MB peak working set.

#### T06.14.01 — ZIP benchmarks

- Status: done
- Estimate: M
- Depends on: T06.09.04
- Spec: NFR-PKG-001..004
- Files: benchmarks/PowerSharp.Benchmarks/Packaging/ZipBenchmarks.cs
- Done when: Benchmarks measure the pre-scan of 100,000 entries, Deflate read throughput, raw copy throughput and allocations, and buffered-write memory.
- Tests: Benchmark baselines stored and compared in CI.

#### T06.14.02 — XML stack overhead

- Status: done
- Estimate: S
- Depends on: T06.03.07
- Spec: NFR-PKG-005
- Files: benchmarks/PowerSharp.Benchmarks/Packaging/XmlStackBenchmarks.cs
- Done when: Benchmarks compare raw `XmlReader` with the full stack (limits, normalization, MCE) on parts with and without MCE markup.
- Tests: Benchmark baselines stored.

#### T06.14.03 — CFB, detection and part-name benchmarks

- Status: done
- Estimate: S
- Depends on: T06.04.06, T06.06.02
- Spec: NFR-PKG-006..008
- Files: benchmarks/PowerSharp.Benchmarks/Packaging/CfbBenchmarks.cs, benchmarks/PowerSharp.Benchmarks/Packaging/DetectionBenchmarks.cs
- Done when: Benchmarks measure opening a 1 GB compound file, detection on each container kind, and part-name parsing and comparison allocations.
- Tests: Benchmark baselines stored.

#### T06.14.04 — Large-package memory and concurrency test

- Status: done
- Estimate: M
- Depends on: T06.09.04
- Spec: NFR-PKG-010, NFR-PKG-011
- Files: tests/PowerSharp.Integration.Tests/Packaging/LargePackageMemoryTests.cs
- Done when: A generated 2 GB package with 100 MB media parts loads and saves under 256 MB peak working set (measured in a child process), and 8 threads read distinct parts concurrently with correct content.
- Tests: The integration test in the nightly run.

#### T06.14.05 — MCE reader within its budget

- Status: done
- Estimate: M
- Depends on: T06.14.02
- Spec: NFR-PKG-005
- Files: src/PowerSharp.Packaging/Mce/MceXmlReader.cs, src/PowerSharp.Packaging/Mce/MceContextStack.cs
- Done when: `pkg.xml` shows that the MCE reader adds under 10% to parts without MCE markup and under 25% to parts with it. On an M2 Max it adds 68% and 155% now; the time goes into the work for each element, also in parts without such markup.
- Tests: The benchmark; the existing tests of the MCE reader pass unchanged.

### S06.15 — Documentation and samples

- Status: todo
- Milestone: M1
- Priority: P1
- Depends on: S06.09, S06.04, S06.06
- Spec: IR-PKG-002, FR-PKG-460
- Story: As a developer working with packages directly, I want guides and samples for OPC, compound files, detection and markup compatibility, so that I can use the advanced APIs correctly.
- Acceptance criteria:
  1. Articles cover the package model, markup compatibility and preservation, and compound files.
  2. Samples compile and run in CI.

#### T06.15.01 — Packaging overview article

- Status: done
- Estimate: S
- Depends on: T06.09.03
- Spec: IR-PKG-002
- Files: docs/articles/packaging/overview.md
- Done when: The article explains parts, content types, relationships, save order, verbatim copy, write options and limits, with snippets.
- Tests: Snippets compiled by the docs build.

#### T06.15.02 — Markup compatibility article

- Status: done
- Estimate: S
- Depends on: T06.03.07
- Spec: IR-PKG-002
- Files: docs/articles/packaging/markup-compatibility.md
- Done when: The article explains how ignorable content and `mc:AlternateContent` are preserved, how understood namespaces grow by release, and how Strict files are read and written.
- Tests: Snippets compiled by the docs build.

#### T06.15.03 — Packaging samples

- Status: done
- Estimate: S
- Depends on: T06.10.01, T06.04.05
- Spec: FR-PKG-460
- Files: samples/Packaging/InspectPackage/Program.cs, samples/Packaging/InspectPackage/InspectPackage.csproj
- Done when: A sample detects a file's format, inspects a package, lists a compound file's tree, and prints the results; CI runs it on corpus files.
- Tests: CI compares the sample output with a stored transcript.
