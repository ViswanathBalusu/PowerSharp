# E18 — SmartArt

- Status: todo
- Milestones: M4, M6, M7
- Priority: P1
- Spec: [18-smartart.md](../spec/18-smartart.md)
- Depends on: E01, E05, E07, E08, E09, E10, E11, E12, E14, E21, E24, E36, E38
- Goal: SmartArt diagrams load, edit and save losslessly; PowerSharp lays them out with its own engine and team-authored definition library, regenerates their drawings on save, renders them, converts them to shapes, and exposes all of it to agents through refs, DeckView fields, operations and lint.

## Scope

The SmartArt graphic-frame kind and its five parts (data model, layout, colors and quick-style definitions, cached drawing) in PPTX; the diagram, node and definition models; repair and limits; the typed editing API; the presentation tree builder in the document core; style resolution; the layout engine, text fitting, drawing generation, save-time regeneration through `ISmartArtLayoutService` and convert-to-shapes in `PowerSharp.Rendering`; the scene-construction contribution; the built-in library of 135 layouts, 38 color styles and 14 quick styles authored from scratch by the team; the SmartArt AI surface; and SmartArt round-trip, visual, oracle, fuzz and performance tests. Generic shape, format and text machinery comes from E09, E10, E11 and E12; PPT and ODP representations of SmartArt are E22 and E23; SmartArt build animations are E20; legacy Office 2003 diagrams are E15. The epic also carries enhancements beyond the inventoried parity floor (layout recommendation, outline and bullet conversions, accessible summaries, explainable layout trace); cross-cutting enhancements that touch SmartArt (RTL mirroring, slide-size reflow, template data binding, Markdown import, XLIFF, sanitization, diff and merge, brand kits) belong to chapter 40.

## Exit criteria

1. Every corpus diagram round-trips with no semantic XML difference, and every written diagram part validates against the `dgm` and `dsp` schemas (TR-SMA-002, TR-SMA-004).
2. Files created and edited through each typed edit and operation open in PowerPoint without repair (TR-SMA-003), including files saved without a layout service (TR-SMA-017).
3. The 32 layouts of the 1.0 subset, all 38 color styles and all 14 quick styles are authored with provenance records and pass the layout oracle (TR-SMA-005) and visual thresholds (TR-SMA-006).
4. Every SmartArt operation and lint rule has schema, tests and an agent catalog entry (TR-SMA-013, TR-SMA-014, FR-SMA-334).
5. Fuzzing of the parsers, builder and engine runs clean (TR-SMA-012) and the NFR-SMA budgets are met in the benchmark suite (TR-SMA-019).
6. The enhancement stories S18.31 and S18.32 pass their tests, including the recommender fixture set and PDF/UA validation of tagged SmartArt (TR-SMA-021, TR-SMA-022).

## Stories

### S18.01 — SmartArt data model and PPTX mapping

- Status: todo
- Milestone: M4
- Priority: P0
- Depends on: S18.02, S18.03, S18.04, S18.05, S18.06, S18.07, S18.08, S36.03, S36.05
- Spec: FR-SMA-001..010, FR-SMA-032, SR-SMA-001..127, TR-SMA-002..004
- Story: As a document-generation developer, I want SmartArt diagrams (data model points and connections, layout, colors and quick-style definition parts, cached drawing part) to load into a typed model and save back losslessly, so that decks with diagrams survive PowerSharp processing and can be edited.
- Acceptance criteria:
  1. Every diagram in `corpus/smartart/` round-trips with no semantic XML difference in the frame and its five parts.
  2. Every diagram part PowerSharp writes validates against the ECMA-376 `dgm` and [MS-ODRAWXML] `dsp` schemas.
  3. Diagrams created with `AddSmartArt` and saved open in PowerPoint without a repair prompt.

#### T18.01.01 — Graphic-frame dispatch switch-over

- Status: done
- Estimate: S
- Depends on: T18.04.01, T18.07.03
- Spec: FR-SMA-001, FR-SMA-008
- Files: src/PowerSharp/Formats/Pptx/SmartArt/SmartArtGraphicDataHandler.cs, tests/PowerSharp.Conformance/SmartArt/OpaqueHandoverTests.cs
- Done when: The diagram `graphicData` URI is registered in the graphic-frame reader and writer dispatch of S09.02 with the SmartArt reader and writer, replacing the opaque preservation path of S21.03; a frame whose parts fail to load still falls back to `UnknownGraphicFrame` (PS1801).
- Tests: tests/PowerSharp.Conformance/SmartArt/OpaqueHandoverTests.cs loads every corpus diagram both ways and asserts identical saved packages for unedited files.

#### T18.01.02 — Round-trip corpus suite for SmartArt

- Status: todo
- Estimate: M
- Depends on: T18.01.01, T18.07.04
- Spec: FR-SMA-008, FR-SMA-010, TR-SMA-002
- Files: tests/PowerSharp.Conformance/SmartArt/SmartArtRoundTripTests.cs, corpus/smartart/manifest.json
- Done when: The suite enumerates the corpus manifest (at least 300 diagrams over 60 layouts once S18.27 fills it), loads and saves each file through the S36.03 harness, and reports zero semantic XML differences in the graphic frame and the five parts, and textual model IDs unchanged.
- Tests: The suite itself, plus a negative fixture with an injected point change that the harness must flag.

#### T18.01.03 — Schema validation of written parts

- Status: todo
- Estimate: S
- Depends on: T18.07.04
- Spec: SR-SMA-127, TR-SMA-004
- Files: tests/PowerSharp.Conformance/SmartArt/SmartArtSchemaTests.cs, tests/PowerSharp.Conformance/Schemas/dsp.xsd
- Done when: Every diagram part written in the round-trip and editing suites validates with the S36.05 harness against the transitional `dgm` schema and a `dsp` schema transcribed from [MS-ODRAWXML]; failures name the part and the XPath.
- Tests: The suite itself over corpus outputs and over files produced by T18.11.06.

#### T18.01.04 — Drawing coordinate origin check

- Status: done
- Estimate: S
- Depends on: T18.06.01
- Spec: SR-SMA-102, TR-SMA-002
- Files: tests/PowerSharp.Conformance/SmartArt/DrawingCoordinateTests.cs, corpus/smartart/positions/, docs/smartart/engine-notes.md
- Done when: Team-created files with the same diagram placed at four slide positions show identical drawing coordinates, confirming frame-relative coordinates; the result is recorded in the engine notes, or SR-SMA-102 is amended in the same change.
- Tests: tests/PowerSharp.Conformance/SmartArt/DrawingCoordinateTests.cs compares the drawing shapes of the four files.

#### T18.01.05 — PowerPoint-open check for created files

- Status: todo
- Estimate: M
- Depends on: T18.01.03, T18.11.06
- Spec: TR-SMA-003, FR-SMA-007
- Files: tests/PowerSharp.Conformance/SmartArt/PowerPointOpenTests.cs, tests/PowerSharp.Conformance/SmartArt/Generated/
- Done when: A nightly job on the PowerPoint runner of the S36.04 pipeline opens every generated SmartArt file (one per available layout and each style) and fails on a repair prompt or a load error, attaching the file to the report.
- Tests: The nightly job; a deliberately broken file (missing `parTrans`) proves the job detects repairs.

#### T18.01.06 — Extension payloads, including newer Microsoft 365 extensions

- Status: todo
- Estimate: S
- Depends on: T18.04.03, T18.05.06, T18.06.01
- Spec: FR-SMA-032, SR-SMA-031, SR-SMA-063
- Files: src/PowerSharp/SmartArt/SmartArtExtensions.cs, tests/PowerSharp.Conformance/SmartArt/ExtensionPayloadTests.cs
- Done when: The data model, points, connections, the three definitions and drawing shapes expose `Extensions` (URI, namespace declarations, raw XML) filled by the readers from the S01.05 payloads, including extension URIs PowerSharp does not interpret, and the writers re-emit them unchanged.
- Tests: tests/PowerSharp.Conformance/SmartArt/ExtensionPayloadTests.cs (a fixture with a future `a:ext` URI on every anchor kind is listed by the API and round-trips byte-identical).

### S18.02 — Diagram, node and connection model types

- Status: todo
- Milestone: M4
- Priority: P0
- Depends on: S01.04, S01.05, S09.01, S11.01, S14.01
- Spec: FR-SMA-001, FR-SMA-005, FR-SMA-006, FR-SMA-020..032, IR-SMA-001..005
- Story: As a developer, I want typed diagram, node and connection objects, so that I can read and navigate SmartArt content without touching XML.
- Acceptance criteria:
  1. A diagram exposes its nodes as a tree with level, position, kind, key, text and picture.
  2. Raw points and connections are available through the advanced data-model API.
  3. Public API follows API1–API12 and is baselined.

#### T18.02.01 — SmartArtFrame and SmartArtDiagram shells

- Status: done
- Estimate: S
- Depends on: none
- Spec: FR-SMA-001, FR-SMA-006, IR-SMA-001
- Files: src/PowerSharp/SmartArt/SmartArtFrame.cs, src/PowerSharp/SmartArt/SmartArtDiagram.cs, src/PowerSharp/SmartArt/SmartArtDrawingState.cs
- Done when: `SmartArtFrame` derives from the [09] `GraphicFrame` and owns one `SmartArtDiagram`; the diagram holds definition slots, the drawing slot and `DrawingState` (`Fresh`, `Stale`, `Absent`) with an internal `MarkStale(reason)`.
- Tests: tests/PowerSharp.Tests/SmartArt/SmartArtFrameTests.cs (ownership, parent links, state transitions).

#### T18.02.02 — Raw data model: points, connections and property sets

- Status: done
- Estimate: M
- Depends on: T18.02.01
- Spec: FR-SMA-020, FR-SMA-028
- Files: src/PowerSharp/SmartArt/Data/SmartArtDataModel.cs, src/PowerSharp/SmartArt/Data/SmartArtPoint.cs, src/PowerSharp/SmartArt/Data/SmartArtConnection.cs, src/PowerSharp/SmartArt/Data/PointPropertySet.cs, src/PowerSharp/SmartArt/Data/PointType.cs, src/PowerSharp/SmartArt/Data/ConnectionType.cs
- Done when: Point and connection tables are keyed by model ID with every attribute of SR-SMA-021 to SR-SMA-028, including `Unknown` enum members with raw tokens and preserved-content slots for extension lists.
- Tests: tests/PowerSharp.Tests/SmartArt/DataModelTests.cs (lookup, unknown tokens, connection endpoints, transition ownership).

#### T18.02.03 — Node tree view

- Status: done
- Estimate: M
- Depends on: T18.02.02
- Spec: FR-SMA-021, FR-SMA-022, FR-SMA-023
- Files: src/PowerSharp/SmartArt/SmartArtNode.cs, src/PowerSharp/SmartArt/SmartArtNodeKind.cs, src/PowerSharp/SmartArt/NodeTreeIndex.cs
- Done when: Nodes are built from `parOf` connections ordered by `srcOrd` then `cxnLst` order; `Level`, `Position`, `ParentNode`, `Children` and pre-order `GetAllNodes` work; the index is rebuilt lazily per diagram version.
- Tests: tests/PowerSharp.Tests/SmartArt/NodeTreeTests.cs (ordering ties, depth, assistants, document point excluded from `GetAllNodes`).

#### T18.02.04 — Node keys and model ID allocation

- Status: done
- Estimate: S
- Depends on: T18.02.03
- Spec: FR-SMA-025, FR-SMA-026, FR-SMA-027
- Files: src/PowerSharp/SmartArt/SmartArtNodeKey.cs, src/PowerSharp/SmartArt/Data/ModelIdAllocator.cs
- Done when: Keys follow spec section 3.6 (integer IDs as is, XxHash32 from `System.IO.Hashing` for others, collisions resolved upward in `ptLst` order); new model IDs are braced upper-case GUIDs derived from the presentation ID seed and a per-diagram counter; `FindNode` and `FindNodeByModelId` use a version-stamped dictionary.
- Tests: tests/PowerSharp.Tests/SmartArt/NodeKeyTests.cs (integer and GUID IDs, forced collision, stability across save and reload, identical IDs for identical seeds).

#### T18.02.05 — Node text, transitions and pictures

- Status: done
- Estimate: S
- Depends on: T18.02.03
- Spec: FR-SMA-024, FR-SMA-028, FR-SMA-030, FR-SMA-031
- Files: src/PowerSharp/SmartArt/SmartArtTransition.cs, src/PowerSharp/SmartArt/SmartArtNodePicture.cs, src/PowerSharp/SmartArt/SmartArtNode.cs
- Done when: `Text` exposes the [11] `TextBody` of the data point (empty body when `dgm:t` is absent, without creating one); `ParentTransition` and `SiblingTransition` expose transition text and formatting; `Picture` reads the picture presentation point's blip through the [14] image collection.
- Tests: tests/PowerSharp.Tests/SmartArt/NodeTextTests.cs (empty body, multi-paragraph text, transition text, picture lookup).

#### T18.02.06 — Background and cached drawing model types

- Status: done
- Estimate: S
- Depends on: T18.02.01
- Spec: FR-SMA-005, FR-SMA-029
- Files: src/PowerSharp/SmartArt/SmartArtBackground.cs, src/PowerSharp/SmartArt/SmartArtDrawing.cs, src/PowerSharp/SmartArt/SmartArtDrawingShape.cs
- Done when: `Background` wraps `dgm:bg` and `dgm:whole` with [10] format types and marks the drawing stale on change; `SmartArtDrawing` and `SmartArtDrawingShape` are read-only; `SmartArtNode.GetDrawingShapes` follows `presOf` to drawing shapes in z-order.
- Tests: tests/PowerSharp.Tests/SmartArt/DrawingModelTests.cs (shape-to-node links, decoration shapes, stale flag on background edit).

#### T18.02.07 — API shape review and baseline

- Status: todo
- Estimate: XS
- Depends on: T18.02.04, T18.02.05, T18.02.06
- Spec: IR-SMA-001..005
- Files: src/PowerSharp/PublicAPI.Unshipped.txt, docs/api/reviews/smartart-model.md
- Done when: The SmartArt model surface is recorded in the public API baseline, advanced members carry `EditorBrowsable(Advanced)`, and the API review checklist (sealed types, `Length`/`Angle`/`Ratio`, `IReadOnlyList` plus mutation methods) is signed off.
- Tests: PublicApiAnalyzers and the PowerSharp API analyzers pass; review record committed.

### S18.03 — Layout, colors and quick-style definition models

- Status: todo
- Milestone: M4
- Priority: P0
- Depends on: S01.04, S04.03, S08.02, S10.01
- Spec: FR-SMA-070..080
- Story: As an engine implementer, I want immutable typed definition models with the full ECMA-376 vocabulary, so that the builder and engine evaluate any definition, built-in or custom.
- Acceptance criteria:
  1. Every element, attribute and simple-type token of the three definition kinds is represented, with `Unknown` members keeping raw tokens.
  2. Iteration attributes are lists and constraint and rule defaults match the schema.
  3. `Validate()` reports structural and reference errors with element paths.

#### T18.03.01 — Definition enumerations

- Status: done
- Estimate: M
- Depends on: none
- Spec: FR-SMA-072, FR-SMA-075
- Files: src/PowerSharp/SmartArt/Definitions/Enums/AlgorithmType.cs, src/PowerSharp/SmartArt/Definitions/Enums/ParameterId.cs, src/PowerSharp/SmartArt/Definitions/Enums/ConstraintType.cs, src/PowerSharp/SmartArt/Definitions/Enums/AxisType.cs, src/PowerSharp/SmartArt/Definitions/Enums/ElementTypeFilter.cs, src/PowerSharp/SmartArt/Definitions/Enums/FunctionEnums.cs, src/PowerSharp/SmartArt/Definitions/Enums/ParameterValueEnums.cs, src/PowerSharp/SmartArt/Definitions/Enums/DiagramTokens.cs
- Done when: Every simple type listed in spec section 2 has an enum with an `Unknown` member and a generated token table (token to value and back) without reflection.
- Tests: tests/PowerSharp.Tests/SmartArt/Definitions/DefinitionEnumTests.cs (every token round-trips; unknown token preserved; case-sensitive matching).

#### T18.03.02 — Layout definition element tree

- Status: done
- Estimate: M
- Depends on: T18.03.01
- Spec: FR-SMA-070, FR-SMA-077, FR-SMA-078
- Files: src/PowerSharp/SmartArt/Definitions/LayoutDefinition.cs, src/PowerSharp/SmartArt/Definitions/LayoutElement.cs, src/PowerSharp/SmartArt/Definitions/LayoutNode.cs, src/PowerSharp/SmartArt/Definitions/AlgorithmElement.cs, src/PowerSharp/SmartArt/Definitions/ShapeElement.cs, src/PowerSharp/SmartArt/Definitions/PresentationOfElement.cs, src/PowerSharp/SmartArt/Definitions/ForEachElement.cs, src/PowerSharp/SmartArt/Definitions/ChooseElement.cs, src/PowerSharp/SmartArt/Definitions/SampleDataModel.cs
- Done when: The element tree keeps document order, titles and descriptions per language, categories with priority, and sample data models; all objects are immutable after construction.
- Tests: tests/PowerSharp.Tests/SmartArt/Definitions/LayoutDefinitionModelTests.cs (construction, order, immutability).

#### T18.03.03 — Iterations, constraints, rules and variables

- Status: done
- Estimate: S
- Depends on: T18.03.02
- Spec: FR-SMA-071, FR-SMA-073, FR-SMA-074
- Files: src/PowerSharp/SmartArt/Definitions/Iteration.cs, src/PowerSharp/SmartArt/Definitions/Constraint.cs, src/PowerSharp/SmartArt/Definitions/Rule.cs, src/PowerSharp/SmartArt/Definitions/LayoutVariables.cs
- Done when: Iteration attributes are lists with schema defaults; constraints default to `for` = `self`, `op` = `none`, `val` = 0, `fact` = 1; rules keep NaN for absent values and accept `INF`; variables distinguish "not declared".
- Tests: tests/PowerSharp.Tests/SmartArt/Definitions/ConstraintModelTests.cs (defaults, NaN, INF, list lengths).

#### T18.03.04 — Typed algorithm parameter accessors

- Status: done
- Estimate: S
- Depends on: T18.03.01
- Spec: FR-SMA-072
- Files: src/PowerSharp/SmartArt/Definitions/AlgorithmParameter.cs, src/PowerSharp/SmartArt/Definitions/AlgorithmParameterExtensions.cs
- Done when: Each `ParameterId` maps to its value type (enum, double, integer, boolean, point list); typed getters return defaults for absent parameters and keep raw strings for invalid ones.
- Tests: tests/PowerSharp.Tests/SmartArt/Definitions/AlgorithmParameterTests.cs (one case per value type, invalid value kept raw).

#### T18.03.05 — Colors and quick-style definition models

- Status: done
- Estimate: S
- Depends on: T18.03.01, S10.04
- Spec: FR-SMA-076, FR-SMA-077
- Files: src/PowerSharp/SmartArt/Definitions/ColorsDefinition.cs, src/PowerSharp/SmartArt/Definitions/ColorStyleLabel.cs, src/PowerSharp/SmartArt/Definitions/ColorList.cs, src/PowerSharp/SmartArt/Definitions/QuickStyleDefinition.cs, src/PowerSharp/SmartArt/Definitions/QuickStyleLabel.cs
- Done when: Labels hold six color lists with `meth` and `hueDir` over [04]/[08] `ColorSpec`, and quick-style labels hold scene, shape 3D, text 3D and shape-style references from [10].
- Tests: tests/PowerSharp.Tests/SmartArt/Definitions/StyleDefinitionModelTests.cs (label lookup, absent and empty lists, 3D members).

#### T18.03.06 — Definition validation

