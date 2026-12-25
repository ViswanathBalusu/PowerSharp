# E23 — OpenDocument presentation I/O

- Status: todo
- Milestones: M5, M6, M7
- Priority: P1
- Spec: [23-odp-io.md](../spec/23-odp-io.md)
- Depends on: E06, E07, E08, E09, E10, E11, E13, E14, E15, E16, E19, E20, E21, E22, E32, E38
- Goal: ODP, OTP and FODP documents from LibreOffice and other producers load into the format-agnostic model with their styles resolved and save back as conformant ODF 1.3 that LibreOffice and PowerPoint open without errors, with every lossy mapping planned and reported as data.

## Scope

Packages, manifests and flat documents; XML processing, versions and preservation; the style engine; master pages, presentation page layouts, pages and placeholders; shapes, custom shapes and enhanced geometry; fills, strokes and effects; text, lists and fields; tables and templates; images, media, embedded objects and fonts; charts; SMIL animation and transitions; notes, handouts, comments, metadata, settings and shows; ODF encryption and signatures; the ODP writer; the conversion planner and reports; PowerSharp round-trip extensions; conformance validation; limits; the ODF agent surface; corpus, interop, visual, fuzz and performance tests; documentation. ZIP is E06, XML-DSig primitives are E32, MathML conversion is E19, and the model types belong to their area epics.

## Exit criteria

1. Every P0 and P1 requirement of chapter 23 is implemented and tested (TR-ODP-011).
2. The ODF corpus loads without exceptions; ODP → ODP round-trips pass the canonical comparison; written files validate against the ODF 1.3 RelaxNG schemas and open in LibreOffice and PowerPoint.
3. PPTX → ODP → PPTX preserves every element not reported as lossy; with round-trip markers, masters and layouts survive.
4. Encryption interoperates with LibreOffice in both directions; visual thresholds RR-ODP-004 and RR-ODP-005 hold; 72 hours of fuzzing find no new crashes.
5. ODF formats in `previewConversion`, the `odpSaveOptions` schema, ODF `DeckView` fields and PSL2301–PSL2303 ship with schemas and catalog entries.

## Stories

### S23.01 — Package reader, manifest and flat documents

- Status: todo
- Milestone: M5
- Priority: P1
- Depends on: S06.01, S01.09, S05.01, S05.02
- Spec: FR-ODP-001..012, FR-ODP-020..024, IR-ODP-001, IR-ODP-002
- Story: As a server developer, I want ODP, OTP and FODP files opened safely and consistently, so that every producer's packages reach the mappers in the same shape.
- Acceptance criteria:
  1. Every corpus package opens; misplaced or missing `mimetype` and manifests are repaired with diagnostics.
  2. Flat documents with large inline images load with bounded memory.

#### T23.01.01 — Package open and mimetype

- Status: done
- Estimate: S
- Depends on: none
- Spec: FR-ODP-001, FR-ODP-002, FR-ODP-005
- Files: src/PowerSharp/Formats/Odf/OdfPackage.cs, src/PowerSharp/Formats/Odf/OdfFormatDetection.cs
- Done when: Packages open through the E06 ZIP reader; the `mimetype` entry identifies ODP or OTP, misplacement or compression is accepted with `PS2301`, a missing entry falls back to the manifest; the core XML parts are located in dependency order.
- Tests: tests/PowerSharp.Tests/Formats/Odf/OdfPackageTests.cs covers a normal package, a compressed `mimetype`, a missing `mimetype` and a missing `styles.xml`.

#### T23.01.02 — Manifest reader and reconstruction

- Status: done
- Estimate: S
- Depends on: T23.01.01
- Spec: FR-ODP-003, FR-ODP-004, FR-ODP-007
- Files: src/PowerSharp/Formats/Odf/Manifest/ManifestReader.cs, src/PowerSharp/Formats/Odf/Manifest/ManifestEntry.cs
- Done when: Manifest entries parse with media types, sizes, view modes and encryption data; subdocument directories are identified by media type; a missing manifest is reconstructed (`PS2302`) and disagreements with the ZIP are reported (`PS2303`).
- Tests: tests/PowerSharp.Tests/Formats/Odf/Manifest/ManifestReaderTests.cs covers each attribute, reconstruction and both mismatch directions.

#### T23.01.03 — Resources, thumbnails and preserved files

- Status: done
- Estimate: S
- Depends on: T23.01.02, T01.07.02
- Spec: FR-ODP-006, FR-ODP-008, FR-ODP-009
- Files: src/PowerSharp/Formats/Odf/OdfResourceRegistry.cs
- Done when: `Pictures/`, `Media/` and other resources register as blob ranges by path and hash without reading; the thumbnail maps to the model; RDF, configuration, Basic, Scripts and unknown files are preserved with their manifest entries.
- Tests: tests/PowerSharp.Tests/Formats/Odf/OdfResourceRegistryTests.cs asserts no payload reads during load (blob counters) and preservation of `Configurations2/`.

#### T23.01.04 — Flat ODP reader

- Status: done
- Estimate: M
- Depends on: T23.01.01
- Spec: FR-ODP-020, FR-ODP-021, FR-ODP-022
- Files: src/PowerSharp/Formats/Odf/Flat/FlatOdfReader.cs, src/PowerSharp/Formats/Odf/Flat/Base64BlobDecoder.cs
- Done when: `office:document` roots are split into virtual parts (meta, settings, styles, content), inline base64 decodes streaming into blobs, and inline subdocuments read like package subdocuments.
- Tests: tests/PowerSharp.Tests/Formats/Odf/Flat/FlatOdfReaderTests.cs loads a 100 MB flat file with peak managed memory under 64 MB and equal models for a package and its flat twin.

#### T23.01.05 — Templates, options and format registration

- Status: done
- Estimate: S
- Depends on: T23.01.01, T22.22.01
- Spec: FR-ODP-024, IR-ODP-001, IR-ODP-002
- Files: src/PowerSharp/Formats/Odf/OdpLoadOptions.cs, src/PowerSharp/Formats/Odf/OdpSaveOptions.cs, src/PowerSharp/Formats/Odf/OdfEncryptionOptions.cs, src/PowerSharp/Formats/FormatTable.cs
- Done when: Options records exist with defaults and validation of spec §3.3; OTP loads as a template; ODP, OTP and FODP register in the format table; public API is baselined.
- Tests: tests/PowerSharp.Tests/Formats/Odf/OdpOptionsTests.cs covers defaults, validation (`Aes256Gcm` without `Odf14`, `Flat` with `Template`) and dispatch by extension.

#### T23.01.06 — Presentation loader

- Status: done
- Estimate: L
- Depends on: T23.01.05, T23.04.03, T23.13.05, T23.14.03
- Spec: IR-ODP-002, IR-ODP-004, FR-ODP-340, FR-ODP-393, FR-ODP-453
- Files: src/PowerSharp/Formats/Odf/OdpPresentationLoader.cs, src/PowerSharp/Formats/Odf/OdfFormat.cs, src/PowerSharp/Formats/Odf/OdfSourceDocument.cs, src/PowerSharp/Formats/Odf/Crypto/OdfPackageDecryption.cs
- Done when: `Presentation.Load` reads ODP, OTP and FODP, encrypted ones with the password; what no reader maps is kept for ODF or reported.
- Tests: tests/PowerSharp.Tests/Formats/Odf/OdpPresentationLoaderTests.cs

### S23.02 — XML processing, versions and preservation

- Status: todo
- Milestone: M5
- Priority: P1
- Depends on: S23.01, S01.05
- Spec: FR-ODP-030..036, SR-ODP-001..008
- Story: As a format implementer, I want one hardened, namespace-correct XML layer that preserves what it does not understand, so that ODP round-trips keep producer extensions.
- Acceptance criteria:
  1. Unknown elements and attributes from the corpus are re-emitted unchanged by the ODP writer.
  2. All value syntaxes parse with the exact conversions of SR-ODP-001 to SR-ODP-008.

#### T23.02.01 — Namespaces and versions

- Status: done
- Estimate: S
- Depends on: T23.01.01
- Spec: FR-ODP-030, FR-ODP-031, FR-ODP-032
- Files: src/PowerSharp/Formats/Odf/Xml/OdfNamespaces.cs, src/PowerSharp/Formats/Odf/Xml/OdfXmlReaderFactory.cs
- Done when: Readers use the hardened settings; namespaces are matched by URI from a static table; `office:version` handling follows FR-ODP-031; OpenOffice.org 1.x namespaces raise `UnsupportedFormatException`.
- Tests: tests/PowerSharp.Tests/Formats/Odf/Xml/OdfNamespacesTests.cs covers prefix remapping, each version and the legacy namespace rejection.

#### T23.02.02 — Foreign content preservation

- Status: done
- Estimate: M
- Depends on: T23.02.01, T01.05.01
- Spec: FR-ODP-033, FR-ODP-034
- Files: src/PowerSharp/Formats/Odf/Xml/OdfPreservationCapture.cs
- Done when: Foreign and unmapped elements and attributes are captured as `Odf` payloads with namespace declarations at the nearest anchor, reported once per name (`PS2305`); known extension attributes are honoured or preserved per `ReadExtensions`.
- Tests: tests/PowerSharp.Tests/Formats/Odf/Xml/OdfPreservationCaptureTests.cs injects foreign content at element, attribute and child positions and asserts byte-identical re-emission after T23.16.01.

#### T23.02.03 — ID table and references

- Status: done
- Estimate: S
- Depends on: T23.02.01
- Spec: FR-ODP-035, FR-ODP-036
- Files: src/PowerSharp/Formats/Odf/Xml/OdfIdTable.cs
- Done when: `xml:id` and `draw:id` values resolve to elements with duplicates reported (`PS2306`); `meta:generator` is recorded for producer rules.
- Tests: tests/PowerSharp.Tests/Formats/Odf/Xml/OdfIdTableTests.cs covers forward references, duplicates and generator parsing.

#### T23.02.04 — Value parsers

- Status: done
- Estimate: M
- Depends on: T23.02.01
- Spec: SR-ODP-001, SR-ODP-002, SR-ODP-003, SR-ODP-004, SR-ODP-005, SR-ODP-006, SR-ODP-007, SR-ODP-008
- Files: src/PowerSharp/Formats/Odf/Values/OdfLength.cs, src/PowerSharp/Formats/Odf/Values/OdfAngle.cs, src/PowerSharp/Formats/Odf/Values/OdfColor.cs, src/PowerSharp/Formats/Odf/Values/OdfDuration.cs, src/PowerSharp/Formats/Odf/Values/OdfDateTime.cs
- Done when: Lengths, percentages, angles, colors, durations, SMIL clock values, dates, numbers, booleans and names parse and format with the exact rules, invalid values reporting `PS2308`.
- Tests: tests/PowerSharp.Tests/Formats/Odf/Values/OdfValueTests.cs covers every unit, rounding, the six-decimal `cm` writer and invariant-culture parsing under a German current culture.

### S23.03 — Style engine

- Status: todo
- Milestone: M5
- Priority: P1
- Depends on: S23.02
- Spec: FR-ODP-050..059
- Story: As a content-processing developer, I want ODF styles resolved into the model's declared values, so that ODP formatting looks the same after loading even though the model has no named graphic styles.
- Acceptance criteria:
  1. Effective formatting of every corpus element equals the ODF style resolution.
  2. Declared values appear only where the model would otherwise inherit something different.

#### T23.03.01 — Style index and font faces

