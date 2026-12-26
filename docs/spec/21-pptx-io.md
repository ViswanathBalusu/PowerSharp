# 21. PPTX / PresentationML I/O

Status: Draft 0.1 · Area code: PPTX · Epic: [E21](../backlog/E21-pptx-io.md) · Depends on: [01](01-architecture.md), [04](04-core-primitives.md), [05](05-diagnostics-limits-resources.md), [06](06-packaging.md), [07](07-document-model.md), [08](08-themes-styles.md), [32](32-security.md), [36](36-testing-conformance.md), [38](38-ai-agent-interface.md)

## 1. Scope

In scope:

- Reading and writing the PPTX family: PPTX, PPTM, PPSX, PPSM, POTX, POTM and flat OPC XML, in the Transitional and Strict conformance classes, plus writing for ECMA-376 1st edition consumers.
- The reader framework: part graph, content-type dispatch, the streaming `XmlReader` pipeline, lazy parts, the element hand-off table and the repair catalog.
- The writer framework: deterministic part names, relationship IDs, content types, ZIP entry order and XML serialization, verbatim copy of unchanged parts (FR-ARC-050), orphan removal and atomic saves.
- Preservation: unknown elements and attributes, extension lists with the understood-URI table, markup compatibility (`mc:AlternateContent`, `mc:Ignorable`) and unknown parts, including current Microsoft 365 content.
- The presentation, slide, layout, master, notes slide, notes master and handout master parts, the presentation-properties and view-properties parts, and the table-styles part hand-off.
- Content-type variants and the macro policy, thumbnails through an optional layout service, Zip64 and compression pass-through, PPTX save options, exceptions, the inspection fast path, property-only updates and the text scanner used by chapter 34.

Out of scope:

- ZIP, OPC, CFB, flat OPC and markup-compatibility primitives, and the full Strict/Transitional namespace table: [06](06-packaging.md). Value codecs and `ST_Xstring` escaping: [04](04-core-primitives.md). Diagnostics and limit infrastructure: [05](05-diagnostics-limits-resources.md).
- Element mappings inside parts: each area chapter's section 5 (document model [07](07-document-model.md), themes [08](08-themes-styles.md), shapes [09](09-shapes-geometry.md), formatting [10](10-fill-line-effects-3d.md), text [11](11-text-model.md), fonts [12](12-fonts-text-layout.md), tables [13](13-tables.md), pictures [14](14-pictures-imaging.md), media, OLE, ActiveX and 3D models [15](15-media-ole-ink-zoom.md), charts [16](16-charts-model-data.md), SmartArt [18](18-smartart.md), math [19](19-math.md), animation [20](20-animation-transitions.md)).
- Encryption, write protection, signatures and sensitivity labels: [32](32-security.md). VBA projects: [33](33-vba.md). PPT and ODP: [22](22-ppt-binary-io.md), [23](23-odp-io.md).
- Document inspection, sanitization and deck diff: chapter 40.

## 2. Normative references

Editions follow ADR-0008 (newest edition normative; older editions read).

- ECMA-376-1:2016 (5th edition) / ISO/IEC 29500-1:2016 with amendments: §13.3 (PresentationML parts), §14.2 (DrawingML parts: theme, theme override, table styles), §15.2 (shared parts: properties, custom XML, thumbnail, fonts), the PresentationML elements `p:presentation`, `p:sld`, `p:sldLayout`, `p:sldMaster`, `p:notes`, `p:notesMaster`, `p:handoutMaster`, `p:presentationPr`, `p:viewPr` with their content models, and the conformance class attribute `p:presentation@conformance`.
- ISO/IEC 29500-1:2016 Strict schemas and ISO/IEC 29500-4:2016 / ECMA-376-4 (Transitional Migration Features).
- ECMA-376-2:2021 (Open Packaging Conventions): part names, content types, relationships, core properties, thumbnails, physical ZIP mapping.
- ECMA-376-3:2015 (Markup Compatibility and Extensibility): `mc:Ignorable`, `mc:ProcessContent`, `mc:MustUnderstand`, `mc:AlternateContent`, `mc:Choice@Requires`, `mc:Fallback`.
- [MS-OE376] revision 4.1 (2022-08-16): Office implementation of ECMA-376 1st edition (for the `Ecma376First` write class).
- [MS-OI29500] revision 25.0 (2026-08-18): Office deviations, including 3.4.1.5 (sensitivity-label part).
- [MS-PPTX] revision 25.0 (2024-08-20): §2.1 (parts, including 2.1.5 modern comments and 2.1.6 authors), §2.2 (extensions and their URIs), 2.22 (placeholder type extension).
- [MS-ODRAWXML] revision 35.0 (2026-10-06): §2.3 (DrawingML extensions), 2.10 (`a16:rowId`, `a16:colId`), 2.25 (`a16:creationId`), 2.31 and 2.36 (3D models), 2.34 (`adec:decorative`), 2.35 (`ahyp:hlinkClr`), 2.42 (live feed).
- [MS-OSHARED] revision 11.1 (2025-11-13): not used directly; listed for the revision record of ADR-0008.
- Khronos glTF 2.0 / ISO/IEC 12113:2022 (3D model payloads, preserved; model in [15](15-media-ole-ink-zoom.md)).
- RFC 3986 (relative references for relationship targets).

## 3. Concepts and model

### 3.1 Terms

| Term | Meaning |
|---|---|
| Part graph | The parts of a package and the relationships between them, rooted at the package relationships. |
| Main part | The presentation part, target of the package-level `officeDocument` relationship. |
| Part kind | One row of the part table (section 5.2); determines the reader, writer, naming family and owner chapter. |
| Element hand-off | A reader/writer pair registered for a child element of a part root (for example `p:spTree` in `p:cSld`), owned by an area chapter. Children without a registered pair are preserved. |
| Source part | The part a model node was read from; used for verbatim copy and relationship-ID preservation. |
| Dirty part | A part that must be re-serialized on save (section 6.6). |
| Understood namespaces | The markup-compatibility namespaces PowerSharp processes, which decide `mc:Choice` selection and ignorable content. |
| Extension table | The static table of `extLst` URIs that owning chapters map into the model (section 5.6). |
| Variant | One of the six main-part content types of the PPTX family. |

### 3.2 Reader pipeline

1. Open the container (chapter 06): ZIP or flat OPC; encrypted CFB containers are decrypted first (chapter 32).
2. Read `[Content_Types].xml` and the package relationships; find the main part; check its content type against the variant table.
3. Build the part graph breadth-first in relationship order, resolving targets and recording external relationships.
4. Dispatch each part by content type (falling back to relationship type) to its reader; register binary parts in the blob store without reading them.
5. Parse XML parts with the streaming reader: Strict names translated to Transitional, markup compatibility applied, values decoded with chapter 04 codecs, children dispatched through the element hand-off table, everything else preserved.
6. Run cross-part repairs (repair catalog, section 6.10), then the document-model repairs of chapter 07.
7. Record the source part and a content hash for every part kind that supports verbatim copy.

### 3.3 Writer pipeline

1. Validate save-time invariants (chapter 07 INV-DOM-3, macro policy, conformance constraints).
2. Plan parts: assign part names and relationship IDs (sections 6.4, 6.5), decide dirty and verbatim parts (section 6.6), drop orphans.
3. Write entries in the order of section 6.7: content types, package relationships, then parts and their relationship parts, streaming XML and blobs into the container.
4. Commit atomically (FR-PPTX-005).

### 3.4 API sketch

```csharp
namespace PowerSharp.Formats.Pptx;

public sealed record PptxSaveOptions
{
    public OoxmlConformance Conformance { get; init; } = OoxmlConformance.AsLoaded;   // Transitional for new decks
    public Zip64Mode Zip64 { get; init; } = Zip64Mode.IfNecessary;                      // chapter 06
    public CompressionLevel Compression { get; init; } = CompressionLevel.Optimal;      // chapter 06
    public ThumbnailPolicy Thumbnail { get; init; } = ThumbnailPolicy.RegenerateWhenAvailable;
    public bool ForceRewrite { get; init; }                                             // FR-ARC-050
    public PartNamingPolicy PartNaming { get; init; } = PartNamingPolicy.Preserve;
    public MacroPolicy Macros { get; init; } = MacroPolicy.DropWithWarning;
    public DateTime ZipTimestamp { get; init; } = new(1980, 1, 1, 0, 0, 0, DateTimeKind.Unspecified);
    public void Validate();
}
public enum OoxmlConformance { AsLoaded, Transitional, Strict, Ecma376First }
public enum ThumbnailPolicy { Preserve, RegenerateWhenAvailable, Regenerate, Remove }
public enum PartNamingPolicy { Preserve, Normalize }
public enum MacroPolicy { DropWithWarning, Fail }

// SaveOptions (chapter 01) composes format-specific options instead of inheriting:
//   new SaveOptions { Pptx = new PptxSaveOptions { Conformance = OoxmlConformance.Strict } }
// presentation.Save(stream, DocumentFormat.Pptm, options);
// presentation.Save("deck.potx");                      // format from the extension

public interface IThumbnailService                       // supplied by PowerSharp.Rendering through SaveOptions.Layout
{
    ValueTask<ReadOnlyMemory<byte>> RenderThumbnailAsync(Slide slide, ThumbnailRequest request, CancellationToken ct);
}
public sealed record ThumbnailRequest(int MaxLongEdge = 256, int JpegQuality = 85);

public sealed class PreservedContentInventory                 // Presentation.PreservedContent
{
    public IReadOnlyList<PreservedItem> Items { get; }       // owner ref, anchor, kind, name or URI, bytes, reason
    public IReadOnlyList<PreservedPartInfo> Parts { get; }   // part name, content type, relationship type, bytes
}

// Internal framework (public only as [EditorBrowsable(Advanced)] where tests or other formats need it)
internal interface IPptxPartReader { PartKind Kind { get; } void Read(PptxReadContext context, PackagePart part); }
internal interface IPptxPartWriter { PartKind Kind { get; } void Write(PptxWriteContext context, PartPlanEntry entry); }
internal static class PptxPartTable { /* static array: content type, relationship type, kind, reader, writer, naming family */ }
internal static class PptxElementHandlers { /* static array: (part kind, element name) -> read and write delegates */ }
internal static class PptxExtensionTable { /* static array: (parent element, ext URI) -> owner handler */ }
internal sealed class PptxReadContext { /* diagnostics, limits, blobs, name table, namespace translation, MCE state,
                                           preservation recorder, relationship resolver, lazy-part registry, cancellation */ }
internal sealed class PptxWriteContext { /* part plan, relationship allocator, namespace scope, preserved payload emitter */ }
```

## 4. Functional requirements

### 4.1 Formats and entry points

| ID | Requirement | Pri | MS | Verify |
|---|---|---|---|---|
| FR-PPTX-001 | The reader MUST load packages whose main part has any of the six PPTX-family content types (section 5.1) and flat OPC XML, and MUST set `Presentation.SourceFormat` to the matching `DocumentFormat`. | P0 | M1 | R |
| FR-PPTX-002 | The writer MUST save every model to any of the six variants and to flat OPC XML. | P0 | M1 | R |
| FR-PPTX-003 | `Save(path)` MUST choose the format from the extension (`.pptx`, `.pptm`, `.ppsx`, `.ppsm`, `.potx`, `.potm`, `.xml`) case-insensitively and throw `UnsupportedFormatException` for other extensions. | P0 | M1 | U |
| FR-PPTX-004 | Format detection MUST use chapter 06's detector; when the file extension and the main content type disagree, the content type MUST win and `PS2118` MUST be reported. | P0 | M1 | U |
| FR-PPTX-005 | Saving to a path MUST write to a temporary file in the same directory and replace the target only after the package is complete, so a failure never leaves a truncated target. | P0 | M1 | U |
| FR-PPTX-006 | `LoadAsync` and `SaveAsync` MUST honour cancellation between parts and at least every 4096 XML nodes, and synchronous calls MUST honour the token passed in options. | P0 | M1 | U |
| FR-PPTX-007 | Loading and saving MUST report progress per part (parts done and total, bytes) through `IProgress<ProgressInfo>`. | P1 | M1 | U |
| FR-PPTX-008 | Encrypted packages (CFB with `EncryptionInfo`) MUST be decrypted through chapter 32 before reading, and saving with a password MUST encrypt through chapter 32 after writing. | P0 | M5 | R |
| FR-PPTX-009 | `SaveOptions.Slides` MUST save only the selected slides: other slides, their notes and comments are omitted, sections and custom shows are trimmed, and hyperlinks to omitted slides are written as no action. | P1 | M1 | R |

### 4.2 Reader framework

