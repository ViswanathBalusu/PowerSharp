# 22. PPT binary I/O

Status: Draft 0.1 · Area code: PPT · Epic: [E22](../backlog/E22-ppt-binary-io.md) · Depends on: [01](01-architecture.md), [05](05-diagnostics-limits-resources.md), [06](06-packaging.md), [07](07-document-model.md), [08](08-themes-styles.md), [09](09-shapes-geometry.md), [10](10-fill-line-effects-3d.md), [11](11-text-model.md), [14](14-pictures-imaging.md), [15](15-media-ole-ink-zoom.md), [20](20-animation-transitions.md), [21](21-pptx-io.md), [32](32-security.md), [33](33-vba.md), [38](38-ai-agent-interface.md)

## 1. Scope

In scope: reading and writing PowerPoint 97–2003 binary presentations (`.ppt`, `.pps`, `.pot`) as defined by [MS-PPT] and [MS-ODRAW], translated to and from the format-agnostic document model of [07](07-document-model.md):

- The compound-file stream set: `Current User`, `PowerPoint Document`, `Pictures`, `\005SummaryInformation`, `\005DocumentSummaryInformation`, `EncryptedSummary`, embedded OLE and VBA storages ([MS-CFB] containers come from [06](06-packaging.md)).
- Record headers, the record tree, the persist object directory and the user-edit chain, including files saved incrementally ("fast save").
- Document, environment, slide, main master, title master, notes, notes master, handout and slide-list containers.
- Text: text headers, character and byte atoms, style runs (`StyleTextPropAtom`), master-level runs (`MasterTextPropAtom`), rulers (`TextRulerAtom`), special info, field (meta-character) atoms, outline text references, text master styles and the PP9–PP11 text extensions.
- Office Drawing ([MS-ODRAW]): drawing group and drawing containers, shape containers, group shapes, anchors, `OfficeArtFOPT` property tables mapped to fill, line, shadow, 3D, geometry, text and picture properties, client data, client text boxes, connector rules, the `MSOSPT` → `ShapeType` table, custom geometry from vertices, segments and guides, adjust values, the BLIP store and the `Pictures` stream including compressed metafiles.
- Hyperlinks and actions (`InteractiveInfo`, external hyperlinks, text interactive ranges), legacy animation (`AnimationInfoAtom`) and PP10 extended timing (`ExtTimeNodeContainer`), build lists, slide transitions, sounds and movies, OLE objects, ActiveX controls, the VBA project storage, headers and footers, comments, named shows, slide-show, view and print settings, programmable tags, fonts and font embedding, document properties per [MS-OLEPS].
- The `RoundTrip*12` records in which PowerPoint 2007 and later store OOXML fragments (themes, layouts, color maps, text styles, animation XML, table styles), used to restore PPTX fidelity.
- Writing PPT (`PptSaveOptions`), the documented lossy conversions with structured conversion reports, PowerPoint 95 detection (read is P3), exceptions, recovery and robustness limits, and the agent surface for PPT-specific capabilities.

Out of scope here, with pointers:

- CFB container parsing and writing: [06](06-packaging.md). This chapter consumes storages and streams.
- RC4 CryptoAPI decryption and encryption of PPT (`CryptSession10Container`, encrypted persist objects, `EncryptedSummary`): [32](32-security.md) (story S32.02). This chapter defines where the reader and writer hand data to it.
- VBA project parsing and writing (`[MS-OVBA]`): [33](33-vba.md). This chapter only locates, decompresses and stores the VBA storage.
- Decoding of EMF, WMF, PICT, JPEG, PNG, DIB and TIFF payloads: [14](14-pictures-imaging.md). This chapter extracts and stores blips.
- The meaning of model types (shapes, text, timing, transitions, media, OLE): the owning chapters [07](07-document-model.md)–[20](20-animation-transitions.md). This chapter defines only the mapping.
- Embedded MS Graph and Excel chart objects are kept as OLE objects with their preview ([15](15-media-ole-ink-zoom.md)); converting BIFF chart data into the chart model of [16](16-charts-model-data.md) is P3 (section 13).
- Cross-cutting deck diff, sanitization and security scanning: chapter 40.

## 2. Normative references

The newest published revision of each Microsoft open specification is normative (ADR-0008); E00 records the revision and date in `docs/standards/README.md`. Clause numbers below are given only where they are stable across revisions; otherwise structures are cited by name.

| Reference | Used for |
|---|---|
| [MS-PPT] PowerPoint (.ppt) Binary File Format, latest revision | Stream set, `RecordHeader`, `CurrentUserAtom`, `UserEditAtom`, `PersistDirectoryAtom`, every container and atom named in this chapter, `RecordType` enumeration, PP9/PP10/PP11/PP12 binary tag extensions, `RoundTrip*12` records, encryption placement |
| [MS-ODRAW] Office Drawing Binary File Format, latest revision | `OfficeArtDggContainer`, `OfficeArtDgContainer`, `OfficeArtSpgrContainer`, `OfficeArtSpContainer`, `OfficeArtFSP`, `OfficeArtFOPT` and property sets (Transform, Protection, Text, Geometry Text, Blip, Geometry, Fill Style, Line Style, Shadow Style, Perspective Style, 3D Object, 3D Style, Shape, Callout, Group Shape), `MSOSPT`, `MSOPATHINFO`, `OfficeArtCOLORREF`, `OfficeArtBStoreContainer`, `OfficeArtFBSE`, `OfficeArtBlip*`, connector rules |
| [MS-CFB] Compound File Binary File Format, latest revision | Storage and stream access through [06](06-packaging.md); root storage CLSID |
| [MS-OLEPS] Object Linking and Embedding Property Set Data Structures, latest revision | `PropertySetStream`, `PropertySet`, `TypedPropertyValue`, dictionary, code pages |
| [MS-OSHARED] Office Common Data Types and Objects Structures, latest revision | Summary (`PIDSI_*`) and document summary (`PIDDSI_*`) property identifiers, `VtHyperlink` lists, heading pairs |
| [MS-OLEDS] Object Linking and Embedding Data Structures, latest revision | Embedded object storages (`\001Ole`, `\001CompObj`, `\001Ole10Native`, `ObjInfo`) handed to [15](15-media-ole-ink-zoom.md) |
| [MS-OFFCRYPTO] Office Document Cryptography Structure, latest revision, 2.3.5 (Office Binary Document RC4 CryptoAPI Encryption) | Encryption hand-off to [32](32-security.md) |
| [MS-OVBA] Office VBA File Format Structure, latest revision | VBA storage hand-off to [33](33-vba.md) |
| [MS-WMF], [MS-EMF], [MS-EMFPLUS], latest revisions | Metafile blips (decoded by [14](14-pictures-imaging.md)) |
| [MS-LCID] Windows Language Code Identifier Reference, latest revision | LCID ↔ BCP 47 mapping for text languages |
| RFC 1950 (ZLIB) and RFC 1951 (DEFLATE) | Compressed metafile blips, compressed OLE and VBA storages |
| RFC 1320 (MD4) | `OfficeArtFBSE.rgbUid` and blip UID values (identifiers only, never security) |
| ECMA-376-1:2016, Part 1 PresentationML and DrawingML; [MS-PPTX]; [MS-OI29500] | Target model semantics, `ST_ShapeType`, `ST_TextShapeType`, `ppaction://` hyperlink actions, the OOXML fragments inside `RoundTrip*12` records |

## 3. Concepts and model

### 3.1 Terms

| Term | Meaning |
|---|---|
| Record | A [MS-PPT]/[MS-ODRAW] unit: an 8-byte `RecordHeader` (`recVer` 4 bits, `recInstance` 12 bits, `recType` 16 bits, `recLen` 32 bits) followed by `recLen` bytes. A container has `recVer` 0xF and holds child records; an atom holds data. |
| Persist object | A top-level record in the `PowerPoint Document` stream addressed by a persist identifier through the persist object directory (the document container, each slide, master, notes and handout container, external object storages, the VBA storage, the encryption session). |
| User edit | A `UserEditAtom` plus its `PersistDirectoryAtom`. A file has one per save; incremental saves append new ones that override earlier directory entries. |
| Master units | PPT coordinates: 576 units per inch. 1 master unit = 1587.5 EMU. |
| Text type | `TextHeaderAtom.textType` (`Tx_TYPE_TITLE`, `BODY`, `NOTES`, `OTHER`, `CENTERBODY`, `CENTERTITLE`, `HALFBODY`, `QUARTERBODY`); selects the text master style. |
| Round-trip record | A `RoundTrip*12` record holding OOXML (XML text or a ZIP package) that PowerPoint 2007+ writes so a PPT → PPTX conversion restores features the binary format lacks. |
| Lossy mapping | A documented conversion where the target format cannot hold a model value exactly; it is applied deterministically and reported as a `ConversionLoss`. |

### 3.2 Invariants

- The PPT reader produces the same model shape the PPTX reader would produce for the same visual content: explicit slide layouts, placeholders with the placeholder chain of [07](07-document-model.md), theme and color map ([08](08-themes-styles.md)), declared text properties only ([11](11-text-model.md)).
- Values the PPT file inherits from masters stay inherited in the model (declared versus effective, AP3). The reader never copies master values into slides.
- Records the reader does not map are kept as `PreservedContent` payloads with format `Ppt`, anchored to the model node of their parent container (`BeforeChild`/`AfterChild` of the nearest mapped sibling, or `PartLevel` for persist objects). The PPT writer re-emits them in place; other writers drop them with `PS0102`.
- Positions convert exactly: EMU = round(units × 1587.5) on read, units = round(EMU / 1587.5) on write, so PPT → model → PPT reproduces every coordinate.
- Reading never decodes picture, media, OLE, font or VBA payload bytes; they are registered in the blob store (AP7, NFR-ARC-002).

### 3.3 API sketch

```csharp
namespace PowerSharp.Formats.Ppt;

/// PPT-specific load settings, composed into LoadOptions as LoadOptions.Ppt.
public sealed record PptLoadOptions
{
    public bool UseRoundTripRecords { get; init; } = true;        // restore OOXML fidelity from RoundTrip*12 records
    public bool RecoverMissingCurrentUser { get; init; } = true;  // scan for the last UserEditAtom when Current User is unusable
    public LegacyAnimationMode LegacyAnimation { get; init; } = LegacyAnimationMode.PreferExtendedTiming;
    public PowerPoint95Handling PowerPoint95 { get; init; } = PowerPoint95Handling.Reject; // ReadBestEffort is P3
    public bool ReportConversion { get; init; } = true;           // fill Presentation.LoadReport
}

public enum LegacyAnimationMode { PreferExtendedTiming, LegacyOnly, Ignore }
public enum PowerPoint95Handling { Reject, ReadBestEffort }

/// Save settings for DocumentFormat.Ppt, .Pps and .Pot. Shared settings (diagnostics, time provider,
/// layout services, security) are composed as in 01 §7.
public sealed record PptSaveOptions
{
    public Guid RootStorageClassId { get; init; } = PptClassIds.Presentation;  // root storage CLSID
    public bool WriteRoundTripRecords { get; init; } = true;   // theme, layouts, color map, text styles, timing XML
    public bool WriteLegacyAnimation { get; init; } = true;    // AnimationInfoAtom approximations for PowerPoint 97
    public bool CompressMetafiles { get; init; } = true;       // DEFLATE metafile blips
    public bool CompressEmbeddedStorages { get; init; } = true; // compressed ExOleObjStg and VBA storage
    public bool WriteThumbnail { get; init; } = true;          // PIDSI_THUMBNAIL when a thumbnail service is present
    public bool EmbedFonts { get; init; } = false;             // FontEmbedDataBlob for embeddable fonts
    public ConversionLossPolicy LossPolicy { get; init; } = ConversionLossPolicy.ApproximateAndReport;
    public IMediaLinkHandler? MediaLinks { get; init; }        // decides how embedded video/audio become links
    public bool PreserveDowngradedOoxml { get; init; } = false; // Enhancement: private tag with lossless OOXML copies
    public ConversionReportCollector? ReportCollector { get; init; } // receives the save-side ConversionReport
}

public sealed class ConversionReportCollector { public ConversionReport? Report { get; } }

public static class PptClassIds
{
    public static readonly Guid Presentation = new("64818D10-4F9B-11CF-86EA-00AA00B929E8");
}

public enum ConversionLossPolicy { ApproximateAndReport, DropAndReport, Fail }

/// Structured lossy-conversion report, shared by PPT (this chapter) and ODP (chapter 23).
public sealed class ConversionReport
{
    public DocumentFormat SourceFormat { get; }
    public DocumentFormat TargetFormat { get; }
    public IReadOnlyList<ConversionLoss> Losses { get; }
    public int Count(ConversionLossKind kind);
    public string ToJson();                                    // schema "conversion-report"
}

public sealed record ConversionLoss(
    string Code,                 // PS22xx or PS23xx
    ConversionLossKind Kind,     // Dropped, Approximated, Flattened, Rasterized, Linked, Clamped
    LossSeverity Severity,       // Info, Minor, Major, DataLoss
    string Feature,              // stable feature key, for example "effect.glow", "smartArt", "media.video"
    ElementRef? Target,          // first affected element
    int Occurrences,
    string Action);              // what was written instead

public interface IMediaLinkHandler
{
    /// Returns the link target to write for an embedded media blob, or null to keep only the poster frame.
    string? GetLinkTarget(MediaAsset media);
}

// Entry points (01 §5): Presentation.Load detects PPT; presentation.Save(path) maps .ppt/.pps/.pot.
// presentation.LoadReport is a ConversionReport (source PPT, target model) when ReportConversion is set.
// PptConversion.Preview(presentation, DocumentFormat.Ppt) returns the report a save would produce without writing.
```

| ID | Requirement | Pri | MS | Verify |
|---|---|---|---|---|
| IR-PPT-001 | `PptLoadOptions` and `PptSaveOptions` MUST be sealed records with the members and defaults of section 3.3, validated on construction (01 §7). `LoadOptions.Ppt` MUST carry the load options. | P0 | M5 | U, A |
| IR-PPT-002 | `ConversionReport` and `ConversionLoss` MUST be public immutable types shared by the PPT and ODP readers and writers, serializable to JSON with a published schema. | P0 | M5 | U, A |
| IR-PPT-003 | `PptConversion.Preview(presentation, format)` MUST return the report a save to `format` would produce, without writing output and without mutating the presentation. | P1 | M5 | U |
| IR-PPT-004 | `Presentation.LoadReport` MUST expose the load-side `ConversionReport` (records not mappable to the model, approximations applied) when `ReportConversion` is set, and an empty report otherwise. | P1 | M5 | U |
| IR-PPT-005 | The PPT reader and writer MUST implement `IPresentationReader` and `IPresentationWriter` (01 §5) and register in the format table for `DocumentFormat.Ppt`, `Pps` and `Pot` without reflection. | P0 | M5 | U |

## 4. Functional requirements

### 4.1 Stream set and container

| ID | Requirement | Pri | MS | Verify |
|---|---|---|---|---|
| FR-PPT-001 | The reader MUST accept a compound file whose root storage contains a `PowerPoint Document` stream, and MUST report `DocumentFormat.Ppt`, `Pps` or `Pot` from the file extension when loading from a path and `Ppt` when loading from a stream. | P0 | M5 | U |
| FR-PPT-002 | The reader MUST parse the `Current User` stream as a `CurrentUserAtom`: `size` 0x14, `headerToken` 0xE391C05F (plain) or 0xF3D1C4DF (encrypted), `offsetToCurrentEdit`, `lenUserName` at most 255, `docFinalVersion` 0x03F4, `majorVersion` 3, `minorVersion` 0, `relVersion` 8 or 9, the ANSI user name and the optional Unicode user name. | P0 | M5 | U |
| FR-PPT-003 | The reader MUST tolerate absent optional streams (`Pictures`, `\005SummaryInformation`, `\005DocumentSummaryInformation`) by producing an empty picture store or empty properties without a warning. | P0 | M5 | U |
| FR-PPT-004 | Streams and storages in the root storage that this chapter does not map (for example `_signatures`, `_xmlsignatures`, `MsoDataStore`, additional property sets) MUST be kept as package-level preserved parts and rewritten unchanged by the PPT writer, except the signatures (`_signatures`, `_xmlsignatures`), for which FR-SEC-172 holds. | P1 | M5 | R |
| FR-PPT-005 | The writer MUST set the root storage CLSID from `PptSaveOptions.RootStorageClassId` (default `{64818D10-4F9B-11CF-86EA-00AA00B929E8}`). | P1 | M5 | U |
| FR-PPT-006 | Items of an `MsoDataStore` storage SHOULD be mapped to custom XML parts of the model ([07](07-document-model.md)) once their structure is confirmed against the current Office specifications (open question 4); until then they MUST be preserved. | P2 | M5 | R |

### 4.2 Record framework