- Status: done
- Estimate: M
- Depends on: T23.02.04
- Spec: FR-ODP-050, FR-ODP-056, FR-ODP-057
- Files: src/PowerSharp/Formats/Odf/Styles/OdfStyleIndex.cs, src/PowerSharp/Formats/Odf/Styles/OdfFontFaces.cs
- Done when: Common, automatic (scoped per file) and default styles of every family are indexed with their property elements, and font faces resolve to typefaces with generic family and pitch.
- Tests: tests/PowerSharp.Tests/Formats/Odf/Styles/OdfStyleIndexTests.cs asserts scoping (same automatic name in both files) and font-face resolution.

#### T23.03.02 — Resolution, inheritance and cycles

- Status: done
- Estimate: M
- Depends on: T23.03.01
- Spec: FR-ODP-051, FR-ODP-052
- Files: src/PowerSharp/Formats/Odf/Styles/OdfStyleResolver.cs
- Done when: Properties resolve per property along parent chains to defaults; missing parents (`PS2306`) and cycles (`PS2307`) resolve against the default style; results are cached per (style, property).
- Tests: tests/PowerSharp.Tests/Formats/Odf/Styles/OdfStyleResolverTests.cs covers per-property merge, a three-level chain, a missing parent and a cycle.

#### T23.03.03 — Shape property emission

- Status: done
- Estimate: M
- Depends on: T23.03.02
- Spec: FR-ODP-053
- Files: src/PowerSharp/Formats/Odf/Styles/ShapeStyleEmitter.cs
- Done when: Presentation and graphic chains resolve in order for each shape, and declared model values are emitted only where they differ from the inherited model value (placeholder chain or model default).
- Tests: tests/PowerSharp.Tests/Formats/Odf/Styles/ShapeStyleEmitterTests.cs asserts no declared values for an unformatted placeholder and full values for a styled free shape.

#### T23.03.04 — Paragraph and text property emission

- Status: done
- Estimate: S
- Depends on: T23.03.02
- Spec: FR-ODP-054
- Files: src/PowerSharp/Formats/Odf/Styles/TextStyleEmitter.cs
- Done when: Paragraph and text styles (including class and conditional style names) resolve into declared paragraph and run properties only where they differ from inherited values.
- Tests: tests/PowerSharp.Tests/Formats/Odf/Styles/TextStyleEmitterTests.cs covers a span overriding a paragraph style and an outline-level paragraph with no overrides.

#### T23.03.05 — Preserved style names and data styles

- Status: done
- Estimate: S
- Depends on: T23.03.02
- Spec: FR-ODP-058, FR-ODP-059
- Files: src/PowerSharp/Formats/Odf/Styles/StyleNameMemory.cs, src/PowerSharp/Formats/Odf/Styles/DataStyleParser.cs
- Done when: Each element records the style names it used as preserved data; date and time data styles parse into component descriptions used by field mapping.
- Tests: tests/PowerSharp.Tests/Formats/Odf/Styles/DataStyleParserTests.cs covers six date styles and two time styles.

### S23.04 — Master pages, layouts, pages and placeholders

- Status: todo
- Milestone: M5
- Priority: P1
- Depends on: S23.03, S07.01, S07.02, T22.04.03
- Spec: FR-ODP-055, FR-ODP-080..092, SR-ODP-030
- Story: As a document-generation developer, I want ODP master pages and AutoLayouts as masters, layouts and placeholders, so that decks from LibreOffice can be filled through layouts like PPTX decks.
- Acceptance criteria:
  1. Every corpus slide has a master and layout, and placeholder chains resolve.
  2. PowerSharp-written ODP regroups into the original masters and layouts.

#### T23.04.01 — Master pages and outline styles

- Status: done
- Estimate: M
- Depends on: T23.03.03
- Spec: FR-ODP-085, FR-ODP-055
- Files: src/PowerSharp/Formats/Odf/Masters/MasterPageReader.cs, src/PowerSharp/Formats/Odf/Masters/OutlineStyleMapper.cs
- Done when: Master pages map name, slide size (first wins, `PS2338`), first slide number, background, background objects and placeholders; outline styles map to master title, body levels 1–9, subtitle, notes, background and background-object styles.
- Tests: tests/PowerSharp.Tests/Formats/Odf/Masters/MasterPageReaderTests.cs asserts master text styles for a LibreOffice default template and the size conflict.

#### T23.04.02 — Presentation page layouts to layouts

- Status: done
- Estimate: M
- Depends on: T23.04.01
- Spec: FR-ODP-086, FR-ODP-091, SR-ODP-030
- Files: src/PowerSharp/Formats/Odf/Masters/OdfLayoutSynthesis.cs, src/PowerSharp/Formats/Odf/Tables/OdfPlaceholderMap.cs
- Done when: Each used (master page, page layout) pair becomes a layout typed by table 5.2 with placeholder boxes from the page layout or the shared AutoLayout rules; missing placeholders are added; unmatched ones become shapes (`PS2311`); `PS2310` is reported.
- Tests: tests/PowerSharp.Tests/Formats/Odf/Masters/OdfLayoutSynthesisTests.cs covers every row of table 5.2 and percent-based placeholder boxes.

#### T23.04.03 — Slides and drawing-page properties

- Status: done
- Estimate: S
- Depends on: T23.04.01
- Spec: FR-ODP-080, FR-ODP-081, FR-ODP-082, FR-ODP-083, FR-ODP-084
- Files: src/PowerSharp/Formats/Odf/Slides/PageReader.cs
- Done when: Pages map names (default `page<n>` kept as preserved data only), masters (`PS2309` fallback), backgrounds including the not-visible case, master-object visibility, hidden flag and headers-and-footers visibility.
- Tests: tests/PowerSharp.Tests/Formats/Odf/Slides/PageReaderTests.cs covers each attribute.

#### T23.04.04 — Placeholders

- Status: done
- Estimate: S
- Depends on: T23.04.02
- Spec: FR-ODP-087, FR-ODP-088
- Files: src/PowerSharp/Formats/Odf/Slides/PlaceholderReader.cs
- Done when: Class frames become placeholders linked by type and ordinal, bounds inherit unless user-transformed, empty placeholders are marked, and titles on title layouts become centered titles.
- Tests: tests/PowerSharp.Tests/Formats/Odf/Slides/PlaceholderReaderTests.cs covers inherited and user-transformed bounds and each class.

#### T23.04.05 — Round-trip markers and master regrouping

- Status: done
- Estimate: M
- Depends on: T23.04.02
- Spec: FR-ODP-089, FR-ODP-090
- Files: src/PowerSharp/Formats/Odf/Masters/MasterRegrouper.cs
- Done when: Master pages with `ps:master-id`, `ps:layout-id` and `ps:layout-shape` markers regroup into one master with one layout per page and layout shapes restored; without markers each master page stays a master.
- Tests: tests/PowerSharp.Tests/Formats/Odf/Masters/MasterRegrouperTests.cs round-trips a two-master, eleven-layout deck through the writer (T23.16.04) and asserts identical structure.

#### T23.04.06 — Layers

- Status: done
- Estimate: XS
- Depends on: T23.04.03
- Spec: FR-ODP-092
- Files: src/PowerSharp/Formats/Odf/Slides/LayerMapper.cs
- Done when: Layer display and protection map to hidden flags and locks with layer names preserved.
- Tests: tests/PowerSharp.Tests/Formats/Odf/Slides/LayerMapperTests.cs covers a hidden and a protected layer.

### S23.05 — Shapes and frames

- Status: todo
- Milestone: M5
- Priority: P1
- Depends on: S23.04, S09.01, S09.02
- Spec: FR-ODP-110..131
- Story: As a content-processing developer, I want every ODF drawing element mapped to the shape model, so that ODP slides keep their geometry, order and interactions.
- Acceptance criteria:
  1. Shape kinds, bounds, rotation and z-order of corpus slides match LibreOffice's rendering.
  2. Connectors stay glued to their shapes.

#### T23.05.01 — Common attributes and transforms

- Status: done
- Estimate: M
- Depends on: T23.04.03
- Spec: FR-ODP-110, FR-ODP-111, FR-ODP-112, FR-ODP-113
- Files: src/PowerSharp/Formats/Odf/Shapes/ShapeCommonReader.cs, src/PowerSharp/Formats/Odf/Shapes/OdfTransform.cs
- Done when: Z-order, names, alternative text, bounds and `draw:transform` decomposition (spec §6.3, counterclockwise rotation, skew dropped with `PS2317`) map; shape IDs are allocated deterministically with `ps:shape-id` restoration.
- Tests: tests/PowerSharp.Tests/Formats/Odf/Shapes/OdfTransformTests.cs covers rotations of 30°, 90°, 270°, a flip via negative determinant, and a skew.

#### T23.05.02 — Rectangles, ellipses, lines, polygons

- Status: done
- Estimate: S
- Depends on: T23.05.01
- Spec: FR-ODP-114, FR-ODP-115, FR-ODP-116, FR-ODP-117, FR-ODP-118
- Files: src/PowerSharp/Formats/Odf/Shapes/BasicShapeReader.cs
- Done when: Rectangles with corner radius, ellipse kinds with angles, lines, polylines, polygons and regular polygons map to presets or custom geometry.
- Tests: tests/PowerSharp.Tests/Formats/Odf/Shapes/BasicShapeReaderTests.cs has one fixture per element and kind.

#### T23.05.03 — SVG path parser

- Status: done
- Estimate: M
- Depends on: T23.05.01
- Spec: FR-ODP-119
- Files: src/PowerSharp/Formats/Odf/Geometry/OdfPathGeometry.cs (uses the existing SvgPathParser of the library)
- Done when: Every SVG path command in absolute and relative form parses with `svg:viewBox` scaling; elliptical arcs convert to model arcs with the SVG endpoint-to-center conversion.
- Tests: tests/PowerSharp.Tests/Formats/Odf/Geometry/SvgPathParserTests.cs covers each command, implicit repeats, number syntax edge cases and arc flags.

#### T23.05.04 — Connectors and glue points

- Status: done
- Estimate: M
- Depends on: T23.05.02
- Spec: FR-ODP-120, FR-ODP-130
- Files: src/PowerSharp/Formats/Odf/Shapes/ConnectorReader.cs, src/PowerSharp/Formats/Odf/Tables/GluePointMap.cs
- Done when: Connector types, start and end shapes and glue points (default points by table 5.3, custom points as sites), and line skews map to connectors with connections.
- Tests: tests/PowerSharp.Tests/Formats/Odf/Shapes/ConnectorReaderTests.cs covers each connector type and default glue point on a rectangle and an ellipse.

#### T23.05.05 — Groups and frames

- Status: done
- Estimate: S
- Depends on: T23.05.01
- Spec: FR-ODP-123, FR-ODP-124, FR-ODP-125, FR-ODP-127
- Files: src/PowerSharp/Formats/Odf/Shapes/FrameReader.cs, src/PowerSharp/Formats/Odf/Shapes/GroupReader.cs
- Done when: Groups get union bounds with page-space children; frames dispatch on their first supported child keeping alternatives as fallbacks; text-box size limits and chained boxes map; page thumbnails become slide-image placeholders.
- Tests: tests/PowerSharp.Tests/Formats/Odf/Shapes/FrameReaderTests.cs covers an SVG and PNG pair, an object with replacement, a chained text box and nested groups.

#### T23.05.06 — Captions, measures, controls and 3D scenes

- Status: done
- Estimate: M
- Depends on: T23.05.05
- Spec: FR-ODP-121, FR-ODP-122, FR-ODP-126
- Files: src/PowerSharp/Formats/Odf/Shapes/CaptionReader.cs, src/PowerSharp/Formats/Odf/Shapes/MeasureConverter.cs
- Done when: Captions become callouts with adjust values from the caption point; measures become line and text groups with formatted values; controls, applets, floating frames and 3D scenes are preserved and reported.
- Tests: tests/PowerSharp.Tests/Formats/Odf/Shapes/CaptionReaderTests.cs and MeasureConverterTests.cs cover each caption type and measure placement.