| ID | Requirement | Pri | MS | Verify |
|---|---|---|---|---|
| FR-PPTX-020 | The reader MUST build the part graph from the package relationships breadth-first in relationship order, resolving targets per ECMA-376-2 and RFC 3986, and MUST record external relationships without following them. | P0 | M1 | U |
| FR-PPTX-021 | Parts MUST be dispatched by content type through the static part table; unknown content types MUST become preserved parts with their relationships. | P0 | M1 | U |
| FR-PPTX-022 | A part whose content type is missing or does not match its relationship type MUST be dispatched by relationship type and reported (`PS2101`, `PS2102`). | P0 | M1 | U |
| FR-PPTX-023 | XML parts MUST be parsed with the chapter 06 secure `XmlReader` settings (no DTD, no resolver, entity expansion disabled) and the chapter 05 limits for characters per part and element depth. | P0 | M1 | U, F |
| FR-PPTX-024 | Each load MUST use one shared `NameTable` pre-populated with every namespace URI and local name the mappers know, and mappers MUST compare atomized names by reference. | P1 | M1 | B |
| FR-PPTX-025 | Strict namespace and relationship-type URIs MUST be translated to their Transitional equivalents before dispatch (chapter 06 table), so mappers see Transitional names only. | P0 | M1 | U |
| FR-PPTX-026 | Markup compatibility MUST be applied with chapter 06's processor and the understood-namespace set of section 6.3, and every `mc:AlternateContent` block MUST be recorded for preservation. | P0 | M1 | U |
| FR-PPTX-027 | Attribute and element values MUST be decoded with chapter 04 codecs using the `OoxmlValueSyntax` of the package's conformance class, accepting both lexical forms where the 2016 schemas allow unions (percentages, universal measures). | P0 | M1 | U |
| FR-PPTX-028 | Media, OLE data, embedded packages, fonts, VBA projects, printer settings and other binary parts MUST be registered in the blob store without reading their bytes (NFR-ARC-002). | P0 | M1 | B |
| FR-PPTX-029 | Chart, SmartArt and embedded-workbook parts MUST be parsed on first access through a lazy-part registry; their chapters decide what "access" means. | P1 | M1 | U |
| FR-PPTX-030 | Children of part roots MUST be dispatched through the element hand-off table (section 6.2); children without a registered handler MUST be preserved at their position. | P0 | M1 | U |
| FR-PPTX-031 | Every diagnostic from the reader MUST carry the part name, line, position and the element path (`p:sld/p:cSld/p:spTree/p:sp[3]`). | P0 | M1 | U |
| FR-PPTX-032 | Parts reachable only through unknown relationship types MUST be preserved with their relationship parts and re-linked on save. | P0 | M1 | R |
| FR-PPTX-033 | Two part names that are equal ignoring case MUST be treated as one name; the later part MUST be ignored with `PS2105`. | P0 | M1 | U |
| FR-PPTX-034 | `LoadOptions.MaxDegreeOfParallelism` greater than 1 MAY parse slide parts in parallel; the resulting model and diagnostics order MUST be identical to sequential parsing. The workers decompress the parts and split them into their nodes; the mapping to the model stays on the thread of the load, so that identifiers, budgets and diagnostics do not depend on the threads. | P2 | M7 | U, B |
| FR-PPTX-035 | `LoadOptions.DeferSlideParsing` MAY defer parsing each slide part until first access, keeping the raw part in the blob store. | P2 | M7 | U |

### 4.3 Writer framework

| ID | Requirement | Pri | MS | Verify |
|---|---|---|---|---|
| FR-PPTX-060 | Writers MUST serialize XML with UTF-8 without BOM, the declaration `<?xml version="1.0" encoding="UTF-8" standalone="yes"?>` followed by CR LF, no indentation, and all namespace declarations on the root element. | P0 | M1 | R |
| FR-PPTX-061 | Namespace declarations MUST be emitted in a fixed order (section 6.8) and only for namespaces used in the part or needed by preserved payloads; preserved payloads MUST keep their own prefixes. | P0 | M1 | R |
| FR-PPTX-062 | Attributes MUST be written in schema order and values formatted with chapter 04 codecs for the target conformance class. | P0 | M1 | R |
| FR-PPTX-063 | Part names MUST follow `PartNaming`: `Preserve` keeps loaded names and gives new parts the lowest free number in their family; `Normalize` renumbers families in document order (section 6.4). | P0 | M1 | U |
| FR-PPTX-064 | Relationship IDs MUST be preserved for loaded relationships; new relationships MUST receive `rId` plus one more than the largest numeric suffix in their relationship part (section 6.5). | P0 | M1 | U |
| FR-PPTX-065 | `[Content_Types].xml` MUST contain `Default` entries for `rels` and `xml` and for each extension whose parts all share one content type, and `Override` entries for every other part, each list sorted ordinally ignoring case. | P0 | M1 | R |
| FR-PPTX-066 | ZIP entries MUST be written in the order of section 6.7 with `ZipTimestamp` (default 1980-01-01 00:00:00) on every entry. | P0 | M1 | R |
| FR-PPTX-067 | Unchanged parts and their relationship parts MUST be copied byte for byte, including their compressed data, unless `ForceRewrite` is set (FR-ARC-050). `ForceRewrite` also writes the parts of a SmartArt diagram from the model. | P1 | M1 | R |
| FR-PPTX-068 | The dirty-part planner MUST mark a part dirty when any node mapped to it changed, when any of its relationship targets is renamed, added or removed, or when its content depends on renamed parts (section 6.6). | P1 | M1 | U |
| FR-PPTX-069 | Parts no longer reachable from the package relationships MUST NOT be written; blobs no longer referenced MUST NOT be written. | P0 | M1 | U |
| FR-PPTX-070 | External relationships MUST be written with `TargetMode="External"` and their target string unchanged; relationships whose referencing elements were removed MUST be dropped. | P0 | M1 | R |
| FR-PPTX-071 | Internal relationship targets MUST be written relative to the source part's folder. | P0 | M1 | R |
| FR-PPTX-072 | Writers MUST stream parts and blobs into the container without materializing the whole package in memory. | P0 | M1 | B |
| FR-PPTX-073 | Identical models and options (including the `TimeProvider`) MUST produce byte-identical packages (constraint C8). | P0 | M1 | R |
| FR-PPTX-074 | Saving a model that violates a save-time invariant (no master, a master without layouts, a slide without a layout) MUST throw `InvalidOperationException` naming the element ref. | P0 | M1 | U |
| FR-PPTX-075 | Writers MUST write `p:presentation@conformance="strict"` for Strict output and omit the attribute for Transitional output. | P1 | M1 | R |
| FR-PPTX-076 | Writers MUST always write the presentation-properties, view-properties and table-styles parts, using defaults when the model holds none, as PowerPoint does. A save that does not rewrite the presentation part adds none of them, so that an unedited package stays byte-identical. | P1 | M1 | R |

### 4.4 Preservation

| ID | Requirement | Pri | MS | Verify |
|---|---|---|---|---|
| FR-PPTX-100 | Unknown elements inside known elements MUST be preserved at `BeforeChild`/`AfterChild` anchors with the namespace declarations they need (FR-ARC-020). | P0 | M1 | R |
| FR-PPTX-101 | Unknown attributes on known elements, including namespaced attributes, MUST be preserved at the `Attributes` anchor. | P0 | M1 | R |
| FR-PPTX-102 | Extensions whose (parent, URI) pair is in the extension table MUST be handed to their owner; other extensions MUST be preserved at the `ExtensionList` anchor in file order. | P0 | M1 | R |
| FR-PPTX-103 | Extension URIs MUST be compared ignoring case and surrounding braces. | P0 | M1 | U |
| FR-PPTX-104 | On write, extensions MUST keep their original order; extensions created through the API MUST be appended in extension-table order. | P0 | M1 | R |
| FR-PPTX-105 | Content in ignorable, non-understood namespaces MUST be preserved, and `mc:Ignorable` on each written root MUST list every prefix that preserved content uses. | P0 | M1 | R |
| FR-PPTX-106 | `mc:AlternateContent` MUST be handled with the strategy of section 6.3. | P0 | M1 | R |
| FR-PPTX-107 | Elements in non-ignorable, non-understood namespaces MUST be preserved with `PS2110`; with `RepairPolicy.Strict` loading MUST fail with `CorruptDocumentException`. | P1 | M1 | U |
| FR-PPTX-108 | Relationship references inside preserved payloads (`r:id`, `r:embed`, `r:link`, `r:pict` and any `r:`-namespace attribute) MUST be recorded and remapped when targets are renamed (S01.05 rules). | P0 | M1 | R |
| FR-PPTX-109 | Microsoft 365 content without a model MUST round-trip losslessly through the generic preservation path, including 3D models (`am3d`), live camera feeds, narration markers, laser traces, designer metadata, Loop and other linked components, revision and changes-info parts, web extensions and task panes, and sensitivity-label parts until their owning chapters model them. | P0 | M1 | R |
| FR-PPTX-110 | Enhancement: `Presentation.PreservedContent` MUST list every preserved payload and part with owner ref, anchor, kind, name or URI, size and reason, for DeckView, the CLI and chapter 40's inspector. | P1 | M1 | U |

### 4.5 Presentation, page and settings parts

| ID | Requirement | Pri | MS | Verify |
|---|---|---|---|---|
| FR-PPTX-130 | The presentation part reader and writer MUST map every child and attribute of `p:presentation` with chapter 07 section 5.1 and hand off `p:embeddedFontLst` to chapter 12, `p:defaultTextStyle` to chapter 11 and `p:modifyVerifier` to chapter 32, preserving each until its handler is registered. | P0 | M1 | R |
| FR-PPTX-131 | `p:smartTags` MUST be preserved with its relationship. | P1 | M1 | R |
| FR-PPTX-132 | Slide parts MUST map `p:sld` with `p:cSld` (`p:bg` → chapter 10, `p:spTree` → chapter 09, `p:custDataLst` → chapter 07, `p:controls` → chapter 15, `p:extLst`), `p:clrMapOvr` → chapter 08, `p:transition` and `p:timing` → chapter 20, and `p:extLst`. | P0 | M1 | R |
| FR-PPTX-133 | Layout parts MUST map `p:sldLayout` with `p:cSld`, `p:clrMapOvr`, `p:transition`, `p:timing`, `p:hf` and `p:extLst`, and require a relationship to their master. | P0 | M1 | R |
| FR-PPTX-134 | Master parts MUST map `p:sldMaster` with `p:cSld`, `p:clrMap`, `p:sldLayoutIdLst`, `p:transition`, `p:timing`, `p:hf`, `p:txStyles` (chapter 11) and `p:extLst`, and require a relationship to their theme. | P0 | M1 | R |
| FR-PPTX-135 | Notes-slide parts MUST map `p:notes` with `p:cSld`, `p:clrMapOvr` and `p:extLst`, with relationships to their slide and to the notes master. | P0 | M1 | R |
| FR-PPTX-136 | Notes-master parts MUST map `p:notesMaster` with `p:cSld`, `p:clrMap`, `p:hf`, `p:notesStyle` and `p:extLst`; handout-master parts MUST map `p:handoutMaster` with `p:cSld`, `p:clrMap`, `p:hf` and `p:extLst`; both require a theme relationship. | P0 | M1 | R |
| FR-PPTX-137 | The presentation-properties part MUST map `p:presentationPr` with chapter 07 section 5.10, and the view-properties part MUST map `p:viewPr` with chapter 07 section 5.9. | P0 | M1 | R |
| FR-PPTX-138 | The table-styles part (`a:tblStyleLst@def`) MUST be handed to chapter 13 when its handler is registered and preserved unchanged otherwise. | P0 | M1 | R |
| FR-PPTX-139 | Missing presentation-properties, view-properties or table-styles parts MUST read as defaults with `PS2114` (info). | P1 | M1 | U |
| FR-PPTX-140 | Slide parts related from the presentation part but not listed in `p:sldIdLst` MUST be ignored and not written, with `PS2119`; layouts not listed by any master but related from a slide MUST be attached to the master they relate to, with `PS2120`. | P1 | M1 | U |

### 4.6 Variants and macros