| ID | Requirement | Pri | MS | Verify |
|---|---|---|---|---|
| FR-PPT-010 | The record reader MUST parse `RecordHeader` little-endian (`recVer` low 4 bits, `recInstance` high 12 bits of the first `uint16`, then `recType` `uint16`, `recLen` `uint32`) and treat `recVer` 0xF as a container whose children lie within its `recLen`. | P0 | M5 | U |
| FR-PPT-011 | One span-based record reader MUST serve both [MS-PPT] and [MS-ODRAW] records, with a static record-type table (name, container or atom, expected `recVer`/`recInstance`, parser) generated from the specifications' record type lists; no reflection. | P0 | M5 | U |
| FR-PPT-012 | A record with an unknown `recType`, or a known record in a position the parent does not define, MUST be kept as a preserved payload (header and body bytes) anchored after the previous mapped sibling, reported once per record type as `PS2205` (info). | P0 | M5 | R |
| FR-PPT-013 | A child whose `recLen` exceeds the remaining bytes of its parent MUST be clamped to the parent's end and reported as `PS2204`; an atom shorter than its fixed structure MUST be skipped with `PS2204`. | P0 | M5 | U, F |
| FR-PPT-014 | A record whose `recVer` or `recInstance` differs from the value [MS-PPT] requires MUST still be parsed when its structure is readable, with `PS2206` (info). | P1 | M5 | U |
| FR-PPT-015 | Container nesting deeper than `PptLimits.MaxRecordDepth` (default 64) or more records than `MaxRecordCount` (default 5,000,000) MUST stop parsing with `ResourceLimitExceededException`. | P0 | M5 | U, F |
| FR-PPT-016 | Payload-bearing records (`OfficeArtBlip*`, `SoundDataBlob`, `ExOleObjStg`, `VbaProjectStg`, `FontEmbedDataBlob`, `BinaryTagDataBlob` larger than 64 KiB) MUST be registered as blob-store ranges over the source stream and MUST NOT be copied into memory during load. | P0 | M5 | B |

### 4.3 Current user, user edits and persist directory

| ID | Requirement | Pri | MS | Verify |
|---|---|---|---|---|
| FR-PPT-020 | The reader MUST locate the newest `UserEditAtom` at `CurrentUserAtom.offsetToCurrentEdit` and MUST verify that a record header with `recType` 0x0FF5 starts there. | P0 | M5 | U |
| FR-PPT-021 | The reader MUST follow `offsetLastEdit` to the oldest user edit and build one persist object directory in which, for each persist identifier, the entry from the newest user edit wins. | P0 | M5 | U |
| FR-PPT-022 | The user-edit walk MUST detect cycles (an offset visited twice) and stop after `MaxUserEdits` (default 4096) edits, using the directory built so far and reporting `PS2202`. | P0 | M5 | U, F |
| FR-PPT-023 | Each `PersistDirectoryEntry` (`persistId` 20 bits, `cPersist` 12 bits, `cPersist` offsets) MUST be validated: an offset outside the stream or not at a record header MUST be ignored with `PS2203`. | P0 | M5 | U, F |
| FR-PPT-024 | The document container MUST be resolved through `UserEditAtom.docPersistIdRef` (1 per [MS-PPT]); another value MUST be accepted with `PS2206`. | P0 | M5 | U |
| FR-PPT-025 | The reader MUST record `persistIdSeed`, `lastSlideIdRef` and `lastView`; `lastView` MUST map to the model's last-view setting ([07](07-document-model.md)) through the table in section 5.2. | P1 | M5 | U |
| FR-PPT-026 | When the `Current User` stream is missing or its offset is invalid and `RecoverMissingCurrentUser` is set, the reader MUST scan the `PowerPoint Document` stream for `UserEditAtom` headers (`recType` 0x0FF5, `recLen` 0x1C or 0x20) whose persist directory validates, use the one at the highest offset, and report `PS2201`; otherwise it MUST throw `CorruptDocumentException`. Format detection gives such a file to the PPT reader. | P1 | M5 | U, F |
| FR-PPT-027 | When `headerToken` is 0xF3D1C4DF or the newest `UserEditAtom` carries `encryptSessionPersistIdRef`, the reader MUST hand the document to the RC4 CryptoAPI decryptor of [32](32-security.md) before parsing any persist object other than the encryption session; without a password it MUST throw `EncryptedDocumentException`. | P0 | M5 | U |
| FR-PPT-028 | The number of user edits found MUST be exposed in `LoadReport` and `DeckView` (`ppt.userEdits`); saving MUST always write a single full user edit and report `PS2220` (info) when the source had more than one. | P1 | M5 | U |
| FR-PPT-029 | Records reachable only from superseded directory entries MUST be ignored and MUST NOT be preserved. | P0 | M5 | R |
| FR-PPT-030 | Each persist object's kind MUST be determined from the record type at its offset (`DocumentContainer`, `SlideContainer`, `MainMasterContainer`, `NotesContainer`, `HandoutContainer`, `ExOleObjStg`, `VbaProjectStg`, `ExControlStg`, `CryptSession10Container`); a kind mismatch with the referencing record MUST be reported as `PS2203` and the reference dropped. | P0 | M5 | U |

### 4.4 Document container and environment

| ID | Requirement | Pri | MS | Verify |
|---|---|---|---|---|
| FR-PPT-040 | `DocumentAtom` MUST map `slideSize` and `notesSize` (master units) to slide and notes size, `slideSizeType` to the slide-size type (table in section 5.2), `firstSlideNumber`, `fRightToLeft`, `fSaveWithFonts`, `fOmitTitlePlace` and `fShowComments` to their presentation settings, and keep `serverZoom` as preserved data. | P0 | M5 | U, R |
| FR-PPT-041 | `DocumentTextInfoContainer` MUST map the kinsoku settings, the default `TextCFException` and `TextPFException`, the default ruler, `TextSpecialInfoDefaultAtom` and the default text master style to the presentation default text style ([11](11-text-model.md)). | P0 | M5 | U |
| FR-PPT-042 | `FontCollectionContainer` MUST build the font table from `FontEntityAtom` records (`lfFaceName`, `lfCharSet`, `lfPitchAndFamily`, embedding and substitution flags) used to resolve run typefaces; `FontCollection10Container` entries MUST extend it. | P0 | M5 | U |
| FR-PPT-043 | `FontEmbedDataBlob` records MUST be registered as embedded fonts (regular, bold, italic, bold italic by `recInstance`) in the blob store and decoded only on demand by the embedded-font codecs of [12](12-fonts-text-layout.md); in an encrypted file the ranges are those of the decrypted document container. | P1 | M5 | U |
| FR-PPT-044 | `MasterListWithTextContainer` MUST define the order of main masters and title masters through `MasterPersistAtom` (`persistIdRef`, `masterId`). | P0 | M5 | U |
| FR-PPT-045 | The slide `SlideListWithTextContainer` MUST define slide order and slide IDs through `SlidePersistAtom` (`persistIdRef`, `slideId`, `cTexts`, `fNonOutlineData`) and MUST associate the outline text records that follow each `SlidePersistAtom` with that slide's placeholders. | P0 | M5 | U |
| FR-PPT-046 | The notes `SlideListWithTextContainer` MUST be used to locate notes persist objects; notes MUST attach to slides through `SlideAtom.notesIdRef`, which names the `notesId` of a `NotesPersistAtom` and not a persist object, and `NotesAtom.slideIdRef`, and a mismatch MUST keep the slide's reference and report `PS2208`. | P0 | M5 | U |
| FR-PPT-047 | `ExObjListContainer` MUST index external objects (hyperlinks, embedded and linked OLE objects, controls, movies, sounds, CD audio, MIDI) by `exObjId` for resolution from shapes, and MUST record `exObjIdSeed`. | P0 | M5 | U |
| FR-PPT-048 | `DrawingGroupContainer` MUST map `OfficeArtDggContainer`: `OfficeArtFDGGBlock` (shape ID clusters), the BLIP store (section 4.8), drawing default properties, and preserve split-menu colors and the color MRU. | P0 | M5 | U |
| FR-PPT-049 | `DocInfoListContainer` MUST map `VBAInfoContainer` (section 4.11), `SlideViewInfoContainer`, `NormalViewSetInfo9Container`, `NotesTextViewInfo9Container`, `OutlineViewInfoContainer` and `SorterViewInfoContainer` to view properties, and document programmable tags to presentation tags (section 4.12). | P1 | M5 | U |
| FR-PPT-050 | `DocumentContainer` children without a model equivalent (`SummaryContainer` bookmarks, `DocRoutingSlipAtom`, `HtmlPublishInfo9`, `BroadcastDocInfo9`, `EnvelopeData9`) MUST be preserved for PPT and dropped with `PS0102` for other formats. | P1 | M5 | R |
| FR-PPT-051 | `PrintOptionsAtom` MUST map to the print settings of [07](07-document-model.md) (print what, color mode, hidden slides, scale to fit, frame slides). | P2 | M5 | U |

### 4.5 Slides, masters, layouts, notes and handouts

| ID | Requirement | Pri | MS | Verify |
|---|---|---|---|---|
| FR-PPT-060 | Each `SlideContainer` referenced from the slide list MUST become a slide with `SlideAtom.geom` and `rgPlaceholderTypes` selecting its layout, `masterIdRef` selecting the master or title master, and `slideFlags.fMasterObjects` mapped to "show master shapes". | P0 | M5 | U, R |
| FR-PPT-061 | `slideFlags.fMasterBackground` false MUST map the slide's background shape (`OfficeArtFSP.fBackground`) fill to the slide background; true MUST leave the background inherited. | P0 | M5 | U |
| FR-PPT-062 | `SlideNameAtom` MUST map to the slide name; `SlideShowSlideInfoAtom.fHidden` MUST map to the hidden-slide flag. | P0 | M5 | U |
| FR-PPT-063 | A slide whose `slideFlags.fMasterScheme` is false MUST keep its own `ColorSchemeAtom`: the reader MUST attach the slide to a derived master and layout set whose theme differs only in the eight scheme colors, deduplicated across slides with identical schemes and named "<master name> (<n>)", and report `PS2213` (info). | P1 | M5 | U, V |
| FR-PPT-064 | Each `MainMasterContainer` that is not a content master (requirement FR-PPT-068) MUST become a slide master with its shapes, background, text master styles (section 4.6) and the color scheme from `slideSchemeColorSchemeAtom`. | P0 | M5 | U |
| FR-PPT-065 | Without `RoundTripTheme12Atom`, the reader MUST synthesize the master's theme: colors from the scheme by the mapping table in section 5.2, major and minor fonts from the title and body master styles' level-1 typefaces, and the team-authored default format scheme; the theme name MUST be the master name or "Office Theme". | P0 | M5 | U |
| FR-PPT-066 | A title master (a `SlideContainer` with `geom` `SL_MasterTitle` listed in the master list) MUST become the title-slide layout (`title`) of the master it references, keeping its non-placeholder shapes as layout shapes and its placeholders as layout placeholders. | P0 | M5 | U, V |
| FR-PPT-067 | Without round-trip layouts, the reader MUST synthesize one layout per master and distinct (`SlideLayoutType`, placeholder-type set) used by its slides, typed and named from the table in section 5.2, with placeholder bounds derived from the master's placeholders by the team-authored AutoLayout geometry rules (published nowhere; verified against PowerPoint conversions), and report `PS2213` (info). | P0 | M5 | U, V |
| FR-PPT-068 | A `MainMasterContainer` carrying `RoundTripOriginalMainMasterId12Atom` (a content master written by PowerPoint 2007 or later) MUST become a layout of the master with that original ID, built from its `RoundTripContentMasterInfo12Atom` layout XML when valid (section 4.13), and slides referencing the content master MUST use that layout. A shape of the layout stands in the content master in front of as many repeated placeholders as in the layout; the reader restores its place from that. | P0 | M5 | U, R |
| FR-PPT-069 | `PlaceholderAtom.placementId` MUST map to placeholder type and orientation by the table in section 5.2, and `size` (full, half, quarter) to the placeholder size. | P0 | M5 | U |
| FR-PPT-070 | Slide placeholders MUST link to layout placeholders by (type, ordinal) so the placeholder chain of [07](07-document-model.md) resolves; when `RoundTripHFPlaceholder12Atom` or `RoundTripNewPlaceholderId12Atom` is present and valid its original placeholder index MUST be used. | P0 | M5 | U |
| FR-PPT-071 | Each `NotesContainer` MUST become a notes slide with its slide-image and body placeholders, `NotesAtom` flags mapped like slide flags, and its text from the notes slide list or client text boxes. | P0 | M5 | U |
| FR-PPT-072 | The notes container referenced by `DocumentAtom.notesMasterPersistIdRef` MUST become the notes master, with the `Tx_TYPE_NOTES` master style as its body style. | P0 | M5 | U |
| FR-PPT-073 | The handout container referenced by `DocumentAtom.handoutMasterPersistIdRef` MUST become the handout master with its placeholders and decorative shapes. | P1 | M5 | U |
| FR-PPT-074 | Slide IDs MUST be kept (`slideId` 256 or greater); master and layout IDs MUST be allocated deterministically from `masterId` values within the OOXML master-ID range; duplicate slide IDs MUST be renumbered after the first with `PS2208`. | P0 | M5 | U |
| FR-PPT-075 | `RoundTripSlideSyncInfo12` and other slide-level records without a model equivalent MUST be preserved for PPT. | P2 | M5 | R |

### 4.6 Text

| ID | Requirement | Pri | MS | Verify |
|---|---|---|---|---|
| FR-PPT-090 | Shape text MUST be read from the `OfficeArtClientTextbox` text records, or, when it holds an `OutlineTextRefAtom`, from the indexed text block of the owning slide's `SlideListWithTextContainer` entry; an index out of range MUST leave the shape without text and report `PS2223`. | P0 | M5 | U |
| FR-PPT-091 | `TextHeaderAtom.textType` MUST select the text master style (section 5.3) and, for placeholders, confirm the placeholder role; a conflict between text type and `PlaceholderAtom` MUST keep the placeholder type. | P0 | M5 | U |
| FR-PPT-092 | `TextCharsAtom` MUST be decoded as UTF-16LE and `TextBytesAtom` as one UTF-16 code unit per byte with a zero high byte; an unpaired surrogate, which model text cannot hold, MUST be replaced with one U+FFFD so that positions stay, and reported with `PS2226`. | P0 | M5 | U |
| FR-PPT-093 | U+000D MUST end a paragraph, U+000B MUST become a line break, U+0009 a tab; the character at each meta-character atom position MUST be replaced by the field of section 4.6 rows FR-PPT-104..106. | P0 | M5 | U |
| FR-PPT-094 | `StyleTextPropAtom` MUST be parsed with the text length of the preceding text atom: `rgTextPFRun` (`count`, `indentLevel`, `TextPFException`) then `rgTextCFRun` (`count`, `TextCFException`), whose counts cover the text plus one terminating character. | P0 | M5 | U |
| FR-PPT-095 | When run counts do not cover the text exactly, the reader MUST extend the last run or truncate runs at the text end and report `PS2207`. | P0 | M5 | U, F |
| FR-PPT-096 | Paragraph `indentLevel` 0–4 MUST map to paragraph levels 1–5. | P0 | M5 | U |
| FR-PPT-097 | `TextPFException` MUST map, for each field present in its mask: bullet flags, `bulletChar`, `bulletFontRef`, `bulletSize` (positive: percent of text size 25–400; negative: absolute points), `bulletColor`, `textAlignment`, `lineSpacing`, `spaceBefore`, `spaceAfter` (non-negative: percent of line; negative: master units), `leftMargin` and `indent` (as `marL` = leftMargin and `indent` = indent minus leftMargin), `defaultTabSize`, `tabStops`, `fontAlign`, `wrapFlags` and `textDirection`, using the tables in section 5.3. | P0 | M5 | U, R |
| FR-PPT-098 | Picture bullets and auto-numbering from `StyleTextProp9Atom` (`bulletBlipRef` into `BlipCollection9Container`, `fBulletHasAutoNumber`, `bulletAutoNumberScheme`, `startNum`) MUST map to picture and auto-number bullets (scheme table in section 5.3). | P1 | M5 | U |
| FR-PPT-099 | `TextCFException` MUST map, for each field present in its mask: bold, italic, underline, shadow, `fehint`, kumimoji, `fontRef` (Latin), `oldEAFontRef` and `newEAFontRef` (East Asian), `ansiFontRef`, `symbolFontRef` (symbol), `csFontRef` (complex script; this and `newEAFontRef` count in the `FontCollection10Container` of the `___PPT10` document tag, not in the main collection), `fontSize` (points), `color` (`ColorIndexStruct`: index 0xFE is sRGB, 0x00–0x07 scheme slots) and `position` (superscript and subscript percent). | P0 | M5 | U, R |
| FR-PPT-100 | The `emboss` character flag has no model equivalent: it MUST be kept as a PPT preserved attribute of the run and reported as feature `text.emboss` in the load report. | P2 | M5 | U |
| FR-PPT-101 | `MasterTextPropAtom` runs MUST supply paragraph indent levels for text that has no `rgTextPFRun` levels of its own. | P1 | M5 | U |
| FR-PPT-102 | `TextRulerAtom` MUST map `defaultTabSize`, tab stops and `leftMargin1`–`leftMargin5`/`indent1`–`indent5` to the shape's level 1–5 list-style margins and indents; `DefaultRulerAtom` MUST map to the presentation defaults. | P0 | M5 | U |
| FR-PPT-103 | `TextSpecialInfoAtom` runs MUST map `lang` and `altLang` LCIDs to BCP 47 tags with an in-house [MS-LCID] table (no OS or ICU lookup), spelling-error flags to the run error flag, and keep bidi, smart-tag and PP10 run-ID data as preserved payloads; `TextSpecialInfoDefaultAtom` MUST map to the defaults. | P0 | M5 | U |
| FR-PPT-104 | `SlideNumberMCAtom` MUST become a slide-number field; `DateTimeMCAtom` MUST become a date-time field whose format index 0–12 maps to field types `datetime1`–`datetime13` and 13 to `datetimeFigureOut` (measured with PowerPoint 16.0 build 20625); `GenericDateMCAtom` MUST take its format from the governing `HeadersFootersAtom.formatId`. | P0 | M5 | U |
| FR-PPT-105 | `HeaderMCAtom` and `FooterMCAtom` MUST make the containing placeholder show the header or footer text of the governing headers-and-footers settings (section 4.12). | P1 | M5 | U |
| FR-PPT-106 | `RTFDateTimeMCAtom` (custom date format string) MUST map to a date-time field with the nearest predefined format and keep the format string as preserved data, reported as feature `field.customDateFormat` (approximated). | P2 | M5 | U |
| FR-PPT-107 | `TextInteractiveInfoAtom` ranges paired with `InteractiveInfoInstance` records in the text box MUST become run hyperlinks for mouse click (`recInstance` 0) and mouse over (`recInstance` 1) over the covered character range. | P0 | M5 | U |
| FR-PPT-108 | `TextBookmarkAtom` records MUST be preserved for PPT. | P2 | M5 | R |
| FR-PPT-109 | `StyleTextProp10Atom`, `StyleTextProp11Atom` and the `OutlineTextProps9`/`10`/`11` document tag extensions MUST be applied to the outline text they reference by slide and text index, mapping defined fields and preserving the rest. | P1 | M5 | U |
| FR-PPT-110 | `TextMasterStyleAtom` records MUST map by `recInstance` (text type) and level (1–5) to master title, body and other styles, the notes master body style and the layout placeholder list styles for `CENTERBODY`, `CENTERTITLE`, `HALFBODY` and `QUARTERBODY` (section 5.3); `TextMasterStyle9Atom` and `TextMasterStyle10Atom` MUST extend them. A shape that is no placeholder MUST declare the differences between the master style of its text type and the presentation default, because the model gives such shapes only the default; the direct formatting of the date, footer and slide-number placeholders of a master MUST move to level 1 of their list style so that layouts and slides inherit it (both as PowerPoint 16.0 build 20625 does). | P0 | M5 | U, R |
| FR-PPT-111 | A shape with a client text box and zero-length text MUST get an empty text body carrying the properties of the terminating run. | P0 | M5 | U |
| FR-PPT-112 | `KinsokuContainer` MUST map to the presentation East Asian line-break settings (level, leading and following characters). Level 0 of the container is the standard level. | P2 | M5 | U |
| FR-PPT-113 | `FontEntityAtom` charset and pitch-and-family values MUST be carried on the mapped typefaces as font-selection hints for [12](12-fonts-text-layout.md). | P1 | M5 | U |

