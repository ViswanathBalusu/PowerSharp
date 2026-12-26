# 23. OpenDocument presentation I/O

Status: Draft 0.1 · Area code: ODP · Epic: [E23](../backlog/E23-odp-io.md) · Depends on: [01](01-architecture.md), [05](05-diagnostics-limits-resources.md), [06](06-packaging.md), [07](07-document-model.md), [08](08-themes-styles.md), [09](09-shapes-geometry.md), [10](10-fill-line-effects-3d.md), [11](11-text-model.md), [12](12-fonts-text-layout.md), [13](13-tables.md), [14](14-pictures-imaging.md), [15](15-media-ole-ink-zoom.md), [16](16-charts-model-data.md), [19](19-math.md), [20](20-animation-transitions.md), [21](21-pptx-io.md), [22](22-ppt-binary-io.md), [32](32-security.md), [38](38-ai-agent-interface.md)

## 1. Scope

In scope: reading and writing OpenDocument presentations, translated to and from the format-agnostic model of [07](07-document-model.md):

- Packages (`.odp`) and templates (`.otp`): `mimetype`, `META-INF/manifest.xml`, `content.xml`, `styles.xml`, `meta.xml`, `settings.xml`, `Pictures/`, `Media/`, embedded object subdocuments (`Object N/`), replacement images (`ObjectReplacements/`), `Thumbnails/thumbnail.png`, embedded fonts, RDF metadata (`manifest.rdf`), and unknown files.
- Flat XML presentations (`.fodp`) with inline binary data and inline subdocuments.
- ODF 1.3 as the normative edition; ODF 1.0, 1.1 and 1.2 for reading; ODF 1.4, an OASIS Standard since 2025-10-06, as a target that is chosen (D-056).
- Pages, master pages, page layouts, presentation page layouts and placeholders; styles of the graphic, presentation, paragraph, text, drawing-page and table families with their properties and inheritance; list styles; default styles.
- Frames, basic shapes, paths, polygons, connectors, captions, measures, groups, custom shapes with `draw:enhanced-geometry` (equations, handles, glue points, text areas, preset name mapping to OOXML presets), fontwork, extrusion.
- Text, lists, fields and hyperlinks; tables and table templates; charts as embedded chart documents; images, SVG with raster fallback, media, OLE and embedded ODF objects; formula objects.
- SMIL animations and slide transitions with mapping tables for ODF preset identifiers and SMIL transition types.
- Notes, handouts, comments, document metadata, settings, presentation settings and custom shows.
- ODF encryption: legacy Blowfish CFB and AES-256-CBC with PBKDF2 (read), AES-256-CBC (write), AES-256-GCM with Argon2id once ODF 1.4 is published (P2), OpenPGP (P3). ODF document signatures: preserve, invalidate, verify (P2), sign (P3).
- Lossy mappings with structured conversion reports (the `ConversionReport` of [22](22-ppt-binary-io.md)), preservation of unknown ODF content, conformance validation against the ODF RelaxNG schemas, and the agent surface for ODF-specific capabilities.

Out of scope here, with pointers:

- ZIP container reading and writing, deterministic ZIP output, ZIP64 and archive limits: [06](06-packaging.md).
- Model semantics of shapes, text, tables, charts, timing, media: chapters [07](07-document-model.md)–[20](20-animation-transitions.md). This chapter defines only the mapping.
- XML-DSig and XAdES primitives used to verify ODF signatures: [32](32-security.md).
- MathML ↔ OMML conversion inside formula objects: [19](19-math.md).
- Decoding of the StarView Metafile (SVM) replacement format used by LibreOffice: not standardized; preserved only (open question 4).
- Spreadsheet and text subdocuments are kept as embedded objects, not converted.
- Cross-cutting document inspection, sanitization and security scanning: chapter 40.

## 2. Normative references

The newest published edition is normative and older editions are supported for reading (ADR-0008); E00 records the editions in `docs/standards/README.md`. ODF element and attribute names are cited with their namespace prefixes (`draw:custom-shape`) rather than clause numbers.

| Reference | Used for |
|---|---|
| OASIS Open Document Format for Office Applications (OpenDocument) Version 1.3, Part 1 (Introduction), Part 2 (Packages), Part 3 (OpenDocument Schema), Part 4 (Recalculated Formula), OASIS Standard 2021 | Normative package, manifest, encryption, signatures, schema, element and attribute semantics |
| ODF 1.3 RelaxNG schemas (`OpenDocument-v1.3-schema.rng`, `OpenDocument-v1.3-manifest-schema.rng`, `OpenDocument-v1.3-dsig-schema.rng`) | Conformance validation |
| ODF 1.2 (OASIS Standard 2011, ISO/IEC 26300:2015), ODF 1.1, ODF 1.0 | Reading older documents |
| ODF 1.4 (OASIS Standard, 2025-10-06) | Tracked: multi-stop gradients, AES-GCM, Argon2id and other additions |
| W3C XML Encryption Syntax and Processing 1.0 and 1.1 | Algorithm identifiers (`aes256-cbc`, `aes256-gcm`), padding |
| RFC 8018 (PKCS #5 v2.1, PBKDF2); RFC 9106 (Argon2) | Key derivation |
| FIPS 197 (AES); B. Schneier, "Description of a New Variable-Length Key, 64-Bit Block Cipher (Blowfish)", 1994 | Ciphers |
| RFC 9580 (OpenPGP) | ODF 1.3 OpenPGP encryption (P3) |
| W3C SMIL 3.0 (timing, animation, transition effects) | `anim:` and `smil:` attributes, transition taxonomy |
| SVG 1.1 Second Edition (path data, `svg:` attributes); XSL 1.1 (`fo:` attributes); XLink 1.0; DCMI Metadata Terms | Attribute value syntax |
| W3C MathML 3.0 | Formula objects (converted by [19](19-math.md)) |
| ECMA-376-1:2016; [MS-PPTX]; [MS-OI29500] | Target model semantics, `ST_ShapeType`, `ST_TextShapeType`, timing attribute names |
| PKWARE APPNOTE (ZIP), RFC 1951 (DEFLATE) | Package and per-file compression |

## 3. Concepts and model

### 3.1 Terms

| Term | Meaning |
|---|---|
| Package | ZIP archive with `mimetype` and `META-INF/manifest.xml`; a flat document is a single XML file with root `office:document` |
| Subdocument | A directory inside the package (`Object 1/`) holding an embedded ODF document (chart, formula, other) with its own `content.xml` and `styles.xml` |
| Style family | `style:family` value: `graphic`, `presentation`, `paragraph`, `text`, `drawing-page`, `table`, `table-column`, `table-row`, `table-cell`, `chart` |
| Common and automatic styles | Named styles in `office:styles` (user-visible) and generated styles in `office:automatic-styles` (one per distinct direct formatting) |
| Master page | `style:master-page`: background, background objects, placeholder frames and a notes page for slides that reference it |
| Presentation page layout | `style:presentation-page-layout`: a named list of `presentation:placeholder` boxes (an "AutoLayout"); ODF has no layout pages with shapes |
| Presentation class | `presentation:class` on a frame (`title`, `outline`, `subtitle`, `text`, `graphic`, `object`, `chart`, `table`, `orgchart`, `page`, `notes`, `handout`, `header`, `footer`, `date-time`, `page-number`) |
| Outline styles | Presentation styles named `<master>-title`, `<master>-subtitle`, `<master>-outline1` … `<master>-outline9`, `<master>-notes`, `<master>-background`, `<master>-backgroundobjects` that producers use as master text and object styles |
| Extended conformance | ODF documents with foreign elements and attributes (for example the `loext:` namespace); strict conformance allows none |

### 3.2 Invariants

- ODF style chains are resolved at load into declared model values, because the model (OOXML-shaped) has no named graphic or paragraph styles. Master outline styles become master text styles; everything else is flattened onto the element. The original style names are kept as ODF preserved data so an unchanged element is written back with the same style reference.
- Inherited values that the model can inherit (master text styles, placeholder geometry, master background) stay inherited (AP3).
- Each master page with its presentation page layout becomes a master plus layout; PowerSharp-written master pages carry round-trip markers that restore the original master and layout structure.
- Lengths convert exactly: every ODF length unit has an exact EMU factor (section 5.1), and writing uses `cm` with up to six decimals, which represents every EMU value exactly.
- Unknown elements, attributes and files are preserved with format `Odf` and re-emitted by the ODP writer; other writers drop them with `PS0102`.
- Reading never decodes picture, media, object or font payloads; they stay in the blob store.

### 3.3 API sketch

`LoadOptions.Odp` and `SaveOptions.Odp` carry these options, as `Pptx` does for its format. The format of the save decides on `Flat` and `Template`.

```csharp
namespace PowerSharp.Formats.Odf;

public sealed record OdpLoadOptions
{
    public bool UseRoundTripMarkers { get; init; } = true;       // regroup PowerSharp-written master pages
    public bool ReadExtensions { get; init; } = true;             // honour loext:/officeooo: attributes the mapping knows
    public UnitlessAngleMode UnitlessGradientAngles { get; init; } = UnitlessAngleMode.ByGenerator;
    public bool ReportConversion { get; init; } = true;
}

public enum UnitlessAngleMode { ByGenerator, Degrees, TenthsOfDegree }

public sealed record OdpSaveOptions
{
    public OdfVersion Version { get; init; } = OdfVersion.Odf13;
    public OdfExtensions Extensions { get; init; } = OdfExtensions.LibreOffice | OdfExtensions.PowerSharpRoundTrip;
    public bool Flat { get; init; } = false;                        // FODP
    public bool Template { get; init; } = false;                    // OTP
    public TableStyleOutput TableStyles { get; init; } = TableStyleOutput.TemplateAndDirect;
    public bool WriteThumbnail { get; init; } = true;               // needs a thumbnail service
    public bool WriteObjectReplacements { get; init; } = true;      // PNG replacement images for charts and objects
    public bool WriteSvgRasterFallback { get; init; } = true;       // PNG next to every SVG image
    public bool EmbedFonts { get; init; } = false;
    public OdfEncryptionOptions Encryption { get; init; } = new();  // used when the presentation has a password
    public ConversionLossPolicy LossPolicy { get; init; } = ConversionLossPolicy.ApproximateAndReport;
    public ConversionReportCollector? ReportCollector { get; init; }
}

public enum OdfVersion { Odf12, Odf13, Odf14 }                    // ODF 1.4 is an OASIS Standard since 2025-10-06

[Flags] public enum OdfExtensions { None = 0, LibreOffice = 1, PowerSharpRoundTrip = 2 }

public enum TableStyleOutput { TemplateAndDirect, DirectOnly }

public sealed record OdfEncryptionOptions
{
    public OdfCipher Cipher { get; init; } = OdfCipher.Aes256Cbc;   // Aes256Gcm requires Version = Odf14
    public int Pbkdf2Iterations { get; init; } = 100_000;           // 10_000..10_000_000
    public bool EncryptThumbnail { get; init; } = false;            // false: omit the thumbnail from encrypted output
}

public enum OdfCipher { Aes256Cbc, Aes256Gcm }

// Presentation.Load detects ODP, OTP and FODP; presentation.Save(path) maps .odp, .otp and .fodp.
// PptConversion.Preview (chapter 22) accepts DocumentFormat.Odp, Otp and Fodp.
```

| ID | Requirement | Pri | MS | Verify |
|---|---|---|---|---|
| IR-ODP-001 | `OdpLoadOptions`, `OdpSaveOptions` and `OdfEncryptionOptions` MUST be sealed records with the members and defaults of section 3.3, validated on construction (iteration count range, `Aes256Gcm` only with `Odf14`, `Flat` and `Template` mutually exclusive). | P0 | M5 | U, A |
| IR-ODP-002 | The ODP reader and writer MUST implement `IPresentationReader` and `IPresentationWriter` and register for `DocumentFormat.Odp`, `Otp` and `Fodp` in the static format table. | P0 | M5 | U |
| IR-ODP-003 | ODP conversions MUST report losses with the `ConversionReport` types of [22](22-ppt-binary-io.md), and `PptConversion.Preview` MUST accept the ODF formats. | P0 | M5 | U |
| IR-ODP-004 | `Presentation.LoadReport` MUST be filled for ODF sources when `ReportConversion` is set. | P1 | M5 | U |

## 4. Functional requirements

### 4.1 Packages and manifest

| ID | Requirement | Pri | MS | Verify |
|---|---|---|---|---|
| FR-ODP-001 | The reader MUST accept a ZIP package whose `mimetype` entry is `application/vnd.oasis.opendocument.presentation` (ODP) or `application/vnd.oasis.opendocument.presentation-template` (OTP). | P0 | M5 | U |
| FR-ODP-002 | A `mimetype` entry that is not first, is compressed, or carries an extra field MUST be accepted with `PS2301`; a missing `mimetype` MUST fall back to the manifest's root `manifest:media-type`. | P0 | M5 | U |
| FR-ODP-003 | The reader MUST parse `META-INF/manifest.xml` (`manifest:version`, `manifest:file-entry` with `manifest:full-path`, `manifest:media-type`, `manifest:version`, `manifest:size`, `manifest:preferred-view-mode`, `manifest:encryption-data`) and use media types to identify subdocuments and resources. | P0 | M5 | U |
| FR-ODP-004 | A missing manifest MUST be reconstructed from the ZIP entries with media types inferred from paths and content (`PS2302`); a listed file that is absent or a present file that is unlisted MUST be reported as `PS2303` and the file kept. | P0 | M5 | U, F |
| FR-ODP-005 | `content.xml`, `styles.xml`, `meta.xml` and `settings.xml` MUST be read in that dependency order (styles before content), each optional except `content.xml`. | P0 | M5 | U |
| FR-ODP-006 | `Pictures/`, `Media/` and other resource files MUST be registered in the blob store by path and content hash without reading their bytes during load. | P0 | M5 | B |
| FR-ODP-007 | Subdocument directories MUST be identified by the manifest entry for the directory (`Object 1/` with a chart, formula, text, spreadsheet, drawing or presentation media type) and read on demand. | P0 | M5 | U |
| FR-ODP-008 | `Thumbnails/thumbnail.png` MUST map to the presentation thumbnail. | P2 | M5 | U |
| FR-ODP-009 | `manifest.rdf` and other RDF metadata files, `Configurations2/`, `Basic/` and `Scripts/` content and any unrecognized file MUST be preserved with their manifest entries and rewritten by the ODP writer. | P1 | M5 | R |
| FR-ODP-010 | The writer MUST write `mimetype` first, stored without compression and without extra fields, followed by `META-INF/manifest.xml` and the other entries in a deterministic order (content, styles, meta, settings, manifest-listed resources sorted by path). | P0 | M5 | U, C |
| FR-ODP-011 | The written manifest MUST list every file and subdocument directory with its media type, the root entry with `manifest:version` equal to the written ODF version, and `manifest:size` and `manifest:encryption-data` for encrypted entries. | P0 | M5 | C |
| FR-ODP-012 | Resource file names MUST be deterministic: `Pictures/<first 16 hex digits of SHA-256>.<ext>`, `Media/<hash>.<ext>`, `Object <n>/` and `ObjectReplacements/Object <n>` numbered in document order. | P0 | M5 | U |

### 4.2 Flat ODP and templates

| ID | Requirement | Pri | MS | Verify |
|---|---|---|---|---|
| FR-ODP-020 | The reader MUST accept a flat document (root `office:document` with `office:mimetype` of the presentation or template type) containing `office:meta`, `office:settings`, `office:font-face-decls`, `office:styles`, `office:automatic-styles`, `office:master-styles` and `office:body`. | P0 | M5 | U |
| FR-ODP-021 | `office:binary-data` (base64) inside `draw:image`, `draw:fill-image`, `text:list-level-style-image` and `draw:object-ole` MUST be decoded into blobs in a streaming way, without materializing the whole base64 text. | P0 | M5 | U, B |
| FR-ODP-022 | Inline subdocuments (`draw:object` containing `office:document`) MUST be read like package subdocuments. | P1 | M5 | U |
| FR-ODP-023 | The flat writer MUST produce one XML document with inline base64 binary data (76-character lines), inline subdocuments, and the same content as the package writer. A relative address in a package starts at the package, so a file beside it is `../name`; in a flat document it starts at the folder of the document. In a subdocument, automatic styles that styles.xml and content.xml have alike are written once, and a differing one of styles.xml gets another name. | P1 | M5 | U, C |
| FR-ODP-024 | OTP templates MUST load like ODP and be marked as templates in the model; saving as OTP MUST write the template media type in `mimetype` and the manifest root entry. | P1 | M5 | U |

### 4.3 XML processing, versions and preservation

| ID | Requirement | Pri | MS | Verify |
|---|---|---|---|---|
| FR-ODP-030 | XML MUST be read with the hardened reader settings of [06](06-packaging.md) (no DTD processing, no external entities, depth and size limits) through `XmlReader`, never a DOM. | P0 | M5 | U, F |
| FR-ODP-031 | `office:version` values 1.0, 1.1, 1.2, 1.3 and 1.4 MUST be read (1.4 because the reader follows the newest edition, ADR-0008; writing 1.4 stays with D-056); a missing version MUST be treated as 1.1 and a malformed one as 1.1 with `PS2308`; a newer version MUST be read best effort with `PS2304`. | P0 | M5 | U |
| FR-ODP-032 | Namespaces MUST be matched by URI, not prefix; the OpenOffice.org 1.x namespaces (`http://openoffice.org/2000/...`) MUST be recognized as legacy and reported as unsupported (`UnsupportedFormatException`). | P0 | M5 | U |
| FR-ODP-033 | Elements and attributes in foreign namespaces, and ODF elements the mapping does not consume, MUST be preserved as `Odf` payloads anchored to the nearest model node with their namespace declarations, reported once per element name as `PS2305` (info). | P0 | M5 | R |
| FR-ODP-034 | `loext:`, `officeooo:`, `drawooo:` and `tableooo:` attributes that this chapter maps MUST be honoured when `ReadExtensions` is set and preserved otherwise. | P1 | M5 | U |
| FR-ODP-035 | `xml:id` and `draw:id` MUST be used to resolve references (connector endpoints, animation targets, list continuation); a duplicate ID MUST keep the first and report `PS2306`. | P0 | M5 | U |
| FR-ODP-036 | `meta:generator` MUST be recorded for producer-specific interpretations (FR-ODP-171) and exposed in `DeckView`. | P1 | M5 | U |

### 4.4 Styles

| ID | Requirement | Pri | MS | Verify |
|---|---|---|---|---|
| FR-ODP-050 | The reader MUST index common styles, automatic styles of `styles.xml` and `content.xml` (each scoped to its file), default styles (`style:default-style`) and font-face declarations before mapping content. | P0 | M5 | U |
| FR-ODP-051 | Style resolution MUST follow `style:parent-style-name` chains to the family's default style; a missing parent MUST be reported as `PS2306` and a cycle as `PS2307`, both resolving against the default style. | P0 | M5 | U, F |
| FR-ODP-052 | Property resolution MUST merge per property (not per property element): a property absent from a style takes the parent's value. | P0 | M5 | U |
| FR-ODP-053 | Graphic and presentation styles of a shape MUST be resolved (presentation style first, then graphic style, then the frame's automatic style, as the shape's attributes reference them) and emitted as declared shape properties wherever the resolved value differs from what the model would inherit. | P0 | M5 | U, V |
| FR-ODP-054 | Paragraph and text styles (including `text:class-names` and `text:cond-style-name` where present) MUST be resolved into declared paragraph and run properties wherever they differ from the inherited model value. | P0 | M5 | U |
| FR-ODP-055 | Master outline styles (`<master>-title`, `-subtitle`, `-outline1` … `-outline9`, `-notes`) MUST become the master's title style, body levels 1–9, the title layout's subtitle list style and the notes body style; `<master>-background` MUST become the master background and `<master>-backgroundobjects` the default formatting of master background objects. | P0 | M5 | U, R |
| FR-ODP-056 | The default graphic style MUST supply the effective defaults used when deciding what to declare (FR-ODP-053) and MUST be written back unchanged on ODP save. | P0 | M5 | U |
| FR-ODP-057 | Font-face declarations (`style:name`, `svg:font-family`, `style:font-family-generic`, `style:font-pitch`, `style:font-charset`) MUST resolve `style:font-name`, `style:font-name-asian` and `style:font-name-complex` references to typefaces with generic family and pitch hints. | P0 | M5 | U |
| FR-ODP-058 | The style name used by each element MUST be kept as preserved data so the ODP writer reuses it when the element's resolved properties are unchanged. | P1 | M5 | R |
| FR-ODP-059 | Data styles (`number:date-style`, `number:time-style`) referenced by date and time fields MUST be parsed to select the nearest model date format (FR-ODP-206). | P1 | M5 | U |

### 4.5 Pages, master pages, layouts and placeholders

| ID | Requirement | Pri | MS | Verify |
|---|---|---|---|---|
| FR-ODP-080 | Each `draw:page` of `office:presentation` MUST become a slide in document order; `draw:name` MUST become the slide name unless it matches the producer default pattern `page<n>`, in which case it MUST be kept only as preserved data. | P0 | M5 | U |
| FR-ODP-081 | `draw:master-page-name` MUST select the slide's master; an unknown name MUST use the first master page with `PS2309`. | P0 | M5 | U |
| FR-ODP-082 | The page's drawing-page style MUST map its fill properties to the slide background; `presentation:background-visible` false without an own fill MUST map to a background with no fill. | P0 | M5 | U, V |
| FR-ODP-083 | `presentation:background-objects-visible` false MUST map to "do not show master shapes"; `presentation:visibility` `hidden` MUST map to a hidden slide. | P0 | M5 | U |
| FR-ODP-084 | `presentation:display-header`, `display-footer`, `display-page-number` and `display-date-time` MUST map to the slide's headers-and-footers visibility. | P1 | M5 | U |
| FR-ODP-085 | Each `style:master-page` MUST become a master: `style:display-name` (or `style:name`) as its name, the page layout's `fo:page-width` and `fo:page-height` as slide size (the first master page's size wins; a differing size reports `PS2338`), `style:first-page-number` as the first slide number, the drawing-page style as background, background objects as master shapes and placeholder frames as master placeholders. | P0 | M5 | U, R |
| FR-ODP-086 | For each (master page, `presentation:presentation-page-layout-name`) pair used by slides, the reader MUST create a layout whose type comes from the placeholder kinds (table 5.2), whose placeholder bounds come from the `presentation:placeholder` boxes (lengths or percentages of the page) or, when absent, from the master placeholders through the AutoLayout rules shared with [22](22-ppt-binary-io.md), and report `PS2310` (info). | P0 | M5 | U, V |
| FR-ODP-087 | Slide frames with `presentation:class` MUST become placeholders linked to the layout placeholder of the same type and ordinal; without `presentation:user-transformed` true, their bounds MUST stay inherited; `presentation:placeholder` true MUST make them empty placeholders. | P0 | M5 | U, R |
| FR-ODP-088 | `presentation:class` values MUST map to placeholder types by table 5.2; `title` frames on title layouts MUST map to centered titles. | P0 | M5 | U |
| FR-ODP-089 | Enhancement: master pages carrying PowerSharp round-trip markers (`ps:master-id`, `ps:layout-id`, `ps:layout-shape`, namespace `urn:powersharp:odf:2026`) MUST be regrouped into one master per master ID with one layout per master page, restoring layout shapes, when `UseRoundTripMarkers` is set. The markers are also `ps:placeholder`, `ps:order`, `ps:layout-type`, `ps:master-name`, `ps:layout-name`, `ps:text-box`, `ps:text` (the text of a footer or header of a master where ODF has only the field), `ps:additive` and `ps:duration` (animation), and the elements `ps:master-shapes` and `ps:slide-shapes`. | P1 | M5 | R |
| FR-ODP-090 | Without markers, each master page MUST become one master with the layouts its slides use; the result MUST render identically to the source (verified by TR-ODP-008). | P0 | M5 | V |
| FR-ODP-091 | Placeholders that a slide uses but its layout lacks MUST be added to the synthesized layout; a placeholder that cannot be matched by type MUST become an ordinary shape and report `PS2311`. | P1 | M5 | U |
| FR-ODP-092 | `draw:layer-set` layers MUST map: shapes on layers with `draw:display` `none` become hidden shapes, shapes on protected layers get position and size locks; layer names are preserved. | P2 | M5 | U |