#### T23.05.07 — Shape hyperlinks, actions and locks

- Status: done
- Estimate: S
- Depends on: T23.05.01
- Spec: FR-ODP-128, FR-ODP-129, FR-ODP-131
- Files: src/PowerSharp/Formats/Odf/Shapes/ShapeActionReader.cs, src/PowerSharp/Formats/Odf/Tables/OdfActionMap.cs
- Done when: `draw:a` links and event listeners map to click actions by table 5.6, and `style:protect` maps to locks.
- Tests: tests/PowerSharp.Tests/Formats/Odf/Shapes/ShapeActionReaderTests.cs has one case per table row.

### S23.06 — Custom shapes and enhanced geometry

- Status: todo
- Milestone: M5
- Priority: P1
- Depends on: S23.05, S09.03, S09.04, T22.10.03
- Spec: FR-ODP-140..149, SR-ODP-020, SR-ODP-021
- Story: As a server developer, I want LibreOffice custom shapes mapped to presets or exact custom geometry, so that ODP shapes render correctly and remain editable where possible.
- Acceptance criteria:
  1. Every custom shape in the corpus renders within RR-ODP-004.
  2. Presets with exact adjust conversions become presets; the rest become custom geometry.

#### T23.06.01 — Type resolution and preset table

- Status: done
- Estimate: L
- Depends on: T23.05.02
- Spec: FR-ODP-140, FR-ODP-141, SR-ODP-020, SR-ODP-021
- Files: src/PowerSharp/Formats/Odf/Geometry/CustomShapeTypeResolver.cs, src/PowerSharp/Formats/Odf/Tables/OdfPresetTable.cs, docs/research/odf-presets.md, src/PowerSharp/Formats/Odf/Shapes/CustomShapeReader.cs, src/PowerSharp/Formats/Odf/Geometry/EnhancedGeometry.cs
- Done when: `ooxml-`, `mso-spt` and named types resolve per FR-ODP-140 using the team-authored table with adjust conversions and evidence; approximate rows fall back to path geometry with the name preserved.
- Tests: tests/PowerSharp.Tests/Formats/Odf/Geometry/CustomShapeTypeResolverTests.cs checks table totality, each resolution path and the approximate fallback.

#### T23.06.02 — Enhanced path parser

- Status: done
- Estimate: M
- Depends on: T23.06.01
- Spec: FR-ODP-142
- Files: src/PowerSharp/Formats/Odf/Geometry/EnhancedPathParser.cs, src/PowerSharp/Formats/Odf/Geometry/EnhancedGeometryBuilder.cs, fuzz/PowerSharp.Fuzz/Targets/OdfGeometryTarget.cs
- Done when: Every command and parameter form parses into the shared custom-geometry converter input of E22, with constants bound to the frame geometry.
- Tests: tests/PowerSharp.Tests/Formats/Odf/Geometry/EnhancedPathParserTests.cs flattens each command and compares with reference polylines.

#### T23.06.03 — Equation parser

- Status: done
- Estimate: M
- Depends on: T23.06.02
- Spec: FR-ODP-143
- Files: src/PowerSharp/Formats/Odf/Geometry/OdfFormulaParser.cs, src/PowerSharp/Formats/Odf/Geometry/OdfFormulaToGuides.cs
- Done when: Formulas parse with precedence, functions and constants into expression trees emitted as guide chains (spec §6.5); invalid formulas evaluate to 0 with `PS2312`.
- Tests: tests/PowerSharp.Tests/Formats/Odf/Geometry/OdfFormulaParserTests.cs evaluates 100 random formulas against a reference evaluator within 1e-9 and fuzzes the parser.

#### T23.06.04 — Handles, text areas, glue points, mirroring, stretch points

- Status: done
- Estimate: S
- Depends on: T23.06.03
- Spec: FR-ODP-144, FR-ODP-145, FR-ODP-147, FR-ODP-148
- Files: src/PowerSharp/Formats/Odf/Geometry/EnhancedGeometryExtras.cs
- Done when: Handles, text rectangles, text rotation, flips, glue-point sites and stretch-point geometry map with originals preserved.
- Tests: tests/PowerSharp.Tests/Formats/Odf/Geometry/EnhancedGeometryExtrasTests.cs covers polar and XY handles and a stretch-point shape at two sizes.

#### T23.06.05 — Fontwork and extrusion

- Status: done
- Estimate: M
- Depends on: T23.06.01
- Spec: FR-ODP-146, FR-ODP-149
- Files: src/PowerSharp/Formats/Odf/Geometry/FontworkMapper.cs, src/PowerSharp/Formats/Odf/Geometry/ExtrusionMapper.cs
- Done when: Fontwork types map to text warps by table 5.4 with path modes approximated; extrusion attributes map to the nearest 3D settings with originals preserved.
- Tests: tests/PowerSharp.Tests/Formats/Odf/Geometry/FontworkMapperTests.cs covers the 24 fontwork names; ExtrusionMapperTests.cs covers depth, rotation and lighting.

### S23.07 — Fill, stroke, shadow and effects

- Status: todo
- Milestone: M5
- Priority: P1
- Depends on: S23.03, S10.01, S10.02, S10.03
- Spec: FR-ODP-160..175
- Story: As a server developer converting ODP to PDF, I want ODF graphic properties mapped faithfully, so that rendered slides look like LibreOffice's.
- Acceptance criteria:
  1. Visual corpus slides meet RR-ODP-004.
  2. Approximations (hatches, stepped gradients, markers) are reported.

#### T23.07.01 — Solid, bitmap and background fills

- Status: done
- Estimate: S
- Depends on: T23.03.03
- Spec: FR-ODP-160, FR-ODP-166, FR-ODP-167
- Files: src/PowerSharp/Formats/Odf/Formatting/OdfFillMapper.cs
- Done when: Fill kinds, colors and opacity map; bitmap fills map repeat, size, reference point, offsets and tile offsets; use-background fills map.
- Tests: tests/PowerSharp.Tests/Formats/Odf/Formatting/OdfFillMapperTests.cs covers each repeat mode and the nine reference points.

#### T23.07.02 — Gradients and transparency gradients

- Status: done
- Estimate: M
- Depends on: T23.07.01, T23.02.03
- Spec: FR-ODP-161, FR-ODP-162, FR-ODP-163, FR-ODP-164, FR-ODP-171
- Files: src/PowerSharp/Formats/Odf/Formatting/OdfGradientMapper.cs, src/PowerSharp/Formats/Odf/Tables/ProducerAngleRules.cs
- Done when: All six gradient styles, border, center, intensities, step counts, transparency gradients, multi-stop extensions and the producer-specific unitless-angle rule map per spec §6.6.
- Tests: tests/PowerSharp.Tests/Formats/Odf/Formatting/OdfGradientMapperTests.cs covers each style, step banding, alpha sampling and both angle interpretations.

#### T23.07.03 — Hatches

- Status: done
- Estimate: S
- Depends on: T23.07.01
- Spec: FR-ODP-165
- Files: src/PowerSharp/Formats/Odf/Formatting/HatchMapper.cs, src/PowerSharp/Formats/Odf/Tables/HatchPatternTable.cs
- Done when: Hatches map to preset patterns by table 5.5 with hatch and background colors, preserved and reported as `PS2315`.
- Tests: tests/PowerSharp.Tests/Formats/Odf/Formatting/HatchMapperTests.cs covers each style, angle class and density class.

#### T23.07.04 — Strokes, dashes and markers

- Status: done
- Estimate: M
- Depends on: T23.07.01
- Spec: FR-ODP-168, FR-ODP-169, FR-ODP-170
- Files: src/PowerSharp/Formats/Odf/Formatting/OdfStrokeMapper.cs, src/PowerSharp/Formats/Odf/Formatting/MarkerRecognizer.cs
- Done when: Stroke kind, width, color, opacity, joins and caps map; dashes match presets within 5% or become custom dashes; markers are recognized against reference outlines with size classes, unknown ones reported as `PS2316`.
- Tests: tests/PowerSharp.Tests/Formats/Odf/Formatting/OdfStrokeMapperTests.cs covers LibreOffice's standard dash and marker sets.

#### T23.07.05 — Shadows, glow and soft edges

- Status: done
- Estimate: S
- Depends on: T23.07.01
- Spec: FR-ODP-172, FR-ODP-173
- Files: src/PowerSharp/Formats/Odf/Formatting/OdfEffectMapper.cs
- Done when: Shadows map offsets to distance and direction with color, opacity and blur; glow and soft-edge attributes map when present.
- Tests: tests/PowerSharp.Tests/Formats/Odf/Formatting/OdfEffectMapperTests.cs covers four shadow quadrants and blur.

#### T23.07.06 — Text-area and object display properties

- Status: done
- Estimate: S
- Depends on: T23.03.03
- Spec: FR-ODP-174, FR-ODP-175
- Files: src/PowerSharp/Formats/Odf/Formatting/TextAreaMapper.cs
- Done when: Alignment, padding, auto-grow, fit-to-size, shrink, wrap and writing mode map to text-body settings; draw aspect, visible area and frame display properties are preserved or mapped.
- Tests: tests/PowerSharp.Tests/Formats/Odf/Formatting/TextAreaMapperTests.cs has one case per attribute value.

### S23.08 — Text, lists and fields

- Status: todo
- Milestone: M5
- Priority: P1
- Depends on: S23.03, S11.01, S11.02
- Spec: FR-ODP-190..207
- Story: As a content-processing developer, I want ODP text with lists, formatting, links and fields, so that text extraction, translation and rendering match LibreOffice.
- Acceptance criteria:
  1. Text of every corpus shape equals LibreOffice's text export.
  2. Bullets, numbering and indents match LibreOffice's rendering.

#### T23.08.01 — Paragraphs, spans and white space

- Status: done
- Estimate: S
- Depends on: T23.03.04
- Spec: FR-ODP-190, FR-ODP-191, FR-ODP-193, FR-ODP-207
- Files: src/PowerSharp/Formats/Odf/Text/OdfTextReader.cs
- Done when: Text bodies, paragraphs, spans, spaces, tabs, line breaks and ODF white-space processing map; bookmarks, metadata, notes and ruby are preserved; empty paragraphs keep end properties.
- Tests: tests/PowerSharp.Tests/Formats/Odf/Text/OdfTextReaderTests.cs covers white-space collapsing cases from the ODF specification and ruby preservation.

#### T23.08.02 — Lists and list styles

- Status: done
- Estimate: M
- Depends on: T23.08.01
- Spec: FR-ODP-192, FR-ODP-198, FR-ODP-199
- Files: src/PowerSharp/Formats/Odf/Text/OdfListMapper.cs, src/PowerSharp/Formats/Odf/Tables/NumberFormatMap.cs
- Done when: List nesting gives levels (10 clamped), headers suppress bullets, numbering continuity yields declared starts, list styles map bullet, number (table 5.8) and image levels with indents per spec §6.7, and master outline lists map.
- Tests: tests/PowerSharp.Tests/Formats/Odf/Text/OdfListMapperTests.cs covers both indent modes, continued and restarted numbering and each table 5.8 row.

#### T23.08.03 — Paragraph properties

- Status: done
- Estimate: M
- Depends on: T23.08.01
- Spec: FR-ODP-195
- Files: src/PowerSharp/Formats/Odf/Text/OdfParagraphPropertiesMapper.cs
- Done when: Alignment with writing direction, margins, indent, spacing, line height variants, tab stops converted to text-box-relative positions, writing mode, punctuation and line-break rules map.
- Tests: tests/PowerSharp.Tests/Formats/Odf/Text/OdfParagraphPropertiesMapperTests.cs covers each property and right-to-left `start` alignment.

#### T23.08.04 — Text properties

