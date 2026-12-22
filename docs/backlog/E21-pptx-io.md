# E21 — PPTX / PresentationML I/O

- Status: todo
- Milestones: M1, M2, M5, M6, M7
- Priority: P0
- Spec: [21-pptx-io.md](../spec/21-pptx-io.md)
- Depends on: E01, E04, E05, E06, E07
- Goal: PowerSharp reads and writes every PPTX-family variant and conformance class losslessly and deterministically, preserving everything it does not model, with a framework that area epics plug their element mappings into without touching the reader or writer core.

## Scope

The reader and writer frameworks, preservation (unknown content, extension lists, markup compatibility, unknown parts), the presentation, page and settings parts with element hand-offs to area epics, variants and macro policy, Strict and first-edition conformance, flat OPC, thumbnails, PPTX save options and exceptions, repairs, inspection, property updates, the text scanner, the AI surface for package-level information, and the round-trip, schema, fuzzing and performance suites. Element mappings inside parts belong to the area epics (E07–E20); ZIP, OPC, CFB and MCE primitives to E06; encryption to E32.

## Exit criteria

1. The M1 corpus round-trips with zero semantic diffs outside documented normalizations and every file opens in PowerPoint without repair (TR-PPTX-002, TR-PPTX-003).
2. The TR-ARC-002 preservation test passes for every part kind (TR-PPTX-005), and every extension-table row is verified (TR-PPTX-008).
3. Saved packages validate against the Transitional or Strict schemas and the Microsoft extension schemas (TR-PPTX-004); all variants and classes round-trip (TR-PPTX-009).
4. The fuzzing suite runs nightly without crashes, hangs or limit breaches (TR-PPTX-012).
5. NFR-PPTX-001..007 meet their budgets.

## Stories

### S21.01 — PPTX reader framework

- Status: todo
- Milestone: M1
- Priority: P0
- Depends on: S06.01, S06.02, S06.03, S01.05, S01.07, S04.05, S05.01
- Spec: FR-PPTX-020..031, FR-PPTX-033, FR-PPTX-006, FR-PPTX-242
- Story: As a format implementer, I want one streaming reader framework with a part graph, content-type dispatch, lazy parts and a repair catalog, so that each area epic only writes element mappers.
- Acceptance criteria:
  1. A package with unknown part kinds and unregistered elements loads, keeps everything, and reports repairs with part and element path.
  2. Binary parts are never read during load; lazy parts parse on first access.
  3. Strict input reaches mappers with Transitional names and correct value decoding.

#### T21.01.01 — Part table and part kinds

- Status: done
- Estimate: S
- Depends on: none
- Spec: FR-PPTX-021, SR-PPTX-002
- Files: src/PowerSharp/Formats/Pptx/PartKind.cs, src/PowerSharp/Formats/Pptx/PptxPartTable.cs, src/PowerSharp/Formats/Pptx/PptxVariants.cs
- Done when: A static table holds every row of chapter 21 §5.1 and §5.2 (content type, relationship types in both conformance classes, naming family, owner, binary or XML) with lookups by content type and by relationship type.
- Tests: tests/PowerSharp.Tests/Formats/Pptx/PptxPartTableTests.cs checks every row, case-insensitive lookups and both conformance forms.

#### T21.01.02 — Part graph

- Status: done
- Estimate: M
- Depends on: T21.01.01, S06.02
- Spec: FR-PPTX-020, FR-PPTX-033
- Files: src/PowerSharp/Formats/Pptx/PartGraph.cs, src/PowerSharp/Formats/Pptx/RelationshipResolver.cs
- Done when: The graph is built breadth-first per chapter 21 §6.1 with RFC 3986 resolution, external relationships recorded, and repairs PS2104, PS2105, PS2107 and PS2113.
- Tests: tests/PowerSharp.Tests/Formats/Pptx/PartGraphTests.cs covers relative and absolute targets, `..` segments, percent-encoding, escaping targets, missing targets, case conflicts, cycles and unreachable parts.

#### T21.01.03 — Content-type dispatch

- Status: done
- Estimate: S
- Depends on: T21.01.02
- Spec: FR-PPTX-021, FR-PPTX-022
- Files: src/PowerSharp/Formats/Pptx/PartDispatcher.cs
- Done when: Parts dispatch by content type, fall back to relationship type with PS2101 or PS2102, and unknown kinds become preserved parts.
- Tests: tests/PowerSharp.Tests/Formats/Pptx/PartDispatcherTests.cs covers known, missing, mismatched and unknown content types.

#### T21.01.04 — Streaming XML read context

- Status: done
- Estimate: M
- Depends on: T21.01.03, S06.02, S06.03
- Spec: FR-PPTX-023..026, FR-PPTX-031, FR-PPTX-006
- Files: src/PowerSharp/Formats/Pptx/PptxReadContext.cs, src/PowerSharp/Formats/Pptx/PptxNameTable.cs, src/PowerSharp/Formats/Pptx/ElementPath.cs
- Done when: Parts are read with the chapter 06 secure reader factory and chapter 05 limits, a shared pre-populated `NameTable`, Strict-to-Transitional name translation, MCE processing, element-path tracking for diagnostics and cancellation checks every 4096 nodes.
- Tests: tests/PowerSharp.Tests/Formats/Pptx/PptxReadContextTests.cs covers DTD rejection, depth and size limits, translated names, element paths in diagnostics and cancellation.

#### T21.01.05 — Value decoding integration

- Status: done
- Estimate: S
- Depends on: T21.01.04, S04.05
- Spec: FR-PPTX-027
- Files: src/PowerSharp/Formats/Pptx/PptxValueReader.cs
- Done when: Mappers read attributes through helpers that call chapter 04 codecs with the package's `OoxmlValueSyntax` and accept both lexical forms of union types.
- Tests: tests/PowerSharp.Tests/Formats/Pptx/PptxValueReaderTests.cs covers percentages, universal measures, booleans and out-of-range values in both syntaxes.

#### T21.01.06 — Blob registration and lazy parts

- Status: done
- Estimate: M
- Depends on: T21.01.03, S01.07
- Spec: FR-PPTX-028, FR-PPTX-029
- Files: src/PowerSharp/Formats/Pptx/LazyPartRegistry.cs, src/PowerSharp/Formats/Pptx/BinaryPartRegistrar.cs
- Done when: Binary parts are registered in the blob store as package-range sources without reading bytes, and area epics can register lazily parsed part kinds that parse on first access.
- Tests: tests/PowerSharp.Tests/Formats/Pptx/LazyPartTests.cs asserts zero payload bytes read during load (blob-store counters) and single parsing on concurrent first access.

#### T21.01.07 — Element hand-off table

- Status: done
- Estimate: S
- Depends on: T21.01.04
- Spec: FR-PPTX-030
- Files: src/PowerSharp/Formats/Pptx/PptxElementHandlers.cs
- Done when: A static table maps (part kind, element name) to read and write delegates as listed in chapter 21 §6.2, with an "unhandled child" callback that the preservation story wires to the recorder.
- Tests: tests/PowerSharp.Tests/Formats/Pptx/ElementHandlerTests.cs dispatches to fake handlers and records unhandled children with their positions.

#### T21.01.08 — Repair catalog and load report

- Status: done
- Estimate: M
- Depends on: T21.01.04, T05.01.01, T07.15.02
- Spec: FR-PPTX-240, FR-PPTX-242
- Files: src/PowerSharp/Formats/Pptx/RepairCatalog.cs, src/PowerSharp/Formats/Pptx/LoadReport.cs
- Done when: PS2101–PS2122 are registered as diagnostic descriptors, repairs report once per (code, part), strict-mode escalation follows chapter 21 §6.10, and `Presentation.LoadReport` lists repairs, preserved counts, lazy parts and stage timings.
- Tests: tests/PowerSharp.Tests/Formats/Pptx/RepairCatalogTests.cs covers deduplication, escalation flags and report contents.

### S21.02 — PPTX writer framework

- Status: todo
- Milestone: M1
- Priority: P0
- Depends on: S21.01, S06.01, S04.06, S01.04
- Spec: FR-PPTX-005, FR-PPTX-007, FR-PPTX-060..074, SR-PPTX-003, SR-PPTX-005
- Story: As a format implementer, I want a deterministic writer with stable names, relationship IDs, content types and ZIP order and verbatim copy of unchanged parts, so that saves are minimal, reproducible and fast.
- Acceptance criteria:
  1. Saving the same model twice gives identical bytes.
  2. Unchanged parts are copied byte for byte; changed parts and their dependents are rewritten.
  3. A failing save never truncates an existing file.

#### T21.02.01 — XML writing conventions

- Status: done
- Estimate: S
- Depends on: S04.06
- Spec: FR-PPTX-060..062
- Files: src/PowerSharp/Formats/Pptx/PptxXmlWriter.cs, src/PowerSharp/Formats/Pptx/NamespaceOrder.cs
- Done when: Parts are written with the declaration and CR LF, UTF-8 without BOM, no indentation, root-level namespace declarations in the order of chapter 21 §6.8, and helpers that write attributes in schema order with chapter 04 formatting.
- Tests: tests/PowerSharp.Tests/Formats/Pptx/PptxXmlWriterTests.cs compares output bytes with golden snippets.

#### T21.02.02 — Part naming allocator

- Status: done
- Estimate: M
- Depends on: T21.01.01
- Spec: FR-PPTX-063
- Files: src/PowerSharp/Formats/Pptx/PartNameAllocator.cs
- Done when: `Preserve` and `Normalize` follow chapter 21 §6.4 for every family, including modern comment parts.
- Tests: tests/PowerSharp.Tests/Formats/Pptx/PartNameAllocatorTests.cs covers gaps, case-insensitive collisions, normalization order and deterministic repeat runs.

#### T21.02.03 — Relationship IDs and relationship parts

- Status: done
- Estimate: S
- Depends on: T21.02.02
- Spec: FR-PPTX-064, FR-PPTX-070, FR-PPTX-071, SR-PPTX-003, SR-PPTX-005
- Files: src/PowerSharp/Formats/Pptx/RelationshipIdAllocator.cs, src/PowerSharp/Formats/Pptx/RelationshipPartWriter.cs
- Done when: Loaded IDs are kept, new IDs follow chapter 21 §6.5, targets are relative, external relationships keep their target strings, and relationship parts are sorted as SR-PPTX-003 requires.
- Tests: tests/PowerSharp.Tests/Formats/Pptx/RelationshipIdAllocatorTests.cs covers mixed numeric and non-numeric IDs, preserved relationships and normalization.