### 4.6 Shapes and frames

| ID | Requirement | Pri | MS | Verify |
|---|---|---|---|---|
| FR-ODP-110 | Shapes MUST be ordered by `draw:z-index` when present and by document order otherwise, ties by document order. | P0 | M5 | U |
| FR-ODP-111 | Common shape attributes MUST map: `svg:x`, `svg:y`, `svg:width`, `svg:height` and `draw:transform` to the transform (section 6.3), `draw:name` to the name, `svg:title` and `svg:desc` to the alternative-text title and description. | P0 | M5 | U |
| FR-ODP-112 | `draw:transform` lists (`rotate`, `translate`, `scale`, `skewX`, `skewY`, `matrix`) MUST be decomposed by section 6.3 with ODF's counterclockwise rotation sense; skew MUST be dropped with `PS2317` and the original transform preserved. | P0 | M5 | U, V |
| FR-ODP-113 | Shape IDs MUST be allocated deterministically per slide in document order; `xml:id` and `draw:id` values MUST be kept in a reference table; a PowerSharp `ps:shape-id` marker MUST restore the original ID when unique. | P0 | M5 | U |
| FR-ODP-114 | `draw:rect` MUST become `rect`, or `roundRect` with the adjust value from `draw:corner-radius` relative to the shorter side. | P0 | M5 | U |
| FR-ODP-115 | `draw:ellipse` and `draw:circle` MUST map `draw:kind` `full`, `section`, `cut` and `arc` to `ellipse`, `pie`, `chord` and `arc` with angles from `draw:start-angle` and `draw:end-angle` converted from counterclockwise degrees. | P0 | M5 | U |
| FR-ODP-116 | `draw:line` MUST become a straight connector without connections, with flips from the endpoint order. | P0 | M5 | U |
| FR-ODP-117 | `draw:polyline` and `draw:polygon` (`svg:points` in `svg:viewBox` units) MUST become open and closed custom geometry scaled to the frame. | P0 | M5 | U |
| FR-ODP-118 | `draw:regular-polygon` (`draw:corners`, `draw:concave`, `draw:sharpness`) MUST become the matching preset (`triangle`, `pentagon`, `hexagon`, `octagon`, `star4` … `star12` where the inner-radius ratio matches within 1%) and custom geometry otherwise. | P1 | M5 | U |
| FR-ODP-119 | `draw:path` (`svg:d`, `svg:viewBox`) MUST become custom geometry through an SVG path parser covering every command in absolute and relative form, converting elliptical arcs to model arcs. | P0 | M5 | U, V |
| FR-ODP-120 | `draw:connector` MUST become a connector: `draw:type` `standard`, `lines`, `line` and `curve` to `bentConnector3`, `bentConnector3` (approximated), `straightConnector1` and `curvedConnector3`; `draw:start-shape`/`end-shape` and `draw:start-glue-point`/`end-glue-point` to connections (default glue points 0–3 mapped to connection sites by table 5.3); `draw:line-skew` to adjust values where they correspond. | P1 | M5 | U, V |
| FR-ODP-121 | `draw:caption` MUST become `wedgeRectCallout` or `wedgeRoundRectCallout` with adjust values from `draw:caption-point-x`/`y`; line-type captions MUST become `borderCallout1` with the leader from the caption properties (approximated, `PS2331`). | P2 | M5 | U |
| FR-ODP-122 | `draw:measure` MUST become a group of connector lines and a text box with the formatted measurement (unit, decimals and placement from the measure properties), reported as `PS2331`, with the original preserved for ODP. | P2 | M5 | U |
| FR-ODP-123 | `draw:g` MUST become a group whose bounds are the union of its children and whose child space equals page space. | P0 | M5 | U |
| FR-ODP-124 | `draw:frame` MUST be mapped by its first supported child (`draw:text-box`, `draw:image`, `draw:object`, `draw:object-ole`, `draw:plugin`, `table:table`); further children MUST be kept as fallbacks (SVG and raster image pairs, object replacement images); `draw:applet` and `draw:floating-frame` MUST be preserved and reported as `PS2332`. | P0 | M5 | U |
| FR-ODP-125 | Text-box frame properties `fo:min-height`, `fo:min-width`, `fo:max-height`, `fo:max-width` and `draw:corner-radius` MUST map to autofit and geometry; `draw:chain-next-name` chains MUST keep text in the first box and report `PS2325`. | P1 | M5 | U |
| FR-ODP-126 | Form controls (`draw:control`) and 3D scenes (`dr3d:scene`) MUST be preserved, rendered as placeholders, and reported as `PS2332` and `PS2330`. | P2 | M5 | U |
| FR-ODP-127 | `draw:page-thumbnail` on notes and handout pages MUST become slide-image placeholders. | P0 | M5 | U |
| FR-ODP-128 | `draw:a` around a shape MUST become the shape's click hyperlink. | P1 | M5 | U |
| FR-ODP-129 | Shape event listeners (`presentation:event-listener` with `script:event-name` `dom:click`, `presentation:action`, `xlink:href`, `presentation:verb`, `presentation:sound`) MUST map to click actions by table 5.6. | P1 | M5 | U |
| FR-ODP-130 | Shape glue points (`draw:glue-point`: `draw:id`, `svg:x`, `svg:y`, `draw:escape-direction`) MUST become connection sites of custom geometry and map to the nearest preset site for preset shapes. | P2 | M5 | U |
| FR-ODP-131 | `style:protect` (`position`, `size`, `content`) MUST map to move, resize and text-edit locks. | P2 | M5 | U |

### 4.7 Custom shapes and enhanced geometry

| ID | Requirement | Pri | MS | Verify |
|---|---|---|---|---|
| FR-ODP-140 | `draw:type` MUST be resolved in this order: `ooxml-<name>` to that preset with `draw:modifiers` as OOXML adjust values; `mso-spt<n>` through the `MSOSPT` table of [22](22-ppt-binary-io.md) with binary adjust conversion; a name in the team-authored preset table of section 5.4 with its adjust conversion; otherwise custom geometry from the enhanced path (`PS2313` for unknown names). | P0 | M5 | U, V |
| FR-ODP-141 | When a preset mapping's adjust conversion is marked approximate, the reader MUST use custom geometry from the enhanced path and keep the preset name as preserved data. | P0 | M5 | U |
| FR-ODP-142 | `draw:enhanced-path` MUST be parsed with `svg:viewBox` as coordinate space, every command (`M`, `L`, `C`, `Z`, `N`, `F`, `S`, `T`, `U`, `A`, `B`, `W`, `V`, `X`, `Y`, `Q`) and every parameter form (number, `$n`, `?name`, constants) per section 6.4. | P0 | M5 | U |
| FR-ODP-143 | `draw:equation` formulas MUST be parsed (functions `abs`, `sqrt`, `sin`, `cos`, `tan`, `atan`, `atan2`, `min`, `max`, `if`; operators `+ − * /`; unary minus; parentheses; constants `pi`, `left`, `top`, `right`, `bottom`, `xstretch`, `ystretch`, `hasstroke`, `hasfill`, `width`, `height`, `logwidth`, `logheight`) into model guides; an invalid formula MUST evaluate to 0 with `PS2312`. | P0 | M5 | U, F |
| FR-ODP-144 | `draw:handle` MUST map `draw:handle-position`, x and y ranges, `draw:handle-polar`, radius ranges, `draw:handle-switched` and the mirror flags to handles. `draw:handle` of ODF 1.4 requires `draw:handle-position-x` and `-y`: both forms are written, and either is read. | P1 | M5 | U |
| FR-ODP-145 | `draw:text-areas` MUST supply the text rectangle; `draw:text-rotate-angle` MUST map to text rotation; `draw:mirror-horizontal` and `draw:mirror-vertical` MUST map to flips. | P0 | M5 | U |
| FR-ODP-146 | Fontwork (`draw:text-path` true with a `fontwork-*` type) MUST map to text warps by table 5.4; `draw:text-path-mode`, `draw:text-path-scale` and `draw:text-path-same-letter-heights` MUST be approximated and preserved. | P1 | M5 | U, V |
| FR-ODP-147 | `draw:glue-points` with `draw:glue-point-type` and leaving directions MUST map to connection sites. | P2 | M5 | U |
| FR-ODP-148 | `draw:path-stretchpoint-x` and `draw:path-stretchpoint-y` MUST be applied while generating the custom geometry for the current frame size, and preserved; the result is reported as `PS2339` because the model scales paths uniformly. | P2 | M5 | U |
| FR-ODP-149 | Extrusion attributes (`draw:extrusion`, depth, rotation, viewpoint, color, lights, shininess, metal, projection, shade mode) MUST map to the nearest 3D settings of [10](10-fill-line-effects-3d.md) and be preserved. | P2 | M5 | U, V |

### 4.8 Fill, stroke, shadow and effects