- Status: done
- Estimate: M
- Depends on: T23.08.01
- Spec: FR-ODP-196, FR-ODP-197
- Files: src/PowerSharp/Formats/Odf/Text/OdfTextPropertiesMapper.cs, src/PowerSharp/Formats/Odf/Tables/UnderlineMap.cs
- Done when: Fonts, sizes, weight, style, underline (table 5.7), strike, colors, caps, position, spacing, kerning, languages, highlight, shadow, outline and opacity map; unmappable properties are preserved with `PS2325`.
- Tests: tests/PowerSharp.Tests/Formats/Odf/Text/OdfTextPropertiesMapperTests.cs has one case per property and per underline row.

#### T23.08.05 — Hyperlinks and fields

- Status: done
- Estimate: S
- Depends on: T23.08.01, T23.03.05
- Spec: FR-ODP-194, FR-ODP-200, FR-ODP-201, FR-ODP-202, FR-ODP-206
- Files: src/PowerSharp/Formats/Odf/Text/OdfFieldMapper.cs
- Done when: Text links map (external, slide jumps, tooltips); page numbers become fields; document fields become text with preserved fields; header, footer and date-time declarations map; date fields pick the nearest format from data styles.
- Tests: tests/PowerSharp.Tests/Formats/Odf/Text/OdfFieldMapperTests.cs covers each field kind and six data styles.

### S23.09 — Tables

- Status: todo
- Milestone: M5
- Priority: P1
- Depends on: S23.08, S13.01
- Spec: FR-ODP-230..236, FR-ODP-382
- Story: As a document-generation developer, I want ODP tables and templates as tables and table styles, so that tabular content converts both ways.
- Acceptance criteria:
  1. Every corpus table becomes a table with matching grid, spans, borders and fills.
  2. Tables written to ODP render identically in LibreOffice.

#### T23.09.01 — Grid, rows, columns and cells

- Status: done
- Estimate: M
- Depends on: T23.05.05
- Spec: FR-ODP-230, FR-ODP-231, FR-ODP-232, FR-ODP-233
- Files: src/PowerSharp/Formats/Odf/Tables/OdfTableReader.cs
- Done when: Tables map names, repeated columns and rows with sizes, cells with spans and covered cells, and ragged rows are padded with `PS2327`.
- Tests: tests/PowerSharp.Tests/Formats/Odf/Tables/OdfTableReaderTests.cs covers repeats, spans and a ragged table.

#### T23.09.02 — Cell styles and borders

- Status: done
- Estimate: S
- Depends on: T23.09.01
- Spec: FR-ODP-234
- Files: src/PowerSharp/Formats/Odf/Tables/OdfCellStyleMapper.cs, src/PowerSharp/Formats/Odf/Text/WindowFontColor.cs
- Done when: Vertical alignment, borders (including double borders), padding, writing mode, fills and default text formatting map.
- Tests: tests/PowerSharp.Tests/Formats/Odf/Tables/OdfCellStyleMapperTests.cs covers border strings and double-line widths.

#### T23.09.03 — Table templates

- Status: done
- Estimate: S
- Depends on: T23.09.02
- Spec: FR-ODP-235, FR-ODP-236
- Files: src/PowerSharp/Formats/Odf/Tables/TableTemplateMapper.cs
- Done when: Templates map to table styles with part styles and flags, collected once per document.
- Tests: tests/PowerSharp.Tests/Formats/Odf/Tables/TableTemplateMapperTests.cs covers every template part and flag.

#### T23.09.04 — Table writer

- Status: done
- Estimate: M
- Depends on: T23.09.03, T23.16.02
- Spec: FR-ODP-382
- Files: src/PowerSharp/Formats/Odf/Writer/OdfTableWriter.cs
- Done when: Tables are written with columns, rows, cells, spans, covered cells and direct cell styles, plus a template and flags for `TemplateAndDirect`.
- Tests: tests/PowerSharp.Tests/Formats/Odf/Writer/OdfTableWriterTests.cs reads written tables back equal; TR-ODP-003 opens them in LibreOffice.

### S23.10 — Images, media, embedded objects and fonts

- Status: todo
- Milestone: M5
- Priority: P1
- Depends on: S23.05, S14.01, S15.01, S15.07
- Spec: FR-ODP-250..259
- Story: As a content-processing developer, I want pictures, media, objects and fonts from ODP packages, so that embedded content is complete and extractable.
- Acceptance criteria:
  1. Every corpus picture, media file and object is present with its preview.
  2. Nothing external is fetched during load.

#### T23.10.01 — Images and SVG fallbacks

- Status: done
- Estimate: S
- Depends on: T23.05.05
- Spec: FR-ODP-250, FR-ODP-251, FR-ODP-253
- Files: src/PowerSharp/Formats/Odf/Media/OdfImageReader.cs, src/PowerSharp/Formats/Odf/Media/OdfDocumentContent.cs
- Done when: Package images map to pictures by sniffed format, external images become linked pictures, and SVG and raster pairs become SVG pictures with fallbacks.
- Tests: tests/PowerSharp.Tests/Formats/Odf/Media/OdfImageReaderTests.cs covers a mislabeled media type, an external link and an SVG pair.

#### T23.10.02 — Picture properties

- Status: done
- Estimate: S
- Depends on: T23.10.01
- Spec: FR-ODP-252
- Files: src/PowerSharp/Formats/Odf/Media/PicturePropertiesMapper.cs
- Done when: Clip, luminance, contrast, color modes, opacity and mirroring map; gamma, channel adjustments and inversion are preserved with `PS2325`.
- Tests: tests/PowerSharp.Tests/Formats/Odf/Media/PicturePropertiesMapperTests.cs covers clip against images with and without DPI.

#### T23.10.03 — Media

- Status: done
- Estimate: S
- Depends on: T23.10.01
- Spec: FR-ODP-254
- Files: src/PowerSharp/Formats/Odf/Media/OdfMediaReader.cs
- Done when: Plugins become audio or video frames with loop, mute and volume and poster images.
- Tests: tests/PowerSharp.Tests/Formats/Odf/Media/OdfMediaReaderTests.cs covers an MP4 with poster and an MP3.

#### T23.10.04 — Embedded objects, OLE and replacements

- Status: done
- Estimate: M
- Depends on: T23.10.01, T23.01.02
- Spec: FR-ODP-255, FR-ODP-256, FR-ODP-257
- Files: src/PowerSharp/Formats/Odf/Objects/OdfObjectReader.cs
- Done when: Formula objects convert through E19 when available, other subdocuments become embedded objects with package blobs (`PS2319`), OLE objects keep their storage bytes, and replacement images become previews (SVM preserved, `PS2320`).
- Tests: tests/PowerSharp.Tests/Formats/Odf/Objects/OdfObjectReaderTests.cs covers a formula, a spreadsheet object, an OLE object and an SVM replacement.

#### T23.10.05 — Embedded fonts and inline images

- Status: done
- Estimate: S
- Depends on: T23.03.01
- Spec: FR-ODP-258, FR-ODP-259
- Files: src/PowerSharp/Formats/Odf/Media/OdfFontReader.cs, src/PowerSharp/Formats/Odf/Text/InlineImageConverter.cs
- Done when: Embedded fonts register as blobs with styles; as-character images become positioned pictures with `PS2325`.
- Tests: tests/PowerSharp.Tests/Formats/Odf/Media/OdfFontReaderTests.cs covers a four-style family; InlineImageConverterTests.cs covers position calculation.

### S23.11 — Charts

- Status: todo
- Milestone: M5
- Priority: P1
- Depends on: S23.10, S16.01
- Spec: FR-ODP-270..279, FR-ODP-383, FR-ODP-406
- Story: As a content-processing developer, I want ODF charts as native charts with data, so that charts stay editable and render consistently after conversion.
- Acceptance criteria:
  1. Corpus charts of P1 types become charts with equal data and comparable rendering.
  2. Charts written to ODP open as charts in LibreOffice.

#### T23.11.01 — Chart documents and local tables

- Status: done
- Estimate: M
- Depends on: T23.10.04
- Spec: FR-ODP-270, FR-ODP-272
- Files: src/PowerSharp/Formats/Odf/Charts/OdfChartReader.cs, src/PowerSharp/Formats/Odf/Charts/LocalTableReader.cs
- Done when: Chart subdocuments load with their local tables, and cell-range addresses resolve to categories, series names and values.
- Tests: tests/PowerSharp.Tests/Formats/Odf/Charts/LocalTableReaderTests.cs covers header rows and columns and each value type.

#### T23.11.02 — Chart classes

- Status: done
- Estimate: M
- Depends on: T23.11.01
- Spec: FR-ODP-271
- Files: src/PowerSharp/Formats/Odf/Charts/ChartClassMapper.cs
- Done when: Chart classes and properties map to chart types by table 5.9, including stacking, 3D and stock variants.
- Tests: tests/PowerSharp.Tests/Formats/Odf/Charts/ChartClassMapperTests.cs has one case per table row.

#### T23.11.03 — Series, labels, trendlines and error bars

- Status: done
- Estimate: M
- Depends on: T23.11.02
- Spec: FR-ODP-273
- Files: src/PowerSharp/Formats/Odf/Charts/SeriesMapper.cs
- Done when: Combination classes, secondary axes, data points, data labels, regression curves and error indicators map.
- Tests: tests/PowerSharp.Tests/Formats/Odf/Charts/SeriesMapperTests.cs covers each regression and error type.

#### T23.11.04 — Axes, titles, legend and plot area

- Status: done
- Estimate: M
- Depends on: T23.11.02
- Spec: FR-ODP-274, FR-ODP-275, FR-ODP-276
- Files: src/PowerSharp/Formats/Odf/Charts/AxisMapper.cs, src/PowerSharp/Formats/Odf/Charts/ChartLayoutMapper.cs
- Done when: Axes with scaling, grids, labels and tick marks, titles (subtitle as second paragraph), legend and plot-area, wall and floor formatting with 3D view approximations map.
- Tests: tests/PowerSharp.Tests/Formats/Odf/Charts/AxisMapperTests.cs covers logarithmic and reversed axes and each legend position.

#### T23.11.05 — Chart formatting and number formats

- Status: done
- Estimate: S
- Depends on: T23.11.03
- Spec: FR-ODP-277, FR-ODP-278, FR-ODP-279
- Files: src/PowerSharp/Formats/Odf/Charts/ChartFormattingMapper.cs, src/PowerSharp/Formats/Odf/Charts/NumberStyleConverter.cs
- Done when: Series fills, strokes, markers and text map; number styles convert to format codes (spec §6.9); unmapped content is preserved and unsupported classes render replacements with `PS2318`.
- Tests: tests/PowerSharp.Tests/Formats/Odf/Charts/NumberStyleConverterTests.cs covers number, percent, currency and date styles.

#### T23.11.06 — Chart writer

- Status: done
- Estimate: L
- Depends on: T23.11.05, T23.16.01
- Spec: FR-ODP-383, FR-ODP-406
- Files: src/PowerSharp/Formats/Odf/Writer/OdfChartWriter.cs
- Done when: Charts are written as chart subdocuments with local tables, styles and PNG replacements; chartex types become pictures (`PS2348`) and workbooks are dropped with values kept (`PS2365`).
- Tests: tests/PowerSharp.Tests/Formats/Odf/Writer/OdfChartWriterTests.cs reads written charts back equal for each P1 type; LibreOffice opens them (TR-ODP-003).

### S23.12 — Animation and transitions

- Status: todo
- Milestone: M5
- Priority: P1
- Depends on: S23.05, S20.01, S20.02
- Spec: FR-ODP-290..301, FR-ODP-386, SR-ODP-040
- Story: As a content-processing developer, I want ODP animations and transitions in the timing model and back, so that slide shows survive conversion between LibreOffice and PowerPoint.
- Acceptance criteria:
  1. Corpus timing trees convert to model trees that LibreOffice and PowerPoint play equivalently.
  2. Written SMIL timing opens and plays in LibreOffice.