#### T21.02.04 — Content types builder

- Status: done
- Estimate: S
- Depends on: T21.01.01
- Spec: FR-PPTX-065
- Files: src/PowerSharp/Formats/Pptx/ContentTypesBuilder.cs
- Done when: `Default` and `Override` entries follow FR-PPTX-065 with ordinal-ignore-case sorting.
- Tests: tests/PowerSharp.Tests/Formats/Pptx/ContentTypesBuilderTests.cs covers shared extensions, mixed types per extension and unknown parts.

#### T21.02.05 — ZIP entry order and timestamps

- Status: done
- Estimate: S
- Depends on: T21.02.02, S06.01
- Spec: FR-PPTX-066
- Files: src/PowerSharp/Formats/Pptx/ZipEntryOrderer.cs
- Done when: Entries follow chapter 21 §6.7 and carry `ZipTimestamp`.
- Tests: tests/PowerSharp.Tests/Formats/Pptx/ZipEntryOrdererTests.cs checks the order for a deck with notes, comments, media, custom XML and preserved parts.

#### T21.02.06 — Dirty-part planner and verbatim copy

- Status: done
- Estimate: L
- Depends on: T21.02.03, T01.04.03, S06.01
- Spec: FR-PPTX-067, FR-PPTX-068
- Files: src/PowerSharp/Formats/Pptx/DirtyPartPlanner.cs, src/PowerSharp/Formats/Pptx/VerbatimCopier.cs, src/PowerSharp/Formats/Pptx/SourcePartTracker.cs
- Done when: Nodes record their source part, mutations mark it dirty, the planner applies every condition of chapter 21 §6.6, and verbatim parts are copied with their compressed data and CRC through chapter 06's raw-entry API.
- Tests: tests/PowerSharp.Tests/Formats/Pptx/DirtyPartPlannerTests.cs covers single-slide edits, renamed targets, slide-list changes, conformance changes and `ForceRewrite`.

#### T21.02.07 — Orphans and plan assembly

- Status: done
- Estimate: S
- Depends on: T21.02.06
- Spec: FR-PPTX-069, FR-PPTX-074
- Files: src/PowerSharp/Formats/Pptx/PartPlan.cs
- Done when: Unreachable parts and unreferenced blobs are not written, and save-time invariant violations throw `InvalidOperationException` naming the element ref.
- Tests: tests/PowerSharp.Tests/Formats/Pptx/PartPlanTests.cs covers removed images, removed slides with notes, and a master without layouts.

#### T21.02.08 — Streaming, atomic and deterministic saves

- Status: done
- Estimate: M
- Depends on: T21.02.05, T21.02.07
- Spec: FR-PPTX-005, FR-PPTX-007, FR-PPTX-072, FR-PPTX-073
- Files: src/PowerSharp/Formats/Pptx/PptxWriter.cs (path saves reuse src/PowerSharp.Primitives/IO/AtomicFileWriter.cs, which already implements spec 05 §6.8)
- Done when: The writer streams parts and blobs, reports progress per part, writes path targets through a same-directory temporary file and replace, and produces identical bytes for identical inputs.
- Tests: tests/PowerSharp.Tests/Formats/Pptx/PptxWriterTests.cs covers a failure injected mid-save (target unchanged), progress events, and double-save byte equality.

#### T21.02.09 — Public raw-entry opener for verbatim copy

- Status: done
- Estimate: S
- Depends on: T21.02.06
- Spec: FR-PKG-067, TR-PPTX-006
- Files: src/PowerSharp.Packaging/Zip/ZipPackageReader.cs, src/PowerSharp/Formats/Pptx/VerbatimCopier.cs, tests/PowerSharp.Tests/Formats/Pptx/VerbatimCopyTests.cs
- Done when: The source side of a verbatim copy is reachable through the public API that FR-PKG-067 and spec 06 section 3.4 describe (`ZipReader.OpenRawEntry` is internal today, and so is `OpcPackage.OpenRawEntry`; found by T21.02.06), the PPTX loader's `IRawEntrySource` uses it, and an unchanged part is copied with its compressed bytes, method and CRC.
- Tests: tests/PowerSharp.Tests/Formats/Pptx/VerbatimCopyTests.cs compares the raw entry bytes of unchanged parts before and after a save of an edited package.

### S21.03 — Preservation in PPTX

- Status: todo
- Milestone: M1
- Priority: P0
- Depends on: S21.01, S21.02, S01.05, S06.03
- Spec: FR-PPTX-032, FR-PPTX-100..110, SR-PPTX-040..043, TR-ARC-002
- Story: As a user with decks from newer Office versions or other tools, I want everything PowerSharp does not understand kept exactly, so that round trips never lose content.
- Acceptance criteria:
  1. Unknown elements, attributes, extensions, alternate content and parts are re-emitted at their anchors.
  2. The TR-ARC-002 injection test passes on synthetic part kinds through the framework.
  3. The preserved-content inventory lists every preserved item.

#### T21.03.01 — Preservation recorder

- Status: done
- Estimate: M
- Depends on: T21.01.07, T01.05.01
- Spec: FR-PPTX-100, FR-PPTX-101
- Files: src/PowerSharp/Formats/Pptx/Preservation/PreservedXmlRecorder.cs
- Done when: Unknown children and attributes are captured with their anchors, namespace declarations and MCE context, wired to the hand-off table's unhandled-child callback.
- Tests: tests/PowerSharp.Tests/Formats/Pptx/Preservation/PreservedXmlRecorderTests.cs covers each anchor kind and nested unknown content.

#### T21.03.02 — Preserved payload emitter

- Status: done
- Estimate: M
- Depends on: T21.03.01, T21.02.01
- Spec: FR-PPTX-105, SR-PPTX-040, SR-PPTX-042
- Files: src/PowerSharp/Formats/Pptx/Preservation/PreservedXmlEmitter.cs
- Done when: Payloads are re-emitted at their anchors with their prefixes, root declarations cover their namespaces, and `mc:Ignorable` is rewritten per SR-PPTX-040.
- Tests: tests/PowerSharp.Tests/Formats/Pptx/Preservation/PreservedXmlEmitterTests.cs asserts byte-identical payloads and correct `mc:Ignorable` lists.

#### T21.03.03 — Extension table and extension lists

- Status: done
- Estimate: M
- Depends on: T21.03.01
- Spec: FR-PPTX-102..104, SR-PPTX-043
- Files: src/PowerSharp/Formats/Pptx/PptxExtensionTable.cs, src/PowerSharp/Formats/Pptx/Preservation/ExtensionListHandler.cs
- Done when: The static table holds every row of chapter 21 §5.6 with owner slots, known extensions dispatch to owners, unknown ones are preserved in order, new ones are appended in table order, and URIs compare ignoring case and braces.
- Tests: tests/PowerSharp.Tests/Formats/Pptx/Preservation/ExtensionListTests.cs covers mixed known and unknown entries, case and brace variants and ordering after edits.

#### T21.03.04 — Alternate content strategy

- Status: done
- Estimate: L
- Depends on: T21.03.02, S06.03
- Spec: FR-PPTX-106, SR-PPTX-041
- Files: src/PowerSharp/Formats/Pptx/Preservation/AlternateContentPreserver.cs, src/PowerSharp/Formats/Pptx/Preservation/UnderstoodNamespaces.cs
- Done when: Every step of chapter 21 §6.3 is implemented, including the generated understood-namespace set, content hashes of produced nodes, owner-registered alternate-content writers and PS2111 and PS2112.
- Tests: tests/PowerSharp.Tests/Formats/Pptx/Preservation/AlternateContentTests.cs covers unchanged, changed, deleted, fallback-only and unresolved blocks and nesting up to `MaxAlternateContentDepth`.

#### T21.03.05 — Preserved parts and reference remapping

- Status: done
- Estimate: S
- Depends on: T21.03.02, T01.05.02
- Spec: FR-PPTX-032, FR-PPTX-108
- Files: src/PowerSharp/Formats/Pptx/Preservation/PreservedPartCopier.cs
- Done when: Unknown parts are copied with their relationship parts and re-linked; relationship references inside payloads are remapped when targets are renamed.
- Tests: tests/PowerSharp.Tests/Formats/Pptx/Preservation/PreservedPartTests.cs renames a target and checks every recorded reference.

#### T21.03.06 — Non-ignorable unknown content

- Status: done
- Estimate: XS
- Depends on: T21.03.01
- Spec: FR-PPTX-107
- Files: src/PowerSharp/Formats/Pptx/Preservation/PreservedXmlRecorder.cs
- Done when: Non-ignorable content in non-understood namespaces is preserved with PS2110 and fails under `RepairPolicy.Strict`.
- Tests: tests/PowerSharp.Tests/Formats/Pptx/Preservation/NonIgnorableContentTests.cs.

#### T21.03.07 — TR-ARC-002 injection test on the framework

- Status: done
- Estimate: M
- Depends on: T21.03.04, T21.03.05
- Spec: TR-ARC-002
- Files: tests/PowerSharp.Tests/Formats/Pptx/Preservation/PreservationInjectionTests.cs, tests/PowerSharp.Tests/Formats/Pptx/Preservation/SyntheticPartKinds.cs (the framework is internal, and only PowerSharp.Tests sees internals)
- Done when: Synthetic part kinds read and written through the framework receive injected unknown elements, attributes, extensions, alternate content and parts at every anchor kind, and re-emission is byte-identical.
- Tests: The injection test itself; the real part kinds are covered by T21.16.05.

#### T21.03.08 — Preserved content inventory

- Status: done
- Estimate: S
- Depends on: T21.03.05
- Spec: FR-PPTX-109, FR-PPTX-110
- Files: src/PowerSharp/Formats/Pptx/Preservation/PreservedContentInventory.cs
- Done when: `Presentation.PreservedContent` lists payloads and parts with owner ref, anchor, kind, name or URI, size and reason, including Microsoft 365 constructs kept generically.
- Tests: tests/PowerSharp.Tests/Formats/Pptx/Preservation/PreservedContentInventoryTests.cs.

### S21.04 — Presentation, slide, master, layout and notes parts