| ID | Requirement | Pri | MS | Verify |
|---|---|---|---|---|
| FR-PPTX-160 | The writer MUST set the main-part content type of the target variant (section 5.1) and nothing else that depends on the variant. | P0 | M1 | R |
| FR-PPTX-161 | Saving a presentation that has a VBA project to a non-macro variant MUST drop the VBA project, its relationship and dependent ActiveX binaries' macro bindings and report `PS3306`, or throw `FeatureNotSupportedException` carrying `PS3306` when `SaveOptions.Vba.OnMacroFreeFormat` or the stricter PPTX-only `Macros` is `Fail` (FR-VBA-100 governs; settled by T33.05.01). | P0 | M1 | U |
| FR-PPTX-162 | Saving to a macro-enabled variant without a VBA project MUST be allowed. | P0 | M1 | U |
| FR-PPTX-163 | Template and show variants MUST load into the same model and round-trip their variant when saved with `DocumentFormat` equal to `SourceFormat`. | P0 | M1 | R |

### 4.7 Conformance classes

| ID | Requirement | Pri | MS | Verify |
|---|---|---|---|---|
| FR-PPTX-180 | The reader MUST load Transitional packages (including files written for ECMA-376 1st edition) and Strict packages into the same model. | P0 | M1 | R |
| FR-PPTX-181 | The reader MUST determine the conformance class from the main part's namespace and `conformance` attribute and expose it as `Presentation.SourceConformance` and `PresentationInfo.Conformance`. | P0 | M1 | U |
| FR-PPTX-182 | `Conformance = AsLoaded` MUST write the source class (Transitional for created presentations); `Transitional`, `Strict` and `Ecma376First` MUST force that class. | P0 | M1 | R |
| FR-PPTX-183 | Strict output MUST use Strict namespaces and relationship types, Strict value syntax (chapter 04), and `conformance="strict"`. | P1 | M1 | R, C |
| FR-PPTX-184 | Content that Strict cannot express (VML drawings, Transitional-only attributes listed in section 6.9) MUST be dropped from Strict output with `PS2116`, or MUST fail the save when `StrictContentPolicy` is `Fail`. | P1 | M1 | U |
| FR-PPTX-185 | `Ecma376First` output MUST be Transitional output without the `conformance` attribute, with integer forms only for percentages and measures, and without the constructs listed for it in section 6.9 ([MS-OE376]). | P2 | M5 | R |
| FR-PPTX-186 | Strict output MUST open in PowerPoint without repair and validate against the ISO/IEC 29500 Strict schemas. | P1 | M1 | C, M |

### 4.8 Flat OPC XML

| ID | Requirement | Pri | MS | Verify |
|---|---|---|---|---|
| FR-PPTX-200 | Flat OPC packages (`pkg:package`) MUST be read through chapter 06 and then follow the same pipeline as ZIP packages. | P1 | M1 | R |
| FR-PPTX-201 | Flat OPC output MUST start with the `<?mso-application progid="PowerPoint.Show"?>` processing instruction, write XML parts as `pkg:xmlData` and binary parts as `pkg:binaryData` (base64 in 76-character lines), and order parts as in section 6.7. | P1 | M1 | R |
| FR-PPTX-202 | Flat OPC output MUST open in PowerPoint without repair. | P1 | M1 | M |

### 4.9 Thumbnails

| ID | Requirement | Pri | MS | Verify |
|---|---|---|---|---|
| FR-PPTX-210 | `Thumbnail = Preserve` MUST keep the loaded thumbnail part; `Remove` MUST write none; `Regenerate` MUST render one through `IThumbnailService` and fail with `InvalidOperationException` when no service is supplied; `RegenerateWhenAvailable` (default) MUST render when a service is supplied and preserve otherwise. | P1 | M2 | U |
| FR-PPTX-211 | Generated thumbnails MUST show the first non-hidden slide (the first slide when all are hidden) as a baseline JPEG with the long edge at most 256 pixels, quality 85, sRGB, and no metadata (section 7). | P1 | M2 | V |
| FR-PPTX-212 | When the first slide changed since load and the thumbnail is preserved, saving MUST report `PS2117` (info). | P2 | M2 | U |
| FR-PPTX-213 | The thumbnail MUST be written as `docProps/thumbnail.jpeg` with the package thumbnail relationship and content type `image/jpeg`. | P1 | M1 | R |

### 4.10 Save options and exceptions

| ID | Requirement | Pri | MS | Verify |
|---|---|---|---|---|
| FR-PPTX-220 | `PptxSaveOptions` MUST be an immutable record with the members and defaults of section 3.4, composed into `SaveOptions.Pptx`, with `Validate()` naming invalid members. | P0 | M1 | U |
| FR-PPTX-221 | The PPTX writer MUST honour the shared `SaveOptions` members: diagnostics, progress, layout services, fonts (default regular font for layout services), `TimeProvider`, `UpdateModifiedTime`, `IncrementRevision`, `Statistics` and `Slides`, and the presentation's `CommentStorage` (chapter 07). | P0 | M1 | U |
| FR-PPTX-222 | Unrecoverable packages (no content types and no way to infer them, no main part, a main part that is not a presentation, malformed XML in the main part, broken ZIP structure) MUST throw `CorruptDocumentException` with part, line or offset, reason and diagnostic code. | P0 | M1 | U |
| FR-PPTX-223 | Packages whose main part is another document type (for example a word-processing or spreadsheet document) MUST throw `UnsupportedFormatException` naming the content type. | P0 | M1 | U |
| FR-PPTX-224 | Writer failures (I/O, limits, invariant violations) MUST surface as the chapter 01 exception types and MUST leave an existing target file unchanged (FR-PPTX-005). | P0 | M1 | U |
| FR-PPTX-225 | `Zip64` and `Compression` MUST be passed to chapter 06's ZIP writer unchanged. | P0 | M1 | U |

### 4.11 Repairs

| ID | Requirement | Pri | MS | Verify |
|---|---|---|---|---|
| FR-PPTX-240 | Every repair the reader performs MUST be one of the repairs in section 6.10 and MUST be reported with its code once per (code, part). | P0 | M1 | U |
| FR-PPTX-241 | With `RepairPolicy.Strict` (chapter 07), every repair marked "strict fails" in section 6.10 MUST throw `CorruptDocumentException` instead. | P0 | M1 | U |
| FR-PPTX-242 | Enhancement: the load MUST expose a `LoadReport` (repairs, preserved-content counts, lazy parts, elapsed time per stage) through `Presentation.LoadReport`, used by the CLI `validate` command and by DeckView. | P1 | M1 | U |

### 4.12 Inspection, property updates and text scanning

| ID | Requirement | Pri | MS | Verify |
|---|---|---|---|---|
| FR-PPTX-260 | `Inspect` MUST read only the content types, package relationships, the main part's root attributes, `p:sldIdLst` count and `p:sldSz`, and detect VBA, signature and encryption parts without parsing slides; document properties MUST be read only on `ReadProperties()`. | P0 | M1 | U, B |
| FR-PPTX-261 | `UpdateProperties` for the PPTX family MUST copy every entry's compressed bytes unchanged except the core, extended and custom property parts and, when a property part is added, `[Content_Types].xml` and the package relationships. | P1 | M1 | R |
| FR-PPTX-262 | `PptxTextScanner` MUST enumerate the text of slides, notes, layouts, masters and comments in document order directly from the parts with the streaming reader, without building the model, for chapter 34's fast extraction. | P1 | M6 | U, B |
| FR-PPTX-263 | `LoadOptions.Scope = PropertiesOnly` MUST load only properties, custom XML parts and the slide list without slide content. | P2 | M1 | U |

### 4.13 API shape

| ID | Requirement | Pri | MS | Verify |
|---|---|---|---|---|
| IR-PPTX-001 | `PptxSaveOptions` and `ThumbnailRequest` MUST be sealed records; `OoxmlConformance`, `ThumbnailPolicy`, `PartNamingPolicy` and `MacroPolicy` MUST be enums in `PowerSharp.Formats.Pptx`. | P0 | M1 | A |
| IR-PPTX-002 | The PPTX reader and writer MUST implement chapter 01's `IPresentationReader` and `IPresentationWriter` and be listed in the static format table (no reflection). | P0 | M1 | A |
| IR-PPTX-003 | The part table, element hand-off table and extension table MUST be static arrays edited in one file each, so area epics add entries without reflection or module initializers (AP6). | P0 | M1 | A |
| IR-PPTX-004 | There MUST be no save-options factory; options are created with `new` and `with` (section 11). | P0 | M1 | A |
| IR-PPTX-005 | `IThumbnailService` MUST be part of the chapter 01 `LayoutServices` record and MUST be implemented by `PowerSharp.Rendering`. | P1 | M2 | A |

## 5. Serialization mapping

### 5.1 Main part variants

| `DocumentFormat` | Main part content type |
|---|---|
| `Pptx` | `application/vnd.openxmlformats-officedocument.presentationml.presentation.main+xml` |
| `Pptm` | `application/vnd.ms-powerpoint.presentation.macroEnabled.main+xml` |
| `Ppsx` | `application/vnd.openxmlformats-officedocument.presentationml.slideshow.main+xml` |
| `Ppsm` | `application/vnd.ms-powerpoint.slideshow.macroEnabled.main+xml` |
| `Potx` | `application/vnd.openxmlformats-officedocument.presentationml.template.main+xml` |
| `Potm` | `application/vnd.ms-powerpoint.template.macroEnabled.main+xml` |
| `PptxFlatXml` | Written with the `Pptx` type inside `pkg:package`, whatever the source variant, as PowerPoint 16.0 does (it refuses the others); read with any of the above |

### 5.2 Part table

Relationship types written `odr:x` mean `http://schemas.openxmlformats.org/officeDocument/2006/relationships/x` (Strict: `http://purl.oclc.org/ooxml/officeDocument/relationships/x`); `pkr:x` means `http://schemas.openxmlformats.org/package/2006/relationships/x`; `msr:` values are Microsoft relationship types written out in full. Content types `pml:x` mean `application/vnd.openxmlformats-officedocument.presentationml.x`.