#### T23.12.01 — Timing roots and containers

- Status: done
- Estimate: M
- Depends on: T23.05.01
- Spec: FR-ODP-290, FR-ODP-291, FR-ODP-292
- Files: src/PowerSharp/Formats/Odf/Timing/SmilTimingReader.cs
- Done when: Timing roots, main and interactive sequences, `par`, `seq` and `iterate` containers and every timing attribute map to the timing model.
- Tests: tests/PowerSharp.Tests/Formats/Odf/Timing/SmilTimingReaderTests.cs covers begin-value forms, repeat and fill values and iterate types.

#### T23.12.02 — Presets and node types

- Status: done
- Estimate: L
- Depends on: T23.12.01
- Spec: FR-ODP-293, SR-ODP-040
- Files: src/PowerSharp/Formats/Odf/Tables/AnimationPresetTable.cs, docs/research/odf-animation-presets.md
- Done when: Node types, preset classes, preset IDs with subtypes (team-authored table with evidence per row) and group IDs map; unknown presets become custom effects with `PS2322`.
- Tests: tests/PowerSharp.Tests/Formats/Odf/Tables/AnimationPresetTableTests.cs checks totality over the corpus presets and reverse-lookup inversion.

#### T23.12.03 — Behaviors and attribute names

- Status: done
- Estimate: M
- Depends on: T23.12.01
- Spec: FR-ODP-294, FR-ODP-296
- Files: src/PowerSharp/Formats/Odf/Timing/SmilBehaviorReader.cs, src/PowerSharp/Formats/Odf/Tables/AnimatedAttributeTable.cs, src/PowerSharp/Formats/Odf/Tables/TransitionFilterTable.cs
- Done when: Set, animate (attribute table 5.11 with value-expression conversion), motion (path conversion), color, transform, transition filter (table 5.12), audio and command behaviors map with values, key times, calc modes, formulas and from/to/by; key splines are approximated (`PS2321`).
- Tests: tests/PowerSharp.Tests/Formats/Odf/Timing/SmilBehaviorReaderTests.cs has one case per behavior and per attribute-name row.

#### T23.12.04 — Targets, build lists and invalid nodes

- Status: done
- Estimate: S
- Depends on: T23.12.03
- Spec: FR-ODP-295, FR-ODP-297, FR-ODP-298
- Files: src/PowerSharp/Formats/Odf/Timing/SmilTargetResolver.cs
- Done when: Targets resolve through the ID table with background and text sub-items and paragraph ranges; build lists are derived; invalid nodes are dropped with `PS2321` and empty containers removed.
- Tests: tests/PowerSharp.Tests/Formats/Odf/Timing/SmilTargetResolverTests.cs covers a by-paragraph build and a dangling target.

#### T23.12.05 — Transitions

- Status: done
- Estimate: M
- Depends on: T23.04.03
- Spec: FR-ODP-299, FR-ODP-300, FR-ODP-301
- Files: src/PowerSharp/Formats/Odf/Timing/OdfTransitionReader.cs, src/PowerSharp/Formats/Odf/Tables/SlideTransitionTable.cs
- Done when: Drawing-page transition properties, legacy transition styles and page-level transition filters map to transitions by table 5.13 with speed, advance and sound; unknown transitions are preserved with `PS2323`.
- Tests: tests/PowerSharp.Tests/Formats/Odf/Timing/OdfTransitionReaderTests.cs has one case per table row and per legacy style.

#### T23.12.06 — Timing and transition writer

- Status: done
- Estimate: L
- Depends on: T23.12.04, T23.12.05, T23.16.05
- Spec: FR-ODP-386
- Files: src/PowerSharp/Formats/Odf/Writer/SmilTimingWriter.cs, src/PowerSharp/Formats/Odf/Writer/OdfTransitionWriter.cs
- Done when: Timing trees are written as SMIL with presentation attributes and reverse tables, deterministic `xml:id` targets, and transitions in drawing-page styles (LibreOffice subtypes only with that extension).
- Tests: tests/PowerSharp.Tests/Formats/Odf/Writer/SmilTimingWriterTests.cs round-trips 25 timing fixtures through the reader to equal trees.

### S23.13 — Notes, handouts, comments, metadata, settings and shows

- Status: todo
- Milestone: M5
- Priority: P1
- Depends on: S23.04, S07.04, S07.05
- Spec: FR-ODP-320..329
- Story: As a content-processing developer, I want speaker notes, handouts, comments, properties and show settings from ODP files, so that nothing beyond the slides is lost.
- Acceptance criteria:
  1. Notes, comments and properties match LibreOffice's view of the corpus files.
  2. Custom shows reference the right slides.

#### T23.13.01 — Notes and notes master

- Status: done
- Estimate: S
- Depends on: T23.04.04
- Spec: FR-ODP-320, FR-ODP-321
- Files: src/PowerSharp/Formats/Odf/Slides/OdfNotesReader.cs
- Done when: Page notes become notes slides with slide images and bodies; the first master page notes become the notes master, others preserved with `PS2324`.
- Tests: tests/PowerSharp.Tests/Formats/Odf/Slides/OdfNotesReaderTests.cs covers a two-master deck with different notes layouts.

#### T23.13.02 — Handout master

- Status: done
- Estimate: XS
- Depends on: T23.04.01
- Spec: FR-ODP-322
- Files: src/PowerSharp/Formats/Odf/Slides/OdfHandoutReader.cs
- Done when: The handout master maps with placeholders and slides-per-page from thumbnails.
- Tests: tests/PowerSharp.Tests/Formats/Odf/Slides/OdfHandoutReaderTests.cs covers 1, 4 and 6 slides per page.

#### T23.13.03 — Comments

- Status: done
- Estimate: S
- Depends on: T23.04.03
- Spec: FR-ODP-323
- Files: src/PowerSharp/Formats/Odf/Review/OdfCommentReader.cs
- Done when: Standard and LibreOffice annotations become comments with author, initials, date, text and position, replies threaded where linked, authors deduplicated.
- Tests: tests/PowerSharp.Tests/Formats/Odf/Review/OdfCommentReaderTests.cs covers both element forms and a reply chain.

#### T23.13.04 — Metadata and custom properties

- Status: done
- Estimate: S
- Depends on: T23.02.04
- Spec: FR-ODP-324, FR-ODP-325
- Files: src/PowerSharp/Formats/Odf/Meta/OdfMetaReader.cs
- Done when: `meta.xml` maps by table 5.14 with preserved statistics and behaviours, and user-defined properties map by value type.
- Tests: tests/PowerSharp.Tests/Formats/Odf/Meta/OdfMetaReaderTests.cs covers every table row, keyword joining and each value type.

#### T23.13.05 — Settings, presentation settings, shows and scripts

- Status: done
- Estimate: S
- Depends on: T23.04.03
- Spec: FR-ODP-326, FR-ODP-327, FR-ODP-328, FR-ODP-329
- Files: src/PowerSharp/Formats/Odf/Settings/OdfSettingsReader.cs, src/PowerSharp/Formats/Odf/Settings/PresentationSettingsReader.cs
- Done when: View and print settings map where possible (others preserved, `PS2329`), `LoadReadonly` maps to read-only recommended, presentation settings and custom shows map by page name, and document-level forms and scripts are preserved.
- Tests: tests/PowerSharp.Tests/Formats/Odf/Settings/PresentationSettingsReaderTests.cs covers each setting and a show naming a missing page.

### S23.14 — ODF encryption

- Status: todo
- Milestone: M5
- Priority: P1
- Depends on: S23.01, S32.03
- Spec: FR-ODP-340..346, FR-ODP-350, NFR-ODP-004
- Story: As a compliance engineer, I want password-protected ODP files opened and written with current ODF encryption, so that protected decks can be processed and produced without LibreOffice.
- Acceptance criteria:
  1. LibreOffice-encrypted corpus files (Blowfish and AES) open with the right password and fail with `InvalidPasswordException` otherwise.
  2. PowerSharp-encrypted files open in LibreOffice.

#### T23.14.01 — Encryption data and detection

- Status: done
- Estimate: S
- Depends on: T23.01.02
- Spec: FR-ODP-340
- Files: src/PowerSharp/Formats/Odf/Crypto/OdfEncryptionData.cs
- Done when: Encryption data of every entry parses (algorithm, IV, start key, derivation, salt, iterations, checksum); encrypted documents without a password throw `EncryptedDocumentException`; `Inspect` reports algorithms.
- Tests: tests/PowerSharp.Tests/Formats/Odf/Crypto/OdfEncryptionDataTests.cs covers Blowfish and AES manifests and `Inspect` output.

#### T23.14.02 — Blowfish CFB decryption

- Status: done
- Estimate: M
- Depends on: T23.14.01
- Spec: FR-ODP-341, FR-ODP-345
- Files: src/PowerSharp/Security/Ciphers/Blowfish.cs, src/PowerSharp/Formats/Odf/Crypto/BlowfishCfbDecryptor.cs
- Done when: A managed, decrypt-only Blowfish passes Schneier's published test vectors, and CFB decryption with SHA-1 start keys and PBKDF2-HMAC-SHA1 decrypts legacy files (`PS2335`).
- Tests: tests/PowerSharp.Tests/Security/Ciphers/BlowfishTests.cs runs the reference vectors; corpus files from LibreOffice 3.x decrypt.

#### T23.14.03 — AES-256-CBC decryption and checksums

- Status: done
- Estimate: M
- Depends on: T23.14.01
- Spec: FR-ODP-341, FR-ODP-342, FR-ODP-343, FR-ODP-344
- Files: src/PowerSharp/Formats/Odf/Crypto/OdfEntryDecryptor.cs
- Done when: Entries decrypt streaming (CBC padding by count byte), inflate with raw DEFLATE under limits, and verify size and checksum; a checksum mismatch on the first entry throws `InvalidPasswordException`.
- Tests: tests/PowerSharp.Tests/Formats/Odf/Crypto/OdfEntryDecryptorTests.cs covers SHA-1 and SHA-256 start keys, both checksum URNs, a wrong password and a truncated entry.

#### T23.14.04 — AES-256-CBC encryption on save

- Status: done
- Estimate: M
- Depends on: T23.14.03, T23.16.01
- Spec: FR-ODP-346, FR-ODP-350, NFR-ODP-004
- Files: src/PowerSharp/Formats/Odf/Crypto/OdfEntryEncryptor.cs
- Done when: All entries except `mimetype`, the manifest and signature files are compressed and encrypted with per-entry salts and IVs from the injectable random source, the manifest records encryption data, the thumbnail is omitted by default, keys are zeroed, and key derivation runs in parallel where threads exist.
- Tests: tests/PowerSharp.Tests/Formats/Odf/Crypto/OdfEntryEncryptorTests.cs round-trips through the decryptor and checks determinism with the test random source; TR-ODP-009 opens output in LibreOffice.

### S23.15 — Signatures and macros

- Status: todo
- Milestone: M5
- Priority: P1
- Depends on: S23.01, S32.05
- Spec: FR-ODP-360..362, FR-ODP-364, FR-ODP-395
- Story: As a compliance engineer, I want ODF signatures reported and never left stale, and macros preserved but never run, so that signed and scripted ODP documents are handled safely.
- Acceptance criteria:
  1. Signed corpus files list their signers with validity.
  2. Editing a signed file removes its signatures with `PS2334`; an unchanged save keeps them valid.

#### T23.15.01 — Document signature reading and verification