- Status: todo
- Milestone: M1
- Priority: P0
- Depends on: S21.01, S21.02, S21.03, S07.01, S07.08
- Spec: FR-PPTX-130..140, FR-PPTX-076, SR-PPTX-020..024, SR-PPTX-030..035, SR-DOM-001..011, SR-DOM-020..025, SR-DOM-090..095, SR-DOM-100..104
- Story: As a format implementer, I want the PresentationML part structure read and written with hand-offs to area epics, so that decks round-trip from day one and gain detail as each area epic lands.
- Acceptance criteria:
  1. Every child of `p:presentation`, the page roots and the settings parts is mapped or handed off; unregistered children are preserved in place.
  2. A corpus deck with shapes, text, charts and media round-trips without semantic diff even before those area mappers exist.

#### T21.04.01 — Presentation part reader

- Status: done
- Estimate: M
- Depends on: T21.01.07, T07.01.03, T07.08.04, T07.08.05
- Spec: FR-PPTX-130, FR-PPTX-131, SR-DOM-001..011, SR-PPTX-024
- Files: src/PowerSharp/Formats/Pptx/Parts/PresentationPartReader.cs
- Done when: Attributes, ID lists, sizes, custom shows, photo album, kinsoku and customer data are read into the chapter 07 model; `p:embeddedFontLst`, `p:defaultTextStyle` and `p:modifyVerifier` go through the hand-off table; `p:smartTags` is preserved; ID repairs report PS0701, PS0702 and PS2109.
- Tests: tests/PowerSharp.Tests/Formats/Pptx/Parts/PresentationPartReaderTests.cs covers each element, defaults, ID repairs and unregistered hand-offs being preserved.

#### T21.04.02 — Presentation part writer

- Status: done
- Estimate: M
- Depends on: T21.04.01, T21.02.03
- Spec: SR-PPTX-020, SR-PPTX-021, SR-PPTX-005, FR-PPTX-075
- Files: src/PowerSharp/Formats/Pptx/Parts/PresentationPartWriter.cs
- Done when: `p:presentation` is written in schema order with mandatory ID lists, new relationships in SR-PPTX-005 order, and the conformance attribute per class.
- Tests: tests/PowerSharp.Tests/Formats/Pptx/Parts/PresentationPartWriterTests.cs round-trips the reader fixtures and checks an empty presentation.

#### T21.04.03 — Slide and notes-slide parts

- Status: done
- Estimate: M
- Depends on: T21.04.01
- Spec: FR-PPTX-132, FR-PPTX-135, SR-PPTX-030, SR-PPTX-033..035, SR-DOM-020, SR-DOM-023..025
- Files: src/PowerSharp/Formats/Pptx/Parts/SlidePartMapper.cs, src/PowerSharp/Formats/Pptx/Parts/NotesSlidePartMapper.cs, src/PowerSharp/Formats/Pptx/Parts/CommonSlideDataMapper.cs
- Done when: Root attributes, `p:cSld` with name and creation ID, hand-offs for background, shape tree, controls, color-map override, transition and timing, relationships to layout and notes, and repairs PS0704 and PS2119 are implemented in both directions.
- Tests: tests/PowerSharp.Tests/Formats/Pptx/Parts/SlidePartMapperTests.cs covers hidden slides, missing layouts, notes linkage and preserved hand-offs.

#### T21.04.04 — Layout and master parts

- Status: done
- Estimate: M
- Depends on: T21.04.03
- Spec: FR-PPTX-133, FR-PPTX-134, FR-PPTX-140, SR-PPTX-031, SR-PPTX-032, SR-DOM-021, SR-DOM-022
- Files: src/PowerSharp/Formats/Pptx/Parts/SlideLayoutPartMapper.cs, src/PowerSharp/Formats/Pptx/Parts/SlideMasterPartMapper.cs
- Done when: Layout and master roots, `p:sldLayoutIdLst`, required master and theme relationships, hand-offs for color maps, text styles, transitions and timing, and repairs PS2120 and PS2121 are implemented.
- Tests: tests/PowerSharp.Tests/Formats/Pptx/Parts/LayoutMasterPartTests.cs covers every layout type token, unlisted layouts and masters without layouts.

#### T21.04.05 — Notes-master and handout-master parts

- Status: done
- Estimate: S
- Depends on: T21.04.04
- Spec: FR-PPTX-136, SR-PPTX-033
- Files: src/PowerSharp/Formats/Pptx/Parts/NotesMasterPartMapper.cs, src/PowerSharp/Formats/Pptx/Parts/HandoutMasterPartMapper.cs
- Done when: Both roots map in both directions with theme relationships; notes slides without a notes master get the default (PS0711) and extra masters are preserved unused (PS0723).
- Tests: tests/PowerSharp.Tests/Formats/Pptx/Parts/NotesHandoutMasterPartTests.cs.

#### T21.04.06 — Presentation-properties part

- Status: done
- Estimate: S
- Depends on: T21.04.01, T07.08.03
- Spec: FR-PPTX-137, SR-DOM-100..104
- Files: src/PowerSharp/Formats/Pptx/Parts/PresPropsPartMapper.cs
- Done when: Show settings with their extensions, print settings, and preserved web, HTML and recent-color elements map in both directions.
- Tests: tests/PowerSharp.Tests/Formats/Pptx/Parts/PresPropsPartMapperTests.cs covers each show mode, ranges, extensions and preserved elements.

#### T21.04.07 — View-properties part

- Status: done
- Estimate: S
- Depends on: T21.04.01, T07.08.02
- Spec: FR-PPTX-137, SR-DOM-090..095
- Files: src/PowerSharp/Formats/Pptx/Parts/ViewPropsPartMapper.cs
- Done when: All view properties and guides map in both directions, with presentation-level `p15` guide lists taking precedence and both forms written.
- Tests: tests/PowerSharp.Tests/Formats/Pptx/Parts/ViewPropsPartMapperTests.cs.

#### T21.04.08 — Table-styles hand-off and default settings parts

- Status: done
- Estimate: S
- Depends on: T21.04.02
- Spec: FR-PPTX-076, FR-PPTX-138, FR-PPTX-139
- Files: src/PowerSharp/Formats/Pptx/Parts/TableStylesPartMapper.cs, src/PowerSharp/Formats/Pptx/Parts/DefaultSettingsParts.cs
- Done when: The table-styles part is handed to the E13 handler slot or preserved, missing settings parts read as defaults (PS2114), and the writer always emits the three settings parts.
- Tests: tests/PowerSharp.Tests/Formats/Pptx/Parts/SettingsPartsTests.cs covers absent parts and the preserved table-styles path.

### S21.05 — Content-type variants and macro policy

- Status: todo
- Milestone: M1
- Priority: P0
- Depends on: S21.04
- Spec: FR-PPTX-001..004, FR-PPTX-160..163
- Story: As a user saving templates, shows and macro-enabled decks, I want the right variant written and macros handled predictably, so that files open in PowerPoint the way I intend.
- Acceptance criteria:
  1. All six variants load, report their `SourceFormat` and save in any variant.
  2. Saving VBA to a non-macro variant drops it with PS2115 or fails under `MacroPolicy.Fail`.

#### T21.05.01 — Variant detection and source format

- Status: done
- Estimate: S
- Depends on: T21.01.01, S06.06
- Spec: FR-PPTX-001, FR-PPTX-004
- Files: src/PowerSharp/Formats/Pptx/PptxReader.cs, src/PowerSharp/Formats/Pptx/PptxVariants.cs
- Done when: The main content type selects `SourceFormat`, extension mismatches report PS2118, and non-presentation packages throw `UnsupportedFormatException`.
- Tests: tests/PowerSharp.Tests/Formats/Pptx/VariantDetectionTests.cs covers six variants, renamed files and a word-processing package.

#### T21.05.02 — Saving to a variant

- Status: done
- Estimate: S
- Depends on: T21.05.01, T21.02.04
- Spec: FR-PPTX-002, FR-PPTX-003, FR-PPTX-160
- Files: src/PowerSharp/Formats/Pptx/PptxWriter.cs
- Done when: The target `DocumentFormat` (or path extension) sets only the main content type; unsupported extensions throw `UnsupportedFormatException`.
- Tests: tests/PowerSharp.Tests/Formats/Pptx/VariantSaveTests.cs saves one deck in all six variants and compares the content types.

#### T21.05.03 — Macro policy

- Status: done
- Estimate: S
- Depends on: T21.05.02
- Spec: FR-PPTX-161, FR-PPTX-162
- Files: src/PowerSharp/Formats/Pptx/MacroPolicyApplier.cs
- Done when: Non-macro targets drop the VBA project part and relationship and ActiveX macro bindings with PS3306, or throw under `MacroPolicy.Fail`; macro targets without VBA save normally.
- Tests: tests/PowerSharp.Tests/Formats/Pptx/MacroPolicyTests.cs covers PPTM to PPTX, PPTX to PPTM and `Fail`.

#### T21.05.04 — Variant round trips

- Status: done
- Estimate: S
- Depends on: T21.05.03, S36.03, T21.22.02
- Spec: FR-PPTX-163
- Files: corpus/fixtures/variants/, tests/PowerSharp.Conformance/Pptx/VariantRoundTripTests.cs
- Done when: Team-authored files of every variant round-trip in their own variant without semantic diff.
- Tests: The round-trip test runs the chapter 36 harness.

### S21.06 — Conformance classes on read

- Status: todo
- Milestone: M1
- Priority: P0
- Depends on: S21.01, S04.05
- Spec: FR-PPTX-025, FR-PPTX-027, FR-PPTX-180, FR-PPTX-181, SR-PPTX-004
- Story: As a user receiving Strict or first-edition files, I want them to load like any other deck, so that their origin does not matter.
- Acceptance criteria:
  1. Strict and first-edition fixtures load into the same model as their Transitional equivalents.
  2. The conformance class is exposed on the presentation and on `PresentationInfo`.

#### T21.06.01 — Strict name and relationship-type translation

- Status: done
- Estimate: S
- Depends on: T21.01.04, S06.02
- Spec: FR-PPTX-025, SR-PPTX-004
- Files: src/PowerSharp/Formats/Pptx/StrictNameTranslator.cs
- Done when: Strict namespaces and relationship types translate to Transitional using chapter 06's table, for elements, attributes and relationship types.
- Tests: tests/PowerSharp.Tests/Formats/Pptx/StrictNameTranslatorTests.cs covers every namespace and relationship type in chapter 21 §5.2.