- Status: done
- Estimate: M
- Depends on: T18.03.03, T18.03.04
- Spec: FR-SMA-079
- Files: src/PowerSharp/SmartArt/Definitions/DefinitionValidator.cs, src/PowerSharp/SmartArt/Definitions/DefinitionValidationResult.cs
- Done when: `Validate()` reports unresolved `forEach@ref`, duplicate layout-node names, unknown algorithms, parameters invalid for their algorithm and constraint names that do not exist, each with an element path.
- Tests: tests/PowerSharp.Tests/SmartArt/Definitions/DefinitionValidationTests.cs (one broken fixture per error kind, a clean fixture with no findings).

### S18.04 — PPTX read: graphic frame, part relationships and data model

- Status: todo
- Milestone: M4
- Priority: P0
- Depends on: T18.02.02, S06.02, S09.02, S11.02, S21.01
- Spec: SR-SMA-001..034, FR-SMA-010, FR-SMA-031, NFR-SMA-001
- Story: As a content-processing developer, I want SmartArt frames and their data models read from PPTX, so that node text and structure are available to my code.
- Acceptance criteria:
  1. Every corpus diagram loads with its node tree, text, pictures and hyperlinks.
  2. Broken references fall back to `UnknownGraphicFrame` with PS1801 and lose nothing on save.
  3. Loading a 50-node diagram meets NFR-SMA-001.

#### T18.04.01 — Graphic data reader and part resolution

- Status: done
- Estimate: M
- Depends on: T18.02.01
- Spec: SR-SMA-001, SR-SMA-002, SR-SMA-005
- Files: src/PowerSharp/Formats/Pptx/SmartArt/SmartArtFrameReader.cs, src/PowerSharp/Formats/Pptx/SmartArt/DiagramPartResolver.cs
- Done when: `dgm:relIds` resolves the four parts by relationship type and content type, the drawing is found through `dsp:dataModelExt` or the single unclaimed `diagramDrawing` relationship, and any failure keeps the frame opaque with PS1801.
- Tests: tests/PowerSharp.Tests/Formats/Pptx/SmartArt/FrameReaderTests.cs (happy path, missing attribute, wrong content type, drawing without extension).

#### T18.04.02 — Data model point reader

- Status: done
- Estimate: M
- Depends on: T18.02.02, T18.04.01
- Spec: SR-SMA-020, SR-SMA-021, SR-SMA-022, SR-SMA-023, SR-SMA-024, SR-SMA-025, SR-SMA-026, SR-SMA-027
- Files: src/PowerSharp/Formats/Pptx/SmartArt/DataModelReader.cs, src/PowerSharp/Formats/Pptx/SmartArt/PropertySetReader.cs
- Done when: `dgm:pt` with `prSet` (all attributes including `cust*`), `presLayoutVars`, `style`, `spPr` (via the [10] reader) and `t` (via the [11] reader) loads into the data model, keeping attribute presence for defaults.
- Tests: tests/PowerSharp.Tests/Formats/Pptx/SmartArt/DataModelReaderTests.cs (each attribute, empty text body, unknown point type).

#### T18.04.03 — Connections, background and extension reader

- Status: done
- Estimate: S
- Depends on: T18.04.02
- Spec: SR-SMA-028, SR-SMA-029, SR-SMA-030, SR-SMA-031
- Files: src/PowerSharp/Formats/Pptx/SmartArt/DataModelReader.cs, src/PowerSharp/Formats/Pptx/SmartArt/DataModelExtensions.cs
- Done when: `dgm:cxn` (all attributes), `dgm:bg`, `dgm:whole` and extension lists load; `dsp:dataModelExt` becomes the drawing link and other extensions are preserved at their anchors.
- Tests: tests/PowerSharp.Tests/Formats/Pptx/SmartArt/ConnectionReaderTests.cs (each connection type, unknown extension preserved, background formats).

#### T18.04.04 — Images and hyperlinks in the data part

- Status: done
- Estimate: S
- Depends on: T18.04.02
- Spec: SR-SMA-032, FR-SMA-031
- Files: src/PowerSharp/Formats/Pptx/SmartArt/DataPartRelationships.cs
- Done when: Blip fills in presentation points and hyperlinks in node text resolve through the data part's relationships into the [14] image collection and the [11] hyperlink model; external links go through `IResourceResolver` only.
- Tests: tests/PowerSharp.Tests/Formats/Pptx/SmartArt/DataPartRelationshipTests.cs (picture layout file, hyperlink in node text, missing image relationship).

#### T18.04.05 — Shared parts and Strict namespaces

- Status: done
- Estimate: S
- Depends on: T18.04.01
- Spec: SR-SMA-006, SR-SMA-007
- Files: src/PowerSharp/Formats/Pptx/SmartArt/DiagramPartResolver.cs
- Done when: A part referenced by two frames is copied for the second frame with PS1815, and Strict-conformance diagram namespaces and relationship types load through the [21] namespace mapping.
- Tests: tests/PowerSharp.Tests/Formats/Pptx/SmartArt/SharedPartTests.cs and StrictNamespaceTests.cs with handcrafted packages.

#### T18.04.06 — Load cost and lazy definition parsing

- Status: in-progress (claude, 2026-12-22)
- Estimate: S
- Depends on: T18.04.03
- Spec: NFR-SMA-001
- Files: src/PowerSharp/Formats/Pptx/SmartArt/SmartArtFrameReader.cs, benchmarks/PowerSharp.Benchmarks/SmartArt/LoadBenchmarks.cs
- Done when: The data model is parsed at load while definition and drawing parts are parsed on first access; a 50-node diagram loads under 3 ms and 1 MB after warm-up.
- Tests: tests/PowerSharp.Tests/Formats/Pptx/SmartArt/LazyParseTests.cs asserts untouched definitions are not parsed; the benchmark records the budget.

#### T18.04.07 — Earlier-edition and older-revision inputs

- Status: todo
- Estimate: S
- Depends on: T18.04.03
- Spec: SR-SMA-008
- Files: src/PowerSharp/Formats/Pptx/SmartArt/DataModelReader.cs, corpus/smartart/editions/, tests/PowerSharp.Tests/Formats/Pptx/SmartArt/EarlierEditionTests.cs
- Done when: Diagram parts written against ECMA-376 1st edition (2006) and by Office versions predating the current [MS-ODRAWXML] revision (including files without a drawing part) load without loss, and saving them writes ECMA-376-1:2016 and latest-revision output.
- Tests: tests/PowerSharp.Tests/Formats/Pptx/SmartArt/EarlierEditionTests.cs over the edition fixtures.

### S18.05 — PPTX read: definition parts

- Status: todo
- Milestone: M4
- Priority: P0
- Depends on: S18.03, S08.01, S21.01
- Spec: SR-SMA-050..092, FR-SMA-075, FR-SMA-077, FR-SMA-078
- Story: As an engine implementer, I want the layout, colors and quick-style parts of any file parsed into the definition models, so that the engine can lay out diagrams exactly as their files define them.
- Acceptance criteria:
  1. Every definition part in the corpus parses with no loss.
  2. Unknown elements and attributes are preserved at their position.

#### T18.05.01 — Layout definition header and layout nodes

- Status: done
- Estimate: M
- Depends on: T18.03.02
- Spec: SR-SMA-050, SR-SMA-051, SR-SMA-052, SR-SMA-053
- Files: src/PowerSharp/Formats/Pptx/SmartArt/LayoutDefinitionReader.cs
- Done when: `dgm:layoutDef` attributes, titles, descriptions, categories, sample data and the `layoutNode` tree with attributes and child order load.
- Tests: tests/PowerSharp.Tests/Formats/Pptx/SmartArt/LayoutDefinitionReaderTests.cs (multilingual titles, nested layout nodes, sample data).

#### T18.05.02 — Algorithms, shapes, presOf, forEach and choose

- Status: done
- Estimate: M
- Depends on: T18.05.01, T18.03.03
- Spec: SR-SMA-054, SR-SMA-055, SR-SMA-056, SR-SMA-057, SR-SMA-058, SR-SMA-062
- Files: src/PowerSharp/Formats/Pptx/SmartArt/LayoutDefinitionReader.cs, src/PowerSharp/Formats/Pptx/SmartArt/IterationReader.cs
- Done when: `alg` with `param`, `shape` with `adjLst` and `r:blip`, `presOf`, `forEach` (with `ref`), `choose`, `if` and `else` load with list-valued iteration attributes and defaults.
- Tests: tests/PowerSharp.Tests/Formats/Pptx/SmartArt/LayoutElementReaderTests.cs (each element, list attributes, layout part image).

#### T18.05.03 — Constraints, rules and variables

- Status: done
- Estimate: S
- Depends on: T18.05.01, T18.03.03
- Spec: SR-SMA-059, SR-SMA-060, SR-SMA-061
- Files: src/PowerSharp/Formats/Pptx/SmartArt/ConstraintReader.cs
- Done when: `constrLst`, `ruleLst` and `varLst` load with every attribute and the schema defaults, including `INF` and `NaN` values.
- Tests: tests/PowerSharp.Tests/Formats/Pptx/SmartArt/ConstraintReaderTests.cs (defaults, `INF`, all variables).

#### T18.05.04 — Colors definition reader

- Status: done
- Estimate: S
- Depends on: T18.03.05
- Spec: SR-SMA-080, SR-SMA-081, SR-SMA-082, SR-SMA-083
- Files: src/PowerSharp/Formats/Pptx/SmartArt/ColorsDefinitionReader.cs
- Done when: `dgm:colorsDef` with labels and the six color lists (method, hue direction, colors through the [08] color reader) loads, distinguishing absent from empty lists.
- Tests: tests/PowerSharp.Tests/Formats/Pptx/SmartArt/ColorsDefinitionReaderTests.cs.

#### T18.05.05 — Quick-style definition reader

- Status: done
- Estimate: S
- Depends on: T18.03.05
- Spec: SR-SMA-090, SR-SMA-091, SR-SMA-092
- Files: src/PowerSharp/Formats/Pptx/SmartArt/QuickStyleDefinitionReader.cs
- Done when: `dgm:styleDef` with the definition scene and labels (scene, shape 3D, text 3D, style references) loads through the [10] 3D and style readers.
- Tests: tests/PowerSharp.Tests/Formats/Pptx/SmartArt/QuickStyleDefinitionReaderTests.cs.

#### T18.05.06 — Preservation of unknown definition content

- Status: done
- Estimate: S
- Depends on: T18.05.02, T18.05.04, T18.05.05
- Spec: FR-SMA-075, SR-SMA-063
- Files: src/PowerSharp/Formats/Pptx/SmartArt/DefinitionPreservation.cs
- Done when: Unknown elements, attributes and extension lists anywhere in the three definition kinds are captured with S01.05 anchors and re-emitted at the same position by the writers of S18.07.
- Tests: tests/PowerSharp.Tests/Formats/Pptx/SmartArt/DefinitionPreservationTests.cs injects unknown content at every anchor kind and asserts identical re-emission.

### S18.06 — Cached drawing part read and write

- Status: todo
- Milestone: M4
- Priority: P0
- Depends on: T18.02.06, S09.02, S11.02, S21.01, S21.02
- Spec: SR-SMA-100..107, FR-SMA-029, FR-SMA-206, FR-SMA-210
- Story: As a server developer, I want the cached SmartArt drawing read and written faithfully, so that diagrams render without a layout pass and survive saves byte for byte when unchanged.
- Acceptance criteria:
  1. Drawing shapes load with geometry, formatting, text and text transforms and link to their nodes.
  2. An unchanged drawing is written verbatim; a generated one follows PowerPoint's observed form.

#### T18.06.01 — Drawing part reader

- Status: done
- Estimate: M
- Depends on: T18.02.06, T18.04.01
- Spec: SR-SMA-100, SR-SMA-101, SR-SMA-103, SR-SMA-104, SR-SMA-105, SR-SMA-106
- Files: src/PowerSharp/Formats/Pptx/SmartArt/DrawingPartReader.cs
- Done when: `dsp:drawing` loads into `SmartArtDrawing`: `dsp:sp` with model ID, non-visual properties, shape properties, style, text body and `dsp:txXfrm`; `dsp:grpSp` content is flattened with composed transforms and kept as preserved content; images resolve through the drawing part.
- Tests: tests/PowerSharp.Tests/Formats/Pptx/SmartArt/DrawingPartReaderTests.cs (shape kinds, text transform, nested group, image fill).

#### T18.06.02 — Linking drawing shapes to nodes

- Status: done
- Estimate: S
- Depends on: T18.06.01, T18.04.03
- Spec: FR-SMA-029
- Files: src/PowerSharp/SmartArt/DrawingLinker.cs
- Done when: Each drawing shape is linked to its presentation point and, through `presOf`, to its node; unmatched shapes stay as decoration; `GetDrawingShapes` returns shapes in z-order, also when the drawing is stale.
- Tests: tests/PowerSharp.Tests/SmartArt/DrawingLinkerTests.cs (node with several shapes, decoration shapes, stale drawing).

#### T18.06.03 — Drawing part writer

- Status: done
- Estimate: M
- Depends on: T18.06.01, T18.06.05
- Spec: SR-SMA-100, SR-SMA-101, SR-SMA-107, FR-SMA-206
- Files: src/PowerSharp/Formats/Pptx/SmartArt/DrawingPartWriter.cs
- Done when: A fresh loaded drawing is emitted unchanged (verbatim copy when its part is untouched); a generated drawing is written with the element order of [MS-ODRAWXML] and the `dsp:cNvPr` form recorded in the engine notes.
- Tests: tests/PowerSharp.Tests/Formats/Pptx/SmartArt/DrawingPartWriterTests.cs (verbatim path, generated drawing XML snapshot).

#### T18.06.04 — Drawing relationships and data model extension

- Status: done
- Estimate: S
- Depends on: T18.06.03
- Spec: FR-SMA-210, SR-SMA-122
- Files: src/PowerSharp/Formats/Pptx/SmartArt/DrawingPartWriter.cs, src/PowerSharp/Formats/Pptx/SmartArt/DataModelExtensions.cs
- Done when: Images in drawing shapes get drawing-part relationships, and `dsp:dataModelExt` is written exactly when a drawing part is written, with `relId` naming the hosting part's drawing relationship.
- Tests: tests/PowerSharp.Tests/Formats/Pptx/SmartArt/DrawingRelationshipTests.cs (with and without drawing, picture layout).

#### T18.06.05 — Record PowerPoint's drawing-part conventions

- Status: done
- Estimate: S
- Depends on: T18.06.01
- Spec: SR-SMA-107, SR-SMA-126
- Files: docs/smartart/engine-notes.md, tests/PowerSharp.Conformance/SmartArt/DrawingConventionTests.cs
- Done when: The engine notes record, from team-created files, the `dsp:cNvPr` id and name form, group property content, extension lists PowerPoint writes in drawings, and every [MS-OI29500] deviation met so far, each with its evidence file.
- Tests: tests/PowerSharp.Conformance/SmartArt/DrawingConventionTests.cs asserts the recorded form against every corpus drawing.

### S18.07 — PPTX write: data model and definition parts

- Status: todo
- Milestone: M4
- Priority: P0
- Depends on: S18.04, S18.05, S21.02, S21.03
- Spec: SR-SMA-120..127, SR-SMA-033, SR-SMA-034, FR-SMA-008, FR-SMA-010, FR-SMA-244
- Story: As a document-generation developer, I want edited and created diagrams saved as valid PPTX parts, so that PowerPoint opens them and later loads round-trip them.
- Acceptance criteria:
  1. Written parts are schema-valid and in PowerPoint's element order.
  2. Unchanged diagrams are copied verbatim; changed ones keep model IDs and order of untouched content.
  3. Saving twice gives byte-identical output.

#### T18.07.01 — Data model writer

- Status: done
- Estimate: M
- Depends on: T18.04.03
- Spec: SR-SMA-033, SR-SMA-034, SR-SMA-123, FR-SMA-010
- Files: src/PowerSharp/Formats/Pptx/SmartArt/DataModelWriter.cs
- Done when: Points and connections are written in original order with new ones appended (or in the creation order of SR-SMA-034 for new diagrams), model IDs keep their textual form, defaults are omitted unless present in the source, and text and shape properties use the [10] and [11] writers.
- Tests: tests/PowerSharp.Tests/Formats/Pptx/SmartArt/DataModelWriterTests.cs (XML snapshots for loaded, edited and new diagrams).

#### T18.07.02 — Definition writers

- Status: done
- Estimate: M
- Depends on: T18.05.06
- Spec: SR-SMA-050, SR-SMA-063, SR-SMA-080, SR-SMA-090, SR-SMA-120
- Files: src/PowerSharp/Formats/Pptx/SmartArt/LayoutDefinitionWriter.cs, src/PowerSharp/Formats/Pptx/SmartArt/ColorsDefinitionWriter.cs, src/PowerSharp/Formats/Pptx/SmartArt/QuickStyleDefinitionWriter.cs
- Done when: The three definition kinds serialize in schema order with preserved content re-emitted at its anchors; parse followed by write of every corpus definition is semantically identical.
- Tests: tests/PowerSharp.Tests/Formats/Pptx/SmartArt/DefinitionWriterTests.cs (round-trip of every corpus definition, library definitions).

#### T18.07.03 — Graphic data, parts, relationships and content types

- Status: done
- Estimate: S
- Depends on: T18.07.01, T18.07.02
- Spec: SR-SMA-003, SR-SMA-004, SR-SMA-120, SR-SMA-121, SR-SMA-124
- Files: src/PowerSharp/Formats/Pptx/SmartArt/SmartArtFrameWriter.cs
- Done when: The writer emits `a:graphicData` with `dgm:relIds`, allocates part names deterministically (one N per diagram), registers content-type overrides and creates the hosting part's relationships through the S21.02 framework.
- Tests: tests/PowerSharp.Tests/Formats/Pptx/SmartArt/FrameWriterTests.cs (two diagrams on one slide, diagrams on layouts and masters).

#### T18.07.04 — Save integration and verbatim eligibility

- Status: done
- Estimate: S
- Depends on: T18.07.03, T18.06.04
- Spec: FR-SMA-008, FR-SMA-206, FR-SMA-406, SR-SMA-125
- Files: src/PowerSharp/Formats/Pptx/SmartArt/SmartArtPartTracker.cs
- Done when: Diagram parts are tracked as unchanged, changed or repaired; unchanged parts use verbatim copy, repaired or edited parts are rewritten, and unknown parts related from diagram parts are preserved with their relationships.
- Tests: tests/PowerSharp.Tests/Formats/Pptx/SmartArt/VerbatimCopyTests.cs (counts of copied and rewritten parts for unedited, edited and repaired diagrams).

#### T18.07.05 — Frame deletion and part cleanup

- Status: done
- Estimate: S
- Depends on: T18.07.04
- Spec: FR-SMA-244
- Files: src/PowerSharp/Formats/Pptx/SmartArt/SmartArtPartTracker.cs
- Done when: Deleting a frame removes its five parts and their images from the saved package when nothing else references them.
- Tests: tests/PowerSharp.Tests/Formats/Pptx/SmartArt/PartCleanupTests.cs (delete one of two diagrams; shared image kept).

#### T18.07.06 — Deterministic diagram output

- Status: done
- Estimate: S
- Depends on: T18.07.04, T18.02.04
- Spec: SR-SMA-124, TR-SMA-016
- Files: tests/PowerSharp.Tests/Formats/Pptx/SmartArt/DeterminismTests.cs
- Done when: Creating and editing the same diagram twice from the same input and options produces byte-identical packages, including generated GUIDs, part names and relationship IDs.
- Tests: tests/PowerSharp.Tests/Formats/Pptx/SmartArt/DeterminismTests.cs.

### S18.08 — Data model validation, repair and limits

- Status: todo
- Milestone: M4
- Priority: P0
- Depends on: S18.04, S05.01, S05.02
- Spec: FR-SMA-400..406, FR-SMA-410..414
- Story: As a server developer, I want damaged or hostile SmartArt repaired or contained, so that loading never crashes and degraded diagrams still save.
- Acceptance criteria:
  1. Each repair produces a valid tree and its diagnostic.
  2. Limit breaches keep the frame opaque or fall back, never throw from load or render.