- Status: done
- Estimate: M
- Depends on: T23.01.02
- Spec: FR-ODP-360
- Files: src/PowerSharp/Formats/Odf/Signatures/OdfSignatureReader.cs
- Done when: `documentsignatures.xml` signatures load into the signature list and verify through the E32 XML-DSig verifier with references resolved to package entries.
- Tests: tests/PowerSharp.Tests/Formats/Odf/Signatures/OdfSignatureReaderTests.cs covers a valid LibreOffice signature and a tampered entry.

#### T23.15.02 — Signature invalidation and verbatim copy

- Status: done
- Estimate: S
- Depends on: T23.15.01, T23.16.01
- Spec: FR-ODP-361, FR-ODP-395
- Files: src/PowerSharp/Formats/Odf/Writer/SignaturePolicy.cs
- Done when: Signature files are kept only when every signed entry is written byte-identical (unchanged entries copied verbatim), otherwise removed with `PS2334`.
- Tests: tests/PowerSharp.Tests/Formats/Odf/Writer/SignaturePolicyTests.cs covers unchanged save (signature valid after reload) and edited save (removed).

#### T23.15.03 — Macro preservation

- Status: done
- Estimate: S
- Depends on: T23.01.03
- Spec: FR-ODP-362, FR-ODP-364
- Files: src/PowerSharp/Formats/Odf/Scripts/OdfMacroPreserver.cs
- Done when: Basic and script content and macro signatures are preserved for ODF targets, listed by library name for `DeckView`, dropped for other targets with `PS0102`, and never executed.
- Tests: tests/PowerSharp.Tests/Formats/Odf/Scripts/OdfMacroPreserverTests.cs covers ODP → ODP preservation and ODP → PPTX removal.

### S23.16 — ODP writer: package, styles, masters and pages

- Status: todo
- Milestone: M5
- Priority: P1
- Depends on: S23.03, S06.01
- Spec: FR-ODP-010..012, FR-ODP-023, FR-ODP-370..377, FR-ODP-392..394, FR-ODP-440..442, FR-ODP-444
- Story: As a migrating user, I want PPTX decks saved as ODP with masters, layouts and placeholders that LibreOffice understands, so that recipients can edit them in LibreOffice.
- Acceptance criteria:
  1. An empty presentation and the M1 corpus decks save as ODP that LibreOffice opens and validates against the schema.
  2. Saving twice produces identical bytes.

#### T23.16.01 — Package and manifest writer

- Status: done
- Estimate: M
- Depends on: T23.01.02
- Spec: FR-ODP-010, FR-ODP-011, FR-ODP-012, FR-ODP-370, FR-ODP-394
- Files: src/PowerSharp/Formats/Odf/Writer/OdfPackageWriter.cs, src/PowerSharp/Formats/Odf/Writer/ManifestWriter.cs
- Done when: Packages are written with a stored `mimetype` first, the manifest, the core parts and resources in deterministic order and names, `office:version` per target and only used namespaces.
- Tests: tests/PowerSharp.Tests/Formats/Odf/Writer/OdfPackageWriterTests.cs asserts entry order, `mimetype` storage, manifest completeness and byte-identical repeated saves.

#### T23.16.02 — Automatic style generator

- Status: done
- Estimate: M
- Depends on: T23.16.01
- Spec: FR-ODP-371
- Files: src/PowerSharp/Formats/Odf/Writer/AutomaticStyleTable.cs
- Done when: Effective properties minus context are canonicalized and deduplicated into automatic styles with deterministic family-prefixed names, reusing preserved names for unchanged elements (spec §6.8).
- Tests: tests/PowerSharp.Tests/Formats/Odf/Writer/AutomaticStyleTableTests.cs covers deduplication, naming order and name reuse.

#### T23.16.03 — Master text styles and theme resolution

- Status: done
- Estimate: S
- Depends on: T23.16.02
- Spec: FR-ODP-372, FR-ODP-373, FR-ODP-440
- Files: src/PowerSharp/Formats/Odf/Writer/OutlineStyleWriter.cs
- Done when: Master text styles become the outline-style family with parent chains and safe names; theme colors and fonts resolve to values with `PS2340`.
- Tests: tests/PowerSharp.Tests/Formats/Odf/Writer/OutlineStyleWriterTests.cs asserts the style set, parent chain and resolved colors.

#### T23.16.04 — Master pages and page layouts writer

- Status: done
- Estimate: M
- Depends on: T23.16.03
- Spec: FR-ODP-374, FR-ODP-375, FR-ODP-441, FR-ODP-442
- Files: src/PowerSharp/Formats/Odf/Writer/MasterPageWriter.cs
- Done when: Each used (master, layout) pair becomes a master page with master and layout shapes on the background-objects layer, placeholders, a presentation page layout named by the AutoLayout table, page layouts from slide and notes sizes, and round-trip markers when enabled.
- Tests: tests/PowerSharp.Tests/Formats/Odf/Writer/MasterPageWriterTests.cs covers a master with three used layouts and the marker attributes.

#### T23.16.05 — Pages and placeholders writer

- Status: done
- Estimate: S
- Depends on: T23.16.04
- Spec: FR-ODP-376, FR-ODP-377, FR-ODP-444
- Files: src/PowerSharp/Formats/Odf/Writer/PageWriter.cs
- Done when: Slides are written as pages with unique names, drawing-page styles, master and layout references, header and footer declarations, and placeholders with class, emptiness and user-transformed flags.
- Tests: tests/PowerSharp.Tests/Formats/Odf/Writer/PageWriterTests.cs reads written pages back to equal slides.

#### T23.16.06 — Flat, template, version and extension modes

- Status: done
- Estimate: S
- Depends on: T23.16.01
- Spec: FR-ODP-023, FR-ODP-392, FR-ODP-393
- Files: src/PowerSharp/Formats/Odf/Writer/FlatOdfWriter.cs, src/PowerSharp/Formats/Odf/Writer/OdfTargetProfile.cs
- Done when: Flat output inlines binaries and subdocuments; templates use the template media type; `Odf12` and `Extensions` `None` profiles suppress later or foreign constructs and report what they omit; preserved ODF content is re-emitted.
- Tests: tests/PowerSharp.Tests/Formats/Odf/Writer/OdfTargetProfileTests.cs asserts no foreign attributes in strict output and equal content for package and flat outputs.

#### T23.16.07 — Presentation saver

- Status: done
- Estimate: L
- Depends on: T23.17.01, T23.18.01, T23.01.06
- Spec: IR-ODP-002, FR-ODP-346, FR-ODP-393, FR-ODP-394, FR-ODP-400
- Files: src/PowerSharp/Formats/Odf/OdpPresentationSaver.cs, src/PowerSharp/Formats/Odf/Writer/OdfDocumentComposer.cs
- Done when: `Presentation.Save` writes ODP, OTP and FODP, encrypted with the password of the presentation, and nothing is lost without a loss in the report.
- Tests: tests/PowerSharp.Tests/Formats/Odf/OdpPresentationSaverTests.cs

### S23.17 — ODP writer: shapes, text, media and document data

- Status: todo
- Milestone: M5
- Priority: P1
- Depends on: S23.16, S09.03
- Spec: FR-ODP-378..381, FR-ODP-384, FR-ODP-385, FR-ODP-387..391, FR-ODP-443
- Story: As a migrating user, I want shapes, text, pictures, media, notes, comments and properties written to ODP, so that converted decks are complete.
- Acceptance criteria:
  1. PPTX → ODP → PPTX preserves all elements not reported as lossy on the PPTX corpus.
  2. LibreOffice renders written decks within RR-ODP-005.

#### T23.17.01 — Shapes and geometry writer

- Status: done
- Estimate: L
- Depends on: T23.16.05, T23.06.03
- Spec: FR-ODP-378, FR-ODP-379
- Files: src/PowerSharp/Formats/Odf/Writer/OdfShapeWriter.cs, src/PowerSharp/Formats/Odf/Writer/EnhancedGeometryWriter.cs
- Done when: Presets are written as `ooxml-` custom shapes with modifiers and full generated paths, equations, handles, text areas and glue points; custom geometry as `non-primitive`; text warps as fontwork; transforms with counterclockwise radians and flips per FR-ODP-379.
- Tests: tests/PowerSharp.Tests/Formats/Odf/Writer/OdfShapeWriterTests.cs round-trips all 187 presets through the reader to equal geometry and renders 20 in LibreOffice.

#### T23.17.02 — Text writer

- Status: done
- Estimate: M
- Depends on: T23.16.05
- Spec: FR-ODP-380, FR-ODP-381, FR-ODP-443
- Files: src/PowerSharp/Formats/Odf/Writer/OdfTextWriter.cs, src/PowerSharp/Formats/Odf/Writer/OdfListStyleWriter.cs
- Done when: Paragraphs, spans, lists with automatic list styles, spaces, tabs, breaks, fields, declarations, margin-relative tab stops, text links and shape click actions are written.
- Tests: tests/PowerSharp.Tests/Formats/Odf/Writer/OdfTextWriterTests.cs round-trips 30 text fixtures to equal models.

#### T23.17.03 — Images, media, OLE and fonts writer

- Status: done
- Estimate: M
- Depends on: T23.16.01
- Spec: FR-ODP-384, FR-ODP-385, FR-ODP-390, FR-ODP-391
- Files: src/PowerSharp/Formats/Odf/Writer/OdfMediaWriter.cs, src/PowerSharp/Formats/Odf/Writer/FontFaceWriter.cs
- Done when: Pictures with SVG raster fallbacks, media, OLE objects with replacements, font-face declarations, embedded fonts and the thumbnail are written per options.
- Tests: tests/PowerSharp.Tests/Formats/Odf/Writer/OdfMediaWriterTests.cs covers each kind and the fallback generation through a fake rendering service.

#### T23.17.04 — Notes, handouts and comments writer

- Status: done
- Estimate: S
- Depends on: T23.16.05
- Spec: FR-ODP-387, FR-ODP-388
- Files: src/PowerSharp/Formats/Odf/Writer/OdfNotesWriter.cs, src/PowerSharp/Formats/Odf/Writer/OdfCommentWriter.cs
- Done when: Notes pages, notes layouts per master page, the handout master and comments (replies linked with the LibreOffice extension, otherwise flattened with `PS2353`) are written.
- Tests: tests/PowerSharp.Tests/Formats/Odf/Writer/OdfNotesWriterTests.cs and OdfCommentWriterTests.cs read written content back equal.

#### T23.17.05 — Metadata, settings and shows writer

- Status: done
- Estimate: S
- Depends on: T23.16.01
- Spec: FR-ODP-389
- Files: src/PowerSharp/Formats/Odf/Writer/OdfMetaWriter.cs, src/PowerSharp/Formats/Odf/Writer/OdfSettingsWriter.cs
- Done when: Metadata, custom properties, settings, presentation settings and custom shows are written by the reverse tables with the PowerSharp generator string.
- Tests: tests/PowerSharp.Tests/Formats/Odf/Writer/OdfMetaWriterTests.cs round-trips every property kind.

### S23.18 — Conversion planner, lossy mappings and reports

- Status: todo
- Milestone: M5
- Priority: P1
- Depends on: S23.16, S22.22
- Spec: FR-ODP-400..409, FR-ODP-411, FR-ODP-413..417, IR-ODP-003, IR-ODP-004
- Story: As a compliance engineer, I want ODP conversions planned and reported before writing, so that pipelines decide deliberately about downgrades.
- Acceptance criteria:
  1. Preview and save reports agree for every corpus deck.
  2. `Fail` never writes partial output.

#### T23.18.01 — Planner and policy