#### T21.06.02 — Conformance detection

- Status: done
- Estimate: XS
- Depends on: T21.06.01
- Spec: FR-PPTX-181
- Files: src/PowerSharp/Formats/Pptx/ConformanceDetector.cs, src/PowerSharp/Presentation.cs
- Done when: The class comes from the main part namespace and `conformance` attribute and is exposed as `Presentation.SourceConformance`.
- Tests: tests/PowerSharp.Tests/Formats/Pptx/ConformanceDetectorTests.cs.

#### T21.06.03 — Lexical forms of both classes

- Status: done
- Estimate: S
- Depends on: T21.01.05
- Spec: FR-PPTX-027
- Files: src/PowerSharp/Formats/Pptx/PptxValueReader.cs
- Done when: Percentages, measures and booleans decode in both lexical forms regardless of class, with the class's syntax as default.
- Tests: tests/PowerSharp.Tests/Formats/Pptx/LexicalFormTests.cs.

#### T21.06.04 — Strict and first-edition read fixtures

- Status: done
- Estimate: S
- Depends on: T21.06.02, S21.04, T21.22.01
- Spec: FR-PPTX-180
- Files: corpus/fixtures/conformance/, tests/PowerSharp.Conformance/Pptx/ConformanceReadTests.cs
- Done when: Pairs of Strict, Transitional and first-edition files saved by PowerPoint from the same source load into models whose DeckView Full outputs are equal.
- Tests: The read test compares DeckView JSON of each pair.

### S21.07 — Conformance classes on write

- Status: todo
- Milestone: M1
- Priority: P1
- Depends on: S21.06, S21.04
- Spec: FR-PPTX-075, FR-PPTX-182..186
- Story: As a compliance-driven user, I want to save Strict or first-edition-friendly files on request, so that I meet archival and compatibility requirements.
- Acceptance criteria:
  1. Strict output validates against the Strict schemas and opens in PowerPoint.
  2. Content Strict cannot hold is dropped with PS2116 or fails the save on request.

#### T21.07.01 — Class selection

- Status: in-progress (claude, 2026-12-21)
- Estimate: XS
- Depends on: T21.06.02
- Spec: FR-PPTX-182
- Files: src/PowerSharp/Formats/Pptx/PptxWriter.cs
- Done when: `AsLoaded`, `Transitional`, `Strict` and `Ecma376First` select the output class, and a class change marks every XML part dirty.
- Tests: tests/PowerSharp.Tests/Formats/Pptx/ConformanceSelectionTests.cs.

#### T21.07.02 — Strict writer translation

- Status: todo
- Estimate: M
- Depends on: T21.07.01, T21.06.01
- Spec: FR-PPTX-183, FR-PPTX-075
- Files: src/PowerSharp/Formats/Pptx/StrictNameTranslator.cs, src/PowerSharp/Formats/Pptx/PptxXmlWriter.cs
- Done when: Strict output uses Strict namespaces, relationship types and value syntax and writes `conformance="strict"`; preserved payloads are translated as well.
- Tests: tests/PowerSharp.Tests/Formats/Pptx/StrictWriterTests.cs compares Strict output with golden parts.

#### T21.07.03 — Strict constraints

- Status: todo
- Estimate: M
- Depends on: T21.07.02
- Spec: FR-PPTX-184
- Files: src/PowerSharp/Formats/Pptx/StrictConstraints.cs, docs/spec/21-pptx-io.md
- Done when: The Transitional-only constructs PowerSharp can emit are enumerated from ISO/IEC 29500-4 and dropped with PS2116 or rejected under `StrictContentPolicy.Fail`; the list is recorded in chapter 21 §6.9.
- Tests: tests/PowerSharp.Tests/Formats/Pptx/StrictConstraintsTests.cs covers VML parts and each listed attribute.

#### T21.07.04 — First-edition constraints

- Status: todo
- Estimate: S
- Depends on: T21.07.01
- Spec: FR-PPTX-185
- Files: src/PowerSharp/Formats/Pptx/FirstEditionConstraints.cs
- Done when: `Ecma376First` output omits `conformance`, writes integer forms only and omits the constructs listed from [MS-OE376].
- Tests: tests/PowerSharp.Tests/Formats/Pptx/FirstEditionWriterTests.cs.

#### T21.07.05 — Strict acceptance

- Status: todo
- Estimate: S
- Depends on: T21.07.03, S36.05
- Spec: FR-PPTX-186
- Files: tests/PowerSharp.Conformance/Pptx/StrictAcceptanceTests.cs, docs/testing/manual/strict-output.md
- Done when: Strict outputs of the fixture set validate against the ISO/IEC 29500 Strict schemas and the manual record shows PowerPoint opening them without repair.
- Tests: The acceptance test validates the saved files.

### S21.08 — Flat OPC XML

- Status: todo
- Milestone: M1
- Priority: P1
- Depends on: S21.02, S06.05
- Spec: FR-PPTX-200..202, SR-PPTX-050, SR-PPTX-051
- Story: As an integrator using XML pipelines, I want to load and save single-file flat XML presentations, so that I can process decks with XML tools.
- Acceptance criteria:
  1. Flat OPC files load through the normal pipeline and save with the processing instruction and part order of chapter 21.
  2. PowerPoint opens the output without repair.

#### T21.08.01 — Flat OPC read integration

- Status: in-progress (claude, 2026-12-21)
- Estimate: S
- Depends on: S06.05, T21.01.02
- Spec: FR-PPTX-200, SR-PPTX-051
- Files: src/PowerSharp/Formats/Pptx/PptxReader.cs
- Done when: Flat OPC containers feed the part graph with XML parts from `pkg:xmlData` or `pkg:binaryData` in any order.
- Tests: tests/PowerSharp.Tests/Formats/Pptx/FlatOpcReadTests.cs.

#### T21.08.02 — Flat OPC writer

- Status: todo
- Estimate: M
- Depends on: T21.08.01, T21.02.05
- Spec: FR-PPTX-201, SR-PPTX-050
- Files: src/PowerSharp/Formats/Pptx/FlatOpcPptxWriter.cs
- Done when: Output starts with the `mso-application` instruction, writes parts in chapter 21 §6.7 order with XML inline and binaries in 76-character base64 lines, and streams binaries from the blob store.
- Tests: tests/PowerSharp.Tests/Formats/Pptx/FlatOpcWriterTests.cs compares golden output and checks streaming memory use.

#### T21.08.03 — Flat OPC acceptance

- Status: todo
- Estimate: S
- Depends on: T21.08.02, S36.03
- Spec: FR-PPTX-202
- Files: tests/PowerSharp.Conformance/Pptx/FlatOpcRoundTripTests.cs, docs/testing/manual/flat-opc.md
- Done when: ZIP to flat XML to ZIP round trips have no semantic diff and the manual record shows PowerPoint opening flat XML output.
- Tests: The round-trip test.

### S21.09 — Save options, exceptions and slide subsets

- Status: todo
- Milestone: M1
- Priority: P0
- Depends on: S21.02, S01.08
- Spec: FR-PPTX-009, FR-PPTX-220..225, IR-PPTX-001, IR-PPTX-002, IR-PPTX-004
- Story: As an API user, I want PPTX save options and failures to follow the PowerSharp conventions, so that saving behaves like every other format.
- Acceptance criteria:
  1. `PptxSaveOptions` validates and composes into `SaveOptions`.
  2. Unrecoverable inputs and unsupported packages raise the specified exceptions with diagnostic codes.

#### T21.09.01 — PptxSaveOptions

- Status: done
- Estimate: S
- Depends on: T01.08.01
- Spec: FR-PPTX-220, IR-PPTX-001
- Files: src/PowerSharp/Formats/Pptx/PptxSaveOptions.cs, src/PowerSharp/Formats/Pptx/PptxEnums.cs
- Done when: The record and enums of chapter 21 §3.4 exist with defaults and `Validate()`.
- Tests: tests/PowerSharp.Tests/Formats/Pptx/PptxSaveOptionsTests.cs.

#### T21.09.02 — SaveOptions composition

- Status: done
- Estimate: S
- Depends on: T21.09.01, T21.02.08
- Spec: FR-PPTX-221, IR-PPTX-004
- Files: src/PowerSharp/SaveOptions.cs, src/PowerSharp/Formats/Pptx/PptxWriter.cs
- Done when: `SaveOptions.Pptx` carries the PPTX options and the writer honours every shared member listed in FR-PPTX-221.
- Tests: tests/PowerSharp.Tests/Formats/Pptx/SaveOptionsCompositionTests.cs covers each shared member.

#### T21.09.03 — Exceptions for unrecoverable packages

- Status: done
- Estimate: S
- Depends on: T21.01.03
- Spec: FR-PPTX-222..224
- Files: src/PowerSharp/Formats/Pptx/PptxReader.cs
- Done when: Each unrecoverable condition throws `CorruptDocumentException` with part, line or offset, reason and code; other document types throw `UnsupportedFormatException`; writer failures keep targets intact.
- Tests: tests/PowerSharp.Tests/Formats/Pptx/PptxExceptionTests.cs covers each condition.

#### T21.09.04 — Zip64 and compression pass-through

- Status: done
- Estimate: XS
- Depends on: T21.09.02, S06.01
- Spec: FR-PPTX-225
- Files: src/PowerSharp/Formats/Pptx/PptxWriter.cs
- Done when: `Zip64` and `Compression` reach chapter 06's ZIP writer unchanged.
- Tests: tests/PowerSharp.Tests/Formats/Pptx/ZipOptionsTests.cs checks Zip64 records with `Always`.

#### T21.09.05 — Format table registration

- Status: done
- Estimate: XS
- Depends on: T21.09.02, T01.09.02
- Spec: IR-PPTX-002
- Files: src/PowerSharp/Formats/FormatTable.cs
- Done when: The PPTX reader and writer are entries of the static format table for the six variants and flat XML.
- Tests: tests/PowerSharp.Tests/Formats/FormatTableTests.cs.

#### T21.09.06 — Saving slide subsets