#### T18.08.01 — Invariant checker

- Status: done
- Estimate: S
- Depends on: T18.02.03
- Spec: FR-SMA-400, FR-SMA-402
- Files: src/PowerSharp/SmartArt/SmartArtInvariants.cs
- Done when: A checker reports violations of invariants I1 to I9 with point and connection IDs; debug builds run it after every edit.
- Tests: tests/PowerSharp.Tests/SmartArt/InvariantTests.cs (one fixture per invariant).

#### T18.08.02 — Document point and tree repairs

- Status: done
- Estimate: M
- Depends on: T18.08.01, T05.01.01
- Spec: FR-SMA-400, FR-SMA-401, FR-SMA-402
- Files: src/PowerSharp/SmartArt/SmartArtRepair.cs
- Done when: Missing and multiple document points, `parOf` cycles, orphan nodes and nodes with several parents are repaired as specified, each reporting PS1802 with the affected IDs.
- Tests: tests/PowerSharp.Tests/SmartArt/RepairTests.cs (each case, repaired file saved and reloaded cleanly).

#### T18.08.03 — Duplicate IDs and dangling references

- Status: done
- Estimate: S
- Depends on: T18.08.02
- Spec: FR-SMA-403, FR-SMA-404
- Files: src/PowerSharp/SmartArt/SmartArtRepair.cs
- Done when: Duplicate model IDs are renumbered (PS1803); dangling connections are removed, missing transition points created, orphan transitions removed and `srcOrd` gaps closed (PS1804).
- Tests: tests/PowerSharp.Tests/SmartArt/ReferenceRepairTests.cs.

#### T18.08.04 — Missing definition parts

- Status: todo
- Estimate: S
- Depends on: T18.08.02, T18.11.03
- Spec: FR-SMA-405
- Files: src/PowerSharp/SmartArt/SmartArtRepair.cs
- Done when: A missing layout, colors or quick-style part is replaced by the library definition named on the document point (PS1809), and otherwise the frame stays opaque (PS1801).
- Tests: tests/PowerSharp.Tests/SmartArt/MissingDefinitionTests.cs (built-in substitution, unknown identifier fallback).

#### T18.08.05 — Limits, cancellation and safe parsing

- Status: done
- Estimate: M
- Depends on: T18.04.03
- Spec: FR-SMA-410, FR-SMA-411, FR-SMA-412, FR-SMA-413, FR-SMA-414
- Files: src/PowerSharp.Primitives/Limits/SmartArtLimits.cs, src/PowerSharp/Formats/Pptx/SmartArt/SmartArtFrameReader.cs
- Done when: The six SmartArt limits exist in the [05] limits options with the spec defaults; load-time breaches keep the frame opaque with PS1808; parsers use the [06] safe XML settings; cancellation is checked between phases.
- Tests: tests/PowerSharp.Tests/SmartArt/LimitTests.cs (each limit at value and value plus one, cancellation token honoured).

### S18.09 — Node editing API

- Status: todo
- Milestone: M4
- Priority: P0
- Depends on: S18.02, S01.04
- Spec: FR-SMA-040..053, FR-SMA-030, FR-SMA-064
- Story: As a document-generation developer, I want to add, remove, move, promote, demote and rewrite nodes, so that I can build diagrams from data.
- Acceptance criteria:
  1. Every edit keeps invariants I1 to I9 and marks the drawing stale.
  2. Untouched nodes keep their IDs, presentation points and overrides.
  3. Each edit is one versioned mutation that history can undo.

#### T18.09.01 — Add and insert nodes

- Status: done
- Estimate: M
- Depends on: T18.02.04, T18.02.05
- Spec: FR-SMA-040, FR-SMA-041
- Files: src/PowerSharp/SmartArt/SmartArtDiagram.Editing.cs, src/PowerSharp/SmartArt/SmartArtNode.Editing.cs, src/PowerSharp/SmartArt/Data/NodeFactory.cs
- Done when: `AddNode`, `InsertNode`, `AddChild` and `InsertChild` create the node, `parOf` connection and both transition points as in spec section 6.2, renumber `srcOrd`, and validate positions with `ArgumentOutOfRangeException`.
- Tests: tests/PowerSharp.Tests/SmartArt/Editing/AddNodeTests.cs (each method, positions 0, middle and end, out-of-range, XML snapshot).

#### T18.09.02 — Remove nodes

- Status: done
- Estimate: S
- Depends on: T18.09.01
- Spec: FR-SMA-042, FR-SMA-043, FR-SMA-051
- Files: src/PowerSharp/SmartArt/SmartArtNode.Editing.cs
- Done when: `DeleteSubtree` and `PromoteChildren` remove exactly the points and connections of spec section 6.2, and removing all nodes leaves a valid document-only diagram.
- Tests: tests/PowerSharp.Tests/SmartArt/Editing/RemoveNodeTests.cs (both modes, presentation points cascade, empty diagram saved and reloaded).

#### T18.09.03 — Move, move up and move down

- Status: done
- Estimate: S
- Depends on: T18.09.01
- Spec: FR-SMA-044, FR-SMA-045
- Files: src/PowerSharp/SmartArt/SmartArtNode.Editing.cs
- Done when: `MoveTo` moves subtrees across parents with cycle detection; `MoveUp` and `MoveDown` swap siblings and return `false` at the ends; keys and model IDs are unchanged.
- Tests: tests/PowerSharp.Tests/SmartArt/Editing/MoveNodeTests.cs (cross-level move, move into own subtree rejected, boundary returns).

#### T18.09.04 — Promote and demote

- Status: done
- Estimate: S
- Depends on: T18.09.03
- Spec: FR-SMA-046, FR-SMA-047
- Files: src/PowerSharp/SmartArt/SmartArtNode.Editing.cs
- Done when: Promote applies outline semantics (following siblings become children) and demote attaches the node to its previous sibling; invalid cases throw `InvalidOperationException` with the reason.
- Tests: tests/PowerSharp.Tests/SmartArt/Editing/PromoteDemoteTests.cs (the examples of spec section 6.2, top-level promote, first-child demote).

#### T18.09.05 — Assistant flag, text and pictures

- Status: done
- Estimate: S
- Depends on: T18.09.01
- Spec: FR-SMA-048, FR-SMA-049, FR-SMA-064, FR-SMA-030
- Files: src/PowerSharp/SmartArt/SmartArtNode.Editing.cs, src/PowerSharp/SmartArt/SmartArtNodePicture.cs
- Done when: `SetAssistant` switches point type keeping identity; `SetText` writes one paragraph per line keeping first-run properties; declaring a font size sets `custT`; `SetPicture` stores the image through [14] on the node's picture presentation point.
- Tests: tests/PowerSharp.Tests/SmartArt/Editing/NodeContentTests.cs (assistant round-trip, multi-line text, `custT`, picture on a picture layout).

#### T18.09.06 — Tree replacement with SetNodes

- Status: done
- Estimate: M
- Depends on: T18.09.02, T18.09.03
- Spec: FR-SMA-052
- Files: src/PowerSharp/SmartArt/SmartArtDiagram.SetNodes.cs, src/PowerSharp/SmartArt/SmartArtNodeSpec.cs
- Done when: `SetNodes` reuses nodes named by `Key` (keeping model IDs and overrides), creates the rest, removes unused nodes, and rejects duplicate keys with `ArgumentException`.
- Tests: tests/PowerSharp.Tests/SmartArt/Editing/SetNodesTests.cs (reorder with keys, mixed new and reused nodes, duplicate key).

#### T18.09.07 — Change tracking, staleness and history

- Status: done
- Estimate: S
- Depends on: T18.09.01, T18.02.01
- Spec: FR-SMA-050, FR-SMA-053, FR-SMA-006
- Files: src/PowerSharp/SmartArt/SmartArtDiagram.Editing.cs, src/PowerSharp/SmartArt/SmartArtChangeKinds.cs
- Done when: Each edit is one `OnChanged` mutation (S01.04), marks the presentation tree and drawing stale per spec section 6.9, and is undoable through history; frame moves do not stale the drawing, frame resizes do.
- Tests: tests/PowerSharp.Tests/SmartArt/Editing/ChangeTrackingTests.cs (version increments once per edit, stale triggers, undo restores XML).

### S18.10 — Presentation tree builder

- Status: todo
- Milestone: M4
- Priority: P1
- Depends on: S18.02, S18.03
- Spec: FR-SMA-130..142, FR-SMA-004
- Story: As an engine implementer, I want the presentation tree built in the document core from data and layout definitions, so that hidden nodes, presentation points and per-node formatting work without the rendering package.
- Acceptance criteria:
  1. Every axis, filter, function and operator behaves as spec section 6.3 states on synthetic definitions.
  2. Rebuilds keep the model IDs and overrides of matching presentation points.
  3. The builder is deterministic and bounded by the SmartArt limits.

#### T18.10.01 — Navigation model and axes

- Status: done
- Estimate: M
- Depends on: T18.02.03
- Spec: FR-SMA-133
- Files: src/PowerSharp/SmartArt/Presentation/DataNavigator.cs
- Done when: The child sequence (parent transition, node, sibling transition per child) and the thirteen axes of spec section 6.3 are implemented over the data model.
- Tests: tests/PowerSharp.Tests/SmartArt/Presentation/AxisTests.cs (each axis on a three-level fixture with transitions).

#### T18.10.02 — Point filters and positional selection

- Status: done
- Estimate: S
- Depends on: T18.10.01, T18.03.03
- Spec: FR-SMA-134, FR-SMA-135
- Files: src/PowerSharp/SmartArt/Presentation/IterationSelector.cs
- Done when: Multi-step iterations apply the ten point filters, `hideLastTrans`, `st` (including negative and zero), `cnt` and `step` (including negative) exactly as spec section 6.3 states.
- Tests: tests/PowerSharp.Tests/SmartArt/Presentation/SelectionTests.cs (each filter, list-valued steps, start and step edge cases).

#### T18.10.03 — Instantiating layout nodes, presOf and forEach

- Status: done
- Estimate: M
- Depends on: T18.10.02
- Spec: FR-SMA-131, FR-SMA-132, FR-SMA-139
- Files: src/PowerSharp/SmartArt/Presentation/PresentationTreeBuilder.cs
- Done when: The builder instantiates layout nodes per context point, attaches algorithms, shapes, constraints, rules and variables, creates `presOf` and `presParOf` links, resolves `forEach@ref` and stops reference cycles with PS1811.
- Tests: tests/PowerSharp.Tests/SmartArt/Presentation/InstantiationTests.cs (nested forEach, ref reuse, ref cycle).

#### T18.10.04 — choose, if and else evaluation

- Status: done
- Estimate: S
- Depends on: T18.10.03
- Spec: FR-SMA-136
- Files: src/PowerSharp/SmartArt/Presentation/ConditionEvaluator.cs
- Done when: All eight functions and six operators evaluate as in spec section 6.3; unparsable values make the branch false with PS1810.
- Tests: tests/PowerSharp.Tests/SmartArt/Presentation/ConditionTests.cs (truth table per function and operator, else branch, bad value).

#### T18.10.05 — Layout variable resolution

- Status: done
- Estimate: S
- Depends on: T18.10.03
- Spec: FR-SMA-138, FR-SMA-004
- Files: src/PowerSharp/SmartArt/Presentation/VariableResolver.cs, src/PowerSharp/SmartArt/SmartArtDiagram.Reversal.cs
- Done when: Variables resolve from presentation-point declarations, ancestors, layout `varLst` and schema defaults; `IsReversed` and `SetReversed` read and write `dir` on the root presentation point.
- Tests: tests/PowerSharp.Tests/SmartArt/Presentation/VariableTests.cs (override precedence, reversal round-trip).

#### T18.10.06 — Presentation point output, reuse and style indexes

- Status: done
- Estimate: M
- Depends on: T18.10.03, T18.02.04
- Spec: FR-SMA-140, FR-SMA-141
- Files: src/PowerSharp/SmartArt/Presentation/PresentationPointWriter.cs
- Done when: The build writes presentation points with names, labels, style index and count, plus `presOf` and `presParOf` connections; matching old presentation points keep model IDs, variables and overrides; others are dropped.
- Tests: tests/PowerSharp.Tests/SmartArt/Presentation/PresentationPointTests.cs (fresh build snapshot, rebuild after edit keeps overrides, style counts).

#### T18.10.07 — Hidden nodes and builder limits

- Status: done
- Estimate: S
- Depends on: T18.10.06, T18.08.05
- Spec: FR-SMA-137, FR-SMA-142, FR-SMA-130
- Files: src/PowerSharp/SmartArt/Presentation/PresentationTreeBuilder.cs, src/PowerSharp/SmartArt/SmartArtNode.cs
- Done when: `IsHidden` reflects the latest build (built lazily after edits); presentation-point and iteration limits stop the build with PS1808 and keep the previous tree.
- Tests: tests/PowerSharp.Tests/SmartArt/Presentation/HiddenNodeTests.cs (depth beyond the layout, filter exclusion, limit breach).

### S18.11 — Library infrastructure, color styles and quick styles

- Status: todo
- Milestone: M4
- Priority: P1
- Depends on: S18.03, S18.05, S18.10, S08.01
- Spec: FR-SMA-090..093, FR-SMA-098..101, FR-SMA-002, FR-SMA-003, FR-SMA-007, FR-SMA-054..057
- Story: As a document-generation developer, I want built-in layouts, color styles and quick styles I can pick by name, so that I can create and restyle diagrams without supplying definition XML.
- Acceptance criteria:
  1. The identity table lists all 135 layouts with identifiers observed in team-created files.
  2. All 38 color styles and 14 quick styles are authored from scratch with provenance records and match PowerPoint's observed colors.
  3. `AddSmartArt`, `SetLayout`, `SetColorStyle` and `SetQuickStyle` work with library entries.

#### T18.11.01 — Authoring guide and provenance checklist

- Status: done
- Estimate: S
- Depends on: none
- Spec: FR-SMA-091
- Files: docs/smartart/authoring.md, src/PowerSharp/SmartArt/Library/README.md
- Done when: The guide states the clean-room procedure (observe team-created PowerPoint files, record observations as data, write definitions from scratch, never paste Microsoft XML), the provenance comment format (author, date, observation files) and the review checklist used for every library pull request.
- Tests: Manual review by the owner recorded in docs/decisions.md; T18.11.03 tests enforce the provenance header.

#### T18.11.02 — Compile the layout identity table

- Status: done
- Estimate: L
- Depends on: T18.11.01
- Spec: FR-SMA-092
- Files: src/PowerSharp/SmartArt/Library/layouts.json, tools/SmartArtIdentity/SmartArtIdentity.cs, corpus/smartart/identity/
- Done when: The team creates one PowerPoint file per gallery layout; a file-based tool extracts each file's `uniqueId`, English title and categories into `layouts.json` with the schema of spec section 3.8 (`priority` from the 1.0 subset, `status` = `identified`); the nine identifiers fixed in spec section 3.8 match.
- Tests: tests/PowerSharp.Tests/SmartArt/Library/IdentityTableTests.cs (135 entries, unique members and identifiers, schema fields present, fixed entries match).

#### T18.11.03 — Library loader and enumerations

- Status: done
- Estimate: M
- Depends on: T18.11.02, T18.05.06
- Spec: FR-SMA-093, FR-SMA-100, FR-SMA-101, FR-SMA-002
- Files: src/PowerSharp/SmartArt/Library/SmartArtLibrary.cs, src/PowerSharp/SmartArt/SmartArtLayout.cs, src/PowerSharp/SmartArt/SmartArtColorStyle.cs, src/PowerSharp/SmartArt/SmartArtQuickStyle.cs, src/PowerSharp/SmartArt/Library/SmartArtLayoutInfo.cs, src/PowerSharp/PowerSharp.csproj
- Done when: The three enums exist (135 layouts plus `Custom`, 38 color styles, 14 quick styles); `SmartArtLibrary.BuiltIn` maps members to identifiers both ways, loads embedded resources lazily through manifest resource streams, caches immutable definitions and reports `IsAvailable`; frames read from files report built-in identities.
- Tests: tests/PowerSharp.Tests/SmartArt/Library/LibraryTests.cs (bidirectional mapping for every member, lazy load counter, parallel first access, provenance header present in every resource).

#### T18.11.04 — Author the 38 color styles