- Status: done
- Estimate: M
- Depends on: T22.22.01, T23.16.01
- Spec: FR-ODP-400, IR-ODP-003
- Files: src/PowerSharp/Formats/Odf/Writer/OdfConversionPlanner.cs
- Done when: The planner walks the model and records mappings and losses with `PS23xx` codes before writing; `Fail` throws before output; the preview API accepts ODF formats.
- Tests: tests/PowerSharp.Tests/Formats/Odf/Writer/OdfConversionPlannerTests.cs asserts zero bytes on `Fail` and preview-save report equality.

#### T23.18.02 — Formatting and text losses

- Status: done
- Estimate: M
- Depends on: T23.18.01
- Spec: FR-ODP-401, FR-ODP-402, FR-ODP-403, FR-ODP-404
- Files: src/PowerSharp/Formats/Odf/Writer/Losses/OdfFormattingLossRules.cs
- Done when: Effects, path and multi-stop gradients, patterns as bitmap tiles, compound and gradient lines, complex dashes and text features are planned with their codes.
- Tests: tests/PowerSharp.Tests/Formats/Odf/Writer/Losses/OdfFormattingLossRulesTests.cs has one fixture per listed feature.

#### T23.18.03 — Graphic-frame losses

- Status: done
- Estimate: S
- Depends on: T23.18.01, S24.01, S18.01
- Spec: FR-ODP-405, FR-ODP-406, FR-ODP-407, FR-ODP-408, FR-ODP-414
- Files: src/PowerSharp/Formats/Odf/Writer/OdfShapeWriter.cs, src/PowerSharp/Formats/Odf/Writer/OdfMediaWriter.cs, src/PowerSharp/Formats/Odf/Writer/OdfChartWriter.cs
- Done when: SmartArt, chartex charts and workbooks, math, media options and other graphic frames are planned with their codes and fallbacks.
- Tests: tests/PowerSharp.Tests/Formats/Odf/Writer/Losses/OdfGraphicFrameLossTests.cs covers each with and without services.

#### T23.18.04 — Structural losses

- Status: done
- Estimate: S
- Depends on: T23.18.01
- Spec: FR-ODP-409, FR-ODP-411, FR-ODP-413, FR-ODP-415, FR-ODP-416
- Files: src/PowerSharp/Formats/Odf/Writer/Losses/OdfStructureLossRules.cs
- Done when: Table-style flattening, animation and transition approximations, VBA and macro links, placeholder and action mapping, fonts, signatures and labels are planned with their codes.
- Tests: tests/PowerSharp.Tests/Formats/Odf/Writer/Losses/OdfStructureLossRulesTests.cs has one fixture per rule.

#### T23.18.05 — Load-side report

- Status: done
- Estimate: S
- Depends on: T22.22.01
- Spec: FR-ODP-417, IR-ODP-004
- Files: src/PowerSharp/Formats/Odf/OdfLoadReportBuilder.cs
- Done when: Load-side approximations are collected into `LoadReport` with codes and refs.
- Tests: tests/PowerSharp.Tests/Formats/Odf/OdfLoadReportBuilderTests.cs asserts entries for a fixture with each approximated feature.

### S23.19 — PowerSharp round-trip extensions (enhancement)

- Status: todo
- Milestone: M6
- Priority: P2
- Depends on: S23.18, S23.04
- Spec: FR-ODP-410, FR-ODP-412, TR-ODP-005
- Story: As a migrating user who exchanges decks through ODP, I want PowerSharp to restore sections, tags and custom XML from its own ODP files, so that PPTX → ODP → PPTX keeps structure that ODF cannot express.
- Acceptance criteria:
  1. With round-trip extensions on, the PPTX corpus survives PPTX → ODP → PPTX with sections, tags and custom XML intact.
  2. LibreOffice opens and saves such files without errors (markers may be dropped by LibreOffice).

#### T23.19.01 — Section markers

- Status: done
- Estimate: S
- Depends on: T23.16.05
- Spec: FR-ODP-410
- Files: src/PowerSharp/Formats/Odf/Writer/SectionMarkerWriter.cs, src/PowerSharp/Formats/Odf/SectionMarkerReader.cs
- Done when: Sections are written as `ps:section` markers on pages and restored on read when markers are present.
- Tests: tests/PowerSharp.Tests/Formats/Odf/SectionMarkerTests.cs round-trips a three-section deck.

#### T23.19.02 — Custom XML and tag files

- Status: done
- Estimate: S
- Depends on: T23.16.01
- Spec: FR-ODP-412
- Files: src/PowerSharp/Formats/Odf/Writer/PowerSharpPartsWriter.cs, src/PowerSharp/Formats/Odf/PowerSharpPartsReader.cs
- Done when: Custom XML parts and tags are stored under `PowerSharp/` with manifest entries and restored on read.
- Tests: tests/PowerSharp.Tests/Formats/Odf/PowerSharpPartsTests.cs round-trips two custom XML parts and slide tags.

#### T23.19.03 — Lossless round-trip suite

- Status: done
- Estimate: S
- Depends on: T23.19.01, T23.19.02, S36.03
- Spec: TR-ODP-005
- Files: tests/PowerSharp.Conformance/Odf/LosslessOdpRoundTripTests.cs
- Done when: The PPTX corpus survives PPTX → ODP → PPTX with structural elements intact and only reported losses otherwise.
- Tests: The suite itself with per-file reports.

### S23.20 — ODF 1.4 encryption and whole-package encryption

- Status: todo
- Milestone: M6
- Priority: P2
- Depends on: S23.14
- Spec: FR-ODP-347, FR-ODP-348
- Story: As a compliance engineer, I want the newest ODF encryption read and written once standardized, so that PowerSharp follows current ODF security practice.
- Acceptance criteria:
  1. Files using AES-GCM with Argon2id, and whole-package encryption, decrypt with the right password.
  2. `Odf14` output with AES-GCM opens in a producer that supports it.

#### T23.20.01 — AES-256-GCM with Argon2id

- Status: done
- Estimate: L
- Depends on: T23.14.03
- Spec: FR-ODP-347
- Files: src/PowerSharp/Security/Kdf/Argon2id.cs, src/PowerSharp/Formats/Odf/Crypto/OdfGcmCipher.cs
- Done when: An in-house Argon2id (RFC 9106, passing its test vectors) derives keys, and AES-GCM entries decrypt and encrypt with tag verification as ODF 1.4 defines once published.
- Tests: tests/PowerSharp.Tests/Security/Kdf/Argon2idTests.cs runs the RFC 9106 vectors; OdfGcmCipherTests.cs covers tag failure as `InvalidPasswordException`.

#### T23.20.02 — Whole-package encryption

- Status: done
- Estimate: M
- Depends on: T23.14.03
- Spec: FR-ODP-348
- Files: src/PowerSharp/Formats/Odf/Crypto/EncryptedPackageReader.cs
- Done when: An `encrypted-package` entry decrypts into an inner package that loads through the normal reader.
- Tests: tests/PowerSharp.Tests/Formats/Odf/Crypto/EncryptedPackageReaderTests.cs uses producer-made fixtures.

#### T23.20.03 — Detect whole-package encryption on inspection

- Status: done
- Estimate: S
- Depends on: T23.20.02
- Spec: FR-ODP-348
- Files: src/PowerSharp/Security/EncryptedContainerDetector.cs, src/PowerSharp/Security/SecurityInspector.cs
- Done when: The encrypted-container detector and the security inspector call `EncryptedPackageReader.TryOpen` before opening an ODF package, so a whole-package-encrypted file is reported as encrypted instead of failing as corrupt.
- Tests: tests/PowerSharp.Tests/Security/EncryptedContainerDetectorTests.cs covers a whole-package-encrypted ODP from the T23.20.02 fixtures.

### S23.21 — OpenPGP encryption and ODF signing

- Status: todo
- Milestone: M7
- Priority: P3
- Depends on: S23.14, S23.15
- Spec: FR-ODP-349, FR-ODP-363
- Story: As a compliance engineer in an organization using OpenPGP or ODF signatures, I want those protections produced by PowerSharp, so that I do not need LibreOffice in the pipeline.
- Acceptance criteria:
  1. OpenPGP-encrypted ODP from LibreOffice decrypts with caller-supplied keys.
  2. PowerSharp-signed ODP verifies in LibreOffice.

#### T23.21.01 — OpenPGP session keys

- Status: done
- Estimate: L
- Depends on: T23.14.01
- Spec: FR-ODP-349
- Files: src/PowerSharp/Security/OpenPgp/OpenPgpSessionKey.cs, src/PowerSharp/Formats/Odf/Crypto/OdfPgpKeyInfo.cs
- Done when: Encrypted session keys in `manifest:keyinfo` are unwrapped with caller-supplied private keys (RFC 9580 public-key encrypted session key packets for RSA and ECDH) and entries decrypt; writing encrypts to caller-supplied public keys.
- Tests: tests/PowerSharp.Tests/Security/OpenPgp/OpenPgpSessionKeyTests.cs uses vectors generated by the team with a reference implementation.

#### T23.21.02 — ODF document signing

- Status: done
- Estimate: M
- Depends on: T23.15.01, S32.06
- Spec: FR-ODP-363
- Files: src/PowerSharp/Formats/Odf/Signatures/OdfSigner.cs
- Done when: Documents are signed over all entries with XAdES baseline signed properties using the E32 signing primitives and verify in LibreOffice.
- Tests: tests/PowerSharp.Tests/Formats/Odf/Signatures/OdfSignerTests.cs verifies signatures with the reader; interop job opens them in LibreOffice.

### S23.22 — Validation and conformance

- Status: todo
- Milestone: M5
- Priority: P1
- Depends on: S23.17, S36.05
- Spec: FR-ODP-430..433, TR-ODP-003, TR-ODP-007
- Story: As the project owner, I want every written ODF document validated against the OASIS schemas and opened by real consumers, so that conformance claims are verified continuously.
- Acceptance criteria:
  1. Strict outputs validate against the strict schema; extended outputs pass the extended-conformance check.
  2. LibreOffice and PowerPoint open all test outputs.

#### T23.22.01 — RelaxNG validation in CI

- Status: done
- Estimate: M
- Depends on: S36.05
- Spec: FR-ODP-430, FR-ODP-431, TR-ODP-007
- Files: tests/PowerSharp.TestUtilities/Conformance/RelaxNgSchema.cs, tests/PowerSharp.TestUtilities/Odf/OdfSchemaValidation.cs, tests/PowerSharp.Conformance/Odf/OdfSchemaValidationTests.cs, docs/dev/odf-validation.md
- Done when: The conformance suite validates content, styles, meta, settings, manifest and signature files of every written document against the RelaxNG schemas (an external validator is T36.25.02), stripping foreign content for extended outputs as ODF conformance prescribes.
- Tests: The suite itself, plus a negative fixture that must fail validation.

#### T23.22.02 — Structural validator

- Status: done
- Estimate: S
- Depends on: T23.16.01
- Spec: FR-ODP-432
- Files: tests/PowerSharp.TestUtilities/Odf/OdfPackageValidator.cs
- Done when: A test-only validator checks `mimetype` placement and storage, manifest completeness and media types, version attributes and unique style and page names.
- Tests: tests/PowerSharp.Tests/Formats/Odf/OdfPackageValidatorTests.cs with one failing fixture per rule.

#### T23.22.03 — Consumer open checks

- Status: todo
- Estimate: S
- Depends on: T23.22.02
- Spec: FR-ODP-433, TR-ODP-003
- Files: eng/interop/odp-open-in-libreoffice.sh
- Done when: Every document written by the conformance suites is opened by headless LibreOffice and by PowerPoint on the Windows runner; errors or repair prompts fail the job.
- Tests: The interop job results attached to nightly CI.

### S23.23 — Limits, errors and robustness

- Status: todo
- Milestone: M5
- Priority: P1
- Depends on: S23.02, S05.03
- Spec: FR-ODP-450..455
- Story: As a server developer, I want hostile ODF input bounded and reported precisely, so that services stay safe.
- Acceptance criteria:
  1. Limit breaches raise `ResourceLimitExceededException` naming the limit.
  2. Only documented exceptions escape the reader.