- Status: done
- Estimate: M
- Depends on: T21.09.02, T21.04.02
- Spec: FR-PPTX-009
- Files: src/PowerSharp/Formats/Pptx/SlideSubsetPlanner.cs
- Done when: `SaveOptions.Slides` writes only the selected slides with their notes and comments, trims sections and custom shows, and writes hyperlinks to omitted slides as no action, without mutating the model.
- Tests: tests/PowerSharp.Tests/Formats/Pptx/SlideSubsetTests.cs.

### S21.10 — Thumbnails

- Status: todo
- Milestone: M2
- Priority: P1
- Depends on: S21.02, S24.01, S25.07
- Spec: FR-PPTX-210..213, RR-PPTX-001..003, IR-PPTX-005
- Story: As a desktop developer, I want saved decks to carry an up-to-date thumbnail, so that file browsers show the right preview.
- Acceptance criteria:
  1. Each `ThumbnailPolicy` behaves as specified with and without a service.
  2. Generated thumbnails match the reference render of the first visible slide.

#### T21.10.01 — Thumbnail policy in the writer

- Status: in-progress (claude, 2026-12-22)
- Estimate: S
- Depends on: T21.09.02
- Spec: FR-PPTX-210, FR-PPTX-212, FR-PPTX-213
- Files: src/PowerSharp/Formats/Pptx/ThumbnailPlanner.cs
- Done when: The four policies decide whether to keep, remove or regenerate the thumbnail part, stale thumbnails report PS2117, and generated ones are written with the package relationship.
- Tests: tests/PowerSharp.Tests/Formats/Pptx/ThumbnailPlannerTests.cs uses a fake service.

#### T21.10.02 — IThumbnailService contract

- Status: in-progress (claude, 2026-12-22)
- Estimate: XS
- Depends on: T01.09.03
- Spec: IR-PPTX-005
- Files: src/PowerSharp/Formats/LayoutServices.cs, src/PowerSharp/Formats/Pptx/IThumbnailService.cs
- Done when: `LayoutServices.Thumbnail` exposes the service and `ThumbnailRequest`.
- Tests: Compile-only plus the fake service of T21.10.01.

#### T21.10.03 — Rendering implementation

- Status: todo
- Estimate: M
- Depends on: T21.10.02, S24.01, S25.07
- Spec: FR-PPTX-211, RR-PPTX-001, RR-PPTX-002
- Files: src/PowerSharp.Rendering/Thumbnails/ThumbnailService.cs
- Done when: The service renders the chosen slide at a 256-pixel long edge on white and encodes a baseline 4:2:0 JPEG at quality 85 without metadata.
- Tests: tests/PowerSharp.Rendering.Tests/Thumbnails/ThumbnailServiceTests.cs checks size, markers and absence of APP1/APP2 segments.

#### T21.10.04 — Slide choice and rejection

- Status: todo
- Estimate: XS
- Depends on: T21.10.01
- Spec: FR-PPTX-211, RR-PPTX-003
- Files: src/PowerSharp/Formats/Pptx/ThumbnailPlanner.cs
- Done when: The first non-hidden slide is chosen, decks without slides get no thumbnail, and invalid service output keeps the old thumbnail with PS2122.
- Tests: tests/PowerSharp.Tests/Formats/Pptx/ThumbnailSlideChoiceTests.cs.

#### T21.10.05 — Thumbnail visual test

- Status: todo
- Estimate: S
- Depends on: T21.10.03, S36.04
- Spec: FR-PPTX-211
- Files: tests/PowerSharp.Visual/Pptx/ThumbnailVisualTests.cs
- Done when: Thumbnails of the visual corpus match downscaled reference renders with SSIM ≥ 0.95.
- Tests: The visual test.

### S21.11 — Repair catalog implementation

- Status: todo
- Milestone: M1
- Priority: P0
- Depends on: S21.04
- Spec: FR-PPTX-022, FR-PPTX-033, FR-PPTX-139, FR-PPTX-140, FR-PPTX-240, FR-PPTX-241
- Story: As a user with damaged or unusual files, I want PowerSharp to repair what PowerPoint repairs and tell me exactly what it did, so that I can trust the result.
- Acceptance criteria:
  1. Every row of chapter 21 §6.10 has a fixture producing the documented repair and code.
  2. `RepairPolicy.Strict` fails where marked.

#### T21.11.01 — Package-level repairs

- Status: done
- Estimate: M
- Depends on: T21.01.08
- Spec: FR-PPTX-022, FR-PPTX-033, FR-PPTX-240
- Files: src/PowerSharp/Formats/Pptx/Repairs/PackageRepairs.cs
- Done when: PS2101, PS2102, PS2104–PS2109 and PS2113 repairs act as specified.
- Tests: tests/PowerSharp.Tests/Formats/Pptx/Repairs/PackageRepairsTests.cs with one crafted package per code.

#### T21.11.02 — Unreadable part repairs

- Status: done
- Estimate: M
- Depends on: T21.11.01
- Spec: FR-PPTX-240
- Files: src/PowerSharp/Formats/Pptx/Repairs/UnreadablePartRepairs.cs
- Done when: PS2103 handles slides, notes slides, layouts, masters, themes and other parts per the catalog row.
- Tests: tests/PowerSharp.Tests/Formats/Pptx/Repairs/UnreadablePartRepairsTests.cs.

#### T21.11.03 — Structure repairs

- Status: done
- Estimate: S
- Depends on: T21.11.01
- Spec: FR-PPTX-139, FR-PPTX-140
- Files: src/PowerSharp/Formats/Pptx/Repairs/StructureRepairs.cs
- Done when: PS2114, PS2119, PS2120 and PS2121 act as specified, adding a default blank layout for masters without layouts.
- Tests: tests/PowerSharp.Tests/Formats/Pptx/Repairs/StructureRepairsTests.cs.

#### T21.11.04 — Strict escalation and fixture suite

- Status: in-progress (claude, 2026-12-18)
- Estimate: M
- Depends on: T21.11.02, T21.11.03, T21.22.02
- Spec: FR-PPTX-241, TR-PPTX-010
- Files: corpus/fixtures/repairs/, tests/PowerSharp.Conformance/Pptx/RepairFixtureTests.cs
- Done when: Each catalog row has a fixture that repairs with its code by default and fails under `RepairPolicy.Strict` where marked (TR-PPTX-010).
- Tests: The fixture test.

### S21.12 — Inspection and property-only updates

- Status: todo
- Milestone: M1
- Priority: P0
- Depends on: S21.01, S07.15, S07.17
- Spec: FR-PPTX-260, FR-PPTX-261, FR-PPTX-263
- Story: As a server developer, I want to inspect PPTX files and update their properties without full loads, so that triage and tagging stay cheap.
- Acceptance criteria:
  1. `Inspect` parses no slide parts and meets NFR-PPTX-004.
  2. Property updates leave every other ZIP entry byte-identical.

#### T21.12.01 — Inspect fast path

- Status: done
- Estimate: M
- Depends on: T07.15.04, T21.01.02
- Spec: FR-PPTX-260
- Files: src/PowerSharp/Formats/Pptx/PptxInspector.cs
- Done when: The inspector reads content types, package relationships and the main part header per chapter 21 §6.12 and reports macro, signature, label and encryption presence and the content summary.
- Tests: tests/PowerSharp.Tests/Formats/Pptx/PptxInspectorTests.cs asserts results and that no slide entry is opened.

#### T21.12.02 — PPTX property updater

- Status: done
- Estimate: M
- Depends on: T07.15.05, T07.17.03
- Spec: FR-PPTX-261
- Files: src/PowerSharp/Formats/Pptx/PptxPropertyUpdater.cs
- Done when: Updates rewrite only the property parts (plus content types and package relationships when adding a part) and copy every other entry's compressed bytes.
- Tests: tests/PowerSharp.Tests/Formats/Pptx/PptxPropertyUpdaterTests.cs compares entry bytes before and after.

#### T21.12.03 — Properties-only load

- Status: in-progress (claude, 2026-12-21)
- Estimate: S
- Depends on: T21.12.01
- Spec: FR-PPTX-263
- Files: src/PowerSharp/Formats/Pptx/PptxReader.cs
- Done when: `LoadScope.PropertiesOnly` loads properties, custom XML parts and the slide list only.
- Tests: tests/PowerSharp.Tests/Formats/Pptx/PropertiesOnlyLoadTests.cs.

### S21.13 — Text scanner for fast extraction

- Status: todo
- Milestone: M6
- Priority: P1
- Depends on: S21.01
- Spec: FR-PPTX-262, NFR-PPTX-005
- Story: As a search-indexing developer, I want slide text without building the model, so that I can index large archives quickly.
- Acceptance criteria:
  1. The scanner yields text in document order with shape and paragraph context.
  2. It meets NFR-PPTX-005.

#### T21.13.01 — Slide and notes scanning

- Status: done
- Estimate: M
- Depends on: T21.01.04
- Spec: FR-PPTX-262
- Files: src/PowerSharp/Formats/Pptx/PptxTextScanner.cs
- Done when: Slides in `p:sldIdLst` order and their notes bodies yield runs, fields and breaks with shape ID, paragraph index and placeholder type.
- Tests: tests/PowerSharp.Tests/Formats/Pptx/PptxTextScannerTests.cs compares with model-based extraction on the text corpus.

#### T21.13.02 — Layout, master and comment scanning

- Status: done
- Estimate: S
- Depends on: T21.13.01
- Spec: FR-PPTX-262
- Files: src/PowerSharp/Formats/Pptx/PptxTextScanner.cs
- Done when: Layout and master texts and legacy and modern comment texts are yielded on request.
- Tests: tests/PowerSharp.Tests/Formats/Pptx/PptxTextScannerTests.cs.

#### T21.13.03 — Scanner benchmark

- Status: todo
- Estimate: S
- Depends on: T21.13.02, T21.13.04, T34.07.06, T35.02.02
- Spec: NFR-PPTX-005
- Files: benchmarks/PowerSharp.Benchmarks/Pptx/TextScannerBenchmarks.cs, benchmarks/PowerSharp.Benchmarks/PowerSharp.Benchmarks.csproj
- Done when: The 500-slide benchmark meets the budget in the nightly suite. It calls the scanner through `PresentationText.Extract` with the fast path (T34.07.06), because the scanner is internal and FR-TST-010 allows no `InternalsVisibleTo` for benchmarks; the benchmarks project references `src/PowerSharp` and `src/PowerSharp.Conversion` (found by the first attempt, 2026-12-18).
- Tests: The nightly budget check.