| Part kind | Content type | Relationship type (source) | Name pattern | Owner |
|---|---|---|---|---|
| Presentation | section 5.1 | `odr:officeDocument` (package) | `/ppt/presentation.xml` | 21, 07 |
| Slide | `pml:slide+xml` | `odr:slide` (presentation) | `/ppt/slides/slide{n}.xml` | 21, 07 |
| Slide layout | `pml:slideLayout+xml` | `odr:slideLayout` (master, slide) | `/ppt/slideLayouts/slideLayout{n}.xml` | 21, 07 |
| Slide master | `pml:slideMaster+xml` | `odr:slideMaster` (presentation, layout) | `/ppt/slideMasters/slideMaster{n}.xml` | 21, 07 |
| Notes slide | `pml:notesSlide+xml` | `odr:notesSlide` (slide) | `/ppt/notesSlides/notesSlide{n}.xml` | 21, 07 |
| Notes master | `pml:notesMaster+xml` | `odr:notesMaster` (presentation, notes slide) | `/ppt/notesMasters/notesMaster{n}.xml` | 21, 07 |
| Handout master | `pml:handoutMaster+xml` | `odr:handoutMaster` (presentation) | `/ppt/handoutMasters/handoutMaster{n}.xml` | 21, 07 |
| Theme | `application/vnd.openxmlformats-officedocument.theme+xml` | `odr:theme` (masters) | `/ppt/theme/theme{n}.xml` | 08 |
| Theme override | `application/vnd.openxmlformats-officedocument.themeOverride+xml` | `odr:themeOverride` (slide, layout, notes, chart) | `/ppt/theme/themeOverride{n}.xml` | 08 |
| Presentation properties | `pml:presProps+xml` | `odr:presProps` (presentation) | `/ppt/presProps.xml` | 21, 07 |
| View properties | `pml:viewProps+xml` | `odr:viewProps` (presentation) | `/ppt/viewProps.xml` | 21, 07 |
| Table styles | `pml:tableStyles+xml` | `odr:tableStyles` (presentation) | `/ppt/tableStyles.xml` | 13 |
| Comment authors | `pml:commentAuthors+xml` | `odr:commentAuthors` (presentation) | `/ppt/commentAuthors.xml` | 07 |
| Legacy comments | `pml:comments+xml` | `odr:comments` (slide) | `/ppt/comments/comment{n}.xml` | 07 |
| Modern authors | `application/vnd.ms-powerpoint.authors+xml` | `http://schemas.microsoft.com/office/2018/10/relationships/authors` (presentation) | `/ppt/authors.xml` | 07 |
| Modern comments | `application/vnd.ms-powerpoint.comments+xml` | `http://schemas.microsoft.com/office/2018/10/relationships/comments` (slide) | `/ppt/comments/modernComment_{sldId}_{n:X8}.xml` | 07 |
| Tags | `pml:tags+xml` | `odr:tags` (presentation, page, shape) | `/ppt/tags/tag{n}.xml` | 07 |
| Custom XML item | `application/xml` | `odr:customXml` (presentation, page, shape) | `/customXml/item{n}.xml` | 07 |
| Custom XML properties | `application/vnd.openxmlformats-officedocument.customXmlProperties+xml` | `odr:customXmlProps` (item) | `/customXml/itemProps{n}.xml` | 07 |
| Core properties | `application/vnd.openxmlformats-package.core-properties+xml` | `pkr:metadata/core-properties` (package) | `/docProps/core.xml` | 07 |
| Extended properties | `application/vnd.openxmlformats-officedocument.extended-properties+xml` | `odr:extended-properties` (package) | `/docProps/app.xml` | 07 |
| Custom properties | `application/vnd.openxmlformats-officedocument.custom-properties+xml` | `odr:custom-properties` (package) | `/docProps/custom.xml` | 07 |
| Thumbnail | `image/jpeg` | `pkr:metadata/thumbnail` (package) | `/docProps/thumbnail.jpeg` | 21 |
| Image, audio, video | by media type | `odr:image`, `odr:audio`, `odr:video`, `http://schemas.microsoft.com/office/2007/relationships/media` | `/ppt/media/{image,media}{n}.{ext}` | 14, 15 |
| OLE object, embedded package | `application/vnd.openxmlformats-officedocument.oleObject`, the package's type | `odr:oleObject`, `odr:package` | `/ppt/embeddings/…` | 15, 16 |
| Charts and chart parts | chapter 16 | chapter 16 | `/ppt/charts/…` | 16 |
| SmartArt parts | chapter 18 | chapter 18 | `/ppt/diagrams/…` | 18 |
| Embedded font | `application/x-fontdata` | `odr:font` (presentation) | `/ppt/fonts/font{n}.fntdata` | 12 |
| VBA project | `application/vnd.ms-office.vbaProject` | `http://schemas.microsoft.com/office/2006/relationships/vbaProject` (presentation) | `/ppt/vbaProject.bin` | 33 |
| ActiveX control and binary | `application/vnd.ms-office.activeX+xml`, `application/vnd.ms-office.activeX` | `odr:control`, `http://schemas.microsoft.com/office/2006/relationships/activeXControlBinary` | `/ppt/activeX/…` | 15 |
| Ink | `application/inkml+xml` | chapter 15 | `/ppt/ink/ink{n}.xml` | 15 |
| VML drawing | `application/vnd.openxmlformats-officedocument.vmlDrawing` | `odr:vmlDrawing` (slide) | `/ppt/drawings/vmlDrawing{n}.vml` | 15 |
| Printer settings | `pml:printerSettings` | `odr:printerSettings` (presentation) | preserved name | 21 |
| Slide synchronization data | `pml:slideUpdateInfo+xml` | `odr:slideUpdateInfo` (slide) | preserved name | 21 |
| Sensitivity labels | `application/vnd.ms-office.classificationlabels+xml` ([MS-OI29500] 3.4.1.5, as FR-SEC-180 states; readers also accept `application/xml`) | `http://schemas.microsoft.com/office/2020/02/relationships/classificationlabels` (package) | `/docMetadata/LabelInfo.xml` | 32 |
| Digital signatures | OPC signature types | `pkr:digital-signature/origin` (package) | `/_xmlsignatures/…` | 32 |
| Any other part | as read | as read | preserved name | 21 |

Microsoft relationship and content types not listed here (revision information, changes information, web extensions, task panes, 3D models, chart styles and colors) are preserved as read; owning chapters that model them add rows.

### 5.3 Package-level requirements

| ID | Requirement | Pri | MS | Verify |
|---|---|---|---|---|
| SR-PPTX-001 | The package relationship `odr:officeDocument` MUST target the main part; the core, extended and custom property parts, the thumbnail, sensitivity labels and the signature origin MUST be package relationships. | P0 | M1 | R |
| SR-PPTX-002 | Every part kind in section 5.2 MUST be read and written with the content type, relationship type and name pattern given there, subject to `PartNaming`. | P0 | M1 | R |
| SR-PPTX-003 | Relationship parts MUST be `{folder}/_rels/{name}.rels` with `Relationship@Id@Type@Target@TargetMode`, entries in ascending order of numeric ID suffix and then ordinal ID. | P0 | M1 | R |
| SR-PPTX-004 | Strict packages MUST be read and written with the Strict forms of every `odr:` type and of the PresentationML, DrawingML, relationships, math, variant-types and properties namespaces from chapter 06's table; `pkr:` types and OPC namespaces are the same in both classes. | P1 | M1 | R |
| SR-PPTX-005 | The presentation part MUST relate, in this order when writing new relationships: slide masters, notes master, handout master, slides, presentation properties, view properties, theme(s) referenced by the presentation, table styles, comment authors, modern authors, custom XML items, tags, embedded fonts, VBA project. | P1 | M1 | R |

### 5.4 Presentation part

| ID | Requirement | Pri | MS | Verify |
|---|---|---|---|---|
| SR-PPTX-020 | `p:presentation` children MUST be written in the order `p:sldMasterIdLst`, `p:notesMasterIdLst`, `p:handoutMasterIdLst`, `p:sldIdLst`, `p:sldSz`, `p:notesSz`, `p:smartTags`, `p:embeddedFontLst`, `p:custShowLst`, `p:photoAlbum`, `p:custDataLst`, `p:kinsoku`, `p:defaultTextStyle`, `p:modifyVerifier`, `p:extLst`, omitting optional elements without content. | P0 | M1 | R |
| SR-PPTX-021 | `p:sldMasterIdLst` and `p:sldIdLst` MUST always be written; a presentation without slides MUST write an empty `p:sldIdLst`. `p:notesMasterIdLst` MUST be omitted when there is no notes master, because PowerPoint 16 refuses to open a file with an empty one. | P0 | M1 | R |
| SR-PPTX-022 | `p:embeddedFontLst/p:embeddedFont` (`p:font@typeface@panose@pitchFamily@charset`, `p:regular`, `p:bold`, `p:italic`, `p:boldItalic` with `r:id`) MUST be handed to chapter 12 and preserved until its handler exists. | P0 | M1 | R |
| SR-PPTX-023 | `p:modifyVerifier` and its attributes MUST be handed to chapter 32 and preserved until its handler exists. | P0 | M1 | R |
| SR-PPTX-024 | `p:custShowLst/p:custShow/p:sldLst/p:sld@r:id` MUST resolve each `r:id` to a slide through the presentation part's relationships; references to missing slides MUST be dropped with `PS0706`. | P1 | M1 | R |

### 5.5 Page parts

| ID | Requirement | Pri | MS | Verify |
|---|---|---|---|---|
| SR-PPTX-030 | `p:sld` children MUST be written in the order `p:cSld`, `p:clrMapOvr`, `p:transition`, `p:timing`, `p:extLst`. | P0 | M1 | R |
| SR-PPTX-031 | `p:sldLayout` children MUST be written in the order `p:cSld`, `p:clrMapOvr`, `p:transition`, `p:timing`, `p:hf`, `p:extLst`. | P0 | M1 | R |
| SR-PPTX-032 | `p:sldMaster` children MUST be written in the order `p:cSld`, `p:clrMap`, `p:sldLayoutIdLst`, `p:transition`, `p:timing`, `p:hf`, `p:txStyles`, `p:extLst`. | P0 | M1 | R |
| SR-PPTX-033 | `p:notes` children MUST be written in the order `p:cSld`, `p:clrMapOvr`, `p:extLst`; `p:notesMaster` as `p:cSld`, `p:clrMap`, `p:hf`, `p:notesStyle`, `p:extLst`; `p:handoutMaster` as `p:cSld`, `p:clrMap`, `p:hf`, `p:extLst`. | P0 | M1 | R |
| SR-PPTX-034 | `p:cSld` children MUST be written in the order `p:bg`, `p:spTree`, `p:custDataLst`, `p:controls`, `p:extLst`, with `p:spTree` always present. | P0 | M1 | R |
| SR-PPTX-035 | Each notes slide MUST have relationships to its slide and to the notes master, and each slide with notes MUST relate to its notes slide. | P0 | M1 | R |

### 5.6 Extension table

URIs below are confirmed in the cited specification section unless marked "observed" (seen in PowerPoint-written files, not published); TR-PPTX-008 verifies every row against the specifications and the corpus. [The verification](../research/extension-uri-verification.md) names the section and the file of every row. Comparison ignores case and braces.

| Parent | ext URI | Element | Status | Owner |
|---|---|---|---|---|
| `p:presentation` | `{521415D9-36F7-43E2-AB2F-B90AF26B5E84}` | `p14:sectionLst` | [MS-PPTX] 2.2.5 | 07 |
| `p:presentation` | `{EFAFB233-063F-42B5-8137-9DF3F51BA10A}` | `p15:sldGuideLst` | [MS-PPTX] 2.2.11 | 07 |
| `p:presentation` | `{2D200454-40CA-4A62-9FC3-DE9A4176ACB9}` | `p15:notesGuideLst` | [MS-PPTX] 2.2.11 | 07 |
| `p:sldMaster` | `{27BBF7A9-308A-43DC-89C8-2F10F3537804}` | `p15:sldGuideLst` | [MS-PPTX] 2.2.11 | 07 |
| `p:sldLayout` | `{DCECCB84-F9BA-43D5-87BE-67443E8EF086}` | `p15:sldGuideLst` | [MS-PPTX] 2.2.11 | 07 |
| `p:notesMaster` | `{620B2872-D7B9-4A21-9093-7833F8D536E1}` | `p15:sldGuideLst` | [MS-PPTX] 2.2.11 | 07 |
| `p:handoutMaster` | `{56416CCD-93CA-4268-BC5B-53C4BB910035}` | `p15:sldGuideLst` | [MS-PPTX] 2.2.11 | 07 |
| `p:cSld` | `{BB962C8B-B14F-4D97-AF65-F5344CB8AC3E}` | `p14:creationId` | [MS-PPTX] 2.2.9 | 07 |
| `p:nvPr` | `{D42A27DB-BD31-4B8C-83A1-F6EECF244321}` | `p14:modId` | [MS-PPTX] 2.2.9 | 09 |
| `p:sld` | `{6950BFC3-D8DA-4A85-94F7-54DA5524770B}` | `p188:commentRel` | [MS-PPTX] 2.2.10 | 07 |
| `p:cm` | `{C676402C-5697-4E1C-873F-D02D1690AC5C}` | `p15:threadingInfo` | [MS-PPTX] 2.2.10 | 07 |
| `p:cmAuthor` | `{19B8F6BF-5375-455C-9EA6-DF929625EA0E}` | `p15:presenceInfo` | [MS-PPTX] 2.2.10 | 07 |
| `p:presentationPr` | `{E76CE94A-603C-4142-B9EB-6D1370010A27}` | `p14:discardImageEditData` | [MS-PPTX] 2.2.7 | 14 |
| `p:presentationPr` | `{D31A062A-798A-4329-ABDD-BBA856620510}` | `p14:defaultImageDpi` | [MS-PPTX] 2.2.7 | 14 |
| `p:presentationPr` | `{FD5EFAAD-0ECE-453E-9831-46B23BE46B34}` | `p15:chartTrackingRefBased` | [MS-PPTX] 2.2.12 | 16 |
| `p:presentationPr` | `{4599F94E-CEE6-441E-89CC-EB005ECD8F06}` | `a14:m` (math settings) | [MS-PPTX] 2.2.8 | 19 |
| `p:presentationPr` | `{1BD7E111-0CB8-44D6-8891-C1BB2F81B7CC}` | read-only recommended | [MS-PPTX] 2.2.16 | 32 |
| `p:showPr` | `{F99C55AA-B7CB-42B0-86F8-08522FDF87E8}` | `p14:browseMode` | [MS-PPTX] 2.2.6 | 07 |
| `p:showPr` | `{EC167BDD-8182-4AB7-AECC-EB403E3ABB37}` | `p14:laserClr` | [MS-PPTX] 2.2.6 | 07 |
| `p:showPr` | `{2FDB2607-1784-4EEB-B798-7EB5836EED8A}` | `p14:showMediaCtrls` | [MS-PPTX] 2.2.4 | 07 |
| `p:sld` | `{3A86A75C-4F4B-4683-9AE1-C65F6400EC91}` | `p14:laserTraceLst` (recordings) | [MS-PPTX] 2.2.6 | 07 |
| `p:sld` | `{E180D4A7-C9FB-4DFB-919C-405C955672EB}` | `p14:showEvtLst` (recordings) | [MS-PPTX] 2.2.6 | 07 |
| `p:nvPr` | `{DAA4B4D4-6D71-4841-9C94-3DE7FCFB9230}` | `p14:media` | [MS-PPTX] 2.2.4 | 15 |
| `p14:media` | `{3AFAAA56-56D3-431D-BCD4-E75A35582382}` | tracks information (captions) | [MS-PPTX] 2.2.4.1 | 15 |
| `p:nvPr` | `{42D2F446-02D8-4167-A562-619A0277C38B}` | `p15:isNarration` | [MS-PPTX] 2.2.14 | 07, 15 |
| `p:nvPr` | `{386F3935-93C4-4BCD-93E2-E3B085C9AB24}` | designer `designElem` | [MS-PPTX] 2.2.17 | 07 |
| `p:nvPr` | `{1162E1C5-73C7-4A58-AE30-91384D911F3F}` | placeholder `classification` | [MS-PPTX] 2.2.18 | 07 |
| `p:nvPr` | `{E7BDC344-281C-4309-B0C6-D0EE65EED2A8}` | designer `designPr` | [MS-PPTX] 2.2.19 | 07 |
| `p:sldId` | `{E3EDB536-0D56-4F60-86BA-61A60CA02DAB}` | designer `designTagLst` | [MS-PPTX] 2.2.20 | 07 |
| `a:blip` | `{28A0092B-C50C-407E-A947-70E740481C1C}` | `a14:useLocalDpi` | [MS-ODRAWXML] 2.3.1.13 | 14 |
| `a:blip` | `{BEBA8EAE-BF5A-486C-A8C5-ECC9F3942E4B}` | `a14:imgProps` | [MS-ODRAWXML] 2.3.1.9 | 14 |
| `a:blip` | `{96DAC541-7B7A-43D3-8B79-37D633B846F1}` | `asvg:svgBlip` | Observed; element in [MS-ODRAWXML] 2.26 | 14 |
| `p:grpSpPr`, `a:grpSpPr` | `{42C33886-CC25-47F2-ACA8-312CCD89CECE}` | `a14:isCanvas` | [MS-ODRAWXML] 2.3.1.10 | 09 |
| `p:spPr`, `a:spPr` | `{53640926-AAD7-44D8-BBD7-CCE9431645EC}` | `a14:shadowObscured` | [MS-ODRAWXML] 2.3.1.12 | 10 |
| `p:spPr`, `a:spPr` | `{909E8E84-426E-40DD-AFC4-6F175D3DCCD1}` | `a14:hiddenFill` | Observed; element in [MS-ODRAWXML] 2.3.1.5 | 10 |
| `p:spPr`, `a:spPr` | `{91240B29-F687-4F45-9708-019B960494DF}` | `a14:hiddenLine` | Observed; element in [MS-ODRAWXML] 2.3.1.6 | 10 |
| `p:spPr`, `a:spPr` | `{AF507438-7753-43E0-B8FC-AC1667EBCBE1}` | `a14:hiddenEffects` | Observed; element in [MS-ODRAWXML] 2.3.1.4 | 10 |
| `p:cNvPr`, `a:cNvPr` | `{FF2B5EF4-FFF2-40B4-BE49-F238E27FC236}` | `a16:creationId` | Observed; element in [MS-ODRAWXML] 2.25.1.2 | 09 |
| `p:cNvPr`, `a:cNvPr` | `{C183D7F6-B498-43B3-948B-1728B52AA6E4}` | `adec:decorative` | Observed; element in [MS-ODRAWXML] 2.34 | 09 |
| `a:hlinkClick`, `a:hlinkHover`, `a:hlinkMouseOver` | `{A12FA001-AC4F-418D-AE19-62706E023703}` | `ahyp:hlinkClr` | Observed; element in [MS-ODRAWXML] 2.35 | 07 |
| `a:gridCol` | `{9D8B030D-6E8A-4147-A177-3AD203B41FA5}` | `a16:colId` | Observed; element in [MS-ODRAWXML] 2.25.1.1 | 13 |
| `a:tr` | `{0D108BD9-81ED-4DB2-BD59-A6C34878D82A}` | `a16:rowId` | Observed; element in [MS-ODRAWXML] 2.25.1.5 | 13 |
| `a:theme` | `{05A4C25C-085E-4340-85A3-A5531E510DB2}` | `thm15:themeFamily` | Observed; element in [MS-ODRAWXML] 2.4.1.1 | 08 |