| ID | Requirement | Pri | MS | Verify |
|---|---|---|---|---|
| FR-ODP-160 | `draw:fill` `none`, `solid`, `gradient`, `hatch` and `bitmap` MUST map to no fill, solid, gradient, pattern and picture fills; `draw:fill-color` and `draw:opacity` (percent) MUST give color and alpha. | P0 | M5 | U, V |
| FR-ODP-161 | `draw:gradient` (`draw:style` `linear`, `axial`, `radial`, `ellipsoid`, `square`, `rectangular`; start and end colors and intensities; `draw:angle`; `draw:border`; `draw:cx`, `draw:cy`) MUST map to gradients by section 6.6. | P0 | M5 | U, V |
| FR-ODP-162 | `draw:gradient-step-count` greater than 0 MUST be emulated with duplicated stops producing the same bands and reported as `PS2314`. | P2 | M5 | U, V |
| FR-ODP-163 | Transparency gradients (`draw:opacity-name` referencing `draw:opacity` with style, start, end, angle, border and center) MUST combine with the color stops into per-stop alpha by section 6.6. | P1 | M5 | U, V |
| FR-ODP-164 | Multi-stop gradients (`loext:gradient-stop` children, and the ODF 1.4 form once standardized) MUST map to full stop lists. | P1 | M5 | U |
| FR-ODP-165 | `draw:hatch` (`draw:style` single, double, triple; color; distance; rotation) with `draw:fill-hatch-solid` MUST map to the nearest preset pattern by table 5.5 with the hatch color as foreground and the fill color (or none) as background, reported as `PS2315`, with the hatch preserved. | P1 | M5 | U, V |
| FR-ODP-166 | Bitmap fills (`draw:fill-image-name` with `style:repeat`, `draw:fill-image-width`/`height`, `draw:fill-image-ref-point`, `draw:fill-image-ref-point-x`/`y`, `draw:tile-repeat-offset`) MUST map to stretched or tiled picture fills with scale, offset and alignment. | P0 | M5 | U, V |
| FR-ODP-167 | "Use slide background" fills (`draw:fill-use-slide-background`, or its LibreOffice extension form) MUST map to the shape's use-background-fill flag. | P2 | M5 | U |
| FR-ODP-168 | Stroke properties MUST map: `draw:stroke` none, solid or dash; `svg:stroke-width` (0 as the thinnest line); `svg:stroke-color`; `svg:stroke-opacity`; `draw:stroke-linejoin` (`miter`, `round`, `bevel`; `middle` approximated as miter; `none` as bevel); `svg:stroke-linecap` (`butt`, `square`, `round` to flat, square, round). | P0 | M5 | U, V |
| FR-ODP-169 | `draw:stroke-dash` (`draw:style`, `draw:dots1`, `dots1-length`, `dots2`, `dots2-length`, `draw:distance`, lengths absolute or percent of line width) MUST map to the preset dash whose ratios match within 5%, and otherwise to a custom dash in percent of line width; `round` style MUST set round caps. | P0 | M5 | U, V |
| FR-ODP-170 | Line markers (`draw:marker-start`/`end` with width and center, referencing `draw:marker` `svg:viewBox` and `svg:d`) MUST map to arrowhead type by the marker recognition table 5.5 and to width and length classes from the marker width relative to the line width; unrecognized markers MUST map to `triangle` with `PS2316`. | P1 | M5 | U, V |
| FR-ODP-171 | Unitless angles in `draw:gradient`, `draw:opacity` and `draw:hatch` MUST follow `UnitlessGradientAngles`: `ByGenerator` interprets them as tenths of a degree for producers in the team-authored producer table (OpenOffice.org and LibreOffice lineage) and as degrees otherwise, reporting `PS2337` (info); explicit `deg`, `rad` and `grad` units MUST always be honoured. | P0 | M5 | U |
| FR-ODP-172 | Shadows (`draw:shadow`, `draw:shadow-offset-x`/`y`, `draw:shadow-color`, `draw:shadow-opacity`, and the blur radius from the standard or `loext:` attribute) MUST map to an outer shadow with distance and direction computed from the offsets. | P0 | M5 | U, V |
| FR-ODP-173 | Glow and soft edges (`loext:glow-radius`, `loext:glow-color`, `loext:glow-transparency`, `loext:softedge-radius`, or ODF 1.4 equivalents) MUST map to glow and soft-edge effects. | P1 | M5 | U, V |
| FR-ODP-174 | Text-area properties of graphic styles MUST map: `draw:textarea-horizontal-align` to anchor centering, `draw:textarea-vertical-align` to anchor (`justify` approximated as top), `fo:padding-*` to insets, `draw:auto-grow-height`/`width` to shape autofit, `draw:fit-to-size` and `style:shrink-to-fit` to normal autofit (glyph stretching approximated, `PS2325`), `fo:wrap-option` to wrapping and `style:writing-mode` to text direction. Shrinking text on overflow is written as `draw:fit-to-size="false"` with `style:shrink-to-fit="true"`, because `draw:fit-to-size="shrink-to-fit"` is in no ODF schema. | P0 | M5 | U, V |
| FR-ODP-175 | `draw:ole-draw-aspect`, `draw:visible-area-*` and floating-frame display properties MUST be preserved; draw aspect 4 MUST set "display as icon". | P2 | M5 | U |

### 4.9 Text

| ID | Requirement | Pri | MS | Verify |
|---|---|---|---|---|
| FR-ODP-190 | Text bodies MUST come from `draw:text-box` in frames and from text children of shapes (`text:p`, `text:list` in custom shapes, rectangles, ellipses, paths and the like). | P0 | M5 | U |
| FR-ODP-191 | `text:p` MUST become a paragraph and `text:h` a paragraph without heading semantics; ODF white-space processing MUST be applied (collapsing space runs, `text:s` counts, removing leading spaces of a paragraph). | P0 | M5 | U |
| FR-ODP-192 | `text:list`, `text:list-item` and `text:list-header` nesting MUST give paragraph levels 1–10 (level 10 written as 9 with `PS2326`); list headers MUST suppress bullets; `text:start-value`, `text:continue-numbering` and `text:continue-list` MUST produce declared start numbers wherever the model's natural continuation differs. | P0 | M5 | U |
| FR-ODP-193 | `text:span`, `text:s`, `text:tab` and `text:line-break` MUST map to runs, spaces, tabs and line breaks; bookmarks, `text:meta`, `text:note` and ruby annotations MUST be preserved (ruby base text kept, `PS2325`); `text:soft-page-break` MUST be ignored. | P0 | M5 | U |
| FR-ODP-194 | `text:a` MUST become a run hyperlink: external URIs as links, `#<page name>` as a jump to that slide, `office:title` as tooltip and `office:target-frame-name` preserved. | P0 | M5 | U |
| FR-ODP-195 | Paragraph properties MUST map: `fo:text-align` (start, end, left, right, center, justify, resolved against the writing direction), `fo:text-align-last` justify to distributed, `fo:margin-left`/`right`, `fo:text-indent`, `fo:margin-top`/`bottom`, `fo:line-height` (percent or length), `style:line-height-at-least` and `style:line-spacing` (approximated, `PS2325`), `style:tab-stops` (positions converted from margin-relative to text-box-relative), `style:tab-stop-distance`, `style:writing-mode`, `style:punctuation-wrap` and `style:line-break`. | P0 | M5 | U, R |
| FR-ODP-196 | Text properties MUST map: font names (Latin, Asian, complex), `fo:font-size` (points or percent of the parent), `fo:font-weight` (600 and above as bold), `fo:font-style`, underline style, type, width and color (table 5.7), line-through style and type, `fo:color`, `style:use-window-font-color`, `fo:font-variant` small caps, `fo:text-transform` uppercase, `style:text-position`, `fo:letter-spacing`, `style:letter-kerning`, `fo:language`/`fo:country`/`fo:script` as BCP 47, `fo:background-color` as highlight, `fo:text-shadow`, `style:text-outline`, and character opacity. | P0 | M5 | U, R |
| FR-ODP-197 | Text properties without a model equivalent (`fo:text-transform` lowercase and capitalize, `style:font-relief`, `style:text-scale`, `style:text-rotation-angle`, `style:text-emphasize`, `style:text-combine`, Asian and complex font sizes that differ from the Latin size, paragraph `fo:background-color`) MUST be preserved and reported as `PS2325`. | P1 | M5 | U |
| FR-ODP-198 | List styles MUST map per level (1–10): bullet levels (`text:bullet-char`, `text:bullet-relative-size`, bullet font and color) to character bullets; number levels (`style:num-format`, `style:num-prefix`, `style:num-suffix`, `text:start-value`) to auto-numbering by table 5.8 (`text:display-levels` above 1 approximated with `PS2326`); image levels (`xlink:href` or binary data, size) to picture bullets; level indents by section 6.7. A level without a label is written as a number level with an empty `style:num-format`; ODF has no element for it. | P0 | M5 | U, R |
| FR-ODP-199 | List styles inside master presentation styles MUST become the master body levels' bullets. | P0 | M5 | U |
| FR-ODP-200 | `text:page-number` MUST become a slide-number field; `text:page-count` and document-information fields (`text:title`, `text:subject`, `text:author-name`, `text:file-name`, `text:user-defined` and similar) MUST become their current text with the field preserved (`PS2325`). | P0 | M5 | U |
| FR-ODP-201 | `presentation:date-time`, `presentation:header` and `presentation:footer` fields and the declarations they use (`presentation:date-time-decl`, `header-decl`, `footer-decl` selected by `presentation:use-*-name` on the page) MUST map to the slide's headers-and-footers texts, fixed or automatic date and format. | P1 | M5 | U |
| FR-ODP-202 | `text:date` and `text:time` with `text:fixed` true MUST become plain text; otherwise date-time fields with the format of FR-ODP-206. | P1 | M5 | U |
| FR-ODP-206 | Date and time fields MUST select the model date format whose components (weekday, day, month name or number, year digits, time parts) best match the referenced data style, keeping the data style as preserved data. | P1 | M5 | U |
| FR-ODP-207 | Empty paragraphs MUST keep their run properties as end-of-paragraph properties. | P0 | M5 | U |

### 4.10 Tables

| ID | Requirement | Pri | MS | Verify |
|---|---|---|---|---|
| FR-ODP-230 | `table:table` inside `draw:frame` MUST become a table graphic frame; `table:name` MUST name the frame when the frame has no name. | P0 | M5 | U |
| FR-ODP-231 | `table:table-column` (with `table:number-columns-repeated`) and column styles (`style:column-width`) MUST give the grid columns. | P0 | M5 | U |
| FR-ODP-232 | `table:table-row` (with `table:number-rows-repeated`) and row styles (`style:row-height`, `style:min-row-height`) MUST give rows and heights. | P0 | M5 | U |
| FR-ODP-233 | `table:table-cell` with `table:number-columns-spanned`, `table:number-rows-spanned` and `table:number-columns-repeated`, and `table:covered-table-cell`, MUST give cells, merges and covered cells; rows with fewer cells than the grid MUST be padded with empty cells and report `PS2327`. | P0 | M5 | U, F |
| FR-ODP-234 | Cell styles MUST map `style:vertical-align`, `fo:border*` and `style:border-line-width*` (width, style, color; `double` as a double compound line), `fo:padding*`, `style:writing-mode`, cell fills from `style:graphic-properties` (or `fo:background-color`) and default paragraph and text properties to cell properties. | P0 | M5 | U, V |
| FR-ODP-235 | `table:template-name` with the `table:use-first-row-styles`, `use-last-row-styles`, `use-first-column-styles`, `use-last-column-styles`, `use-banding-rows-styles` and `use-banding-columns-styles` flags MUST map to a table style built from the `table:table-template` parts (first and last row and column, body, odd and even rows and columns, background) with the matching style options. | P1 | M5 | U |
| FR-ODP-236 | Table templates MUST be collected once per document into the presentation's table styles, deduplicated by name. | P1 | M5 | U |

### 4.11 Images, media, embedded objects and fonts