#### T21.13.04 — Pooled per-part reader stack

- Status: done
- Estimate: M
- Depends on: T21.13.02
- Spec: NFR-PPTX-005
- Files: src/PowerSharp/Formats/Pptx/PptxReadContext.cs, src/PowerSharp/Formats/Pptx/PptxPartReader.cs, tests/PowerSharp.Tests/Formats/Pptx/PptxTextScannerBudgetTests.cs
- Done when: Scanning the 500-slide deck of `PptxTextScannerBudgetTests` allocates under the 30 MB of NFR-PPTX-005 (measured 43.5 MB on 2026-12-18, about 34 KB per part from the per-part stream, safe XML, namespace-normalizing, MCE and part reader stack); buffers are reused across parts without changing output or diagnostics, and the test asserts `AllocationBudgetBytes` instead of the 50 MB regression ceiling.
- Tests: tests/PowerSharp.Tests/Formats/Pptx/PptxTextScannerBudgetTests.cs.

#### T21.13.05 — Scanner entry for text extraction

- Status: done
- Estimate: S
- Depends on: T21.13.02
- Spec: FR-PPTX-262, FR-LOW-127
- Files: src/PowerSharp/Formats/Pptx/PptxTextScanner.cs, src/PowerSharp/PowerSharp.csproj
- Done when: An entry that takes a `Stream` and `LoadOptions` opens the package, runs the scanner under its own operation scope and returns the scanned items with slide number (`firstSlideNum`), slide id, hidden flag and the document title, reachable from PowerSharp.Conversion through `InternalsVisibleTo` (found by T34.07.06: the scanner is internal and built from internal `PptxReadContext`, so `FastTextExtractor.Connected` stays null until this lands).
- Tests: tests/PowerSharp.Tests/Formats/Pptx/PptxTextScannerEntryTests.cs covers a stream input, the limits and the returned slide facts.

### S21.14 — Encrypted packages

- Status: todo
- Milestone: M5
- Priority: P0
- Depends on: S32.01, S21.02
- Spec: FR-PPTX-008, FR-DOM-308
- Story: As a compliance engineer, I want password-protected PPTX files to load, inspect and save like plain ones, so that encryption does not change my workflow.
- Acceptance criteria:
  1. Encrypted packages load with the password and save encrypted when requested.
  2. Inspection without the password reports only the encryption flags.

#### T21.14.01 — Decrypt then read

- Status: in-progress (claude, 2026-12-22)
- Estimate: S
- Depends on: S32.01, T21.22.01
- Spec: FR-PPTX-008
- Files: src/PowerSharp/Formats/Pptx/PptxReader.cs
- Done when: CFB containers with encryption streams are decrypted into a temporary package in the blob store and read normally.
- Tests: tests/PowerSharp.Tests/Formats/Pptx/EncryptedLoadTests.cs.

#### T21.14.02 — Write then encrypt

- Status: todo
- Estimate: S
- Depends on: T21.14.01
- Spec: FR-PPTX-008
- Files: src/PowerSharp/Formats/Pptx/PptxWriter.cs
- Done when: Saving with a password writes the package to a temporary blob and encrypts it through chapter 32.
- Tests: tests/PowerSharp.Tests/Formats/Pptx/EncryptedSaveTests.cs.

#### T21.14.03 — Inspect and update encrypted inputs

- Status: todo
- Estimate: S
- Depends on: T21.14.01, T21.12.02
- Spec: FR-DOM-308
- Files: src/PowerSharp/Formats/Pptx/PptxInspector.cs, src/PowerSharp/Formats/Pptx/PptxPropertyUpdater.cs
- Done when: Without a password only the flags are available; with it, properties are read and updated and the output re-encrypted.
- Tests: tests/PowerSharp.Tests/Formats/Pptx/EncryptedInspectTests.cs.

#### T21.14.04 — Encrypted round trips

- Status: todo
- Estimate: S
- Depends on: T21.14.02, S36.03
- Spec: FR-PPTX-008
- Files: tests/PowerSharp.Conformance/Pptx/EncryptedRoundTripTests.cs
- Done when: Agile- and standard-encrypted fixtures round-trip and the outputs open in PowerPoint with the password.
- Tests: The round-trip test plus a manual record.

### S21.15 — AI surface

- Status: todo
- Milestone: M1
- Priority: P1
- Depends on: S38.02, S38.03, S38.04, S21.03, S21.11
- Spec: FR-PPTX-300..303
- Story: As an AI agent, I want to see a deck's format, repairs and preserved content and to choose save settings and clean preserved content through schemas, so that I can save decks correctly and explain what was kept.
- Acceptance criteria:
  1. DeckView emits the format, load-report and preservation fields.
  2. The save-request schema, `removePreservedContent` and PSL2101–PSL2105 exist with tests.

#### T21.15.01 — DeckView package fields

- Status: todo
- Estimate: S
- Depends on: S38.02, T21.03.08, T21.01.08
- Spec: FR-PPTX-300
- Files: src/PowerSharp/Agent/View/DeckViewPackage.cs
- Done when: Outline and Full fields of chapter 21 §12.1 are emitted deterministically.
- Tests: tests/PowerSharp.Tests/Agent/DeckViewPackageTests.cs snapshot-compares a repaired deck and a deck with preserved content.

#### T21.15.02 — Save-request schema

- Status: in-progress (claude, 2026-12-22)
- Estimate: S
- Depends on: T21.09.02
- Spec: FR-PPTX-301
- Files: src/PowerSharp/Agent/Contracts/PptxSaveRequest.cs
- Done when: `PptxSaveRequest` maps one to one onto `PptxSaveOptions` and `DocumentFormat`, has a generated schema, and validates PSA2101 and PSA2102.
- Tests: tests/PowerSharp.Tests/Agent/PptxSaveRequestTests.cs.

#### T21.15.03 — removePreservedContent

- Status: todo
- Estimate: S
- Depends on: S38.03, T21.03.08, T38.16.01
- Spec: FR-PPTX-302
- Files: src/PowerSharp/Agent/Operations/Package/RemovePreservedContentOp.cs
- Done when: The operation removes preserved items by scope, kind and owner (PSA2103 for unknown kinds) and lists every removal.
- Tests: tests/PowerSharp.Tests/Agent/Operations/RemovePreservedContentTests.cs covers dry run and rollback.

#### T21.15.04 — Lint rules

- Status: todo
- Estimate: M
- Depends on: S38.04, T21.05.03, T21.07.03
- Spec: FR-PPTX-303
- Files: src/PowerSharp/Agent/Lint/Rules/MacroFormatRule.cs, src/PowerSharp/Agent/Lint/Rules/PreservedContentLossRule.cs, src/PowerSharp/Agent/Lint/Rules/LoadRepairsRule.cs, src/PowerSharp/Agent/Lint/Rules/StrictCompatibilityRule.cs, src/PowerSharp/Agent/Lint/Rules/ExternalRelationshipsRule.cs
- Done when: PSL2101–PSL2105 report findings with the suggested save requests.
- Tests: tests/PowerSharp.Tests/Agent/Lint/PackageRulesTests.cs with positive and negative fixtures.

#### T21.15.05 — Catalog entries

- Status: todo
- Estimate: XS
- Depends on: T21.15.04
- Spec: FR-PPTX-303
- Files: docs/agents/catalog/PSL21xx.md, docs/agents/catalog/PSA21xx.md, docs/agents/catalog/PS21xx.md
- Done when: Every PS21xx, PSA21xx and PSL21xx code has a catalog entry with remediation text.
- Tests: The chapter 38 catalog completeness check passes for the 21xx codes.

### S21.16 — Round-trip and PowerPoint acceptance

- Status: todo
- Milestone: M1
- Priority: P0
- Depends on: S36.03, S21.04, S21.11
- Spec: TR-PPTX-002, TR-PPTX-003, TR-PPTX-005..007, TR-PPTX-009, TR-PPTX-011, TR-PPTX-013
- Story: As the project owner, I want proof that PowerSharp round-trips real decks losslessly and that PowerPoint accepts the output, so that goal G1 is met.
- Acceptance criteria:
  1. The M1 corpus has zero semantic diffs outside documented normalizations.
  2. Every round-tripped corpus file opens in PowerPoint and LibreOffice without repair.

#### T21.16.01 — PPTX normalization rules for the harness

- Status: todo
- Estimate: S
- Depends on: S36.03, T21.22.02
- Spec: TR-PPTX-002
- Files: tests/PowerSharp.Conformance/Pptx/PptxNormalizations.cs, docs/testing/pptx-normalizations.md
- Done when: The chapter 36 semantic diff is configured with the PPTX normalizations of TR-PPTX-002, each documented with a reason.
- Tests: tests/PowerSharp.Conformance/Pptx/PptxNormalizationTests.cs proves each normalization on paired snippets.

#### T21.16.02 — M1 corpus round trip

- Status: todo
- Estimate: M
- Depends on: T21.16.01
- Spec: TR-PPTX-002
- Files: tests/PowerSharp.Conformance/Pptx/CorpusRoundTripTests.cs
- Done when: Every M1 corpus file round-trips with zero semantic diffs, reported per file and part.
- Tests: The corpus test in the nightly conformance job.

#### T21.16.03 — PowerPoint acceptance runs

- Status: todo
- Estimate: M
- Depends on: T21.16.02
- Spec: TR-PPTX-003, TR-PPTX-009
- Files: tools/PowerPointCheck/PowerPointCheck.cs, docs/testing/manual/powerpoint-acceptance.md
- Done when: A Windows-runner tool (or the documented manual procedure when automation is unavailable) opens every round-tripped corpus file, Strict output and flat XML output in PowerPoint and records repair prompts.
- Tests: The tool's report shows zero repair prompts.

#### T21.16.04 — Verbatim copy and determinism

- Status: todo
- Estimate: S
- Depends on: T21.16.02
- Spec: TR-PPTX-006, TR-PPTX-007
- Files: tests/PowerSharp.Conformance/Pptx/VerbatimAndDeterminismTests.cs
- Done when: Unchanged round trips reproduce verbatim entries byte for byte, `ForceRewrite` rewrites them, and saves are identical across runs and across Windows and Linux.
- Tests: The test compares entry bytes and package hashes.