- Status: done
- Estimate: L
- Depends on: T18.11.03
- Spec: FR-SMA-098
- Files: src/PowerSharp/SmartArt/Library/Colors/*.xml, corpus/smartart/observations/colors.json, tools/SmartArtIdentity/ColorObservations.cs
- Done when: Observations (resolved theme slot, transforms and alpha per style label and index) are extracted from team-created drawings into `colors.json`; each of the 38 color definitions is written from scratch to reproduce them, with a provenance header.
- Tests: tests/PowerSharp.Tests/SmartArt/Library/ColorStyleTests.cs resolves every style label of every color style against the observations (exact scheme slot and transforms, ΔE2000 ≤ 1 after resolution).

#### T18.11.05 — Author the 14 quick styles

- Status: in-progress (claude, 2026-12-22)
- Estimate: M
- Depends on: T18.11.03
- Spec: FR-SMA-099
- Files: src/PowerSharp/SmartArt/Library/QuickStyles/*.xml, corpus/smartart/observations/quickstyles.json
- Done when: Each quick style is written from scratch with style-matrix references and the scene, shape 3D and text 3D settings observed in team-created files, with a provenance header.
- Tests: tests/PowerSharp.Tests/SmartArt/Library/QuickStyleTests.cs compares each style label's references and 3D settings with the observations.

#### T18.11.06 — Diagram creation with AddSmartArt

- Status: in-progress (claude, 2026-12-22)
- Estimate: M
- Depends on: T18.11.03, T18.10.06, T18.09.01
- Spec: FR-SMA-007, FR-SMA-003
- Files: src/PowerSharp/SmartArt/SmartArtShapeCollectionExtensions.cs, src/PowerSharp/SmartArt/SmartArtCreateOptions.cs
- Done when: `AddSmartArt` creates the frame, copies library definitions, writes the document point's type and category IDs, adds the given nodes or the layout's default node count with `phldrT`, builds the presentation tree and leaves the drawing `Absent`; an unavailable entry throws `FeatureNotSupportedException`.
- Tests: tests/PowerSharp.Tests/SmartArt/CreateTests.cs using a synthetic library from `SmartArtLibrary.With` (defaults, explicit nodes, unavailable layout), plus a saved-file snapshot.

#### T18.11.07 — Changing layout, colors and quick style

- Status: in-progress (claude, 2026-12-22)
- Estimate: M
- Depends on: T18.11.06
- Spec: FR-SMA-054, FR-SMA-055, FR-SMA-056, FR-SMA-057
- Files: src/PowerSharp/SmartArt/SmartArtDiagram.Styles.cs, src/PowerSharp/SmartArt/LayoutChangeOptions.cs
- Done when: `SetLayout` (library or caller definition), `SetColorStyle`, `SetColors`, `SetQuickStyle` replace definitions, update document-point IDs, rebuild the presentation tree keeping matching overrides, never delete nodes, and leave the diagram unchanged when an entry is unavailable.
- Tests: tests/PowerSharp.Tests/SmartArt/StyleChangeTests.cs (formatting kept across layouts with matching names, nodes hidden not deleted, unavailable entry).

### S18.12 — Built-in layouts: 1.0 lists and processes

- Status: todo
- Milestone: M4
- Priority: P0
- Depends on: S18.11, S18.18, S18.19, S18.21
- Spec: FR-SMA-094, FR-SMA-095, FR-SMA-097
- Story: As a document-generation developer, I want the common list and process layouts, so that typical bullet and step diagrams look as PowerPoint draws them.
- Acceptance criteria:
  1. Each layout below is authored from scratch with a provenance header and identity-table status `verified`.
  2. Each passes schema validation, `Validate()`, sample layouts without warnings and the layout oracle on its corpus files.

#### T18.12.01 — Basic Block List and Vertical Bullet List

- Status: in-progress (claude, 2026-12-22)
- Estimate: M
- Depends on: none
- Spec: FR-SMA-094, FR-SMA-097
- Files: src/PowerSharp/SmartArt/Library/Layouts/BasicBlockList.xml, src/PowerSharp/SmartArt/Library/Layouts/VerticalBulletList.xml, src/PowerSharp/SmartArt/Library/layouts.json, corpus/smartart/oracle/list/
- Done when: Both P0 definitions are authored, validated and verified against team-created oracle files with 1, 3, 7 and 12 nodes (and two levels for Vertical Bullet List).
- Tests: tests/PowerSharp.Rendering.Tests/SmartArt/Library/ListLayoutTests.cs runs the TR-SMA-005 comparison for both layouts.

#### T18.12.02 — Horizontal Bullet List, Stacked List and Vertical Box List

- Status: todo
- Estimate: M
- Depends on: T18.12.01
- Spec: FR-SMA-095, FR-SMA-097
- Files: src/PowerSharp/SmartArt/Library/Layouts/HorizontalBulletList.xml, src/PowerSharp/SmartArt/Library/Layouts/StackedList.xml, src/PowerSharp/SmartArt/Library/Layouts/VerticalBoxList.xml, src/PowerSharp/SmartArt/Library/layouts.json
- Done when: The three P1 definitions are authored, validated and verified against their oracle files.
- Tests: tests/PowerSharp.Rendering.Tests/SmartArt/Library/ListLayoutTests.cs cases for the three layouts.

#### T18.12.03 — Lined List and Table List

- Status: todo
- Estimate: M
- Depends on: T18.12.01
- Spec: FR-SMA-095, FR-SMA-097
- Files: src/PowerSharp/SmartArt/Library/Layouts/LinedList.xml, src/PowerSharp/SmartArt/Library/Layouts/TableList.xml, src/PowerSharp/SmartArt/Library/layouts.json
- Done when: Both P1 definitions are authored, validated and verified against their oracle files, including second-level text.
- Tests: tests/PowerSharp.Rendering.Tests/SmartArt/Library/ListLayoutTests.cs cases for both layouts.

#### T18.12.04 — Basic Process and Basic Chevron Process

- Status: in-progress (claude, 2026-12-22)
- Estimate: M
- Depends on: none
- Spec: FR-SMA-094, FR-SMA-097
- Files: src/PowerSharp/SmartArt/Library/Layouts/BasicProcess.xml, src/PowerSharp/SmartArt/Library/Layouts/BasicChevronProcess.xml, src/PowerSharp/SmartArt/Library/layouts.json, corpus/smartart/oracle/process/
- Done when: Both P0 definitions, including sibling-transition connectors, are authored, validated and verified against oracle files with 1, 3, 7 and 12 nodes and reversed variants.
- Tests: tests/PowerSharp.Rendering.Tests/SmartArt/Library/ProcessLayoutTests.cs.

#### T18.12.05 — Accent Process, Continuous Block Process and Step Up Process

- Status: todo
- Estimate: M
- Depends on: T18.12.04
- Spec: FR-SMA-095, FR-SMA-097
- Files: src/PowerSharp/SmartArt/Library/Layouts/AccentProcess.xml, src/PowerSharp/SmartArt/Library/Layouts/ContinuousBlockProcess.xml, src/PowerSharp/SmartArt/Library/Layouts/StepUpProcess.xml, src/PowerSharp/SmartArt/Library/layouts.json
- Done when: The three P1 definitions are authored, validated and verified against their oracle files.
- Tests: tests/PowerSharp.Rendering.Tests/SmartArt/Library/ProcessLayoutTests.cs cases for the three layouts.

#### T18.12.06 — Basic Bending Process, Vertical Process and Basic Timeline

- Status: todo
- Estimate: M
- Depends on: T18.12.04
- Spec: FR-SMA-095, FR-SMA-097
- Files: src/PowerSharp/SmartArt/Library/Layouts/BasicBendingProcess.xml, src/PowerSharp/SmartArt/Library/Layouts/VerticalProcess.xml, src/PowerSharp/SmartArt/Library/Layouts/BasicTimeline.xml, src/PowerSharp/SmartArt/Library/layouts.json
- Done when: The three P1 definitions (snake flow, vertical flow, timeline) are authored, validated and verified against their oracle files.
- Tests: tests/PowerSharp.Rendering.Tests/SmartArt/Library/ProcessLayoutTests.cs cases for the three layouts.

### S18.13 — Built-in layouts: 1.0 cycles, hierarchies and relationships

- Status: todo
- Milestone: M4
- Priority: P0
- Depends on: S18.11, S18.18, S18.19, S18.20, S18.21
- Spec: FR-SMA-094, FR-SMA-095, FR-SMA-097, FR-SMA-230..234
- Story: As a document-generation developer, I want cycle, organization-chart, hierarchy, Venn and target layouts, so that relationship and reporting-line diagrams are available.
- Acceptance criteria:
  1. Each layout below is authored from scratch, verified and marked `verified` in the identity table.
  2. Organization charts honour all five branch styles and assistants.

#### T18.13.01 — Basic Cycle and Text Cycle

- Status: todo
- Estimate: M
- Depends on: none
- Spec: FR-SMA-094, FR-SMA-095, FR-SMA-097
- Files: src/PowerSharp/SmartArt/Library/Layouts/BasicCycle.xml, src/PowerSharp/SmartArt/Library/Layouts/TextCycle.xml, src/PowerSharp/SmartArt/Library/layouts.json, corpus/smartart/oracle/cycle/
- Done when: Both definitions, including curved connectors, are authored, validated and verified against oracle files with 1, 3, 7 and 12 nodes.
- Tests: tests/PowerSharp.Rendering.Tests/SmartArt/Library/CycleLayoutTests.cs.

#### T18.13.02 — Basic Radial

- Status: todo
- Estimate: S
- Depends on: T18.13.01
- Spec: FR-SMA-095, FR-SMA-097
- Files: src/PowerSharp/SmartArt/Library/Layouts/BasicRadial.xml, src/PowerSharp/SmartArt/Library/layouts.json
- Done when: The definition (center node, spokes, connectors) is authored, validated and verified against its oracle files.
- Tests: tests/PowerSharp.Rendering.Tests/SmartArt/Library/CycleLayoutTests.cs case for Basic Radial.

#### T18.13.03 — Organization Chart with branch styles and assistants

- Status: in-progress (claude, 2026-12-22)
- Estimate: L
- Depends on: none
- Spec: FR-SMA-094, FR-SMA-097, FR-SMA-230, FR-SMA-233, FR-SMA-234
- Files: src/PowerSharp/SmartArt/Library/Layouts/OrganizationChart.xml, src/PowerSharp/SmartArt/Library/layouts.json, corpus/smartart/oracle/orgchart/
- Done when: The P0 definition reads `hierBranch` for `std`, `hang`, `l`, `r` and `init`, places assistants, and is verified against oracle files for each branch style with assistants at two levels.
- Tests: tests/PowerSharp.Rendering.Tests/SmartArt/Library/OrgChartLayoutTests.cs (one oracle case per branch style plus assistants).

#### T18.13.04 — Name and Title Organization Chart

- Status: todo
- Estimate: M
- Depends on: T18.13.03
- Spec: FR-SMA-095, FR-SMA-097
- Files: src/PowerSharp/SmartArt/Library/Layouts/NameAndTitleOrganizationChart.xml, src/PowerSharp/SmartArt/Library/layouts.json
- Done when: The definition (name box with title sub-box per node) is authored, validated and verified, including branch styles.
- Tests: tests/PowerSharp.Rendering.Tests/SmartArt/Library/OrgChartLayoutTests.cs cases for this layout.

#### T18.13.05 — Hierarchy and Horizontal Hierarchy

- Status: todo
- Estimate: M
- Depends on: none
- Spec: FR-SMA-094, FR-SMA-095, FR-SMA-097
- Files: src/PowerSharp/SmartArt/Library/Layouts/Hierarchy.xml, src/PowerSharp/SmartArt/Library/Layouts/HorizontalHierarchy.xml, src/PowerSharp/SmartArt/Library/layouts.json, corpus/smartart/oracle/hierarchy/
- Done when: Both definitions are authored, validated and verified against oracle files with up to four levels.
- Tests: tests/PowerSharp.Rendering.Tests/SmartArt/Library/HierarchyLayoutTests.cs.

#### T18.13.06 — Hierarchy List

- Status: todo
- Estimate: S
- Depends on: T18.13.05
- Spec: FR-SMA-095, FR-SMA-097
- Files: src/PowerSharp/SmartArt/Library/Layouts/HierarchyList.xml, src/PowerSharp/SmartArt/Library/layouts.json
- Done when: The definition is authored, validated and verified against its oracle files.
- Tests: tests/PowerSharp.Rendering.Tests/SmartArt/Library/HierarchyLayoutTests.cs case for Hierarchy List.

#### T18.13.07 — Basic Venn, Linear Venn and Basic Target

- Status: todo
- Estimate: M
- Depends on: none
- Spec: FR-SMA-094, FR-SMA-095, FR-SMA-097
- Files: src/PowerSharp/SmartArt/Library/Layouts/BasicVenn.xml, src/PowerSharp/SmartArt/Library/Layouts/LinearVenn.xml, src/PowerSharp/SmartArt/Library/Layouts/BasicTarget.xml, src/PowerSharp/SmartArt/Library/layouts.json, corpus/smartart/oracle/relationship/
- Done when: The three definitions (transparency-overlapping circles, linear overlap, nested targets) are authored, validated and verified against their oracle files.
- Tests: tests/PowerSharp.Rendering.Tests/SmartArt/Library/RelationshipLayoutTests.cs.

### S18.14 — Built-in layouts: 1.0 matrix, pyramid and picture

- Status: todo
- Milestone: M4
- Priority: P0
- Depends on: S18.11, S18.18, S18.19, S18.21, S18.09
- Spec: FR-SMA-094, FR-SMA-095, FR-SMA-097, FR-SMA-030
- Story: As a document-generation developer, I want matrix, pyramid and picture-caption layouts, so that the 1.0 subset covers every gallery category.
- Acceptance criteria:
  1. Each layout below is authored, verified and marked `verified`.
  2. Picture layouts accept node pictures and render empty placeholders without icons.

#### T18.14.01 — Basic Matrix and Titled Matrix

- Status: todo
- Estimate: M
- Depends on: none
- Spec: FR-SMA-094, FR-SMA-095, FR-SMA-097
- Files: src/PowerSharp/SmartArt/Library/Layouts/BasicMatrix.xml, src/PowerSharp/SmartArt/Library/Layouts/TitledMatrix.xml, src/PowerSharp/SmartArt/Library/layouts.json, corpus/smartart/oracle/matrix/
- Done when: Both definitions are authored, validated and verified against oracle files with 1 to 5 nodes (matrices show four quadrants).
- Tests: tests/PowerSharp.Rendering.Tests/SmartArt/Library/MatrixLayoutTests.cs.

#### T18.14.02 — Basic Pyramid and Inverted Pyramid

- Status: todo
- Estimate: M
- Depends on: none
- Spec: FR-SMA-094, FR-SMA-095, FR-SMA-097
- Files: src/PowerSharp/SmartArt/Library/Layouts/BasicPyramid.xml, src/PowerSharp/SmartArt/Library/Layouts/InvertedPyramid.xml, src/PowerSharp/SmartArt/Library/layouts.json, corpus/smartart/oracle/pyramid/
- Done when: Both definitions are authored, validated and verified against oracle files with 1, 3, 5 and 8 levels.
- Tests: tests/PowerSharp.Rendering.Tests/SmartArt/Library/PyramidLayoutTests.cs.

#### T18.14.03 — Picture Caption List and Captioned Pictures

- Status: todo
- Estimate: M
- Depends on: none
- Spec: FR-SMA-095, FR-SMA-097, FR-SMA-030
- Files: src/PowerSharp/SmartArt/Library/Layouts/PictureCaptionList.xml, src/PowerSharp/SmartArt/Library/Layouts/CaptionedPictures.xml, src/PowerSharp/SmartArt/Library/layouts.json, corpus/smartart/oracle/picture/
- Done when: Both definitions with picture placeholders are authored, validated and verified against oracle files with and without pictures.
- Tests: tests/PowerSharp.Rendering.Tests/SmartArt/Library/PictureLayoutTests.cs (with images set through `SetPicture`, empty placeholders).

#### T18.14.04 — 1.0 subset completion check

- Status: todo
- Estimate: S
- Depends on: T18.14.01, T18.14.02, T18.14.03
- Spec: FR-SMA-094, FR-SMA-095
- Files: tests/PowerSharp.Tests/SmartArt/Library/SubsetCompletionTests.cs, src/PowerSharp/SmartArt/Library/layouts.json
- Done when: A test asserts that the 10 P0 and 22 P1 layouts of spec section 3.8 have a definition resource and identity-table status `verified`, and that `IsAvailable` is true for exactly the authored layouts.
- Tests: tests/PowerSharp.Tests/SmartArt/Library/SubsetCompletionTests.cs.

### S18.15 — Built-in layouts: remaining lists, processes and cycles

- Status: todo
- Milestone: M7
- Priority: P2
- Depends on: S18.12, S18.13, S18.14
- Spec: FR-SMA-096, FR-SMA-097, FR-SMA-080, FR-SMA-102
- Story: As a migrating Aspose.Slides user, I want the rest of the list, process and cycle layouts, so that any layout name I used before is available.
- Acceptance criteria:
  1. Every layout named in the tasks below is authored from scratch, verified against team-created oracle files and marked `verified`.
  2. Callers can author definitions in code and extend the library without changing `BuiltIn`.

#### T18.15.01 — Remaining list layouts, part 1

- Status: todo
- Estimate: L
- Depends on: none
- Spec: FR-SMA-096, FR-SMA-097
- Files: src/PowerSharp/SmartArt/Library/Layouts/ChevronList.xml, DescendingBlockList.xml, GroupedList.xml, ReverseList.xml, SquareAccentList.xml, TargetList.xml, TrapezoidList.xml (same folder), src/PowerSharp/SmartArt/Library/layouts.json
- Done when: The seven definitions are authored, validated and verified against oracle files with 1, 3 and 7 nodes and two levels.
- Tests: tests/PowerSharp.Rendering.Tests/SmartArt/Library/CatalogLayoutTests.cs (data-driven oracle comparison over every `verified` layout).

#### T18.15.02 — Remaining list layouts, part 2

- Status: todo
- Estimate: L
- Depends on: none
- Spec: FR-SMA-096, FR-SMA-097
- Files: src/PowerSharp/SmartArt/Library/Layouts/VerticalAccentList.xml, VerticalArrowList.xml, VerticalBlockList.xml, VerticalChevronList.xml, VerticalCircleList.xml, VerticalCurvedList.xml, ProcessList.xml (same folder), src/PowerSharp/SmartArt/Library/layouts.json
- Done when: The seven definitions are authored, validated and verified against their oracle files.
- Tests: tests/PowerSharp.Rendering.Tests/SmartArt/Library/CatalogLayoutTests.cs cases for these layouts.

#### T18.15.03 — Remaining process layouts, part 1

- Status: todo
- Estimate: L
- Depends on: none
- Spec: FR-SMA-096, FR-SMA-097
- Files: src/PowerSharp/SmartArt/Library/Layouts/AlternatingFlow.xml, CircleAccentTimeline.xml, CircleArrowProcess.xml, CircularBendingProcess.xml, ClosedChevronProcess.xml, ContinuousArrowProcess.xml, DescendingProcess.xml, DetailedProcess.xml (same folder), src/PowerSharp/SmartArt/Library/layouts.json
- Done when: The eight definitions are authored, validated and verified against their oracle files.
- Tests: tests/PowerSharp.Rendering.Tests/SmartArt/Library/CatalogLayoutTests.cs cases for these layouts.

#### T18.15.04 — Remaining process layouts, part 2

- Status: todo
- Estimate: L
- Depends on: none
- Spec: FR-SMA-096, FR-SMA-097
- Files: src/PowerSharp/SmartArt/Library/Layouts/IncreasingArrowsProcess.xml, IncreasingCircleProcess.xml, PhasedProcess.xml, PieProcess.xml, ProcessArrows.xml, RandomToResultProcess.xml, RepeatingBendingProcess.xml, SegmentedProcess.xml (same folder), src/PowerSharp/SmartArt/Library/layouts.json
- Done when: The eight definitions are authored, validated and verified against their oracle files.
- Tests: tests/PowerSharp.Rendering.Tests/SmartArt/Library/CatalogLayoutTests.cs cases for these layouts.

#### T18.15.05 — Remaining process layouts, part 3

- Status: todo
- Estimate: L
- Depends on: none
- Spec: FR-SMA-096, FR-SMA-097
- Files: src/PowerSharp/SmartArt/Library/Layouts/StaggeredProcess.xml, StepDownProcess.xml, SubStepProcess.xml, UpwardArrow.xml, VerticalBendingProcess.xml, ArrowRibbon.xml, Equation.xml, VerticalEquation.xml (same folder), src/PowerSharp/SmartArt/Library/layouts.json
- Done when: The eight definitions are authored, validated and verified against their oracle files.
- Tests: tests/PowerSharp.Rendering.Tests/SmartArt/Library/CatalogLayoutTests.cs cases for these layouts.

#### T18.15.06 — Remaining cycle layouts

- Status: todo
- Estimate: L
- Depends on: none
- Spec: FR-SMA-096, FR-SMA-097
- Files: src/PowerSharp/SmartArt/Library/Layouts/BlockCycle.xml, ContinuousCycle.xml, CycleMatrix.xml, MultidirectionalCycle.xml, NondirectionalCycle.xml, RadialCycle.xml, SegmentedCycle.xml, Gear.xml (same folder), src/PowerSharp/SmartArt/Library/layouts.json
- Done when: The eight definitions are authored, validated and verified against their oracle files.
- Tests: tests/PowerSharp.Rendering.Tests/SmartArt/Library/CatalogLayoutTests.cs cases for these layouts.

#### T18.15.07 — LayoutDefinitionBuilder

- Status: todo
- Estimate: M
- Depends on: none
- Spec: FR-SMA-080
- Files: src/PowerSharp/SmartArt/Definitions/LayoutDefinitionBuilder.cs
- Done when: A fluent, advanced builder creates layout definitions with the full element vocabulary and returns an immutable `LayoutDefinition` that passes `Validate()`.
- Tests: tests/PowerSharp.Tests/SmartArt/Definitions/LayoutDefinitionBuilderTests.cs rebuilds Basic Block List in code and compares it with the library resource semantically.

#### T18.15.08 — Caller-extended libraries

- Status: todo
- Estimate: S
- Depends on: T18.15.07
- Spec: FR-SMA-102
- Files: src/PowerSharp/SmartArt/Library/SmartArtLibrary.cs, src/PowerSharp/SmartArt/SmartArtCreateOptions.cs
- Done when: `SmartArtLibrary.With(definition)` returns a new library offering the custom definition (as `Custom` or a caller identifier) for `AddSmartArt` and `SetLayout`, leaving `BuiltIn` unchanged.
- Tests: tests/PowerSharp.Tests/SmartArt/Library/LibraryExtensionTests.cs.

### S18.16 — Built-in layouts: remaining relationship, hierarchy, matrix, pyramid and picture layouts

- Status: todo
- Milestone: M7
- Priority: P2
- Depends on: S18.12, S18.13, S18.14
- Spec: FR-SMA-090, FR-SMA-096, FR-SMA-097
- Story: As a migrating Aspose.Slides user, I want the remaining relationship, hierarchy, matrix, pyramid and picture layouts, so that the library covers the full inventory.
- Acceptance criteria:
  1. Every layout named in the tasks below is authored from scratch, verified and marked `verified`.
  2. All 135 built-in layouts report `IsAvailable`.

#### T18.16.01 — Remaining relationship layouts, part 1

- Status: todo
- Estimate: L
- Depends on: none
- Spec: FR-SMA-096, FR-SMA-097
- Files: src/PowerSharp/SmartArt/Library/Layouts/Balance.xml, BasicPie.xml, CircleRelationship.xml, ConvergingArrows.xml, ConvergingRadial.xml, CounterbalanceArrows.xml, DivergingArrows.xml, DivergingRadial.xml (same folder), src/PowerSharp/SmartArt/Library/layouts.json
- Done when: The eight definitions are authored, validated and verified against their oracle files.
- Tests: tests/PowerSharp.Rendering.Tests/SmartArt/Library/CatalogLayoutTests.cs cases for these layouts.

#### T18.16.02 — Remaining relationship layouts, part 2

- Status: todo
- Estimate: M
- Depends on: none
- Spec: FR-SMA-096, FR-SMA-097
- Files: src/PowerSharp/SmartArt/Library/Layouts/Funnel.xml, HexagonCluster.xml, NestedTarget.xml, OpposingArrows.xml, OpposingIdeas.xml, PlusAndMinus.xml (same folder), src/PowerSharp/SmartArt/Library/layouts.json
- Done when: The six definitions are authored, validated and verified against their oracle files.
- Tests: tests/PowerSharp.Rendering.Tests/SmartArt/Library/CatalogLayoutTests.cs cases for these layouts.

#### T18.16.03 — Remaining radial, Venn, matrix and pyramid layouts

- Status: todo
- Estimate: L
- Depends on: none
- Spec: FR-SMA-096, FR-SMA-097
- Files: src/PowerSharp/SmartArt/Library/Layouts/RadialCluster.xml, RadialList.xml, RadialVenn.xml, StackedVenn.xml, AlternatingHexagons.xml, GridMatrix.xml, PyramidList.xml, SegmentedPyramid.xml (same folder), src/PowerSharp/SmartArt/Library/layouts.json
- Done when: The eight definitions are authored, validated and verified against their oracle files.
- Tests: tests/PowerSharp.Rendering.Tests/SmartArt/Library/CatalogLayoutTests.cs cases for these layouts.

#### T18.16.04 — Remaining hierarchy layouts

- Status: todo
- Estimate: L
- Depends on: none
- Spec: FR-SMA-096, FR-SMA-097
- Files: src/PowerSharp/SmartArt/Library/Layouts/HalfCircleOrganizationChart.xml, HorizontalLabeledHierarchy.xml, HorizontalMultiLevelHierarchy.xml, HorizontalOrganizationChart.xml, LabeledHierarchy.xml, TableHierarchy.xml, PictureOrganizationChart.xml, CirclePictureHierarchy.xml (same folder), src/PowerSharp/SmartArt/Library/layouts.json
- Done when: The eight definitions are authored, validated and verified against their oracle files, with branch styles for the organization charts.
- Tests: tests/PowerSharp.Rendering.Tests/SmartArt/Library/CatalogLayoutTests.cs cases for these layouts.

#### T18.16.05 — Remaining picture layouts, part 1

- Status: todo
- Estimate: L
- Depends on: none
- Spec: FR-SMA-096, FR-SMA-097
- Files: src/PowerSharp/SmartArt/Library/Layouts/AccentedPicture.xml, AlternatingPictureBlocks.xml, AlternatingPictureCircles.xml, AscendingPictureAccentProcess.xml, BendingPictureAccentList.xml, BendingPictureBlocks.xml, BendingPictureCaption.xml, BendingPictureCaptionList.xml (same folder), src/PowerSharp/SmartArt/Library/layouts.json
- Done when: The eight definitions are authored, validated and verified against oracle files with and without pictures.
- Tests: tests/PowerSharp.Rendering.Tests/SmartArt/Library/CatalogLayoutTests.cs cases for these layouts.

#### T18.16.06 — Remaining picture layouts, part 2

- Status: todo
- Estimate: L
- Depends on: none
- Spec: FR-SMA-096, FR-SMA-097
- Files: src/PowerSharp/SmartArt/Library/Layouts/BendingPictureSemiTransparentText.xml, BubblePictureList.xml, CircularPictureCallout.xml, ContinuousPictureList.xml, FramedTextPicture.xml, HorizontalPictureList.xml, PictureAccentBlocks.xml, PictureAccentList.xml (same folder), src/PowerSharp/SmartArt/Library/layouts.json
- Done when: The eight definitions are authored, validated and verified against their oracle files.
- Tests: tests/PowerSharp.Rendering.Tests/SmartArt/Library/CatalogLayoutTests.cs cases for these layouts.

#### T18.16.07 — Remaining picture layouts, part 3

- Status: todo
- Estimate: M
- Depends on: none
- Spec: FR-SMA-096, FR-SMA-097
- Files: src/PowerSharp/SmartArt/Library/Layouts/PictureAccentProcess.xml, PictureGrid.xml, PictureLineup.xml, PictureStrips.xml, SnapshotPictureList.xml, SpiralPicture.xml (same folder), src/PowerSharp/SmartArt/Library/layouts.json
- Done when: The six definitions are authored, validated and verified against their oracle files.
- Tests: tests/PowerSharp.Rendering.Tests/SmartArt/Library/CatalogLayoutTests.cs cases for these layouts.

#### T18.16.08 — Remaining picture layouts, part 4, and catalog completion

- Status: todo
- Estimate: M
- Depends on: T18.16.01, T18.16.02, T18.16.03, T18.16.04, T18.16.05, T18.16.06, T18.16.07, T18.15.01, T18.15.02, T18.15.03, T18.15.04, T18.15.05, T18.15.06
- Spec: FR-SMA-090, FR-SMA-096
- Files: src/PowerSharp/SmartArt/Library/Layouts/TitlePictureLineup.xml, TitledPictureAccentList.xml, TitledPictureBlocks.xml, VerticalPictureAccentList.xml, VerticalPictureList.xml (same folder), src/PowerSharp/SmartArt/Library/layouts.json, tests/PowerSharp.Tests/SmartArt/Library/CatalogCompletionTests.cs
- Done when: The five definitions are authored and verified, and every one of the 135 identity-table entries has status `verified` and `IsAvailable` true.
- Tests: tests/PowerSharp.Tests/SmartArt/Library/CatalogCompletionTests.cs, plus CatalogLayoutTests cases for the five layouts.

### S18.17 — Style resolution and effective formatting

- Status: todo
- Milestone: M4
- Priority: P0
- Depends on: S18.03, S18.10, S01.06, S08.02, S08.03
- Spec: FR-SMA-110..118, FR-SMA-060..066, FR-SMA-005
- Story: As a rendering implementer, I want every diagram shape's fill, line, effects, 3D and text resolved from overrides, colors and quick-style definitions and the theme, so that diagrams look the same as in PowerPoint and recolor with the theme.
- Acceptance criteria:
  1. Color lists spread across shapes exactly as spec section 6.5 defines.
  2. Each effective value reports its source level.
  3. Per-node overrides read, write and reset through `SmartArtNodeFormat`.

#### T18.17.01 — Color list application

- Status: in-progress (claude, 2026-12-22)
- Estimate: M
- Depends on: T18.03.05
- Spec: FR-SMA-111, FR-SMA-112, TR-SMA-010
- Files: src/PowerSharp/SmartArt/Styles/ColorListApplier.cs
- Done when: `Pick(list, index, count)` implements `cycle`, `repeat` and `span` (HSL interpolation with hue direction) after theme resolution, and can express `span` results as first-color transforms (`hueOff`, `satOff`, `lumOff`, `alphaOff`) for drawing output.
- Tests: tests/PowerSharp.Tests/SmartArt/Styles/ColorApplicationTests.cs (K = 1 to 5, N = 1 to 12, both hue directions, missing indexes, transform form round-trips to the same color).

#### T18.17.02 — Shape property resolution chain

- Status: in-progress (claude, 2026-12-22)
- Estimate: M
- Depends on: T18.17.01, T18.10.06
- Spec: FR-SMA-110, FR-SMA-113, FR-SMA-116, FR-SMA-117
- Files: src/PowerSharp/SmartArt/Styles/SmartArtShapeStyleResolver.cs
- Done when: Fill, line and effects resolve through overrides, the colors label, the quick-style label through the [08] style matrix with color replacement, then defaults, using the hosting part's theme and color map; missing labels fall back to the family's index-0 label with PS1810.
- Tests: tests/PowerSharp.Tests/SmartArt/Styles/ShapeStyleResolverTests.cs (each level wins in turn, label fallback, color map remapping).

#### T18.17.03 — Coherent 3D scenes

- Status: in-progress (claude, 2026-12-22)
- Estimate: S
- Depends on: T18.17.02
- Spec: FR-SMA-114
- Files: src/PowerSharp/SmartArt/Styles/SmartArtSceneResolver.cs
- Done when: Quick-style scenes, shape 3D and text 3D apply per label with one diagram-wide scene unless `coherent3DOff` is set on a presentation point.
- Tests: tests/PowerSharp.Tests/SmartArt/Styles/SceneResolverTests.cs (3D quick style, coherent-off shape).

#### T18.17.04 — Text property resolution chain

- Status: in-progress (claude, 2026-12-22)
- Estimate: S
- Depends on: T18.17.02
- Spec: FR-SMA-115
- Files: src/PowerSharp/SmartArt/Styles/SmartArtTextStyleResolver.cs
- Done when: Node text resolves declared properties, label text colors, the quick style's font reference and text 3D, the fitted size (supplied by the engine) unless `custT`, then theme minor font and default text style.
- Tests: tests/PowerSharp.Tests/SmartArt/Styles/TextStyleResolverTests.cs.

#### T18.17.05 — Per-node override model

- Status: in-progress (claude, 2026-12-22)
- Estimate: M
- Depends on: T18.10.06
- Spec: FR-SMA-060, FR-SMA-061, FR-SMA-062, FR-SMA-063, FR-SMA-065
- Files: src/PowerSharp/SmartArt/SmartArtNodeFormat.cs, src/PowerSharp/SmartArt/SmartArtShapeFormat.cs, src/PowerSharp/SmartArt/CustomPlacement.cs
- Done when: `Format.Shapes`, `Primary` (spec section 6.6), `GetShape(presName)`, fill, line, effects, 3D and geometry overrides on presentation points, `CustomPlacement` read and write, and `Reset` work and mark the drawing stale.
- Tests: tests/PowerSharp.Tests/SmartArt/NodeFormatTests.cs (primary choice, secondary shapes, geometry override, reset, XML snapshot).

#### T18.17.06 — Effective values with explanations

- Status: in-progress (claude, 2026-12-22)
- Estimate: S
- Depends on: T18.17.02, T18.17.04, T18.17.05
- Spec: FR-SMA-066, FR-SMA-118, FR-SMA-005
- Files: src/PowerSharp/SmartArt/Styles/SmartArtEffectiveValues.cs
- Done when: `GetEffective` returns resolved shape and text properties through the shared resolver with source levels (`Declared`, `PresentationPoint`, `ColorsDefinition`, `QuickStyle`, `Theme`, `BuiltInDefault`), cached by version; background formats resolve the same way.
- Tests: tests/PowerSharp.Tests/SmartArt/Styles/EffectiveValueTests.cs (source level per property, cache invalidation on edit).

### S18.18 — Layout engine core: constraints, rules and composite layout

- Status: todo
- Milestone: M4
- Priority: P1
- Depends on: S18.10, S18.17, S12.05
- Spec: FR-SMA-150..159, FR-SMA-170, FR-SMA-178, FR-SMA-181..186
- Story: As a rendering implementer, I want a layout engine that evaluates constraints and rules and emits output shapes, so that diagrams without a fresh drawing can be laid out by PowerSharp.
- Acceptance criteria:
  1. Synthetic definitions exercising every constraint form produce the values of spec section 6.8.
  2. The engine is registered as `ISmartArtLayoutService` in `RenderingLayoutServices.Default`.
  3. The layout oracle harness compares engine output with PowerPoint drawings at the TR-SMA-005 tolerances.

#### T18.18.01 — Measure constraint and placement units

- Status: in-progress (claude, 2026-12-22)
- Estimate: S
- Depends on: none
- Spec: FR-SMA-157, FR-SMA-183
- Files: docs/smartart/engine-notes.md, corpus/smartart/units/, src/PowerSharp.Rendering/SmartArt/LayoutUnits.cs
- Done when: Team-created files with known absolute constraints and hand-resized shapes establish the unit of absolute lengths in `dgm:constr@val` and of the `prSet` `cust*` attributes (spec open questions 2 and 3); the results and evidence files are in the engine notes and `LayoutUnits` converts them to EMU.
- Tests: tests/PowerSharp.Rendering.Tests/SmartArt/LayoutUnitsTests.cs reproduces the measured shapes of the evidence files.

#### T18.18.02 — Engine skeleton and service registration

- Status: in-progress (claude, 2026-12-22)
- Estimate: M
- Depends on: T01.09.03
- Spec: FR-SMA-150, FR-SMA-151
- Files: src/PowerSharp.Rendering/SmartArt/SmartArtLayoutEngine.cs, src/PowerSharp.Rendering/SmartArt/SmartArtLayoutService.cs, src/PowerSharp.Rendering/RenderingLayoutServices.cs, src/PowerSharp/SmartArt/ISmartArtLayoutService.cs
- Done when: The service members of spec section 3.10 exist; the engine runs the phases of spec section 6.8 as a pipeline with per-phase cancellation checks, never mutates the model, and is part of `RenderingLayoutServices.Default`.
- Tests: tests/PowerSharp.Rendering.Tests/SmartArt/LayoutServiceTests.cs (document-only diagram yields an empty drawing; model version unchanged after layout; cancellation).

#### T18.18.03 — Constraint collection and targeting

- Status: in-progress (claude, 2026-12-22)
- Estimate: S
- Depends on: T18.18.02
- Spec: FR-SMA-152
- Files: src/PowerSharp.Rendering/SmartArt/Constraints/ConstraintCollector.cs
- Done when: Constraints and rules attach to presentation nodes by `for` (`self`, `ch`, `des`), `forName` and `ptType` evaluated on the associated data point.
- Tests: tests/PowerSharp.Rendering.Tests/SmartArt/Constraints/ConstraintCollectorTests.cs (each relationship, name and type filters).

#### T18.18.04 — Constraint evaluation, references and operators

- Status: in-progress (claude, 2026-12-22)
- Estimate: M
- Depends on: T18.18.03, T18.18.01
- Spec: FR-SMA-153, FR-SMA-154, FR-SMA-155, FR-SMA-156, FR-SMA-159
- Files: src/PowerSharp.Rendering/SmartArt/Constraints/ConstraintSolver.cs, src/PowerSharp.Rendering/SmartArt/Constraints/ValueStore.cs
- Done when: Values evaluate top-down with memoized references (`refType`, `refFor`, `refForName`, `refPtType`), `fact` and `val` semantics, `gte` and `lte` bounds, `equ` groups, all `ST_ConstraintType` values including `userA` to `userZ`, algorithm defaults for unset values, and cycle breaking with PS1812.
- Tests: tests/PowerSharp.Rendering.Tests/SmartArt/Constraints/ConstraintSolverTests.cs (TR-SMA-009 cases: assignment, reference, bounds, equality, cycle, user variables).

#### T18.18.05 — Rules and the relayout loop

- Status: in-progress (claude, 2026-12-22)
- Estimate: M
- Depends on: T18.18.04
- Spec: FR-SMA-158
- Files: src/PowerSharp.Rendering/SmartArt/Constraints/RuleApplier.cs
- Done when: Rules apply in document order toward `val` (or `fact` × current), bounded by `max`, with font-size steps and minimal length changes, `INF` growth, relayout after each step, and the `SmartArtMaxRelayouts` limit (PS1808).
- Tests: tests/PowerSharp.Rendering.Tests/SmartArt/Constraints/RuleApplierTests.cs (shrink to floor, growth to `INF`, exhaustion, limit).

#### T18.18.06 — Composite and space algorithms, fit to frame

- Status: in-progress (claude, 2026-12-22)
- Estimate: M
- Depends on: T18.18.04
- Spec: FR-SMA-170, FR-SMA-178, FR-SMA-182
- Files: src/PowerSharp.Rendering/SmartArt/Algorithms/CompositeAlgorithm.cs, src/PowerSharp.Rendering/SmartArt/Algorithms/SpaceAlgorithm.cs, src/PowerSharp.Rendering/SmartArt/FrameFitter.cs
- Done when: `composite` derives child boxes from edge, size and center constraints with `ar`; `sp` reserves space; the root box scales uniformly into the frame and centers on the slack axis.
- Tests: tests/PowerSharp.Rendering.Tests/SmartArt/Algorithms/CompositeAlgorithmTests.cs (constraint combinations, aspect ratio, fit to wide and tall frames).

#### T18.18.07 — Output shapes, z-order and determinism

- Status: in-progress (claude, 2026-12-22)
- Estimate: M
- Depends on: T18.18.06
- Spec: FR-SMA-181, FR-SMA-184, FR-SMA-185
- Files: src/PowerSharp.Rendering/SmartArt/OutputShapeBuilder.cs
- Done when: Output shapes follow `dgm:shape` (preset and adjustments, `none`, `conn`, rotation, `hideGeom`, `lkTxEntry`, `blipPhldr`, `r:blip`), are ordered by `chOrder` and `zOrderOff`, unknown algorithms and values degrade with PS1810, and coordinates are rounded once to EMU.
- Tests: tests/PowerSharp.Rendering.Tests/SmartArt/OutputShapeTests.cs (each attribute, z-order shifts, identical output over 100 runs).

#### T18.18.08 — Layout oracle harness

- Status: in-progress (claude, 2026-12-22)
- Estimate: M
- Depends on: T18.18.07, T18.06.01
- Spec: FR-SMA-186, TR-SMA-005
- Files: tests/PowerSharp.Rendering.Tests/SmartArt/Oracle/LayoutOracle.cs, tests/PowerSharp.Rendering.Tests/SmartArt/Oracle/OracleReport.cs
- Done when: Given a corpus file, the harness drops its drawing, lays the diagram out with the engine and compares the result with the PowerPoint drawing (shape count, preset types, bounds within 1.5% of the frame's larger dimension, rotation within 0.5°, font size within 1 pt, ΔE2000 ≤ 1), writing a per-shape report on failure.
- Tests: tests/PowerSharp.Rendering.Tests/SmartArt/Oracle/LayoutOracleSelfTests.cs (identical drawing passes, perturbed drawing fails with the right shape named).

### S18.19 — Layout engine: linear, snake, cycle and pyramid algorithms

- Status: todo
- Milestone: M4
- Priority: P1
- Depends on: S18.18
- Spec: FR-SMA-171..174, FR-SMA-180, FR-SMA-183
- Story: As a rendering implementer, I want the flow, wrap, circular and pyramid algorithms, so that list, process, cycle and pyramid layouts can be laid out.
- Acceptance criteria:
  1. Each algorithm passes its synthetic-definition tests for every parameter value.
  2. Reversal mirrors flows without mirroring text.

#### T18.19.01 — Linear algorithm

- Status: in-progress (claude, 2026-12-22)
- Estimate: M
- Depends on: none
- Spec: FR-SMA-171
- Files: src/PowerSharp.Rendering/SmartArt/Algorithms/LinearAlgorithm.cs
- Done when: `lin` implements `linDir`, spacing, `chAlign`, `nodeHorzAlign`, `nodeVertAlign`, `horzAlign`, `vertAlign`, `fallback` and uniform scale-down as in spec section 6.8.
- Tests: tests/PowerSharp.Rendering.Tests/SmartArt/Algorithms/LinearAlgorithmTests.cs (each direction and alignment, overflow scaling).

#### T18.19.02 — Snake algorithm

- Status: in-progress (claude, 2026-12-22)
- Estimate: M
- Depends on: none
- Spec: FR-SMA-172
- Files: src/PowerSharp.Rendering/SmartArt/Algorithms/SnakeAlgorithm.cs
- Done when: `snake` implements `grDir`, `flowDir`, `contDir`, `bkpt` (`endCnv` line-count search, `bal`, `fixed` with `bkPtFixedVal`) and `off`.
- Tests: tests/PowerSharp.Rendering.Tests/SmartArt/Algorithms/SnakeAlgorithmTests.cs (line-count choice for 1 to 12 children in square and wide boxes, reversed continuation).

#### T18.19.03 — Cycle algorithm

- Status: in-progress (claude, 2026-12-22)
- Estimate: M
- Depends on: none
- Spec: FR-SMA-173
- Files: src/PowerSharp.Rendering/SmartArt/Algorithms/CycleAlgorithm.cs
- Done when: `cycle` places children with `stAng` and `spanAng` (full and partial spans), diameter from `diam` or the box, `ctrShpMap` and `rotPath`.
- Tests: tests/PowerSharp.Rendering.Tests/SmartArt/Algorithms/CycleAlgorithmTests.cs (angles for n = 1 to 8, center node, rotated children).

#### T18.19.04 — Pyramid algorithm

- Status: in-progress (claude, 2026-12-22)
- Estimate: M
- Depends on: none
- Spec: FR-SMA-174
- Files: src/PowerSharp.Rendering/SmartArt/Algorithms/PyramidAlgorithm.cs
- Done when: `pyra` stacks levels per `linDir` and `txDir`, sizes level shapes linearly and places accents per `pyraAcctPos`, `pyraAcctTxMar`, `pyraAcctRatio` and the node-name parameters.
- Tests: tests/PowerSharp.Rendering.Tests/SmartArt/Algorithms/PyramidAlgorithmTests.cs (levels 1 to 8, accents before and after).

#### T18.19.05 — Reversal

- Status: in-progress (claude, 2026-12-22)
- Estimate: S
- Depends on: T18.19.01, T18.19.03
- Spec: FR-SMA-180
- Files: src/PowerSharp.Rendering/SmartArt/Algorithms/Reversal.cs
- Done when: `alg@rev` and an effective `dir` of `rev` swap horizontal directions, mirror alignment variants and run cycles counter-clockwise, leaving text direction unchanged.
- Tests: tests/PowerSharp.Rendering.Tests/SmartArt/Algorithms/ReversalTests.cs (linear, cycle and hierarchy-alignment cases).

#### T18.19.06 — Custom placement

- Status: in-progress (claude, 2026-12-22)
- Estimate: S
- Depends on: T18.19.01
- Spec: FR-SMA-183
- Files: src/PowerSharp.Rendering/SmartArt/CustomPlacementApplier.cs
- Done when: `cust*` attributes apply after algorithm placement in the order of spec section 6.6, using the units measured in T18.18.01.
- Tests: tests/PowerSharp.Rendering.Tests/SmartArt/CustomPlacementTests.cs reproduces the hand-resized shapes of the T18.18.01 evidence files.

### S18.20 — Layout engine: hierarchy algorithms and organization-chart branches

- Status: todo
- Milestone: M4
- Priority: P1
- Depends on: S18.18
- Spec: FR-SMA-175, FR-SMA-176, FR-SMA-230..234
- Story: As a document-generation developer, I want hierarchy layouts with branch styles and assistants, so that organization charts built in code look like PowerPoint's.
- Acceptance criteria:
  1. `hierRoot` and `hierChild` pass synthetic tests for every alignment and direction.
  2. Branch styles round-trip and change the layout of the affected subtree only.

#### T18.20.01 — Hierarchy child algorithm

- Status: in-progress (claude, 2026-12-22)
- Estimate: M
- Depends on: none
- Spec: FR-SMA-176
- Files: src/PowerSharp.Rendering/SmartArt/Algorithms/HierarchyChildAlgorithm.cs
- Done when: `hierChild` lays out child subtrees per `linDir` and `chAlign` with sibling spacing, and secondary children per `secLinDir` and `secChAlign`.
- Tests: tests/PowerSharp.Rendering.Tests/SmartArt/Algorithms/HierarchyChildTests.cs (each direction, uneven subtree widths).

#### T18.20.02 — Hierarchy root algorithm

- Status: in-progress (claude, 2026-12-22)
- Estimate: S
- Depends on: T18.20.01
- Spec: FR-SMA-175
- Files: src/PowerSharp.Rendering/SmartArt/Algorithms/HierarchyRootAlgorithm.cs
- Done when: `hierRoot` places the root for all 16 `hierAlign` values relative to the child block.
- Tests: tests/PowerSharp.Rendering.Tests/SmartArt/Algorithms/HierarchyRootTests.cs (one case per alignment).

#### T18.20.03 — Assistant placement

- Status: in-progress (claude, 2026-12-22)
- Estimate: S
- Depends on: T18.20.01
- Spec: FR-SMA-234
- Files: src/PowerSharp.Rendering/SmartArt/Algorithms/HierarchyChildAlgorithm.cs
- Done when: Assistants selected by `asst` filters are placed in the secondary flow between parent and children; layouts filtering `nonAsst` hide them.
- Tests: tests/PowerSharp.Rendering.Tests/SmartArt/Algorithms/AssistantTests.cs (one and three assistants, assistant under a hanging branch).

#### T18.20.04 — Branch style API and storage

- Status: in-progress (claude, 2026-12-22)
- Estimate: S
- Depends on: T18.10.05
- Spec: FR-SMA-230, FR-SMA-231, FR-SMA-233
- Files: src/PowerSharp/SmartArt/OrgChartBranchStyle.cs, src/PowerSharp/SmartArt/SmartArtNode.Branch.cs
- Done when: `BranchStyle` and `SetBranchStyle` read and write `hierBranch` on the node's hierarchy-root presentation point (or its primary point when the layout has none), keeping unknown tokens; `null` removes the declaration.
- Tests: tests/PowerSharp.Tests/SmartArt/BranchStyleTests.cs (each token round-trip, removal, non-hierarchy layout stores without effect).

#### T18.20.05 — Effective branch styles in layout

- Status: in-progress (claude, 2026-12-22)
- Estimate: S
- Depends on: T18.20.02, T18.20.04
- Spec: FR-SMA-232, FR-SMA-233
- Files: src/PowerSharp/SmartArt/SmartArtNode.Branch.cs, tests/PowerSharp.Rendering.Tests/SmartArt/Fixtures/SyntheticOrgChart.xml
- Done when: `GetEffectiveBranchStyle` resolves through ancestors and layout variables to `Standard`, and a synthetic organization-chart definition that reads `hierBranch` lays out each style with only the affected subtree changing.
- Tests: tests/PowerSharp.Rendering.Tests/SmartArt/BranchLayoutTests.cs (five styles, nested overrides).

### S18.21 — Layout engine: connectors and text fitting

- Status: todo
- Milestone: M4
- Priority: P1
- Depends on: S18.18, S12.05
- Spec: FR-SMA-177, FR-SMA-179, FR-SMA-190..197
- Story: As a rendering implementer, I want connectors and fitted text, so that laid-out diagrams have arrows and readable, consistently sized text.
- Acceptance criteria:
  1. Connectors route between the right shapes with the right arrowheads for every `connRout` and `dim` value.
  2. Text fits by the rules, shares sizes across `equ` groups and reports overflow.

#### T18.21.01 — Connector algorithm

- Status: in-progress (claude, 2026-12-22)
- Estimate: L
- Depends on: none
- Spec: FR-SMA-177
- Files: src/PowerSharp.Rendering/SmartArt/Algorithms/ConnectorAlgorithm.cs, src/PowerSharp.Rendering/SmartArt/Algorithms/ConnectorRouting.cs
- Done when: `conn` resolves source and destination nodes, connection sites (`begPts`, `endPts`), routing (`stra`, `bend` with `bendPt`, `curve`, `longCurve`), dimensions (`1D`, `2D` with `stemThick`, `cust`), arrowheads (`begSty`, `endSty`) and gaps (`begPad`, `endPad`, `connDist`).
- Tests: tests/PowerSharp.Rendering.Tests/SmartArt/Algorithms/ConnectorAlgorithmTests.cs (each routing and dimension, site choice, arrowheads).

#### T18.21.02 — Text algorithm and text rectangles

- Status: in-progress (claude, 2026-12-22)
- Estimate: M
- Depends on: none
- Spec: FR-SMA-179, FR-SMA-190
- Files: src/PowerSharp.Rendering/SmartArt/Algorithms/TextAlgorithm.cs
- Done when: `tx` computes the text rectangle from geometry and margins and applies anchors, left-to-right and right-to-left alignment for parent and child text, and line spacing parameters, laying text out with the [12] engine.
- Tests: tests/PowerSharp.Rendering.Tests/SmartArt/Algorithms/TextAlgorithmTests.cs (anchors, RTL alignment, line spacing).

#### T18.21.03 — Fit test and shrink loop

- Status: in-progress (claude, 2026-12-22)
- Estimate: M
- Depends on: T18.21.02
- Spec: FR-SMA-191, FR-SMA-192
- Files: src/PowerSharp.Rendering/SmartArt/TextFit/TextFitter.cs
- Done when: Text fits per FR-SMA-191; sizes shrink by 1 pt above 10 pt and 0.5 pt below toward the rule floor (default 5 pt), with a binary search over the same grid.
- Tests: tests/PowerSharp.Rendering.Tests/SmartArt/TextFit/TextFitterTests.cs (fits at start size, shrinks, floor reached, long word).

#### T18.21.04 — Shared font sizes and custom text

- Status: in-progress (claude, 2026-12-22)
- Estimate: S
- Depends on: T18.21.03
- Spec: FR-SMA-193, FR-SMA-194
- Files: src/PowerSharp.Rendering/SmartArt/TextFit/SharedSizeGroups.cs
- Done when: `equ` font-size groups take the smallest fitting size of their members; `custT` shapes keep declared sizes and leave their groups.
- Tests: tests/PowerSharp.Rendering.Tests/SmartArt/TextFit/SharedSizeTests.cs (group minimum, `custT` exclusion).

#### T18.21.05 — Bullets and secondary text

- Status: in-progress (claude, 2026-12-22)
- Estimate: S
- Depends on: T18.21.03
- Spec: FR-SMA-195
- Files: src/PowerSharp.Rendering/SmartArt/TextFit/ChildTextComposer.cs
- Done when: Child text shown inside a parent shape uses `secFontSz` and bullets from `stBulletLvl` when `bulletEnabled` is true.
- Tests: tests/PowerSharp.Rendering.Tests/SmartArt/TextFit/ChildTextTests.cs.

#### T18.21.06 — Vertical text and automatic rotation

- Status: in-progress (claude, 2026-12-22)
- Estimate: S
- Depends on: T18.21.02
- Spec: FR-SMA-196
- Files: src/PowerSharp.Rendering/SmartArt/Algorithms/TextAlgorithm.cs
- Done when: `txBlDir` = `vert` lays text vertically and `autoTxRot` `upr` and `grav` rotate text as in spec section 6.7.
- Tests: tests/PowerSharp.Rendering.Tests/SmartArt/Algorithms/TextRotationTests.cs (shape rotations 0°, 90°, 180°, 270° under both modes).

#### T18.21.07 — Fit reports

- Status: in-progress (claude, 2026-12-22)
- Estimate: S
- Depends on: T18.21.04
- Spec: FR-SMA-197
- Files: src/PowerSharp.Rendering/SmartArt/TextFit/FitReportBuilder.cs
- Done when: Layout results carry one `SmartArtFitReport` per text shape (node key, presentation name, size, overflow) and PS1813 for remaining overflow.
- Tests: tests/PowerSharp.Rendering.Tests/SmartArt/TextFit/FitReportTests.cs.

### S18.22 — Drawing generation, save-time regeneration and convert-to-shapes

- Status: todo
- Milestone: M4
- Priority: P1
- Depends on: S18.06, S18.07, S18.17, S18.19, S18.20, S18.21
- Spec: FR-SMA-200..210, FR-SMA-220..225, FR-SMA-245, IR-SMA-003
- Story: As a server developer, I want edited diagrams saved with a fresh drawing and convertible to plain shapes, so that every viewer, including those without a layout engine, shows what I built.
- Acceptance criteria:
  1. With the rendering package, saved edited diagrams carry a regenerated drawing; without it, the drawing is omitted with PS1806.
  2. Converted groups render like the original diagram.

#### T18.22.01 — Drawing generator

- Status: todo
- Estimate: M
- Depends on: none
- Spec: FR-SMA-200, FR-SMA-201, FR-SMA-203
- Files: src/PowerSharp.Rendering/SmartArt/DrawingGenerator.cs
- Done when: Engine output becomes a `SmartArtDrawing` with one shape per output shape (model ID of its presentation point), resolved geometry and transform, colors written as scheme colors with offset transforms, quick-style references in the style, and a text transform when the text rectangle differs.
- Tests: tests/PowerSharp.Rendering.Tests/SmartArt/DrawingGeneratorTests.cs (XML snapshot for Basic Process with 3 nodes, theme change recolors the generated drawing).

#### T18.22.02 — Drawing text with fitted sizes

- Status: todo
- Estimate: S
- Depends on: T18.22.01
- Spec: FR-SMA-202
- Files: src/PowerSharp.Rendering/SmartArt/DrawingTextWriter.cs
- Done when: Drawing text bodies copy node text, write the fitted size on runs without a declared size and set body insets from the margin constraints.
- Tests: tests/PowerSharp.Rendering.Tests/SmartArt/DrawingTextTests.cs (declared sizes kept, fitted sizes written, insets).

#### T18.22.03 — Save-time regeneration and omission

- Status: todo
- Estimate: M
- Depends on: T18.22.01, T18.07.04, T01.09.03
- Spec: FR-SMA-204, FR-SMA-207, FR-SMA-208
- Files: src/PowerSharp/Formats/Pptx/SmartArt/SmartArtSavePolicy.cs, src/PowerSharp/Formats/Pptx/PptxSaveOptions.SmartArt.cs
- Done when: Save follows spec section 6.9: presentation points rebuilt when stale; fresh drawings written as is; stale or absent ones regenerated through `SaveOptions.Layout` or omitted with one PS1806 carrying the count; `KeepStale` and `Omit` policies work.
- Tests: tests/PowerSharp.Rendering.Tests/SmartArt/SavePolicyTests.cs (with service, without service, each policy, warning count).

#### T18.22.04 — Explicit drawing refresh

- Status: todo
- Estimate: S
- Depends on: T18.22.01
- Spec: FR-SMA-209
- Files: src/PowerSharp/SmartArt/SmartArtDiagram.Refresh.cs
- Done when: `RefreshDrawing(service)` regenerates the drawing immediately and sets `DrawingState` to `Fresh`.
- Tests: tests/PowerSharp.Rendering.Tests/SmartArt/RefreshDrawingTests.cs.

#### T18.22.05 — Convert to shapes: group and shapes

- Status: todo
- Estimate: M
- Depends on: T18.22.01
- Spec: FR-SMA-220, FR-SMA-221, FR-SMA-223
- Files: src/PowerSharp/SmartArt/SmartArtConverter.cs, src/PowerSharp/SmartArt/SmartArtFrame.Convert.cs
- Done when: `ConvertToShapes` replaces the frame with a group carrying the frame's identity, transform and accessibility properties, with one auto shape per drawing shape, using the fresh drawing or the layout service and failing with `InvalidOperationException` otherwise.
- Tests: tests/PowerSharp.Rendering.Tests/SmartArt/ConvertToShapesTests.cs (fresh drawing path, service path, neither available).

#### T18.22.06 — Convert to shapes: text, relationships and animation targets

- Status: todo
- Estimate: M
- Depends on: T18.22.05, S20.01
- Spec: FR-SMA-222, FR-SMA-224, FR-SMA-225, FR-SMA-245
- Files: src/PowerSharp/SmartArt/SmartArtConverter.cs, src/PowerSharp/SmartArt/SmartArtAnimationTargets.cs
- Done when: Text transforms map to insets or separate text boxes per FR-SMA-222; image and hyperlink relationships move to the hosting part and unreferenced diagram parts are deleted; animation steps targeting diagram elements (of converted frames or deleted nodes) are removed through the [20] timing model with PS1814.
- Tests: tests/PowerSharp.Rendering.Tests/SmartArt/ConvertDetailsTests.cs and tests/PowerSharp.Tests/SmartArt/AnimationTargetCleanupTests.cs.

### S18.23 — Rendering contribution

- Status: todo
- Milestone: M4
- Priority: P0
- Depends on: S18.06, S18.22, S24.01, S24.02, S24.03
- Spec: RR-SMA-001..017
- Story: As a server developer, I want SmartArt rendered in images and fixed-layout exports, so that converted decks show diagrams correctly.
- Acceptance criteria:
  1. Fresh drawings render without running the engine; stale or absent ones render from engine output.
  2. Placeholder prompts, empty picture placeholders and hidden nodes follow the RR-SMA rules.
  3. Tagged output and vision marks treat diagrams and nodes as units.

#### T18.23.01 — Scene builder for drawing shapes

- Status: todo
- Estimate: M
- Depends on: none
- Spec: RR-SMA-001, RR-SMA-002, RR-SMA-004, RR-SMA-005, RR-SMA-006, RR-SMA-011, RR-SMA-017
- Files: src/PowerSharp.Rendering/Scene/SmartArtSceneBuilder.cs
- Done when: A frame renders its drawing shapes through the [24] shape pipeline inside one group (frame transform, no clip), text in text transforms, style references against the hosting theme and color map.
- Tests: tests/PowerSharp.Rendering.Tests/Scene/SmartArtSceneTests.cs (display-list snapshots for list, cycle and organization-chart corpus files; engine call counter stays 0).

#### T18.23.02 — Engine path and fallbacks

- Status: todo
- Estimate: S
- Depends on: T18.23.01
- Spec: RR-SMA-003, RR-SMA-016
- Files: src/PowerSharp.Rendering/Scene/SmartArtSceneBuilder.cs
- Done when: Stale or absent drawings render from engine output; engine failures fall back to the stale drawing (PS1805) or nothing; frames with unreadable data models but readable drawings render the drawing.
- Tests: tests/PowerSharp.Rendering.Tests/Scene/SmartArtFallbackTests.cs.

#### T18.23.03 — Background, outline, placeholders and hidden content

- Status: todo
- Estimate: S
- Depends on: T18.23.01
- Spec: RR-SMA-007, RR-SMA-008, RR-SMA-009, RR-SMA-010, RR-SMA-012
- Files: src/PowerSharp.Rendering/Scene/SmartArtSceneBuilder.cs, src/PowerSharp.Rendering/RenderOptions.SmartArt.cs
- Done when: Background and whole-diagram outline draw in the specified order; prompts are hidden unless `ShowPlaceholderPrompts`; empty picture placeholders draw fill and line only; `hideGeom` shapes draw text only; hidden nodes draw nothing.
- Tests: tests/PowerSharp.Rendering.Tests/Scene/SmartArtDecorationTests.cs.

#### T18.23.04 — Structure tags and vision marks

- Status: todo
- Estimate: S
- Depends on: T18.23.01, S38.05
- Spec: RR-SMA-013, RR-SMA-015
- Files: src/PowerSharp.Rendering/Scene/SmartArtSceneBuilder.cs, src/PowerSharp.Rendering/Agent/Vision/SmartArtMarks.cs
- Done when: Non-decorative frames emit a `Figure` tag with alt text and node text in pre-order; decorative frames emit artifacts; vision renders can mark nodes with `…/node:<key>` refs using union bounds.
- Tests: tests/PowerSharp.Rendering.Tests/Scene/SmartArtTaggingTests.cs and tests/PowerSharp.Rendering.Tests/Agent/SmartArtMarkTests.cs.

#### T18.23.05 — 3D quick styles in scenes

- Status: todo
- Estimate: S
- Depends on: T18.23.01, S24.04
- Spec: RR-SMA-014
- Files: src/PowerSharp.Rendering/Scene/SmartArtSceneBuilder.cs
- Done when: Diagrams with 3D quick styles render through the shared 3D path with one coherent scene per diagram.
- Tests: tests/PowerSharp.Rendering.Tests/Scene/SmartArt3DTests.cs (Polished and Birds Eye Scene snapshots).

### S18.24 — AI surface: DeckView fields and node refs

- Status: todo
- Milestone: M4
- Priority: P0
- Depends on: S18.09, S18.10, S38.01, S38.02
- Spec: FR-SMA-300..306, FR-SMA-240, FR-SMA-242, FR-AIX-001, FR-AIX-010
- Story: As an AI agent, I want diagrams described as node trees with stable refs, so that I can read and target SmartArt content precisely.
- Acceptance criteria:
  1. `DeckView` shows SmartArt fields at all five detail levels with a ref on every node.
  2. Node refs resolve and survive edits, saves and reloads.
  3. Document text appears only in data fields.

#### T18.24.01 — Node ref steps

- Status: in-progress (claude, 2026-12-22)
- Estimate: M
- Depends on: none
- Spec: FR-SMA-305, FR-SMA-306
- Files: src/PowerSharp/Agent/Refs/SmartArtRefResolver.cs
- Done when: `ElementRef` parses, formats and resolves `node:<key>` under SmartArt frames, followed by text steps and ranges; resolution errors name the nearest existing ancestor.
- Tests: tests/PowerSharp.Tests/Agent/Refs/SmartArtRefTests.cs (round-trip, text steps, ref valid after move, promote, layout change and reload).

#### T18.24.02 — DeckView content and layout levels

- Status: in-progress (claude, 2026-12-22)
- Estimate: M
- Depends on: T18.24.01
- Spec: FR-SMA-300, FR-SMA-301
- Files: src/PowerSharp/Agent/View/SmartArtViewBuilder.cs, src/PowerSharp/Agent/View/Contracts/SmartArtView.cs
- Done when: `Content` emits layout member, node trees (ref, id, text, level, isAssistant, children) without hidden nodes; `Layout` adds category, reversal, capacity metadata and node bounds when available.
- Tests: tests/PowerSharp.Tests/Agent/View/SmartArtViewTests.cs (snapshots for list, hierarchy and hidden-node fixtures).

#### T18.24.03 — DeckView style and full levels

- Status: in-progress (claude, 2026-12-22)
- Estimate: S
- Depends on: T18.24.02
- Spec: FR-SMA-300, FR-SMA-301
- Files: src/PowerSharp/Agent/View/SmartArtViewBuilder.cs
- Done when: `Style` adds color style, quick style, overrides and fitted sizes; `Full` adds hidden flags, model IDs, drawing state, custom-definition flags, layout identifier and transition texts.
- Tests: tests/PowerSharp.Tests/Agent/View/SmartArtViewTests.cs (Style and Full snapshots).

#### T18.24.04 — Budgeting and untrusted content

- Status: in-progress (claude, 2026-12-22)
- Estimate: S
- Depends on: T18.24.02
- Spec: FR-SMA-301, FR-SMA-303
- Files: src/PowerSharp/Agent/View/SmartArtViewBuilder.cs
- Done when: Node trees truncate at node boundaries under `MaxTokens` with `truncated` markers; node text and custom layout titles appear only in `text` and `name` fields with [38] escaping.
- Tests: tests/PowerSharp.Tests/Agent/View/SmartArtViewBudgetTests.cs and the [38] prompt-injection set extended with SmartArt node text and a hostile layout title.

#### T18.24.05 — Text scopes and retrieval chunks

- Status: in-progress (claude, 2026-12-22)
- Estimate: S
- Depends on: T18.24.02
- Spec: FR-SMA-240, FR-SMA-242, FR-SMA-304
- Files: src/PowerSharp/Text/Search/SmartArtTextScope.cs, src/PowerSharp/Agent/Chunking/SmartArtChunkText.cs
- Done when: Text search, replace and extraction visit node text in pre-order (indented lines, hidden nodes skipped unless asked), and retrieval chunks include one indented line per visible node.
- Tests: tests/PowerSharp.Tests/SmartArt/TextScopeTests.cs and tests/PowerSharp.Tests/Agent/Chunking/SmartArtChunkTests.cs.

### S18.25 — AI surface: operations

- Status: todo
- Milestone: M4
- Priority: P1
- Depends on: S18.09, S18.11, S18.17, S18.22, S38.03
- Spec: FR-SMA-310..322, FR-AIX-030, TR-AIX-002, TR-SMA-013
- Story: As an AI agent, I want operations for every SmartArt capability, so that I can create and edit diagrams through validated, reversible batches.
- Acceptance criteria:
  1. All 18 operations have schemas, validators and appliers in the shared engine.
  2. Each error code is produced by a test with the documented hint.
  3. Dry run and rollback leave model IDs, keys and parts exactly as before.

#### T18.25.01 — Operation contracts and error catalog

- Status: in-progress (claude, 2026-12-22)
- Estimate: M
- Depends on: none
- Spec: FR-SMA-310, FR-SMA-320
- Files: src/PowerSharp/Agent/Operations/SmartArt/SmartArtOperationContracts.cs, src/PowerSharp/Agent/Operations/SmartArt/SmartArtJsonContext.cs, src/PowerSharp/Agent/Operations/SmartArt/SmartArtErrors.cs
- Done when: Source-generated JSON contracts and schemas exist for the 18 operations and `NodeSpec`; PSA1801 to PSA1815 are defined with messages, expected and found values and hints.
- Tests: tests/PowerSharp.Tests/Agent/Operations/SmartArt/SmartArtSchemaTests.cs (schema export snapshot, every error code constructible).

#### T18.25.02 — addSmartArt and setSmartArtNodes

- Status: in-progress (claude, 2026-12-22)
- Estimate: M
- Depends on: T18.25.01
- Spec: FR-SMA-311, FR-SMA-312
- Files: src/PowerSharp/Agent/Operations/SmartArt/AddSmartArtOperation.cs, src/PowerSharp/Agent/Operations/SmartArt/SetSmartArtNodesOperation.cs
- Done when: Both operations validate layout, styles, bounds and node trees (500 nodes, 10 levels, 4,000 characters, top-level assistants, duplicate ids) and apply through `AddSmartArt` and `SetNodes`, returning refs in pre-order.
- Tests: tests/PowerSharp.Tests/Agent/Operations/SmartArt/AddSmartArtOperationTests.cs and SetSmartArtNodesOperationTests.cs (valid apply, each error, dry run, rollback).

#### T18.25.03 — Diagram-level operations

- Status: in-progress (claude, 2026-12-22)
- Estimate: S
- Depends on: T18.25.01
- Spec: FR-SMA-313
- Files: src/PowerSharp/Agent/Operations/SmartArt/SetSmartArtStyleOperation.cs, src/PowerSharp/Agent/Operations/SmartArt/SetSmartArtLayoutOperation.cs, src/PowerSharp/Agent/Operations/SmartArt/SetSmartArtReversedOperation.cs, src/PowerSharp/Agent/Operations/SmartArt/SetSmartArtBackgroundOperation.cs
- Done when: The four operations wrap their typed methods; `setSmartArtLayout` reports nodes made hidden as result warnings.
- Tests: tests/PowerSharp.Tests/Agent/Operations/SmartArt/DiagramOperationTests.cs.

#### T18.25.04 — Node structure operations

- Status: in-progress (claude, 2026-12-22)
- Estimate: M
- Depends on: T18.25.01
- Spec: FR-SMA-314
- Files: src/PowerSharp/Agent/Operations/SmartArt/AddSmartArtNodeOperation.cs, src/PowerSharp/Agent/Operations/SmartArt/DeleteSmartArtNodeOperation.cs, src/PowerSharp/Agent/Operations/SmartArt/MoveSmartArtNodeOperation.cs, src/PowerSharp/Agent/Operations/SmartArt/PromoteDemoteOperations.cs, src/PowerSharp/Agent/Operations/SmartArt/SetSmartArtNodeAssistantOperation.cs
- Done when: Add, delete (both modes), move, promote, demote and assistant operations wrap the typed node methods with PSA1802, PSA1805 to PSA1809 validation and a result warning when an added node exceeds `chMax`.
- Tests: tests/PowerSharp.Tests/Agent/Operations/SmartArt/NodeStructureOperationTests.cs.

#### T18.25.05 — Node text, format and picture operations

- Status: in-progress (claude, 2026-12-22)
- Estimate: M
- Depends on: T18.25.01
- Spec: FR-SMA-315, FR-SMA-316, FR-SMA-317
- Files: src/PowerSharp/Agent/Operations/SmartArt/SetSmartArtNodeTextOperation.cs, src/PowerSharp/Agent/Operations/SmartArt/SetSmartArtNodeFormatOperation.cs, src/PowerSharp/Agent/Operations/SmartArt/SetSmartArtNodePictureOperation.cs
- Done when: Text honours `expectText`; format applies `reset` then fill, line, effects, geometry and placement to the selected shapes (PSA1812, PSA1814); picture accepts the [38] image sources and rejects nodes without picture shapes (PSA1815); generic text operations on node text refs work.
- Tests: tests/PowerSharp.Tests/Agent/Operations/SmartArt/NodeContentOperationTests.cs.

#### T18.25.06 — Branch, conversion and refresh operations

- Status: in-progress (claude, 2026-12-22)
- Estimate: S
- Depends on: T18.25.01
- Spec: FR-SMA-318, FR-SMA-319
- Files: src/PowerSharp/Agent/Operations/SmartArt/SetOrgChartBranchOperation.cs, src/PowerSharp/Agent/Operations/SmartArt/ConvertSmartArtToShapesOperation.cs, src/PowerSharp/Agent/Operations/SmartArt/RefreshSmartArtDrawingOperation.cs
- Done when: `setOrgChartBranch` rejects layouts that ignore `hierBranch` (PSA1810); conversion and refresh use the layout service when present and fail with PSA1811 when it is needed and missing.
- Tests: tests/PowerSharp.Tests/Agent/Operations/SmartArt/BranchConvertOperationTests.cs (with and without the rendering package).

#### T18.25.07 — Results, dry run and rollback

- Status: in-progress (claude, 2026-12-22)
- Estimate: S
- Depends on: T18.25.02, T18.25.04, T18.25.05
- Spec: FR-SMA-321, FR-SMA-322, TR-SMA-013
- Files: src/PowerSharp/Agent/Operations/SmartArt/SmartArtChangeReporter.cs
- Done when: Results list created, changed and deleted node refs and hidden-node warnings; dry runs leave the deck version and parts unchanged; rolled-back batches restore model IDs, keys and part bytes.
- Tests: tests/PowerSharp.Tests/Agent/Operations/SmartArt/SmartArtTransactionTests.cs (mixed batch with a failing last operation).

### S18.26 — AI surface: lint rules

- Status: todo
- Milestone: M4
- Priority: P1
- Depends on: S18.10, S18.21, S18.24, S38.04
- Spec: FR-SMA-330..334, TR-AIX-004, TR-SMA-014
- Story: As an AI agent, I want SmartArt-specific findings with ready fixes, so that I can repair crowded, hidden or unreadable diagrams.
- Acceptance criteria:
  1. PSL1801 to PSL1810 fire on their positive fixtures and not on negative ones.
  2. Applying each finding's suggested operations clears or reduces it.

#### T18.26.01 — Capacity, hidden and empty node rules

- Status: in-progress (claude, 2026-12-22)
- Estimate: S
- Depends on: none
- Spec: FR-SMA-330
- Files: src/PowerSharp/Agent/Lint/SmartArt/SmartArtStructureRules.cs
- Done when: PSL1801 (more top-level nodes than `recommendedMaxNodes`, default 8), PSL1802 (hidden nodes with keys) and PSL1803 (empty node text) run in the core package with thresholds in `LintOptions`.
- Tests: tests/PowerSharp.Tests/Agent/Lint/SmartArt/StructureRuleTests.cs (positive and negative fixture per rule).

#### T18.26.02 — Assistant, wording, staleness, override and branch rules

- Status: in-progress (claude, 2026-12-22)
- Estimate: M
- Depends on: none
- Spec: FR-SMA-330
- Files: src/PowerSharp/Agent/Lint/SmartArt/SmartArtContentRules.cs
- Done when: PSL1806, PSL1807 (default 15 words), PSL1808, PSL1809 (overrides on more than half of the nodes) and PSL1810 run in the core package with configurable thresholds.
- Tests: tests/PowerSharp.Tests/Agent/Lint/SmartArt/ContentRuleTests.cs.

#### T18.26.03 — Fit rules in the rendering package

- Status: in-progress (claude, 2026-12-22)
- Estimate: S
- Depends on: none
- Spec: FR-SMA-330, FR-SMA-332
- Files: src/PowerSharp.Rendering/Agent/Lint/SmartArt/SmartArtFitRules.cs
- Done when: PSL1804 (fitted size below 10 pt by default) and PSL1805 (overflow at the rule floor, in points) read the engine's fit reports, the same ones rendering uses.
- Tests: tests/PowerSharp.Rendering.Tests/Agent/Lint/SmartArt/FitRuleTests.cs.

#### T18.26.04 — Suggested operations

- Status: in-progress (claude, 2026-12-22)
- Estimate: M
- Depends on: T18.26.01, T18.26.02, T18.26.03
- Spec: FR-SMA-331
- Files: src/PowerSharp/Agent/Lint/SmartArt/SmartArtFixSuggestions.cs
- Done when: Findings carry the suggested operations of spec section 12.4 (layout alternatives chosen from identity-table metadata), and applying them in a test clears or reduces each finding.
- Tests: tests/PowerSharp.Tests/Agent/Lint/SmartArt/SuggestedFixTests.cs (apply suggestions, rerun lint, assert reduction).

#### T18.26.05 — Generic rule integration and catalog entries

- Status: in-progress (claude, 2026-12-22)
- Estimate: S
- Depends on: T18.26.04
- Spec: FR-SMA-333, FR-SMA-334
- Files: src/PowerSharp/Agent/Lint/AltTextRule.SmartArt.cs, src/PowerSharp.Rendering/Agent/Lint/ContrastRule.SmartArt.cs, docs/agents/catalog/smartart.md
- Done when: PSL3810 and PSL3823 evaluate SmartArt frames and output shapes, PSL3824 skips text covered by PSL1804, and every PS18xx, PSA18xx and PSL18xx code has a catalog entry with remediation text.
- Tests: tests/PowerSharp.Rendering.Tests/Agent/Lint/SmartArt/GenericRuleTests.cs and the [38] catalog completeness check.

### S18.27 — Round-trip, conformance and fuzz tests

- Status: todo
- Milestone: M4
- Priority: P0
- Depends on: S18.01, S18.09, S36.03, S36.06
- Spec: TR-SMA-001..004, TR-SMA-007, TR-SMA-012, TR-SMA-016, TR-SMA-017, FR-SMA-243
- Story: As the project owner, I want SmartArt covered by corpus, scenario and fuzz tests, so that round-trip fidelity and robustness are measured, not assumed.
- Acceptance criteria:
  1. The SmartArt corpus holds at least 300 diagrams over 60 layouts with licenses recorded.
  2. Edit scenarios match PowerPoint's structure for the same edits.
  3. Fuzzing runs clean in the nightly budget.

#### T18.27.01 — SmartArt corpus assembly

- Status: todo
- Estimate: M
- Depends on: S36.02
- Spec: TR-SMA-002
- Files: corpus/smartart/manifest.json, corpus/smartart/README.md
- Done when: The corpus contains team-created files for each 1.0 layout at 1, 3, 7 and 12 nodes, every color and quick style on two layouts, edit-scenario pairs, picture layouts with images, licensed third-party decks and generated stress files, each with license and provenance in the manifest.
- Tests: The S36.02 manifest validator passes; T18.01.02 consumes the manifest.

#### T18.27.02 — Invariant property tests

- Status: todo
- Estimate: S
- Depends on: none
- Spec: TR-SMA-001
- Files: tests/PowerSharp.Tests/SmartArt/InvariantPropertyTests.cs
- Done when: Seeded random sequences of every edit kind (1,000 sequences of 50 edits) keep invariants I1 to I9 and survive save and reload.
- Tests: tests/PowerSharp.Tests/SmartArt/InvariantPropertyTests.cs.

#### T18.27.03 — Edit scenarios compared with PowerPoint

- Status: todo
- Estimate: M
- Depends on: T18.27.01
- Spec: TR-SMA-007
- Files: tests/PowerSharp.Conformance/SmartArt/EditScenarioTests.cs, corpus/smartart/scenarios/
- Done when: For each typed edit, the same edit performed by hand in PowerPoint and by PowerSharp yields the same node tree, point types, sibling order and presentation names; differences found are fixed or recorded in the engine notes (including the promote semantics of spec open question 7).
- Tests: tests/PowerSharp.Conformance/SmartArt/EditScenarioTests.cs.

#### T18.27.04 — Clone and import across presentations

- Status: todo
- Estimate: S
- Depends on: none
- Spec: FR-SMA-243
- Files: tests/PowerSharp.Tests/SmartArt/CloneTests.cs, src/PowerSharp/SmartArt/SmartArtImporter.cs
- Done when: Cloning a frame within and between presentations copies all parts and images, remaps relationships, keeps model IDs and keys, and marks the drawing stale only when target theme fonts differ.
- Tests: tests/PowerSharp.Tests/SmartArt/CloneTests.cs.

#### T18.27.05 — Fuzz harnesses

- Status: todo
- Estimate: M
- Depends on: none
- Spec: TR-SMA-012
- Files: fuzz/SmartArt/DataModelFuzzTarget.cs, fuzz/SmartArt/DefinitionFuzzTarget.cs, fuzz/SmartArt/DrawingFuzzTarget.cs, fuzz/SmartArt/EngineFuzzTarget.cs, fuzz/SmartArt/seeds/
- Done when: Four targets in the S36.06 harness mutate data, definition and drawing parts and run load, build and layout under the SmartArt limits with no crash, hang or unbounded allocation in the nightly budget.
- Tests: The fuzz targets themselves; crashes become regression fixtures in tests/PowerSharp.Tests/SmartArt/FuzzRegressionTests.cs.

#### T18.27.06 — Saving without a layout service, checked in PowerPoint

- Status: todo
- Estimate: S
- Depends on: T18.01.05
- Spec: TR-SMA-017
- Files: tests/PowerSharp.Conformance/SmartArt/NoServiceSaveTests.cs
- Done when: For each P0 layout, an edited diagram saved without the rendering package reports PS1806, omits the drawing, and opens in PowerPoint with the diagram laid out (nightly PowerPoint runner); failures feed spec open question 4.
- Tests: tests/PowerSharp.Conformance/SmartArt/NoServiceSaveTests.cs.

### S18.28 — Visual regression and layout oracle runs

- Status: todo
- Milestone: M4
- Priority: P1
- Depends on: S18.12, S18.13, S18.14, S18.23, S36.04
- Spec: TR-SMA-005, TR-SMA-006, TR-SMA-018, FR-SMA-186
- Story: As the project owner, I want SmartArt rendering measured against PowerPoint, so that fidelity regressions are caught nightly.
- Acceptance criteria:
  1. The SmartArt visual set meets median SSIM 0.97 and p05 0.93.
  2. The oracle passes for every P0 and P1 layout file.

#### T18.28.01 — SmartArt visual set and reference renders

- Status: todo
- Estimate: M
- Depends on: none
- Spec: TR-SMA-006
- Files: tests/PowerSharp.Visual/SmartArt/SmartArtVisualTests.cs, corpus/smartart/visual/
- Done when: The visual set (fresh-drawing and engine paths for every 1.0 layout) has PowerPoint reference renders from the S36.04 pipeline and is compared nightly at median SSIM ≥ 0.97, p05 ≥ 0.93 and fill ΔE2000 ≤ 2.
- Tests: tests/PowerSharp.Visual/SmartArt/SmartArtVisualTests.cs.

#### T18.28.02 — Nightly oracle runs

- Status: todo
- Estimate: S
- Depends on: none
- Spec: TR-SMA-005, FR-SMA-186
- Files: tests/PowerSharp.Rendering.Tests/SmartArt/Oracle/SubsetOracleTests.cs, .github/workflows/nightly.yml
- Done when: The nightly workflow runs the layout oracle over every P0 and P1 corpus file and publishes per-shape reports for failures.
- Tests: tests/PowerSharp.Rendering.Tests/SmartArt/Oracle/SubsetOracleTests.cs.

#### T18.28.03 — Convert-to-shapes visual equivalence

- Status: todo
- Estimate: S
- Depends on: none
- Spec: TR-SMA-018
- Files: tests/PowerSharp.Visual/SmartArt/ConvertToShapesVisualTests.cs
- Done when: Each 1.0 layout converted to shapes renders with SSIM ≥ 0.99 against its SmartArt render.
- Tests: tests/PowerSharp.Visual/SmartArt/ConvertToShapesVisualTests.cs.

#### T18.28.04 — Color and quick-style visual matrix

- Status: todo
- Estimate: S
- Depends on: T18.28.01
- Spec: TR-SMA-006
- Files: tests/PowerSharp.Visual/SmartArt/StyleMatrixVisualTests.cs, corpus/smartart/visual/styles/
- Done when: All 38 color styles and 14 quick styles on Basic Block List and Organization Chart meet the TR-SMA-006 thresholds against PowerPoint renders.
- Tests: tests/PowerSharp.Visual/SmartArt/StyleMatrixVisualTests.cs.

### S18.29 — Performance

- Status: todo
- Milestone: M7
- Priority: P1
- Depends on: S18.22, S18.23, S35.02, S35.09
- Spec: NFR-SMA-001..008, TR-SMA-019
- Story: As a server developer, I want SmartArt loading, layout and rendering within fixed budgets, so that decks with many diagrams convert quickly.
- Acceptance criteria:
  1. NFR-SMA-001 to NFR-SMA-005 and NFR-SMA-007 are measured in the benchmark suite and met.
  2. Parallel layouts are safe and the code is AOT-clean.

#### T18.29.01 — Load, build and layout benchmarks

- Status: todo
- Estimate: M
- Depends on: none
- Spec: NFR-SMA-001, NFR-SMA-002, NFR-SMA-003, TR-SMA-019
- Files: benchmarks/PowerSharp.Benchmarks/SmartArt/LoadBenchmarks.cs, benchmarks/PowerSharp.Benchmarks/SmartArt/BuildBenchmarks.cs, benchmarks/PowerSharp.Benchmarks/SmartArt/LayoutBenchmarks.cs
- Done when: Benchmarks cover a 50-node load, a 100-node build and 50-node and 500-node layouts, report time and allocations, and meet the NFR budgets on the reference runner.
- Tests: The benchmarks; results stored by the [35] trend job.

#### T18.29.02 — Rendering overhead of fresh drawings

- Status: todo
- Estimate: S
- Depends on: T18.29.01
- Spec: NFR-SMA-004
- Files: benchmarks/PowerSharp.Benchmarks/SmartArt/RenderBenchmarks.cs
- Done when: Rendering a slide with fresh diagrams costs at most 10% more than the same shapes as auto shapes, and an engine-call counter stays at zero.
- Tests: The benchmark plus tests/PowerSharp.Rendering.Tests/SmartArt/FreshDrawingNoLayoutTests.cs.

#### T18.29.03 — Library memory and resource size

- Status: todo
- Estimate: S
- Depends on: none
- Spec: NFR-SMA-005
- Files: benchmarks/PowerSharp.Benchmarks/SmartArt/LibraryBenchmarks.cs, src/PowerSharp/PowerSharp.csproj
- Done when: First-use parse stays under 1 ms per definition, all definitions together stay under 8 MB managed memory, and compressed embedded resources stay under 1.5 MB.
- Tests: The benchmark and a size check in tests/PowerSharp.Tests/SmartArt/Library/ResourceSizeTests.cs.

#### T18.29.04 — Parallel safety and allocation profile

- Status: todo
- Estimate: M
- Depends on: T18.29.01
- Spec: NFR-SMA-006, NFR-SMA-007
- Files: tests/PowerSharp.Rendering.Tests/SmartArt/ParallelLayoutTests.cs, src/PowerSharp.Rendering/SmartArt/Constraints/ValueStore.cs
- Done when: Eight threads laying out different diagrams of one unmodified presentation produce results identical to sequential runs, and the relayout loop allocates nothing after its first iteration (pooled buffers).
- Tests: tests/PowerSharp.Rendering.Tests/SmartArt/ParallelLayoutTests.cs and an allocation assertion in the layout benchmark.

#### T18.29.05 — AOT and trim verification

- Status: todo
- Estimate: XS
- Depends on: none
- Spec: NFR-SMA-008
- Files: tests/PowerSharp.Aot.Smoke/SmartArtSmoke.cs
- Done when: The AOT smoke app creates a diagram, lays it out, renders it and saves it with zero trim or AOT warnings.
- Tests: The AOT smoke job on Tier 1 RIDs.

### S18.30 — Documentation and samples

- Status: todo
- Milestone: M4
- Priority: P1
- Depends on: S18.22, S18.25
- Spec: IR-ARC-003, FR-AIX-092, FR-SMA-101, SR-SMA-009, TR-SMA-020
- Story: As a new user, I want guides, samples and agent documentation for SmartArt, so that I can build diagrams from code or through an agent quickly.
- Acceptance criteria:
  1. The guide and samples cover creation, editing, styling, saving without rendering and conversion.
  2. Agent documentation lists every SmartArt operation with an example batch.

#### T18.30.01 — SmartArt guide

- Status: todo
- Estimate: S
- Depends on: none
- Spec: IR-ARC-003
- Files: docs/user/smartart.md
- Done when: The guide explains the diagram and node model, layouts and styles, per-node formatting, drawing freshness and what is saved without `PowerSharp.Rendering`, convert-to-shapes and the limits.
- Tests: Documentation build link check; code snippets compiled by the docs snippet test.

#### T18.30.02 — Samples

- Status: todo
- Estimate: M
- Depends on: none
- Spec: IR-ARC-003
- Files: samples/SmartArt/CreateOrgChart/Program.cs, samples/SmartArt/ProcessFromData/Program.cs, samples/SmartArt/RestyleDiagrams/Program.cs, samples/SmartArt/ConvertToShapes/Program.cs
- Done when: Four runnable samples build, run in CI and write output files that open in PowerPoint without repair.
- Tests: CI sample job; outputs added to the T18.01.05 PowerPoint-open check.

#### T18.30.03 — Agent documentation

- Status: todo
- Estimate: S
- Depends on: none
- Spec: FR-AIX-092
- Files: docs/agents/smartart.md, docs/llms-full.txt
- Done when: The agent page shows DeckView SmartArt fields, node refs and one example batch per operation with expected results and error recovery, and the generated `llms-full.txt` section lists the operations from their schemas.
- Tests: Example batches executed by tests/PowerSharp.Tests/Agent/Docs/SmartArtDocExamplesTests.cs.

#### T18.30.04 — Library catalog page

- Status: todo
- Estimate: S
- Depends on: none
- Spec: FR-SMA-101
- Files: docs/smartart/library.md, tools/SmartArtIdentity/CatalogPage.cs
- Done when: A page generated from `layouts.json` lists every layout, color style and quick style with category, priority, availability and a thumbnail rendered by PowerSharp.
- Tests: A test regenerates the page and fails when the committed copy is stale.

#### T18.30.05 — Epic exit review

- Status: todo
- Estimate: XS
- Depends on: T18.30.01, T18.30.02, T18.30.03, T18.30.04, T18.30.06
- Spec: TR-SMA-020
- Files: docs/backlog/E18-smartart.md, docs/smartart/engine-notes.md
- Done when: The E18 exit criteria are checked with links to the test runs, open questions of spec chapter 18 are resolved or moved to later epics, and the chapter status is updated.
- Tests: Manual review by the owner recorded in docs/decisions.md.

#### T18.30.06 — Record the standard revisions used

- Status: todo
- Estimate: XS
- Depends on: T00.04.01
- Spec: SR-SMA-009
- Files: docs/standards/README.md
- Done when: The standards index lists the [MS-ODRAWXML] and [MS-OI29500] revisions (number and date) and ECMA-376-1:2016 as used by chapter 18, in the format FR-GEN-005 defines, and the chapter's normative references match.
- Tests: The T00.04.02 citation check passes for chapter 18.

### S18.31 — Enhancement: layout recommendation and outline conversion

- Status: todo
- Milestone: M6
- Priority: P1
- Depends on: S18.09, S18.11, S18.14, S18.25
- Spec: FR-SMA-260..262, FR-SMA-265..268, TR-SMA-021
- Story: As an AI agent or document generator, I want SmartArt built from outline text with a layout chosen from the shape of the content, and diagrams turned back into bullets, so that content moves between text and diagrams without hand-picking layouts.
- Acceptance criteria:
  1. The recommender returns deterministic rankings with reasons and passes the reviewed 40-tree fixture set.
  2. Text shapes convert to SmartArt and back with text, formatting and hyperlinks kept.
  3. Agents can use `layout: "auto"`, `outline` and both conversion operations.

#### T18.31.01 — Recommendation metadata

- Status: todo
- Estimate: M
- Depends on: none
- Spec: FR-SMA-260
- Files: src/PowerSharp/SmartArt/Library/layouts.json, tools/SmartArtIdentity/MeasureTextCapacity.cs
- Done when: Every available layout has `textCapacity` measured with the engine at its default frame size, plus `primaryClass` and `supportedClasses`, recorded by a repeatable tool run.
- Tests: tests/PowerSharp.Tests/SmartArt/Library/IdentityTableTests.cs asserts the fields for every available layout; rerunning the tool leaves the table unchanged.

#### T18.31.02 — Layout recommender

- Status: todo
- Estimate: M
- Depends on: T18.31.01
- Spec: FR-SMA-260, FR-SMA-261
- Files: src/PowerSharp/SmartArt/Library/LayoutRecommender.cs, src/PowerSharp/SmartArt/Library/LayoutRecommendation.cs
- Done when: `RecommendLayouts` implements spec section 6.13 (filters, score components, ties, reasons, hidden-node fallback) with identical output for identical input.
- Tests: tests/PowerSharp.Tests/SmartArt/Library/LayoutRecommenderTests.cs (each score component, exclusions, `AllowHiddenNodes`, tie order, reason text).

#### T18.31.03 — Recommendation fixture set

- Status: todo
- Estimate: S
- Depends on: T18.31.02
- Spec: TR-SMA-021
- Files: tests/PowerSharp.Tests/SmartArt/Library/RecommendationFixtures.json, tests/PowerSharp.Tests/SmartArt/Library/RecommendationRegressionTests.cs
- Done when: At least 40 team-reviewed node trees (flat, two-level, deep, assistants, pictures, long text) record their expected top-three layouts, and the regression test compares rankings.
- Tests: tests/PowerSharp.Tests/SmartArt/Library/RecommendationRegressionTests.cs.

#### T18.31.04 — Automatic layout in creation and layout change

- Status: todo
- Estimate: S
- Depends on: T18.31.02
- Spec: FR-SMA-262
- Files: src/PowerSharp/SmartArt/SmartArtShapeCollectionExtensions.cs, src/PowerSharp/SmartArt/SmartArtDiagram.Styles.cs
- Done when: An `AddSmartArt` overload taking nodes and `LayoutRecommendationOptions` and `SetLayoutAutomatically` apply the top recommendation and return it with reasons.
- Tests: tests/PowerSharp.Tests/SmartArt/AutoLayoutTests.cs.

#### T18.31.05 — Outline parser

- Status: todo
- Estimate: S
- Depends on: none
- Spec: FR-SMA-265
- Files: src/PowerSharp/SmartArt/OutlineParser.cs, src/PowerSharp/SmartArt/SmartArtNodeSpec.cs
- Done when: `ParseOutline` follows spec section 6.14 (indentation unit, tabs, markers, blank lines) and rejects inconsistent indentation with the line number.
- Tests: tests/PowerSharp.Tests/SmartArt/OutlineParserTests.cs (every marker form, mixed tabs and spaces, error line numbers).

#### T18.31.06 — Convert text shapes to SmartArt

- Status: todo
- Estimate: M
- Depends on: T18.31.04
- Spec: FR-SMA-266
- Files: src/PowerSharp/SmartArt/TextToSmartArtConverter.cs
- Done when: `ConvertTextToSmartArt` replaces a text shape with a frame of the same bounds, z-position, name and alt text, mapping paragraph levels to nodes with runs, formatting and hyperlinks, using the recommender when no layout is given.
- Tests: tests/PowerSharp.Tests/SmartArt/TextToSmartArtTests.cs (levels with gaps, hyperlinks, empty paragraphs, saved file opens in the round-trip harness).

#### T18.31.07 — Convert SmartArt to bulleted text

- Status: todo
- Estimate: S
- Depends on: none
- Spec: FR-SMA-267
- Files: src/PowerSharp/SmartArt/SmartArtToTextConverter.cs, src/PowerSharp/SmartArt/ConvertToTextOptions.cs
- Done when: `ConvertToText` replaces a frame with a bulleted text box of the same bounds and identity, one paragraph per visible node at level − 1, formatting kept and hidden nodes included only on request.
- Tests: tests/PowerSharp.Tests/SmartArt/SmartArtToTextTests.cs (hierarchy depth, hidden nodes, text-to-SmartArt-to-text round-trip keeps text).

#### T18.31.08 — Operations for automatic layout, outlines and conversions

- Status: todo
- Estimate: M
- Depends on: T18.31.04, T18.31.05, T18.31.06, T18.31.07
- Spec: FR-SMA-262, FR-SMA-268
- Files: src/PowerSharp/Agent/Operations/SmartArt/AddSmartArtOperation.cs, src/PowerSharp/Agent/Operations/SmartArt/SetSmartArtLayoutOperation.cs, src/PowerSharp/Agent/Operations/SmartArt/ConvertTextToSmartArtOperation.cs, src/PowerSharp/Agent/Operations/SmartArt/ConvertSmartArtToTextOperation.cs, src/PowerSharp/Agent/Operations/SmartArt/SmartArtErrors.cs
- Done when: `layout: "auto"` and `outline` work in `addSmartArt`, `setSmartArtNodes` and `setSmartArtLayout` (results carry the choice, reasons and two alternatives); `convertTextToSmartArt` and `convertSmartArtToText` exist with schemas; PSA1816 and PSA1817 are produced as specified.
- Tests: tests/PowerSharp.Tests/Agent/Operations/SmartArt/EnhancementOperationTests.cs (valid apply, each error, dry run, rollback).

### S18.32 — Enhancement: accessible summaries and explainable layout trace

- Status: todo
- Milestone: M6
- Priority: P1
- Depends on: S18.10, S18.21, S18.23, S18.24, S18.26
- Spec: FR-SMA-270..273, FR-SMA-280..283, TR-SMA-022
- Story: As an accessibility-minded author or an AI agent, I want diagrams summarized for assistive technology and the layout engine's decisions explained, so that SmartArt is accessible by default and agents can see why nodes are hidden or text shrinks.
- Acceptance criteria:
  1. Every diagram yields a deterministic alt-text candidate and reading-order text; untitled diagrams get a PSL3810 fix suggestion with it.
  2. Structured-list tagging passes PDF/UA validation.
  3. Traces explain constraints, rules, font fitting and hidden nodes, and cost nothing when not requested.

#### T18.32.01 — Accessible summary API and templates

- Status: todo
- Estimate: M
- Depends on: none
- Spec: FR-SMA-270, FR-SMA-271
- Files: src/PowerSharp/SmartArt/Accessibility/SmartArtAccessibleSummary.cs, src/PowerSharp/SmartArt/Accessibility/SummaryTemplates.cs
- Done when: `GetAccessibleSummary` returns the alt-text candidate and reading-order text of spec section 6.15 from replaceable per-category templates, excluding hidden nodes and cutting at word boundaries.
- Tests: tests/PowerSharp.Tests/SmartArt/Accessibility/SummaryTests.cs (one snapshot per category, length limit, caller templates).

#### T18.32.02 — Summary in DeckView and alt-text suggestions

- Status: todo
- Estimate: S
- Depends on: T18.32.01
- Spec: FR-SMA-273
- Files: src/PowerSharp/Agent/View/SmartArtViewBuilder.cs, src/PowerSharp/Agent/Lint/AltTextRule.SmartArt.cs
- Done when: `smartArt.summary` appears at `Content` level, and PSL3810 findings on SmartArt frames without alt text suggest `setAltText` with the candidate.
- Tests: tests/PowerSharp.Tests/Agent/View/SmartArtViewTests.cs summary snapshot and tests/PowerSharp.Tests/Agent/Lint/SmartArt/AltTextSuggestionTests.cs (apply suggestion clears PSL3810).

#### T18.32.03 — Structured-list tagging

- Status: todo
- Estimate: M
- Depends on: T18.32.01
- Spec: FR-SMA-272, TR-SMA-022
- Files: src/PowerSharp.Rendering/Scene/SmartArtSceneBuilder.cs, src/PowerSharp.Rendering/RenderOptions.SmartArt.cs
- Done when: `SmartArtTagging.StructuredList` tags diagrams as nested `L`, `LI` and `LBody` with the alt text as caption in reading order; the default stays `Figure`.
- Tests: tests/PowerSharp.Rendering.Tests/Scene/SmartArtStructuredTaggingTests.cs (structure-tag snapshot) and a veraPDF check of an exported sample in the PDF/UA conformance job.

#### T18.32.04 — Hidden-node reasons in the builder

- Status: todo
- Estimate: S
- Depends on: none
- Spec: FR-SMA-281
- Files: src/PowerSharp/SmartArt/Presentation/PresentationTreeBuilder.cs, src/PowerSharp/SmartArt/Presentation/HiddenNodeExplanation.cs
- Done when: Each hidden node carries `DepthNotShown`, `TypeFiltered`, `CountLimited` or `ConditionExcluded` with the excluding element path, computed in the core package.
- Tests: tests/PowerSharp.Tests/SmartArt/Presentation/HiddenReasonTests.cs (one synthetic definition per reason).

#### T18.32.05 — Engine layout trace

- Status: todo
- Estimate: M
- Depends on: none
- Spec: FR-SMA-280, FR-SMA-283
- Files: src/PowerSharp.Rendering/SmartArt/Tracing/LayoutTraceRecorder.cs, src/PowerSharp.Rendering/SmartArt/SmartArtLayoutEngine.cs
- Done when: With `Trace` set, the engine records constraint, rule, font-fit, frame-fit and fallback entries with element paths and values; without it, no trace objects are allocated and the layout benchmark is unchanged.
- Tests: tests/PowerSharp.Rendering.Tests/SmartArt/Tracing/LayoutTraceTests.cs (snapshot for Basic Process with shrunk text, determinism, zero allocations when off).

#### T18.32.06 — Trace in DeckView and lint reasons

- Status: todo
- Estimate: S
- Depends on: T18.32.04, T18.32.05
- Spec: FR-SMA-282
- Files: src/PowerSharp/Agent/View/SmartArtViewBuilder.cs, src/PowerSharp/Agent/Lint/SmartArt/SmartArtStructureRules.cs, src/PowerSharp.Rendering/Agent/Lint/SmartArt/SmartArtFitRules.cs
- Done when: `Describe` scoped to one frame at `Full` detail includes the budgeted `smartArt.trace` (builder reasons always, engine entries when a layout service is available), and PSL1802, PSL1804 and PSL1805 findings quote the relevant entries.
- Tests: tests/PowerSharp.Tests/Agent/View/SmartArtTraceViewTests.cs and tests/PowerSharp.Rendering.Tests/Agent/Lint/SmartArt/TraceReasonTests.cs.