Markup-compatibility constructs without extension URIs, preserved by section 6.3 until their owners model them: 3D models (`am3d:model3d`, [MS-ODRAWXML] 2.31, with `posterFrame` and `embedAnim` of 2.36), live camera feeds (`liveFeedProps`, [MS-ODRAWXML] 2.42), the cameo placeholder type extension ([MS-PPTX] 2.22), and newer transitions and animations (chapter 20). Loop and other linked components, reading-order metadata and designer identifiers are not in the public specifications and are preserved generically.

### 5.7 Markup compatibility and preservation

| ID | Requirement | Pri | MS | Verify |
|---|---|---|---|---|
| SR-PPTX-040 | Writers MUST declare on each part root every namespace prefix used by preserved content and list in `mc:Ignorable` exactly the prefixes whose content is ignorable and present in the part. | P0 | M1 | R |
| SR-PPTX-041 | A preserved `mc:AlternateContent` block whose linked model content is unchanged MUST be written back byte-identical (section 6.3). | P0 | M1 | R |
| SR-PPTX-042 | `mc:ProcessContent` and `mc:MustUnderstand` attributes MUST be preserved on the elements that carry them. | P1 | M1 | R |
| SR-PPTX-043 | Extension list entries MUST be written as `p:ext@uri` or `a:ext@uri` in the namespace of their parent's `extLst`, with the URI in the case and brace form read, or upper case with braces for new entries. | P0 | M1 | R |

### 5.8 Flat OPC

| ID | Requirement | Pri | MS | Verify |
|---|---|---|---|---|
| SR-PPTX-050 | Flat OPC output MUST write one `pkg:part@pkg:name@pkg:contentType` per part (relationship parts included), with `pkg:compression="store"` omitted, `pkg:xmlData` holding the part's root element and `pkg:binaryData` holding base64. | P1 | M1 | R |
| SR-PPTX-051 | Flat OPC input MUST accept parts in any order and both `pkg:xmlData` and `pkg:binaryData` for XML parts. | P1 | M1 | U |

## 6. Behaviour and algorithms

### 6.1 Part graph

1. Queue the package relationships in file order. For each relationship: record external targets (`TargetMode="External"`) without resolving them; resolve internal targets against the source part's folder with RFC 3986 reference resolution and dot-segment removal; reject targets that leave the package root (`PS2107`); compare part names ignoring case and percent-encoding differences (ECMA-376-2).
2. A missing target drops the relationship (`PS2104`); a target already visited adds an edge only; otherwise the part is enqueued.
3. Parts listed in `[Content_Types].xml` or present in the container but unreachable are not loaded and not written (`PS2113`, info).
4. The traversal order (breadth-first, relationship order) fixes the order of reading, diagnostics and new-name allocation.

### 6.2 Element hand-off table

| Part root | Child element | Owner | Without a registered handler |
|---|---|---|---|
| `p:presentation` | `p:embeddedFontLst` | 12 | Preserved |
| `p:presentation` | `p:defaultTextStyle` | 11 | Preserved |
| `p:presentation` | `p:modifyVerifier` | 32 | Preserved |
| `p:presentation` | Other children | 07 (SR-DOM rows) | Mapped by this epic |
| `p:cSld` (all page kinds) | `p:bg` | 10 | Preserved |
| `p:cSld` | `p:spTree` | 09 | Preserved |
| `p:cSld` | `p:controls` | 15 | Preserved |
| `p:cSld` | `p:custDataLst` | 07 | Mapped by E07 |
| `p:sld`, `p:sldLayout`, `p:notes` | `p:clrMapOvr` | 08 | Mapped by E08 |
| `p:sldMaster`, `p:notesMaster`, `p:handoutMaster` | `p:clrMap` | 08 | Mapped by E08 |
| `p:sld`, `p:sldLayout`, `p:sldMaster` | `p:transition`, `p:timing` | 20 | Preserved |
| `p:sldLayout`, `p:sldMaster`, `p:notesMaster`, `p:handoutMaster` | `p:hf` | 07 | Mapped by E07 |
| `p:sldMaster` | `p:txStyles` | 11 | Preserved |
| `p:notesMaster` | `p:notesStyle` | 11 | Preserved |

Handlers are pairs of static read and write delegates over the streaming reader and writer and the owning page. Preserved children keep their position relative to mapped siblings, so a deck round-trips before its area epics exist.

### 6.3 Markup compatibility

The understood-namespace set is generated from the handler and extension tables: a namespace is understood only when every construct PowerSharp reads from it is modelled.

Extension lists are application-defined extension elements (ECMA-376-1:2016 clause 10, chapter 06 FR-PKG-239): markup compatibility is not applied to them or inside them while a part is read, so foreign namespaces there raise no diagnostic and an `mc:AlternateContent` block there stays as it is. A mapper that understands the content of an extension may invoke markup-compatibility processing on it (ECMA-376-3:2015 clause 8, note).

Read:

1. For each `mc:AlternateContent`, select the first `mc:Choice` whose `Requires` prefixes are all understood; otherwise `mc:Fallback`; otherwise nothing (`PS2111`).
2. Parse the selected branch as if it stood in place of the block.
3. Record the raw block with its anchor, the selected branch, the model nodes produced and their canonical content hash.

Write:

4. When the nodes exist and their hash is unchanged, write the raw block byte for byte.
5. When they changed and the owning chapter registered an alternate-content writer for the construct (for example transitions in chapter 20 or 3D models in chapter 15), use it.
6. Otherwise write a block with one `mc:Choice` carrying the original `Requires` and the regenerated content, drop the stale branches and report `PS2112`; when the selected branch was the fallback, write the content without a block.
7. When the nodes were deleted, drop the block.

### 6.4 Part names

- `Preserve`: loaded parts keep their names; each new part takes the smallest positive number free in its family (case-insensitive), allocated in the write order of section 6.7.
- `Normalize`: slides are numbered by position, layouts by master order then layout order, masters by order, notes slides by their slide's position, themes by first reference (masters, notes master, handout master, then overrides in page order), legacy comment parts by slide order, media by first reference in document order, and other families by first reference.
- Modern comment parts are named `modernComment_{sldId}_{n:X8}.xml` with n the zero-based index of the part in its family.

### 6.5 Relationship IDs

- Loaded relationships keep their IDs. A new relationship receives `rId{k}`, k being one more than the largest numeric suffix in its relationship part, preserved relationships included; allocation follows element order within the part.
- `Normalize` renumbers from `rId1` in the order of SR-PPTX-005 for the presentation part and element order elsewhere.
- References inside preserved payloads are remapped (FR-PPTX-108).

### 6.6 Dirty-part planning

A loaded part is copied verbatim only when all hold: `ForceRewrite` is false; the conformance class and variant do not change the part's namespaces or content type; no node read from the part changed since load (each node records its source part, and mutations mark it through the chapter 01 change notification); its relationship set and every relationship target name are unchanged; and no derived content changed (the main part is dirty whenever the slide, master, section or custom show lists change; `[Content_Types].xml` whenever the set of parts or content types changes; the package relationships whenever package-level parts change). A verbatim part's relationship part is copied verbatim under the same conditions.

### 6.7 ZIP entry order

1. `[Content_Types].xml`.
2. `_rels/.rels`.
3. `docProps/core.xml`, `docProps/app.xml`, `docProps/custom.xml`, `docProps/thumbnail.jpeg` when present.
4. `ppt/_rels/presentation.xml.rels`, then `ppt/presentation.xml`.
5. The rest of the part graph breadth-first from the main part in relationship order, each part preceded by its relationship part.
6. Parts reachable only from package relationships (custom XML items, labels, signatures), in package-relationship order.
7. Remaining preserved parts in ordinal name order.

Flat OPC output uses the same order.

### 6.8 Namespace declarations

The root element's own namespace first, then `a`, `r`, then the other known prefixes in the fixed order `mc`, `p14`, `p15`, `p188`, `a14`, `a16`, `adec`, `ahyp`, `asvg`, `thm15`, `m`, `c`, `dgm`, `pic`, then namespaces needed by preserved payloads in first-seen order. Only namespaces used in the part are declared.

### 6.9 Strict and first-edition output