| ID | Requirement | Pri | MS | Verify |
|---|---|---|---|---|
| FR-ODP-250 | `draw:image` with a package `xlink:href` MUST become a picture referencing the blob; an external URI MUST become a linked picture resolved only through `IResourceResolver`. | P0 | M5 | U |
| FR-ODP-251 | A frame holding an SVG `draw:image` followed by a raster `draw:image` MUST become an SVG picture with that raster fallback. | P0 | M5 | U |
| FR-ODP-252 | Picture properties MUST map: `fo:clip` (`rect(top, right, bottom, left)` against the image's natural size, from its header resolution or 96 DPI) to crop fractions; `draw:luminance` and `draw:contrast` to brightness and contrast; `draw:color-mode` `greyscale`, `mono` and `watermark` to grayscale, bi-level 50% and washout (brightness +70%, contrast −70%); `draw:image-opacity` to alpha; `style:mirror` to flips; `draw:gamma`, `draw:red`/`green`/`blue` and `draw:color-inversion` preserved and reported as `PS2325`. | P0 | M5 | U, V |
| FR-ODP-253 | Image formats MUST be identified by content sniffing ([14](14-pictures-imaging.md)), not by extension or manifest media type. | P0 | M5 | U |
| FR-ODP-254 | `draw:plugin` MUST become an audio or video frame by `draw:mime-type` (or sniffing) with `draw:param` `Loop`, `Mute` and `VolumeDB` mapped to playback settings and a raster sibling image as poster frame. | P1 | M5 | U |
| FR-ODP-255 | `draw:object` referencing a formula subdocument MUST become math through the MathML conversion of [19](19-math.md) when available, and otherwise an embedded object with its replacement image; text, spreadsheet, drawing and presentation subdocuments MUST become embedded objects holding the subdocument as an ODF package blob, reported as `PS2319`. | P1 | M5 | U |
| FR-ODP-256 | `draw:object-ole` MUST become an OLE object frame holding the compound-file bytes, its ProgID taken from the storage ([15](15-media-ole-ink-zoom.md)). | P1 | M5 | U |
| FR-ODP-257 | Replacement images (`ObjectReplacements/`) in PNG, SVG, WMF or EMF MUST become object previews; SVM replacements MUST be preserved without decoding and reported as `PS2320`. | P1 | M5 | U |
| FR-ODP-258 | Embedded fonts (`svg:font-face-src` with `svg:font-face-uri` and `svg:font-face-format`) MUST be registered as embedded font blobs with their style from the font-face attributes, decoded on demand by [12](12-fonts-text-layout.md). | P2 | M5 | U |
| FR-ODP-259 | Images anchored as characters inside text MUST become separate picture shapes at the text position (approximated, `PS2325`). | P2 | M5 | U |

### 4.12 Charts

| ID | Requirement | Pri | MS | Verify |
|---|---|---|---|---|
| FR-ODP-270 | Chart subdocuments (`office:chart` with `chart:chart`) MUST become charts of [16](16-charts-model-data.md) positioned by their frame. | P1 | M5 | U, V |
| FR-ODP-271 | `chart:class` and chart properties MUST map to chart types by table 5.9: bar (`chart:vertical`, `chart:stacked`, `chart:percentage`, `chart:three-dimensional`, `chart:deep`), line (symbols, stacking, `chart:interpolation`), area, circle (pie, `chart:pie-offset`), ring (doughnut), scatter (`chart:lines`), bubble, radar and filled radar, stock (variants by series count and `chart:japanese-candle-stick`); surface and gantt are P2. | P1 | M5 | U |
| FR-ODP-272 | Chart data MUST come from the chart's local table (header rows and columns, value types), resolving `chart:values-cell-range-address`, `chart:label-cell-address`, `chart:domain` and category ranges against it. | P1 | M5 | U |
| FR-ODP-273 | Series MUST map `chart:class` overrides (combination charts), `chart:attached-axis`, data-point overrides (`chart:data-point` with `chart:repeated`), data labels (value, percentage, category text, legend symbol, position), regression curves (linear, logarithmic, exponential, power, polynomial, moving average) and error indicators (constant, percentage, standard deviation, standard error, variance, error margin, cell range). | P1 | M5 | U |
| FR-ODP-274 | Axes (`chart:axis` with dimension and name) MUST map titles, categories, major and minor grids, scaling (minimum, maximum, intervals, logarithmic, reverse direction, origin, axis position), labels (display, overlap, arrangement), tick marks and number formats. | P1 | M5 | U |
| FR-ODP-275 | Titles and legend (`chart:legend-position`, `chart:legend-align`, expansion) MUST map; `chart:subtitle` MUST become a second title paragraph (`PS2325`). | P1 | M5 | U |
| FR-ODP-276 | Plot area, wall and floor formatting MUST map; 3D scene attributes of the plot area (`dr3d:transform`, projection, distance, focal length) MUST map to 3D view rotation and perspective approximately. | P2 | M5 | U, V |
| FR-ODP-277 | Series fills, strokes and markers (`chart:symbol-type`, `chart:symbol-name`, symbol size) and chart text properties MUST map to series and text formatting. | P1 | M5 | U, V |
| FR-ODP-278 | ODF number styles used by charts MUST convert to model number format codes by the table in section 6.9. | P1 | M5 | U |
| FR-ODP-279 | Chart content that does not map MUST be preserved with the subdocument; a chart class that does not map MUST render its replacement image and report `PS2318`. | P1 | M5 | U |

### 4.13 Animation and transitions

| ID | Requirement | Pri | MS | Verify |
|---|---|---|---|---|
| FR-ODP-290 | The page's `anim:par` with `presentation:node-type` `timing-root` MUST become the slide's timing root; `main-sequence` and `interactive-sequence` `anim:seq` nodes MUST become the main sequence and trigger sequences (`smil:begin` `<id>.click`). | P1 | M5 | U, R |
| FR-ODP-291 | `anim:par`, `anim:seq` and `anim:iterate` (`anim:iterate-type`, `anim:iterate-interval`) MUST map to parallel, sequence and iterate time containers. | P1 | M5 | U |
| FR-ODP-292 | Timing attributes MUST map: `smil:begin` and `smil:end` (offsets, `<id>.begin`, `<id>.end`, `<id>.click`, `indefinite`), `smil:dur`, `smil:fill`, `smil:fillDefault`, `smil:restart`, `smil:restartDefault`, `smil:repeatCount`, `smil:repeatDur`, `smil:accelerate`, `smil:decelerate`, `smil:autoReverse`. | P1 | M5 | U |
| FR-ODP-293 | `presentation:node-type`, `presentation:preset-class`, `presentation:preset-id`, `presentation:preset-sub-type` and `presentation:group-id` MUST map to node type, preset class, preset ID and subtype (table 5.10) and group ID; unknown preset IDs MUST become custom effects with their behaviors and report `PS2322`. | P1 | M5 | U |
| FR-ODP-294 | Behaviors MUST map: `anim:set`, `anim:animate` (attribute names by table 5.11 with value-expression conversion), `anim:animateMotion` (path converted to the model's slide-relative motion path), `anim:animateColor` (color space and direction), `anim:animateTransform` (`svg:type` scale, rotate, translate, skew), `anim:transitionFilter` (filter by table 5.12, `smil:mode` in or out), `anim:audio` and `anim:command` (play, stop, toggle pause, verb). | P1 | M5 | U |
| FR-ODP-295 | `smil:targetElement` MUST resolve through the ID table to a shape; `anim:sub-item` `background` and `text` MUST become background and text targets with paragraph ranges where the effect builds by paragraph. | P1 | M5 | U |
| FR-ODP-296 | `smil:values` with `smil:keyTimes`, `smil:calcMode`, `anim:formula`, `smil:from`, `smil:to`, `smil:by`, `smil:additive` and `smil:accumulate` MUST map to animation values; `smil:keySplines` MUST be approximated by linear interpolation and reported as `PS2321`. ODF allows only `replace` and `sum` for `smil:additive`, and only `smil:begin` and `smil:end` as times of `anim:command`; `multiply` is reported as `PS2354`. | P1 | M5 | U |
| FR-ODP-297 | Unsupported or invalid timing nodes MUST be dropped with `PS2321`, keeping their parents; empty containers MUST be removed. | P1 | M5 | U, F |
| FR-ODP-298 | Build lists MUST be derived from effects that build text by paragraph, so PPTX output gets the build entries PowerPoint expects. | P1 | M5 | U |
| FR-ODP-299 | Transitions MUST map from the drawing-page style: `presentation:transition-type` with `presentation:duration` to advance on click or after time, `smil:type`/`smil:subtype`/`smil:direction`/`smil:fadeColor` or the legacy `presentation:transition-style` to the transition (table 5.13), `presentation:transition-speed` or an explicit duration to speed, `presentation:sound` to the transition sound. The exact duration is that of the page-level `anim:transitionFilter`, which LibreOffice writes next to the style, and a stop of the sound before is an `anim:command` `stop-audio` there. An automatic page keeps the advance on click, as LibreOffice exports it. | P1 | M5 | U, R |
| FR-ODP-300 | Page-level `anim:transitionFilter` transitions MUST be used when the drawing-page style defines none; when it defines one, only the duration and the end of the sound are taken from them. | P2 | M5 | U |
| FR-ODP-301 | An unknown transition MUST produce no transition, keep the source attributes as preserved data and report `PS2323`. | P1 | M5 | U |

### 4.14 Notes, handouts, comments, metadata, settings and shows

| ID | Requirement | Pri | MS | Verify |
|---|---|---|---|---|
| FR-ODP-320 | `presentation:notes` inside a page MUST become the slide's notes slide, with `draw:page-thumbnail` as the slide image and the `notes` frame as the notes body. | P0 | M5 | U, R |
| FR-ODP-321 | The `presentation:notes` of the first master page that has one MUST become the notes master; notes layouts of other master pages MUST be preserved per master page, and reported as `PS2324` when their page size or frames differ (LibreOffice repeats the same notes page in every master page). A frame of a slide's notes page declares a position only when it differs from the notes master or is marked `presentation:user-transformed`. | P1 | M5 | U |
| FR-ODP-322 | `style:handout-master` MUST become the handout master: its page layout, drawing-page style, header, footer, date-time and page-number frames, and the slides-per-page count from its `draw:page-thumbnail` elements, which are preserved with it (the handout master of the model has no slide places). | P1 | M5 | U |
| FR-ODP-323 | `office:annotation` and `officeooo:annotation` on pages MUST become comments: `dc:creator` as author, `dc:date` as date-time (offset kept when present), `meta:creator-initials` (or `loext:sender-initials`) as initials, paragraphs as text, `svg:x`/`svg:y` as position; reply links (`office:name` on the comment, `loext:parent-name` on the reply, `loext:resolved` on the thread) MUST become threaded replies where the document defines them (P2), a reply to a reply joining the thread of the first comment and an unknown parent being reported as `PS2306`, and authors MUST be deduplicated. A date without an offset keeps its fields with the offset zero; `0000-00-00T00:00:00`, which LibreOffice writes for a comment without a date, is no date. | P1 | M5 | U, R |
| FR-ODP-324 | `meta.xml` MUST map by table 5.14: title, description, subject, keywords (each `meta:keyword` joined with "; "), initial creator, creator (last modified by), creation date, modification date, print date, template, editing cycles (revision), editing duration (total editing time), language and generator; `meta:document-statistic`, `meta:printed-by`, `meta:hyperlink-behaviour` and `meta:auto-reload` MUST be preserved. | P0 | M5 | U, R |
| FR-ODP-325 | `meta:user-defined` MUST map to custom properties by `meta:value-type` (`float`, `percentage` and `currency` to double, `date` to date-time, `time` to an ISO 8601 duration string with the type preserved, `boolean`, `string`); `MSIP_Label_*` names are interpreted by [32](32-security.md). | P0 | M5 | U |
| FR-ODP-326 | `settings.xml` MUST map view settings (guides, grid, snap, zoom, visible area, selected page) and print and handout settings to the model where equivalents exist; `LoadReadonly` MUST map to "read-only recommended" ([32](32-security.md)); all other items, among them the visible area, the selected page and snap points, MUST be preserved (`PS2329`, info). Item names are those of LibreOffice: `SnapLinesDrawing`, `GridCoarseWidth`/`Height`, `IsSnapToGrid`, `IsSnapToObjectFrame`, `ZoomType` with `ZoomFactor`, `IsPrintDrawing`, `IsPrintNotes`, `IsPrintHandout`, `IsPrintOutline`, `SlidesPerHandout`, `PrintQuality`, `IsPrintHiddenPages` and `IsPrintFitPage`. | P2 | M5 | U |
| FR-ODP-327 | `presentation:settings` MUST map start page, show (custom show), full screen, endless (loop), pause (kiosk restart), force manual (do not use timings), mouse visibility and pen, animations, stay on top and end-slide display to slide-show settings, preserving items without equivalents (mouse visibility and pen, stay on top, end-slide display, transition on click). An endless show with a pause longer than zero is a kiosk show, without one a loop; the start page is a range from that slide to the last. | P1 | M5 | U |
| FR-ODP-328 | `presentation:show` elements (`presentation:name`, `presentation:pages` as comma-separated page names) MUST become custom shows; unknown page names MUST be dropped with `PS2306`. | P1 | M5 | U |
| FR-ODP-329 | Document-level `office:forms`, `office:scripts` and `office:event-listeners` MUST be preserved. | P2 | M5 | R |

### 4.15 Encryption

| ID | Requirement | Pri | MS | Verify |
|---|---|---|---|---|
| FR-ODP-340 | A manifest entry with `manifest:encryption-data` MUST mark the document encrypted; without a password, loading MUST throw `EncryptedDocumentException`, while `Inspect` MUST report encryption and its algorithms without a password. | P0 | M5 | U |
| FR-ODP-341 | The reader MUST support Blowfish CFB with a SHA-1 start key and PBKDF2-HMAC-SHA1 to a 16-byte key (legacy, `PS2335` info) and AES-256-CBC (`http://www.w3.org/2001/04/xmlenc#aes256-cbc`) with a SHA-256 or SHA-1 start key and PBKDF2-HMAC-SHA1 to a 32-byte key, reading `manifest:algorithm-name`, `manifest:initialisation-vector`, `manifest:start-key-generation-name`, `manifest:key-size`, `manifest:key-derivation-name`, `manifest:iteration-count` and `manifest:salt`. | P0 | M5 | U |
| FR-ODP-342 | The start key MUST be the hash of the UTF-8 encoded password. | P0 | M5 | U |
| FR-ODP-343 | Each encrypted entry MUST be decrypted (CBC padding checked by its count byte only, as XML Encryption allows), then inflated with raw DEFLATE, then checked against `manifest:size`; the checksum (`SHA1/1K` and the `sha1-1k` and `sha256-1k` URNs) over the first 1024 bytes of the decrypted, still-compressed data MUST be verified, and a mismatch on the first verified entry MUST throw `InvalidPasswordException`. | P0 | M5 | U |
| FR-ODP-344 | Decryption and inflation MUST stream into the blob store under the size and ratio limits of [05](05-diagnostics-limits-resources.md). | P0 | M5 | U, B |
| FR-ODP-345 | Blowfish MUST be implemented in managed code for decryption only; no writer MUST produce Blowfish output. | P0 | M5 | U, A |
| FR-ODP-346 | When the presentation has a password, the writer MUST encrypt every entry except `mimetype`, `META-INF/manifest.xml` and `META-INF` signature files with AES-256-CBC, a SHA-256 start key, PBKDF2-HMAC-SHA1 with `Pbkdf2Iterations`, a fresh random 16-byte salt and IV per entry, PKCS#7 padding and the `sha256-1k` checksum, storing entries uncompressed in the ZIP after raw DEFLATE, and MUST omit the thumbnail unless `EncryptThumbnail` is set. PBKDF2 observes `MaxEncryptionSpinCount` on load (FR-SEC-230). | P0 | M5 | U, C |
| FR-ODP-347 | AES-256-GCM (`http://www.w3.org/2009/xmlenc11#aes256-gcm`) with Argon2id key derivation MUST be read and written with `Version` = `Odf14`, in the form that LibreOffice 26.8 writes: nonce, ciphertext and tag together (XML Encryption 1.1 section 5.2.4), manifest version 1.4, Argon2id with 3 iterations, 65,536 KiB and 4 lanes, no checksum, and the start key URI `http://www.w3.org/2001/04/xmlenc#sha256` (with AES-CBC it is `http://www.w3.org/2000/09/xmldsig#sha256`). | P2 | M6 | U |
| FR-ODP-348 | Whole-package encryption (an `encrypted-package` entry holding the inner package) MUST be read when the document uses it as its ODF revision or producer defines. | P2 | M6 | U |
| FR-ODP-349 | OpenPGP encryption (`manifest:encrypted-key` with `manifest:keyinfo` and PGP data, a child of `manifest:manifest` before the first `manifest:file-entry`) SHOULD be supported for reading and writing with caller-supplied keys (RSA, and ECDH on the NIST curves; layout in open question 26). A document that was opened with such a key MUST NOT be saved without encryption unless the caller removed the protection (D-173). An OpenPGP message, key or algorithm that is not supported, as any other unknown algorithm, MUST raise `UnsupportedFormatException` with `PS2336`. | P3 | M7 | U |
| FR-ODP-350 | Salts and IVs MUST come from `RandomNumberGenerator` unless the caller injects the deterministic test source of [32](32-security.md); passwords MUST NOT be stored in the model or logged, and derived keys MUST be zeroed after use. | P0 | M5 | U, A |

### 4.16 Signatures and macros

| ID | Requirement | Pri | MS | Verify |
|---|---|---|---|---|
| FR-ODP-360 | `META-INF/documentsignatures.xml` MUST be read into the presentation's signature list (signer certificate, signing time, comments where present) and verified with the XML-DSig verifier of [32](32-security.md). A document signature that does not refer to every file of the package, except the signature files below `META-INF/`, MUST be reported as invalid with incomplete coverage. A reference to an entry that the manifest marks as encrypted MUST be reported as unsupported until the signed form of such entries is confirmed with a producer. | P2 | M5 | U |
| FR-ODP-361 | Signature files MUST be kept on save only when every signed entry is written byte-identical to the source; otherwise they MUST be removed and `PS2334` reported. `SignatureSavePolicy.KeepInvalid` has no effect for ODF targets. The signatures of an encrypted source are never copied, because the signed form of encrypted entries is not confirmed (FR-ODP-360). Removing one signature removes the signature file, and the other signatures in it are reported. | P0 | M5 | U |
| FR-ODP-362 | `META-INF/macrosignatures.xml` MUST be preserved with the macros and removed when macros change. A macro signature that refers to anything but unchanged macro files MUST be removed with `PS2334`. | P1 | M5 | U |
| FR-ODP-363 | Signing ODF documents (XAdES baseline, per [32](32-security.md) algorithms) MUST be supported at the levels B-B and B-T: files are signed as raw bytes without a transform, with `SigningCertificateV2`. `SignedInfo` and the references into the signature use Exclusive XML Canonicalization 1.0, because LibreOffice 26.8 calls a signature in the inclusive form invalid when the root of `documentsignatures.xml` has a prefix. Flat and encrypted documents are refused, and a further signature needs an unchanged file. | P3 | M7 | U |
| FR-ODP-364 | Basic macros (`Basic/`, `Dialogs/`, `Scripts/`, `script:` content) MUST be preserved for ODP, never executed, reported in `DeckView` `Full` as macro presence, and dropped with `PS0102` for other formats. | P1 | M5 | U, A |

### 4.17 Writing ODP

| ID | Requirement | Pri | MS | Verify |
|---|---|---|---|---|
| FR-ODP-370 | The writer MUST produce `content.xml`, `styles.xml`, `meta.xml`, `settings.xml` and the manifest with `office:version` equal to the target version, declaring only namespaces in use, in a fixed order. | P0 | M5 | U, C |
| FR-ODP-371 | Automatic styles MUST be deduplicated by property set and named deterministically by family prefix and first use (`gr1`, `pr1`, `P1`, `T1`, `L1`, `dp1`, `ta1`, `co1`, `ro1`, `ce1`); unchanged loaded elements MUST reuse their preserved style names when those styles still resolve to identical properties. | P0 | M5 | U, R |
| FR-ODP-372 | Master text styles MUST be written as presentation styles `<master>-title`, `-subtitle`, `-outline1` … `-outline9` (each outline level parented by the previous one), `-notes`, `-background` and `-backgroundobjects`, with master names turned into unique NCName-safe style names. | P0 | M5 | U, C |
| FR-ODP-373 | Theme colors and fonts MUST be resolved to concrete colors and typefaces in every written property, reported once as `PS2340`; with `OdfExtensions.LibreOffice`, the writer SHOULD also write the LibreOffice theme extension where the targeted producer version defines it (open question 3). A theme value that a nearer layer of the text overrides is not written and not reported. | P0 | M5 | U |
| FR-ODP-374 | Each (master, layout) pair used by slides MUST become a `style:master-page` holding the master shapes, the layout's non-placeholder shapes and the layout's placeholder frames, plus a `style:presentation-page-layout` with the layout's placeholder boxes; with `OdfExtensions.PowerSharpRoundTrip` the master page MUST carry the round-trip markers of FR-ODP-089; `PS2341` (info) MUST be reported. A layout that no slide has is left out of an ODP or FODP file and reported as info (`layout.unused`); a template keeps all layouts. | P0 | M5 | U, R |
| FR-ODP-375 | Page layouts MUST be written with `fo:page-width` and `fo:page-height` from the slide size (notes pages from the notes size), print orientation and zero margins. | P0 | M5 | U |
| FR-ODP-376 | Slides MUST be written as `draw:page` with a unique `draw:name` (the slide name, or `page<n>`), a drawing-page automatic style (background, transition, headers-and-footers visibility), master page, presentation page layout and header, footer and date-time declaration references. | P0 | M5 | U, R |
| FR-ODP-377 | Placeholders MUST be written as frames with `presentation:class`, `presentation:placeholder` true when empty, `presentation:user-transformed` true when the slide declares bounds, and `presentation:style-name` referencing the outline styles. | P0 | M5 | U, R |
| FR-ODP-378 | Preset shapes MUST be written as `draw:custom-shape` with `draw:type` `ooxml-<preset>`, `draw:modifiers` in OOXML units, `svg:viewBox` and a complete `draw:enhanced-path` with `draw:equation`, `draw:handle`, `draw:text-areas` and `draw:glue-points` generated from the preset definitions of [09](09-shapes-geometry.md); custom geometry MUST use `draw:type` `non-primitive`; text warps MUST be written as fontwork by the reverse of table 5.4. | P0 | M5 | U, V |
| FR-ODP-379 | Transforms MUST be written as `svg:x`, `svg:y`, `svg:width`, `svg:height` and, for rotated shapes, `draw:transform` `rotate(θ) translate(x y)` with θ the counterclockwise angle in radians; flips MUST be written as `draw:mirror-horizontal`/`vertical` on custom shapes and `style:mirror` on images, and dropped elsewhere with `PS2366`. | P0 | M5 | U, V |
| FR-ODP-380 | Text MUST be written as paragraphs and spans with automatic styles, list nesting for levels with automatic list styles per distinct bullet configuration (placeholders inheriting master outline lists), `text:s` for space runs, `text:tab`, `text:line-break`, slide-number and date fields, and header, footer and date-time declarations for placeholder content. | P0 | M5 | U, R |
| FR-ODP-381 | Hyperlinks MUST be written as `text:a` for runs and as shape event listeners for click actions (reverse of table 5.6), with slide jumps as `#<page name>`. | P0 | M5 | U |
| FR-ODP-382 | Tables MUST be written as `table:table` in a frame with columns, rows, cells, spans, covered cells and direct cell styles resolved from the effective table style; with `TableStyleOutput.TemplateAndDirect` a `table:table-template` and the `table:use-*` flags MUST also be written. | P0 | M5 | U, V |
| FR-ODP-383 | Charts MUST be written as chart subdocuments (local data table, chart content, styles, meta) with a PNG replacement image when `WriteObjectReplacements` is set; the image MUST come from the save-time chart snapshot service (`IChartSnapshotService`, [01](01-architecture.md) §3.2) or the cached fallback picture, and when neither is available the replacement MUST be omitted with a warning. | P1 | M5 | U, C |
| FR-ODP-384 | Images and media MUST be written to `Pictures/` and `Media/`; SVG images MUST get a PNG fallback image in the same frame when `WriteSvgRasterFallback` is set (from the model fallback or the save-time rendering service). | P0 | M5 | U |
| FR-ODP-385 | OLE objects MUST be written as `draw:object-ole` with their compound-file bytes (OOXML package embeddings wrapped as in [22](22-ppt-binary-io.md) FR-PPT-330) and a replacement image. | P1 | M5 | U |
| FR-ODP-386 | Timing MUST be written as a SMIL tree with `presentation:*` attributes, reverse preset (table 5.10), attribute-name (5.11) and filter (5.12) tables, and deterministic `xml:id` values (`id<n>`) on animated shapes; transitions MUST be written in the drawing-page style with SMIL attributes, speed or duration, and LibreOffice-specific SMIL subtypes only when `OdfExtensions.LibreOffice` is set. | P1 | M5 | U, R |
| FR-ODP-387 | Notes slides, the notes master (copied into each written master page) and the handout master MUST be written. | P0 | M5 | U, R |
| FR-ODP-388 | Comments MUST be written as `office:annotation` with `dc:creator`, `dc:date`, `meta:creator-initials` (ODF 1.3) and text; replies MUST use the producer reply links when `OdfExtensions.LibreOffice` is set and be flattened otherwise (`PS2353`). No ODF schema allows `office:annotation` in `draw:page`: comments of a slide are `officeooo:annotation` with `OdfExtensions.LibreOffice` and are reported as `PS2353` without it. | P1 | M5 | U |
| FR-ODP-389 | Metadata, custom properties, settings, presentation settings and custom shows MUST be written by the reverse of section 4.14, with `meta:generator` `PowerSharp/<version>` and keywords split on `;` and `,`. | P0 | M5 | U, R |
| FR-ODP-390 | Font-face declarations MUST list every used typeface with generic family and pitch; embeddable fonts MUST be embedded under `Fonts/` when `EmbedFonts` is set. | P1 | M5 | U |
| FR-ODP-391 | `Thumbnails/thumbnail.png` (at most 256 pixels on the long edge, aspect kept) MUST be written when `WriteThumbnail` is set and a thumbnail service exists. | P2 | M5 | U |
| FR-ODP-392 | `Version` `Odf12` MUST avoid constructs introduced after ODF 1.2 and report what it omits; `Extensions` `None` MUST write no foreign elements or attributes and report the features that needed them. | P1 | M5 | U, C |
| FR-ODP-393 | Preserved ODF payloads and files MUST be re-emitted at their anchors when saving ODP, OTP or FODP. | P0 | M5 | R |
| FR-ODP-394 | Output MUST be deterministic: identical model and options produce identical bytes, with ZIP timestamps chosen by the deterministic rules of [06](06-packaging.md). | P0 | M5 | R |
| FR-ODP-395 | Files of an unchanged loaded document MAY be copied byte for byte, which keeps document signatures valid (FR-ODP-361). | P2 | M5 | R |

### 4.18 Lossy mappings

| ID | Requirement | Pri | MS | Verify |
|---|---|---|---|---|
| FR-ODP-400 | Every lossy mapping MUST be planned before writing and reported as a `ConversionLoss` with a `PS23xx` code and feature key; `ConversionLossPolicy.Fail` MUST raise `FeatureNotSupportedException` before any output byte is written. The plan is made by composing the parts in memory with the writers of the save. `DropAndReport` does the same as `ApproximateAndReport`. | P0 | M5 | U |
| FR-ODP-401 | Effects without an ODF form (inner shadow, reflection, preset and perspective shadows, 3D bevels, materials, lighting, artistic and picture recolor effects; glow and soft edge when LibreOffice extensions are off) MUST be dropped or approximated and reported as `PS2342`. | P0 | M5 | U |
| FR-ODP-402 | Path gradients MUST map to the nearest ODF gradient style (`ellipsoid` for circle, `rectangular` for rectangle and shape paths); gradients with more than two stops MUST use multi-stop extensions when enabled and otherwise be reduced to two stops (`PS2343`); preset patterns MUST be written as exact bitmap fills of their 8×8 tile (`PS2344`, info). | P0 | M5 | U, V |
| FR-ODP-403 | Compound lines MUST be written as single lines of the same width, gradient line fills as solid lines with the first stop, and custom dashes with more than two dash groups approximated, each reported as `PS2345`. | P1 | M5 | U |
| FR-ODP-404 | Text features without an ODF form (gradient, picture and pattern text fills, text outline widths, text glow and reflection, vertical text types without a writing mode, autofit font scale and line reduction) MUST be approximated and reported as `PS2346`. | P0 | M5 | U |
| FR-ODP-405 | SmartArt MUST be written as a group of its drawing shapes (or its fallback picture) and reported as `PS2347`. | P0 | M5 | U, V |
| FR-ODP-406 | Chart types without an ODF chart class (treemap, sunburst, histogram, box and whisker, waterfall, funnel, region map, Pareto) MUST be written as pictures (`PS2348`); embedded chart workbooks MUST be dropped with the values kept in the local table (`PS2365`, info). | P1 | M5 | U |
| FR-ODP-407 | Math MUST be written as formula subdocuments through the MathML conversion of [19](19-math.md) when available, otherwise as pictures, reported as `PS2349`. A formula alone in a text box without fill and line becomes a formula object and is read back as one; a formula inside a text becomes the text of its LaTeX. Both are reported as `PS2349`. | P1 | M5 | U |
| FR-ODP-408 | Media bookmarks, trimming and fades MUST be dropped and reported as `PS2350`. | P2 | M5 | U |
| FR-ODP-409 | With `TableStyleOutput.DirectOnly`, table styles MUST be flattened and reported as `PS2351` (info). | P2 | M5 | U |
| FR-ODP-410 | Sections MUST be dropped with `PS2352`; Enhancement: with `OdfExtensions.PowerSharpRoundTrip` they MUST be stored as `ps:section` markers on pages and restored on read. A section without slides is marked on the page that follows it, or with `ps:after` on the last page. | P1 | M5 | U, R |
| FR-ODP-411 | Animation behaviors and transitions without SMIL or LibreOffice equivalents MUST be mapped to the nearest equivalents and reported as `PS2354` and `PS2355`. | P1 | M5 | U |
| FR-ODP-412 | Custom XML parts and tags MUST be dropped with `PS2356` and `PS2357`; Enhancement: with `OdfExtensions.PowerSharpRoundTrip` they MUST be stored as manifest-listed package files under `PowerSharp/` and restored on read. They are kept in `PowerSharp/data.xml` (`ps:data`). Tags of slides, their shapes, used layouts, masters and notes pages are kept; tags of shapes on layouts, masters and notes pages and of layouts that no slide uses are reported as lost, and so is everything of this row in a flat document, which has no files. | P2 | M6 | U, R |
| FR-ODP-413 | VBA projects and macro hyperlinks MUST be dropped and reported as `PS2358` and `PS2361`. | P0 | M5 | U |
| FR-ODP-414 | Ink, zoom objects, 3D models and other graphic frames without an ODF form MUST be written as pictures and reported as `PS2359`. Ink without a stored picture, or whose strokes were changed since the file was read, MUST be drawn when the file is saved (`IInkSnapshotService`, 192 dots per inch); without the service it is left out and reported. The frame of ink goes through the points of its strokes, so the frame of the drawn picture is that of the ink plus what the pen reaches beyond it, and the picture looks as the ink on the slide. PPT does the same and reports `PS2261`. | P1 | M5 | U |
| FR-ODP-415 | Placeholder types and click actions without ODF equivalents MUST map to the nearest (`clipArt`, `media` and `dgm` to `object`) or be dropped, reported as `PS2360` and `PS2361`. | P1 | M5 | U |
| FR-ODP-416 | Embedded OOXML fonts MUST be re-embedded only when `EmbedFonts` is set and permitted, else dropped with `PS2362`; OOXML signatures MUST be dropped with `PS2363`; sensitivity labels MUST be kept only as `MSIP_Label_*` custom properties (`PS2364`, info). | P1 | M5 | U |
| FR-ODP-417 | The load-side report MUST list ODF features approximated on load (hatches, stepped gradients, skews, stretch points, captions, measures, 3D scenes, controls, fontwork modes, unmapped text and picture properties) with codes and refs. | P1 | M5 | U |

### 4.19 Validation and conformance

| ID | Requirement | Pri | MS | Verify |
|---|---|---|---|---|
| FR-ODP-430 | Written documents MUST meet ODF 1.3 extended conformance, and with `Extensions` `None` strict conformance (valid against the ODF 1.3 RelaxNG schema with no foreign content). | P0 | M5 | C |
| FR-ODP-431 | CI MUST validate every document written by the conformance suites against the ODF RelaxNG schemas (content, manifest, signatures) with the RELAX NG validator of the test utilities, so that every conformance run checks them and not only CI, using the strict schema for strict outputs and the foreign-content-removal procedure of ODF conformance for extended outputs. A second, external validator is the work of T36.25.02. `xmllint` agreed on 860 of 870 parts; the other ten show a fault of `xmllint` with an interleave inside an interleave (docs/dev/odf-validation.md). | P0 | M5 | C |
| FR-ODP-432 | A test-only structural validator MUST check package rules (`mimetype` first and stored, manifest completeness and media types, version attributes, unique style and page names) without external tools. | P0 | M5 | U |
| FR-ODP-433 | Written documents MUST open in the latest stable LibreOffice Impress without errors and in PowerPoint without repair prompts (TR-ODP-003). | P0 | M5 | M, C |

## 5. Serialization mapping

### 5.1 Value syntax

| ID | Requirement | Pri | MS | Verify |
|---|---|---|---|---|
| SR-ODP-001 | Lengths MUST convert with exact factors: `in` 914400, `cm` 360000, `mm` 36000, `pt` 12700, `pc` 152400, `px` 9525 EMU per unit, rounding half away from zero; writers MUST use `cm` with up to six decimals and no trailing zeros. | P0 | M5 | U |
| SR-ODP-002 | Percent values MUST convert to `Ratio` (percent × 1000); relative font sizes MUST resolve against the parent style's size. | P0 | M5 | U |
| SR-ODP-003 | Angles MUST accept `deg`, `rad` and `grad` units and apply FR-ODP-171 to unitless values; writers MUST write gradient and hatch angles with the `deg` unit and `draw:transform` rotation in radians. | P0 | M5 | U |
| SR-ODP-004 | Colors MUST be `#rrggbb`; opacity and intensity percentages MUST map to alpha and color tint or shade; writers MUST write lowercase hexadecimal. | P0 | M5 | U |
| SR-ODP-005 | `presentation:duration` and `meta:editing-duration` MUST be parsed as ISO 8601 durations, and SMIL time values (`smil:dur`, `smil:begin` offsets) as SMIL clock values; writers MUST use `PT<n>S` and SMIL `<n>s` forms with up to three decimals. | P0 | M5 | U |
| SR-ODP-006 | Dates MUST be parsed as `xsd:dateTime` with or without offset (no offset meaning local time, kept without conversion) and written in the form they were read, or UTC with `Z` for new values. | P0 | M5 | U |
| SR-ODP-007 | Numbers MUST be parsed and written with the invariant culture; booleans as `true` and `false`. | P0 | M5 | U |
| SR-ODP-008 | Style and page names MUST be compared as given (case-sensitive) and written as NCName-safe values with `style:display-name` holding the user-visible name when they differ. | P0 | M5 | U |

### 5.2 Placeholders and layouts

| `presentation:class` | Placeholder type |
|---|---|
| `title` | `title` (`ctrTitle` on title layouts) |
| `subtitle` | `subTitle` |
| `outline`, `text` | `body` |
| `graphic` | `pic` |
| `object` | `obj` |
| `chart` | `chart` |
| `table` | `tbl` |
| `orgchart` | `dgm` |
| `page` | `sldImg` |
| `notes` | `body` (notes) |
| `header`, `footer`, `date-time`, `page-number` | `hdr`, `ftr`, `dt`, `sldNum` |
| `handout` | handout slide image |

Layout type from the placeholder kinds of a presentation page layout (title T, subtitle S, outline O, object or graphic or chart or table X): T+S → `title`; T+O → `obj`; T only → `titleOnly`; none → `blank`; T+O+O → `twoObj`; T+O+X → `txAndObj`; T+X+O → `objAndTx`; T+X → `obj`; T+O over X → `txOverObj`; T+X over O → `objOverTx`; T+four X → `fourObj`; vertical title and outline → `vertTitleAndTx`; vertical outline → `vertTx`; other combinations → `cust`.

### 5.3 Default glue points

ODF shapes have four default glue points (0 top, 1 right, 2 bottom, 3 left, at edge centers). They map to the connection site of the target preset nearest to that edge center; for `rect` the sites are 0 top, 1 left, 2 bottom, 3 right, so ODF 1 maps to site 3 and ODF 3 to site 1. The writer applies the inverse.

### 5.4 Custom-shape and fontwork names

The table is team-authored from observing LibreOffice-produced files (ODF does not standardize `draw:type` values) and verified by TR-ODP-006. Excerpt:

| `draw:type` | Shape |
|---|---|
| `rectangle`, `round-rectangle`, `ellipse`, `diamond`, `isosceles-triangle`, `right-triangle`, `parallelogram`, `trapezoid`, `hexagon`, `octagon`, `cross` | `rect`, `roundRect`, `ellipse`, `diamond`, `triangle`, `rtTriangle`, `parallelogram`, `trapezoid`, `hexagon`, `octagon`, `plus` |
| `star4`, `star5`, `star6`, `star8`, `star12`, `star24` | `star4`, `star5`, `star6`, `star8`, `star12`, `star24` |
| `right-arrow`, `left-arrow`, `up-arrow`, `down-arrow`, `left-right-arrow`, `up-down-arrow`, `quad-arrow`, `circular-arrow`, `notched-right-arrow`, `striped-right-arrow`, `pentagon-right`, `chevron` | `rightArrow`, `leftArrow`, `upArrow`, `downArrow`, `leftRightArrow`, `upDownArrow`, `quadArrow`, `circularArrow`, `notchedRightArrow`, `stripedRightArrow`, `homePlate`, `chevron` |
| `block-arc`, `can`, `cube`, `paper`, `smiley`, `sun`, `moon`, `heart`, `lightning`, `cloud`, `forbidden`, `ring`, `frame` | `blockArc`, `can`, `cube`, `foldedCorner`, `smileyFace`, `sun`, `moon`, `heart`, `lightningBolt`, `cloud`, `noSmoking`, `donut`, `frame` |
| `horizontal-scroll`, `vertical-scroll`, `bang`, `left-bracket`, `right-bracket`, `left-brace`, `right-brace`, `bracket-pair`, `brace-pair`, `quad-bevel` | `horizontalScroll`, `verticalScroll`, `irregularSeal1`, `leftBracket`, `rightBracket`, `leftBrace`, `rightBrace`, `bracketPair`, `bracePair`, `bevel` |
| `flowchart-process`, `flowchart-alternate-process`, `flowchart-decision`, `flowchart-data`, `flowchart-predefined-process`, `flowchart-internal-storage`, `flowchart-document`, `flowchart-multidocument`, `flowchart-terminator`, `flowchart-preparation`, `flowchart-manual-input`, `flowchart-manual-operation`, `flowchart-connector`, `flowchart-off-page-connector`, `flowchart-card`, `flowchart-punched-tape`, `flowchart-summing-junction`, `flowchart-or`, `flowchart-collate`, `flowchart-sort`, `flowchart-extract`, `flowchart-merge`, `flowchart-stored-data`, `flowchart-delay`, `flowchart-sequential-access`, `flowchart-magnetic-disk`, `flowchart-direct-access-storage`, `flowchart-display` | the `flowChart*` presets in the same order (`flowChartInputOutput` for `data`, `flowChartPunchedCard` for `card`, `flowChartOnlineStorage` for `stored-data`, `flowChartMagneticTape` for `sequential-access`, `flowChartMagneticDrum` for `direct-access-storage`) |
| `rectangular-callout`, `round-rectangular-callout`, `round-callout`, `cloud-callout`, `line-callout-1`, `line-callout-2`, `line-callout-3` | `wedgeRectCallout`, `wedgeRoundRectCallout`, `wedgeEllipseCallout`, `cloudCallout`, `borderCallout1`, `borderCallout2`, `borderCallout3` |
| `fontwork-plain-text`, `fontwork-stop`, `fontwork-triangle-up`, `fontwork-triangle-down`, `fontwork-chevron-up`, `fontwork-chevron-down`, `fontwork-arch-up-curve`, `fontwork-arch-down-curve`, `fontwork-circle-curve`, `fontwork-open-circle-curve`, `fontwork-arch-up-pour`, `fontwork-arch-down-pour`, `fontwork-circle-pour`, `fontwork-open-circle-pour`, `fontwork-curve-up`, `fontwork-curve-down`, `fontwork-wave`, `fontwork-inflate`, `fontwork-fade-right`, `fontwork-fade-left`, `fontwork-fade-up`, `fontwork-fade-down`, `fontwork-slant-up`, `fontwork-slant-down` | text warps `textPlain`, `textStop`, `textTriangle`, `textTriangleInverted`, `textChevron`, `textChevronInverted`, `textArchUp`, `textArchDown`, `textCircle`, `textButton`, `textArchUpPour`, `textArchDownPour`, `textCirclePour`, `textButtonPour`, `textCurveUp`, `textCurveDown`, `textWave1`, `textInflate`, `textFadeRight`, `textFadeLeft`, `textFadeUp`, `textFadeDown`, `textSlantUp`, `textSlantDown` |
| `ooxml-<name>` | `<name>` |
| `mso-spt<n>` | `MSOSPT` n through [22](22-ppt-binary-io.md) table 5.4 |

| ID | Requirement | Pri | MS | Verify |
|---|---|---|---|---|
| SR-ODP-020 | Each preset table row MUST carry its adjust conversion (modifier index, range and linear transform to the OOXML guide) or be marked approximate, in which case FR-ODP-141 applies. | P0 | M5 | U |
| SR-ODP-021 | The writer MUST always use `ooxml-<name>` for presets so the mapping is exact in both directions. | P0 | M5 | U |

### 5.5 Fill, stroke and marker tables

| ODF value | Model value |
|---|---|
| hatch `single` at 0°, 45°, 90°, 135° | patterns `horz`, `upDiag`… by density class: distance ≤ 0.1 mm × line scale → `dk*`, ≤ 0.5 mm → regular, otherwise `lt*` (`ltHorz`, `ltUpDiag`, `ltVert`, `ltDnDiag`) |
| hatch `double` at 0° / 45° | `cross` / `diagCross` (density as above: `smGrid`, `lgGrid`) |
| hatch `triple` | `diagCross` (approximated) |
| marker shaped as filled triangle, concave triangle, diamond, circle, open arrow, square | `triangle`, `stealth`, `diamond`, `oval`, `arrow`, `diamond` (approximated) |
| `draw:stroke-linejoin` `miter`, `round`, `bevel`, `middle`, `none` | `miter`, `round`, `bevel`, `miter`, `bevel` |
| `svg:stroke-linecap` `butt`, `square`, `round` | `flat`, `sq`, `rnd` |

Marker recognition compares the marker's normalized path with the team-authored reference outlines (Hausdorff distance below 5% of the marker size). The proportions of an open arrow change with the line width, so it has no single outline: it is recognized by its three limbs (two barbs and the shaft) or by a notch deeper than half of the marker. The writer emits the reference outline of each arrowhead type.

### 5.6 Click actions

| `presentation:action` | Model action |
|---|---|
| `next-page`, `previous-page`, `first-page`, `last-page`, `last-visited-page` | `ppaction://hlinkshowjump?jump=nextslide`, `previousslide`, `firstslide`, `lastslide`, `lastslideviewed` |
| `stop` | `ppaction://hlinkshowjump?jump=endshow` |
| `show` with `xlink:href` `#<page>` | `ppaction://hlinksldjump` to that slide |
| `show` with an external `xlink:href` | external hyperlink |
| `execute` | `ppaction://program` with the target (never executed) |
| `verb` with `presentation:verb` | `ppaction://ole?verb=<n>` |
| `sound` with `presentation:sound` | sound-only action |
| `hide`, `fade-out`, `none` | preserved; no model action (`PS2325`) |

### 5.7 Underlines

`style:text-underline-style` and `-type` and `-width` map to underline values: `solid` single → `sng`, `solid` double → `dbl`, `solid` bold → `heavy`, `dotted` → `dotted` (`dottedHeavy` when bold), `dash` → `dash` (`dashHeavy`), `long-dash` → `dashLong` (`dashLongHeavy`), `dot-dash` → `dotDash` (`dotDashHeavy`), `dot-dot-dash` → `dotDotDash` (`dotDotDashHeavy`), `wave` → `wavy` (`wavyHeavy` when bold, `wavyDbl` when double); `style:text-underline-color` other than `font-color` maps to the underline fill.

### 5.8 Number formats

`style:num-format` with prefix and suffix maps to auto-number schemes: `1` with suffix `.` → `arabicPeriod`, `)` → `arabicParenR`, prefix `(` and suffix `)` → `arabicParenBoth`, no suffix → `arabicPlain`; `a` and `A` likewise → `alphaLc*` and `alphaUc*`; `i` and `I` → `romanLc*` and `romanUc*`; other formats (for example `①`, Hebrew, Arabic abjad, CJK numerals) map to the corresponding East Asian and complex schemes where one exists and otherwise to `arabicPeriod` with `PS2326`. A format beyond `1`, `a`, `A`, `i` and `I` is written as the start of its sequence (`①, ②, ③, ...`), because LibreOffice reads the first item alone as `1`; the abjad order starts with a plain alef (U+0627).

| ID | Requirement | Pri | MS | Verify |
|---|---|---|---|---|
| SR-ODP-030 | The tables in sections 5.2 to 5.8 MUST be static data with forward and reverse lookups, and every reverse lookup MUST be the left inverse of the forward lookup on the values the forward table produces. | P0 | M5 | U |

### 5.9 Chart classes

| `chart:class` and properties | Chart type |
|---|---|
| `chart:bar`, `chart:vertical` false / true | clustered column / clustered bar; with `chart:stacked` stacked, with `chart:percentage` percent-stacked; `chart:three-dimensional` adds the 3D variant (`chart:deep` → standard 3D column) |
| `chart:line` | line; with symbols → line with markers; stacked and percent variants; `chart:interpolation` `cubic-spline` or `b-spline` → smoothed; step interpolations → line (approximated) |
| `chart:area` | area, stacked, percent, 3D |
| `chart:circle` | pie (3D pie with `chart:three-dimensional`; exploded with `chart:pie-offset`) |
| `chart:ring` | doughnut |
| `chart:scatter` | scatter with markers only; with `chart:lines` → lines and markers; smoothed with spline interpolation |
| `chart:bubble` | bubble |
| `chart:radar`, `chart:filled-radar` | radar with markers, filled radar |
| `chart:stock` | high-low-close (3 series), open-high-low-close (4), volume variants with a bar series |
| `chart:surface` | surface (P2) |
| `chart:gantt` | stacked bar (approximated, P2) |

### 5.10 Animation presets

ODF does not standardize preset identifiers. The team-authored table (`AnimationPresetTable`; evidence per row in [odf-animation-presets](../research/odf-animation-presets.md)) maps producer identifiers (for example the `ooo-entrance-*`, `ooo-exit-*`, `ooo-emphasis-*` and `ooo-motionpath-*` families) with their subtypes to model preset class, ID and subtype, and the reverse. Examples:

| `presentation:preset-id` | Model preset |
|---|---|
| `ooo-entrance-appear` | entrance "Appear" |
| `ooo-entrance-fly-in` (subtype `from-left`) | entrance "Fly In" from left |
| `ooo-entrance-venetian-blinds` | entrance "Blinds" |
| `ooo-entrance-fade-in` | entrance "Fade" |
| `ooo-entrance-zoom` | entrance "Zoom" |
| `ooo-emphasis-spin` | emphasis "Spin" |
| `ooo-emphasis-grow-and-shrink` | emphasis "Grow/Shrink" |
| `ooo-exit-disappear` | exit "Disappear" |
| `ooo-motionpath-circle` | motion path "Circle" |

Media calls and OLE actions have an empty `presentation:preset-id`; an OLE action is read as preset 1, because the number of the verb is not in it. LibreOffice has no name for the emphasis "Blink".

### 5.11 Animated attribute names

| `smil:attributeName` | Model attribute |
|---|---|
| `x`, `y`, `width`, `height` | `ppt_x`, `ppt_y`, `ppt_w`, `ppt_h` (value expressions convert `x` ↔ `#ppt_x`, `y` ↔ `#ppt_y`, `width` ↔ `#ppt_w`, `height` ↔ `#ppt_h`) |
| `rotate`, `skewX`, `skewY` | `style.rotation` (`r` for `anim:animateTransform`), `xshear`, `yshear` |
| `opacity`, `visibility` | `style.opacity`, `style.visibility` |
| `color`, `fill-color`, `fill`, `stroke-color`, `stroke` | `style.color`, `fillcolor`, `fill.type`, `stroke.color`, `stroke.on` |
| `FillOn` | `fill.on` (LibreOffice writes it with an empty value) |
| `dim` | `ppt_c`: the color after the animation |
| `color`, `font-family`, `font-size`, `font-weight`, `font-style`, `text-underline` (written); `char-color`, `char-font-name`, `char-height`, `char-weight`, `char-posture`, `char-underline` (read) | `style.color`, `style.fontFamily`, `style.fontSize`, `style.fontWeight`, `style.fontStyle`, `style.textDecorationUnderline` |

### 5.12 Transition filters

`anim:transitionFilter` `smil:type` and `smil:subtype` map to effect filter strings, for example `barWipe` with `leftToRight` → `wipe(left)` (`wipe(right)` with `smil:direction` `reverse`) and `topToBottom` → `wipe(up)` (`wipe(down)` reversed), `fade` → `fade`, `irisWipe` `rectangle` → `box(out)` (`in` with `smil:direction` `reverse`), `blindsWipe` → `blinds(…)`, `checkerBoardWipe` → `checkerboard(…)`, `ellipseWipe` `horizontal` or `circle` → `circle(out)` (`in` with `reverse`), `diamond` (iris) → `diamond`, `fourBoxWipe` `cornersIn` → `plus(in)` (`out` with `reverse`), `randomBarWipe` → `randombar(…)`, `slideWipe` and `pushWipe` → `slide(…)`, `waterfallWipe` `horizontalLeft` and `horizontalRight` → `strips(downRight)` and `strips(downLeft)` (`upLeft` and `upRight` reversed), `dissolve` → `dissolve`, `fanWipe` → `wedge`, `pinWheelWipe` → `wheel(n)`. The filters `image` and `pixelate` are written as `dissolve`, except the picture filter of PowerPoint's Transparency effect, which is a `set` of `opacity` (`PS2354`). The full table is team-authored and verified in both directions.

### 5.13 Slide transitions

| SMIL `type` / `subtype` (or legacy `presentation:transition-style`) | Model transition |
|---|---|
| `fade` `crossfade` / `fadeOverColor` | `fade` / `fade` through black when `smil:fadeColor` is black, `flash` when it is white, `fade` through black with `PS2323` for another color |
| `barWipe` `fadeOverColor` | `cut` through black (producer subtype) |
| `barWipe` (four directions) | `wipe` |
| `pushWipe` (four directions; `combHorizontal`, `combVertical`) | `push`; `comb` (producer subtypes) |
| `slideWipe` `fromLeft` … (`smil:direction` `reverse` for uncover); the corners `fromTopLeft` … are producer subtypes | `cover` / `pull` |
| `barnDoorWipe` | `split` |
| `irisWipe` `rectangle`, `ellipseWipe` `circle`, `diamond`, `fourBoxWipe` | `zoom`, `circle`, `diamond`, `plus` |
| `clockWipe`, `pinWheelWipe`, `fanWipe` | `wheel` (spokes from subtype), `wheel`, `wedge` |
| `blindsWipe`, `checkerBoardWipe`, `randomBarWipe`, `dissolve`, `random` | `blinds`, `checker`, `randomBar`, `dissolve`, `random` |
| `waterfallWipe` `horizontalLeft`, `horizontalRight`, `snakeWipe` | `strips` to right down and left down (reversed: left up, right up), `strips` (approximated) |
| `zoom` `rotateIn`; `zoom` | `newsflash`; `zoom` |
| `miscShapeWipe` `vertical`, `horizontal`, `heart`, `cornersOut`, `cornersIn`, `diamond`, `leftToRight`, `topToBottom`, `bottomRight` (producer meanings) | `vortex`, `ripple`, `honeycomb`, `cube`, `box`, `glitter`, `fallOver`, `flip`, `switch`; another subtype `fade` (`PS2323`) |

A direction of the model is where the slide moves to: `fromLeft` is `right`. The legacy styles `fade-from-*`, `move-from-*`, `uncover-to-*`, `roll-from-*`, `open-*`, `close-*`, `*-stripes`, `*-lines`, `*-checkerboard`, `clockwise`, `counterclockwise`, `fade-to-center`, `fade-from-center`, `dissolve` and `random` map to the same transitions; `stretch-from-*` and `wavyline-from-*` (`wipe`), `spiralin-*` and `spiralout-*` (`zoom`), `interlocking-*` (`comb`), `open` and `close` (`split`), `melt` (`dissolve`) and `fly-away` (`flythrough`) are approximated with `PS2323`.

### 5.14 Metadata

| ODF | Model property |
|---|---|
| `dc:title`, `dc:subject`, `dc:description` | title, subject, description |
| `meta:keyword` (repeated) | keywords joined with "; " |
| `meta:initial-creator` | creator |
| `dc:creator` | last modified by |
| `meta:creation-date`, `dc:date`, `meta:print-date` | created, modified, last printed |
| `meta:template` (`xlink:href`, `xlink:title`) | template; `xlink:href` is kept as read, also when it is empty, while the name is the same |
| `meta:editing-cycles`, `meta:editing-duration` | revision, total editing time |
| `dc:language` | language |
| `meta:generator` | application (read); `PowerSharp/<version>` (write) |
| `meta:user-defined` | custom properties (FR-ODP-325) |

| ID | Requirement | Pri | MS | Verify |
|---|---|---|---|---|
| SR-ODP-040 | The tables in sections 5.9 to 5.14 MUST be static data with forward and reverse lookups and per-row evidence for team-authored rows (TR-ODP-006). | P0 | M5 | U |

## 6. Behaviour and algorithms

### 6.1 Load pipeline

1. Open the ZIP (or parse the flat XML) and the manifest; detect encryption (decrypt entries lazily through section 6.10).
2. Read `styles.xml`: font faces, common and automatic styles, default styles, master pages, page layouts, presentation page layouts, handout master, table templates, layer set.
3. Read `content.xml`: automatic styles, header, footer and date-time declarations, pages with shapes, notes, timing; then `meta.xml` and `settings.xml`.
4. Build masters (regrouping by round-trip markers when present), layouts (section 4.5), slides; resolve references (IDs, page names, styles); map subdocuments on demand.
5. Register blobs, attach preserved payloads, fill `LoadReport`.

### 6.2 Style resolution

For property P of element E in family F:

1. Take the element's automatic style (scoped to the file that contains E), then the common style it names, following `style:parent-style-name` to the root.
2. For shapes, evaluate the presentation style chain before the graphic style chain (placeholders inherit from master outline styles), then the default style of F, then the ODF default for P.
3. The first style that defines P wins; properties merge individually.
4. The resolved value becomes a declared model value only if it differs from the value the model would inherit at that point (FR-ODP-053, FR-ODP-054); the style name is recorded as preserved data.

### 6.3 Transform decomposition

1. Parse `draw:transform` into a 3×2 matrix M by composing the listed operations in order; `rotate(a)` rotates counterclockwise by a radians as ODF producers write it.
2. Map the unrotated box (0, 0, `svg:width`, `svg:height`) through M; the image of its center c gives the model offset as c − extent / 2.
3. Rotation θ = atan2 of M's x-axis image; the model rotation is (360° − θ) mod 360°; a negative determinant means a horizontal flip.
4. Residual skew (non-orthogonal axes) is dropped (`PS2317`).

### 6.4 Enhanced geometry

The enhanced-path commands are the ODF counterparts of the [MS-ODRAW] segment and escape codes, so conversion reuses the custom-geometry converter of [22](22-ppt-binary-io.md) section 6.4: `M`, `L`, `C`, `Z` and `N` are move, line, cubic, close and end of sub-path; `F` and `S` clear fill and stroke; `T` and `U` are angle ellipses (center, radii, start and end angles in degrees, clockwise from start to end as LibreOffice draws them; [odf-presets](../research/odf-presets.md)); `A` and `W` are counterclockwise and clockwise arcs from a bounding box and two radial points with a connecting line, `B` and `V` without; `X` and `Y` are elliptical quadrants starting horizontally and vertically, where repeated quadrants of one command take turns; `Q` is a quadratic Bézier. `svg:viewBox` gives the coordinate space, `$n` modifiers and `?name` equations become guide references, and the constants map to the frame's geometry.

### 6.5 Equations

An ODF formula is parsed into an expression tree and emitted as a chain of model guides, one per operator (for example `(width - $0) / 2` → `+- w 0 adj` then `*/ g1 1 2`); trigonometric functions convert between radians (ODF arguments, as LibreOffice writes and reads them) and the model's 60,000ths with scaling guides; `if(a, b, c)` maps to `?:`; `atan2(y, x)` to `at2`. The writer emits one `draw:equation` per guide with the inverse mapping.

### 6.6 Gradients

- Linear: at 0° the start color is at the top and the end color at the bottom, and the angle turns the gradient counterclockwise before shape rotation, so the model angle is 90° minus the ODF angle (observed in files the team drew with LibreOffice 26.8); `draw:border` moves the first stop to the border fraction.
- Axial: the start color is on the axis and the end color on both sides, so the stops are end, start, end, with the border applied at both ends.
- Radial and ellipsoid: path gradient with the center at `draw:cx`/`draw:cy`, the start color outside, the end color at the center and the border outside. The model has neither ellipses with their own aspect ratio nor turned ones: an ellipsoid gradient reports `PS2314` unless its box is a square.
- Square and rectangular: rectangle path gradient centered at `draw:cx`/`draw:cy`, with the colors as for radial. A rotation is approximated (`PS2314`) unless it leaves the figure as it is: a multiple of 90° for a square, of 180° for a rectangle. A square gradient in a box that is not a square reports `PS2314` too.
- Intensities scale the start and end colors' RGB channels by the intensity percentage.
- Transparency gradients are sampled at the union of color and opacity stop positions to produce per-stop alpha. One that runs along another line than the colors reports `PS2314`. `draw:opacity-name` overrides `draw:opacity`.
- A step count n replaces the continuous gradient with n bands (pairs of equal stops), at least 3 and at most 256.

The writer applies the inverse, choosing `linear` or `axial` when the stop list is symmetric.

### 6.7 List indentation

- `label-width-and-position` mode, the default of ODF: text start = paragraph margin + `text:space-before` + `text:min-label-width`; label position = paragraph margin + `text:space-before`, because the space adds to the margin of the paragraph; the model margin is the text start and the indent is the label position minus the text start. A paragraph margin and first-line indent of zero leave the place to the list.
- `label-alignment` mode: the model margin is `fo:margin-left` and the indent is `fo:text-indent`.
- In `label-alignment` mode, `fo:margin-left` and `fo:text-indent` of the paragraph override the list level's values when present.
- The writer uses `label-width-and-position` with a paragraph margin of 0, and writes the size of a bullet in `text:bullet-relative-size` and `fo:font-size`: LibreOffice Impress ignores the positions of `label-alignment` and draws a bullet without a size at 45 % (measured by converting a deck to PDF). `label-alignment` is written only for a first line that starts to the right of the text.

### 6.8 Writer style generation

1. Resolve the effective formatting of each element (the model resolver of [01](01-architecture.md) section 6.3).
2. Subtract what the target ODF context already provides (outline style for placeholders, default graphic style for other shapes).
3. Canonicalize the remaining properties (sorted, normalized units) and look them up in the automatic-style table of that family; create a style on first use.
4. Reuse the preserved style name when the element is unchanged and that style's properties are identical (FR-ODP-371).

### 6.9 Number formats

ODF number styles convert to format codes: `number:number` with `number:decimal-places` and `number:grouping` → `#,##0.00`; `number:percentage-style` → `0%`; `number:currency-style` with `number:currency-symbol` → `"€"#,##0.00`; date styles → `d`, `dd`, `m`, `mm`, `mmm`, `mmmm`, `yy`, `yyyy`, `h`, `mm`, `ss`, `AM/PM` by element; text parts → quoted literals. Unsupported elements (`number:fraction`, `number:scientific-number` with unusual exponents) are approximated with `PS2325`.

### 6.10 Encryption flow

Read: derive the start key once per password and algorithm; for each encrypted entry derive the key with that entry's salt and iteration count, decrypt streaming, inflate streaming into a blob, and verify size and checksum (or GCM tag). Write: serialize the plain package entries into blobs, then for each entry compress, encrypt with a fresh salt and IV, store, and record the encryption data in the manifest.

### 6.11 Producer compatibility rules

| ID | Requirement | Pri | MS | Verify |
|---|---|---|---|---|
| FR-ODP-440 | Written master pages MUST follow the outline-style naming convention (FR-ODP-372) because LibreOffice relies on it for master text formatting. | P0 | M5 | C |
| FR-ODP-441 | Written presentation page layouts MUST be named `AL<n>T<k>` with k from the team-authored AutoLayout table, and consumers MUST NOT be assumed to read the name (the placeholder list is authoritative). | P1 | M5 | C |
| FR-ODP-442 | Written shapes on master pages MUST use `draw:layer` `backgroundobjects` and slide shapes the default layer. | P0 | M5 | C |
| FR-ODP-443 | The writer MUST write tab-stop positions relative to `fo:margin-left` as ODF defines them. | P0 | M5 | U |
| FR-ODP-444 | The writer MUST write `presentation:user-transformed` true for every slide placeholder with declared bounds so producers do not reposition it from the layout. | P0 | M5 | U |

## 7. Rendering rules

| ID | Requirement | Pri | MS | Verify |
|---|---|---|---|---|
| RR-ODP-001 | Rendering MUST use only mapped model values; preserved ODF payloads (hatches, measures, 3D scenes, controls) MUST NOT influence rendering beyond their mapped approximations and placeholders. | P0 | M5 | V |
| RR-ODP-002 | A slide background with no fill MUST render white, matching PowerPoint and LibreOffice. | P0 | M5 | V |
| RR-ODP-003 | Embedded objects MUST render their decoded replacement images; SVM replacements and 3D scenes MUST render the empty-object placeholder of [15](15-media-ole-ink-zoom.md). | P1 | M5 | V |
| RR-ODP-004 | ODP corpus decks MUST reach median SSIM ≥ 0.95 and p05 ≥ 0.90 against LibreOffice reference renders, excluding slides with features reported as approximated on load. | P1 | M5 | V |
| RR-ODP-005 | PowerSharp-written ODP rendered by LibreOffice MUST match PowerSharp's render of the source model with median SSIM ≥ 0.95, excluding elements reported as lossy. | P1 | M5 | V |

## 8. Errors, limits and security

### 8.1 Requirements

| ID | Requirement | Pri | MS | Verify |
|---|---|---|---|---|
| FR-ODP-450 | `OdpLimits` (part of the limits of [05](05-diagnostics-limits-resources.md)) MUST bound: subdocument nesting depth 4, style chain depth 64, equations per shape 1,000, enhanced-path commands per shape 100,000, SVG path commands per shape 1,000,000, list nesting depth 10, timing nodes per slide 100,000, timing depth 32, base64 payload size per element 1 GiB, chart local-table cells 1,000,000. | P0 | M5 | U |
| FR-ODP-451 | ZIP limits (entry count, total size, compression ratio) and XML limits (depth, attribute count, name length, text size) MUST be those of [06](06-packaging.md); exceeding them MUST raise `ResourceLimitExceededException`. | P0 | M5 | U, F |
| FR-ODP-452 | Loading and saving MUST NOT execute Basic or other scripts, activate OLE objects, or fetch external images, media, fonts or linked objects. | P0 | M5 | A |
| FR-ODP-453 | Unrecoverable structure (no `content.xml`, malformed XML in `content.xml` or `styles.xml`, unsupported OpenOffice.org 1.x format) MUST raise `CorruptDocumentException` or `UnsupportedFormatException` with `Format` = `Odp`, the entry path, line and position. | P0 | M5 | U |
| FR-ODP-454 | Under fuzzing, the reader MUST fail only with the documented exceptions and MUST NOT hang or exceed the memory limit. | P0 | M5 | F |
| FR-ODP-455 | The reader and writer MUST honour cancellation at least once per page, per subdocument and per 10,000 XML nodes. | P0 | M5 | U |

### 8.2 Diagnostic codes

| Code | Severity | Meaning |
|---|---|---|
| PS2301 | warning | `mimetype` entry misplaced, compressed or missing |
| PS2302 | warning | Manifest missing; reconstructed |
| PS2303 | warning | Manifest and ZIP entries disagree |
| PS2304 | warning | Newer ODF version read best effort |
| PS2305 | info | Foreign or unmapped content preserved |
| PS2306 | warning | Unresolved or duplicate reference (style, page, ID) |
| PS2307 | warning | Style inheritance cycle |
| PS2308 | warning | Invalid attribute value ignored |
| PS2309 | warning | Unknown master page; first master used |
| PS2310 | info | Layout synthesized from a presentation page layout |
| PS2311 | warning | Placeholder could not be matched to a layout placeholder |
| PS2312 | warning | Invalid enhanced-geometry formula |
| PS2313 | info | Unknown custom-shape type; path geometry used |
| PS2314 | info | Gradient approximated on load |
| PS2315 | warning | Hatch fill approximated by a pattern |
| PS2316 | info | Line marker approximated |
| PS2317 | warning | Transform skew dropped |
| PS2318 | warning | Chart class not mapped; replacement image used |
| PS2319 | info | Embedded document kept as an embedded object |
| PS2320 | info | Replacement image format not decodable (SVM) |
| PS2321 | warning | Timing node or key spline dropped or approximated |
| PS2322 | info | Unknown animation preset; custom effect kept |
| PS2323 | warning | Transition unknown or approximated |
| PS2324 | warning | Several notes layouts merged into one notes master |
| PS2325 | info | Text, picture or field feature approximated or preserved only |
| PS2326 | warning | List level or numbering approximated |
| PS2327 | warning | Table structure repaired |
| PS2329 | info | Settings preserved without a model equivalent |
| PS2330 | warning | 3D scene preserved; rendered as placeholder |
| PS2331 | info | Caption or measure converted to shapes |
| PS2332 | info | Control, applet or floating frame preserved |
| PS2334 | warning | Document signatures removed because content changed |
| PS2335 | info | Legacy Blowfish encryption read |
| PS2336 | error | Unsupported encryption algorithm |
| PS2337 | info | Unitless angle interpreted by producer rule |
| PS2338 | warning | Master pages with different sizes; first size used |
| PS2339 | info | Path stretch points approximated |
| PS2340 | info | Theme colors and fonts resolved to fixed values |
| PS2341 | info | Layouts written as master pages |
| PS2342 | warning | Effect dropped or approximated |
| PS2343 | warning | Gradient approximated on save |
| PS2344 | info | Preset pattern written as bitmap fill |
| PS2345 | warning | Line approximated |
| PS2346 | warning | Text feature approximated |
| PS2347 | warning | SmartArt written as shapes or picture |
| PS2348 | warning | Chart written as picture |
| PS2349 | warning | Math converted or written as picture |
| PS2350 | warning | Media options dropped |
| PS2351 | info | Table style flattened |
| PS2352 | warning | Sections dropped |
| PS2353 | warning | Comment threads flattened |
| PS2354 | warning | Animation approximated |
| PS2355 | warning | Transition approximated |
| PS2356 | warning | Custom XML dropped |
| PS2357 | warning | Tags dropped |
| PS2358 | warning | VBA project dropped |
| PS2359 | warning | Graphic frame written as picture |
| PS2360 | warning | Placeholder type mapped to nearest |
| PS2361 | warning | Click action dropped |
| PS2362 | warning | Embedded font dropped |
| PS2363 | warning | OOXML signatures dropped |
| PS2364 | info | Sensitivity labels kept as custom properties only |
| PS2365 | info | Chart workbook dropped; values kept |
| PS2366 | warning | Flip dropped |

## 9. Non-functional requirements

| ID | Requirement | Pri | MS | Verify |
|---|---|---|---|---|
| NFR-ODP-001 | Loading a 50-slide, 20 MB ODP (text, shapes, 40 pictures) MUST take under 300 ms after warm-up, excluding image decoding. | P1 | M5 | B |
| NFR-ODP-002 | Load-time managed memory MUST stay under 4× the uncompressed size of `content.xml` and `styles.xml` plus 16 MB, independent of picture and media sizes. | P1 | M5 | B |
| NFR-ODP-003 | Saving the same deck as ODP MUST take under 400 ms excluding image transcoding and save-time rendering services. | P1 | M5 | B |
| NFR-ODP-004 | Decrypting an AES-256-CBC ODP MUST add under 30% to load time at 100,000 PBKDF2 iterations per entry for a 20-entry document, deriving keys in parallel where threads exist. | P2 | M5 | B |
| NFR-ODP-005 | All ODP code MUST be NativeAOT and trimming compatible with zero warnings. | P0 | M5 | C |
| NFR-ODP-006 | Distinct presentations MUST load and save concurrently without shared mutable state. | P0 | M5 | U |

## 10. Test and acceptance

| ID | Requirement | Pri | MS | Verify |
|---|---|---|---|---|
| TR-ODP-001 | A licensed ODF corpus MUST cover documents from LibreOffice (6.4 to latest), Collabora Online, Apache OpenOffice, ONLYOFFICE, Calligra, Google Slides and PowerPoint ODP export, in ODP, OTP and FODP, ODF 1.0 to 1.3, including encryption (Blowfish and AES), signatures, charts, tables, animations, fontwork, media and macros ([36](36-testing-conformance.md), S36.02). | P0 | M5 | M |
| TR-ODP-002 | ODP → ODP round-trips MUST be compared with a canonical XML comparison that ignores automatic style names and attribute order and allows only documented normalizations. | P0 | M5 | R |
| TR-ODP-003 | Every ODP, OTP and FODP written by the tests MUST open in LibreOffice (headless) without errors and in PowerPoint (Windows runner) without repair. | P0 | M5 | C |
| TR-ODP-004 | ODP → model → PPTX MUST be compared with PowerPoint's own ODP-to-PPTX conversion of the same file, and PPTX → ODP with LibreOffice's PPTX import of the source, with documented differences allow-listed. | P1 | M5 | R |
| TR-ODP-005 | PPTX → ODP → PPTX MUST preserve every element not reported as lossy; with `PowerSharpRoundTrip` markers, masters, layouts and sections MUST survive. | P0 | M5 | R |
| TR-ODP-006 | Each team-authored table (presets, fontwork, glue points, markers, hatches, actions, number formats, animation presets, attribute names, filters, transitions, AutoLayouts, producer angle rules) MUST have table-driven tests and LibreOffice-made fixture pairs for every row. | P0 | M5 | U |
| TR-ODP-007 | Every written document MUST validate against the ODF 1.3 RelaxNG schemas in CI (FR-ODP-431). | P0 | M5 | C |
| TR-ODP-008 | Visual regression MUST compare ODP renders with LibreOffice reference renders and LibreOffice renders of PowerSharp output (RR-ODP-004, RR-ODP-005). | P1 | M5 | V |
| TR-ODP-009 | Encryption interoperability MUST be tested both ways: LibreOffice-encrypted files (Blowfish and AES) decrypt, and PowerSharp-encrypted files open in LibreOffice with the password. | P0 | M5 | C |
| TR-ODP-010 | Structure-aware fuzzing (manifest, styles, enhanced geometry, SMIL, base64, encryption data) MUST run nightly with saved regression seeds. | P0 | M5 | F |
| TR-ODP-011 | The epic MUST NOT close until all P0 and P1 rows pass, TR-ODP-002 to TR-ODP-009 are green, fuzzing has run 72 hours without new crashes and NFR-ODP-001 to NFR-ODP-003 hold. | P0 | M5 | M |

## 11. Feature coverage matrix

| Aspose.Slides type | PowerSharp equivalent | Requirements | Pri | Notes |
|---|---|---|---|---|
| `OdpException` | `PowerSharpException` with `Format` = `DocumentFormat.Odp` (or `Otp`, `Fodp`) and the entry path, line and position | FR-ODP-453, FR-ODP-454 | P0 | One exception hierarchy for all formats (01 §10) |
| `OdpReadException` | `CorruptDocumentException` or `UnsupportedFormatException`, by cause; recoverable problems are `PS23xx` warnings | FR-ODP-453, FR-ODP-032, FR-ODP-349 | P0 | Wrong passwords raise `InvalidPasswordException` (FR-ODP-343) |

## 12. AI surface

### 12.1 DeckView fields

| Detail level | Field | Content |
|---|---|---|
| `Outline` | `deck.sourceFormat` | `odp`, `otp` or `fodp` |
| `Full` | `deck.odf.version`, `deck.odf.generator` | ODF version read and the producer string |
| `Full` | `deck.odf.extensions` | foreign namespaces present (for example `loext`) |
| `Full` | `deck.odf.roundTripMarkers` | whether PowerSharp markers regrouped masters and layouts |
| `Full` | `deck.odf.macros` | Basic macro libraries present (names only) |
| `Full` | `deck.odf.loadReport` | load-side loss summary |
| `Full` | element `legacy` | feature keys approximated on load (for example `fill.hatch`, `shape.measure`) |

### 12.2 Operations and save options

`previewConversion` ([22](22-ppt-binary-io.md) section 12.2) accepts `format` `odp`, `otp` and `fodp`, and beside `options` an `odpSaveOptions` object (schema `odp-save-options`): `version` (`odf12` \| `odf13` \| `odf14`), `extensions` (array of `libreOffice`, `powerSharpRoundTrip`), `flat`, `template`, `writeThumbnail`, `writeObjectReplacements`, `writeSvgRasterFallback`, `embedFonts` (booleans), `tableStyles` (`templateAndDirect` \| `directOnly`), `encryption` (`cipher` `aes256Cbc` \| `aes256Gcm`, `pbkdf2Iterations` 10,000–10,000,000, `encryptThumbnail`), `lossPolicy`. `flat` and `template` must agree with `format`. `options.lossPolicy` keeps working for these formats; naming the policy in both places is `PSA2301`. `odpSaveOptions` with a PPT format is `PSA2202`. The tool `save_presentation` takes the same object. Passwords are never operation parameters; they come from the security operations of [32](32-security.md).

| Error | When |
|---|---|
| `PSA2301` | Invalid `odpSaveOptions` value (JSON Pointer, expected and found values) |
| `PSA2302` | `lossPolicy` `fail` and the conversion would lose content (report attached, nothing written) |

### 12.3 Lint rules

Active when `LintOptions.TargetFormats` contains `Odp`, `Otp` or `Fodp`.

| Rule | Severity | Checks | Fix |
|---|---|---|---|
| PSL2301 | warning | An element would be lost or approximated with severity Major or DataLoss when saved as ODF | Keep PPTX or accept; hint names the replacement |
| PSL2302 | info | Colors and fonts use theme references that ODF output fixes to values | None needed; informs agents that later theme edits will not propagate |
| PSL2303 | warning | Chart type without an ODF chart class (written as a picture) | Replace the chart by one of the nearest type (`addChart`, `deleteElement`), or accept |

### 12.4 Requirements

| ID | Requirement | Pri | MS | Verify |
|---|---|---|---|---|
| FR-ODP-500 | `DeckView` MUST include `deck.sourceFormat` at `Outline` level and the `deck.odf` object and element `legacy` markers at `Full` level, as in section 12.1. `sourceFormat` is given for ODF files only. | P1 | M5 | U |
| FR-ODP-501 | `previewConversion` MUST accept the ODF formats and return the same report as the typed preview without changing the deck. | P1 | M5 | U |
| FR-ODP-502 | The `odpSaveOptions` schema MUST mirror `OdpSaveOptions` without host-only members, and invalid values MUST return `PSA2301`. | P1 | M5 | U |
| FR-ODP-503 | A save with `lossPolicy` `fail` that would lose content MUST return `PSA2302` with the report and write nothing. | P1 | M5 | U |
| FR-ODP-504 | Lint rules PSL2301–PSL2303 MUST run in the core package from the conversion planner, with `suggestedOps` for PSL2303 (the nearest type that ODF supports) and positive and negative fixtures. PSL2303 suggests `addChart` and `deleteElement` until `setChartType` can turn an extended chart into a classic one (FR-CHM-233). The rules run for the formats in `LintOptions.TargetFormats`. | P1 | M5 | U |
| FR-ODP-505 | Every `PS23xx`, `PSA23xx` and `PSL23xx` code MUST have a catalog entry with remediation text. | P1 | M5 | C |

## 13. Open questions

1. Producer table for unitless gradient and hatch angles (FR-ODP-171). Proposed default: tenths of a degree for OpenOffice.org and LibreOffice lineage generators, degrees otherwise. E23 decides with fixture evidence.
2. Whether the model gains a native hatch fill (an enhancement beyond OOXML) instead of pattern approximation. Proposed default: no for 1.0; preserve hatches for ODP. API review decides.
3. Writing the LibreOffice theme extension: which producer versions read it and which elements to write. Proposed default: off until verified. E23 decides.
4. Decoding SVM replacement images (not an open standard). Proposed default: P3, preserve only. Owner decides. Tracked as D-055.
5. ODF 1.4 adoption (AES-GCM, Argon2id, multi-stop gradients) (published on 2025-10-06). Proposed default: enable `Odf14` in the first release after publication. Owner decides. Tracked as D-056.
6. Round-trip marker namespace URI and attribute names (FR-ODP-089). Proposed default: `urn:powersharp:odf:2026` with `ps:` prefix. API review decides.
7. AutoLayout table for `AL<n>T<k>` names and layout-type detection (sections 5.2, 6.11). E23 authors and records evidence.
8. Rename `PptConversion.Preview` to a format-neutral `ConversionPreview.Preview` since it serves PPT and ODF. API review decides.
9. OpenPGP encryption needs an in-house OpenPGP implementation (no allowed package provides one). Proposed default: P3. Owner decides. Tracked as D-057.
10. Style precedence details that FR-ODP-053 and FR-ODP-054 leave open, implemented by T23.03.03 and T23.03.04 with these defaults: the presentation chain wins over the graphic chain (LibreOffice applies `draw:style-name` over the presentation style, so this may change once real files load); `text:style-name` is the applied paragraph style, `text:cond-style-name` is used only when it is absent, and `text:class-names` chains come after it with lowest priority, with `style:map` conditions not evaluated; for text, the default graphic style comes before the default paragraph style. E23 confirms against ODF 1.4 and LibreOffice output.
11. ODF package writing, found by T23.16.01. FR-ODP-010 sorts manifest-listed resources, but signature files under META-INF are not listed; the writer sorts them with the other files. FR-ODP-012 gives no extension rule for Media/, so the caller supplies a lowercase alphanumeric one. FR-ODP-370's fixed namespace order is unspecified; the writer uses the order of the OdfNamespaces table. The child order of manifest:encryption-data (algorithm, key derivation, start-key generation) is unconfirmed against the ODF 1.4 schema; the schema validation of FR-ODP-431 confirms it.
12. Encryption on save, found by T23.14.04. FR-ODP-346 does not name the `manifest:start-key-generation-name` URI; the writer uses `http://www.w3.org/2001/04/xmlenc#sha256` and the reader accepts it and the xmldsig form. Encrypted entries are always deflated at level 6, because the reader always inflates, so already-compressed media are not stored. Whether LibreOffice opens the output (TR-ODP-009) is untested. Measured with LibreOffice 26.8.4 since: it opens the output, and it writes the xmldsig form with AES-CBC and 100,000 iterations for Blowfish.
13. Target profiles and flat output, found by T23.16.06. FR-ODP-392 omissions have no diagnostic code; PS2305 is used, with PS2342 for glow, soft edge and shadow blur (FR-ODP-401), and a dedicated code should be added. The spec names only `meta:creator-initials` as post-1.2, so the ODF 1.2 profile drops little. It does not say that any extension setting other than None keeps unknown namespaces, which is the default. In flat output automatic style names share one scope, so the styles and content tables take distinct prefixes and a clash throws; package files no element refers to cannot be carried in a flat file and are reported as omissions.
14. AES-GCM and Argon2id, found by T23.20.01. ODF 1.4 Part 2 does not define AES-GCM or Argon2id; they come from OASIS OFFICE-4153, fixed in ODF 1.5, so FR-ODP-347's "as ODF 1.4 defines" cannot be met literally. Where OFFICE-4153 is silent the implementation stores ciphertext followed by a 16-byte tag with no associated data and feeds Argon2 the SHA-256 start key for a 32-byte key. The writer uses LibreOffice's experimental URN and `loext:` attributes so current producers open the file; its parameters (3 passes, 64 MiB, 4 lanes) and the hostile-manifest bounds (4 GiB, 2^24 block operations) are not in the spec. Interop with LibreOffice is untested. Settled by measurement with LibreOffice 26.8.4: see FR-ODP-347.
15. Whole-package encryption layout, found by T23.20.02. FR-ODP-348 and open question 14 do not define the `encrypted-package` layout; the default is an outer ZIP whose manifest lists `encrypted-package` with encryption data, whose decrypted and inflated bytes are a complete inner ODF package, with other outer entries ignored. The test fixtures are made by an independent script, not by LibreOffice, so a real producer's file may differ. A CBC entry without a checksum cannot verify a password, so a wrong password surfaces as PS3208 rather than InvalidPasswordException. Argon2id runs twice for a GCM entry (verifier and decryptor). Confirmed with files of LibreOffice 26.8.4.
16. Master text styles on ODF save, found by T23.16.03. The chapter 08 theme model and a master text-styles accessor on SlideMaster do not exist, so the writer takes explicit inputs; text color waits for run fills (T11.28.01). FR-ODP-199 and FR-ODP-380 do not say how bullets are encoded inside presentation styles; a one-level text:list-style is nested in each outline style, unchecked against the RelaxNG schema until FR-ODP-431. SR-ODP-001 requires cm for lengths, but font sizes are written in pt, which is exact; the requirement should exempt font sizes or the writer must change. A nonzero baseline uses a 58% size by default.
17. Master pages on ODF save, found by T23.16.04. The AutoLayout numbering (open question 7), the meaning of n in AL<n>T<k> and the page names <master> - <layout> are defaults not checked against LibreOffice output; several layout combinations have no row and read back as cust. FR-ODP-089 names three marker attributes, but ps:master-name and ps:layout-name were added because the master name cannot be recovered from the page name. Only layout placeholders are written as frames, with bounds supplied by the caller until shapes have transforms (S09.02); non-text placeholders are empty text boxes, Unknown and Media placeholders are written as object with PS2305, and only solid backgrounds become drawing-page styles.
18. Pages, found by T23.16.05. Date, slide number, footer and header placeholders are carried as declarations and display flags (FR-ODP-084, FR-ODP-201, FR-ODP-376), not as slide frames, so a custom position on a slide is lost on save. FR-ODP-415 maps clipArt, media and dgm to object, while table 5.2 uses graphic for clipArt and orgchart for dgm; the table is followed, with PS2360 for ClipArt, Media, Unknown and SlideImage, whereas master pages report PS2305. Empty graphic, chart, table and object placeholders are written as empty text boxes, unchecked against LibreOffice. Display flags are always written because the chapter does not state the ODF default. Header and footer model types do not exist yet, so the writer takes records mirroring spec 07 §3.4.
19. Notes, comments, metadata and settings, found by T23.17.04 and T23.17.05. The readers of S23.13 exist. The reply links office:name, loext:parent-name and loext:resolved are read and written; LibreOffice Impress 26.8 drops all three when it saves, so its files have top-level comments only. The settings item names were checked against files that LibreOffice 26.8 wrote: the print items start with IsPrint and SlidesPerHandout holds the handout layout; it writes no ZoomType or ZoomFactor. Properties without a table row, such as category and company, are not written; a slide range's end and FrameSlides have no ODF form and are recorded as omissions. A date without an offset is written back with the offset zero, because the model has no place for the missing offset (SR-ODP-006).
20. Text, media and fonts writers, found by T23.17.02 and T23.17.03. The model has no picture, media or OLE shapes, slide-name map or rendering services yet, so the writers take internal source records and callbacks the save pipeline must supply. FR-PPT-330's OOXML-in-compound-file wrapper is written by OdfMediaWriter following MS-OLEDS, with the class id, ProgId and user type from the caller. ODF cannot say which style an embedded font file is for, so one file per typeface is written. Media uses LibreOffice's draw:plugin with application/vnd.sun.star.media, which the chapter does not name. A paragraph without a bullet ends the list and restarts numbering, unlike model §6.2. The run colour waits for text fill in the model.
21. ODF paragraphs and spans, found by T23.08.01. Formatting is declared only through extension seams until T23.08.03 and T23.08.04 map properties, and fields without a mapper are preserved without their cached text until T23.08.05. Without an extension, link and meta wrappers give their text to the paragraph and their style names are dropped with PS2325. Levels come from list nesting, list attributes are unread and headers read as items, pending T23.08.02. Ruby wrapper attributes are not kept, so the writer must re-wrap preserved ruby text with its base runs. Only the innermost span's style and class names are recorded. Spec 23 is silent on nested span formatting, wrapper attributes and text:class-names, and U+000B, U+2028 and U+2029 become line breaks without a diagnostic.
22. ODF lists, found by T23.08.02. Image bullets become a character bullet with PS2326 until Bullet.Picture exists. Spec 23 lists no number-format strings, so the common ones are used; Arabic is told apart by its first items, and the traditional Chinese and Japanese-Korean schemes cannot be told apart in ODF. Formats without a plain form use the nearest punctuated one, and a restart that continues the same scheme and start cannot be expressed. The reader takes one extension, so the list, paragraph, text and field mappers still need a composite before a document reader can use them all.
23. ODF paragraph properties, found by T23.08.03. style:line-spacing is approximated as a percentage of a line 1.2 times the font size, an assumed factor, with PS2325. Percent lengths, vertical writing modes, text-align-last values other than justify, tab leaders and char tabs other than a full stop are reported with PS2325 and not declared.
24. ODF text properties, found by T23.08.04. Colour, window font colour, shadow, outline, opacity and underline colour have no run slot until T11.28.01, so they are reported with PS2325 and kept only as style names, short of FR-ODP-197. Kerning true is read as a 1 pt threshold, a choice of this implementation.
25. ODF links and fields, found by T23.08.05. A date field without a usable data style reads as format 0 and a time field as datetime11, and presentation display flags default to true; neither is in the spec. DateTimeItem of spec 07 §3.4 does not exist, so header and footer settings use internal records. Link attributes are preserved on the paragraph and link style names are not recorded. Year-first dates match the nearest format. Nothing in a loader yet builds the mappers or resolves links and declarations.
26. OpenPGP encryption, found by T23.21.01. ODF 1.4 Part 2 does not say what `manifest:CipherValue` holds or how the key of an entry comes from it. Measured with LibreOffice 26.8.4 on packages made by the team: the value is an OpenPGP message (RFC 9580) whose literal data is the session key of 32 octets, and this is the AES key of every entry. A package whose entry key is the SHA-256 of the session key is not opened by it. `manifest:encryption-method` and `manifest:PGPKeyPacket` are optional and left out; `manifest:PGPKeyID` holds the 8 octets of the key ID. LibreOffice opened six packages of PowerSharp (RSA 2048, P-256, and both; ODF 1.3 and 1.4) by hand. Curve25519 and Curve448 have no key agreement in the .NET 10 framework, and messages with the OCB packet of GnuPG (type 20, not in RFC 9580) or with version 2 integrity protected data cannot be opened, because the framework has no OCB: PS2336.