#### T21.16.05 — Preservation injection on real part kinds

- Status: in-progress (claude, 2026-12-22)
- Estimate: M
- Depends on: T21.03.07, S21.04
- Spec: TR-PPTX-005
- Files: tests/PowerSharp.Conformance/Pptx/PartKindPreservationTests.cs
- Done when: Injected unknown content at every anchor kind in every part kind of chapter 21 §5.2 is re-emitted byte-identically.
- Tests: The injection test.

#### T21.16.06 — Microsoft 365 content fixtures

- Status: todo
- Estimate: M
- Depends on: T21.16.02
- Spec: TR-PPTX-011, FR-PPTX-109
- Files: corpus/fixtures/m365/, tests/PowerSharp.Conformance/Pptx/Microsoft365ContentTests.cs
- Done when: Team-authored decks with modern comments, creation IDs, decorative shapes, 3D models, cameo, narration and recordings, designer metadata, Loop components and sensitivity labels round-trip without semantic diff.
- Tests: The fixture test.

#### T21.16.07 — LibreOffice cross-check

- Status: todo
- Estimate: S
- Depends on: T21.16.02
- Spec: TR-PPTX-013
- Files: tools/LibreOfficeCheck/LibreOfficeCheck.cs
- Done when: LibreOffice in headless mode opens every round-tripped corpus file and the report lists no new load errors compared with the originals.
- Tests: The nightly cross-check report.

### S21.17 — Schema validation and extension-table verification

- Status: todo
- Milestone: M1
- Priority: P0
- Depends on: S36.05, S21.03, S21.04
- Spec: TR-PPTX-004, TR-PPTX-008
- Story: As the project owner, I want written packages schema-valid and every extension URI verified, so that PowerSharp never emits malformed or invented markup.
- Acceptance criteria:
  1. Saved packages validate against the applicable schemas.
  2. Every extension-table row cites its specification section or a corpus file.

#### T21.17.01 — Schema validation of written packages

- Status: todo
- Estimate: S
- Depends on: S36.05
- Spec: TR-PPTX-004
- Files: tests/PowerSharp.Conformance/Pptx/PackageSchemaTests.cs
- Done when: Every part of the saved fixture and corpus packages validates against the Transitional or Strict schemas plus the [MS-PPTX] and [MS-ODRAWXML] extension schemas.
- Tests: The schema test.

#### T21.17.02 — Extension table verification

- Status: in-progress (claude, 2026-12-22)
- Estimate: M
- Depends on: T21.03.03
- Spec: TR-PPTX-008
- Files: docs/research/extension-uri-verification.md, src/PowerSharp/Formats/Pptx/PptxExtensionTable.cs, docs/spec/21-pptx-io.md
- Done when: Each row is checked against the cited specification revision and at least one PowerPoint-written corpus file; corrections are applied to the table and chapter 21 §5.6.
- Tests: tests/PowerSharp.Conformance/Pptx/ExtensionTableCorpusTests.cs finds every listed URI in the corpus at its parent.

#### T21.17.03 — Extension completeness report

- Status: todo
- Estimate: XS
- Depends on: T21.17.02
- Spec: TR-PPTX-008
- Files: tools/ExtensionScan/ExtensionScan.cs
- Done when: A tool lists every extension URI found in the corpus with its parent and whether the table knows it, and CI publishes the report.
- Tests: The tool runs in the nightly job.

### S21.18 — Fuzzing

- Status: todo
- Milestone: M1
- Priority: P0
- Depends on: S36.06, S21.04
- Spec: TR-PPTX-012
- Story: As a security reviewer, I want the PPTX reader fuzzed continuously, so that hostile files cannot crash or exhaust a server.
- Acceptance criteria:
  1. Structure-aware fuzzing runs nightly and regressions replay in CI.

#### T21.18.01 — Structure-aware mutators

- Status: done
- Estimate: M
- Depends on: S36.06
- Spec: TR-PPTX-012
- Files: fuzz/PowerSharp.Fuzz/Mutators/PptxPackageMutator.cs, fuzz/PowerSharp.Fuzz/Targets/PptxReaderTarget.cs
- Done when: Mutators edit ZIP entries, content types, relationships, XML structure, attribute values and MCE blocks of corpus packages.
- Tests: A smoke run of 10000 iterations in CI.

#### T21.18.02 — Nightly fuzz job and corpus minimization

- Status: done
- Estimate: S
- Depends on: T21.18.01
- Spec: TR-PPTX-012
- Files: .github/workflows/nightly.yml, fuzz/seeds/pptx-reader/
- Done when: The nightly job runs time-boxed fuzzing with crash, hang and limit-breach detection and minimizes new findings.
- Tests: The nightly job report.

#### T21.18.03 — Regression replay

- Status: done
- Estimate: S
- Depends on: T21.18.02
- Spec: TR-PPTX-012
- Files: tests/PowerSharp.Conformance/Fuzz/PptxFuzzReplayTests.cs, fuzz/regressions/pptx-reader/
- Done when: Every minimized finding is replayed in CI and must load or fail with a documented exception.
- Tests: The replay test.

### S21.19 — Performance

- Status: todo
- Milestone: M1
- Priority: P1
- Depends on: S21.04, S21.02
- Spec: NFR-PPTX-001..004, NFR-PPTX-006, TR-PPTX-014
- Story: As a batch-conversion operator, I want PPTX load and save to be fast and memory-bounded, so that servers handle large volumes predictably.
- Acceptance criteria:
  1. Benchmarks meet NFR-PPTX-001..004 nightly.
  2. AOT and trim analysis report no warnings for the PPTX code.

#### T21.19.01 — Load benchmarks

- Status: in-progress (claude, 2026-12-18)
- Estimate: S
- Depends on: S21.04, T21.22.01
- Spec: NFR-PPTX-001, TR-PPTX-014
- Files: benchmarks/PowerSharp.Benchmarks/Pptx/LoadBenchmarks.cs
- Done when: Load time and allocations for the 100-slide deck are measured against the budget.
- Tests: The nightly budget check.

#### T21.19.02 — Save and verbatim benchmarks

- Status: in-progress (claude, 2026-12-18)
- Estimate: S
- Depends on: T21.02.06, T21.22.02
- Spec: NFR-PPTX-002
- Files: benchmarks/PowerSharp.Benchmarks/Pptx/SaveBenchmarks.cs
- Done when: Unchanged and one-slide-edited saves are measured against the budgets.
- Tests: The nightly budget check.

#### T21.19.03 — Large media memory test

- Status: in-progress (claude, 2026-12-18)
- Estimate: S
- Depends on: T21.01.06, T21.02.08, T21.22.02
- Spec: NFR-PPTX-003
- Files: tests/PowerSharp.Conformance/Pptx/LargeMediaMemoryTests.cs
- Done when: Loading and saving a generated 1 GB media deck keeps the managed heap under 150 MB.
- Tests: The memory test with GC heap measurements.

#### T21.19.04 — Inspect benchmark

- Status: in-progress (claude, 2026-12-21)
- Estimate: XS
- Depends on: T21.12.01
- Spec: NFR-PPTX-004
- Files: benchmarks/PowerSharp.Benchmarks/Pptx/InspectBenchmarks.cs
- Done when: `Inspect` on small and 1 GB packages is measured against the budget.
- Tests: The nightly budget check.

#### T21.19.05 — AOT and trim verification

- Status: in-progress (claude, 2026-12-18)
- Estimate: S
- Depends on: S21.04, T21.22.02
- Spec: NFR-PPTX-006
- Files: tests/PowerSharp.Aot.Smoke/Program.cs
- Done when: The AOT smoke app loads, edits and saves PPTX, Strict and flat XML with zero AOT and trim warnings.
- Tests: The AOT smoke job on Tier 1 RIDs.

### S21.20 — Documentation and samples

- Status: todo
- Milestone: M1
- Priority: P1
- Depends on: S21.09, S21.05
- Spec: FR-PPTX-001, FR-PPTX-220
- Story: As a new user, I want to know how PowerSharp reads and writes PPTX and what it keeps, so that I can choose options confidently.
- Acceptance criteria:
  1. User docs, samples and the repair catalog page exist and build in CI.

#### T21.20.01 — PPTX I/O guide

- Status: in-progress (claude, 2026-12-21)
- Estimate: S
- Depends on: T21.09.02
- Spec: FR-PPTX-220
- Files: docs/user/pptx-io.md
- Done when: The guide covers variants, conformance, preservation, verbatim copy, thumbnails, macro policy, part naming and determinism.
- Tests: The docs link checker passes.

#### T21.20.02 — Samples

- Status: in-progress (claude, 2026-12-21)
- Estimate: S
- Depends on: T21.05.02
- Spec: FR-PPTX-001
- Files: samples/Pptx/SaveVariants.cs, samples/Pptx/InspectFolder.cs
- Done when: Samples save all variants and inspect a folder of decks, and run in CI.
- Tests: CI runs the samples.

#### T21.20.03 — Repair catalog page

- Status: todo
- Estimate: XS
- Depends on: T21.11.04
- Spec: FR-PPTX-240
- Files: docs/user/pptx-repairs.md
- Done when: Every repair of chapter 21 §6.10 is explained with its code, trigger and effect.
- Tests: The docs link checker passes.

### S21.21 — Parallel and deferred slide parsing

- Status: todo
- Milestone: M7
- Priority: P2
- Depends on: S21.19
- Spec: FR-PPTX-034, FR-PPTX-035, NFR-PPTX-007
- Story: As a batch-conversion operator on many-core servers, I want slide parts parsed in parallel or on demand, so that very large decks load faster.
- Acceptance criteria:
  1. Parallel parsing yields models and diagnostics identical to sequential parsing.
  2. Deferred parsing keeps unparsed slides in the blob store until accessed.

#### T21.21.01 — Parallel slide parsing

- Status: todo
- Estimate: M
- Depends on: T21.19.01
- Spec: FR-PPTX-034
- Files: src/PowerSharp/Formats/Pptx/ParallelSlideParser.cs
- Done when: With `MaxDegreeOfParallelism` above 1, slide parts parse on worker threads into per-slide buffers merged in slide order, including diagnostics, and browser-wasm falls back to sequential parsing.
- Tests: tests/PowerSharp.Tests/Formats/Pptx/ParallelSlideParserTests.cs compares DeckView Full and diagnostics with sequential parsing on the corpus.