- Strict: translate namespaces and relationship types (SR-PPTX-004); format values with the Strict syntax of chapter 04; write `conformance="strict"`; drop what only Transitional has, reporting `PS2116`. The list is the difference between the ISO/IEC 29500-4 and 29500-1 schemas, kept in `StrictConstraints.cs`:
  - VML and the DrawingML compatibility vocabulary: parts, relationships and elements;
  - `mc:Choice` branches that require one of those namespaces; when a block loses its last choice, the content of its `mc:Fallback` takes the place of the block;
  - the attribute `spid` of `p:oleObj` and `p:control`;
  - the attributes `cryptProviderType`, `cryptAlgorithmClass`, `cryptAlgorithmType`, `cryptAlgorithmSid`, `spinCount`, `saltData`, `hashData`, `cryptProvider`, `algIdExt`, `algIdExtSource`, `cryptProviderTypeExt` and `cryptProviderTypeExtSource` of `p:modifyVerifier`, and the whole element when it has no `hashValue`;
  - `p:webPr` and `p:htmlPubPr` of the presentation properties;
  - `c:legacyDrawingHF` of chart print settings.

  Percentages of the extension vocabularies follow their published types and are percent strings in Strict. This is not yet verified in PowerPoint (T21.07.05).

  Strict requires the `p:pic` of a `p:oleObj`, which Transitional leaves optional. An object without one is written as it is and reported with `PS2116`, because there is nothing to drop; `StrictContentPolicy.Fail` refuses it too.
- `Ecma376First`: Transitional output; omit `conformance`; percentages and measures in integer form; omit, or write in the form that Office reads, the constructs that [MS-OE376] revision 4.1 records for Part 4 chapters 4 and 5 as not supported, allowed or implemented, enumerated in `FirstEditionConstraints.cs`; keep those that PowerPoint itself writes, those whose loss would change a color, and those that the enclosing element requires; no diagnostic is reported; extensions stay in `extLst` because first-edition consumers ignore them.

### 6.10 Repair catalog

| Code | Trigger | Repair | Strict fails |
|---|---|---|---|
| PS2101 | Part without content type | Infer from relationship type, then extension | Yes |
| PS2102 | Content type does not match relationship type | Dispatch by relationship type | Yes |
| PS2103 | Malformed XML in a non-main part | Slide or notes slide: drop it (and its notes and comments); layout: rebind dependents to the master's first layout; master with dependents: fail; unused master: drop; theme: default theme (PS0801); other parts: keep raw bytes, uninterpreted | Yes |
| PS2104 | Internal relationship target missing | Drop the relationship; owners repair referencing elements | Yes |
| PS2105 | Part names equal ignoring case | Ignore the later part | Yes |
| PS2106 | Duplicate relationship ID | Keep the first relationship | Yes |
| PS2107 | Relationship target malformed or outside the package | Drop the relationship | Yes |
| PS2108 | Unexpected root element | Keep the part as an unknown part (fatal for the main part) | Yes |
| PS2109 | ID list entry repeats a target | Keep the first entry | Yes |
| PS2110 | Non-ignorable content in a non-understood namespace | Preserve it | Yes |
| PS2111 | Alternate content without an understood choice or fallback | Preserve the block; no model content | No |
| PS2113 | Unreachable part | Not loaded, not written | No |
| PS2114 | Presentation-properties, view-properties or table-styles part missing | Defaults | No |
| PS2118 | Extension and main content type disagree | Content type wins | No |
| PS2119 | Slide related but not listed in `p:sldIdLst` | Ignore it | Yes |
| PS2120 | Layout related from a slide but not listed by its master | Attach it to that master | Yes |
| PS2121 | Master without layouts | Add a blank layout from the default content | Yes |

Document-model repairs (PS07xx) and theme repairs (PS08xx) run after these.

### 6.11 Thumbnail generation

1. Choose the first non-hidden slide, else the first slide; with no slides, write no thumbnail.
2. Call `IThumbnailService.RenderThumbnailAsync` with `MaxLongEdge = 256` and `JpegQuality = 85`.
3. Check that the result starts with a JPEG SOI marker; otherwise keep the old thumbnail and report `PS2122`.
4. Write `docProps/thumbnail.jpeg` and its package relationship.

### 6.12 Inspection, property updates and text scanning

- `Inspect`: open the container, read content types and package relationships, stream the main part's root and `p:sldIdLst`/`p:sldSz` only, stop at the first element after them, and look up VBA, signature, label and encryption parts by relationship type; properties are read on demand.
- `UpdateProperties`: read the property parts, apply the edit, then copy every other ZIP entry's compressed bytes unchanged in the original order, inserting new property parts after `docProps/` entries and rewriting `[Content_Types].xml` and `_rels/.rels` only when a property part is added.
- `PptxTextScanner`: for each slide in `p:sldIdLst` order, stream the slide part and yield `a:t`, `a:fld` and `a:br` content with shape ID, paragraph index and placeholder type; then the notes slide's body; layouts, masters and comment parts on request. No model nodes are created.

## 7. Rendering rules

| ID | Requirement | Pri | MS | Verify |
|---|---|---|---|---|
| RR-PPTX-001 | Thumbnails MUST be rendered by the standard scene and display-list pipeline (AP4), scaled so the long edge is 256 pixels, with the slide background composited on white. | P1 | M2 | V |
| RR-PPTX-002 | Thumbnail JPEGs MUST be baseline, 4:2:0, quality 85, without EXIF or ICC segments, encoded by chapter 25's encoder. | P1 | M2 | U |
| RR-PPTX-003 | A presentation without slides MUST get no thumbnail. | P2 | M2 | U |

## 8. Errors, limits and security

### 8.1 Diagnostics

| Code | Name | Severity |
|---|---|---|
| PS2101 | ContentTypeMissing | warning |
| PS2102 | ContentTypeMismatch | warning |
| PS2103 | PartUnreadable | warning |
| PS2104 | RelationshipTargetMissing | warning |
| PS2105 | PartNameConflict | warning |
| PS2106 | RelationshipIdDuplicate | warning |
| PS2107 | RelationshipTargetInvalid | warning |
| PS2108 | UnexpectedRootElement | warning |
| PS2109 | IdListDuplicate | warning |
| PS2110 | NonIgnorableUnknownContent | warning |
| PS2111 | AlternateContentUnresolved | info |
| PS2112 | AlternateContentFallbackDropped | warning |
| PS2113 | UnreachablePartDropped | info |
| PS2114 | SettingsPartMissing | info |
| PS2115 | MacroContentDropped | warning |
| PS2116 | StrictIncompatibleContent | warning |
| PS2117 | ThumbnailStale | info |
| PS2118 | VariantMismatch | info |
| PS2119 | SlideNotListed | warning |
| PS2120 | LayoutNotListed | warning |
| PS2121 | MasterWithoutLayouts | warning |
| PS2122 | ThumbnailRejected | warning |
| PS2123 | DuplicateElementDropped | warning |

### 8.2 Limits

Container and XML limits (entries, uncompressed bytes, compression ratio, relationships per part, characters per part, element depth) are chapter 05's. This chapter registers:

| Limit | Default |
|---|---|
| `MaxPreservedBytesPerPart` | 16 MiB |
| `MaxAlternateContentDepth` | 8 |
| `MaxExtensionsPerList` | 256 |
| `MaxFlatOpcBytes` | 512 MiB |

### 8.3 Security

- No reader follows external relationships or resolves XML entities; external targets are data.
- Preserved content is never interpreted; it is re-emitted only into PPTX output.
- Relationship targets outside the package root are rejected (`PS2107`), which also blocks path traversal in tools that extract parts.
- Macro, ActiveX and OLE payloads are kept as blobs and never executed; `DropEmbeddedBinaries` (chapter 07) removes them on load.
- Flat OPC base64 payloads are decoded in streaming fashion under `MaxFlatOpcBytes`.

## 9. Non-functional requirements

Times are after warm-up on the chapter 35 reference machine.

| ID | Requirement | Pri | MS | Verify |
|---|---|---|---|---|
| NFR-PPTX-001 | Loading a 100-slide text-heavy PPTX of 2 MB without media MUST take under 250 ms and allocate under 60 MB. | P1 | M1 | B |
| NFR-PPTX-002 | Saving the same deck unchanged MUST take under 40 ms through verbatim copy; saving after editing one slide MUST take under 80 ms. | P1 | M1 | B |
| NFR-PPTX-003 | Loading and saving a 1 GB media-heavy deck MUST keep the managed heap under 150 MB. | P0 | M1 | B |
| NFR-PPTX-004 | `Inspect` MUST finish in under 15 ms for unencrypted packages of any size. | P1 | M1 | B |
| NFR-PPTX-005 | `PptxTextScanner` MUST extract the text of a 500-slide deck in under 150 ms with allocations under 30 MB. | P1 | M6 | B |
| NFR-PPTX-006 | The reader and writer MUST be NativeAOT-compatible with zero trim or AOT warnings. | P0 | M1 | C |
| NFR-PPTX-007 | XML parsing throughput MUST be at least 60 MB/s of uncompressed part data per core for slide parts. | P2 | M7 | B |

## 10. Test and acceptance

| ID | Requirement | Pri | MS | Verify |
|---|---|---|---|---|
| TR-PPTX-001 | Every requirement in sections 4, 5, 7 and 12 MUST be cited by at least one test. | P0 | M1 | U |
| TR-PPTX-002 | The M1 corpus MUST round-trip with zero semantic XML diffs outside the documented normalizations, with a semantic diff tool that ignores attribute order, namespace prefixes, insignificant whitespace, default-valued attributes and relationship-ID renumbering. | P0 | M1 | R |
| TR-PPTX-003 | 100% of round-tripped corpus files MUST open in PowerPoint without a repair prompt on the Windows runner (goal G1). | P0 | M1 | M |
| TR-PPTX-004 | Saved packages MUST validate against the ECMA-376 Transitional or ISO/IEC 29500 Strict schemas and the [MS-PPTX] and [MS-ODRAWXML] extension schemas with the chapter 36 harness. | P0 | M1 | C |
| TR-PPTX-005 | The preservation test of TR-ARC-002 MUST inject unknown elements, attributes, extensions, alternate content and parts at every anchor kind in every part kind of section 5.2 and verify byte-identical re-emission. | P0 | M1 | R |
| TR-PPTX-006 | Unchanged round trips MUST reproduce every verbatim-copied ZIP entry byte for byte, and `ForceRewrite` MUST rewrite them. | P1 | M1 | R |
| TR-PPTX-007 | Determinism tests MUST save the same model twice (and on two RIDs) and compare bytes. | P0 | M1 | R |
| TR-PPTX-008 | Every row of the extension table MUST be checked against the cited specification section and against at least one PowerPoint-written corpus file; "observed" rows MUST cite the file. | P0 | M1 | M |
| TR-PPTX-009 | Each variant and conformance class MUST round-trip; Strict and flat OPC outputs MUST open in PowerPoint without repair. | P0 | M1 | R, M |
| TR-PPTX-010 | A repair fixture per row of section 6.10 MUST produce the documented repair and code, and fail under `RepairPolicy.Strict` where marked. | P0 | M1 | U |
| TR-PPTX-011 | Microsoft 365 fixtures (modern comments, creation IDs, decorative shapes, 3D models, cameo, narration and recordings, designer metadata, Loop components, sensitivity labels) authored by the team MUST round-trip without semantic diff. | P0 | M1 | R |
| TR-PPTX-012 | The reader MUST be fuzzed with structure-aware mutations of corpus packages (ZIP, content types, relationships, XML, MCE) with no crash, hang or limit breach. | P0 | M1 | F |
| TR-PPTX-013 | LibreOffice MUST open round-tripped corpus files and the cross-check report MUST show no new load errors. | P1 | M1 | M |
| TR-PPTX-014 | Benchmarks MUST cover NFR-PPTX-001..007 in the nightly suite. | P1 | M1 | B |

Epic exit: TR-PPTX-001..014 pass, the coverage matrix is complete, and every row of the extension table is verified.

## 11. Feature coverage matrix

| Aspose.Slides type | PowerSharp equivalent | Requirements | Pri | Notes |
|---|---|---|---|---|
| `Export.Conformance` | `OoxmlConformance` (`AsLoaded`, `Transitional`, `Strict`, `Ecma376First`) | FR-PPTX-180..186 | P1 | |
| `Export.IPptxOptions`, `Export.PptxOptions` | `PptxSaveOptions` | FR-PPTX-220, FR-PPTX-225 | P0 | Thumbnail refresh → `ThumbnailPolicy`; compression and Zip64 → chapter 06 types |
| `Export.ISaveOptions`, `Export.SaveOptions` | Chapter 01 `SaveOptions` record composing `PptxSaveOptions` | FR-PPTX-221 | P0 | Warning and progress callbacks → `DiagnosticsOptions`, `IProgress<ProgressInfo>`; default font → `FontOptions`; gradient style → chapter 10 render options; JavaScript-link skipping → exporters (chapters 27, 30) |
| `Export.ISaveOptionsFactory`, `Export.SaveOptionsFactory` | None: records created with `new` | IR-PPTX-004 | P0 | |
| `OOXMLException` | `PowerSharpException` and `CorruptDocumentException` | FR-PPTX-222, FR-PPTX-224 | P0 | |
| `OOXMLCorruptFileException` | `CorruptDocumentException` (part, line or offset, reason, code) | FR-PPTX-222 | P0 | |
| `PptxException`, `PptxReadException` | `CorruptDocumentException` | FR-PPTX-222 | P0 | |
| `PptxUnsupportedFormatException` | `UnsupportedFormatException` | FR-PPTX-223 | P0 | |
| `PptxEditException` | `InvalidOperationException` at edit or save time | FR-PPTX-074 | P0 | |