#### T23.23.01 — Limits

- Status: done
- Estimate: S
- Depends on: T23.02.01
- Spec: FR-ODP-450, FR-ODP-451
- Files: src/PowerSharp/Formats/Odf/OdpLimits.cs
- Done when: The limits of FR-ODP-450 exist with defaults and are enforced at their parse sites, alongside the E06 ZIP and XML limits.
- Tests: tests/PowerSharp.Tests/Formats/Odf/OdpLimitsTests.cs has one breach fixture per limit.

#### T23.23.02 — Error mapping

- Status: done
- Estimate: XS
- Depends on: T23.02.01
- Spec: FR-ODP-453
- Files: src/PowerSharp/Formats/Odf/OdfErrors.cs
- Done when: Unrecoverable structures raise `CorruptDocumentException` or `UnsupportedFormatException` with format, entry path, line and position.
- Tests: tests/PowerSharp.Tests/Formats/Odf/OdfErrorsTests.cs covers malformed `content.xml` and a missing `content.xml`.

#### T23.23.03 — Cancellation and no-execution audit

- Status: done
- Estimate: S
- Depends on: T23.23.01
- Spec: FR-ODP-452, FR-ODP-455
- Files: src/PowerSharp/Formats/Odf/OdpReader.cs, tests/PowerSharp.Architecture.Tests/OdfNoExecutionTests.cs
- Done when: Cancellation is checked per page, subdocument and 10,000 nodes; an architecture test proves no process, network or COM use in ODF code.
- Tests: tests/PowerSharp.Tests/Formats/Odf/OdfCancellationTests.cs cancels mid-load within 50 ms; the architecture test.

### S23.24 — ODF agent surface

- Status: todo
- Milestone: M5
- Priority: P1
- Depends on: S23.18, S22.25, S38.02, S38.03, S38.04
- Spec: FR-ODP-500..505
- Story: As an AI agent, I want to know a deck's ODF origin and what an ODF save would lose, so that I can pick formats and warn users before writing files.
- Acceptance criteria:
  1. `DeckView` shows ODF origin details at `Full` level.
  2. `previewConversion` and lint rules cover the ODF formats.

#### T23.24.01 — DeckView fields

- Status: done
- Estimate: S
- Depends on: T23.18.05
- Spec: FR-ODP-500
- Files: src/PowerSharp/Agent/Views/OdfDeckViewContributor.cs
- Done when: `deck.sourceFormat`, `deck.odf` and element `legacy` markers appear at the levels of spec §12.1.
- Tests: tests/PowerSharp.Tests/Agent/Views/OdfDeckViewContributorTests.cs snapshots two corpus files at `Outline` and `Full`.

#### T23.24.02 — Preview operation formats and save-options schema

- Status: done
- Estimate: S
- Depends on: T22.25.02, T23.18.01
- Spec: FR-ODP-501, FR-ODP-502, FR-ODP-503
- Files: src/PowerSharp/Agent/Operations/PreviewConversionOperation.cs, src/PowerSharp/Agent/Schemas/OdpSaveOptionsSchema.cs
- Done when: `previewConversion` accepts ODF formats; the `odpSaveOptions` schema mirrors the options record; invalid values return `PSA2301`; `fail` with losses returns `PSA2302`.
- Tests: tests/PowerSharp.Tests/Agent/Schemas/OdpSaveOptionsSchemaTests.cs covers each field and both errors.

#### T23.24.03 — Lint rules PSL2301–PSL2303

- Status: done
- Estimate: S
- Depends on: T23.18.02, T23.18.03
- Spec: FR-ODP-504
- Files: src/PowerSharp/Agent/Lint/OdfTargetLintRules.cs
- Done when: The three rules run from the planner for ODF targets, PSL2303 suggests a chart of the nearest type, and thresholds are configurable.
- Tests: tests/PowerSharp.Tests/Agent/Lint/OdfTargetLintRulesTests.cs has positive and negative fixtures and applies the PSL2303 suggestion.

#### T23.24.04 — Code catalog

- Status: done
- Estimate: XS
- Depends on: T23.24.03
- Spec: FR-ODP-505
- Files: docs/agents/codes/PS23xx.md, docs/agents/codes/PSA23xx.md, docs/agents/codes/PSL23xx.md
- Done when: Every ODF code has a catalog entry with remediation text.
- Tests: tests/PowerSharp.Tests/Docs/TextCodeCatalogTests.cs covers the `PS23`, `PSA23` and `PSL23` codes.

### S23.25 — Corpus, round-trip, interop and visual tests

- Status: todo
- Milestone: M5
- Priority: P1
- Depends on: S23.17, T36.02.04, T36.02.06, T36.02.07, T36.02.09, S36.03, S36.04
- Spec: TR-ODP-001, TR-ODP-002, TR-ODP-004..006, TR-ODP-008, TR-ODP-009, RR-ODP-001..005
- Story: As the project owner, I want ODF support proven against LibreOffice and PowerPoint on a broad corpus, so that M5 claims rest on evidence.
- Acceptance criteria:
  1. The corpus covers every producer and feature family of TR-ODP-001.
  2. Round-trip, conversion, encryption and visual suites are green nightly.

#### T23.25.01 — ODF corpus

- Status: todo
- Estimate: M
- Depends on: T36.02.04, T36.02.06, T36.02.07, T36.02.09
- Spec: TR-ODP-001
- Files: corpus/odf/manifest.json, docs/corpus/odf.md
- Done when: At least 400 licensed ODP, OTP and FODP files are catalogued by producer, version and feature tags, with LibreOffice reference renders and PowerPoint conversions.
- Tests: tests/PowerSharp.Conformance/Odf/CorpusManifestTests.cs asserts coverage of every tag and producer.

#### T23.25.02 — Canonical round-trip comparison

- Status: todo
- Estimate: M
- Depends on: T23.25.01
- Spec: TR-ODP-002
- Files: tests/PowerSharp.Conformance/Odf/OdpRoundTripTests.cs, tests/PowerSharp.Conformance/Odf/CanonicalOdfComparer.cs
- Done when: ODP → ODP output is compared canonically, ignoring automatic style names and attribute order, with documented normalizations only.
- Tests: The suite itself.

#### T23.25.03 — Conversion comparisons

- Status: todo
- Estimate: M
- Depends on: T23.25.01, T23.18.01
- Spec: TR-ODP-004, TR-ODP-005
- Files: tests/PowerSharp.Conformance/Odf/OdpConversionComparisonTests.cs
- Done when: ODP → PPTX is compared with PowerPoint's conversion, PPTX → ODP with LibreOffice's import, and PPTX → ODP → PPTX losses with the planned reports, differences allow-listed.
- Tests: The suite itself.

#### T23.25.04 — Mapping-table fixtures

- Status: todo
- Estimate: M
- Depends on: T23.06.01, T23.12.02
- Spec: TR-ODP-006
- Files: tests/PowerSharp.Conformance/Odf/Pairs/, tests/PowerSharp.Conformance/Odf/OdfMappingPairTests.cs
- Done when: Each team-authored table row has a LibreOffice-made fixture and its expected mapping.
- Tests: The suite itself, one test per row.

#### T23.25.05 — Encryption interoperability

- Status: review (first nightly run on GitHub)
- Estimate: S
- Depends on: T23.14.04
- Spec: TR-ODP-009
- Files: eng/interop/libreoffice-odf.py, tests/PowerSharp.Tests/Formats/Odf/Crypto/LibreOfficeEncryptionTests.cs
- Done when: LibreOffice-encrypted files decrypt and PowerSharp-encrypted files open in LibreOffice with the password, both ways in the interop job.
- Tests: The interop job.

#### T23.25.06 — Visual regression

- Status: todo
- Estimate: M
- Depends on: T23.25.01
- Spec: TR-ODP-008, RR-ODP-001, RR-ODP-002, RR-ODP-003, RR-ODP-004, RR-ODP-005
- Files: tests/PowerSharp.Rendering.Tests/Visual/Odf/OdpVisualTests.cs
- Done when: Corpus renders are compared with LibreOffice references and LibreOffice renders of PowerSharp output at the thresholds of RR-ODP-004 and RR-ODP-005.
- Tests: The suite itself with SSIM reports.

### S23.26 — Fuzzing, performance and documentation

- Status: todo
- Milestone: M5
- Priority: P1
- Depends on: S36.06
- Spec: TR-ODP-010, TR-ODP-011, FR-ODP-454, NFR-ODP-001..006, FR-ODP-505
- Story: As the project owner, I want ODF robustness, speed and documentation in place, so that the epic can close with confidence.
- Acceptance criteria:
  1. Nightly fuzzing is clean and benchmarks meet budgets.
  2. The ODF support guide and samples ship.

#### T23.26.01 — Fuzzers

- Status: done
- Estimate: M
- Depends on: T23.23.01
- Spec: TR-ODP-010, FR-ODP-454
- Files: fuzz/Odf/OdfFuzzer.cs, fuzz/Odf/OdfFuzzDocuments.cs, fuzz/Odf/seeds/
- Done when: Structure-aware mutators for manifest, styles, enhanced geometry, SMIL, base64 and encryption data run nightly; crashes become regression seeds.
- Tests: The fuzz job; tests/PowerSharp.Tests/Formats/Odf/FuzzRegressionTests.cs replays seeds.

#### T23.26.02 — Benchmarks

- Status: todo
- Estimate: S
- Depends on: T23.25.01
- Spec: NFR-ODP-001, NFR-ODP-002, NFR-ODP-003, NFR-ODP-004
- Files: benchmarks/PowerSharp.Benchmarks/Odf/OdfBenchmarks.cs
- Done when: Load, save, memory and encrypted-load benchmarks run nightly with budgets as thresholds.
- Tests: Benchmark results compared to budgets in CI.

#### T23.26.03 — AOT and concurrency

- Status: done
- Estimate: XS
- Depends on: T23.16.01
- Spec: NFR-ODP-005, NFR-ODP-006
- Files: tests/PowerSharp.Aot.Smoke/OdpSmoke.cs, tests/PowerSharp.Tests/Formats/Odf/OdfConcurrencyTests.cs
- Done when: The AOT smoke app loads and saves ODP with zero warnings; parallel loads and saves match sequential output.
- Tests: The AOT job and the concurrency test.

#### T23.26.04 — Guide, samples and agent docs

- Status: todo
- Estimate: S
- Depends on: T23.24.04
- Spec: TR-ODP-011, FR-ODP-505
- Files: docs/guide/formats/odp.md, docs/ai/formats-odf.md, samples/OdpConversion/Program.cs
- Done when: The guide covers support, options, encryption, round-trip markers and the loss table; samples convert ODP ↔ PPTX with reports; agent docs describe ODF formats in `previewConversion`.
- Tests: tests/PowerSharp.Tests/Docs/DocsCodeReferenceTests.cs covers the guide's codes; samples run in the samples job.

#### T23.26.05 — Ink as a picture in ODP and PPT

- Status: todo
- Estimate: M
- Depends on: T23.26.03, S15.23
- Spec: FR-ODP-414
- Files: src/PowerSharp/Formats/Odf/Writer/, src/PowerSharp/Formats/Ppt/Writer/, tests/PowerSharp.Tests/Formats/Odf/
- Done when: Ink without a stored picture is drawn when the file is saved and written as a picture with the same frame, reported as `PS2359` in ODP and `PS2261` in PPT; without a drawing service it is left out and reported, as today.
- Tests: Ink made by code is a picture in the saved ODP and PPT files and looks as in the rendered slide; the entries `omitted` of corpus/compat/manifest.json are gone for ink.