#### T21.21.02 — Deferred slide parsing

- Status: in-progress (claude, 2026-12-22)
- Estimate: M
- Depends on: T21.01.06
- Spec: FR-PPTX-035
- Files: src/PowerSharp/Formats/Pptx/DeferredSlideLoader.cs
- Done when: With `DeferSlideParsing`, slide content parses on first access and unaccessed slides are copied verbatim on save.
- Tests: tests/PowerSharp.Tests/Formats/Pptx/DeferredSlideLoaderTests.cs asserts parse counts and byte-identical saves.

#### T21.21.03 — Parsing throughput benchmark

- Status: todo
- Estimate: S
- Depends on: T21.21.01
- Spec: NFR-PPTX-007
- Files: benchmarks/PowerSharp.Benchmarks/Pptx/ParseThroughputBenchmarks.cs
- Done when: Throughput per core for slide parts is measured against the budget.
- Tests: The nightly budget check.

### S21.22 — Whole-package load and save

- Status: in-progress
- Milestone: M1
- Priority: P0
- Depends on: S21.01, S21.02, S21.03, S21.04
- Spec: FR-PPTX-001, FR-PPTX-002, FR-PPTX-003, FR-PPTX-006, FR-PPTX-007, IR-PPTX-002, FR-DOM-170, FR-DOM-204, FR-PPTX-009, FR-PPTX-063, FR-PPTX-221, FR-PPTX-110, FR-PPTX-242
- Story: As a developer or agent, I want `Presentation` to open and save PPTX files through the finished part mappers, so that every area is usable and testable on real files.
- Acceptance criteria:
  1. The minimal fixtures and the team-authored corpus decks load, save and load again to an equal model.
  2. An unedited deck saves its parts byte for byte, and no part, relationship or preserved payload is lost.

#### T21.22.01 — Load a package into a presentation

- Status: done
- Estimate: M
- Depends on: T21.04.08, T21.05.01, T21.09.03
- Spec: FR-PPTX-001, FR-PPTX-006, FR-PPTX-007, FR-PPTX-020, FR-PPTX-021, FR-PPTX-025, IR-PPTX-002
- Files: src/PowerSharp/Formats/Pptx/PptxFormat.cs, src/PowerSharp/Formats/Pptx/PptxPresentationLoader.cs
- Done when: `PptxFormat.Read` and its async form build a `Presentation` from the main part, its masters, layouts, slides, notes, handout master, settings and property parts in the repair order of chapter 21, with slides linked to their layout and notes, unknown parts preserved, the package kept open per D-155, and cancellation, progress and limits honoured.
- Tests: tests/PowerSharp.Tests/Formats/Pptx/PptxPresentationLoaderTests.cs loads the minimal, strict, repair and corpus decks and checks the model, the links, the diagnostics and cancellation.

#### T21.22.02 — Save a presentation to a package

- Status: done
- Estimate: M
- Depends on: T21.22.01, T21.05.02
- Spec: FR-PPTX-002, FR-PPTX-003, FR-PPTX-005, FR-PPTX-006, FR-PPTX-007
- Files: src/PowerSharp/Formats/Pptx/PptxFormat.cs, src/PowerSharp/Formats/Pptx/PptxPresentationSaver.cs
- Done when: `PptxFormat.Write` and its async form plan the dirty parts, write changed parts through their mappers, copy the others verbatim and apply the variant and macro policy; a new presentation saves to a package that loads again.
- Tests: tests/PowerSharp.Tests/Formats/Pptx/PptxPresentationSaverTests.cs covers unedited, edited and new decks, every variant, saving over the loaded file and a failing target.

#### T21.22.03 — Registration of the area mappers

- Status: done
- Estimate: S
- Depends on: T21.22.02, T09.28.01, T09.28.02, T10.26.02
- Spec: FR-PPTX-021, FR-PPTX-026
- Files: src/PowerSharp/Formats/Pptx/PptxElementHandlers.cs
- Done when: One static table registers the finished geometry, transform, fill, line, 3D, picture, table, text, math and ink mappers for loading and saving; an architecture test fails when a mapper in `Formats/Pptx` is neither registered nor listed with the task that will register it.
- Tests: tests/PowerSharp.Tests/Formats/Pptx/AreaMapperRegistrationTests.cs loads and saves one deck per area.

#### T21.22.04 — Comments and custom XML in package load and save

- Status: done
- Estimate: M
- Depends on: T21.22.02, T07.16.06, T07.17.04
- Spec: FR-DOM-170, FR-DOM-204
- Files: src/PowerSharp/Formats/Pptx/PptxPresentationLoader.cs, src/PowerSharp/Formats/Pptx/PptxPresentationSaver.cs
- Done when: Both kinds of comments, their authors and custom XML items load, can be edited and save, and the comment storage option converts on save.
- Tests: tests/PowerSharp.Tests/Formats/Pptx/PptxCommentsAndDataTests.cs covers each storage setting and a shared custom XML part.

#### T21.22.05 — Slide selection and part naming on save

- Status: done
- Estimate: S
- Depends on: T21.22.02, T21.09.06
- Spec: FR-PPTX-009, FR-PPTX-063, FR-PPTX-221
- Files: src/PowerSharp/Formats/Pptx/PptxPresentationSaver.cs, src/PowerSharp/Formats/Pptx/PptxWriter.cs
- Done when: A save of selected slides holds no part, text, thumbnail or comment of an omitted slide; the naming policy applies to every part family; a test fails for a save option that nothing reads.
- Tests: tests/PowerSharp.Tests/Formats/Pptx/SaveOptionEffectTests.cs.

#### T21.22.06 — Load report and complete preserved-content inventory

- Status: done
- Estimate: S
- Depends on: T21.22.01
- Spec: FR-PPTX-110, FR-PPTX-242
- Files: src/PowerSharp/Formats/Pptx/PptxPresentationLoader.cs, src/PowerSharp/Formats/Pptx/Preservation/PreservedXmlRecorder.cs, src/PowerSharp/Presentation.PreservedContent.cs
- Done when: Every node that keeps content is listed, also after cloning, and the loader sets the preserved parts and the load report.
- Tests: tests/PowerSharp.Tests/Formats/Pptx/PreservedInventoryLoadTests.cs injects one unknown item for each kind of node.

### S21.23 — Page content that mappers leave out

- Status: todo
- Milestone: M1
- Priority: P0
- Depends on: S21.04
- Spec: FR-PPTX-106, SR-DOM-013, FR-PPTX-100, FR-PPTX-101, SR-TXT-163, SR-TXT-164, SR-PPTX-041, SR-FMT-040, SR-IMG-001, SR-SHP-003
- Story: As a user, I want edits of any shape and guide to be saved, so that nothing I change is lost.
- Acceptance criteria:
  1. An edit inside an alternate content block changes the file.
  2. Guides of every page kind survive and can be changed.

#### T21.23.01 — Canonical node writer for alternate content

- Status: done
- Estimate: M
- Depends on: T21.22.03, T10.26.02
- Spec: FR-PPTX-106, SR-PPTX-041, SR-SHP-071, SR-SHP-072
- Files: src/PowerSharp/Formats/Pptx/Preservation/CanonicalNodeWriter.cs, src/PowerSharp/Formats/Pptx/Parts/CommonSlideDataMapper.cs
- Done when: Any modelled edit of a shape read from alternate content regenerates the block and reports a stale fallback; an unedited block stays as it was.
- Tests: tests/PowerSharp.Tests/Formats/Pptx/Preservation/CanonicalNodeWriterTests.cs has one edit for each group of members.

#### T21.23.02 — Page guide lists

- Status: done
- Estimate: XS
- Depends on: T21.04.07
- Spec: SR-DOM-013, SR-DOM-027, SR-DOM-028, TR-DOM-012
- Files: src/PowerSharp/Formats/Pptx/Mapping/GuideListMapper.cs, src/PowerSharp/Formats/Pptx/Preservation/PptxExtensionTable.cs
- Done when: The guide extensions of layouts, slide masters, notes masters and handout masters are read and written with one mapper.
- Tests: tests/PowerSharp.Tests/Formats/Pptx/Mapping/GuideListMapperTests.cs.

#### T21.23.03 — Unknown content of elements without a node

- Status: in-progress (claude, 2026-12-21)
- Estimate: M
- Depends on: T21.03.01
- Spec: FR-PPTX-100, FR-PPTX-101, SR-TXT-163, SR-TXT-164
- Files: src/PowerSharp/Formats/Pptx/Text/BodyPropertiesReader.cs, src/PowerSharp/Formats/Pptx/Shapes/PresetGeometryReader.cs, src/PowerSharp/Formats/Pptx/Shapes/CustomGeometryReader.cs, src/PowerSharp/Formats/Pptx/Parts/ViewPropsPartMapper.cs, src/PowerSharp/Formats/Pptx/Themes/ThemePartReader.cs
- Done when: The owning node keeps unknown attributes and children of such elements with the path to the element and writes them back while the element exists; what cannot be kept is reported.
- Tests: tests/PowerSharp.Tests/Formats/Pptx/Preservation/ValueElementPreservationTests.cs has one case for each element.

#### T21.23.04 — Alternate content around page and shape properties

- Status: done
- Estimate: M
- Depends on: T10.26.02
- Spec: FR-PPTX-106, SR-PPTX-041, SR-FMT-040, SR-IMG-001, SR-SHP-003
- Files: src/PowerSharp/Formats/Pptx/Preservation/AlternateContentPreserver.cs, src/PowerSharp/Formats/Pptx/Parts/CommonSlideDataMapper.cs, src/PowerSharp/Formats/Pptx/Pictures/PicReader.cs, src/PowerSharp/Formats/Pptx/Pictures/PicWriter.cs, src/PowerSharp/Formats/Pptx/Shapes/GeometryMapping.cs
- Done when: A block around a background, header and footer, customer data, picture fill, shape properties, style or a child of the shape properties is written once and in its place: as it was while its content is unchanged, otherwise regenerated with PS2112.
- Tests: tests/PowerSharp.Tests/Formats/Pptx/Preservation/PropertyAlternateContentTests.cs has an unchanged and an edited case for each element, with a picture that offers PDF and PNG.