## 12. AI surface

### 12.1 DeckView fields

| Detail level | Fields contributed by this chapter |
|---|---|
| `Outline` | `deck.format` {sourceFormat, conformance, macroEnabled, hasVba, encrypted, signed}; `deck.loadReport` {repairs[] {code, part, count}} when repairs occurred |
| `Full` | `preserved[]` per element {anchor, kind (element, attribute, extension, alternateContent), name or URI, bytes, owner chapter}; `package.preservedParts[]` {name, contentType, bytes}; `package.externalRelationships[]` {sourceRef, type, target} |

### 12.2 Save request schema

Chapter 39's `save_presentation` tool and the chapter 34 CLI take a `PptxSaveRequest` for the PPTX family: `format` (pptx, pptm, ppsx, ppsm, potx, potm, xml), `conformance` (asLoaded, transitional, strict, ecma376First), `thumbnail` (preserve, regenerateWhenAvailable, regenerate, remove), `forceRewrite`, `partNaming` (preserve, normalize), `macros` (dropWithWarning, fail), `mathFallback` (picture, linearText, none), `zip64` (ifNecessary, always, never), `compression` (optimal, fastest, smallestSize, noCompression), `smartArtDrawing` (regenerate, keepStale, omit). Errors: `PSA2101` macro content with `macros = fail` and a non-macro format; `PSA2102` option not valid for the format (for example `thumbnail` with flat XML).

### 12.3 Operations

| Operation | Parameters | Validation and errors |
|---|---|---|
| `removePreservedContent` | `scope` (deck or refs); `kinds` (extension, element, attribute, alternateContent, part); `owners?` (namespace URIs or extension URIs) | Unknown kind (PSA2103); removal is reported per item in the result (PSA2104 warnings, grouped per owner, kind and name) |

### 12.4 Lint rules

| Rule | Severity | Checks | Suggested fix |
|---|---|---|---|
| PSL2101 | warning | The deck has a VBA project and its target format is not macro-enabled | Save request with `format` = pptm |
| PSL2102 | info | Preserved content that a non-PPTX export will drop (counts by kind) | None |
| PSL2103 | warning | Repairs were applied on load (codes PS21xx and parts; PS2113 is PSL0601, and PSL0602 has the PS06xx repairs, so that no repair is reported twice) | None |
| PSL2104 | warning | Strict target with content Strict cannot express | Save request with `conformance` = transitional |
| PSL2105 | info | External relationships (linked files, web targets) listed with their targets | None; chapter 40 inspector for sanitization |

### 12.5 Requirements

| ID | Requirement | Pri | MS | Verify |
|---|---|---|---|---|
| FR-PPTX-300 | `Describe` MUST emit the fields of section 12.1. | P0 | M1 | U |
| FR-PPTX-301 | `PptxSaveRequest` MUST have a published JSON schema and map one to one onto `PptxSaveOptions` and `DocumentFormat`, with errors PSA2101 and PSA2102. | P0 | M1 | U |
| FR-PPTX-302 | `removePreservedContent` MUST have a schema, validator and applier on the shared engine and report every removed item. | P2 | M1 | U |
| FR-PPTX-303 | Lint rules PSL2101–PSL2105 MUST run in the core package. | P1 | M1 | U |

## 13. Open questions

