# E12 — Fonts and text layout engine

- Status: todo
- Milestones: M1, M2, M3, M6, M7
- Priority: P0
- Spec: [12-fonts-text-layout.md](../spec/12-fonts-text-layout.md)
- Depends on: E01, E02, E03, E04, E05, E11, E36, E38
- Goal: A managed, deterministic font and text layout engine — OpenType parsing including variable and colour fonts, font resolution with substitution and fallback, Unicode 17 algorithms, OpenType shaping for every major script, PowerPoint-compatible paragraph and text-box layout with autofit and warps, measurement and explanation for agents, and font embedding formats with subsetting — shared by rendering and every exporter.

## Scope

`PowerSharp.Text` (fonts, Unicode, shaping, layout, embedding formats), the layout adapters, font services and font management extensions in `PowerSharp.Rendering`, the font data model and core font management in the document core, the PPTX embedded-font mapping, the font and layout AI surface, calibration against PowerPoint, conformance, fuzzing and performance.

Not in this epic: the text model and effective values (E11); scene construction of text (E24); rasterization (E25, E26); PDF, XPS, SVG and HTML font dictionaries and parts (E27–E30, using this epic's encoders and subsetter); math layout (E19); theme font schemes (E08); slide-level RTL mirroring, pseudo-localization workflow and font security scanning (E40).

## Exit criteria

1. All P0 and P1 requirements of chapter 12 are implemented and tested on Tier 1 RIDs, including variable and colour fonts.
2. Unicode conformance files pass 100 %, the shaping expectation suite passes, and fuzzing of every parser is clean.
3. Calibration targets TR-LYT-006 and TR-LYT-007 are met and every constant of chapter 12 §6.21 is measured and recorded.
4. PPTX font embedding round-trips, fonts embedded by PowerSharp open in PowerPoint, and the exporters use the shared subsetter.
5. The budgets of chapter 12 §9 are met in the nightly benchmarks.

## Stories

### S12.01 — OpenType font parsing

- Status: todo
- Milestone: M2
- Priority: P0
- Depends on: S01.07, S05.02, T36.01.01
- Spec: FR-LYT-001..014, FR-LYT-016..028, IR-LYT-001, IR-LYT-002, IR-LYT-004
- Story: As a rendering developer, I want robust, lazy parsing of TrueType, CFF and collection fonts with every table layout needs, so that layout, rasterizers and exporters share one source of glyphs and metrics.
- Acceptance criteria:
  1. Every table of chapter 12 §4.1 parses with bounds checks; faults repair or disable only the affected table.
  2. Opening a face reads only its directory and small tables; outlines and layout tables load on demand.
  3. `FontFace` is immutable and thread-safe and exposes the members of chapter 12 §3.3.

#### T12.01.01 — Bounds-checked reader, sfnt directory and collections

- Status: done
- Estimate: M
- Depends on: none
- Spec: FR-LYT-001, FR-LYT-002, FR-LYT-003
- Files: src/PowerSharp.Text/Fonts/OpenType/FontDataReader.cs, src/PowerSharp.Text/Fonts/OpenType/SfntDirectory.cs, src/PowerSharp.Text/Fonts/OpenType/FontCollectionHeader.cs, src/PowerSharp.Text/Fonts/OpenType/TableSource.cs
- Done when: A span reader with checked offsets parses sfnt offset tables (`0x00010000`, `true`, `OTTO`) and `ttcf` headers (versions 1 and 2), rejects out-of-range records, keeps the first duplicate tag with PS1202, and loads tables lazily from blob-store-backed sources.
- Tests: tests/PowerSharp.Text.Tests/Fonts/SfntDirectoryTests.cs covers single fonts, collections, truncated files, overlapping records and duplicate tags.

#### T12.01.02 — Metric and naming tables

- Status: done
- Estimate: M
- Depends on: T12.01.01
- Spec: FR-LYT-004..009
- Files: src/PowerSharp.Text/Fonts/OpenType/Tables/HeadTable.cs, src/PowerSharp.Text/Fonts/OpenType/Tables/HheaTable.cs, src/PowerSharp.Text/Fonts/OpenType/Tables/HmtxTable.cs, src/PowerSharp.Text/Fonts/OpenType/Tables/MaxpTable.cs, src/PowerSharp.Text/Fonts/OpenType/Tables/Os2Table.cs, src/PowerSharp.Text/Fonts/OpenType/Tables/PostTable.cs, src/PowerSharp.Text/Fonts/OpenType/Tables/NameTable.cs, src/PowerSharp.Text/Fonts/OpenType/MacRomanEncoding.cs
- Done when: `head`, `hhea`, `hmtx`, `maxp` (0.5 and 1.0), `OS/2` (versions 0–5, defaults when absent), `post` (1, 2, 2.5, 3) and `name` (platforms 3, 0 and 1/Mac Roman, version 1 language tags) parse with the fields of FR-LYT-004 to FR-LYT-009.
- Tests: tests/PowerSharp.Text.Tests/Fonts/MetricTableTests.cs checks values against fixtures from openly licensed fonts, a font without `OS/2`, and name records in several languages.

#### T12.01.03 — Character mapping

- Status: done
- Estimate: M
- Depends on: T12.01.01
- Spec: FR-LYT-010, FR-LYT-011
- Files: src/PowerSharp.Text/Fonts/OpenType/Tables/CmapTable.cs, src/PowerSharp.Text/Fonts/OpenType/Tables/CmapSubtables.cs
- Done when: Formats 0, 4, 6, 12, 13 and 14 map code points and variation sequences, subtables are chosen in the order of chapter 12 §6.1.2, and symbol fonts map U+0020–U+00FF through U+F020–U+F0FF.
- Tests: tests/PowerSharp.Text.Tests/Fonts/CmapTests.cs covers each format, the preference order with fonts that carry several subtables, variation sequences and a symbol font.

#### T12.01.04 — TrueType outlines

- Status: done
- Estimate: M
- Depends on: T12.01.02
- Spec: FR-LYT-012, FR-LYT-023
- Files: src/PowerSharp.Text/Fonts/OpenType/Tables/GlyfTable.cs, src/PowerSharp.Text/Fonts/OpenType/Tables/LocaTable.cs, src/PowerSharp.Text/Fonts/GlyphOutline.cs
- Done when: Simple glyphs (with implied on-curve points) and composite glyphs (every component flag, depth limit `Font.MaxCompositeDepth`) produce `GlyphOutline` paths in font units with bounds.
- Tests: tests/PowerSharp.Text.Tests/Fonts/GlyfTests.cs compares outlines of selected glyphs with golden point lists, including scaled and 2×2-transformed components and a recursive composite rejected at the limit.

#### T12.01.05 — CFF and Type 2 charstrings

- Status: done
- Estimate: L
- Depends on: T12.01.02
- Spec: FR-LYT-013, FR-LYT-014
- Files: src/PowerSharp.Text/Fonts/OpenType/Cff/CffParser.cs, src/PowerSharp.Text/Fonts/OpenType/Cff/CffIndex.cs, src/PowerSharp.Text/Fonts/OpenType/Cff/CffDict.cs, src/PowerSharp.Text/Fonts/OpenType/Cff/Type2Interpreter.cs
- Done when: Header, INDEXes, Top and Private DICTs, charsets, encodings and CID-keyed structures (FDArray, FDSelect 0 and 3) parse, and the Type 2 interpreter executes every operator (flex, hint masks, subroutines with bias) within the stack limit of 48 and subroutine depth 10, producing cubic outlines.
- Tests: tests/PowerSharp.Text.Tests/Fonts/CffTests.cs compares outlines with goldens for a name-keyed and a CID-keyed font and asserts errors for stack overflow and runaway recursion.

#### T12.01.06 — Vertical metrics, kern and BASE

- Status: done
- Estimate: M
- Depends on: T12.01.02
- Spec: FR-LYT-016, FR-LYT-017, FR-LYT-020
- Files: src/PowerSharp.Text/Fonts/OpenType/Tables/VheaTable.cs, src/PowerSharp.Text/Fonts/OpenType/Tables/VmtxTable.cs, src/PowerSharp.Text/Fonts/OpenType/Tables/VorgTable.cs, src/PowerSharp.Text/Fonts/OpenType/Tables/KernTable.cs, src/PowerSharp.Text/Fonts/OpenType/Tables/BaseTable.cs
- Done when: Vertical metrics come from `vhea`/`vmtx`/`VORG` or the FR-LYT-016 fallback; Microsoft `kern` version 0 formats 0 and 2 give pair values; `BASE` gives baselines and extents per script.
- Tests: tests/PowerSharp.Text.Tests/Fonts/VerticalAndKernTests.cs covers a CJK font with vertical metrics, a font without them, kern pairs and BASE values.

#### T12.01.07 — GDEF, GSUB, GPOS and MATH structures

- Status: done
- Estimate: L
- Depends on: T12.01.01
- Spec: FR-LYT-018, FR-LYT-019, FR-LYT-021
- Files: src/PowerSharp.Text/Fonts/OpenType/Layout/GdefTable.cs, src/PowerSharp.Text/Fonts/OpenType/Layout/LayoutCommon.cs, src/PowerSharp.Text/Fonts/OpenType/Layout/GsubTable.cs, src/PowerSharp.Text/Fonts/OpenType/Layout/GposTable.cs, src/PowerSharp.Text/Fonts/OpenType/Tables/MathTable.cs
- Done when: Script, feature and lookup lists, feature variations, extension lookups, coverage and class-definition formats, device and variation-index tables, GDEF (through version 1.3) and the MATH table (constants, glyph info, variants and assemblies) parse into validated structures without applying them.
- Tests: tests/PowerSharp.Text.Tests/Fonts/LayoutTableTests.cs asserts lookup counts, coverage contents and MATH constants for openly licensed fonts, and rejection of out-of-range offsets with PS1202.

#### T12.01.08 — FontFace API, tolerant repairs and font programs

- Status: done
- Estimate: M
- Depends on: T12.01.03, T12.01.04, T12.01.05, T12.01.06, T12.01.07
- Spec: FR-LYT-022, FR-LYT-024..028, IR-LYT-001, IR-LYT-002, IR-LYT-004
- Files: src/PowerSharp.Text/Fonts/FontFace.cs, src/PowerSharp.Text/Fonts/FontMetrics.cs, src/PowerSharp.Text/Fonts/FontFaceId.cs, src/PowerSharp.Text/Fonts/OpenType/FontRepair.cs, src/PowerSharp.Text/Fonts/OpenType/FontProgramBuilder.cs
- Done when: `FontFace` exposes the members of chapter 12 §3.3; tolerant mode repairs the faults of FR-LYT-024 with PS1202; collection faces extract to standalone fonts; bitmap-only faces are flagged; hinting and other ignored tables never influence layout; Type 1, BDF/PCF and resource-fork fonts are skipped with PS1201; low-level APIs are marked advanced.
- Tests: tests/PowerSharp.Text.Tests/Fonts/FontFaceTests.cs covers the public members, each repair, standalone extraction re-parsing cleanly, and skipping unsupported formats.

### S12.02 — Font sources, discovery, matching, substitution and fallback

- Status: todo
- Milestone: M2
- Priority: P0
- Depends on: S12.01, S12.07
- Spec: FR-LYT-040..044, FR-LYT-046..052, FR-LYT-060..074, FR-LYT-401
- Story: As a server developer, I want fonts found on every OS, matched the way PowerPoint matches them, substituted with metric-compatible faces when missing and backed by per-cluster fallback, so that text renders correctly even without Office fonts.
- Acceptance criteria:
  1. Discovery uses only file-system enumeration of the folders of chapter 12 §6.2 and honours limits.
  2. Typeface requests match by GDI family first and select bold and italic faces as specified, synthesizing only when needed.
  3. Substitution and fallback follow chapter 12 §6.4–§6.7, and every substitution is reported with its reason.

#### T12.02.01 — Font sources, options and rule records

- Status: done
- Estimate: S
- Depends on: none
- Spec: FR-LYT-040, FR-LYT-401
- Files: src/PowerSharp.Primitives/Fonts/FontSources.cs, src/PowerSharp.Primitives/Fonts/FontOptions.cs, src/PowerSharp.Primitives/Fonts/FontSubstitutionRule.cs, src/PowerSharp.Primitives/Fonts/FontFallbackRule.cs, src/PowerSharp/LoadOptions.cs
- Done when: `FontSources`, `FontOptions`, `FontSubstitutionRule` and `FontFallbackRule` are sealed records validated on construction (valid code-point ranges, non-empty families, existing defaults). They live in `PowerSharp.Primitives.Fonts` (spec 01 §3 L0 row, spec 12 §3.3) so the core needs no Text reference, and `FontOptions` is composed as `LoadOptions.Fonts` (spec 07 §3.4).
- Tests: tests/PowerSharp.Primitives.Tests/Fonts/FontOptionsTests.cs covers validation and `with` copies.

#### T12.02.02 — System font discovery

- Status: done
- Estimate: M
- Depends on: T12.02.01
- Spec: FR-LYT-041, FR-LYT-042, FR-LYT-043, FR-LYT-050, FR-LYT-052
- Files: src/PowerSharp.Text/Fonts/Discovery/SystemFontFolders.cs, src/PowerSharp.Text/Fonts/Discovery/FontFileScanner.cs, src/PowerSharp.Text/Fonts/Discovery/FontconfigDirReader.cs
- Done when: Folders per OS follow chapter 12 §6.2 (the only OS branch in the assembly), scanning is recursive with `Font.MaxFilesScanned`, `Font.MaxFileSize` and cancellation, fontconfig `<dir>`/`<include>` entries are read as data, and platforms without readable fonts report PS1216.
- Tests: tests/PowerSharp.Text.Tests/Fonts/DiscoveryTests.cs uses temporary folders and fake OS probes to assert folder lists, limits and the PS1216 path.

#### T12.02.03 — Font index and coverage

- Status: done
- Estimate: M
- Depends on: T12.02.02, T12.01.08
- Spec: FR-LYT-044, FR-LYT-046
- Files: src/PowerSharp.Text/Fonts/FontIndex.cs, src/PowerSharp.Text/Fonts/CoverageIndex.cs
- Done when: Each face is indexed with names, style, permissions, location and file metadata; coverage is computed lazily from `cmap` into a compact code-point set; memory and document fonts are indexed on registration and deduplicated by content hash.
- Tests: tests/PowerSharp.Text.Tests/Fonts/FontIndexTests.cs covers indexing a folder, duplicate memory fonts and coverage queries.

#### T12.02.04 — Font provider

- Status: done
- Estimate: M
- Depends on: T12.02.03
- Spec: FR-LYT-047, FR-LYT-048, FR-LYT-049, FR-LYT-051
- Files: src/PowerSharp.Text/Fonts/IFontProvider.cs, src/PowerSharp.Text/Fonts/FontProvider.cs, src/PowerSharp.Text/Fonts/DocumentFontOverlay.cs, src/PowerSharp.Text/PowerSharpTextDefaults.cs
- Done when: `FontProvider.Create` builds an immutable, thread-safe provider with a `Version`; `WithDocumentFonts` layers document fonts without changing the base, honouring `PreferInstalledOverDocument`; the default provider is a lazily created system-fonts provider.
- Tests: tests/PowerSharp.Text.Tests/Fonts/FontProviderTests.cs covers overlay precedence both ways, version changes and identical resolution with `IncludeSystemFonts = false` on different hosts (fixture fonts).

#### T12.02.05 — Family and style matching

- Status: done
- Estimate: M
- Depends on: T12.02.04
- Spec: FR-LYT-063, FR-LYT-064
- Files: src/PowerSharp.Text/Fonts/FontMatcher.cs
- Done when: Typefaces match name IDs 1, 16, 21, 4 and 6 per chapter 12 §6.5 (case-insensitive, `@` vertical prefix), style selection follows the GDI rules for ID 1 families and CSS Fonts 4 matching otherwise, ties break deterministically, and synthesis is requested only when the chosen face lacks the style.
- Tests: tests/PowerSharp.Text.Tests/Fonts/FontMatcherTests.cs covers "Segoe UI Semibold"-style GDI families, typographic families, full-name and PostScript matches, bold-italic fallbacks and tie ordering.

#### T12.02.06 — Font slots and theme script fonts

- Status: done
- Estimate: M
- Depends on: T12.02.05
- Spec: FR-LYT-060, FR-LYT-061, FR-LYT-062
- Files: src/PowerSharp.Text/Fonts/FontSlotClassifier.cs, src/PowerSharp.Text/Fonts/ThemeScriptMap.cs
- Done when: Characters are classified into slots by chapter 12 §6.4.2 using the generated tables and run languages, and empty theme typefaces resolve through the script map of §6.4.3 including `Viet` and `Uigh`.
- Tests: tests/PowerSharp.Text.Tests/Fonts/FontSlotTests.cs covers each rule including ambiguous-width punctuation in Japanese runs, digits in Arabic runs, and every script-map branch.

#### T12.02.07 — Substitution, defaults and reports

- Status: done
- Estimate: M
- Depends on: T12.02.05
- Spec: FR-LYT-065, FR-LYT-066, FR-LYT-073, FR-LYT-074
- Files: src/PowerSharp.Text/Fonts/FontResolver.cs, src/PowerSharp.Text/Fonts/BuiltInSubstitutions.cs, src/PowerSharp.Text/Fonts/FontSubstitutionInfo.cs
- Done when: Resolution applies `Always` rules, lookup, `WhenMissing` rules, the built-in table of chapter 12 §6.6 and slot defaults in order, records `FontSubstitutionInfo` with reasons, and caches results per key and provider version.
- Tests: tests/PowerSharp.Text.Tests/Fonts/FontResolverTests.cs covers each step, Calibri to Carlito with only Carlito installed, an `Always` rule overriding an installed font, and cache invalidation on provider change.

#### T12.02.08 — Per-cluster fallback, emoji and symbol fonts

- Status: done
- Estimate: M
- Depends on: T12.02.07, T12.03.07
- Spec: FR-LYT-067..072
- Files: src/PowerSharp.Text/Fonts/FontFallback.cs, src/PowerSharp.Text/Fonts/BuiltInFallbacks.cs, src/PowerSharp.Text/Fonts/SymbolFontRemapping.cs, src/PowerSharp.Text/Fonts/Data/WingdingsToUnicode.json
- Done when: Clusters not fully covered go through caller rules, built-in chains (chapter 12 §6.7, ordered by language), any covering face and `.notdef`; fallback faces match the requested style; emoji sequences prefer colour emoji fonts unless ending in U+FE0E; symbol fonts use the PUA mapping and the team-authored Wingdings, Webdings and Symbol remapping table when missing.
- Tests: tests/PowerSharp.Text.Tests/Fonts/FontFallbackTests.cs covers Arabic in a Latin font, a ZWJ emoji sequence, text-presentation selectors, a missing Wingdings bullet becoming U+25AA, and the `.notdef` last resort.

### S12.07 — Unicode data generation and core subset

- Status: todo
- Milestone: M1
- Priority: P0
- Depends on: S02.01, T36.01.01
- Spec: FR-LYT-100, FR-LYT-101, NFR-LYT-011
- Story: As an implementer of text features, I want Unicode property tables generated from the pinned UCD at build time, with a small subset available to the document core, so that every algorithm uses the same current Unicode data on every platform.
- Acceptance criteria:
  1. The generator reads UCD 17.0 or later verified by SHA-256 and produces byte-identical tables on every run.
  2. `PowerSharp.Primitives` gets the core subset and `PowerSharp.Text` the full set within their size budgets.

#### T12.07.01 — UnicodeGen input pipeline

- Status: done
- Estimate: M
- Depends on: none
- Spec: FR-LYT-100
- Files: tools/UnicodeGen/UnicodeGen.cs, tools/UnicodeGen/UcdParsers.cs, eng/unicode/versions.json, eng/unicode/README.md
- Done when: A file-based C# tool loads the UCD files listed in chapter 12 §6.3 from `eng/unicode/<version>/` (fetched once and verified by SHA-256) and parses them into property maps; the README documents how to adopt a new Unicode version.
- Tests: tests/PowerSharp.Tools.Tests/UnicodeGenParserTests.cs parses fixture excerpts of each file format.

#### T12.07.02 — Table emitter and build integration

- Status: done
- Estimate: M
- Depends on: T12.07.01
- Spec: FR-LYT-100, NFR-LYT-011
- Files: tools/UnicodeGen/TrieBuilder.cs, eng/Unicode.targets, Directory.Build.targets
- Done when: Properties are packed into two-stage tries emitted as C# sources and binary resources; an MSBuild target regenerates when inputs change; CI fails when committed output differs from regeneration; sizes stay within NFR-LYT-011.
- Tests: tests/PowerSharp.Tools.Tests/TrieBuilderTests.cs checks lookups against the source maps for every code point; CI determinism job.

#### T12.07.03 — Core subset in PowerSharp.Primitives

- Status: done
- Estimate: S
- Depends on: T12.07.02
- Spec: FR-LYT-100, FR-LYT-101
- Files: src/PowerSharp.Primitives/Unicode/Generated/CoreUnicodeData.g.cs, src/PowerSharp.Primitives/Unicode/CoreUnicode.cs
- Done when: General_Category, Script, East_Asian_Width, Default_Ignorable_Code_Point and the font-slot classifier are available to the document core with `UnicodeVersion`.
- Tests: tests/PowerSharp.Primitives.Tests/Unicode/CoreUnicodeTests.cs spot-checks properties against the UCD for 1,000 sampled code points.

#### T12.07.04 — Full property set in PowerSharp.Text

- Status: done
- Estimate: M
- Depends on: T12.07.02
- Spec: FR-LYT-101
- Files: src/PowerSharp.Text/Unicode/Generated/UnicodeData.g.cs, src/PowerSharp.Text/Unicode/UnicodeData.cs
- Done when: Every property of the full set in chapter 12 §6.3 has a typed lookup.
- Tests: tests/PowerSharp.Text.Tests/Unicode/UnicodeDataTests.cs compares every property for every code point with the parsed UCD in a slow test.

### S12.03 — Unicode algorithms

- Status: todo
- Milestone: M2
- Priority: P0
- Depends on: S12.07
- Spec: FR-LYT-102..114, FR-LYT-117
- Story: As a layout developer, I want complete, conformant bidi, line-breaking, segmentation, script, vertical-orientation, emoji and normalization algorithms with PowerPoint's line-breaking tailorings, so that every script lays out correctly.
- Acceptance criteria:
  1. UAX #9, #14, #29 and #15 pass 100 % of their conformance files; emoji sequences match `emoji-test.txt`.
  2. `eaLnBrk`, `latinLnBrk`, kinsoku and hanging punctuation tailor break opportunities as chapter 12 §6.9 says.

#### T12.03.01 — Bidi explicit levels and isolates

- Status: done
- Estimate: M
- Depends on: T12.07.04
- Spec: FR-LYT-102, FR-LYT-103, FR-LYT-105
- Files: src/PowerSharp.Text/Unicode/Bidi/BidiParagraph.cs, src/PowerSharp.Text/Unicode/Bidi/ExplicitLevels.cs
- Done when: Rules X1–X10 (embeddings, overrides, isolates, depth 125 with overflow counters) compute levels with the base direction given or from P2/P3 on request; run-level RTL flags enter as RLE embeddings.
- Tests: tests/PowerSharp.Text.Tests/Unicode/Bidi/ExplicitLevelTests.cs covers nested isolates, depth overflow and the base-direction modes.

#### T12.03.02 — Bidi weak, neutral and implicit rules

- Status: done
- Estimate: M
- Depends on: T12.03.01
- Spec: FR-LYT-102
- Files: src/PowerSharp.Text/Unicode/Bidi/WeakTypes.cs, src/PowerSharp.Text/Unicode/Bidi/PairedBrackets.cs, src/PowerSharp.Text/Unicode/Bidi/ImplicitLevels.cs
- Done when: W1–W7, N0 (with canonical bracket equivalents), N1–N2 and I1–I2 resolve levels per isolating run sequence.
- Tests: tests/PowerSharp.Text.Tests/Unicode/Bidi/ResolutionTests.cs covers numbers, brackets and neutrals in mixed text.

#### T12.03.03 — Bidi line reordering and conformance

- Status: done
- Estimate: M
- Depends on: T12.03.02
- Spec: FR-LYT-102, FR-LYT-104
- Files: src/PowerSharp.Text/Unicode/Bidi/LineReordering.cs, tests/PowerSharp.Text.Tests/Unicode/Bidi/BidiConformanceTests.cs
- Done when: L1 (trailing white space, separators, isolates), L2 and mirroring data for L4 apply per line, and `BidiTest.txt` and `BidiCharacterTest.txt` pass completely.
- Tests: tests/PowerSharp.Text.Tests/Unicode/Bidi/BidiConformanceTests.cs runs both files.

#### T12.03.04 — Line breaking

- Status: done
- Estimate: L
- Depends on: T12.07.04
- Spec: FR-LYT-106
- Files: src/PowerSharp.Text/Unicode/LineBreaking/LineBreakEnumerator.cs, src/PowerSharp.Text/Unicode/LineBreaking/LineBreakRules.cs
- Done when: Rules LB1–LB31 of the matching UAX #14 revision are implemented as a state machine with lookbehind where the rules need it, and `LineBreakTest.txt` passes completely with default tailoring.
- Tests: tests/PowerSharp.Text.Tests/Unicode/LineBreaking/LineBreakConformanceTests.cs.

#### T12.03.05 — PowerPoint line-breaking tailorings

- Status: done
- Estimate: M
- Depends on: T12.03.04
- Spec: FR-LYT-107
- Files: src/PowerSharp.Text/Unicode/LineBreaking/LineBreakTailoring.cs, src/PowerSharp.Text/Unicode/LineBreaking/KinsokuSet.cs
- Done when: `eaLnBrk = false`, `latinLnBrk = true`, `p:kinsoku` sets (CL and OP re-classing by language), the CJ resolution mode, hanging-punctuation candidates and the special characters of chapter 12 §6.9.5 change opportunities as specified.
- Tests: tests/PowerSharp.Text.Tests/Unicode/LineBreaking/TailoringTests.cs covers each tailoring with Japanese, Chinese, Korean and Latin samples and a custom kinsoku entry.

#### T12.03.06 — Scripts, vertical orientation and East Asian width

- Status: done
- Estimate: M
- Depends on: T12.07.04
- Spec: FR-LYT-108, FR-LYT-110, FR-LYT-113
- Files: src/PowerSharp.Text/Unicode/ScriptItemizer.cs, src/PowerSharp.Text/Unicode/VerticalOrientation.cs
- Done when: Script runs use Script_Extensions, resolve Common and Inherited to the surrounding script and keep paired punctuation with its opening character; vertical orientation and East Asian width lookups exist.
- Tests: tests/PowerSharp.Text.Tests/Unicode/ScriptItemizerTests.cs covers mixed Latin, Greek, Arabic and Han text with brackets and combining marks.

#### T12.03.07 — Graphemes, words and emoji sequences

- Status: done
- Estimate: M
- Depends on: T12.07.04
- Spec: FR-LYT-109, FR-LYT-111
- Files: src/PowerSharp.Text/Unicode/Segmentation/GraphemeEnumerator.cs, src/PowerSharp.Text/Unicode/Segmentation/WordBoundaryEnumerator.cs, src/PowerSharp.Text/Unicode/Segmentation/EmojiSequenceEnumerator.cs
- Done when: Extended grapheme clusters (with the Indic conjunct rule), word boundaries and emoji sequences (keycap, modifier, flag, tag, ZWJ) with presentation are enumerated; `GraphemeBreakTest.txt` and `WordBreakTest.txt` pass and every fully-qualified sequence of `emoji-test.txt` is one cluster.
- Tests: tests/PowerSharp.Text.Tests/Unicode/Segmentation/SegmentationConformanceTests.cs.

#### T12.03.08 — Normalization and case mapping

- Status: done
- Estimate: M
- Depends on: T12.07.04
- Spec: FR-LYT-112, FR-LYT-114, FR-LYT-117
- Files: src/PowerSharp.Text/Unicode/Normalizer.cs, src/PowerSharp.Text/Unicode/CaseMapping.cs
- Done when: NFC, NFD, NFKC and NFKD (with Hangul algorithmic composition and compatibility decompositions for importers) and full case mapping with `SpecialCasing.txt` conditions (final sigma, Turkish and Azerbaijani I, Lithuanian) exist; `NormalizationTest.txt` passes for all four forms.
- Tests: tests/PowerSharp.Text.Tests/Unicode/NormalizationConformanceTests.cs and CaseMappingTests.cs.

### S12.04 — OpenType shaping core

- Status: todo
- Milestone: M2
- Priority: P0
- Depends on: S12.01, S12.03
- Spec: FR-LYT-140..150, FR-LYT-152, FR-LYT-153
- Story: As a layout developer, I want a deterministic OpenType shaping engine with GSUB, GPOS and the default shaper, so that Latin, Greek, Cyrillic, CJK and symbols shape exactly as the font intends.
- Acceptance criteria:
  1. All GSUB and GPOS lookup types and flags work, features are chosen by script and language, and clusters map back to UTF-16 ranges.
  2. Legacy kerning, fallback mark positioning and ligature control behave as chapter 12 §6.10 says.
  3. Hostile fonts cannot make shaping run unbounded.

#### T12.04.01 — Shaping buffer, mapping and clusters

- Status: done
- Estimate: M
- Depends on: T12.01.08, T12.03.08
- Spec: FR-LYT-140, FR-LYT-141, FR-LYT-149
- Files: src/PowerSharp.Text/Shaping/ShapingBuffer.cs, src/PowerSharp.Text/Shaping/TextShaper.cs, src/PowerSharp.Text/Shaping/ShapedText.cs, src/PowerSharp.Text/Shaping/NormalizationStage.cs
- Done when: The buffer holds glyph infos and positions with cluster values; the normalization and mapping stages (with variation selectors and mirroring at odd levels) run before shaper stages; clusters are monotonic and merged to graphemes.
- Tests: tests/PowerSharp.Text.Tests/Shaping/ShapingBufferTests.cs covers decomposed and precomposed input, variation sequences, mirrored brackets and cluster maps.

#### T12.04.02 — Script, language and feature selection

- Status: done
- Estimate: M
- Depends on: T12.04.01
- Spec: FR-LYT-144, FR-LYT-145
- Files: src/PowerSharp.Text/Shaping/ScriptTags.cs, src/PowerSharp.Text/Shaping/LanguageSystemTags.g.cs, src/PowerSharp.Text/Shaping/FeaturePlan.cs, tools/UnicodeGen/OpenTypeTagsGen.cs
- Done when: ISO 15924 to OpenType script tags (new Indic tags preferred) and BCP 47 to language-system tags (generated from the OpenType registry) are mapped; the feature plan collects lookups per stage with `DFLT`/default fallbacks and required features.
- Tests: tests/PowerSharp.Text.Tests/Shaping/FeaturePlanTests.cs covers `tr` (TRK), `sr` (SRB), Devanagari tag selection and a font without the requested language system.

#### T12.04.03 — GSUB lookups

- Status: done
- Estimate: L
- Depends on: T12.04.02
- Spec: FR-LYT-142
- Files: src/PowerSharp.Text/Shaping/Gsub/GsubApplier.cs, src/PowerSharp.Text/Shaping/Layout/ContextMatcher.cs, src/PowerSharp.Text/Shaping/Layout/LookupFlags.cs
- Done when: Types 1–8 apply with every lookup flag and mark filtering set, contextual lookups nest up to `Shaping.MaxNestingLevel`, and ligatures record component positions for mark attachment.
- Tests: tests/PowerSharp.Text.Tests/Shaping/GsubTests.cs uses purpose-built test fonts (one per lookup type and flag) and asserts glyph sequences.

#### T12.04.04 — GPOS lookups

- Status: done
- Estimate: L
- Depends on: T12.04.03
- Spec: FR-LYT-143
- Files: src/PowerSharp.Text/Shaping/Gpos/GposApplier.cs, src/PowerSharp.Text/Shaping/Gpos/AnchorResolver.cs
- Done when: Types 1–9 apply (pairs in both formats, cursive chains, mark-to-base, mark-to-ligature by component, mark-to-mark, contexts, extensions) with device tables ignored and variation-index deltas applied.
- Tests: tests/PowerSharp.Text.Tests/Shaping/GposTests.cs uses test fonts per lookup type and asserts positions.

#### T12.04.05 — Legacy kerning, fallback marks and default ignorables

- Status: done
- Estimate: M
- Depends on: T12.04.04
- Spec: FR-LYT-146, FR-LYT-147
- Files: src/PowerSharp.Text/Shaping/LegacyKern.cs, src/PowerSharp.Text/Shaping/FallbackMarkPositioning.cs, src/PowerSharp.Text/Shaping/DefaultIgnorables.cs
- Done when: The `kern` table applies when GPOS has no `kern` for the script; unpositioned marks are placed per chapter 12 §6.10.4; default-ignorable code points become zero-advance invisible glyphs.
- Tests: tests/PowerSharp.Text.Tests/Shaping/FallbackPositioningTests.cs covers a kern-table-only font, stacked combining marks in a font without GPOS and ZWJ/ZWNJ visibility.

#### T12.04.06 — Ligature control, small caps, kerning threshold and vertical alternates

- Status: done
- Estimate: S
- Depends on: T12.04.03
- Spec: FR-LYT-145, FR-LYT-148, FR-LYT-152
- Files: src/PowerSharp.Text/Shaping/FeatureSettings.cs
- Done when: `DisableLigatures` and non-zero character spacing switch off optional ligatures only; `smcp` turns on for small caps when present; `kern` follows the kerning threshold; `vert` and `vrt2` apply in vertical runs.
- Tests: tests/PowerSharp.Text.Tests/Shaping/FeatureSettingsTests.cs covers each switch with a font that has `liga`, `smcp` and `vert`.

#### T12.04.07 — Safe-to-break flags and operation limits

- Status: done
- Estimate: M
- Depends on: T12.04.04
- Spec: FR-LYT-150, FR-LYT-153
- Files: src/PowerSharp.Text/Shaping/SafeToBreak.cs, src/PowerSharp.Text/Shaping/ShapingLimits.cs
- Done when: Glyphs carry `UnsafeToBreak` and `UnsafeToConcat` where a break would change shaping; shaping stops with PS1220 and an unshaped fallback when operations exceed `Shaping.MaxOperationsFactor` or the buffer exceeds `Shaping.MaxBufferFactor`.
- Tests: tests/PowerSharp.Text.Tests/Shaping/SafeToBreakTests.cs compares reshaping at every break with the flags; a malicious recursive-lookup font hits the limit.

### S12.08 — Complex-script shapers

- Status: todo
- Milestone: M2
- Priority: P0
- Depends on: S12.04
- Spec: FR-LYT-116, FR-LYT-170..178
- Story: As a user writing Arabic, Hebrew, Indic, Southeast Asian or Korean text or emoji, I want correct joining, reordering, mark placement and word breaking, so that my slides read correctly.
- Acceptance criteria:
  1. Each shaper of chapter 12 §6.10.2 passes its part of the shaping expectation suite.
  2. Thai, Lao, Khmer and Myanmar text breaks at dictionary word boundaries.

#### T12.08.01 — Arabic shaper

- Status: done
- Estimate: L
- Depends on: T12.04.04
- Spec: FR-LYT-170
- Files: src/PowerSharp.Text/Shaping/Shapers/ArabicShaper.cs, src/PowerSharp.Text/Shaping/Shapers/ArabicJoining.cs
- Done when: Joining analysis (Joining_Type, ZWJ, ZWNJ, transparent marks) selects `isol`, `fina`, `fin2`, `fin3`, `medi`, `med2`, `init`, then `rlig`, `calt`, `mset` apply, and UTR #53 mark reordering runs, for every script of the Arabic shaper.
- Tests: tests/PowerSharp.Text.Tests/Shaping/Shapers/ArabicShaperTests.cs covers lam-alef, Syriac final forms, N'Ko and mark reordering.

#### T12.08.02 — Mongolian variation selectors and Hebrew composition

- Status: done
- Estimate: S
- Depends on: T12.08.01
- Spec: FR-LYT-171, FR-LYT-172
- Files: src/PowerSharp.Text/Shaping/Shapers/MongolianSupport.cs, src/PowerSharp.Text/Shaping/Shapers/HebrewShaper.cs
- Done when: Mongolian free variation selectors select variants through `cmap` 14 or GSUB, and Hebrew composes presentation forms when the font lacks mark positioning.
- Tests: tests/PowerSharp.Text.Tests/Shaping/Shapers/HebrewMongolianTests.cs.

#### T12.08.03 — Indic syllables and reordering

- Status: done
- Estimate: L
- Depends on: T12.04.04
- Spec: FR-LYT-173
- Files: src/PowerSharp.Text/Shaping/Shapers/Indic/IndicSyllableMachine.cs, src/PowerSharp.Text/Shaping/Shapers/Indic/IndicReordering.cs, src/PowerSharp.Text/Shaping/Shapers/Indic/IndicCategories.g.cs
- Done when: Syllables are identified per script from the generated categories, base consonants and reph are found, pre-base matras and halants reorder, and broken clusters get U+25CC.
- Tests: tests/PowerSharp.Text.Tests/Shaping/Shapers/IndicReorderingTests.cs covers Devanagari, Bengali, Tamil and Malayalam syllables.

#### T12.08.04 — Indic features and script versions

- Status: done
- Estimate: M
- Depends on: T12.08.03
- Spec: FR-LYT-173
- Files: src/PowerSharp.Text/Shaping/Shapers/Indic/IndicShaper.cs
- Done when: The feature sequence of the Microsoft Indic specifications applies with old (`deva`) and new (`dev2`) script-tag behaviours for all nine scripts.
- Tests: tests/PowerSharp.Text.Tests/Shaping/Shapers/IndicShaperTests.cs compares glyph output for old-spec and new-spec fonts.

#### T12.08.05 — Khmer and Myanmar shapers

- Status: done
- Estimate: M
- Depends on: T12.08.03
- Spec: FR-LYT-174
- Files: src/PowerSharp.Text/Shaping/Shapers/KhmerShaper.cs, src/PowerSharp.Text/Shaping/Shapers/MyanmarShaper.cs
- Done when: Both shapers implement their Microsoft specifications (syllables, reordering, feature order).
- Tests: tests/PowerSharp.Text.Tests/Shaping/Shapers/KhmerMyanmarTests.cs.

#### T12.08.06 — Universal Shaping Engine

- Status: done
- Estimate: L
- Depends on: T12.08.03
- Spec: FR-LYT-175
- Files: src/PowerSharp.Text/Shaping/Shapers/Use/UseShaper.cs, src/PowerSharp.Text/Shaping/Shapers/Use/UseCategories.g.cs, tools/UnicodeGen/UseCategoriesGen.cs
- Done when: USE categories are generated from the UCD and the specification's overrides, clusters are found, reordering and the USE feature stages apply for the scripts the specification lists.
- Tests: tests/PowerSharp.Text.Tests/Shaping/Shapers/UseShaperTests.cs covers Balinese, Javanese, Tibetan and Tai Tham samples.

#### T12.08.07 — Hangul, Thai, Lao and emoji sequences

- Status: done
- Estimate: M
- Depends on: T12.04.04, T12.03.07
- Spec: FR-LYT-176, FR-LYT-177, FR-LYT-178
- Files: src/PowerSharp.Text/Shaping/Shapers/HangulShaper.cs, src/PowerSharp.Text/Shaping/Shapers/ThaiShaper.cs, src/PowerSharp.Text/Shaping/EmojiShaping.cs
- Done when: Hangul jamo compose or use `ljmo`/`vjmo`/`tjmo`; SARA AM decomposes when needed; emoji ZWJ, modifier, keycap, tag and flag sequences shape as single clusters or fall back to components.
- Tests: tests/PowerSharp.Text.Tests/Shaping/Shapers/HangulThaiEmojiTests.cs.

#### T12.08.08 — Dictionary word segmentation for SA scripts

- Status: done
- Estimate: M
- Depends on: T12.03.04
- Spec: FR-LYT-116
- Files: src/PowerSharp.Text/Unicode/LineBreaking/DictionarySegmenter.cs, tools/UnicodeGen/DictionaryGen.cs, eng/dictionaries/versions.json
- Done when: Word lists for Thai, Lao, Khmer and Myanmar from Unicode-licensed sources are compiled at build time into compact tries, and SA sequences are segmented by longest-match with grapheme fallback, feeding break opportunities to UAX #14 (packaging per open question 9).
- Tests: tests/PowerSharp.Text.Tests/Unicode/LineBreaking/DictionarySegmenterTests.cs asserts word boundaries for sample sentences in each script.

### S12.05 — Paragraph layout engine

- Status: todo
- Milestone: M2
- Priority: P0
- Depends on: S12.02, S12.04, S11.03
- Spec: FR-LYT-190..195, FR-LYT-197..203, FR-LYT-205..212, FR-LYT-214, IR-LYT-003
- Story: As a rendering developer, I want paragraphs laid out with PowerPoint's itemization, line breaking, tabs, indents, bullets, line metrics, spacing, alignment and bidi, so that slides look the way PowerPoint draws them.
- Acceptance criteria:
  1. `TextLayoutInput` is built from effective values for every property, and layout output is bit-identical on every RID.
  2. Lines, tabs, indents, bullets, spacing and alignment follow chapter 12 §6.11 with the calibration constants of §6.21.
  3. Inline objects and the text-transform hook work, with results mapped to model offsets.

#### T12.05.01 — Layout input model and builder

- Status: done
- Estimate: M
- Depends on: T12.02.04, T11.05.02
- Spec: FR-LYT-190, IR-LYT-003
- Files: src/PowerSharp.Text/Layout/TextLayoutInput.cs, src/PowerSharp.Text/Layout/LayoutStyles.cs, src/PowerSharp.Rendering/Text/TextLayoutInputBuilder.cs
- Done when: The format-neutral input records of chapter 12 §3.4 exist in `PowerSharp.Text`, and `PowerSharp.Rendering` builds them from `EffectiveRunProperties`, `EffectiveParagraphProperties`, `EffectiveBullet` and `EffectiveTextBodyProperties`, with field values evaluated through the [11] field evaluator and math items as inline objects.
- Tests: tests/PowerSharp.Rendering.Tests/Text/TextLayoutInputBuilderTests.cs asserts the input built for the inheritance-matrix fixtures, field values with a fixed clock and an inline object for a math item.

#### T12.05.02 — Itemization, caps and font resolution per item

- Status: done
- Estimate: M
- Depends on: T12.05.01, T12.02.08, T12.03.06, T12.04.06
- Spec: FR-LYT-191, FR-LYT-192
- Files: src/PowerSharp.Text/Layout/Itemizer.cs, src/PowerSharp.Text/Layout/CapsTransform.cs
- Done when: Items split at bidi level, script, slot, resolved face, size, shaping style, language and orientation; caps transformation runs before shaping with offset maps back to the model.
- Tests: tests/PowerSharp.Text.Tests/Layout/ItemizerTests.cs covers mixed-script, mixed-direction and fallback-split paragraphs and German `ß` under caps all.

#### T12.05.03 — Line breaking and character spacing

- Status: done
- Estimate: M
- Depends on: T12.05.02, T12.03.05, T12.04.07
- Spec: FR-LYT-193, FR-LYT-194, FR-LYT-195
- Files: src/PowerSharp.Text/Layout/LineBreaker.cs, src/PowerSharp.Text/Layout/CharacterSpacing.cs
- Done when: Greedy first-fit breaking uses tailored opportunities and per-line available widths, trailing white space hangs, `wrap="none"` disables wrapping, emergency breaks fall back to graphemes with PS1213, and character spacing follows chapter 12 §6.11.3.
- Tests: tests/PowerSharp.Text.Tests/Layout/LineBreakerTests.cs asserts line ranges for Latin, CJK, long-word and no-wrap fixtures.

#### T12.05.04 — Tabs and indents

- Status: done
- Estimate: M
- Depends on: T12.05.03
- Spec: FR-LYT-197, FR-LYT-198
- Files: src/PowerSharp.Text/Layout/TabLayout.cs, src/PowerSharp.Text/Layout/Indents.cs
- Done when: Explicit and default tab stops in both directions, the four alignments (decimal using `.` or the language's separator), the beyond-line rule, and first-line, hanging and right indents follow chapter 12 §6.11.5–§6.11.6.
- Tests: tests/PowerSharp.Text.Tests/Layout/TabLayoutTests.cs covers each alignment, RTL tabs and hanging indents.

#### T12.05.05 — Bullets and automatic-number labels

- Status: done
- Estimate: M
- Depends on: T12.05.04, T11.06.01, T11.06.02, T11.06.05, T11.06.06
- Spec: FR-LYT-199
- Files: src/PowerSharp.Text/Layout/BulletLayout.cs
- Done when: Character, number and picture bullets are sized, resolved, positioned and coloured per chapter 12 §6.11.7, on the start side for RTL paragraphs, excluded from justification, with labels from the [11] formatter for all 41 schemes.
- Tests: tests/PowerSharp.Text.Tests/Layout/BulletLayoutTests.cs covers follow-text and explicit sizes, a picture bullet, a bullet wider than its hanging indent and an RTL list.

#### T12.05.06 — Line metrics and paragraph spacing

- Status: done
- Estimate: M
- Depends on: T12.05.03
- Spec: FR-LYT-200, FR-LYT-201, FR-LYT-205, FR-LYT-208, FR-LYT-209
- Files: src/PowerSharp.Text/Layout/LineMetrics.cs, src/PowerSharp.Text/Layout/ParagraphSpacing.cs, src/PowerSharp.Text/Layout/Compatibility/LayoutCompatibilityProfile.cs
- Done when: Line heights, baselines, percentage and exact spacing, space before and after, mixed-size alignment by `fontAlgn` and `BASE`, break-only lines and empty paragraphs follow chapter 12 §6.11.2, §6.11.4 and §6.11.9 using constants loaded from the compatibility profile.
- Tests: tests/PowerSharp.Text.Tests/Layout/LineMetricsTests.cs asserts baselines for single, 150 %, 70 % and exact spacing and mixed sizes.

#### T12.05.07 — Alignment, justification and bidi per line

- Status: done
- Estimate: M
- Depends on: T12.05.06, T12.03.03
- Spec: FR-LYT-202, FR-LYT-203, FR-LYT-206, FR-LYT-212
- Files: src/PowerSharp.Text/Layout/LineAligner.cs, src/PowerSharp.Text/Layout/Justifier.cs, src/PowerSharp.Text/Layout/VisualOrder.cs
- Done when: Left, centre, right, `just`, `dist`, `thaiDist` and `justLow` behave per chapter 12 §6.11.8, lines reorder visually after breaking, and hanging punctuation hangs at line ends.
- Tests: tests/PowerSharp.Text.Tests/Layout/AlignmentTests.cs covers each alignment in LTR and RTL, CJK inter-character justification and hanging `。`.

#### T12.05.08 — Inline objects, transform hook and determinism

- Status: done
- Estimate: M
- Depends on: T12.05.07
- Spec: FR-LYT-207, FR-LYT-210, FR-LYT-211, FR-LYT-214
- Files: src/PowerSharp.Text/Layout/InlineObjects.cs, src/PowerSharp.Text/Layout/ITextTransform.cs, src/PowerSharp.Text/Layout/TateChuYoko.cs, src/PowerSharp.Text/Layout/TextLayoutEngine.cs
- Done when: Inline objects are unbreakable clusters with provider metrics; `ITextTransform` lays out transformed text with an offset map back to the model; `kumimoji` digit runs lay out horizontally in vertical text; `TextLayoutEngine.Layout` is deterministic.
- Tests: tests/PowerSharp.Text.Tests/Layout/InlineObjectTests.cs and TextTransformTests.cs (a 1.4× pseudo-localization transform maps hit-test results back), plus a determinism test hashing layouts across runs.

### S12.09 — Text box layout

- Status: todo
- Milestone: M2
- Priority: P0
- Depends on: T12.05.06, S09.03
- Spec: FR-LYT-240..248, RR-LYT-004, RR-LYT-015
- Story: As a rendering developer, I want text placed in its shape exactly as PowerPoint places it — insets, anchoring, overflow, columns, vertical modes and rotation — so that every text box lines up.
- Acceptance criteria:
  1. Anchoring and overflow follow chapter 12 §6.12.1–§6.12.2, and overflow is reported.
  2. Columns, the seven vertical modes, body rotation and upright text produce the frames of §6.12.3–§6.12.5.

#### T12.09.01 — Text area, anchoring and anchor centre

- Status: done
- Estimate: M
- Depends on: T12.05.06
- Spec: FR-LYT-240, FR-LYT-241, FR-LYT-242
- Files: src/PowerSharp.Text/Layout/TextBoxLayout.cs, src/PowerSharp.Rendering/Text/TextRectangleProvider.cs
- Done when: The text area comes from the geometry's text rectangle ([09]) minus insets, zero or negative areas are handled, and top, middle, bottom, `just`, `dist` and `anchorCtr` place the block.
- Tests: tests/PowerSharp.Text.Tests/Layout/AnchoringTests.cs covers each anchor, anchor centre and a degenerate area.

#### T12.09.02 — Overflow modes and overflow reports

- Status: done
- Estimate: M
- Depends on: T12.09.01
- Spec: FR-LYT-243, FR-LYT-244, FR-LYT-248, RR-LYT-004, RR-LYT-015
- Files: src/PowerSharp.Text/Layout/Overflow.cs
- Done when: `overflow`, `clip` and `ellipsis` vertically, `overflow` and `clip` horizontally behave per chapter 12 §6.12.2, and `OverflowInfo` reports fit, amount, hidden lines and first hidden offset.
- Tests: tests/PowerSharp.Text.Tests/Layout/OverflowTests.cs covers each mode with each anchor and ellipsis fitting.

#### T12.09.03 — Columns

- Status: done
- Estimate: S
- Depends on: T12.09.01
- Spec: FR-LYT-245
- Files: src/PowerSharp.Text/Layout/ColumnLayout.cs
- Done when: Columns divide the area with spacing, fill sequentially (reversed with `rtlCol`) and anchor per the calibration constant.
- Tests: tests/PowerSharp.Text.Tests/Layout/ColumnLayoutTests.cs.

#### T12.09.04 — Vertical text modes

- Status: done
- Estimate: L
- Depends on: T12.09.01, T12.03.06
- Spec: FR-LYT-246
- Files: src/PowerSharp.Text/Layout/VerticalLayout.cs
- Done when: `vert`, `vert270`, `eaVert`, `mongolianVert`, `wordArtVert` and `wordArtVertRtl` lay out per chapter 12 §6.12.4 with vertical metrics and orientation rules, returning `FrameTransform`.
- Tests: tests/PowerSharp.Text.Tests/Layout/VerticalLayoutTests.cs asserts glyph positions and orientations for Japanese with Latin and digits in each mode.

#### T12.09.05 — Body rotation and upright text

- Status: done
- Estimate: S
- Depends on: T12.09.01
- Spec: FR-LYT-247
- Files: src/PowerSharp.Text/Layout/FrameTransform.cs
- Done when: `rot` rotates the frame about the text rectangle centre and `upright` counter-rotates the shape rotation.
- Tests: tests/PowerSharp.Text.Tests/Layout/FrameTransformTests.cs.

### S12.10 — Autofit and the text-fit service

- Status: todo
- Milestone: M2
- Priority: P0
- Depends on: T12.05.06, S01.09, S21.02
- Spec: FR-LYT-260..267
- Story: As a template user, I want shrink-on-overflow and resize-shape-to-fit to behave and save exactly like PowerPoint, so that placeholders filled by code look right and PowerPoint keeps the same values.
- Acceptance criteria:
  1. Declared `normAutofit` values render as PowerPoint renders them.
  2. Recomputed values follow the step search of chapter 12 §6.13.1 and match stored values for 95 % of corpus bodies.
  3. The save-time service writes values only for bodies that need them.

#### T12.10.01 — Applying declared normal autofit

- Status: done
- Estimate: S
- Depends on: T12.05.06
- Spec: FR-LYT-260, FR-LYT-263
- Files: src/PowerSharp.Text/Layout/AutofitScaling.cs
- Done when: Declared `fontScale` scales run and bullet sizes (with `AutofitSizeRounding`) and point spacing, and `lnSpcReduction` reduces line spacing per chapter 12 §6.13.2.
- Tests: tests/PowerSharp.Text.Tests/Layout/AutofitScalingTests.cs.

#### T12.10.02 — Normal autofit search

- Status: done
- Estimate: M
- Depends on: T12.10.01, T12.09.02
- Spec: FR-LYT-261, FR-LYT-262
- Files: src/PowerSharp.Text/Layout/NormalAutofitSearch.cs
- Done when: The search walks the step table with shaping reuse, returns the first fitting pair, reports PS1214 at the minimum, and runs for layout-dirty bodies at render time without changing the model.
- Tests: tests/PowerSharp.Text.Tests/Layout/NormalAutofitSearchTests.cs covers fitting, each step boundary and the minimum.

#### T12.10.03 — Shape autofit

- Status: done
- Estimate: M
- Depends on: T12.09.01
- Spec: FR-LYT-264
- Files: src/PowerSharp.Text/Layout/ShapeAutofit.cs, src/PowerSharp.Rendering/Text/ShapeAutofitGeometry.cs
- Done when: Required text-rectangle sizes (height, and width for no-wrap) convert to shape extents through the geometry's text-rectangle formula with the fixed edge per anchor and the rotation centre kept, rounded to EMU.
- Tests: tests/PowerSharp.Rendering.Tests/Text/ShapeAutofitTests.cs covers each anchor, a rotated shape and a non-rectangular preset.

#### T12.10.04 — Text-fit service and recompute

- Status: done
- Estimate: M
- Depends on: T12.10.02, T12.10.03
- Spec: FR-LYT-265, FR-LYT-266
- Files: src/PowerSharp.Rendering/Text/TextFitService.cs, src/PowerSharp.Rendering/RenderingLayoutServices.cs, src/PowerSharp.Rendering/Text/AutofitExtensions.cs
- Done when: `ITextFitService` writes new values or extents at save for layout-dirty autofit bodies (all with `RecomputeAutofit = Always`), and `RecomputeAutofit()` writes them on demand.
- Tests: tests/PowerSharp.Rendering.Tests/Text/TextFitServiceTests.cs saves edited and unedited decks and asserts which bodies changed.

#### T12.10.05 — Fit helpers

- Status: done
- Estimate: S
- Depends on: T12.10.02
- Spec: FR-LYT-267
- Files: src/PowerSharp.Rendering/Text/FitHelpers.cs
- Done when: `FindMaxFontSize` (0.5 pt steps, binary search) and `EstimateCapacity` (characters and lines at the effective size for a sample) exist for TemplateView and agents.
- Tests: tests/PowerSharp.Rendering.Tests/Text/FitHelperTests.cs.

### S12.11 — Text warp

- Status: todo
- Milestone: M2
- Priority: P0
- Depends on: S09.03
- Spec: FR-LYT-280..283, RR-LYT-005
- Story: As a designer, I want WordArt transforms rendered like PowerPoint's, so that warped titles survive conversion.
- Acceptance criteria:
  1. All 41 presets evaluate with their adjustments and map text through their envelopes.
  2. Warped text is emitted as outlines with its source text for exporters.

#### T12.11.01 — Warp preset definitions

- Status: done
- Estimate: M
- Depends on: none
- Spec: FR-LYT-280
- Files: src/PowerSharp.Rendering/Text/Warp/presetTextWarpDefinitions.xml, src/PowerSharp.Rendering/Text/Warp/WarpPresets.cs
- Done when: The team copy of the ECMA-376 supplementary warp definitions is embedded and evaluated with adjustments through the [09] guide engine into path lists.
- Tests: tests/PowerSharp.Rendering.Tests/Text/Warp/WarpPresetTests.cs asserts path counts and sample points for every preset with default adjustments.

#### T12.11.02 — Envelope mapping

- Status: done
- Estimate: M
- Depends on: T12.11.01, T12.09.01
- Spec: FR-LYT-281, FR-LYT-282
- Files: src/PowerSharp.Rendering/Scene/Text/Warp/WarpMapping.cs, src/PowerSharp.Rendering/Scene/Text/Warp/TextWarpEngine.cs
- Done when: Glyph outlines map within 0.02 pt through one-path, two-path and multi-band envelopes per chapter 12 §6.14 with arc-length parameterization.
- Tests: tests/PowerSharp.Rendering.Tests/Text/Warp/WarpMapperTests.cs maps a unit square and asserts envelope points.

#### T12.11.03 — Stretch to fill and outline emission

- Status: done
- Estimate: S
- Depends on: T12.11.02
- Spec: FR-LYT-283, RR-LYT-005
- Files: src/PowerSharp.Rendering/Scene/Text/Warp/TextWarpEngine.cs, src/PowerSharp.Rendering/Scene/Text/Warp/InvisibleTextEmitter.cs
- Done when: The line block maps to the whole envelope, `textNoShape` lays out normally, and warped glyphs are emitted as filled paths with the source text for `ActualText`.
- Tests: tests/PowerSharp.Rendering.Tests/Text/Warp/WarpedTextEmitterTests.cs asserts display-list output for an inflate warp.

#### T12.11.04 — Warp goldens for all presets

- Status: done
- Estimate: M
- Depends on: T12.11.03
- Spec: FR-LYT-282, TR-LYT-008
- Files: tests/PowerSharp.Rendering.Tests/Text/Warp/WarpVisualTests.cs, tools/corpus-decks/text/GenerateTextDecks.cs, tools/corpus-decks/text/Export-TextDecks.ps1; the deck and its PowerPoint pictures are the corpus file team-authored/warps-powerpoint
- Done when: A team-authored deck with all 41 presets has PowerPoint reference renders and passes the visual thresholds.
- Tests: tests/PowerSharp.Rendering.Tests/Text/Warp/WarpVisualTests.cs.

### S12.12 — Decorations, synthetic styles and glyph-run output

- Status: todo
- Milestone: M2
- Priority: P0
- Depends on: T12.05.01, S03.07
- Spec: FR-LYT-290..299, RR-LYT-001..003, RR-LYT-006..008, RR-LYT-011, RR-LYT-012, RR-LYT-014
- Story: As a rendering developer, I want underlines, strikethrough, highlight, small caps, sub- and superscripts and synthetic styles computed by layout and glyph runs emitted in the display-list format, so that every backend draws the same text.
- Acceptance criteria:
  1. All 18 underline styles, both strike styles and highlight bands produce the geometry of chapter 12 §6.15.
  2. Synthetic bold and italic, small caps and baseline shift use the calibration constants.
  3. Glyph runs carry everything 03 §4.7 requires.

#### T12.12.01 — Underline metrics and styles

- Status: done
- Estimate: M
- Depends on: T12.05.06
- Spec: FR-LYT-290, FR-LYT-291
- Files: src/PowerSharp.Text/Layout/Decorations/UnderlineGeometry.cs
- Done when: Underline position and thickness come from `post` (or `MVAR`), `words` skips white space, and the 18 styles produce the patterns of chapter 12 §6.15.1 per segment, merging equal neighbours.
- Tests: tests/PowerSharp.Text.Tests/Layout/Decorations/UnderlineGeometryTests.cs asserts geometry for every style.

#### T12.12.02 — Strikethrough and highlight

- Status: done
- Estimate: S
- Depends on: T12.12.01
- Spec: FR-LYT-292, FR-LYT-297
- Files: src/PowerSharp.Text/Layout/Decorations/StrikeGeometry.cs, src/PowerSharp.Text/Layout/Decorations/HighlightGeometry.cs
- Done when: Single and double strike use `OS/2` metrics with fallbacks, and highlight bands cover the run's advance over the line box, merging equal neighbours.
- Tests: tests/PowerSharp.Text.Tests/Layout/Decorations/StrikeHighlightTests.cs.

#### T12.12.03 — Small caps and baseline shift

- Status: done
- Estimate: S
- Depends on: T12.05.02
- Spec: FR-LYT-293, FR-LYT-294
- Files: src/PowerSharp.Text/Layout/SmallCaps.cs, src/PowerSharp.Text/Layout/BaselineShift.cs
- Done when: Synthesized small caps scale capitals by `SmallCapsScale`, and baselines shift by baseline × size with `SuperSubScale` sizing.
- Tests: tests/PowerSharp.Text.Tests/Layout/SmallCapsBaselineTests.cs.

#### T12.12.04 — Synthetic bold and oblique

- Status: done
- Estimate: S
- Depends on: T12.02.05
- Spec: FR-LYT-295, FR-LYT-296, RR-LYT-008
- Files: src/PowerSharp.Text/Layout/SyntheticStyles.cs
- Done when: Missing bold widens advances and sets the glyph run's stroke width by `SyntheticBoldStrength`; missing italic sets the oblique skew by `SyntheticObliqueAngle`; variable fonts use their axes instead; PS1207 is reported.
- Tests: tests/PowerSharp.Text.Tests/Layout/SyntheticStyleTests.cs.

#### T12.12.05 — Normalize height and style keys

- Status: done
- Estimate: S
- Depends on: T12.05.02
- Spec: FR-LYT-298, FR-LYT-299
- Files: src/PowerSharp.Text/Layout/NormalizeHeight.cs, src/PowerSharp.Text/Layout/StyleKeys.cs
- Done when: `normalizeH` scales glyphs to the cap height, and layout output references paints only through style keys.
- Tests: tests/PowerSharp.Text.Tests/Layout/NormalizeHeightTests.cs.

#### T12.12.06 — Glyph-run emission

- Status: done
- Estimate: M
- Depends on: T12.05.08, T12.12.01
- Spec: RR-LYT-001, RR-LYT-002, RR-LYT-003, RR-LYT-006, RR-LYT-007, RR-LYT-011, RR-LYT-012, RR-LYT-014
- Files: src/PowerSharp.Text/Layout/GlyphRunEmitter.cs, src/PowerSharp.Text/Layout/PositionedGlyphRun.cs
- Done when: Line segments become positioned glyph runs with face, size, glyphs, advances and offsets in points (double accumulation, float once), orientation, bidi level, synthetic flags, language and cluster maps; decorations and bullets are emitted in the order of RR-LYT-007; uncoverable clusters draw `.notdef` with PS1204.
- Tests: tests/PowerSharp.Text.Tests/Layout/GlyphRunEmitterTests.cs compares emitted runs for fixtures with golden JSON.

### S12.13 — Measurement, explanation and coverage analysis

- Status: todo
- Milestone: M2
- Priority: P1
- Depends on: S12.10, S12.12
- Spec: FR-LYT-075, FR-LYT-310..315
- Story: As an AI agent or application developer, I want to measure laid-out text and get a plain explanation of breaks, fonts, overflow and autofit decisions, so that I can fix text problems without trial and error.
- Acceptance criteria:
  1. Measurements match rendering and are available in frame and slide coordinates.
  2. `ExplainTextLayout` returns the deterministic JSON of chapter 12 §6.16 within a token budget.

#### T12.13.01 — Text measurement

- Status: done
- Estimate: M
- Depends on: T12.12.06
- Spec: FR-LYT-310
- Files: src/PowerSharp.Rendering/Text/TextMeasurement.cs, src/PowerSharp.Rendering/Text/TextLayoutExtensions.cs
- Done when: `MeasureText` returns paragraph line counts and bounds, run-segment rectangles and baseline origins, overall bounds, overflow and autofit results in both coordinate spaces.
- Tests: tests/PowerSharp.Rendering.Tests/Text/TextMeasurementTests.cs compares measurements with display-list glyph positions.

#### T12.13.02 — Column texts and hit testing

- Status: done
- Estimate: M
- Depends on: T12.13.01
- Spec: FR-LYT-311, FR-LYT-312
- Files: src/PowerSharp.Text/Layout/HitTesting.cs, src/PowerSharp.Rendering/Text/ColumnText.cs
- Done when: `SplitByColumns` returns agent text per column; hit testing and caret positions work at grapheme boundaries in LTR, RTL and vertical text.
- Tests: tests/PowerSharp.Text.Tests/Layout/HitTestingTests.cs, tests/PowerSharp.Rendering.Tests/Text/ExplainTextLayoutTests.cs (column texts).

#### T12.13.03 — Line information

- Status: done
- Estimate: S
- Depends on: T12.13.01
- Spec: FR-LYT-313
- Files: src/PowerSharp.Text/Layout/LayoutLine.cs
- Done when: Each line reports its range, baseline, ascent, descent, width, justification ratio and break reason.
- Tests: tests/PowerSharp.Text.Tests/Layout/LayoutLineTests.cs covers every break reason.

#### T12.13.04 — Layout explanation

- Status: done
- Estimate: M
- Depends on: T12.13.03, T12.10.02
- Spec: FR-LYT-314
- Files: src/PowerSharp.Text/Layout/LayoutExplanation.cs, src/PowerSharp.Rendering/Text/ExplainTextLayout.cs
- Done when: The explanation lists fonts requested and used with reasons, each line break with reason, the overflow cause, autofit candidates and the chosen pair, and warnings, as source-generated JSON that truncates `lines` first under a budget.
- Tests: tests/PowerSharp.Rendering.Tests/Text/ExplainTextLayoutTests.cs asserts JSON for an overflowing placeholder with a substituted font.

#### T12.13.05 — Glyph coverage analysis and paragraph images

- Status: done
- Estimate: S
- Depends on: T12.13.01
- Spec: FR-LYT-075, FR-LYT-315
- Files: src/PowerSharp.Rendering/Text/GlyphCoverageAnalyzer.cs, src/PowerSharp.Rendering/Scene/Thumbnails/ParagraphImageBuilder.cs
- Done when: `AnalyzeGlyphCoverage` lists characters no face renders with refs and the faces used per script; `paragraph.RenderToImage` renders one paragraph's region.
- Tests: tests/PowerSharp.Rendering.Tests/Text/GlyphCoverageTests.cs, tests/PowerSharp.Rendering.Tests/Scene/Thumbnails/ParagraphImageTests.cs.

### S12.14 — Caches

- Status: todo
- Milestone: M2
- Priority: P0
- Depends on: T12.05.01
- Spec: FR-LYT-410..414
- Story: As a server developer, I want bounded, thread-safe caches for faces, outlines, shaping and layouts, so that repeated rendering is fast without unbounded memory.
- Acceptance criteria:
  1. Every cache is bounded, thread-safe, keyed as chapter 12 §6.19 says and cleared by `ClearCaches()`.
  2. Hit and miss counters appear in `Meter("PowerSharp")`.

#### T12.14.01 — Face and outline caches

- Status: done
- Estimate: M
- Depends on: T12.01.08
- Spec: FR-LYT-410, FR-LYT-411
- Files: src/PowerSharp.Text/Caching/FaceCache.cs, src/PowerSharp.Text/Caching/OutlineCache.cs, src/PowerSharp.Text/Caching/ByteBoundedLru.cs
- Done when: Parsed face data and outlines (per face, instance and glyph) are cached in byte-bounded LRUs (64 MiB and 32 MiB defaults) shared with rasterizers and exporters through `IFontFaceRef`.
- Tests: tests/PowerSharp.Text.Tests/Caching/FaceOutlineCacheTests.cs covers eviction order, byte accounting and concurrent access.

#### T12.14.02 — Shaping cache

- Status: done
- Estimate: S
- Depends on: T12.04.07
- Spec: FR-LYT-412
- Files: src/PowerSharp.Text/Caching/ShapingCache.cs
- Done when: Shaped words are cached per text, face, instance, script, language, direction and features (16,384 entries default) and reused only where safe-to-break flags allow.
- Tests: tests/PowerSharp.Text.Tests/Caching/ShapingCacheTests.cs asserts identical results with and without the cache.

#### T12.14.03 — Layout cache

- Status: done
- Estimate: S
- Depends on: T12.05.08
- Spec: FR-LYT-413
- Files: src/PowerSharp.Rendering/Text/TextLayoutCache.cs
- Done when: Layouts are cached per body version, effective-style hash, rectangle size, provider version and options hash, and any change of a key part misses.
- Tests: tests/PowerSharp.Rendering.Tests/Text/TextLayoutCacheTests.cs.

#### T12.14.04 — Cache control and telemetry

- Status: done
- Estimate: S
- Depends on: T12.14.01, T12.14.02, T12.14.03
- Spec: FR-LYT-414
- Files: src/PowerSharp.Text/Caching/TextCacheMetrics.cs
- Done when: `ClearCaches()` clears every cache; hits and misses are reported through `Meter("PowerSharp")` with no cost when no listener is attached.
- Tests: tests/PowerSharp.Text.Tests/Caching/TextCacheMetricsTests.cs uses a `MeterListener`.

### S12.15 — Variable fonts and CFF2

- Status: todo
- Milestone: M3
- Priority: P1
- Depends on: S12.04
- Spec: FR-LYT-015, FR-LYT-151, FR-LYT-330..333, FR-LYT-364
- Story: As a designer using modern fonts, I want variable fonts and their named instances honoured for weights, widths and slants, so that slides using Bahnschrift, Segoe UI Variable or open variable fonts render correctly.
- Acceptance criteria:
  1. Named instances and bold or italic requests set the right axis values through `avar` 1 and 2.
  2. Outlines, advances, metrics and layout features vary for the instance.
  3. Exporters that cannot carry variations get static instances.

#### T12.15.01 — Axes, avar and named instances

- Status: done
- Estimate: M
- Depends on: T12.01.08
- Spec: FR-LYT-330, FR-LYT-331
- Files: src/PowerSharp.Text/Fonts/Variations/FvarTable.cs, src/PowerSharp.Text/Fonts/Variations/AvarTable.cs, src/PowerSharp.Text/Fonts/Variations/StatTable.cs, src/PowerSharp.Text/Fonts/Variations/VariationCoordinates.cs
- Done when: Axes, named instances (with `STAT` names), user-to-normalized mapping with `avar` 1 and `avar` 2, and instance selection by name or by bold and italic requests exist.
- Tests: tests/PowerSharp.Text.Tests/Fonts/Variations/AxisMappingTests.cs covers normalization with `avar` 1 and 2 fixtures.

#### T12.15.02 — Outline variations

- Status: done
- Estimate: M
- Depends on: T12.15.01, T12.01.04
- Spec: FR-LYT-332
- Files: src/PowerSharp.Text/Fonts/Variations/GvarTable.cs, src/PowerSharp.Text/Fonts/Variations/TupleVariations.cs
- Done when: `gvar` deltas (shared and private tuples, packed point numbers and deltas, interpolation of untouched points) apply to outlines and phantom points.
- Tests: tests/PowerSharp.Text.Tests/Fonts/Variations/GvarTests.cs compares outlines at several instances with goldens.

#### T12.15.03 — Metric variations

- Status: done
- Estimate: M
- Depends on: T12.15.01
- Spec: FR-LYT-332
- Files: src/PowerSharp.Text/Fonts/Variations/ItemVariationStore.cs, src/PowerSharp.Text/Fonts/Variations/HvarTable.cs, src/PowerSharp.Text/Fonts/Variations/MvarTable.cs
- Done when: The item variation store, delta-set index maps, `HVAR`/`VVAR` advances (phantom points as fallback) and `MVAR` metrics apply.
- Tests: tests/PowerSharp.Text.Tests/Fonts/Variations/MetricVariationTests.cs.

#### T12.15.04 — CFF2 charstrings

- Status: done
- Estimate: M
- Depends on: T12.15.03, T12.01.05
- Spec: FR-LYT-015
- Files: src/PowerSharp.Text/Fonts/OpenType/Cff/Cff2Parser.cs, src/PowerSharp.Text/Fonts/OpenType/Cff/Cff2Interpreter.cs
- Done when: `CFF2` parses with `blend` and `vsindex` against the variation store with the operand-stack limit of 513.
- Tests: tests/PowerSharp.Text.Tests/Fonts/Cff2Tests.cs.

#### T12.15.05 — Variable shaping and instance caches

- Status: done
- Estimate: M
- Depends on: T12.15.03, T12.14.01
- Spec: FR-LYT-151, FR-LYT-333
- Files: src/PowerSharp.Text/Shaping/FeatureVariations.cs
- Done when: Feature variations select substitute lookups and GDEF/GPOS deltas apply for the instance; outlines and metrics are cached per instance.
- Tests: tests/PowerSharp.Text.Tests/Shaping/FeatureVariationTests.cs.

#### T12.15.06 — Static instancing for embedding

- Status: done
- Estimate: M
- Depends on: T12.15.02, T12.15.04, T12.06.07
- Spec: FR-LYT-364
- Files: src/PowerSharp.Text/Embedding/StaticInstancer.cs
- Done when: A variable face is instantiated into a static font (outlines, metrics and layout deltas applied, variation tables dropped) for PDF and EOT targets.
- Tests: tests/PowerSharp.Text.Tests/Embedding/StaticInstancerTests.cs compares instanced outlines with the variable outlines at the same coordinates.

### S12.16 — Colour fonts and emoji

- Status: todo
- Milestone: M3
- Priority: P1
- Depends on: S12.12, S03.04, S03.05, S14.02, S14.06
- Spec: FR-LYT-334..338, FR-LYT-431, FR-LYT-432, RR-LYT-009, RR-LYT-010
- Story: As a user putting emoji and colour fonts on slides, I want them rendered in colour in every backend, so that modern content looks as authored.
- Acceptance criteria:
  1. `COLR` v0 and v1, `SVG ` and bitmap glyphs render in the order of FR-LYT-338.
  2. Paint graphs are cycle-checked and depth-limited; SVG glyphs run with the secure SVG settings.

#### T12.16.01 — COLR v0 and CPAL

- Status: done
- Estimate: S
- Depends on: T12.12.06
- Spec: FR-LYT-334
- Files: src/PowerSharp.Text/Fonts/Color/ColrV0.cs, src/PowerSharp.Text/Fonts/Color/CpalTable.cs
- Done when: Layered glyphs with palette 0 colours (0xFFFF as text colour) are emitted in layer order.
- Tests: tests/PowerSharp.Text.Tests/Fonts/Color/ColrV0Tests.cs.

#### T12.16.02 — COLR v1 paint graphs

- Status: done
- Estimate: L
- Depends on: T12.16.01, S03.14
- Spec: FR-LYT-335, FR-LYT-431
- Files: src/PowerSharp.Text/Fonts/Color/ColrV1.cs, src/PowerSharp.Rendering/Text/ColorGlyphSceneBuilder.cs
- Done when: Every paint type (including variable paints, transforms and composites) becomes display-list content per chapter 12 §6.17, sweep gradients and Porter-Duff composites using raster islands, with cycle detection and `Layout.MaxColorGlyphDepth`.
- Tests: tests/PowerSharp.Rendering.Tests/Text/ColrV1Tests.cs uses the COLR v1 test font set and asserts display-list snapshots and a cyclic-graph rejection.

#### T12.16.03 — SVG glyphs

- Status: done
- Estimate: M
- Depends on: T12.16.01
- Spec: FR-LYT-336, FR-LYT-432
- Files: src/PowerSharp.Rendering/Text/SvgGlyphRenderer.cs
- Done when: `SVG ` documents (including gzip-compressed ones) render through the [14] interpreter in em space with `context-fill`/`context-stroke` under secure settings.
- Tests: tests/PowerSharp.Rendering.Tests/Text/SvgGlyphTests.cs.

#### T12.16.04 — Bitmap glyphs

- Status: done
- Estimate: M
- Depends on: T12.16.01
- Spec: FR-LYT-337
- Files: src/PowerSharp.Text/Fonts/Color/SbixTable.cs, src/PowerSharp.Text/Fonts/Color/CbdtTable.cs, src/PowerSharp.Rendering/Text/BitmapGlyphRenderer.cs
- Done when: `sbix` and `CBDT`/`CBLC` strikes are chosen per FR-LYT-337 and drawn as images through the [14] decoders.
- Tests: tests/PowerSharp.Rendering.Tests/Text/BitmapGlyphTests.cs.

#### T12.16.05 — Colour glyph selection

- Status: done
- Estimate: S
- Depends on: T12.16.02, T12.16.03, T12.16.04
- Spec: FR-LYT-338, RR-LYT-009, RR-LYT-010
- Files: src/PowerSharp.Rendering/Text/ColorGlyphSelector.cs
- Done when: Formats are chosen in the order of FR-LYT-338, with monochrome outlines when disabled or unsupported by the backend (PS1211).
- Tests: tests/PowerSharp.Rendering.Tests/Text/ColorGlyphSelectorTests.cs.

### S12.06 — Font embedding formats and subsetting

- Status: todo
- Milestone: M3
- Priority: P0
- Depends on: S12.01
- Spec: FR-LYT-029, FR-LYT-350..363, SR-LYT-014, SR-LYT-015
- Story: As an exporter developer, I want WOFF, WOFF2, EOT with MicroType Express, ODTTF and deterministic TrueType and CFF subsetting in one place, so that PPTX, PDF, XPS, SVG and HTML outputs embed fonts correctly and compactly.
- Acceptance criteria:
  1. Decoders accept valid files, reject malformed ones safely and return standard sfnt data.
  2. Encoders and the subsetter produce deterministic output that re-parses and keeps outlines identical.
  3. `fsType` rules are enforced for every target.

#### T12.06.01 — WOFF 1.0

- Status: done
- Estimate: M
- Depends on: none
- Spec: FR-LYT-350, FR-LYT-351
- Files: src/PowerSharp.Text/Embedding/WoffCodec.cs
- Done when: Decoding validates and inflates tables; encoding deflates tables only when smaller, aligns to 4 bytes and is deterministic.
- Tests: tests/PowerSharp.Text.Tests/Embedding/WoffCodecTests.cs covers round trips and malformed directories.

#### T12.06.02 — WOFF 2.0 decoding

- Status: done
- Estimate: L
- Depends on: none
- Spec: FR-LYT-352
- Files: src/PowerSharp.Text/Embedding/Woff2Decoder.cs, src/PowerSharp.Text/Embedding/Woff2GlyfTransform.cs
- Done when: Header, directory (known tags, UIntBase128), the Brotli stream with `Font.MaxDecompressedSize`, transformed `glyf`/`loca` and `hmtx`, and collections decode to standard sfnt.
- Tests: tests/PowerSharp.Text.Tests/Embedding/Woff2DecoderTests.cs decodes W3C conformance-style fixtures and rejects oversized streams.

#### T12.06.03 — WOFF 2.0 encoding

- Status: done
- Estimate: M
- Depends on: T12.06.02
- Spec: FR-LYT-353
- Files: src/PowerSharp.Text/Embedding/Woff2Encoder.cs
- Done when: Null-transformed tables compress with `BrotliEncoder` (quality 11 default) deterministically; encode-then-decode returns the input.
- Tests: tests/PowerSharp.Text.Tests/Embedding/Woff2EncoderTests.cs.

#### T12.06.04 — EOT

- Status: done
- Estimate: M
- Depends on: none
- Spec: FR-LYT-354, FR-LYT-356, SR-LYT-014
- Files: src/PowerSharp.Text/Embedding/EotCodec.cs
- Done when: Versions 0x00010000, 0x00020001 and 0x00020002 decode with XOR undo and MTX hand-off; uncompressed 0x00020001 files encode with the header fields of SR-LYT-014.
- Tests: tests/PowerSharp.Text.Tests/Embedding/EotCodecTests.cs uses `.fntdata` fixtures from team-created PowerPoint files.

#### T12.06.05 — MicroType Express decoding

- Status: done
- Estimate: L
- Depends on: T12.06.04
- Spec: FR-LYT-355
- Files: src/PowerSharp.Text/Embedding/Mtx/MtxDecoder.cs, src/PowerSharp.Text/Embedding/Mtx/Lzcomp.cs, src/PowerSharp.Text/Embedding/Mtx/CompactTables.cs
- Done when: LZCOMP blocks decompress within limits and the compact glyph, `loca` and `cvt ` data rebuild a standard sfnt.
- Tests: tests/PowerSharp.Text.Tests/Embedding/MtxDecoderTests.cs decodes compressed `.fntdata` fixtures and compares glyph outlines with the original fonts.

#### T12.06.06 — ODTTF helper and decoded formats as sources

- Status: done
- Estimate: S
- Depends on: T12.06.01, T12.06.02, T12.06.04
- Spec: FR-LYT-029, FR-LYT-357, SR-LYT-015
- Files: src/PowerSharp.Text/Embedding/OdttfObfuscation.cs, src/PowerSharp.Text/Fonts/FontFormatSniffer.cs
- Done when: ODTTF obfuscation applies the ECMA-388 key in both directions, and WOFF, WOFF2 and EOT data load wherever font data is accepted.
- Tests: tests/PowerSharp.Text.Tests/Embedding/OdttfTests.cs and FontFormatSnifferTests.cs.

#### T12.06.07 — TrueType subsetter

- Status: done
- Estimate: L
- Depends on: T12.01.08, T12.04.03
- Spec: FR-LYT-358, FR-LYT-359, FR-LYT-361, FR-LYT-363
- Files: src/PowerSharp.Text/Embedding/FontSubsetter.cs, src/PowerSharp.Text/Embedding/TrueTypeSubsetWriter.cs, src/PowerSharp.Text/Embedding/LayoutClosure.cs, src/PowerSharp.Text/Embedding/LayoutTableSubsetter.cs
- Done when: Glyph collection (code points, extra glyphs, composites, GSUB closure of chapter 12 §6.18.4), retained or renumbered IDs, rebuilt tables, subset layout tables, deterministic output and collection extraction follow FR-LYT-358 to FR-LYT-363.
- Tests: tests/PowerSharp.Text.Tests/Embedding/TrueTypeSubsetterTests.cs asserts re-parsing, outline identity and identical shaping of the used text.

#### T12.06.08 — CFF subsetter and fsType policy

- Status: done
- Estimate: M
- Depends on: T12.06.07, T12.01.05
- Spec: FR-LYT-360, FR-LYT-362
- Files: src/PowerSharp.Text/Embedding/CffSubsetWriter.cs, src/PowerSharp.Text/Embedding/EmbeddingPolicy.cs
- Done when: CFF subsets keep reachable subroutines or desubroutinize, handle CID-keyed fonts, and `EmbeddingPolicy` applies chapter 12 §6.18.5 per target with PS1205.
- Tests: tests/PowerSharp.Text.Tests/Embedding/CffSubsetterTests.cs and EmbeddingPolicyTests.cs.

### S12.18 — Font data model and core font management

- Status: todo
- Milestone: M1
- Priority: P0
- Depends on: S11.03, S12.07, S21.03, S21.04
- Spec: FR-LYT-390..392, FR-LYT-395, FR-LYT-396, SR-LYT-001..004, SR-LYT-007, SR-LYT-009..013, SR-LYT-016
- Story: As a document-generation developer, I want to list used and embedded fonts, remove embedded fonts and replace typefaces across a deck without any font files, so that I can manage fonts in the document core.
- Acceptance criteria:
  1. `p:embeddedFontLst`, embedding flags and `p:kinsoku` round-trip byte for byte when unchanged.
  2. Used fonts are listed per slot with counts and refs; replacement rewrites every reference.

#### T12.18.01 — Presentation fonts model

- Status: done
- Estimate: S
- Depends on: none
- Spec: FR-LYT-391
- Files: src/PowerSharp/Fonts/PresentationFonts.cs, src/PowerSharp/Fonts/EmbeddedFont.cs, src/PowerSharp/Fonts/KinsokuSettings.cs
- Done when: `Presentation.Fonts` exposes embedded fonts (typeface, PANOSE, pitch family, character set, styles, blobs, format, subset flag), `EmbedTrueTypeFonts`, `EmbedScope`, and `Presentation.TextSettings.Kinsoku` entries.
- Tests: tests/PowerSharp.Tests/Fonts/PresentationFontsTests.cs.

#### T12.18.02 — Embedded font list and kinsoku mapping

- Status: done
- Estimate: M
- Depends on: T12.18.01
- Spec: SR-LYT-001..004, SR-LYT-007, SR-LYT-009..013, SR-LYT-016
- Files: src/PowerSharp/Formats/Pptx/Fonts/EmbeddedFontListMapper.cs, src/PowerSharp/Formats/Pptx/Fonts/KinsokuMapper.cs
- Done when: Entries, style relationships, accepted content types, flags and `p:kinsoku` map both ways at their `CT_Presentation` positions through the E21 presentation-part hooks; unchanged font parts copy verbatim; entries with missing parts are preserved with PS1206.
- Tests: tests/PowerSharp.Tests/Formats/Pptx/Fonts/EmbeddedFontListTests.cs round-trips team-made decks with embedded fonts and kinsoku settings byte for byte.

#### T12.18.03 — Used fonts

- Status: done
- Estimate: M
- Depends on: T12.18.01
- Spec: FR-LYT-390
- Files: src/PowerSharp/Fonts/UsedFontsCollector.cs
- Done when: `GetUsedFonts()` walks every text body (slides, layouts, masters, notes, handout), list styles, bullets, math runs and theme fonts, classifies characters into slots with the core Unicode tables and returns typefaces per slot with counts and refs.
- Tests: tests/PowerSharp.Tests/Fonts/UsedFontsTests.cs covers theme references, East Asian runs, bullets in symbol fonts and unused theme fonts.

#### T12.18.04 — Removing embedded fonts

- Status: done
- Estimate: S
- Depends on: T12.18.02
- Spec: FR-LYT-392
- Files: src/PowerSharp/Fonts/PresentationFonts.cs
- Done when: `RemoveEmbeddedFont` removes the entry, and the writer drops its parts, relationships and, when the list becomes empty, the element.
- Tests: tests/PowerSharp.Tests/Fonts/RemoveEmbeddedFontTests.cs saves and inspects the package.

#### T12.18.05 — Replacing fonts

- Status: done
- Estimate: M
- Depends on: T12.18.03
- Spec: FR-LYT-395, FR-LYT-396
- Files: src/PowerSharp/Fonts/FontReplacer.cs
- Done when: `ReplaceFont(from, to, options)` and `ReplaceFonts(rules)` rewrite matching typefaces in runs (selected slots), bullets, list styles, master text styles, the default text style and optionally theme fonts and math runs, clear PANOSE on rewritten references and return the count.
- Tests: tests/PowerSharp.Tests/Fonts/FontReplacerTests.cs covers each location and option.

### S12.17 — PPTX font embedding service

- Status: todo
- Milestone: M3
- Priority: P0
- Depends on: S12.06, S12.18, S21.02
- Spec: FR-LYT-049, FR-LYT-393, FR-LYT-394, FR-LYT-397..400, FR-LYT-453, SR-LYT-005, SR-LYT-006, SR-LYT-008, SR-LYT-011, TR-LYT-009
- Story: As a deck author, I want fonts embedded into PPTX with subsets that stay current, and embedded fonts used when rendering, so that decks look the same on machines without those fonts.
- Acceptance criteria:
  1. Embedded font parts decode and serve as document fonts for layout.
  2. Fonts added by PowerSharp are subset, EOT-encoded, refreshed at save and open in PowerPoint.
  3. Substitution reports, font bytes and compression work on real decks.

#### T12.17.01 — Embedded fonts as document fonts

- Status: done
- Estimate: M
- Depends on: T12.06.06, T12.18.02
- Spec: FR-LYT-049, SR-LYT-005, SR-LYT-011
- Files: src/PowerSharp.Rendering/Fonts/DocumentFontLoader.cs
- Done when: Font parts are sniffed by content (EOT, sfnt, WOFF, WOFF2, obfuscated), decoded and layered over the provider per presentation; undecodable parts are preserved and reported with PS1206.
- Tests: tests/PowerSharp.Rendering.Tests/Fonts/DocumentFontLoaderTests.cs renders a deck whose font exists only embedded.

#### T12.17.02 — Adding embedded fonts

- Status: done
- Estimate: M
- Depends on: T12.17.01, T12.06.08
- Spec: FR-LYT-393, FR-LYT-399
- Files: src/PowerSharp.Rendering/Fonts/PresentationFontExtensions.cs, src/PowerSharp.Text/Embedding/EmbeddingPermissionsReader.cs
- Done when: `AddEmbeddedFont` accepts installed typefaces (all available styles) and font data, enforces `fsType`, records the scope and sets the presentation flags; permissions can be read from bytes alone.
- Tests: tests/PowerSharp.Rendering.Tests/Fonts/AddEmbeddedFontTests.cs covers each source and a restricted font rejected with PS1205.

#### T12.17.03 — Font-embedding service at save

- Status: done
- Estimate: M
- Depends on: T12.17.02
- Spec: FR-LYT-394, SR-LYT-006, SR-LYT-008
- Files: src/PowerSharp.Rendering/Fonts/FontEmbeddingService.cs, src/PowerSharp/Formats/LayoutServices.cs
- Done when: At save, entries added or marked stale are re-subset to the deck's characters with layout closure, EOT-encoded and written as `/ppt/fonts/font{N}.fntdata`; without original data the old subset stays with PS1217; without the service new entries throw `FeatureNotSupportedException`.
- Tests: tests/PowerSharp.Rendering.Tests/Fonts/FontEmbeddingServiceTests.cs edits text after embedding and asserts the new characters are in the saved subset.

#### T12.17.04 — Substitutions, font bytes and compression

- Status: done
- Estimate: M
- Depends on: T12.17.01
- Spec: FR-LYT-397, FR-LYT-398, FR-LYT-400
- Files: src/PowerSharp.Rendering/Fonts/SubstitutionReport.cs, src/PowerSharp.Rendering/Fonts/FontBytes.cs, src/PowerSharp.Rendering/Fonts/EmbeddedFontCompressor.cs
- Done when: `GetSubstitutions`, `GetFontBytes` and `CompressEmbeddedFonts` behave as FR-LYT-397, FR-LYT-398 and FR-LYT-400 say.
- Tests: tests/PowerSharp.Rendering.Tests/Fonts/FontManagementTests.cs.

#### T12.17.05 — Font embedding operations

- Status: done
- Estimate: M
- Depends on: T12.17.03, S38.03
- Spec: FR-LYT-453
- Files: src/PowerSharp/Agent/Operations/Fonts/FontEmbeddingOperations.cs, src/PowerSharp/Agent/Operations/Fonts/FontOperationModule.cs, src/PowerSharp/Formats/IFontEmbedder.cs
- Done when: `embedFont`, `removeEmbeddedFont`, `setFontEmbedding` and `compressEmbeddedFonts` exist with schemas, validation (PSA1201–PSA1203, PSA1205, PSA1206) and appliers.
- Tests: tests/PowerSharp.Rendering.Tests/Agent/FontEmbeddingOperationTests.cs covers valid apply, errors, dry run and rollback.

#### T12.17.06 — Embedded font round trips in PowerPoint

- Status: done
- Estimate: M
- Depends on: T12.17.03
- Spec: TR-LYT-009
- Files: tests/PowerSharp.Conformance/Fonts/EmbeddedFontRoundTripTests.cs, docs/research/embedded-fonts-checks.md
- Done when: Corpus decks with embedded fonts round-trip their parts byte for byte, and decks with fonts embedded by PowerSharp are confirmed (per release, D-010) to open in PowerPoint without repair and render with the embedded fonts.
- Tests: tests/PowerSharp.Conformance/Fonts/EmbeddedFontRoundTripTests.cs plus the recorded manual check.

### S12.19 — AI surface: font and layout fields, reads and operations

- Status: todo
- Milestone: M2
- Priority: P0
- Depends on: S38.02, S38.03, S12.13, S12.18
- Spec: FR-LYT-450..452, FR-LYT-454, FR-LYT-455, TR-LYT-015
- Story: As an AI agent, I want to see overflow and font substitutions in DeckView, ask why text broke or overflowed, replace fonts and make text fit with one operation, so that I can fix text layout problems reliably.
- Acceptance criteria:
  1. DeckView carries the fields of chapter 12 §12.1 deterministically.
  2. Read-only calls never change the deck version.
  3. `replaceFont` and `fitText` work through the operations engine with the error codes of §12.3.

#### T12.19.01 — Layout overflow fields

- Status: done
- Estimate: S
- Depends on: T12.13.01
- Spec: FR-LYT-450
- Files: src/PowerSharp.Rendering/Agent/DeckView/TextLayoutViewContributor.cs
- Done when: `Layout` level adds `overflow` and `autofitComputed` to every text body when rendering is present.
- Tests: tests/PowerSharp.Rendering.Tests/Agent/TextLayoutViewTests.cs.

#### T12.19.02 — Font fields

- Status: done
- Milestone: M3
- Estimate: S
- Depends on: T12.17.04, T12.18.03
- Spec: FR-LYT-450
- Files: src/PowerSharp.Rendering/Agent/DeckView/FontViewContributor.cs
- Done when: `Style` level adds `fontUsed`, `substituted` and `synthetic` per run style and the deck font summary; `Full` adds line ranges, fallback faces and missing-glyph counts.
- Tests: tests/PowerSharp.Rendering.Tests/Agent/FontViewTests.cs.

#### T12.19.03 — Read-only calls

- Status: done
- Estimate: S
- Depends on: T12.13.04, T12.13.05
- Spec: FR-LYT-451
- Files: src/PowerSharp.Rendering/Agent/Reads/TextLayoutReads.cs
- Done when: `ExplainTextLayout`, `MeasureText`, `GetSubstitutions` and `AnalyzeGlyphCoverage` take refs and return JSON without changing the version.
- Tests: tests/PowerSharp.Rendering.Tests/Agent/TextLayoutReadTests.cs.

#### T12.19.04 — replaceFont

- Status: done
- Estimate: S
- Depends on: T12.18.05
- Spec: FR-LYT-452
- Files: src/PowerSharp/Agent/Operations/Fonts/ReplaceFontOperation.cs
- Done when: `replaceFont` applies FR-LYT-395 with its parameters and warns PSA1204 when the source typeface is unused.
- Tests: tests/PowerSharp.Tests/Agent/Operations/Fonts/ReplaceFontOperationTests.cs.

#### T12.19.05 — fitText

- Status: done
- Estimate: S
- Depends on: T12.10.05
- Spec: FR-LYT-454
- Files: src/PowerSharp/Agent/Operations/Fonts/FitTextOperation.cs
- Done when: `fitText` makes text fit by normal autofit with recompute or by uniform size reduction within `minSize` and `maxSize`, reporting the size and warning PSA1207 when it cannot fit.
- Tests: tests/PowerSharp.Rendering.Tests/Agent/FitTextOperationTests.cs.

#### T12.19.06 — Error catalogue and operation tests

- Status: done
- Estimate: S
- Depends on: T12.19.04, T12.19.05
- Spec: FR-LYT-455, TR-LYT-015
- Files: src/PowerSharp/Agent/Errors/FontOperationErrors.cs, docs/agents/codes/PSA12xx.md, tests/PowerSharp.Rendering.Tests/Agent/FontOperationMatrixTests.cs
- Done when: PSA1201–PSA1207 exist with hints and catalogue entries, and every font operation has valid, error, dry-run and rollback tests.
- Tests: tests/PowerSharp.Rendering.Tests/Agent/FontOperationMatrixTests.cs.

### S12.20 — Font and layout lint rules

- Status: todo
- Milestone: M2
- Priority: P1
- Depends on: S38.04, S12.13, S12.18
- Spec: FR-LYT-456, TR-LYT-015
- Story: As an AI agent, I want findings for missing fonts, tofu, restricted embedding, font sprawl, synthetic styles and text that cannot fit, with fixes, so that decks render reliably everywhere.
- Acceptance criteria:
  1. PSL1201–PSL1208 report with configurable thresholds.
  2. Suggested operations clear their findings.

#### T12.20.01 — Font resolution rules

- Status: done
- Milestone: M3
- Estimate: S
- Depends on: T12.17.04
- Spec: FR-LYT-456
- Files: src/PowerSharp.Rendering/Agent/Lint/FontResolutionRules.cs
- Done when: PSL1201 (non-metric-compatible substitutes), PSL1202 (unrenderable characters) and PSL1205 (synthetic styles) report with suggested `embedFont` or `replaceFont`.
- Tests: tests/PowerSharp.Rendering.Tests/Agent/Lint/FontResolutionRuleTests.cs.

#### T12.20.02 — Core font rules

- Status: done
- Estimate: S
- Depends on: T12.18.03
- Spec: FR-LYT-456
- Files: src/PowerSharp/Agent/Lint/Fonts/CoreFontRules.cs
- Done when: PSL1203 (restricted embedded fonts, from EOT headers or font data), PSL1204 (too many typefaces) and PSL1207 (fonts not embedded while embedding is requested) run without the rendering package.
- Tests: tests/PowerSharp.Tests/Agent/Lint/Fonts/CoreFontRuleTests.cs.

#### T12.20.03 — Layout rules

- Status: done
- Estimate: S
- Depends on: T12.13.04
- Spec: FR-LYT-456
- Files: src/PowerSharp.Rendering/Agent/Lint/TextLayoutRules.cs
- Done when: PSL1206 (cannot fit at minimum autofit scale) and PSL1208 (emergency word breaks) report with `fitText` and `setTextBodyFormat` suggestions.
- Tests: tests/PowerSharp.Rendering.Tests/Agent/Lint/TextLayoutRuleTests.cs.

#### T12.20.04 — Lint fixtures

- Status: done
- Milestone: M3
- Estimate: S
- Depends on: T12.20.01, T12.20.02, T12.20.03
- Spec: TR-LYT-015
- Files: tests/PowerSharp.Rendering.Tests/Agent/Lint/Fixtures/, tests/PowerSharp.Rendering.Tests/Agent/Lint/FontLintFixtureTests.cs
- Done when: Each rule has positive and negative fixtures and verified fixes.
- Tests: tests/PowerSharp.Rendering.Tests/Agent/Lint/FontLintFixtureTests.cs.

### S12.21 — Limits, security and fuzzing

- Status: todo
- Milestone: M2
- Priority: P0
- Depends on: S05.02, S36.06, S12.01
- Spec: FR-LYT-430, FR-LYT-433..435, TR-LYT-002
- Story: As a server operator, I want hostile fonts and text to fail safely within limits, so that untrusted decks cannot crash or exhaust the service.
- Acceptance criteria:
  1. The limits of chapter 12 §8.2 are registered and enforced per face.
  2. Every font parser and decoder survives its fuzzing campaign.

#### T12.21.01 — Font, shaping and layout limits

- Status: done
- Estimate: S
- Depends on: T12.01.08
- Spec: FR-LYT-430, FR-LYT-434
- Files: src/PowerSharp.Text/TextLimits.cs
- Done when: The limits of chapter 12 §8.2 are registered with S05.02, enforced by parsers, decoders, shaping and layout, and discovery detects directory cycles.
- Tests: tests/PowerSharp.Text.Tests/TextLimitTests.cs exceeds each limit and asserts PS1201 or PS1220 without failing the presentation.

#### T12.21.02 — No code execution

- Status: done
- Estimate: S
- Depends on: T12.21.01
- Spec: FR-LYT-433
- Files: eng/BannedSymbols.txt, tests/PowerSharp.Architecture.Tests/TextSecurityTests.cs
- Done when: No hinting interpreter exists, platform font APIs and font installation are banned symbols for `PowerSharp.Text`, and an architecture test asserts it.
- Tests: tests/PowerSharp.Architecture.Tests/TextSecurityTests.cs.

#### T12.21.03 — Fuzzing sfnt, CFF and layout tables

- Status: done
- Estimate: M
- Depends on: T12.21.01, T12.04.07
- Spec: FR-LYT-435, TR-LYT-002
- Files: fuzz/Fonts/SfntFuzzTarget.cs, fuzz/Fonts/CffFuzzTarget.cs, fuzz/Fonts/ShapingFuzzTarget.cs, fuzz/Fonts/seeds/
- Done when: Targets cover sfnt directories, every parsed table, CFF/CFF2 charstrings, GSUB/GPOS application and COLR paint graphs, and have run four CPU-hours clean.
- Tests: Fuzz run reports attached to the PR.

#### T12.21.04 — Fuzzing WOFF, WOFF2, EOT and MicroType Express

- Status: done
- Milestone: M3
- Estimate: M
- Depends on: T12.21.01, T12.06.05
- Spec: FR-LYT-435, TR-LYT-002
- Files: fuzz/PowerSharp.Fuzz/Targets/WoffFuzzTarget.cs, fuzz/PowerSharp.Fuzz/Targets/EotFuzzTarget.cs
- Done when: Targets cover all four decoders with decompression-bomb seeds and have run four CPU-hours clean.
- Tests: Fuzz run reports attached to the PR.

### S12.22 — Unicode and shaping conformance suites

- Status: todo
- Milestone: M2
- Priority: P0
- Depends on: S12.03, S12.08, T36.02.04, T36.02.06, T36.02.07, T36.02.09
- Spec: TR-LYT-001, TR-LYT-003, TR-LYT-004
- Story: As a maintainer, I want conformance files and a large shaping expectation suite in CI, so that regressions in any script are caught immediately.
- Acceptance criteria:
  1. All Unicode conformance files pass for the UCD version in use.
  2. At least 2,000 shaping expectations across every shaper pass with openly licensed fonts.

#### T12.22.01 — Test font corpus

- Status: done
- Estimate: S
- Depends on: none
- Spec: TR-LYT-001
- Files: corpus/fonts/manifest.json, corpus/fonts/LICENSES.md
- Done when: Openly licensed fonts covering TrueType, CFF, CFF2, collections, variable, COLR v0/v1, SVG, sbix and CBDT formats and every shaper's scripts are registered with licences in the S36.02 corpus pipeline.
- Tests: Corpus manifest validation in the S36.02 pipeline.

#### T12.22.02 — Unicode conformance runners

- Status: done
- Estimate: M
- Depends on: T12.03.03, T12.03.04, T12.03.07, T12.03.08
- Spec: TR-LYT-003
- Files: tests/PowerSharp.Text.Tests/Unicode/ConformanceRunner.cs
- Done when: One runner executes `BidiTest.txt`, `BidiCharacterTest.txt`, `LineBreakTest.txt`, `GraphemeBreakTest.txt`, `WordBreakTest.txt`, `NormalizationTest.txt` and `emoji-test.txt` for the pinned UCD version and reports per-file pass rates.
- Tests: tests/PowerSharp.Text.Tests/Unicode/ConformanceRunner.cs asserts 100 % for every file.

#### T12.22.03 — Shaping expectation format and runner

- Status: done
- Estimate: M
- Depends on: T12.22.01, T12.04.04
- Spec: TR-LYT-004
- Files: tests/PowerSharp.Text.Tests/Shaping/Expectations/ShapingExpectationRunner.cs, tests/PowerSharp.Text.Tests/Shaping/Expectations/README.md
- Done when: Expectations (font, text, script, language, features, expected glyph names or IDs with positions) are stored in text files and run in CI with readable diffs.
- Tests: tests/PowerSharp.Text.Tests/Shaping/Expectations/ShapingExpectationRunner.cs.

#### T12.22.04 — Expectations for Latin, Greek, Cyrillic, Arabic and Hebrew

- Status: done
- Estimate: M
- Depends on: T12.22.03, T12.08.02
- Spec: TR-LYT-004
- Files: tests/PowerSharp.Text.Tests/Shaping/Expectations/latin-greek-cyrillic.tsv, tests/PowerSharp.Text.Tests/Shaping/Expectations/arabic-hebrew.tsv
- Done when: At least 900 cases cover ligatures, kerning, marks, joining and bidi-sensitive mirroring.
- Tests: Runner passes for these files.

#### T12.22.05 — Expectations for Indic, Southeast Asian, CJK and emoji

- Status: done
- Estimate: M
- Depends on: T12.22.03, T12.08.04, T12.08.05, T12.08.06, T12.08.07
- Spec: TR-LYT-004
- Files: tests/PowerSharp.Text.Tests/Shaping/Expectations/indic.tsv, tests/PowerSharp.Text.Tests/Shaping/Expectations/sea-use.tsv, tests/PowerSharp.Text.Tests/Shaping/Expectations/cjk-emoji.tsv
- Done when: At least 1,100 cases cover the Indic, Khmer, Myanmar, USE, Hangul, Thai and emoji shapers and vertical alternates.
- Tests: Runner passes for these files.

### S12.23 — Layout snapshots, visual tests and determinism

- Status: todo
- Milestone: M2
- Priority: P0
- Depends on: S12.09, S12.10, S12.12, S24.03, S36.04
- Spec: TR-LYT-005, TR-LYT-008, TR-LYT-011, TR-LYT-012, NFR-LYT-012
- Story: As a maintainer, I want layout snapshots, visual comparisons with PowerPoint and determinism checks, so that layout changes are deliberate and visible.
- Acceptance criteria:
  1. At least 300 layout snapshot fixtures pass.
  2. Visual fixtures meet the [36] thresholds against PowerPoint renders.
  3. Layout hashes are identical across Tier 1 RIDs.

#### T12.23.01 — Layout snapshot harness

- Status: done
- Estimate: M
- Depends on: T12.05.08
- Spec: TR-LYT-005
- Files: tests/PowerSharp.Text.Tests/Layout/Snapshots/LayoutSnapshotHarness.cs
- Done when: `TextLayout` serializes to stable JSON (rounded to 1/4096 pt) and fixtures compare against committed snapshots with an update switch for reviewed changes.
- Tests: tests/PowerSharp.Text.Tests/Layout/Snapshots/LayoutSnapshotHarness.cs self-test.

#### T12.23.02 — Snapshot fixtures

- Status: done
- Estimate: M
- Depends on: T12.23.01, T12.09.04
- Spec: TR-LYT-005
- Files: tests/PowerSharp.Text.Tests/Layout/Snapshots/Fixtures/
- Done when: At least 300 fixtures cover line breaking, tabs, bullets, columns, vertical modes, overflow modes, autofit and bidi.
- Tests: Snapshot comparison passes.

#### T12.23.03 — Visual fixtures for layout features

- Status: review (the decks and tests are there; the reference pictures of PowerPoint are missing)
- Estimate: M
- Depends on: T12.11.04
- Spec: TR-LYT-008
- Files: corpus/reference/text/layout-features.pptx, tests/PowerSharp.Rendering.Tests/Visual/Text/LayoutVisualTests.cs
- Done when: Team decks for vertical text, underline styles, bullets and numbering, columns and overflow modes have PowerPoint references and pass.
- Tests: tests/PowerSharp.Rendering.Tests/Visual/Text/LayoutVisualTests.cs.

#### T12.23.04 — Visual fixtures for colour, variable fonts and scripts

- Status: todo
- Estimate: M
- Depends on: T12.23.03
- Spec: TR-LYT-008
- Files: corpus/reference/text/fonts-and-scripts.pptx, tests/PowerSharp.Rendering.Tests/Visual/Text/FontVisualTests.cs
- Done when: Decks for colour fonts, variable fonts and every shaper's scripts pass against PowerPoint references (colour and variable fixtures join when S12.15 and S12.16 are done).
- Tests: tests/PowerSharp.Rendering.Tests/Visual/Text/FontVisualTests.cs.

#### T12.23.05 — Discovery tests and determinism hashes

- Status: done
- Estimate: S
- Depends on: T12.23.02
- Spec: TR-LYT-011, TR-LYT-012, NFR-LYT-012
- Files: tests/PowerSharp.Text.Tests/Fonts/DiscoveryIntegrationTests.cs, tests/PowerSharp.Text.Tests/Layout/DeterminismTests.cs
- Done when: Discovery runs against temporary folders with links and cycles on every Tier 1 OS, and layout hashes of the snapshot fixtures match across RIDs in CI.
- Tests: Both test files on the Tier 1 matrix.

### S12.24 — Performance

- Status: todo
- Milestone: M2
- Priority: P1
- Depends on: S12.05, S12.14
- Spec: NFR-LYT-001..011, TR-LYT-013, TR-LYT-014
- Story: As a server developer, I want fonts, shaping and layout fast and memory-stable, so that rendering thousands of slides is cheap.
- Acceptance criteria:
  1. Benchmarks for every budget of chapter 12 §9 run nightly with trends.
  2. Soak and concurrency tests pass.

#### T12.24.01 — Font benchmarks

- Status: done
- Estimate: S
- Depends on: T12.14.01
- Spec: NFR-LYT-001, NFR-LYT-002, NFR-LYT-003, TR-LYT-013
- Files: benchmarks/PowerSharp.Benchmarks/Text/FontBenchmarks.cs
- Done when: Face opening, `cmap` lookups and outline extraction are benchmarked against their budgets.
- Tests: Nightly benchmark report within budget.

#### T12.24.02 — Shaping benchmarks

- Status: done
- Estimate: S
- Depends on: T12.08.07
- Spec: NFR-LYT-004, TR-LYT-013
- Files: benchmarks/PowerSharp.Benchmarks/Text/ShapingBenchmarks.cs
- Done when: Latin, Arabic and Devanagari throughput without caches is benchmarked.
- Tests: Nightly benchmark report within budget.

#### T12.24.03 — Layout and autofit benchmarks

- Status: todo
- Estimate: S
- Depends on: T12.10.02, T12.24.06
- Spec: NFR-LYT-005, NFR-LYT-007, TR-LYT-013
- Files: benchmarks/PowerSharp.Benchmarks/Text/LayoutBenchmarks.cs
- Done when: Typical-slide layout time and allocations and autofit recompute are benchmarked.
- Tests: Nightly benchmark report within budget.

#### T12.24.04 — Discovery, subsetting and decoding benchmarks

- Status: todo
- Milestone: M3
- Estimate: S
- Depends on: T12.06.07, T12.06.05, T12.24.06
- Spec: NFR-LYT-006, NFR-LYT-008, NFR-LYT-011, TR-LYT-013
- Files: benchmarks/PowerSharp.Benchmarks/Text/FontPipelineBenchmarks.cs
- Done when: Discovery of 500 files, subsetting, WOFF2 and MicroType Express decoding and generated table sizes are measured.
- Tests: Nightly benchmark report within budget.

#### T12.24.05 — Soak, concurrency and stress

- Status: todo
- Estimate: M
- Depends on: T12.24.03
- Spec: NFR-LYT-009, NFR-LYT-010, TR-LYT-014
- Files: tests/PowerSharp.Text.Tests/Stress/LayoutSoakTests.cs, benchmarks/PowerSharp.Benchmarks/Text/ConcurrencyBenchmarks.cs
- Done when: A 10,000-slide soak keeps caches within bounds, eight-thread layout scales at least 0.8 × N, and a ten-minute stress run shows no failures or result differences.
- Tests: Both files in the nightly job.

#### T12.24.06 — Text budgets that are missed

- Status: todo
- Priority: P1
- Estimate: L
- Depends on: T12.24.01
- Spec: NFR-LYT-005, NFR-LYT-006, NFR-LYT-007, NFR-LYT-008
- Files: src/PowerSharp.Text
- Done when: The benchmarks of T12.24.03 and T12.24.04 are within budget. Measured on 2026-12-24 on an idle Apple M2 Max: the layout of a slide (61,824 bytes), autofit (0.45 ms) and discovery with an index (31 ms) are within budget. Left: MicroType Express takes 8.6 ms (budget 5.571), measured on 2026-12-25, of which the symbol tree takes about 4.4 ms (D-181). Before, it took 13.6 ms; each of 1.56 million bits is a step through the adaptive tree that waits for the one before.
- Tests: tests/PowerSharp.Text.Tests/Benchmarks with the budgets on; the layout snapshots stay the same.

### S12.25 — PowerPoint compatibility calibration

- Status: todo
- Milestone: M2
- Priority: P0
- Depends on: S12.09, S12.10, S12.11, S12.12
- Spec: FR-LYT-200, FR-LYT-201, FR-LYT-263, FR-LYT-264, FR-LYT-291, TR-LYT-006, TR-LYT-007
- Story: As a user converting decks, I want PowerSharp's line breaks, line positions, autofit results and decorations to match PowerPoint, so that converted slides look like the originals.
- Acceptance criteria:
  1. Every constant of chapter 12 §6.21 is measured on team-authored reference decks and recorded with its report.
  2. Line breaks match for at least 98 % of calibration paragraphs and baselines within 0.5 pt for 95 % of lines; recomputed autofit matches stored values for 95 % of corpus bodies.

#### T12.25.01 — Calibration decks and measurement tool

- Status: done
- Estimate: L
- Depends on: T12.05.08
- Spec: TR-LYT-006
- Files: corpus/reference/calibration/, tools/LayoutCalibration/LayoutCalibration.cs, docs/research/layout-calibration/README.md
- Done when: Team-authored decks isolate each constant; PowerPoint exports them to PDF (D-010); a file-based tool reads glyph positions from the exported PDFs' text operators with a minimal content-stream reader and compares them with PowerSharp layout.
- Tests: tools/LayoutCalibration self-test on a synthetic PDF with known positions.

#### T12.25.02 — Line metric and spacing constants

- Status: todo
- Estimate: M
- Depends on: T12.25.01
- Spec: FR-LYT-200, FR-LYT-201, TR-LYT-006
- Files: src/PowerSharp.Text/Layout/Compatibility/PowerPoint.json, docs/research/layout-calibration/line-metrics.md
- Done when: `LineMetricsSource`, `PercentSpacingPlacement`, `ExactSpacingBaseline`, `SpacePercentBase` and `HonorSpaceFirstLastParagraph` are measured for 20 common fonts and recorded.
- Tests: tests/PowerSharp.Conformance/Text/CalibrationLineMetricTests.cs asserts the baseline target on the calibration decks.

#### T12.25.03 — Script, caps and synthetic style constants

- Status: todo
- Estimate: S
- Depends on: T12.25.01
- Spec: TR-LYT-006
- Files: src/PowerSharp.Text/Layout/Compatibility/PowerPoint.json, docs/research/layout-calibration/styles.md
- Done when: `SuperSubScale`, `SmallCapsScale`, `SyntheticBoldStrength` and `SyntheticObliqueAngle` are measured and recorded, and open questions 4 to 6 are decided with evidence.
- Tests: tests/PowerSharp.Conformance/Text/CalibrationStyleTests.cs.

#### T12.25.04 — Autofit constants

- Status: todo
- Estimate: M
- Depends on: T12.25.01, T12.10.04
- Spec: FR-LYT-263, FR-LYT-264, TR-LYT-007
- Files: src/PowerSharp.Text/Layout/Compatibility/PowerPoint.json, docs/research/layout-calibration/autofit.md, tests/PowerSharp.Conformance/Text/AutofitReproductionTests.cs
- Done when: `AutofitSteps`, `AutofitSizeRounding`, `AutofitScalesSpacing` and `ShapeAutofitFixedEdge` are measured, and recomputing stored corpus values meets TR-LYT-007.
- Tests: tests/PowerSharp.Conformance/Text/AutofitReproductionTests.cs.

#### T12.25.05 — Box, tab and bullet constants

- Status: todo
- Estimate: M
- Depends on: T12.25.01
- Spec: TR-LYT-006
- Files: src/PowerSharp.Text/Layout/Compatibility/PowerPoint.json, docs/research/layout-calibration/boxes.md
- Done when: `AnchorJustDist`, `ClipRectangle`, `ColumnAnchoring`, `TabBeyondLine`, `BulletOverlapRule` and `PictureBulletAlignment` are measured and recorded.
- Tests: tests/PowerSharp.Conformance/Text/CalibrationBoxTests.cs.

#### T12.25.06 — Warp and decoration constants

- Status: todo
- Estimate: M
- Depends on: T12.25.01, T12.11.04
- Spec: FR-LYT-291, TR-LYT-006
- Files: src/PowerSharp.Text/Layout/Compatibility/PowerPoint.json, docs/research/layout-calibration/warps-decorations.md
- Done when: `WarpParameterization`, the band rule for multi-path warps and the underline and strike geometry of chapter 12 §6.15 are measured and recorded.
- Tests: tests/PowerSharp.Conformance/Text/CalibrationDecorationTests.cs.

### S12.26 — Documentation and samples

- Status: todo
- Milestone: M3
- Priority: P1
- Depends on: S12.19, S12.17
- Spec: FR-LYT-401, FR-LYT-310, FR-LYT-314
- Story: As a new user, I want guides for configuring fonts on servers, containers and WASM and for measuring and fitting text, so that rendering is predictable in my environment.
- Acceptance criteria:
  1. Guides cover font sources and deterministic setups, substitution and fallback, embedding, measurement, explanation and fitting.
  2. Samples run in CI.

#### T12.26.01 — Font configuration guide

- Status: done
- Estimate: S
- Depends on: none
- Spec: FR-LYT-401
- Files: docs/user/fonts/configuring-fonts.md, docs/user/fonts/containers-and-wasm.md
- Done when: Guides explain providers, sources, rules, the deterministic server setup, metric-compatible substitutes and WASM font supply, with runnable snippets.
- Tests: Docs build compiles the snippets.

#### T12.26.02 — Layout and fitting guide

- Status: done
- Estimate: S
- Depends on: none
- Spec: FR-LYT-310, FR-LYT-314
- Files: docs/user/text/layout-and-fitting.md
- Done when: The guide explains autofit behaviour, measurement, `ExplainTextLayout` output and fit helpers.
- Tests: Docs build compiles the snippets.

#### T12.26.03 — Font samples

- Status: done
- Estimate: S
- Depends on: T12.26.01
- Spec: FR-LYT-401
- Files: samples/Fonts/EmbedFonts/Program.cs, samples/Fonts/MeasureAndFit/Program.cs, samples/Fonts/DeterministicRendering/Program.cs
- Done when: Three samples run in CI and their outputs validate.
- Tests: CI runs each sample.

### S12.27 — Typography enhancements

- Status: todo
- Milestone: M7
- Priority: P2
- Depends on: S12.05
- Spec: FR-LYT-045, FR-LYT-115, FR-LYT-196, FR-LYT-204, FR-LYT-213
- Story: As a user producing PDF or HTML that will not be reopened in PowerPoint, I want optional higher-quality line breaking, justification and CJK typography and a faster cold start, so that output can exceed PowerPoint's typography when compatibility is not required.
- Acceptance criteria:
  1. Each enhancement is opt-in and leaves default output unchanged.
  2. The Unicode adoption process is documented and exercised once.

#### T12.27.01 — Optimal line breaking

- Status: done
- Estimate: L
- Depends on: none
- Spec: FR-LYT-196
- Files: src/PowerSharp.Text/Layout/OptimalLineBreaker.cs
- Done when: `LineBreakingMode.Optimal` breaks paragraphs by total-fit demerits without hyphenation, behind `[Experimental]` until API review.
- Tests: tests/PowerSharp.Text.Tests/Layout/OptimalLineBreakerTests.cs compares raggedness with greedy breaking on a fixture set.

#### T12.27.02 — High-quality justification

- Status: done
- Estimate: M
- Depends on: T12.27.01
- Spec: FR-LYT-204
- Files: src/PowerSharp.Text/Layout/HighQualityJustifier.cs
- Done when: `JustificationQuality.High` adds bounded glyph-advance and letter-spacing adjustment.
- Tests: tests/PowerSharp.Text.Tests/Layout/HighQualityJustifierTests.cs.

#### T12.27.03 — JLREQ, CLREQ and KLREQ modes

- Status: todo
- Estimate: L
- Depends on: none
- Spec: FR-LYT-213
- Files: src/PowerSharp.Text/Layout/Cjk/CjkTypography.cs, src/PowerSharp.Text/Layout/Cjk/PunctuationAdjustment.cs
- Done when: The three modes apply punctuation width adjustment, line-start and line-end adjustment and inter-script spacing from the W3C documents.
- Tests: tests/PowerSharp.Text.Tests/Layout/Cjk/CjkTypographyTests.cs uses examples from the W3C documents.

#### T12.27.04 — Persistent font index

- Status: done
- Estimate: M
- Depends on: none
- Spec: FR-LYT-045
- Files: src/PowerSharp.Text/Fonts/FontIndexCache.cs
- Done when: With `IndexCacheDirectory`, the index persists and reloads with change detection, never changing resolution results.
- Tests: tests/PowerSharp.Text.Tests/Fonts/FontIndexCacheTests.cs compares resolution with and without the cache.

#### T12.27.05 — Unicode version adoption

- Status: todo
- Estimate: S
- Depends on: none
- Spec: FR-LYT-115
- Files: eng/unicode/README.md, .github/workflows/unicode-check.yml
- Done when: A scheduled check compares the pinned UCD version with the latest release and opens an issue; the adoption steps (regenerate, rerun conformance, update the standards index) are documented.
- Tests: Manual run of the workflow recorded in the PR.

### S12.28 — Font programs embedded in PDF files

- Status: todo
- Milestone: M6
- Priority: P1
- Depends on: S12.01
- Spec: FR-LYT-030..032
- Story: As the PDF importer, I want to load bare CFF programs and damaged or subset TrueType programs with caller-supplied metrics, so that text from PDF files keeps its fonts.
- Acceptance criteria:
  1. Name-keyed and CID-keyed bare CFF programs load as faces with outlines and widths.
  2. Embedded-program tolerance loads subset and damaged sfnt programs with diagnostics, never exceptions.
  3. Glyphs are reachable by glyph ID, CID, encoding code and glyph name.

#### T12.28.01 — Bare CFF faces

- Status: done
- Estimate: M
- Depends on: T12.01.05, T12.01.08
- Spec: FR-LYT-030, FR-LYT-032
- Files: src/PowerSharp.Text/Fonts/OpenType/Cff/BareCffFace.cs, src/PowerSharp.Text/Fonts/FontFace.LoadCff.cs
- Done when: `FontFace.LoadCff` builds faces from `Type1C` and `CIDFontType0C` programs with outlines, charstring widths, `FontMatrix` units and `FontBBox` metrics, and lookup by glyph name, CID and CFF encoding code.
- Tests: tests/PowerSharp.Text.Tests/Fonts/BareCffTests.cs loads programs extracted from openly licensed OpenType CFF fonts and asserts outlines, widths and lookups.

#### T12.28.02 — Embedded-program tolerance and metric overrides

- Status: done
- Estimate: M
- Depends on: T12.01.08
- Spec: FR-LYT-031, FR-LYT-032
- Files: src/PowerSharp.Text/Fonts/OpenType/EmbeddedProgramRepair.cs, src/PowerSharp.Text/Fonts/FontLoadOptions.cs, src/PowerSharp.Text/Fonts/FontMetricOverrides.cs
- Done when: `Tolerance = Embedded` defaults or repairs missing `cmap`, `OS/2`, `post`, `name`, `hhea` and `hmtx`, bad checksums and `loca`/`glyf` mismatches with PS1202 per fault, fails only without usable `head` and outlines (PS1201), and applies caller metric overrides.
- Tests: tests/PowerSharp.Text.Tests/Fonts/EmbeddedProgramToleranceTests.cs removes or corrupts each table of a fixture font and asserts the face still loads with the expected diagnostics.

#### T12.28.03 — Fuzzing embedded programs

- Status: done
- Estimate: S
- Depends on: T12.28.01, T12.28.02, T12.21.03
- Spec: FR-LYT-435, TR-LYT-002
- Files: fuzz/Fonts/EmbeddedProgramFuzzTarget.cs
- Done when: A fuzz target covers bare CFF and tolerant sfnt loading with seeds from subset fonts and has run one CPU-hour clean.
- Tests: Fuzz run report attached to the PR.