### 4.7 Office Drawing

| ID | Requirement | Pri | MS | Verify |
|---|---|---|---|---|
| FR-PPT-130 | Each slide, master, notes and handout `DrawingContainer` MUST map its `OfficeArtDgContainer`: `OfficeArtFDG` (`csp`, `spidCur`), the patriarch group, the background shape and the solver container; deleted shapes (`fDeleted`) MUST be dropped. | P0 | M5 | U |
| FR-PPT-131 | `OfficeArtFSP.spid` MUST become the shape ID; duplicates within a slide are repaired by [09](09-shapes-geometry.md) (`PS0902`). | P0 | M5 | U |
| FR-PPT-132 | A group (`OfficeArtSpgrContainer`) MUST map `OfficeArtFSPGR` to the child coordinate space and each child's `OfficeArtChildAnchor` to its transform in that space. | P0 | M5 | U, V |
| FR-PPT-133 | `OfficeArtClientAnchor` MUST be read as `SmallRectStruct` (four `int16`) when `recLen` is 8 and as `RectStruct` (four `int32`) when 16, in master units, giving offset and extent. | P0 | M5 | U |
| FR-PPT-134 | `fFlipH` and `fFlipV` MUST map to flips; the Transform `rotation` property (16.16 fixed degrees) MUST map to rotation; for rotations in [45°, 135°) or [225°, 315°) the anchor MUST be interpreted with width and height swapped about its center, as [MS-ODRAW] defines for rotated anchors. With exactly one flip the stored rotation runs counterclockwise and MUST be negated. PowerPoint rounds each edge of an anchor to EMU and takes the extent as their difference. | P0 | M5 | U, V |
| FR-PPT-135 | `OfficeArtFSP.recInstance` (`MSOSPT`) MUST select the preset geometry, text warp or special kind through the table of section 5.4; `msosptNotPrimitive` MUST use custom geometry (section 6.4). | P0 | M5 | U |
| FR-PPT-136 | Shapes with `fConnector`, and `MSOSPT` 20 without text, MUST become connector shapes; types 32–40 without the flag MUST stay shapes, as PowerPoint reads them; `OfficeArtFConnectorRule` entries MUST map start and end shape IDs and connection-site indexes; arc and callout rules MUST be preserved. | P0 | M5 | U |
| FR-PPT-137 | The primary, secondary and tertiary `OfficeArtFOPT` tables MUST be merged in that order; a property ID in more than one table MUST take the later value, and a Boolean group MUST be merged bit by bit, each table stating the bits with their `fUse` bit; a property ID that appears twice in one table MUST take the later value and report `PS2206`. | P0 | M5 | U |
| FR-PPT-138 | Boolean property groups MUST apply a value bit only when its `fUse` bit is set. | P0 | M5 | U |
| FR-PPT-139 | For shapes that do not inherit from a placeholder, the reader MUST declare fill, line and shadow values wherever the [MS-ODRAW] default (after the drawing group's default `OfficeArtFOPT`) differs from the model default, so the shape renders as in PowerPoint. PowerPoint does not apply the default `OfficeArtFOPT` of the drawing group to shapes, so the reader MUST NOT either; it is preserved. A line without a stored join is round for `msosptNotPrimitive`, for the types whose outline has curves or that are open brackets, and for WordArt, and mitered for the others; `msosptPictureFrame` has no fill or line of its own, and lines, connectors, arcs and brackets have no fill. | P0 | M5 | U, V |
| FR-PPT-140 | Placeholder shapes MUST declare only the properties present in their own property tables; everything else MUST stay inherited through the placeholder chain. | P0 | M5 | U, R |
| FR-PPT-141 | Fill Style properties MUST map to fills by the algorithm of section 6.3. | P0 | M5 | U, V |
| FR-PPT-142 | Line Style properties MUST map to lines: `lineColor`, `lineOpacity`, `lineWidth`, `lineDashing`, `lineStyle` (compound), arrowhead types, widths and lengths, `lineJoinStyle`, `lineEndCapStyle`, `lineMiterLimit`, line fill from `lineFillBlip`, and the line booleans (`fLine`, `fInsetPen`), using the tables in section 5.5. Arrowhead values 6 and 7 mean none. A pattern line whose bitmap matches no preset becomes a solid line of `lineColor`. | P0 | M5 | U, V |
| FR-PPT-143 | Shadow Style properties MUST map `shadowType` offset shadows to outer shadows (distance and direction from `shadowOffsetX`/`Y`, color, opacity); types 1 to 5 MUST be approximated as outer shadows with the scale and skew of the Perspective properties, types from 6 on have none, and reported as feature `shadow.legacyType`. | P1 | M5 | U, V |
| FR-PPT-144 | 3D Object and 3D Style properties MUST map extrusion depth, extrusion color, rotation and lighting to the nearest 3D settings of [10](10-fill-line-effects-3d.md), keep the original property values as preserved PPT data, and report feature `effect.legacy3d`. As in the conversion of PowerPoint, the camera follows the viewpoint only where both coordinates are 0 or ±1250000 and is `legacyObliqueTopLeft` otherwise, and without its own color the extrusion takes the fill color, or the line color of a shape without a fill. | P2 | M5 | U, V |
| FR-PPT-145 | Text properties MUST map `dxTextLeft`/`dyTextTop`/`dxTextRight`/`dyTextBottom` to insets, `anchorText` to anchor and centering, `WrapText` to wrapping, `txflTextFlow` and `cdirFont` to text direction and rotation, and `fFitShapeToText` and `fAutoTextMargin` to autofit and margins (tables in section 5.5). A shape without `OfficeArtClientTextbox` MUST have no text body, except WordArt. | P0 | M5 | U |
| FR-PPT-146 | WordArt shapes (`MSOSPT` 136–175 with Geometry Text properties) MUST become text shapes with the text from `gtextUNICODE`, font from `gtextFont`, size, alignment, spacing and style booleans, and the text warp from the table in section 5.4. The fill, line and shadow of the shape are those of the letters. An absent `gtextSize` is 36 pt; `gtextAlign` 3 is right, 4 and 5 are distributed, 2 (left) stays undeclared and the others are centered; `gtextSpacing` f is (f − 1) × size, half of that for f below 1; `gtextFKern` sets a kerning limit of 0.1 pt; a carriage return ends a paragraph and a vertical tab a line. Types 24–31 get no warp. | P1 | M5 | U, V |
| FR-PPT-147 | Group Shape properties `wzName` and `wzDescription` MUST map to shape name and alternative text, and `fHidden` to the hidden flag; `pihlShape` and the remaining group properties MUST be preserved. | P0 | M5 | U |
| FR-PPT-148 | Protection booleans (`fLockRotation`, `fLockAspectRatio`, `fLockPosition`, `fLockAgainstSelect`, `fLockCropping`, `fLockVertices`, `fLockText`, `fLockAdjustHandles`, `fLockAgainstGrouping`) MUST map to the shape locks. The locks against changing arrowheads and the shape type have no bit in the format and are dropped. | P1 | M5 | U |
| FR-PPT-149 | `OfficeArtClientData` children MUST be mapped: `PlaceholderAtom` (section 4.5), `RecolorInfoAtom` (FR-PPT-178), `ExObjRefAtom` (section 4.11), `AnimationInfoContainer` (section 4.10), `InteractiveInfoInstance` (section 4.9), `ShapeFlagsAtom`, `ShapeFlags10Atom`, the round-trip shape atoms (section 4.13) and shape programmable tags; unmapped children MUST be preserved. | P0 | M5 | U, R |
| FR-PPT-150 | `msosptPictureFrame` shapes with a `pib` MUST become pictures; shapes with `fOleShape` MUST become OLE object frames whose `pib` is the preview image. | P0 | M5 | U |
| FR-PPT-151 | Action-button shapes (`MSOSPT` 189–200) MUST map to the corresponding action-button presets with their interactive actions. | P1 | M5 | U |
| FR-PPT-152 | `msosptHostControl` shapes referencing an `ExControlContainer` MUST become ActiveX control frames ([15](15-media-ole-ink-zoom.md)); `msosptTextBox` shapes MUST become text boxes. | P1 | M5 | U |
| FR-PPT-153 | A shape with `fHaveMaster` MUST resolve `hspMaster` to the master shape it inherits from; when that shape is a master placeholder, the link MUST become the placeholder relationship. | P1 | M5 | U |
| FR-PPT-154 | Property IDs that this chapter does not map MUST be kept as preserved PPT data on the shape (raw `OfficeArtFOPT` entries with complex data) and rewritten by the PPT writer. | P0 | M5 | R |
| FR-PPT-155 | Complex array properties (`IMsoArray`: `nElems`, `nElemsAlloc`, `cbElem`, where `cbElem` 0xFFF0 means 4-byte elements of two `int16`) MUST be validated against the complex data size; an inconsistent array MUST be ignored with `PS2204`. The data MAY be 6 bytes longer than the property states: PowerPoint leaves the header of the array out of the length of the vertices and segments of freeforms. | P0 | M5 | U, F |
| FR-PPT-156 | Groups that carry the Diagram property set (PowerPoint 2002 diagram and organization-chart objects) MUST map to group shapes with the diagram properties preserved, reported as feature `diagram.legacy`. | P2 | M5 | U |
| FR-PPT-157 | Ink annotations stored as Office Drawing ink shapes SHOULD map to the ink model of [15](15-media-ole-ink-zoom.md) when their data is recognized and MUST otherwise be kept as pictures from their preview with the ink data preserved. | P3 | M7 | U |

### 4.8 Pictures and the BLIP store

| ID | Requirement | Pri | MS | Verify |
|---|---|---|---|---|
| FR-PPT-170 | The BLIP store (`OfficeArtBStoreContainer`) MUST map each `OfficeArtFBSE` (`btWin32`, `btMacOS`, `rgbUid`, `tag`, `size`, `cRef`, `foDelay`, name) to an image-collection entry addressed by its 1-based index from `pib`, `fillBlip`, `lineFillBlip` and bullet references. | P0 | M5 | U |
| FR-PPT-171 | A blip MUST be taken from the FBSE when embedded, and otherwise from the `Pictures` stream at `foDelay`, verifying the blip record header there. | P0 | M5 | U |
| FR-PPT-172 | Blip records MUST be recognized by record type (EMF, WMF, PICT, JPEG RGB and CMYK, PNG, DIB, TIFF) with one or two UIDs according to `recInstance` as [MS-ODRAW] defines. | P0 | M5 | U |
| FR-PPT-173 | Metafile blips MUST be parsed with `OfficeArtMetafileHeader` (`cbSize`, `rcBounds`, `ptSize`, `cbSave`, `compression` 0x00 DEFLATE or 0xFE none) and decompressed with ZLIB only when the image bytes are requested; a decompressed size different from `cbSize` MUST report `PS2210` and keep the bytes produced. | P0 | M5 | U |
| FR-PPT-174 | DIB blips MUST be exposed as BMP images by synthesizing the 14-byte file header; JPEG, PNG and TIFF blips MUST be exposed unchanged. | P0 | M5 | U |
| FR-PPT-175 | PICT blips MUST be kept unchanged with their metafile header, rendered from the shape's preview when one exists, and reported as `PS2219`. A save to another format SHOULD write the picture without that header, which other programs do not expect. | P2 | M5 | U |
| FR-PPT-176 | Identical blips MUST share one blob (SHA-256); `cRef` MUST be recomputed on write rather than read into the model. | P0 | M5 | U |
| FR-PPT-177 | A reference to a missing or unreadable blip MUST produce an empty picture placeholder and `PS2209`; it MUST NOT abort loading. | P0 | M5 | U, F |
| FR-PPT-178 | Blip properties MUST map `cropFromTop`/`Bottom`/`Left`/`Right` (16.16 fractions) to the source rectangle, `pictureContrast` and `pictureBrightness` to brightness and contrast, gray and bi-level flags to grayscale and bi-level, `pictureTransparent` to a color-to-transparent change, and recolor data (`RecolorInfoAtom`, `pictureFillCrMod`, `pictureLineCrMod`) to the nearest recolor effect with the original preserved (algorithms in section 6.5). | P1 | M5 | U, V |
| FR-PPT-179 | Linked pictures (`pibName` with a file or URL blip flag) MUST become linked images whose target is resolved only through `IResourceResolver` when needed ([05](05-diagnostics-limits-resources.md)). | P1 | M5 | U |
| FR-PPT-180 | The `PIDSI_THUMBNAIL` property (clipboard formats CF_METAFILEPICT, CF_ENHMETAFILE and CF_JPEG of [MS-OSHARED], and CF_DIB) MUST map to the presentation thumbnail with the clipboard header removed. | P2 | M5 | U |

### 4.9 Hyperlinks and actions

| ID | Requirement | Pri | MS | Verify |
|---|---|---|---|---|
| FR-PPT-190 | Each `InteractiveInfoInstance` on a shape MUST map to the shape's click action (`recInstance` 0) or mouse-over action (`recInstance` 1) from `InteractiveInfoAtom.action`, `jump` and `hyperlinkType`, producing the hyperlink targets and `ppaction://` actions of the table in section 5.6. | P0 | M5 | U, R |
| FR-PPT-191 | `ExHyperlinkContainer` MUST be resolved through `exHyperlinkIdRef`: `friendlyNameAtom` to the display text, the `ScreenTipAtom` of the matching `ExHyperlink9Container` to the tooltip (the friendly name is not a tooltip: PowerPoint shows none for it), `targetAtom` to the URI or file, `locationAtom` to the in-document location; `ExHyperlinkFlagsAtom` and `ExHyperlink9Container` fields MUST be mapped where defined and preserved otherwise. | P0 | M5 | U |
| FR-PPT-192 | A location of the form `<slideId>,<slideIndex>,<title>` MUST become an internal link to the slide with that ID, falling back to the index when the ID is unknown and reporting `PS2223` when neither resolves. | P0 | M5 | U |
| FR-PPT-193 | Macro actions MUST map `macroNameAtom` to a macro hyperlink (`ppaction://macro?name=`), which [33](33-vba.md) validates against the VBA project. | P1 | M5 | U |
| FR-PPT-194 | Run-program, OLE-verb (`oleVerb`), media and custom-show actions (with `fCustomShowReturn`) MUST map to their `ppaction://` forms; run-program targets MUST be recorded for the risk reports of [33](33-vba.md) and chapter 40 and are never executed. | P1 | M5 | U |
| FR-PPT-195 | `soundIdRef`, `fStopSound`, `fAnimated` and `fVisited` MUST map to the hyperlink sound, end-sound and highlight-click. `fVisited` has no counterpart in PresentationML, and PowerPoint drops it when it converts a file, so it is read and not mapped. | P1 | M5 | U |
| FR-PPT-196 | Jumps to another presentation (`LT_OtherPresentation`) and other files (`LT_OtherFile`) MUST map to `ppaction://hlinkpres` (with slide index and title) and `ppaction://hlinkfile` with the target from the external hyperlink. | P1 | M5 | U |

### 4.10 Animation and transitions

| ID | Requirement | Pri | MS | Verify |
|---|---|---|---|---|
| FR-PPT-200 | `ExtTimeNodeContainer` trees from `PP10SlideBinaryTagExtension` MUST map to the timing tree of [20](20-animation-transitions.md): time nodes (type, restart, fill, duration, sync), property lists (preset ID, class, subtype, node type, group ID, master relation), begin, end, next and previous conditions (trigger object, event, delay), iterate and sequence data, modifiers (acceleration, deceleration, auto-reverse, repeat, speed), behaviors (animate, color, effect, motion, rotation, scale, set, command), client visual elements (shape, text range, paragraph build), sub-effects and media nodes. Three details follow the files of PowerPoint, because the text of [MS-PPT] does not settle them: the record instance of a condition is 1 for begin, 2 for end, 3 for next, 4 for previous and 5 for the end synchronization; modifier and iteration values are floating-point numbers; the relation to the master node is 0 for the same click, 1 for the last click and 2 for the next click. Conditions name time nodes by their place in the order of the records, in which sub-effects do not count. | P1 | M5 | U, R |
| FR-PPT-201 | `BuildListContainer` children (`ParaBuildContainer`, `ChartBuildContainer`, `DiagramBuildContainer`) MUST map to the build list (paragraph, graphic, chart and diagram builds). | P1 | M5 | U |
| FR-PPT-202 | Legacy `AnimationInfoAtom` records (`dimColor`, flags, `soundIdRef`, `delayTime`, `orderID`, `slideCount`, `animBuildType`, `animEffect`, `animEffectDirection`, `animAfterEffect`, `textBuildSubEffect`, `oleVerb`) MUST be converted to a main-sequence timing tree by the team-authored table of section 6.7 when no valid extended timing exists for the slide. | P1 | M5 | U |
| FR-PPT-203 | With `LegacyAnimationMode.PreferExtendedTiming`, the reader MUST prefer the `RoundTripAnimationAtom12Atom` timing XML when `RoundTripAnimationHashAtom12Atom` matches the hash [MS-PPT] defines over the binary animation records, then the PP10 timing when its `HashCodeAtom` matches or is missing, then the legacy records; media shapes without an `AnimationInfoAtom` count in the hash of PowerPoint with an atom of zeros, so a hash with or without them matches; the shape numbers in the timing XML are the low ten bits of those in the drawing; `LegacyOnly` and `Ignore` MUST behave as named. | P1 | M5 | U |
| FR-PPT-204 | An extended timing tree that fails validation (unknown node types, dangling targets, depth beyond limits) MUST be discarded for that slide in favour of the legacy records, reporting `PS2215`. | P1 | M5 | U, F |
| FR-PPT-205 | `SlideShowSlideInfoAtom` MUST map `effectType` and `effectDirection` to the transition kind and options (table in section 5.7), `speed` to transition speed, `slideTime` with `fAutoAdvance` to the advance-after time, `fManualAdvance` to advance on click, and `soundIdRef` with `fSound`, `fLoopSound` and `fStopSound` to the transition sound. | P1 | M5 | U, R |
| FR-PPT-206 | Transition data that later PowerPoint versions store in programmable binary tags or round-trip records MUST be read where [MS-PPT] defines it and MUST take precedence over the legacy effect. The revision of 2024-04-16 defines no such place: PowerPoint 16 stores newer transitions as a smooth fade and reads them back as one, so nothing is read besides `SlideShowSlideInfoAtom`. | P2 | M5 | U |
| FR-PPT-207 | An unknown `effectType` MUST produce no transition, keep the raw atom for PPT re-save and report `PS2206`. | P1 | M5 | U |
| FR-PPT-208 | Timing and transitions on masters and layouts MUST map like those of slides. The records of a layout repeat the transition of its master, which gives the layout none of its own. | P2 | M5 | U |

### 4.11 Media, OLE objects, controls and VBA

| ID | Requirement | Pri | MS | Verify |
|---|---|---|---|---|
| FR-PPT-230 | `SoundCollectionContainer` entries (`SoundContainer`: name, extension, sound ID and `SoundDataBlob`) MUST become audio blobs addressable by sound ID. | P1 | M5 | U |
| FR-PPT-231 | `ExWAVAudioEmbeddedContainer` (with `ExMediaAtom` and `ExWAVAudioEmbeddedAtom`) MUST become an embedded audio frame referencing its sound blob; `ExWAVAudioLinkContainer` and `ExMIDIAudioContainer` MUST become linked audio frames. | P1 | M5 | U |
| FR-PPT-232 | `ExCDAudioContainer` MUST become a CD-audio frame with start and end track and time. | P2 | M5 | U |
| FR-PPT-233 | `ExAviMovieContainer` and `ExMCIMovieContainer` MUST become linked video frames with the link path from the video container and the poster image from the shape's `pib`; `ExMediaAtom` flags `fLoop`, `fRewind` and `fNarration` MUST map to playback settings. As in the conversion of PowerPoint 16.0, media on a slide without a timing whose shape has a click action for media start when clicked with 80 % volume; on a slide with a timing the timing decides. `fNarration` maps for sounds only; on a movie, for which PPTX has no such flag, the `ExMediaAtom` MUST be preserved. | P1 | M5 | U |
| FR-PPT-234 | `ExOleEmbedContainer` MUST become an embedded OLE object frame with `ExOleObjAtom` (`drawAspect`, `type`, `exObjId`, `subType`, `persistIdRef`), `menuNameAtom`, `progIdAtom`, `clipboardNameAtom` and the preview metafile; `drawAspect` DVASPECT_ICON MUST set "display as icon". | P1 | M5 | U |
| FR-PPT-235 | `ExOleObjStg` MUST be registered as a blob of compound-file bytes: `recInstance` 0 as stored, `recInstance` 1 as a `uint32` decompressed size followed by a ZLIB stream decompressed on demand; the embedded storage is interpreted by [15](15-media-ole-ink-zoom.md). A stream that ends with a sync flush (`00 00 FF FF`) and has neither a last block nor a checksum is complete when it gives the declared size, because PowerPoint 16.0 writes every compressed storage so. | P1 | M5 | U |
| FR-PPT-236 | `ExOleLinkContainer` MUST become a linked OLE object with its link path, which is in the moniker of the `\1Ole` stream of its storage ([MS-OLEDS]), and its update mode. | P2 | M5 | U |
| FR-PPT-237 | `ExControlContainer` and its `ExControlStg` MUST become an ActiveX control frame with the persisted control storage ([15](15-media-ole-ink-zoom.md)). | P2 | M5 | U |
| FR-PPT-238 | `ExOleObjAtom.subType` MUST be recorded as the OLE object kind hint (Excel worksheet or chart, Word document, MS Graph, Equation, WordArt, organization chart, PowerPoint presentation or slide, Visio, media player, and others) for `DeckView` and conversion decisions. | P2 | M5 | U |
| FR-PPT-239 | `VBAInfoContainer` (`VBAInfoAtom`: `persistIdRef`, `fHasMacros`, `version`) MUST locate the `VbaProjectStg` persist object, decompress it on demand like `ExOleObjStg`, and hand the VBA storage to [33](33-vba.md) as the presentation's VBA project source. | P1 | M5 | U |
| FR-PPT-240 | Embedded MS Graph, Excel chart and Equation Editor objects MUST stay OLE objects with their previews; conversion to charts or math is P3 (open question 6). | P1 | M5 | U |

### 4.12 Headers and footers, comments, shows, settings, tags and properties

| ID | Requirement | Pri | MS | Verify |
|---|---|---|---|---|
| FR-PPT-250 | `HeadersFootersContainer` records (document level `recInstance` 3 for slides and 4 for notes and handouts, and per-slide overrides) MUST map `HeadersFootersAtom` (`formatId`, `fHasDate`, `fHasTodayDate`, `fHasUserDate`, `fHasSlideNumber`, `fHasHeader`, `fHasFooter`) and the user-date, header and footer strings to the headers-and-footers settings and placeholder texts of [07](07-document-model.md). | P0 | M5 | U, R |
| FR-PPT-251 | `DocumentAtom.fOmitTitlePlace` MUST map to "do not show headers and footers on the title slide". | P1 | M5 | U |
| FR-PPT-252 | `Comment10Container` MUST become a comment with author name, initials, text, date-time (`SystemTime`, kept in the file's local time without conversion) and anchor position; authors MUST be deduplicated by name and initials. | P1 | M5 | U, R |
| FR-PPT-253 | `NamedShowsContainer` MUST become custom shows with their names and slide ID lists. | P1 | M5 | U |
| FR-PPT-254 | `SlideShowDocInfoAtom` MUST map pen color, kiosk restart time, slide range, named show, loop, narration, animation, timing, browse and kiosk flags to the slide-show settings. | P1 | M5 | U |
| FR-PPT-255 | `ProgStringTagContainer` name and value pairs at presentation, slide and shape level MUST become tags; `ProgBinaryTagContainer` records named `___PPT9`, `___PPT10`, `___PPT11` and `___PPT12` MUST be parsed as extensions; other binary tags MUST be preserved. | P0 | M5 | U, R |
| FR-PPT-256 | `SmartTagStore11Container` and per-run smart-tag data MUST be preserved for PPT and dropped with `PS0102` for other formats. | P2 | M5 | R |
| FR-PPT-257 | The summary information property set MUST map `PIDSI_TITLE`, `SUBJECT`, `AUTHOR`, `KEYWORDS`, `COMMENTS`, `TEMPLATE`, `LASTAUTHOR`, `REVNUMBER`, `EDITTIME`, `LASTPRINTED`, `CREATE_DTM`, `LASTSAVE_DTM`, `WORDCOUNT`, `APPNAME` and `DOC_SECURITY` to core and extended properties ([07](07-document-model.md)). | P0 | M5 | U, R |
| FR-PPT-258 | The document summary information property set MUST map `PIDDSI_CATEGORY`, `PRESFORMAT`, `PARCOUNT`, `SLIDECOUNT`, `NOTECOUNT`, `HIDDENCOUNT`, `MMCLIPCOUNT`, `SCALE`, `HEADINGPAIR`, `DOCPARTS`, `MANAGER`, `COMPANY`, `LINKSDIRTY`, `SHAREDDOC`, `HYPERLINKSCHANGED`, `VERSION`, `CONTENTTYPE`, `CONTENTSTATUS` and `LANGUAGE`; unknown identifiers MUST be preserved. | P0 | M5 | U, R |
| FR-PPT-259 | The user-defined property section MUST map to custom properties with type mapping (`VT_LPSTR`/`VT_LPWSTR` string, `VT_I4` integer, `VT_R8` double, `VT_BOOL` boolean, `VT_FILETIME` date, others preserved); `_PID_LINKBASE` MUST map to the hyperlink base and `_PID_HLINKS` MUST be preserved; `MSIP_Label_*` properties are interpreted by [32](32-security.md). | P0 | M5 | U |
| FR-PPT-260 | String properties MUST be decoded with the property set's `CodePage` property through `System.Text.Encoding.CodePages` (1200 meaning UTF-16LE); dictionary names MUST be decoded likewise. | P0 | M5 | U |
| FR-PPT-261 | A property whose offset or size is invalid MUST be skipped with `PS2224`, keeping the rest of the set. | P0 | M5 | U, F |
| FR-PPT-262 | View records (`SlideViewInfoAtom` guides, snap and zoom; `NormalViewSetInfo9Atom` pane sizes; notes, outline and sorter view scales; `GridSpacing10Atom`) MUST map to the view properties of [07](07-document-model.md). PowerPoint 16.0 writes the numerators of the pane portions with a minus; the sign MUST be ignored. | P2 | M5 | U |
| FR-PPT-263 | `FilterPrivacyFlags10Atom` MUST map to "remove personal information on save" and `FontEmbedFlags10Atom` to the subset-fonts setting; `PhotoAlbumInfo10Atom` and `DocToolbarStates10Atom` MUST be preserved. | P2 | M5 | U |

### 4.13 Round-trip records

| ID | Requirement | Pri | MS | Verify |
|---|---|---|---|---|
| FR-PPT-280 | `RoundTrip*12` records MUST be used only when `UseRoundTripRecords` is set and the record validates (well-formed content, size within limits, and the checksum or hash match for that record; [MS-PPT] calls most checksums application-defined, and then the reader compares what both representations say instead, as FR-PPT-291 states); otherwise the reader MUST use the binary data and report `PS2211` (mismatch) or `PS2212` (invalid content). | P0 | M5 | U |
| FR-PPT-281 | `RoundTripTheme12Atom` (a ZIP package holding a theme part) MUST be opened with the OPC reader of [06](06-packaging.md) under the package limits and read with the theme reader of [08](08-themes-styles.md) as the master's theme. | P0 | M5 | U, R |
| FR-PPT-282 | `RoundTripColorMapping12Atom` (color-map XML) MUST become the master's color map. | P0 | M5 | U |
| FR-PPT-283 | `RoundTripContentMasterInfo12Atom` (a ZIP package holding a slide-layout part) MUST become the layout of its content master (FR-PPT-068), read with the layout reader of [21](21-pptx-io.md). | P0 | M5 | U, R |
| FR-PPT-284 | `RoundTripOriginalMainMasterId12Atom`, `RoundTripContentMasterId12Atom` and `RoundTripCompositeMasterId12Atom` MUST reconstruct master-to-layout and slide-to-layout links. The master number of the content and composite atoms is the one that the owner master states in its `RoundTripOriginalMainMasterId12Atom`, not a `masterId` of the master list. | P0 | M5 | U |
| FR-PPT-285 | `RoundTripOArtTextStyles12Atom` and `RoundTripNotesMasterTextStyles12Atom` MUST replace the five-level binary master styles with the nine-level OOXML text styles they contain. | P1 | M5 | U |
| FR-PPT-286 | `RoundTripHeaderFooterDefaults12Atom` MUST supply the headers-and-footers defaults; `RoundTripDocFlags12Atom` MUST supply the document flags it defines. | P1 | M5 | U |
| FR-PPT-287 | `RoundTripShapeId12Atom` MUST restore the original OOXML shape ID when it is unique within the slide; `RoundTripShapeCheckSumForCL12Atom` is application-defined in [MS-PPT], so the comparison of FR-PPT-291 gates the use of shape round-trip data. | P1 | M5 | U |
| FR-PPT-288 | `RoundTripCustomTableStyles12Atom` MUST supply the presentation's table styles ([13](13-tables.md)). | P1 | M5 | U |
| FR-PPT-289 | Round-trip XML MUST be parsed with the hardened XML settings of [06](06-packaging.md) (no DTD processing, size and depth limits), and zipped round-trip content MUST respect the package limits of [05](05-diagnostics-limits-resources.md). | P0 | M5 | U, F |
| FR-PPT-290 | Valid round-trip payloads MUST be kept with the model elements they describe and rewritten unchanged on PPT save while those elements are unchanged; changed elements MUST get regenerated round-trip records (FR-PPT-332). | P1 | M5 | R |
| FR-PPT-291 | A shape's `metroBlob` property (a ZIP package holding the shape's DrawingML, written by Office 2007 and later) MUST replace the binary shape mapping when it parses and agrees with the binary shape in kind, text, fill and line (the checksum is application-defined in [MS-PPT] and cannot be verified), read with the shape readers of [21](21-pptx-io.md); header and footer items take the shape of the package and the paragraphs of the binary text, because only those have the fields; otherwise the binary mapping MUST be used and `PS2211` reported. | P1 | M5 | U, R |

### 4.14 Tables

| ID | Requirement | Pri | MS | Verify |
|---|---|---|---|---|
| FR-PPT-300 | A group carrying the Group Shape `tableProperties` property with the table flag and `tableRowProperties` row heights MUST become a table: the grid from the distinct cell edges (edges within one master unit merged), cell text, fills and insets from the cell shapes, and borders from the border line shapes. | P1 | M5 | U, V |
| FR-PPT-301 | A cell shape spanning several grid columns or rows MUST become a merged cell with column and row spans and covered cells. | P1 | M5 | U |
| FR-PPT-302 | When the table's round-trip data identifies a table style that `RoundTripCustomTableStyles12Atom` or the built-in style list defines, the table MUST reference it, with the binary cell formatting kept as direct formatting only where it differs from the style. | P2 | M5 | U |
| FR-PPT-303 | A table group whose cells overlap or leave holes MUST stay a group shape and report `PS2225`. | P1 | M5 | U |

### 4.15 Writing PPT

| ID | Requirement | Pri | MS | Verify |
|---|---|---|---|---|
| FR-PPT-310 | The writer MUST produce a compound file (through [06](06-packaging.md)) with `Current User`, `PowerPoint Document`, `Pictures` (when any blip exists), `\005SummaryInformation`, `\005DocumentSummaryInformation` and the preserved root streams and storages. | P0 | M5 | U, C |
| FR-PPT-311 | The writer MUST write exactly one user edit: the persist objects, then a `PersistDirectoryAtom` and a `UserEditAtom` (`docPersistIdRef` 1, `persistIdSeed`, `lastSlideIdRef`, `lastView`, `offsetPersistDirectory`, `offsetLastEdit` 0), and a `CurrentUserAtom` pointing at it. | P0 | M5 | U |
| FR-PPT-312 | Persist identifiers MUST be allocated deterministically (1 for the document container, then masters, notes master, handout master, slides, notes, external object storages, VBA storage, encryption session) and written as `PersistDirectoryEntry` runs of consecutive identifiers of at most 4095 entries. | P0 | M5 | U |
| FR-PPT-313 | Container lengths MUST be computed exactly (measured before write or back-patched), and a persist object larger than `int.MaxValue` bytes MUST fail with `ResourceLimitExceededException` before any output is written. | P0 | M5 | U |
| FR-PPT-314 | Output MUST be deterministic (C8): identical model and options produce identical bytes; the `CurrentUserAtom` user name MUST come from the "last modified by" property (empty when absent), never from the environment. | P0 | M5 | R |
| FR-PPT-315 | The document container MUST be written with `DocumentAtom`, environment (font collection of all used typefaces, default styles from the presentation defaults), external object list, sound collection, drawing group (FDGG block, BLIP store, defaults), master list, document information list, headers and footers, slide and notes lists (persist atoms only, FR-PPT-400), slide-show information, named shows, `EndDocumentAtom`, and preserved children at their anchors. | P0 | M5 | U, R |
| FR-PPT-316 | Each slide master MUST be written as a main master; each layout MUST be written as a content master carrying `RoundTripOriginalMainMasterId12Atom` and `RoundTripContentMasterInfo12Atom` when `WriteRoundTripRecords` is set; without round-trip records a master's title-slide layout MUST be written as a title master, and slides of other layouts refer to the main master; with them no title master is written, because the content master takes its place (measured: PowerPoint 16.0 writes none). A shape of the layout stands in the content master in front of as many repeated placeholders as in the layout; the reader restores its place from that. | P0 | M5 | U, R |
| FR-PPT-317 | Each slide MUST be written with `SlideAtom` (`geom` and placeholder types from the reverse layout table of section 5.2, `masterIdRef` to its layout's content master or main master, `notesIdRef`, flags), `SlideShowSlideInfoAtom`, per-slide headers and footers, drawing, color scheme, name, programmable tags and round-trip records. With round-trip records `geom` is 0x10 without placeholder types and the position of a placeholder is −1 (measured); without them they come from the reverse table and the position is the slot in the row. | P0 | M5 | U, R |
| FR-PPT-318 | Notes slides, the notes master and the handout master MUST be written with their placeholders and drawings. | P0 | M5 | U, R |
| FR-PPT-319 | Text MUST be written as `TextHeaderAtom`, `TextBytesAtom` when every code unit is at most 0xFF and `TextCharsAtom` otherwise, `StyleTextPropAtom` with masks for declared properties and for those that differ from what the text inherits in the file, `TextRulerAtom` when margins, indents or tabs are declared (they are written only there), `TextSpecialInfoAtom` for language and spelling flags, meta-character atoms for fields, and interactive ranges for run hyperlinks; the text of every shape, placeholders included, MUST be written to its client text box; the slide list holds only persist atoms with `cTexts` 0 (measured: none of 19 decks of PowerPoint 16.0 build 20625 has text in the slide list or an `OutlineTextRefAtom`; [MS-PPT] allows both forms). | P0 | M5 | U, R |
| FR-PPT-320 | Text master styles MUST be written as `TextMasterStyleAtom` records for each text type and levels 1–5, plus `RoundTripOArtTextStyles12Atom` with the full styles when `WriteRoundTripRecords` is set. | P0 | M5 | U, R |
| FR-PPT-321 | Drawings MUST allocate shape IDs inside the drawing's ID clusters (1024 IDs per cluster, `OfficeArtFDGGBlock` updated), keep the model shape ID when it fits, and otherwise write the original in `RoundTripShapeId12Atom`. | P0 | M5 | U |
| FR-PPT-322 | Shapes MUST be written with `OfficeArtFSP` (type from the reverse table of section 5.4, flags), property tables containing only values that differ from the [MS-ODRAW] defaults, sorted by property ID, with boolean groups encoded with their `fUse` bits and properties placed in the primary, secondary or tertiary table that [MS-ODRAW] assigns. | P0 | M5 | U, R |
| FR-PPT-323 | Top-level anchors MUST be written as `SmallRectStruct` when all values fit `int16` and as `RectStruct` otherwise; rotated anchors MUST apply the inverse of FR-PPT-134; group child spaces and child anchors MUST keep the model values exactly. | P0 | M5 | U |
| FR-PPT-324 | Each distinct image MUST be written once to the BLIP store and the `Pictures` stream with `rgbUid` set to the MD4 digest of the blip data (in-house RFC 1320 implementation, identifier only), metafiles compressed with ZLIB when `CompressMetafiles` is set, and `cRef` equal to the number of references. | P0 | M5 | U |
| FR-PPT-325 | Image formats without a blip type (SVG, GIF, WebP, AVIF and others) MUST be written as PNG: from the model's raster fallback when present, otherwise encoded with the codecs of [14](14-pictures-imaging.md), otherwise rasterized through the save-time rendering service; each conversion MUST be reported as `PS2255`. | P0 | M5 | U |
| FR-PPT-326 | Hyperlinks MUST be written as `ExHyperlinkContainer` entries with allocated `exObjId` values and `InteractiveInfoInstance` records in shape client data and text boxes. | P0 | M5 | U, R |
| FR-PPT-327 | Timing MUST be written as a PP10 `ExtTimeNodeContainer` tree with build lists, plus legacy `AnimationInfoAtom` approximations when `WriteLegacyAnimation` is set, plus `RoundTripAnimationAtom12Atom` and its hash atom when `WriteRoundTripRecords` is set. | P1 | M5 | U, R |
| FR-PPT-328 | Transitions MUST be written as `SlideShowSlideInfoAtom` with the nearest legacy effect (section 5.7), plus the newer transition storage that [MS-PPT] defines when the transition has no legacy equivalent. | P1 | M5 | U, R |
| FR-PPT-329 | Sounds MUST be written to the sound collection when they are WAV; other embedded audio and all embedded video MUST be written as linked media when `MediaLinks` returns a target and otherwise as the poster picture, reported as `PS2246`. | P1 | M5 | U |
| FR-PPT-330 | Embedded OLE objects MUST be written as `ExOleEmbedContainer` with an `ExOleObjStg` (compressed when `CompressEmbeddedStorages` is set); OOXML package embeddings MUST be wrapped in an [MS-OLEDS] storage with `\001CompObj` and a `Package` stream. | P1 | M5 | U |
| FR-PPT-331 | ActiveX controls MUST be written as `ExControlContainer` with an `ExControlStg` holding the persisted control storage. | P2 | M5 | U |
| FR-PPT-332 | When `WriteRoundTripRecords` is set, the writer MUST write `RoundTripTheme12Atom`, `RoundTripColorMapping12Atom`, content-master layout records, text-style records, `RoundTripHeaderFooterDefaults12Atom`, `RoundTripCustomTableStyles12Atom`, placeholder and shape-ID records, with checksums and hashes computed as [MS-PPT] defines where it defines them (the animation hash of FR-PPT-327) and ZIP content produced by the deterministic writer of [06](06-packaging.md). | P0 | M5 | U, R |
| FR-PPT-333 | When `WriteRoundTripRecords` is set, shapes with DrawingML-only features (effects, 3D, text effects, SmartArt, charts, new presets) MUST carry a `metroBlob` property holding a ZIP package with the shape's DrawingML, so PowerPoint 2007 and later restore them. The title of the alternative text and the decorative mark of a shape that has no `metroBlob` (a group, a graphic frame that is no table, a medium) MUST be written as string tags of the shape named `___PowerSharp_AltTextTitle` and `___PowerSharp_Decorative` (value `1`), and MUST be read back into the shape, not into its tags. | P1 | M5 | U, R |
| FR-PPT-334 | The VBA project MUST be written as a `VbaProjectStg` persist object (compressed when `CompressEmbeddedStorages` is set) built from the storage bytes of [33](33-vba.md), with `VBAInfoAtom.fHasMacros` set. | P1 | M5 | U, R |
| FR-PPT-335 | Headers and footers, comments, custom shows, slide-show settings, tags, view and print settings MUST be written as the reverse of section 4.12. | P1 | M5 | U, R |
| FR-PPT-336 | Property sets MUST be written with the source code page when every value is representable in it and with code page 1200 otherwise; the thumbnail MUST be written when `WriteThumbnail` is set and a thumbnail service is available. | P0 | M5 | U |
| FR-PPT-337 | Fonts MUST be written to the font collection with charset and pitch-and-family from the font provider or the source file; when `EmbedFonts` is set, fonts whose embedding permissions allow it MUST be embedded as `FontEmbedDataBlob` through [12](12-fonts-text-layout.md). | P1 | M5 | U |
| FR-PPT-338 | `.pps` and `.pot` output MUST use the same structures as `.ppt`; only the file extension and the document-format identity differ. | P0 | M5 | U |
| FR-PPT-339 | Preserved PPT payloads MUST be re-emitted at their anchors unchanged. | P0 | M5 | R |
| FR-PPT-340 | When the presentation has a password, the writer MUST pass the serialized persist objects to the RC4 CryptoAPI encryptor of [32](32-security.md), which adds the `CryptSession10Container` and, when document properties are encrypted, the `EncryptedSummary` stream. | P0 | M5 | U |

### 4.16 Lossy conversions

| ID | Requirement | Pri | MS | Verify |
|---|---|---|---|---|
| FR-PPT-350 | Every lossy mapping MUST be recorded as a `ConversionLoss` (code, kind, severity, feature key, first target ref, occurrences, action), reported to the diagnostics sink once per (code, feature) and delivered to `PptSaveOptions.ReportCollector` when set. | P0 | M5 | U |
| FR-PPT-351 | The writer MUST plan the conversion before writing; with `ConversionLossPolicy.Fail`, the first planned loss MUST raise `FeatureNotSupportedException` carrying the code and target, and no output byte MUST be written; with `DropAndReport`, approximations MUST be replaced by omission. | P0 | M5 | U |
| FR-PPT-352 | Paragraph levels 6–9 MUST be written as level 5 and reported as `PS2240` (kind Clamped); the round-trip text styles keep the original levels. | P0 | M5 | U |
| FR-PPT-353 | Run properties without a binary equivalent (highlight, gradient, picture and pattern text fills, text outlines, text effects, character spacing and kerning beyond the binary range, caps, single and double strikethrough, underline styles other than single, baseline shifts beyond ±100%) MUST be dropped or approximated and reported as `PS2250`; `metroBlob` keeps them for PowerPoint 2007 and later. | P0 | M5 | U |
| FR-PPT-354 | Shape effects (glow, soft edge, reflection, inner shadow, preset and perspective shadows, 3D bevels, materials, lighting, artistic effects) MUST be dropped, or approximated where a binary equivalent exists, and reported as `PS2241`. | P0 | M5 | U |
| FR-PPT-355 | Fills MUST be converted by the inverse of section 6.3; per-stop transparency, more stops than the binary shade arrays allow, and path gradients without a binary type MUST be approximated and reported as `PS2242`. | P0 | M5 | U, V |
| FR-PPT-356 | Lines with gradient fills or custom dash patterns MUST be approximated (solid fill with the first stop color; nearest preset dash) and reported as `PS2243`. | P1 | M5 | U |
| FR-PPT-357 | Preset geometries without an `MSOSPT` equivalent MUST be written as custom geometry generated by the preset engine of [09](09-shapes-geometry.md) at the current adjust values and reported as `PS2251` (info). | P0 | M5 | U, V |
| FR-PPT-358 | SmartArt MUST be written as a group of its drawing shapes (from the cached drawing or the save-time SmartArt layout service) and reported as `PS2244`; without either, it MUST be written as its fallback picture. | P0 | M5 | U, V |
| FR-PPT-359 | Charts MUST be written as pictures from the save-time chart snapshot service (or the cached fallback image) and reported as `PS2245`; writing MS Graph or BIFF chart objects is P3. | P0 | M5 | U |
| FR-PPT-360 | Math MUST be written as pictures from the math fallback image or the save-time rendering service and reported as `PS2260`. | P1 | M5 | U |
| FR-PPT-361 | Transitions and animation behaviors without a binary equivalent MUST be mapped to the nearest equivalents by the tables of sections 5.7 and 6.7 and reported as `PS2247` and `PS2248`. | P1 | M5 | U |
| FR-PPT-362 | Table styles MUST be resolved into direct cell formatting in the table group and reported as `PS2249` (info) when `RoundTripCustomTableStyles12Atom` cannot carry the style. The text of cells that a merged cell covers is dropped and reported with the same code (info, feature `table.coveredText`). The direction of a right-to-left table is reported with the same code (info, feature `table.rightToLeft`) when the round-trip records are not written. | P1 | M5 | U |
| FR-PPT-363 | Sections MUST be written to the [MS-PPT] structures that the latest revision defines for them; otherwise they MUST be dropped and reported as `PS2254`. With `PreserveDowngradedOoxml` the sections are in the private tag of the document as well (FR-PPT-370). | P1 | M5 | U |
| FR-PPT-364 | Modern (threaded) comments MUST be written as legacy comments with replies appended as quoted text in order, and reported as `PS2253`. | P1 | M5 | U |
| FR-PPT-365 | Custom XML parts MUST be written where FR-PPT-006 allows and otherwise dropped with `PS2259`. | P2 | M5 | U |
| FR-PPT-366 | Ink, zoom objects, 3D models, icons and other graphic frames without a binary equivalent MUST be written as their fallback pictures and reported as `PS2261`, `PS2262` and `PS2263`. | P1 | M5 | U |
| FR-PPT-367 | Embedded OOXML fonts MUST be re-embedded only when `EmbedFonts` is set and the font's permissions allow it; otherwise they MUST be dropped and reported as `PS2258`. | P2 | M5 | U |
| FR-PPT-368 | Placeholder types and hyperlink options without a binary equivalent MUST be mapped to the nearest type or dropped and reported as `PS2256` and `PS2257`; so is a date, footer or number of a slide whose master has none (feature `placeholder.headerFooter`). | P1 | M5 | U |
| FR-PPT-369 | With `WriteRoundTripRecords` false, theme features beyond the eight scheme colors and two fonts MUST be reported once as `PS2264` (info). | P1 | M5 | U |
| FR-PPT-370 | Enhancement: with `PreserveDowngradedOoxml`, the writer MUST store a ZIP of the OOXML of every downgraded element in a private programmable binary tag (`___PowerSharp_OOXML`) per slide with a hash of the slide's binary content, and the reader MUST restore those elements when the hash still matches, so PowerSharp-to-PowerSharp PPT round-trips are lossless while PowerPoint ignores the tag. A restored slide part counts for transition, timing and comments; links to slides and the string tags of a shape come from its binary record. A later save without the option MUST NOT keep the tag. The document has a tag of its own with the sections; its hash is that of the slide list. Besides downgraded elements the tag holds what the format reduces without a report: the text of date fields, the rotation of tables, placeholder types that differ from the layout, images with losses, and the timing of a slide that has an animated shape without a record. | P2 | M6 | R |
| FR-PPT-371 | The load-side report MUST list PPT features the model approximates (`text.emboss`, `effect.legacy3d`, `shadow.legacyType`, `field.customDateFormat`, `diagram.legacy`, PICT images) with codes and refs. | P1 | M5 | U |

### 4.17 PowerPoint 95, older formats and exceptions

| ID | Requirement | Pri | MS | Verify |
|---|---|---|---|---|
| FR-PPT-380 | The reader MUST classify a `PowerPoint Document` stream that does not have the [MS-PPT] structure (no reachable `UserEditAtom` and document-container signatures of PowerPoint 95, verified on corpus files) as PowerPoint 95, and files of PowerPoint 4.0 and earlier as unsupported. Format detection gives a PowerPoint 95 file to the PPT reader. | P1 | M5 | U |
| FR-PPT-381 | With `PowerPoint95Handling.Reject`, PowerPoint 95 files MUST raise `UnsupportedFormatException` with `PS2218` and a message naming the format; `Inspect` MUST still report the format without throwing. | P1 | M5 | U |
| FR-PPT-382 | With `PowerPoint95Handling.ReadBestEffort`, the reader SHOULD extract slides, text, basic shapes and pictures from PowerPoint 95 files and report every skipped record kind. | P3 | M7 | U |
| FR-PPT-383 | Unrecoverable structure (no document container, unusable persist directory, missing `PowerPoint Document` stream) MUST raise `CorruptDocumentException` carrying `Format` = `Ppt`, the stream name, the record offset, the record path (for example `DocumentContainer/SlideListWithTextContainer[0]/SlidePersistAtom[3]`) and the diagnostic code. | P0 | M5 | U |
| FR-PPT-384 | Files written by PowerPoint for the Macintosh that follow [MS-PPT] MUST be read like Windows files, with Macintosh-specific records preserved. | P1 | M5 | U |
| FR-PPT-385 | Model edits MUST never fail for PPT-specific reasons; format limits apply only at save time through the loss policy (section 4.16) or `ResourceLimitExceededException` (section 8). | P0 | M5 | A |

## 5. Serialization mapping

### 5.1 Mapping rules

| ID | Requirement | Pri | MS | Verify |
|---|---|---|---|---|
| SR-PPT-001 | Lengths MUST convert as EMU = round(master units × 1587.5) on read and master units = round(EMU / 1587.5) on write (round half away from zero); `OfficeArtChildAnchor` and group coordinates MUST be kept in their own units. | P0 | M5 | U |
| SR-PPT-002 | Angles in 16.16 fixed degrees MUST convert to 60,000ths of a degree as round(value × 60000 / 65536) and back as round(angle × 65536 / 60000), normalized to [0°, 360°). | P0 | M5 | U |
| SR-PPT-003 | Font sizes in points MUST map to hundredths of a point (× 100) and back with rounding to the nearest whole point, reported as `PS2240` only when the size changes. | P0 | M5 | U |
| SR-PPT-004 | `OfficeArtCOLORREF` MUST map: plain RGB to sRGB colors; `fSchemeIndex` to the scheme slot of table 5.2.5; `fSysIndex` special values (fill color, line color, line-or-fill color, fill background, line background, fill-then-line, shadow color) to the referenced color of the same shape, with the modification bits (darken, lighten, add gray, subtract gray, reverse gray, black-and-white threshold) mapped to color transforms (shade, tint, and the gray transforms of [08](08-themes-styles.md)); `fPaletteIndex` and `fPaletteRGB` MUST be resolved as RGB. A scheme index above 7 MUST be resolved as RGB with `PS2221`. | P0 | M5 | U, V |
| SR-PPT-005 | `ColorIndexStruct` in text MUST map index 0xFE to the RGB value and indexes 0x00–0x07 to scheme slots by table 5.2.5; other indexes MUST be treated as the text scheme color with `PS2221`. | P0 | M5 | U |
| SR-PPT-006 | Percentages stored as 16.16 fractions MUST map to `Ratio` values as round(value × 100000 / 65536) and back. | P0 | M5 | U |
| SR-PPT-007 | Opacity values (16.16, 0x10000 opaque) MUST map to alpha as round(value × 100000 / 65536), clamped to [0, 100000]. | P0 | M5 | U |
| SR-PPT-008 | Booleans in [MS-ODRAW] boolean groups MUST be written for every property whose model value differs from the [MS-ODRAW] default, with the `fUse` bit set; properties equal to the default MUST be omitted. | P0 | M5 | U |
| SR-PPT-009 | `CString` atoms MUST be UTF-16LE without terminator, and ANSI strings (for example `CurrentUserAtom.ansiUserName`) MUST use code page 1252 with `?` for unrepresentable characters, the Unicode copy being written alongside. | P0 | M5 | U |
| SR-PPT-010 | Date-time values in `SystemTime` structures MUST be read and written without time-zone conversion; `FILETIME` property values MUST be treated as UTC. | P0 | M5 | U |
| SR-PPT-011 | Defaults the binary format applies when a mask bit is clear MUST NOT be materialized as declared model values except where FR-PPT-139 requires it. | P0 | M5 | U, R |

### 5.2 Document, slide and placeholder tables

5.2.1 `DocumentAtom.slideSizeType` (write: any other size type is written as `SST_Custom` with the exact size):

| Binary value | Model slide-size type |
|---|---|
| `SST_Screen` | `screen4x3` |
| `SST_LetterPaper` | `letter` |
| `SST_A4Paper` | `A4` |
| `SST_35mm` | `35mm` |
| `SST_Overhead` | `overhead` |
| `SST_Banner` | `banner` |
| `SST_Custom` | `custom` |

5.2.2 `UserEditAtom.lastView` (`ViewTypeEnum` names) to `lastView`: `VT_SlideView` → `sldView`; `VT_SlideMasterView` and `VT_TitleMasterView` → `sldMasterView`; `VT_NotesView` and `VT_NotesTextView` → `notesView`; `VT_HandoutView` → `handoutView`; `VT_NotesMasterView` → `notesMasterView`; `VT_OutlineView` → `outlineView`; `VT_SlideSorterView` → `sldSorterView`; `VT_Thumbnails` → `sldThumbnailView`; all others → `sldView`.

5.2.3 `SlideAtom.geom` with the placeholder types in `rgPlaceholderTypes` (B = body, O = object, C = chart, T = table, A = clip art, M = media, G = organization chart) to layout type:

| `geom` | Placeholders | Layout type |
|---|---|---|
| `SL_TitleSlide`, `SL_MasterTitle` (title master; its placeholders are not compared) | title, subtitle | `title` |
| `SL_TitleBody` | B / O / C / T / G / vertical B | `obj` / `obj` / `chart` / `tbl` / `dgm` / `vertTx` |
| `SL_TitleOnly` | title | `titleOnly` |
| `SL_TwoColumns` | B+B / B+C / C+B / B+A / A+B / B+O / O+B / B+M / M+B / O+O / A+vertical B | `twoObj` / `txAndChart` / `chartAndTx` / `txAndClipArt` / `clipArtAndTx` / `txAndObj` / `objAndTx` / `txAndMedia` / `mediaAndTx` / `twoObj` / `clipArtAndVertTx` |
| `SL_TwoRows` | O over B / B over O | `objOverTx` / `txOverObj` |
| `SL_ColumnTwoRows` | B + two O / O + two O | `txAndTwoObj` / `objAndTwoObj` |
| `SL_TwoRowsColumn` | two O + B / two O + O | `twoObjAndTx` / `twoObjAndObj` |
| `SL_TwoColumnsRow` | two O over B | `twoObjOverTx` |
| `SL_FourObjects` | four O | `fourObj` |
| `SL_BigObject` | O | `objOnly` |
| `SL_Blank` | none | `blank` |
| `SL_VerticalTitleBody` | vertical title, vertical body | `vertTitleAndTx` |
| `SL_VerticalTwoRows` | vertical title, body, chart | `vertTitleAndTxOverChart` |

A slide with one or two bodies gets the content layouts `obj` and `twoObj`, not `tx` and `twoColTx`: measured with PowerPoint 16.0 build 20625, which converted a file without round-trip records that has one slide for each row.

Layouts that do not match a row are written with the nearest `geom` by placeholder count and kind; the exact layout survives in the round-trip records.

5.2.4 `PlaceholderAtom.placementId` to placeholder type: `PT_MasterTitle`, `PT_Title` → `title`; `PT_MasterBody`, `PT_Body`, `PT_MasterNotesBody`, `PT_NotesBody` → `body`; `PT_MasterCenterTitle`, `PT_CenterTitle` → `ctrTitle`; `PT_MasterSubTitle`, `PT_SubTitle` → `subTitle`; `PT_MasterNotesSlideImage`, `PT_NotesSlideImage` → `sldImg`; `PT_MasterDate` → `dt`; `PT_MasterSlideNumber` → `sldNum`; `PT_MasterFooter` → `ftr`; `PT_MasterHeader` → `hdr`; `PT_VerticalTitle` → `title` with vertical orientation; `PT_VerticalBody` → `body` vertical; `PT_Object` → `obj`; `PT_VerticalObject` → `obj` vertical; `PT_Graph` → `chart`; `PT_Table` → `tbl`; `PT_ClipArt` → `clipArt`; `PT_OrgChart` → `dgm`; `PT_Media` → `media`; `PT_Picture` → `pic`; `PT_None` → not a placeholder.

5.2.5 Color scheme (`ColorSchemeAtom` index) to theme slot, read with the default color map; on write each index takes the color of the slot after the master's color map:

| Index | Binary meaning | Theme slot (read) | Written from |
|---|---|---|---|
| 0 | Background | `lt1` | `bg1` |
| 1 | Text and lines | `dk1` | `tx1` |
| 2 | Shadows | `lt2` | `bg2` |
| 3 | Title text | `dk2` | `tx2` |
| 4 | Fills | `accent1` | `accent1` |
| 5 | Accent | `accent2` | `accent2` |
| 6 | Accent and hyperlink | `hlink` | `hlink` |
| 7 | Accent and followed hyperlink | `folHlink` | `folHlink` |

The other four accents of a synthesized theme are computed in linear light in `ThemeSynthesis.cs`: `accent3` is `lt1` and `accent5` is `accent1`, each moved 40 % towards white; `accent4` is `dk1` times 0.7 and `accent6` is `accent2` times 0.8. Measured with PowerPoint 16.0 build 20625: 8 of 8 measured colors exact.

| ID | Requirement | Pri | MS | Verify |
|---|---|---|---|---|
| SR-PPT-020 | The tables in section 5.2 MUST be implemented as static data with forward and reverse lookups, and each reverse lookup MUST be the left inverse of the forward lookup for every value the forward table produces. | P0 | M5 | U |

### 5.3 Text tables

5.3.1 Text type to style target: `Tx_TYPE_TITLE` → master title style; `Tx_TYPE_BODY` → master body style; `Tx_TYPE_NOTES` → notes master body style; `Tx_TYPE_OTHER` → master other style; `Tx_TYPE_CENTERTITLE` → title-layout title placeholder list style; `Tx_TYPE_CENTERBODY` → title-layout subtitle placeholder list style; `Tx_TYPE_HALFBODY` → half-size body placeholder list styles; `Tx_TYPE_QUARTERBODY` → quarter-size body placeholder list styles. Styles of text types 5–8 hold only differences from the same level of title or body. In the styles of the other types, each level from the second on holds only differences from the level in front of it.

5.3.2 `textAlignment`: 0 → `l`, 1 → `ctr`, 2 → `r`, 3 → `just`, 4 → `dist`, 5 → `thaiDist`, 6 → `justLow`. `fontAlign`: Roman → `base`, Hanging → `t`, Center → `ctr`, UpholdFixed → `b`. Tab-stop types: left → `l`, center → `ctr`, right → `r`, decimal → `dec`. Wrap flags: `charWrap` → `eaLnBrk`, `overflow` → `hangingPunct` (both measured), `wordWrap` → the inverse of `latinLnBrk` (from the description of the flag, not measured). Tab-stop positions count from the edge of the text, not from the margin as [MS-PPT] says (measured). A ruler level that holds only the margin or only the indent takes the other one from the inherited level. A bullet flag without a character keeps the inherited character. The shadow flag of a run becomes an outer shadow with blur and distance 38100 EMU, direction 2700000, aligned top left, color C0C0C0 (measured with black text only).

5.3.3 Auto-number schemes map by name (`ANM_AlphaLcPeriod` → `alphaLcPeriod`, `ANM_ArabicParenRight` → `arabicParenR`, `ANM_RomanUcPeriod` → `romanUcPeriod`, `ANM_CircleNumDBPlain` → `circleNumDbPlain`, `ANM_ChsPlain` → `ea1ChsPlain`, `ANM_JpnKorPeriod` → `ea1JpnKorPeriod`, and so on for every `TextAutoNumberSchemeEnum` value); the table lists each pair explicitly.

| ID | Requirement | Pri | MS | Verify |
|---|---|---|---|---|
| SR-PPT-030 | Paragraph spacing MUST map non-negative `lineSpacing`, `spaceBefore` and `spaceAfter` to percent spacing (value × 1000) and negative values to point spacing (−value master units converted to hundredths of a point); writing MUST use the inverse with the same sign convention. | P0 | M5 | U |
| SR-PPT-031 | Bullet size MUST map positive values to percent bullet size (× 1000) and negative values to point bullet size; bullet color MUST map like run colors; bullet font MUST map through the font table. | P0 | M5 | U |
| SR-PPT-032 | Superscript and subscript `position` MUST map to baseline offset as value × 1000 and back, clamped to [−100, 100]. | P0 | M5 | U |
| SR-PPT-033 | Run typefaces MUST map `fontRef` to Latin, `newEAFontRef` (or `oldEAFontRef` when the new one is absent) to East Asian, `csFontRef` to complex script and `symbolFontRef` to symbol; on write all four MUST be written from the model typefaces, with font table entries added as needed. | P0 | M5 | U, R |
| SR-PPT-034 | Language MUST map LCIDs to BCP 47 through the [MS-LCID] table; unknown LCIDs MUST be kept as `x-lcid-<hex>` private-use tags and written back as the same LCID. | P0 | M5 | U |

### 5.4 `MSOSPT` to shape type

Names are [MS-ODRAW] `MSOSPT` names without the `msospt` prefix and ECMA-376 `ST_ShapeType`/`ST_TextShapeType` values. "≈" marks an approximation (reported on write in the reverse direction only when no exact type exists). "custom" marks a shape that PowerPoint converts to custom geometry because no preset has its outline and handles. The table was checked against PPTX files that PowerPoint made of a PPT file with all 203 values (TR-PPT-006).

| `MSOSPT` | Binary names | Model shape |
|---|---|---|
| 0 | NotPrimitive | custom geometry |
| 1–13 | Rectangle, RoundRectangle, Ellipse, Diamond, IsocelesTriangle, RightTriangle, Parallelogram, Trapezoid, Hexagon, Octagon, Plus, Star, Arrow | `rect`, `roundRect`, `ellipse`, `diamond`, `triangle`, `rtTriangle`, `parallelogram`, custom (wide at the top, unlike `trapezoid`), `hexagon`, `octagon`, `plus`, `star5`, `rightArrow` |
| 14–23 | ThickArrow, HomePlate, Cube, Balloon, Seal, Arc, Line, Plaque, Can, Donut | ≈`rightArrow`, `homePlate`, `cube`, ≈`wedgeRoundRectCallout`, ≈`star16`, custom, `line` (connector), `plaque`, `can`, custom |
| 24–31 | TextSimple, TextOctagon, TextHexagon, TextCurve, TextWave, TextRing, TextOnCurve, TextOnRing | text with `fromWordArt` and no warp |
| 32–40 | StraightConnector1, BentConnector2–5, CurvedConnector2–5 | `straightConnector1`, `bentConnector2`–`5`, `curvedConnector2`–`5`; connectors only with `fConnector` |
| 41–52 | Callout1–3, AccentCallout1–3, BorderCallout1–3, AccentBorderCallout1–3 | `callout1`–`3`, `accentCallout1`–`3`, `borderCallout1`–`3`, `accentBorderCallout1`–`3` |
| 53–65 | Ribbon, Ribbon2, Chevron, Pentagon, NoSmoking, Seal8, Seal16, Seal32, WedgeRectCallout, WedgeRRectCallout, WedgeEllipseCallout, Wave, FoldedCorner | `ribbon`, `ribbon2`, `chevron`, `pentagon`, custom, `star8`, `star16`, `star32`, `wedgeRectCallout`, `wedgeRoundRectCallout`, `wedgeEllipseCallout`, `wave`, `foldedCorner` |
| 66–76 | LeftArrow, DownArrow, UpArrow, LeftRightArrow, UpDownArrow, IrregularSeal1, IrregularSeal2, LightningBolt, Heart, PictureFrame, QuadArrow | `leftArrow`, `downArrow`, `upArrow`, `leftRightArrow`, `upDownArrow`, `irregularSeal1`, `irregularSeal2`, `lightningBolt`, custom, picture (or `rect`), custom |
| 77–83 | LeftArrowCallout, RightArrowCallout, UpArrowCallout, DownArrowCallout, LeftRightArrowCallout, UpDownArrowCallout, QuadArrowCallout | `leftArrowCallout`, `rightArrowCallout`, `upArrowCallout`, `downArrowCallout`, `leftRightArrowCallout`, `upDownArrowCallout`, custom |
| 84–99 | Bevel, LeftBracket, RightBracket, LeftBrace, RightBrace, LeftUpArrow, BentUpArrow, BentArrow, Seal24, StripedRightArrow, NotchedRightArrow, BlockArc, SmileyFace, VerticalScroll, HorizontalScroll, CircularArrow | `bevel`, `leftBracket`, `rightBracket`, `leftBrace`, `rightBrace`, custom, custom, custom, `star24`, custom, `notchedRightArrow`, custom, `smileyFace`, `verticalScroll`, `horizontalScroll`, custom |
| 100–108 | NotchedCircularArrow, UturnArrow, CurvedRightArrow, CurvedLeftArrow, CurvedUpArrow, CurvedDownArrow, CloudCallout, EllipseRibbon, EllipseRibbon2 | custom, custom, `curvedRightArrow`, `curvedLeftArrow`, `curvedUpArrow`, `curvedDownArrow`, `cloudCallout`, `ellipseRibbon`, `ellipseRibbon2` |
| 109–135 | FlowChartProcess … FlowChartDelay (27 shapes in [MS-ODRAW] order) | `flowChartProcess` … `flowChartDelay` (same order and names) |
| 136–175 | TextPlainText … TextCanDown (WordArt) | text shape with `textPlain`, `textStop`, `textTriangle`, `textTriangleInverted`, `textChevron`, `textChevronInverted`, `textRingInside`, `textRingOutside`, `textArchUp`, `textArchDown`, `textCircle`, `textButton`, `textArchUpPour`, `textArchDownPour`, `textCirclePour`, `textButtonPour`, `textCurveUp`, `textCurveDown`, `textCascadeUp`, `textCascadeDown`, `textWave1`, `textWave2`, `textDoubleWave1`, `textWave4`, `textInflate`, `textDeflate`, `textInflateBottom`, `textDeflateBottom`, `textInflateTop`, `textDeflateTop`, `textDeflateInflate`, `textDeflateInflateDeflate`, `textFadeRight`, `textFadeLeft`, `textFadeUp`, `textFadeDown`, `textSlantUp`, `textSlantDown`, `textCanUp`, `textCanDown` |
| 176–181 | FlowChartAlternateProcess, FlowChartOffpageConnector, Callout90, AccentCallout90, BorderCallout90, AccentBorderCallout90 | `flowChartAlternateProcess`, `flowChartOffpageConnector`, ≈`callout1`, ≈`callout1`, ≈`borderCallout1`, ≈`borderCallout1` |
| 182–188 | LeftRightUpArrow, Sun, Moon, BracketPair, BracePair, Seal4, DoubleWave | custom, `sun`, `moon`, `bracketPair`, `bracePair`, `star4`, `doubleWave` |
| 189–200 | ActionButtonBlank, Home, Help, Information, ForwardNext, BackPrevious, End, Beginning, Return, Document, Sound, Movie | `actionButtonBlank`, `actionButtonHome`, `actionButtonHelp`, `actionButtonInformation`, `actionButtonForwardNext`, `actionButtonBackPrevious`, `actionButtonEnd`, `actionButtonBeginning`, `actionButtonReturn`, `actionButtonDocument`, `actionButtonSound`, `actionButtonMovie` |
| 201 | HostControl | ActiveX control frame |
| 202 | TextBox | `rect` text box |

| ID | Requirement | Pri | MS | Verify |
|---|---|---|---|---|
| SR-PPT-040 | Adjust values (`adjustValue` … `adjust8Value`) MUST convert per preset through the measured table of [ppt-adjust-values.md](../research/ppt-adjust-values.md), giving, for each adjust handle, the binary range (usually 0–21600 shape units, 16.16 degrees for angles) and the OOXML guide it feeds (`adj`, `adj1` … `adj8`) with a linear or angular transform; presets whose handles do not correspond MUST be written as custom geometry instead. | P0 | M5 | U, V |
| SR-PPT-041 | Writing a preset shape MUST use the reverse of the table above for exact matches only; approximated rows MUST NOT be used in reverse. | P0 | M5 | U |
| SR-PPT-042 | Connection sites, text rectangles (`pInscribe`) and handles of custom geometry MUST convert as specified in section 6.4. | P1 | M5 | U |

### 5.5 Fill, line and text property values

| Binary property | Values | Model value |
|---|---|---|
| `fillType` | `msofillSolid`, `msofillPattern`, `msofillTexture`, `msofillPicture`, `msofillShade`, `msofillShadeCenter`, `msofillShadeShape`, `msofillShadeScale`, `msofillShadeTitle`, `msofillBackground` | solid; pattern (preset matched from the 8×8 pattern bitmap); tiled picture; stretched picture; linear gradient; path gradient `rect` centered on `fillToLeft`/`Top`/`Right`/`Bottom`; path gradient `shape`; linear gradient with scaled angle; path gradient `rect`, as `msofillShadeCenter`; slide-background fill |
| `lineDashing` | Solid, DashSys, DotSys, DashDotSys, DashDotDotSys, DotGEL, DashGEL, LongDashGEL, DashDotGEL, LongDashDotGEL, LongDashDotDotGEL | `solid`, `sysDash`, `sysDot`, `sysDashDot`, `sysDashDotDot`, `dot`, `dash`, `lgDash`, `dashDot`, `lgDashDot`, `lgDashDotDot` |
| `lineStyle` | Simple, Double, ThickThin, ThinThick, Triple | `sng`, `dbl`, `thickThin`, `thinThick`, `tri` |
| `lineStartArrowhead`, `lineEndArrowhead` | NoEnd, ArrowEnd, ArrowStealthEnd, ArrowDiamondEnd, ArrowOvalEnd, ArrowOpenEnd | `none`, `triangle`, `stealth`, `diamond`, `oval`, `arrow` (6 and 7: `none`) |
| arrow width and length | Narrow, MediumWidth, Wide; Short, MediumLenArrow, Long | `sm`, `med`, `lg` |
| `lineJoinStyle` | Bevel, Miter, Round | `bevel`, `miter`, `round` |
| `lineEndCapStyle` | Round, Square, Flat | `rnd`, `sq`, `flat` |
| `anchorText` | Top, Middle, Bottom, TopCentered, MiddleCentered, BottomCentered, TopBaseline, BottomBaseline, TopCenteredBaseline, BottomCenteredBaseline | anchor `t`, `ctr`, `b` with "anchor centered" for the centered values; baseline values ≈ `t` and `b` |
| `WrapText` | Square, ByPoints, None, TopBottom, Through | wrap `square` for Square, TopBottom, Through and ByPoints; `none` for None |
| `txflTextFlow` | HorzN, TtoBA, BtoT, TtoBN, HorzA, VertN | `horz`, `vert`, `vert270`, `eaVert`, `horz`, `wordArtVert` |
| `cdirFont` | 0°, 90°, 180°, 270° | text body rotation 0, 5400000, 10800000, 16200000 |

| ID | Requirement | Pri | MS | Verify |
|---|---|---|---|---|
| SR-PPT-050 | Insets MUST default to 91440 EMU left and right and 45720 EMU top and bottom when absent, matching both formats, and MUST be written only when they differ. | P0 | M5 | U |
| SR-PPT-051 | The 48 OOXML preset patterns MUST be matched to binary pattern bitmaps through a team-authored table of 8×8 masks; unmatched bitmaps MUST become picture fills tiled at 8×8 pixels. Horizontal, Vertical, DownwardDiagonal, UpwardDiagonal and DiagonalCross, which PowerPoint has no bitmap for, are read by the cells that the writer uses; Cross has the cells of LargeGrid. | P1 | M5 | U, V |
| SR-PPT-052 | `lineWidth` MUST map EMU directly; the [MS-ODRAW] default 9525 EMU MUST be declared for non-placeholder shapes whose line is on (FR-PPT-139). | P0 | M5 | U |

### 5.6 Interactive actions

| `action` / `jump` / `hyperlinkType` | Model action |
|---|---|
| `II_JumpAction` with `NextSlide`, `PreviousSlide`, `FirstSlide`, `LastSlide`, `LastSlideViewed`, `EndShow` | `ppaction://hlinkshowjump?jump=nextslide`, `previousslide`, `firstslide`, `lastslide`, `lastslideviewed`, `endshow` |
| `II_HyperlinkAction` with `LT_SlideNumber` | `ppaction://hlinksldjump` to the target slide |
| `II_HyperlinkAction` with `LT_Url` | external URI |
| `II_HyperlinkAction` with `LT_OtherPresentation` | `ppaction://hlinkpres?slideindex=<n>&slidetitle=<title>` with the file target |
| `II_HyperlinkAction` with `LT_OtherFile` | `ppaction://hlinkfile` with the file target |
| `II_CustomShowAction` | `ppaction://customshow?id=<index>&return=<true or false>` |
| `II_MacroAction` | `ppaction://macro?name=<macro>` |
| `II_RunProgramAction` | `ppaction://program` with the program target |
| `II_OLEAction` | `ppaction://ole?verb=<oleVerb>` |
| `II_MediaAction` | `ppaction://media` |
| `II_NoAction` with a sound | sound-only hyperlink (`ppaction://noaction`) |

### 5.7 Transitions

| `effectType` (with `effectDirection`) | Model transition |
|---|---|
| Cut (not through black / through black / direction 2) | `cut` (`thruBlk`); direction 2 is no effect |
| Random | `random` |
| Blinds (vertical, horizontal) | `blinds` (`vert`, `horz`) |
| Checker (horizontal, vertical) | `checker` |
| Cover (left, up, right, down, left-up, right-up, left-down, right-down) | `cover` with the same direction |
| Dissolve | `dissolve` |
| Fade (through black) | `fade` (`thruBlk`) |
| Smooth fade | `fade` |
| Uncover (eight directions) | `pull` with the same direction |
| Random bars (horizontal, vertical) | `randomBar` |
| Strips (four diagonal directions) | `strips` |
| Wipe (left, up, right, down) | `wipe` |
| Box in, box out | `zoom` (`in`, `out`) |
| Split (horizontal or vertical, in or out) | `split` (`orient`, `dir`) |
| Diamond, plus, circle, wedge | `diamond`, `plus`, `circle`, `wedge` |
| Push (four directions) | `push` |
| Comb (horizontal, vertical) | `comb` |
| Newsflash | `newsflash` |
| Wheel (1, 2, 3, 4, 8 spokes) | `wheel` (`spokes`) |

Transitions introduced after PowerPoint 2003 that have no row above are written with the nearest legacy row chosen by `TransitionDowngradeTable` (team-authored, for example vortex → wheel, push-based → push, reveal → fade) and reported as `PS2247`.

## 6. Behaviour and algorithms

### 6.1 Load pipeline

1. Open the compound file ([06](06-packaging.md)); find `PowerPoint Document`, `Current User`, `Pictures` and the property-set streams.
2. Read the `CurrentUserAtom`; on failure apply recovery (FR-PPT-026).
3. Walk the user-edit chain and build the persist directory (6.2).
4. If encrypted, decrypt through [32](32-security.md) (persist objects are decrypted lazily, one object at a time).
5. Parse the document container; build font table, external object index, sound collection, BLIP store index and master list.
6. Build masters (main masters, then content masters as layouts, then title masters), theme and color map (round-trip first, synthesis second), then synthesize missing layouts (6.6).
7. Build slides, notes, handout and notes masters, mapping drawings, text, actions, timing and transitions.
8. Map property sets, tags, comments, shows and settings; register blobs; attach preserved payloads; fill `LoadReport`.

### 6.2 Persist directory construction

```
directory = {}; visited = {}; offset = currentUser.offsetToCurrentEdit
while offset != 0 and edits < MaxUserEdits:
    if offset in visited: report PS2202; break
    visited.add(offset); edit = readUserEditAtom(offset)        # FR-PPT-020
    for (persistId, objectOffset) in readPersistDirectory(edit.offsetPersistDirectory):
        if persistId not in directory and valid(objectOffset):   # newest wins (FR-PPT-021)
            directory[persistId] = objectOffset
    offset = edit.offsetLastEdit
```

### 6.3 Fill conversion

Binary to model, in order:

1. If the Fill Style boolean `fFilled` is false (with `fUseFilled`), the shape has no fill.
2. `msofillSolid`: `fillColor` with `fillOpacity`.
3. Linear shades (`msofillShade`, `msofillShadeScale`): stops from `fillShadeColors` (color and 16.16 position pairs) when present, otherwise `fillColor` at 0 and `fillBackColor` at 1 with their opacities. The focus is measured from the conversion of PowerPoint: 0 runs from back to fore, 100 and −100 from fore to back, 50 fore, back, fore and −50 back, fore, back. The model angle is 90° − `fillAngle`, folded by half turns into [−90°, 90°]; a fold turns the order of the stops around. "Scaled" is set for `msofillShadeScale` only. Gamma and sigma `fillShadeType` flags are approximated by inserting interpolated stops.
4. Path shades: `msofillShadeCenter` → rectangle path with the focus rectangle from `fillToLeft`/`fillToTop`/`fillToRight`/`fillToBottom`; `msofillShadeShape` → shape path; `msofillShadeTitle` → rectangle path like `msofillShadeCenter`, as PowerPoint converts it.
5. `msofillPattern`: foreground `fillColor`, background `fillBackColor`, preset from the pattern-mask table (SR-PPT-051); the light cells of the bitmap have `fillColor` and the dark ones `fillBackColor`. Without a readable bitmap the fill is `fillColor`.
6. `msofillTexture`: tiled picture fill at the image's natural size from the top left corner; PowerPoint ignores `fillWidth`, `fillHeight` and the origins when it converts; `msofillPicture`: stretched picture fill, honouring `fillBlipFlags` for linked fills.
7. `msofillBackground`: "use background fill" on the shape.

Model to binary is the inverse; a fill the inverse cannot express exactly is approximated in this order: drop per-stop alpha to a single `fillOpacity` (alpha of the first stop), resample to the shade array, replace the path type with `msofillShadeCenter`, and report `PS2242`.

### 6.4 Custom geometry

1. Coordinate space: `geoLeft`, `geoTop`, `geoRight`, `geoBottom` (default 0, 0, 21600, 21600) give the path width and height; vertices are offset by (`geoLeft`, `geoTop`). An empty space gives no geometry.
2. Vertices: `pVertices` points; coordinates that [MS-ODRAW] encodes as references to guide results or adjust values become references to the corresponding model guides.
3. Segments: each `MSOPATHINFO` entry (type and count) maps `msopathMoveTo` to move, `msopathLineTo` to `count` lines, `msopathCurveTo` to `count` cubic Béziers, `msopathClose` to close, `msopathEnd` to the end of a sub-path. `msopathClose` has a count of 1 (0x6001) in the files of PowerPoint; a count of 0 is read the same. Without `pSegmentInfo`, the vertices form one path as [MS-ODRAW] defines for absent segment information.
4. Escapes: `ArcTo`, `Arc`, `ClockwiseArcTo`, `ClockwiseArc` (bounding box plus start and end radial points) and `AngleEllipseTo`, `AngleEllipse` (center, radii, start angle and swing) become model arcs (radii, start angle, swing) computed from the bounding box; `EllipticalQuadrantX` and `EllipticalQuadrantY` become 90° arcs starting horizontally or vertically, taking turns when the segment has more than one; `QuadraticBezier` becomes quadratic Béziers; `NoFill` and `NoLine` set the path's fill and stroke flags; editing hints (`AutoLine`, `CornerCurve`, `SmoothLine`, `SymmetricCurve`, `Freeform` and the like) are preserved and otherwise ignored.
5. Guides: each `pGuides` formula maps as follows, with angle arguments and results converted between 16.16 degrees and 60,000ths of a degree by inserted scaling guides:

| [MS-ODRAW] formula | Model guide |
|---|---|
| `sgfSum` (a + b − c) | `+-` |
| `sgfProduct` (a × b / c) | `*/` |
| `sgfMid` ((a + b) / 2) | `+/` with divisor 2 |
| `sgfAbsolute`, `sgfMin`, `sgfMax` | `abs`, `min`, `max` |
| `sgfIf` | `?:` |
| `sgfMod` | `mod` |
| `sgfATan2` | `at2` (result scaled to model angle units) |
| `sgfSin`, `sgfCos`, `sgfTan` | `sin`, `cos`, `tan` (angle argument scaled) |
| `sgfCosATan2`, `sgfSinATan2` | `cat2`, `sat2` |
| `sgfSqrt` | `sqrt` |
| `sgfSumAngle` (a + (b − c) × 65536) | `+-` with angle-scaled constants |
| `sgfEllipse` (c × √(1 − (a / b)²)) | chain: `*/ a a 1`, `*/ b b 1`, `+-`, `sqrt`, `*/ c g b` |

6. Handles: `pAdjustHandles` become XY or polar handles with ranges bound to the adjust guides; connection sites (`pConnectionSites`, `pConnectionSitesDir`) become connection sites with angles; without them, `cxk` 1 puts a site at the end of each segment and 3 at the middle of each side of the shape; the first `pInscribe` rectangle becomes the text rectangle (further rectangles are preserved).

Writing custom geometry is the inverse; model formulas without a binary equivalent (`pin`, `val` with non-constant arguments) are expanded into equivalent `sgf` chains.

### 6.5 Picture adjustments

- Brightness: `pictureBrightness` in [−0x8000, 0x8000] maps linearly to brightness in [−100000, 100000].
- Contrast: `pictureContrast` (0x10000 neutral) maps to contrast in [−100000, 100000]: a gain g up to 1 is g − 1 and a greater one 1 − 1 ÷ g (0x7FFFFFFF is 100000), on which 21 points converted by PowerPoint lie; the inverse uses the same curve.
- `fPictureGray` → grayscale; `fPictureBiLevel` → bi-level at 50%; `pictureTransparent` → color change from that color to fully transparent.
- Recolor (`RecolorInfoAtom`) → duotone when the recolor maps to two colors, otherwise color replacement with the original atom preserved for PPT.

### 6.6 Layout synthesis

1. Collect keys (master, `geom`, placeholder-type set) over all slides that have no round-trip layout.
2. For each key, create a layout of the type in table 5.2.3, named with PowerPoint's layout name for that type (for example "Title and Text", "Two Content", "Title Only", "Blank").
3. Title and footer placeholders (`dt`, `ftr`, `sldNum`) declare no bounds and inherit those of the master. Body placeholders follow the AutoLayout rules, measured with PowerPoint 16.0 build 20625: columns and rows split the master body rectangle with a gap of 96 master units, the first part rounded down; four objects use quadrants; a single object takes the union of the title and body rectangles; a vertical title takes the right quarter of that union and the vertical body the rest less the gap; on title slides both placeholders span 1/8 to 7/8 of the width, the title 0.163657 to 0.511806 and the subtitle 0.525232 to 0.766667 of the height.
4. Slides keep declared placeholder bounds only where they differ from the synthesized layout.

### 6.7 Legacy animation conversion

A team-authored table keyed by (`animEffect`, `animEffectDirection`) gives the model preset class, preset ID, subtype and duration; for example appear → entrance "Appear", fly from left → entrance "Fly In" from left, dissolve → entrance "Dissolve In", flash once → entrance "Flash Once". Effects that newer versions do not have (cut, cover, fade through black, uncover) become a plain appearance with the preset ID 0, as PowerPoint writes them. The evidence for each row is in [ppt-legacy-animation.md](../research/ppt-legacy-animation.md). Then:

- `orderID` gives the sequence order, and shapes with the same number keep the order of the drawing; a negative number means no animation; `fAutomatic` with `delayTime` (milliseconds) makes the effect start after the previous one with that delay, otherwise on click.
- `animBuildType` 1 animates the shape as a whole, or its text only when `fAnimateBackground` is not set and the shape has a fill or a line; 2–6 build the text by paragraphs of the levels 1–5, with one effect for each paragraph, in which `fAnimateBackground` adds the shape as a first step and `fReverse` reverses the order; `textBuildSubEffect` is the iteration by word or letter.
- `animAfterEffect` dim adds a color behavior to `dimColor`; hide adds a visibility set on the next click or immediately, as its value says.
- `soundIdRef` with `fSound` adds an audio node; `fPlay` adds a media play command; `oleVerb` adds an OLE verb command.

### 6.8 Save pipeline

1. Snapshot the model version and resolve save-time services ([01](01-architecture.md) section 3.2).
2. Plan: walk the model and choose each element's mapping, collecting losses (section 4.16); with `Fail`, stop here.
3. Allocate identifiers: persist IDs, `exObjId`s, sound IDs, shape IDs and clusters, font indexes, BLIP indexes.
4. Serialize persist objects in persist-ID order into a temporary blob (memory or spill file per the blob-store policy).
5. Write the `Pictures` stream, property sets, preserved root parts.
6. Apply encryption when requested ([32](32-security.md)).
7. Assemble the compound file with the deterministic writer of [06](06-packaging.md); deliver the report.

### 6.9 PowerPoint compatibility rules

| ID | Requirement | Pri | MS | Verify |
|---|---|---|---|---|
| FR-PPT-400 | The writer MUST put the text of placeholders and of other shapes in the client text box and MUST NOT write an `OutlineTextRefAtom`; on read, both forms MUST be accepted, and a placeholder that has both MUST use the client text box and report `PS2223`. | P0 | M5 | U, R |
| FR-PPT-401 | Every drawing MUST start with the patriarch group shape and, on slides with their own background, the background shape, in the order PowerPoint writes them. | P0 | M5 | R |
| FR-PPT-402 | Notes slides MUST contain a slide-image placeholder linked to their slide even when the model's notes slide has none, matching PowerPoint's expectation. | P1 | M5 | R |
| FR-PPT-403 | The writer MUST emit the eight-color scheme on every main master, content master, title master, notes page and slide (measured: PowerPoint writes it on every slide). | P0 | M5 | R |
| FR-PPT-404 | Files written by PowerSharp MUST open in PowerPoint 2016 or later and PowerPoint 2003 without repair prompts, and in LibreOffice Impress without errors (TR-PPT-003). | P0 | M5 | M, C |

## 7. Rendering rules

The PPT reader produces an ordinary model; rendering is chapter [24](24-scene-construction.md)'s. These rules fix how PPT-specific approximations render.

| ID | Requirement | Pri | MS | Verify |
|---|---|---|---|---|
| RR-PPT-001 | Rendering MUST use the mapped model values only; preserved PPT payloads (legacy 3D values, emboss flags, recolor atoms) MUST NOT influence rendering. | P0 | M5 | V |
| RR-PPT-002 | OLE objects, PICT pictures and controls from PPT MUST render their preview images; a missing preview MUST render the empty-object placeholder of [15](15-media-ole-ink-zoom.md). | P0 | M5 | V |
| RR-PPT-003 | Decks loaded from PPT MUST reach median SSIM ≥ 0.95 and p05 ≥ 0.90 against PowerPoint reference renders of the same files on the PPT visual corpus, measured with the harness of [36](36-testing-conformance.md). | P1 | M5 | V |
| RR-PPT-004 | A PPT written by PowerSharp and rendered by PowerPoint MUST match PowerSharp's render of the source model with median SSIM ≥ 0.95 on the PPTX-to-PPT visual corpus, excluding elements reported as lossy. | P1 | M5 | V |

## 8. Errors, limits and security

### 8.1 Requirements

| ID | Requirement | Pri | MS | Verify |
|---|---|---|---|---|
| FR-PPT-430 | `PptLimits` (part of the limits of [05](05-diagnostics-limits-resources.md)) MUST bound: record depth 64, record count 5,000,000, user edits 4096, persist objects 1,048,575, characters per text atom 16,777,216, shapes per drawing 100,000, group depth 64, BLIP entries 65,535, decompressed bytes per blob 1 GiB, ZLIB expansion ratio 1000:1, timing nodes per slide 100,000, timing depth 32, properties per property set 10,000. | P0 | M5 | U |
| FR-PPT-431 | No buffer MUST be allocated from a length field (`recLen`, `cbSave`, `cbSize`, array counts, string lengths) before the length is checked against the bytes remaining in its stream and the applicable limit. | P0 | M5 | U, F |
| FR-PPT-432 | ZLIB decompression of blips, OLE storages and the VBA storage MUST stop at the decompressed-size and ratio limits and raise `ResourceLimitExceededException` naming the limit. | P0 | M5 | U, F |
| FR-PPT-433 | ZIP payloads in round-trip records and `metroBlob` MUST be read with the OPC reader's limits on entry count, total size and ratio ([06](06-packaging.md)). | P0 | M5 | U, F |
| FR-PPT-434 | The reader and writer MUST honour cancellation at least once per persist object and once per 1,000 records. | P0 | M5 | U |
| FR-PPT-435 | Loading and saving MUST NOT execute VBA, OLE servers, ActiveX controls or programs named by actions, and MUST NOT fetch linked pictures, media or files. | P0 | M5 | A |
| FR-PPT-436 | Under fuzzing, the reader MUST fail only with `CorruptDocumentException`, `UnsupportedFormatException`, `EncryptedDocumentException`, `InvalidPasswordException`, `ResourceLimitExceededException` or `OperationCanceledException`, and MUST NOT hang or exceed the memory limit. | P0 | M5 | F |
| FR-PPT-437 | Errors from the compound-file layer MUST surface as `CorruptDocumentException` with `Format` = `Ppt` and the stream name. | P0 | M5 | U |

### 8.2 Diagnostic codes

| Code | Severity | Meaning |
|---|---|---|
| PS2201 | warning | `Current User` missing or invalid; user edit recovered by scanning |
| PS2202 | warning | User-edit chain cycle or overflow; directory built from the edits read |
| PS2203 | warning | Invalid persist directory entry or persist object kind mismatch; reference dropped |
| PS2204 | warning | Record length exceeds its parent or structure; record clamped or skipped |
| PS2205 | info | Unknown or misplaced record preserved |
| PS2206 | info | Unexpected record version, instance or duplicate property accepted |
| PS2207 | warning | Text style runs do not cover the text; runs repaired |
| PS2208 | warning | Broken slide, master or notes reference; default used or ID renumbered |
| PS2209 | warning | Missing or unreadable blip; empty picture placeholder |
| PS2210 | warning | Blip or storage decompression failed or size mismatch |
| PS2211 | info | Round-trip record or `metroBlob` checksum mismatch; binary data used |
| PS2212 | warning | Round-trip record content invalid; ignored |
| PS2213 | info | Layout, theme or derived master synthesized |
| PS2215 | warning | Extended timing invalid; legacy animation used |
| PS2218 | error | PowerPoint 95 (or older) file not supported |
| PS2219 | info | PICT picture kept without decoding |
| PS2220 | info | Incremental saves flattened into one user edit |
| PS2221 | warning | Scheme color index out of range |
| PS2223 | warning | Outline text reference or hyperlink location unresolved |
| PS2224 | warning | Invalid property in a property set skipped |
| PS2225 | warning | Table group could not be converted to a table |
| PS2226 | warning | Characters that text cannot hold were replaced with U+FFFD |
| PS2240 | info | Value clamped to the binary range (levels, sizes) |
| PS2241 | warning | Shape effect dropped or approximated |
| PS2242 | warning | Fill approximated |
| PS2243 | warning | Line approximated |
| PS2244 | warning | SmartArt written as shapes or picture |
| PS2245 | warning | Chart written as picture |
| PS2246 | warning | Media linked or reduced to poster frame |
| PS2247 | warning | Transition approximated |
| PS2248 | warning | Animation approximated |
| PS2249 | info | Table style flattened into direct formatting |
| PS2250 | warning | Text property dropped or approximated |
| PS2251 | info | Preset written as custom geometry |
| PS2253 | warning | Threaded comments flattened |
| PS2254 | warning | Sections dropped |
| PS2255 | info | Image converted to PNG |
| PS2256 | warning | Placeholder type mapped to nearest |
| PS2257 | warning | Hyperlink option dropped |
| PS2258 | warning | Embedded font dropped |
| PS2259 | warning | Custom XML part dropped |
| PS2260 | warning | Math written as picture |
| PS2261 | warning | Ink written as picture |
| PS2262 | warning | Zoom object written as picture |
| PS2263 | warning | 3D model or other graphic frame written as picture |
| PS2264 | info | Round-trip records disabled; theme features reduced to scheme colors and fonts |

## 9. Non-functional requirements

| ID | Requirement | Pri | MS | Verify |
|---|---|---|---|---|
| NFR-PPT-001 | Loading a 50-slide, 20 MB PPT (text, shapes, 40 pictures) MUST take under 250 ms after warm-up on the reference CI machine, excluding image decoding. | P1 | M5 | B |
| NFR-PPT-002 | Load-time managed memory MUST stay under 3× the `PowerPoint Document` stream size plus 16 MB, independent of `Pictures` stream size. | P1 | M5 | B |
| NFR-PPT-003 | Saving the same deck as PPT MUST take under 400 ms and allocate under 4× the output size, excluding image transcoding and save-time rendering services. | P1 | M5 | B |
| NFR-PPT-004 | Opening a PPT to read document properties only (`Inspect`) MUST read at most the property-set streams and the `Current User` stream and finish in under 10 ms. | P1 | M5 | B |
| NFR-PPT-005 | All PPT code MUST be NativeAOT and trimming compatible with zero warnings. | P0 | M5 | C |
| NFR-PPT-006 | Distinct presentations MUST load and save concurrently on different threads without shared mutable state. | P0 | M5 | U |

## 10. Test and acceptance

| ID | Requirement | Pri | MS | Verify |
|---|---|---|---|---|
| TR-PPT-001 | A licensed PPT corpus MUST cover files saved by PowerPoint 97, 2000, 2002, 2003, 2007, 2010, 2016 and 365, PowerPoint 2004 for Mac, and LibreOffice, including incremental saves, encryption, VBA, OLE, media, legacy and PP10 animation, WordArt, tables and every placeholder type ([36](36-testing-conformance.md), S36.02). | P0 | M5 | M |
| TR-PPT-002 | A record-dump tool (`PptDump`) MUST print the record tree and persist directory of any PPT, and round-trip tests MUST compare PPT → PPT output with the source at record level, allowing only the documented normalizations (single user edit, persist ID order, recomputed counts and hashes). | P0 | M5 | R |
| TR-PPT-003 | Every PPT written by the tests MUST open in PowerPoint (Windows CI runner) and LibreOffice without repair; failures MUST block the M5 exit. | P0 | M5 | C |
| TR-PPT-004 | PPT → model → PPTX MUST be compared with PowerPoint's own PPT → PPTX conversion of the same file, with a semantic XML diff limited to documented differences. | P1 | M5 | R |
| TR-PPT-005 | PPTX → PPT → PPTX MUST preserve every element not reported as lossy, and each reported loss MUST match the planned report. | P0 | M5 | R |
| TR-PPT-006 | Mapping tables (sections 5.2–5.7, adjust values, pattern masks, contrast curve, gradient angles, transition downgrades) MUST each have table-driven unit tests and corpus pairs (a shape drawn in PowerPoint, saved as PPT and as PPTX) verifying every row marked "verify". | P0 | M5 | U |
| TR-PPT-007 | Record-level fuzzing (header mutation, length mutation, persist directory corruption, ZLIB corruption) MUST run nightly with the harness of [36](36-testing-conformance.md) and keep a regression seed corpus. | P0 | M5 | F |
| TR-PPT-008 | Visual regression MUST compare PowerSharp renders of PPT corpus files with PowerPoint reference renders (RR-PPT-003, RR-PPT-004). | P1 | M5 | V |
| TR-PPT-009 | Known-answer tests MUST cover MD4 (RFC 1320 test suite), ZLIB blips and compressed storages, and LCID mapping. | P0 | M5 | U |
| TR-PPT-010 | The epic MUST NOT close until FR rows marked P0 and P1 pass, TR-PPT-002 to TR-PPT-005 are green on the corpus, fuzzing has run 72 hours without new crashes, and NFR-PPT-001 to NFR-PPT-004 hold. | P0 | M5 | M |

## 11. Feature coverage matrix

| Aspose.Slides type | PowerSharp equivalent | Requirements | Pri | Notes |
|---|---|---|---|---|
| `Export.IPptOptions`, `Export.PptOptions` | `PptSaveOptions` sealed record (section 3.3); the root CLSID setting is `RootStorageClassId` | IR-PPT-001, FR-PPT-005, FR-PPT-310..340, FR-PPT-350..371 | P1 | Adds round-trip, legacy-animation, compression, font, media-link and loss-policy settings; no interface per options type |
| `PptException` | `PowerSharpException`; PPT failures carry `Format` = `DocumentFormat.Ppt` and the stream, offset and record path | FR-PPT-383, FR-PPT-436, FR-PPT-437 | P0 | One exception hierarchy for all formats (01 §10) |
| `PptReadException` | `CorruptDocumentException` or `UnsupportedFormatException`, by cause | FR-PPT-381, FR-PPT-383, FR-PPT-436 | P0 | Recoverable problems are warnings (`PS22xx`), not exceptions |
| `PptCorruptFileException` | `CorruptDocumentException` | FR-PPT-383, FR-PPT-437 | P0 | Thrown only when no document container or usable persist directory exists |
| `PptUnsupportedFormatException` | `UnsupportedFormatException` with `PS2218` | FR-PPT-380, FR-PPT-381 | P1 | PowerPoint 95 and older; best-effort PowerPoint 95 read is P3 (FR-PPT-382) |
| `PptEditException` | No equivalent needed: model edits never fail for format reasons; an unavoidable loss under `ConversionLossPolicy.Fail` raises `FeatureNotSupportedException` at save | FR-PPT-351, FR-PPT-385 | P1 | Format-agnostic model (AP1) |

## 12. AI surface

PPT is a load and save format, so its agent surface is about knowing where a deck came from and what a PPT save would lose. Sessions open and save files through the tools of [39](39-ai-services-mcp.md); this chapter fixes the PPT parts of their schemas.

### 12.1 DeckView fields

| Detail level | Field | Content |
|---|---|---|
| `Outline` | `deck.sourceFormat` | `ppt`, `pps` or `pot` when loaded from PPT |
| `Full` | `deck.ppt.userEdits` | number of user edits in the source (incremental saves) |
| `Full` | `deck.ppt.roundTrip` | which round-trip sources were used: `theme`, `layouts`, `textStyles`, `timing`, `shapes` (counts) |
| `Full` | `deck.ppt.loadReport` | load-side `ConversionLoss` summary (code, feature, occurrences, first ref) |
| `Full` | element `legacy` | feature keys approximated on load for that element (for example `text.emboss`, `effect.legacy3d`) |

### 12.2 Operations and save options

| Operation | Parameters | Result | Errors |
|---|---|---|---|
| `previewConversion` | `format`: `ppt` \| `pps` \| `pot` (chapter 23 adds the ODF formats); `options`: `pptSaveOptions` object (optional) | read-only; the `ConversionReport` a save would produce, with refs | `PSA2201` unknown format, `PSA2202` invalid option |

`pptSaveOptions` (accepted by the save and export tools): `rootStorageClassId` (GUID string), `writeRoundTripRecords`, `writeLegacyAnimation`, `compressMetafiles`, `compressEmbeddedStorages`, `writeThumbnail`, `embedFonts`, `preserveDowngradedOoxml` (booleans), `lossPolicy` (`approximateAndReport` \| `dropAndReport` \| `fail`). Media-link handlers are host configuration, not agent input. A save with `lossPolicy` `fail` that would lose content returns `PSA2203` with the report and writes nothing.

### 12.3 Lint rules

Active when `LintOptions.TargetFormats` contains `Ppt`, `Pps` or `Pot`. A session has no save target, so the format of the source alone does not switch the rules on.

| Rule | Severity | Checks | Fix |
|---|---|---|---|
| PSL2201 | warning | An element would be lost or approximated with severity Major or DataLoss when saved as PPT (one finding per loss feature and element) | Keep PPTX, or accept; hint names the replacement written |
| PSL2202 | info | Paragraph levels deeper than 5 (threshold configurable) | Reduce the level; hint gives the count |
| PSL2203 | warning | Embedded video or non-WAV audio would become a poster frame | Configure media links on the host, or keep PPTX |

### 12.4 Requirements

| ID | Requirement | Pri | MS | Verify |
|---|---|---|---|---|
| FR-PPT-500 | `DeckView` MUST include `deck.sourceFormat` at `Outline` level and the `deck.ppt` object and element `legacy` markers at `Full` level, as in section 12.1. | P1 | M5 | U |
| FR-PPT-501 | `previewConversion` MUST have a JSON schema, a validator and an applier; it MUST NOT change the deck or its version and MUST return the same report as `PptConversion.Preview`. | P1 | M5 | U |
| FR-PPT-502 | The `pptSaveOptions` schema MUST mirror `PptSaveOptions` except host-only members, and invalid values MUST be rejected with `PSA2202` naming the JSON Pointer, the expected values and the value found. | P1 | M5 | U |
| FR-PPT-503 | A save requested with `lossPolicy` `fail` that would lose content MUST return `PSA2203` with the full report and MUST NOT write output. | P1 | M5 | U |
| FR-PPT-504 | Lint rules PSL2201–PSL2203 MUST run in the core package from the conversion planner (no rendering needed), with thresholds in `LintOptions` and positive and negative fixtures. | P1 | M5 | U |
| FR-PPT-505 | The `ConversionReport` JSON schema MUST be published with the other agent schemas ([38](38-ai-agent-interface.md) section 11), and every `PS22xx`, `PSA22xx` and `PSL22xx` code MUST have a catalog entry with remediation text. | P1 | M5 | C |

## 13. Open questions

1. Resolved: the color-scheme to theme-slot mapping (table 5.2.5) and the derived accents were measured with PowerPoint-converted pairs.
2. Slides with their own color scheme: derived masters (default, FR-PPT-063) or resolving colors to RGB on the slide. API review decides; derived masters keep theme semantics.
3. PowerPoint 95 detection signatures and whether `ReadBestEffort` is ever implemented. Proposed default: detect and reject only (P3). Owner decides. Tracked as D-053.
4. Custom XML (`MsoDataStore`) in PPT files: confirm the structure in the current Office specifications. Proposed default: preserve only. E22 decides.
5. Resolved: gradient angle and focus conventions are measured (section 6.3).
6. Converting embedded MS Graph and Excel chart OLE objects to native charts, and Equation Editor objects to math. Proposed default: P3, keep as OLE. Owner decides. Tracked as D-054.
7. Name and format of the private round-trip tag (FR-PPT-370). Proposed default: `___PowerSharp_OOXML`, ZIP with one part per element. API review decides. As built: 32 bytes of SHA-256 over the records of the slide without the tag, then an OPC package; the relationship of an element is named `shape{ID}_{ID of its group or 0}_{index}`, because the IDs of shapes in a PPT file change with a second save.
8. Transition downgrade table and legacy animation table (sections 5.7 and 6.7) are team-authored; E22 records the evidence for each row.
9. Resolved: the contrast of pictures follows a closed formula (section 6.5).
10. `Presentation.LoadReport` has two definitions: IR-PPT-004 here and IR-ODP-004 in [23](23-odp-io.md) make it a `ConversionReport`, while FR-PPTX-242 in [21](21-pptx-io.md) describes a `LoadReport` with repairs, preserved-part counts, lazy parts and timings. Proposed default: the property is a `ConversionReport` until the chapter 21 load report lands, then a `LoadReport` type that carries the conversion report as a member. Tracked as D-154.