1. Default `PartNaming`: `Preserve` (proposed; minimal diffs and verbatim copy) or `Normalize` (PowerPoint's behaviour). Decides: API review.
2. Default `Conformance`: `AsLoaded` (proposed) or always `Transitional`. Decides: owner. Tracked as D-052.
3. Thumbnail size and quality (proposed 256 px long edge, quality 85) and whether the default policy should regenerate when a service is available. Decides: E21.
4. Whether the writer should always emit the presentation-properties, view-properties and table-styles parts (proposed: yes, as PowerPoint does). Decides: E21 with TR-PPTX-003.
5. The concrete Transitional-only and first-edition constraint lists (section 6.9). Proposed: derived from ISO/IEC 29500-4 and [MS-OE376] by the E21 task, reviewed before M1 closes. Decides: E21.
6. Blob ids of binary parts (FR-PPTX-028): a blob id is a SHA-256 digest and a ZIP item carries only a CRC-32, so a part cannot get its id without reading its bytes once. Proposed: the load catalogues binary parts with their package ranges and reads nothing; the first request for a part's `BlobId` hashes it once and registers a package-range blob (stored items) or a copy (compressed items); the model holds a lazily resolved blob handle so that loading never hashes media. Tracked as D-155.
7. Verbatim relationships parts: chapter 06 (`PackageWriter.Verbatim`, TR-PKG-009) always rewrites relationships parts, while section 6.6 of this chapter copies them verbatim when their part is copied and nothing they point to changed. T21.02.06 follows this chapter, because the PPTX writer writes through `DeterministicZipWriter` directly. E06 and E21 align the two chapters.
8. Save-time invariant timing, found by T21.02.07. §3.3 lists invariant validation before part planning and orphan dropping; PartPlan validates after pruning, so a removed master or slide cannot fail the save (INV-DOM-3 speaks of a saved presentation), and an orphan slide without a layout is dropped rather than refused. The plan reports dropped parts and relationships but no diagnostic, because PS2113 is a load-time code; T21.02.08 decides whether saving reports them. The raw-entry opener of FR-PKG-067 is public on ZipPackageReader while ZipReader stays internal, and raw entries live as long as the reader's operation scope, so the loader must keep it open while a save from the source is possible.
9. Save progress and dropped parts, found by T21.02.08. FR-PPTX-007 asks progress for parts done and total and bytes, but a progress report counts one unit; the writer counts entries and returns bytes in its result. Parts and relationships a save drops as orphans are not reported as PS2113, which is a load-time repair code; the plan's dropped lists are the record. Saving over the file the source is still open from fails on Windows and leaves the target unchanged, and `Presentation.Save(path)` keeps its own atomic-write copy instead of the shared AtomicFileWriter.
10. Text scanner entry, found by T21.13.05. §6.12 and FR-PPTX-262 do not say where the scan's slide number, hidden flag and title come from; the entry uses `p:presentation@firstSlideNum`, `p:sld@show` and the core-properties `dc:title`, as the model does. Nor do they say how it treats encrypted, flat-OPC or non-PPTX input; it returns null so the model path and PS3406 handle them.
11. Preservation recording, found by T21.03.01. §6.2 and spec 01 §6.4 do not say which model node keeps the preserved children of the part root and of `p:cSld`; if both go to the page node their BeforeChild anchors collide, so the page reader (T21.04) must use distinct nodes or a map. When a selected `mc:AlternateContent` branch shows unknown children, the adapter keeps the block and the recorder the branch children, which would be written twice (T21.03.04). `mc:ProcessContent` and `mc:MustUnderstand` on known non-root elements survive only in payload contexts, so SR-PPTX-042's putting them back on their elements needs a decision (T21.03.02). Raw XML is rewritten by XmlWriter, so byte identity in TR-ARC-002 and T21.03.07 can only mean identity with the captured text. Spec 06 §3.4 should list MceXmlReader.ReadRawElement.
12. Save options and unrecoverable packages, found by T21.09.01 and T21.09.03. §3.4 writes `CompressionLevel Compression` and points to chapter 06, whose writer options take zlib levels 0 to 9; the BCL CompressionLevel is used and T21.09.04 must map it (Optimal is 6 by FR-PKG-055, the others unspecified). There are no PS21xx codes for a missing main part or malformed main-part XML; PS0610 and PSA3102 are used as in the ODF reader. FR-DIA-114's 64-character cut would truncate the content types FR-PPTX-223 names, so that message uses 128. FR-PPTX-224 maps I/O failures to chapter 01 types, but chapter 01 §10 has none, so IOException passes through. T21.09.02 must add `SaveOptions.Pptx`.
13. Extension lists, found by T21.03.03. FR-PPTX-104 needs each node's extension-list layout kept to restore file order, but no model slot holds it; the part readers must keep the ExtensionListLayout beside the node and pass it back on write. The spec does not say what to do with a non-ext child of extLst (schema-invalid; dropped without a diagnostic), or whether an unbalanced brace counts in FR-PPTX-103's URI comparison (a leading { and a trailing } are stripped independently, white space is kept).
14. Preserved payload writing, found by T21.03.02 and T21.03.06. Open question 11 is settled this way: mc:MustUnderstand goes back on the element that carried it, never on the root, while mc:ProcessContent scope tokens whose namespace a payload uses move up to the root, which can widen their scope. ProcessContent wrappers are not written back. "Byte-identical" means identical to the captured text, because the reader re-serializes raw XML. The part's markup-compatibility context from reading is not stored on the model, so a save gets alphabetical mc:Ignorable order until the save path passes it. FR-PPTX-107 says elements, but PS2110 also covers attributes and nested content, and the MCE reader's PS0653 appears alongside it. PptxWriter and the part mappers do not call the emitter yet.
15. Save options composition, found by T21.09.02. SaveOptions had no Progress, Fonts, Limits or Slides member although IR-DIA-002, IR-LYT-005 and FR-PPTX-221 need them; they are added, with Slides an IReadOnlyList<Slide>? because SlideSelection belongs to chapter 34. Compression maps to zlib 6, 1, 9 and 0, which settles that part of open question 12. Slides and CommentStorage are resolved but not yet applied (T21.09.06 and the comment writers), and the writer does not call ITextFitService at save.
16. Preserved parts, found by T21.03.05. Spec 01 §4.2's "copied with relationship IDs remapped" is read as relinking targets and keeping ids; preserved parts keep their names and ids even under PartNaming.Normalize, because their bytes are not interpreted (§8.3), and only the owning part's ids are renumbered (FR-PPTX-108). The chapter does not say how an unknown relationship type is decided (external relationships count as claimed by default) or what to do with a payload reference whose relationship was dropped. PreservedXmlEmitter reads node.Preserved directly, so remapped payloads need an emitter hook, and PptxWriter does not call the copier yet.
17. Alternate content, found by T21.03.04. NamespaceNormalizingReader cannot list the declarations in scope, so a recorded block declares only the default namespace and a prefix used only in Requires (such as a16) is missing from the written block; the fix is to forward in-scope declarations from the inner reader, which adds a public Packaging API line. A strict reading of §6.3 would drop baseline namespaces whose extension rows are placeholders, which breaks existing a16 and p188 handling, so the baseline is kept. MceWriter's PS0654 per dropped branch and PS2112 per rebuilt block both appear. Spec 20 SR-ANI-004 says PS2015 for timing where §6.3 says PS2112. Reordering within a container is not detected as a change, branch extents need line information, and no part mapper or PptxWriter uses the preserver yet.
18. Saving and the inventory, found by T21.09.05 and T21.03.08. No presentation-level PPTX reader or writer exists until S21.04, so the registered PptxFormat throws FeatureNotSupportedException. The model has no generic walk over nodes, so the loader must call RegisterPreservedHolder for every node given payloads and SetPreservedParts with the copier result; S21.04's mappers should own that, and a cloned node attached later is missed until a generic child enumeration exists. Unclaimed relationships to external targets or model-owned parts are not listed. Reasons use the default understood-namespace set, so a load with a wider custom set may report less as not understood. Presentation holds the part copier, which needs the source package open (open question 8).
19. Injection test, found by T21.03.07. Unknown attributes of an ignorable namespace are written before other unknown attributes, because the markup-compatibility reader hides them and gives the sink no position, so attribute order is not byte-identical; the sink should receive the attribute index. ModelCollection.Add and Insert shift BeforeChild anchors at or past the index, so a loader attaching children as it reads them moves earlier payloads; the page readers of T21.04 need a loader-mode attach. Content in a namespace neither understood nor ignorable reports both PS0653 and PS2110, while the chapter names only PS2110. A modelled extension's namespace must be passed as understood or its known content reports PS0653.
20. Presentation part reader, found by T21.04.01. Preserved content of p:presentation sits on Presentation.Settings, which owns no collections, so attaching slides never shifts its anchors (open question 19); anchors count the 15 schema child slots of SR-PPTX-020, and the writer must follow that. Unnamed codes are chosen: PS2104 for an r:id that is missing or of the wrong kind, PS0706 also for renamed or renumbered custom shows. The slide size is clamped with PS0712 as spec 07 §8.1 says, while Presentation.SlideSize's comment says readers keep it as read. Master ids are reserved before layout ids are known, so the loader should reserve both together. Attributes and extensions inside id-list entries and on p:sldSz and p:notesSz have no owning node and are dropped. The loader must open the part before its root so ignorable root attributes are recorded, and set SourceConformance.
21. Presentation part writer, found by T21.04.02. A Custom size with widescreen dimensions is written with type custom, since the reader reads a typeless 12,192,000 by 6,858,000 size as Widescreen, contrary to SR-DOM-005's no type for Custom. Extra notes or handout masters and duplicate page relationships lose their relationships on write, so their parts are dropped, contradicting the reader's note that the loader preserves them. The hand-off write delegate cannot tell the writer which namespaces it needs. Custom show names and kinsoku strings are not _xHHHH_-decoded or encoded. No PptxWriter calls the writer yet.
22. Slide and notes parts, found by T21.04.03. The model has no slide-to-layout or slide-to-notes link yet (T07.09, T07.11.01), so the mappers return the related parts for the loader to bind. No shape-tree writer exists until T09.02.07; the fallback writes preserved and unknown shapes and throws for modelled ones, so a slide with real shapes saves only by copying its unchanged part. Slide.Timing set through the API is not written until a timing writer exists. Duplicate or zero creation ids are kept as read. PS0704 is not in the repair catalogue. A notes slide missing its link back to its slide has no diagnostic code.
23. Presentation and view properties parts, found by T21.04.06 and T21.04.07. The shared extension table still has placeholder rows for the p:showPr p14 extensions and the p15 guide lists; the mappers keep their delegates locally until the presentation part reader and writer wire them. Slide resolution for outline and view entries must come from the presentation part's relationships. The schema-required restoredLeft, restoredTop, cViewPr, scale and origin are written with defaults when undeclared. Unknown attributes and children on nested view wrapper elements are dropped. p14:browseMode has no model member in spec 07 §5.10 and is preserved. The guide position unit (TR-DOM-012) is assumed to be master units, 1/576 inch, unconfirmed against a fixture.
24. Slide subsets, found by T21.09.06. FR-PPTX-009 says only that sections and custom shows are trimmed; FR-DOM-024 keeps a section emptied by slide removal. A subset save drops sections and shows it empties, with an option to keep them; the spec should choose. Nothing writes p14:sectionLst yet, so the trimmed sections and renumbered show range are not written, and PptxWriter does not yet call the part writers, so SaveOptions.Slides has no effect in a real save. Notes follow their slide once Slide links its NotesSlide (T07.11.01). Unused masters and layouts are kept.
25. Default settings parts, found by T21.04.08. PS2114 is reported once per missing part; the spec gives one code and message for three parts. The default presProps, viewProps and tableStyles content is fixed only as PowerPoint does; minimal PowerPoint-style content is written (100 percent slide view, restored sizes 15620 and 94660, grid 76200, Medium Style 2 - Accent 1). PreservedPartCopier.Collect passes the raw relationship at one call site and the graph-edge relationship at another to its isModelled predicate; this should be made consistent. The loader and save do not yet call these components.
26. Layout and master parts, found by T21.04.04. PS2121 adds the blank layout of the default content (FR-DOM-321) through `LayoutTemplates`: date, footer and slide-number placeholders without frames of their own, which take those of the master. A layout without a master relationship has no diagnostic code; the master listing it owns it. A slide's layout that leads to no loaded master is left to the PS0704 fallback. The text styles of SR-DOM-022 are only preserved until T07.10.01. The loader does not yet run these mappers in the order the reader documents.
27. Notes and handout masters, found by T21.04.05. The default notes master supplied for PS0711 is empty until T07.11.03 and the FR-DOM-321 resources give it its placeholders. PS0711 goes to the diagnostics sink rather than the repair log, whose catalog holds only PS2101 to PS2121. The loader must still call EnsureForNotesSlides and keep the extra master parts as preserved parts.
28. Variant detection, found by T21.05.01. FR-PPTX-001 and FR-PPTX-004 do not say what a flat OPC document's SourceFormat is; it is PptxFlatXml whatever the main variant, so which content type a flat save writes needs deciding (T21.05.02, T21.05.04, FR-PPTX-163). §3.2 is silent on whether a flat file named .pptx is a PS2118 mismatch; it is, since content wins. The format the loader passes in already comes from FormatHint.Resolve, so ResolveSourceFormat does not call FormatDetector, and it is not wired into PptxFormat.Read until S21.04 lands. PS2118's template has no arguments.
29. Package-level repairs, found by T21.11.01. The package layer resolves duplicate names, duplicate relationship ids and missing content types before the PPTX reader and records only PS0612, PS0630 and PS0623, so the loader must install PackageRepairObserver before opening the package or those cases keep their PS06xx codes and do not fail a strict load; past the reporter's per-code cap later occurrences are not seen. No loader calls the stage or CheckRoot yet. The spec does not say which part PS2105 and PS2106 name; duplicates name the kept part, relationship mismatches the source part. It is silent on whether a part with no root element is PS2108 or PS2103; it is PS2108. The roots of chart style, colour style, user shapes and diagram drawing parts come from the standards and are unchecked against real files.
30. PPTX benchmarks and the AOT step, found by T21.19.01 to T21.19.05. PPTX load and save are not wired, so the benchmarks throw, the 1 GB memory test is inconclusive and the AOT step skips; the tasks stay in progress until they run for real. There is no nightly budget runner or budgets file, so the budgets are constants in the benchmark classes. NFR-PPTX-001's 2 MB is read as the compressed package. NFR-PPTX-003 does not say how to measure the heap; the peak of GC.GetTotalMemory above a post-collection baseline is used, an upper bound. The benchmarks reference PowerSharp.TestUtilities and so pull MSTest into their lock file.
31. PPTX fuzzing, found by T21.18.01. The harness is the single fuzz/PowerSharp.Fuzz assembly with seeds and regressions under fuzz/seeds/<target>/ and fuzz/regressions/<target>/, so the fuzz/PptxReader paths of T21.18.02 and T21.18.03 should follow it. PptxFormat.Read still throws, so the target glues the reader stages until S21.04 gives one loader to call. The 4,096-byte seed limit keeps seeds small; the notes and comments seed has no master.
32. Saving to a variant, found by T21.05.02. A flat file's SourceFormat loses its inner variant, so flat saves write the presentation content type unless the loader records the variant; that is the default proposed for the flat-save question. A variant change rewrites the presentation part and its relationships besides the content types, because the dirty-part planner rewrites a part whose content type changed. Spec 21 gives no code for an unsupported save extension; PSA2102 is used. PptxFormat.Write does not call ResolveTargetFormat until whole-presentation save exists.
33. Macro policy, found by T21.05.03. FR-PPTX-161's ActiveX macro bindings have no stored form: control persistence is kept byte for byte (SR-MED-042) and event code lives in the VBA project, so control parts stay untouched when macros are dropped and the requirement should be reworded. The save pipeline must call the applier between ResolveVariant and PartPlan.Build, serve the project part from its result and write hyperlinks through its cleanup.
34. Nightly PPTX fuzzing, found by T21.18.02. Nightly fuzzing already runs every target in fuzz-nightly.yml; the dedicated job in nightly.yml is outside the release gate's 24 hours, can report the same finding as that workflow (planning skips signatures with open reports) and overlaps T02.10.05's generic fuzz job, whose need should be decided. The seed corpus is a snapshot that differs when rebuilt.
35. Unreadable parts, found by T21.11.02. The master row is applied to notes and handout masters too, so an unreadable notes master fails the load when a slide has notes, where dropping it and letting PS0711 make a default is the gentler choice. A master's dependants come from the part graph before slides are read. Dropping the last slide master fails the load, a case the catalog does not cover. A master with dependants fails with PS2103 at error severity. Diagnostics reported before a part fails remain. A dropped slide's images become unreachable rather than listed as dropped.
36. Structure repairs, found by T21.11.03. PS2121 adds the blank layout of the default content (FR-DOM-321), named Blank, with a new ID. The model links no slide to its layout or notes, so rebinding hands the layout to the loader. The loader must run: package repairs; the main part; FindParts; slide masters through TryRead with DropMaster, then AttachLayouts; notes and handout masters; themes; listed layouts with DropLayout; slides with DropSlide; AttachUnlistedLayouts and their reading; AddBlankLayouts; binding with TryRebind first; notes slides with DropNotesSlide, then EnsureForNotesSlides; other XML parts with KeepRaw; the chapter 07 and 08 repairs. The save writes nothing in DroppedParts.
37. PPTX fuzz replay, found by T21.18.03. Every input now ends with PSA3102 from Presentation.Load, because loading is not wired to the model, so the load check only catches undocumented exceptions until it is.
38. Repair fixtures, found by T21.11.04. The call order of question 36 leaves out the variant check (PS2118, run first here), PackageRepairs.CheckRoot (PS2108) and the pass over other XML parts (run last here); the loader needs the full order. Where CheckRoot runs for slide, layout, master and notes parts is open. The second half of the PS2104 repair, elements that name a dropped relationship, belongs to their owner chapters. The text does not say which part PS2114 names. The stage tests sit in PowerSharp.Tests, since FR-TST-010 gives the conformance project no access to internals.
39. Package load, found by T21.22.01. Loading keeps the time of NFR-PPTX-001 (144 ms against 250 ms, best of 5 rounds on an M2 Max) and misses its memory by 0.43 % (63.2 MB allocated against 62.9 MB). A page whose root element is wrong leaves the model and its part is preserved (PS2108); when slides depend on that master, the load fails; the chapter is silent on both. PropertiesOnly, DeferSlideParsing, MaxDegreeOfParallelism, DefaultTextLanguage and the password have no effect yet, and DropEmbeddedBinaries covers only the VBA project. Charts and SmartArt are checked only when a mapper parses them, so PS2110 and PS2111 are not reported for the others.
40. Alternate content, found by T21.23.04. Unedited content that a mapper normalizes, such as true to 1 or a dropped default, counts as edited, so its other branches are lost with PS2112; avoiding that needs a dry write after the read. This settles the duplicated blocks of open questions 11 and 17 and of open question 18 in chapter 11. No code reports a dropped duplicate attribute.
41. Saving, found by T21.22.02. An edit also changes docProps/app.xml, the default of FR-DOM-182; with StatisticsPolicy.Preserve only the edited page changes. Saving an edited Strict deck as Strict throws FeatureNotSupportedException until T21.07.01, as SaveOptions.Slides and PartNaming.Normalize do until T21.22.05. A new deck opens in PowerPoint only once its master is written with a color map.
42. Color maps and damaged relationships, found by T21.22.03. A part reached through the wrong kind of relationship is reported as PS2108 and only the page is dropped. A slide whose layout relationship leads to no loaded layout gets the first layout, with PS0704. A loaded page without p:clrMapOvr gets none on save unless it has an override, although SR-THM-032 asks for it on every page, because another edit of the page would otherwise change this too; new pages always get it.
43. Loading, found by T21.22.04. The load budget is not met: 97 MB of 60 MB, and more than the 250 ms on a busy machine, where a bare XmlReader pass takes 160 to 300 ms; the largest causes left are the frames of PreservedXmlRecorder and the eager RunProperties of each paragraph. DropEmbeddedBinaries removes only VBA and warns with the number of OLE objects and controls that it keeps. Background.BlackWhiteMode without a fill or style has no valid XML form and is lost on save without a warning.
44. Variants, found by T21.05.04: the macro-enabled decks of the corpus have no VBA project.
45. Loading and saving, found by T21.06.04 to T21.23.03. PowerPoint cannot save first-edition files, so their test derives the form from the Transitional file. SaveOptions.Fonts has no effect yet. A subset save always computes the statistics again. Slide zoom pictures of omitted slides are not handled. Positions of guides are stored in eighths of a point (TR-DOM-012). Lazy EndProperties are open. On a generated deck of 100 slides loading takes about 0.1 s and 43 MB, within NFR-PPTX-001.
46. Saving a deck that was opened with a password throws until T21.14.02. Rewriting a part still loses attributes on value elements and content in tags, table styles, app and custom properties that no reader models; T21.16.05 lists each case in its test. With a thumbnail service, an unedited deck gets a new thumbnail as FR-PPTX-210 asks.

