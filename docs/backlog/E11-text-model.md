# E11 — Text model

- Status: todo
- Milestones: M1, M2, M6
- Priority: P0
- Spec: [11-text-model.md](../spec/11-text-model.md)
- Depends on: E01, E04, E05, E06, E07, E08, E09, E21, E36, E38
- Goal: Text bodies, paragraphs, runs, fields, bullets and text styles are modelled losslessly, mapped to PPTX in both directions, resolved through PowerPoint's inheritance chain with explanations, editable without losing formatting, searchable, and fully operable by agents through DeckView fields, operations and lint.

## Scope

The document-core text model (`PowerSharp.RichText`, name pending D-006): containers, inline items, body, paragraph and run properties, list styles and the PresentationML text styles; the PPTX mapping of every DrawingML text element and attribute with Transitional and Strict value forms and preservation; effective values with the [MS-OI29500] deviation register; automatic numbering and labels for all 41 schemes; fields with language-specific date-time patterns; hyperlinks in runs; language and proofing tags; formatting-preserving editing, Markdown, normalization, search, replace and highlight; agent text and plain-text projections; the text AI surface; text lint; round-trip, visual, fuzz and performance tests.

Not in this epic: fonts, shaping, line breaking, autofit computation, warp geometry and measurement (E12); drawing text into the display list (E24); fill, line and effect models (E10); hyperlink targets and header/footer settings (E07); table-cell text levels (E13); math content (E19); PPT and ODP text mappings (E22, E23); cross-cutting enhancements such as data binding, XLIFF and pseudo-localization (E40).

## Exit criteria

1. Every P0 and P1 requirement of chapter 11 is implemented and tested on Tier 1 RIDs.
2. The text corpus round-trips with zero semantic XML differences outside documented normalizations, and written text validates against the Transitional and Strict schemas.
3. The inheritance-matrix deck and the numbering fixtures match PowerPoint reference renders, and no P0 row of the deviation register is still "to verify".
4. Every text operation, DeckView text field and lint rule of chapter 11 section 12 is implemented with its tests, and typed APIs mirror operations through the shared engine.
5. Benchmarks meet NFR-TXT-001 to NFR-TXT-007; the text reader passes its fuzzing campaign.

## Stories

### S11.01 — Text body, paragraph and run model

- Status: todo
- Milestone: M1
- Priority: P0
- Depends on: S01.04, S04.01, S04.03, S07.01
- Spec: FR-TXT-001..014, FR-TXT-020..028, FR-TXT-030, FR-TXT-040..049, FR-TXT-060..064, FR-TXT-080..085, FR-TXT-087, FR-TXT-089..092, FR-TXT-110..115, IR-TXT-001..004
- Story: As a document-generation developer, I want typed text bodies, paragraphs, runs and properties with nullable declared values, so that I can build and inspect text without touching XML and without copying inherited values.
- Acceptance criteria:
  1. Every type and member of spec §3.3 exists with the documented ranges, and invalid values throw with the parameter name.
  2. A text body never has zero paragraphs; run text rejects paragraph and line-break characters and XML-invalid characters.
  3. Ownership rules hold: inserting an owned node throws; `Clone()` deep-copies declared values and preserved content.
  4. Every mutation increments `Presentation.Version` once and marks the body layout-dirty.

#### T11.01.01 — Text enumerations and value types

- Status: done
- Estimate: M
- Depends on: none
- Spec: FR-TXT-006, FR-TXT-007, FR-TXT-008, IR-TXT-002
- Files: src/PowerSharp/RichText/TextEnums.cs, src/PowerSharp/RichText/TextValues.cs, src/PowerSharp/RichText/BulletValues.cs, src/PowerSharp/RichText/Autofit.cs, src/PowerSharp/RichText/FieldType.cs
- Done when: `TextAlignment` (7 values), `TextAnchor`, `VerticalTextKind` (7), `TextVerticalOverflow`, `TextHorizontalOverflow`, `TextWrapping`, `FontAlignment`, `TabAlignment`, `TextUnderline` (18), `TextStrike`, `TextCaps`, `AutoNumberScheme` (41), `TextWarpPreset` (41) exist, each with `Unknown` keeping its raw token and a token table for mapping; `TabStop`, `TextSpacing` (percent 0–13200 %, points 0–1584 pt), `TextFont` with `ThemeFontRef` recognition, `FieldType` with its well-known values, and the closed `Bullet`, `BulletColor`, `BulletSize`, `BulletTypeface`, `UnderlineLine`, `UnderlineFill`, `Autofit` hierarchies exist with validation.
- Tests: tests/PowerSharp.Tests/RichText/TextValueTests.cs asserts every token round-trips through the token tables, `Unknown` keeps raw tokens, range validation of `TextSpacing`, `BulletSize` and `AutoNumber.StartAt`, theme-reference detection for the six `+mj-`/`+mn-` typefaces, and exhaustive-switch compilation over each closed hierarchy.

#### T11.01.02 — TextBody and Paragraph containers

- Status: done
- Estimate: M
- Depends on: T11.01.01
- Spec: FR-TXT-001, FR-TXT-002, FR-TXT-010, FR-TXT-014, IR-TXT-001, IR-TXT-003
- Files: src/PowerSharp/RichText/TextBody.cs, src/PowerSharp/RichText/Paragraph.cs, src/PowerSharp/RichText/FormatSource.cs
- Done when: `TextBody` and `Paragraph` exist as `ModelNode`s with `IReadOnlyList` collections and the add, insert, remove and move methods of spec §3.3; removing the last paragraph leaves an empty paragraph keeping its paragraph and end-of-paragraph properties; every mutation calls `OnChanged` once and sets `IsLayoutDirty`; the assembly has no reference to `PowerSharp.Text` or `PowerSharp.Rendering`.
- Tests: tests/PowerSharp.Tests/RichText/TextBodyTests.cs covers paragraph add/insert/remove/move, the last-paragraph rule, double-attach failure, version increments per call and the layout-dirty flag; the layering test of T01.02.01 passes.

#### T11.01.03 — Inline items and text validation

- Status: done
- Estimate: M
- Depends on: T11.01.02
- Spec: FR-TXT-003, FR-TXT-004, FR-TXT-011, FR-TXT-012, FR-TXT-013
- Files: src/PowerSharp/RichText/InlineItem.cs, src/PowerSharp/RichText/Run.cs, src/PowerSharp/RichText/LineBreak.cs, src/PowerSharp/RichText/TextField.cs, src/PowerSharp/RichText/MathItem.cs, src/PowerSharp/RichText/PreservedInline.cs, src/PowerSharp/RichText/TextValidation.cs
- Done when: The closed inline hierarchy exists with `AgentLength`; `Run.Text` rejects U+000A, U+000D, U+000B, U+2028, U+2029, XML-invalid characters and unpaired surrogates with messages naming code point and index; `TextField` keeps file GUIDs and new ones come from the deterministic per-presentation generator; `MathItem` and `PreservedInline` hold verbatim XML and contribute U+FFFC.
- Tests: tests/PowerSharp.Tests/RichText/InlineItemTests.cs covers each rejected character class, tab acceptance, deterministic field GUIDs for two presentations with the same seed, and `AgentLength` of every item kind.

#### T11.01.04 — Body properties

- Status: done
- Estimate: S
- Depends on: T11.01.01
- Spec: FR-TXT-020..028, FR-TXT-030
- Files: src/PowerSharp/RichText/TextBodyProperties.cs
- Done when: Every `a:bodyPr` member of spec §3.3 except the 3D slots (added by T11.28.04) is a nullable declared value; insets reject negative values through the API; columns accept 1–16 and spacing ≥ 0; `Autofit` and `TextWarp` slots exist.
- Tests: tests/PowerSharp.Tests/RichText/TextBodyPropertiesTests.cs covers null-means-inherit, range validation for columns, spacing and insets, and the distinction between `textNoShape` and no warp.

#### T11.01.05 — Paragraph properties, bullets and tab stops

- Status: done
- Estimate: M
- Depends on: T11.01.01
- Spec: FR-TXT-040..049, FR-TXT-060..064
- Files: src/PowerSharp/RichText/ParagraphProperties.cs, src/PowerSharp/RichText/TabStopList.cs
- Done when: Level 0–8, margins and indent ranges, seven alignments, spacing in both forms, the four bullet groups and `DefaultRunProperties` exist; `SetTabStops`/`AddTabStop` keep tabs sorted, drop duplicate positions (last wins) and reject a 33rd tab; `TabStops` distinguishes not declared from declared empty; `Bullet.Picture` holds an `ImageReference`.
- Tests: tests/PowerSharp.Tests/RichText/ParagraphPropertiesTests.cs covers level and margin validation, tab sorting and duplicate removal, the 32-tab limit, null versus empty tab lists, and bullet group independence.

#### T11.01.06 — Run properties

- Status: done
- Estimate: M
- Depends on: T11.01.01
- Spec: FR-TXT-080..085, FR-TXT-087, FR-TXT-089..092
- Files: src/PowerSharp/RichText/RunProperties.cs
- Done when: Every `a:rPr` member of spec §3.3 except fill, outline, effects and underline line and fill (added by T11.28.01 once the E10 types exist) is a nullable declared value; size rounds to 0.01 pt half away from zero and accepts 1–4000 pt; spacing, kerning and baseline ranges are validated; fonts, highlight, hyperlinks and the right-to-left flag are slots; `ClearAll()` removes declared values but not preserved extensions.
- Tests: tests/PowerSharp.Tests/RichText/RunPropertiesTests.cs covers size rounding, every range limit, `ClearAll` keeping preserved payloads, and schema defaults reported for `dirty`, `err`, `smtClean`, `smtId`.

#### T11.01.07 — List styles and master text style types

- Status: done
- Estimate: S
- Depends on: T11.01.05
- Spec: FR-TXT-110..115
- Files: src/PowerSharp/RichText/ListStyle.cs, src/PowerSharp/RichText/MasterTextStyles.cs
- Done when: `ListStyle` exposes the default level and nine levels with `GetLevel`, `GetOrCreateLevel`, `ClearLevel`, `IsEmpty`, and `MasterTextStyles` holds the title, body and other list styles; the slots on slide masters, notes masters and the presentation are wired by E07 using these types.
- Tests: tests/PowerSharp.Tests/RichText/ListStyleTests.cs covers level creation and clearing, `IsEmpty`, and `MasterTextStyles` construction.

#### T11.01.08 — Text body owner contract

- Status: done
- Estimate: S
- Depends on: T11.01.02
- Spec: FR-TXT-009
- Files: src/PowerSharp/RichText/TextBodyOwner.cs
- Done when: An internal owner contract lets shape kinds (E09) and table cells (E13) host a `TextBody`, with `TextBody.CreateFor(owner)` producing a body with one empty paragraph and the helper behind `EnsureTextBody()`; E09 and E13 expose the public members on their types.
- Tests: tests/PowerSharp.Tests/RichText/TextBodyOwnerTests.cs uses a test owner to assert creation, single ownership and the one-paragraph invariant.

### S11.02 — Text PPTX mapping (read and write)

- Status: todo
- Milestone: M1
- Priority: P0
- Depends on: S11.01, S06.03, S21.01, S21.02, S21.03
- Spec: SR-TXT-001..026, SR-TXT-028, SR-TXT-040..064, SR-TXT-080..094, SR-TXT-096, SR-TXT-098..103, SR-TXT-120..131, SR-TXT-160..167
- Story: As a server developer, I want every DrawingML text element and attribute read and written exactly, so that decks round-trip without changing what PowerPoint shows.
- Acceptance criteria:
  1. Every attribute and child of `a:bodyPr`, `a:pPr` and `a:rPr` maps both ways with the defaults and ranges of spec §5.
  2. Text whitespace is preserved exactly; boolean, percentage and byte forms follow spec §5.6.
  3. Unknown attributes, unknown children and extension lists are preserved in place; out-of-range values are clamped in the model but written back unchanged when not edited.
  4. Written XML validates against the Transitional and Strict schemas.

#### T11.02.01 — Read body properties, autofit and warp

- Status: done
- Estimate: M
- Depends on: T11.01.04
- Spec: SR-TXT-001..017, SR-TXT-021..026, SR-TXT-028
- Files: src/PowerSharp/Formats/Pptx/Text/BodyPropertiesReader.cs
- Done when: All 19 `a:bodyPr` attributes, the three autofit choices with `fontScale` and `lnSpcReduction`, `a:prstTxWarp` with guides and `a:extLst` are read, with `a:scene3d`, `a:sp3d` and `a:flatTx` preserved in place until T11.28.04 maps them; a missing `a:bodyPr` is repaired with PS1101; duplicate autofit choices keep the first with PS1103.
- Tests: tests/PowerSharp.Tests/Formats/Pptx/Text/BodyPropertiesReadTests.cs reads one fixture per attribute and choice and asserts model values, PS1101 and PS1103.

#### T11.02.02 — Write body properties

- Status: done
- Estimate: M
- Depends on: T11.02.01
- Spec: SR-TXT-001, SR-TXT-018..020, SR-TXT-022, SR-TXT-028
- Files: src/PowerSharp/Formats/Pptx/Text/BodyPropertiesWriter.cs
- Done when: `a:bodyPr` is always written (empty when nothing is declared), only declared attributes are written in schema order with booleans as `1`/`0`, children in the order of SR-TXT-020, and `fontScale`/`lnSpcReduction` only when declared.
- Tests: tests/PowerSharp.Tests/Formats/Pptx/Text/BodyPropertiesWriteTests.cs compares written XML with golden strings for each attribute and child, and round-trips the T11.02.01 fixtures.

#### T11.02.03 — Read paragraph properties, spacing, bullets and tabs

- Status: done
- Estimate: M
- Depends on: T11.01.05
- Spec: SR-TXT-040..050, SR-TXT-052..064
- Files: src/PowerSharp/Formats/Pptx/Text/ParagraphPropertiesReader.cs
- Done when: The 11 `a:pPr` attributes, `a:lnSpc`, `a:spcBef`, `a:spcAft` in both forms, all bullet choices (with `a:buBlip` through the image collection), `a:tabLst` (absent `pos` read as 0 and `algn` as `l`, more than 32 tabs kept with PS1104) and `a:defRPr` are read; levels above 8 are clamped with PS1102.
- Tests: tests/PowerSharp.Tests/Formats/Pptx/Text/ParagraphPropertiesReadTests.cs covers each attribute, each bullet choice, tab defaults, the 33-tab fixture and level clamping.

#### T11.02.04 — Write paragraph properties

- Status: done
- Estimate: M
- Depends on: T11.02.03
- Spec: SR-TXT-050, SR-TXT-051, SR-TXT-052, SR-TXT-054, SR-TXT-061
- Files: src/PowerSharp/Formats/Pptx/Text/ParagraphPropertiesWriter.cs
- Done when: Paragraph properties are written with children in the order of SR-TXT-051, tabs with both attributes, at most 32 tabs (PS1104 when more), and `startAt` only when declared.
- Tests: tests/PowerSharp.Tests/Formats/Pptx/Text/ParagraphPropertiesWriteTests.cs asserts golden XML for each child group and round-trips the T11.02.03 fixtures.

#### T11.02.05 — Read run properties

- Status: done
- Estimate: M
- Depends on: T11.01.06, T07.07.05
- Spec: SR-TXT-080..093, SR-TXT-096, SR-TXT-098..103
- Files: src/PowerSharp/Formats/Pptx/Text/RunPropertiesReader.cs
- Done when: All 19 `a:rPr` attributes, `a:highlight`, the four font elements (negative `charset` and `pitchFamily` converted by adding 256, a missing `typeface` read as empty with PS1103), hyperlinks (through the E07 mapping), `a:rtl` (`<a:rtl/>` is true) and `a:extLst` are read; `a:ln`, fill and effect choices and underline line and fill children are preserved in place until T11.28.02 maps them.
- Tests: tests/PowerSharp.Tests/Formats/Pptx/Text/RunPropertiesReadTests.cs covers each attribute, each child choice, `charset="-122"` reading as 134, and `<a:rtl/>`.

#### T11.02.06 — Write run properties

- Status: done
- Estimate: M
- Depends on: T11.02.05
- Spec: SR-TXT-092, SR-TXT-094, SR-TXT-099, SR-TXT-103
- Files: src/PowerSharp/Formats/Pptx/Text/RunPropertiesWriter.cs
- Done when: Run properties are written with children in the order of SR-TXT-094, `charset` and `pitchFamily` above 127 written as negative bytes, proofing attributes only when declared, and the same writer serves `a:rPr`, `a:defRPr` and `a:endParaRPr`.
- Tests: tests/PowerSharp.Tests/Formats/Pptx/Text/RunPropertiesWriteTests.cs asserts golden XML for each child, the byte conversion and the three element names.

#### T11.02.07 — Text bodies, paragraphs and inline items both ways

- Status: done
- Estimate: M
- Depends on: T11.02.02, T11.02.04, T11.02.06, T11.01.03
- Spec: SR-TXT-120..131
- Files: src/PowerSharp/Formats/Pptx/Text/TextBodyReader.cs, src/PowerSharp/Formats/Pptx/Text/TextBodyWriter.cs
- Done when: `p:txBody` and `a:txBody` read and write with `a:lstStyle` always written, at least one `a:p` (repair with PS1101), `a:pPr`/`a:endParaRPr` written when declared or present in the source, `a:t` whitespace preserved without `xml:space`, line-break characters inside `a:t` converted with PS1105, fields with upper-case braced GUIDs and missing-id repair (PS1107), and `a14:m` kept as `MathItem`.
- Tests: tests/PowerSharp.Tests/Formats/Pptx/Text/TextBodyMappingTests.cs covers leading, trailing and repeated spaces, tabs, CRLF repair, field id repair, empty `a:lstStyle`, an `a14:m` round trip and inline order.

#### T11.02.08 — Value forms, Strict namespace and preservation

- Status: done
- Estimate: M
- Depends on: T11.02.07, S01.05
- Spec: SR-TXT-160..167
- Files: src/PowerSharp/Formats/Pptx/Text/TextValueForms.cs, src/PowerSharp/Formats/Pptx/Text/TextPreservation.cs
- Done when: Percentage attributes read integers and percent strings in both conformance classes and write integers (Transitional) or percent strings (Strict); the Strict DrawingML namespace reads and writes; out-of-range values clamp with PS1103 while their original token is written back when unedited; unknown attributes, children and `mc` content are preserved at their anchors.
- Tests: tests/PowerSharp.Tests/Formats/Pptx/Text/TextValueFormTests.cs covers `"92.5%"` and `92500` in both classes, Strict output, the clamped-but-unedited round trip, and an injected unknown attribute and child at every text element.

### S11.03 — Text effective values

- Status: todo
- Milestone: M1
- Priority: P0
- Depends on: S11.01, S01.06, S07.02, T08.01.07, T08.02.04, T08.03.05
- Spec: FR-TXT-060, FR-TXT-065, FR-TXT-066, FR-TXT-116, FR-TXT-130..146
- Story: As a rendering or export developer, I want one resolver that returns PowerPoint's effective text formatting with an explanation, so that every consumer shows text the way PowerPoint does and I can debug where a value comes from.
- Acceptance criteria:
  1. Run, paragraph, bullet and body properties resolve through the chains of spec §6.1, including placeholder chains, master text style selection, shape-style font references and theme fonts.
  2. Every effective value reports its chain with source levels and refs, also as JSON.
  3. Results are cached by version and identical under concurrent reads.
  4. The deviation register is audited against [MS-OI29500] and every "follow Office" row is applied.

#### T11.03.01 — Chain providers for run and paragraph properties

- Status: done
- Estimate: M
- Depends on: T11.01.07
- Spec: FR-TXT-130..133, FR-TXT-137, FR-TXT-141, FR-TXT-143, FR-TXT-144, IR-TXT-004
- Files: src/PowerSharp/RichText/Effective/TextChain.cs, src/PowerSharp/RichText/Effective/EffectiveRunProperties.cs, src/PowerSharp/RichText/Effective/EffectiveParagraphProperties.cs, src/PowerSharp/RichText/Effective/ITableTextLevelProvider.cs
- Done when: Levels 1–3, 5, 6, 8, 9 and 11 of spec §6.1.1 are providers in the S01.06 framework with the level-then-default-level rule; fill, outline and effects resolve as groups; hyperlinks come only from levels 1 and 2; the table-style level is an extension point implemented later by E13; end-of-paragraph properties, fields and breaks use the run chain; layout and master text starts its chain at that shape.
- Tests: tests/PowerSharp.Tests/RichText/Effective/TextChainTests.cs uses synthetic masters, layouts and slides to assert the value and source level for every property group at every level, the level-then-default-level order, and group resolution of fills.

#### T11.03.02 — Master text style selection

- Status: done
- Estimate: S
- Depends on: T11.03.01
- Spec: FR-TXT-134, FR-TXT-135
- Files: src/PowerSharp/RichText/Effective/MasterStyleSelector.cs
- Done when: The table of spec §6.1.6 selects title, body, other or notes styles by placeholder type (`p:ph` without `type` as `obj`), and missing layout or master placeholders are skipped without error.
- Tests: tests/PowerSharp.Tests/RichText/Effective/MasterStyleSelectorTests.cs asserts the selected style for every placeholder type, for non-placeholders, for notes slides and the handout master, and for broken placeholder links.

#### T11.03.03 — Shape-style font references and theme fonts

- Status: done
- Estimate: M
- Depends on: T11.03.01
- Spec: FR-TXT-136, FR-TXT-138
- Files: src/PowerSharp/RichText/Effective/ShapeStyleTextLevel.cs, src/PowerSharp/RichText/Effective/ThemeFontResolver.cs
- Done when: `p:style/a:fontRef` contributes major or minor font references and its colour at level 7; `+mj-*` and `+mn-*` typefaces resolve against the master's theme with both the declared reference and the resolved typeface kept, and empty theme typefaces resolve to empty with the reference kept.
- Tests: tests/PowerSharp.Tests/RichText/Effective/ThemeFontResolverTests.cs covers each of the six references, an empty East Asian theme typeface, and a shape style overriding the master's colour while a shape list style overrides the shape style.

#### T11.03.04 — Bullet inheritance and visibility

- Status: done
- Estimate: S
- Depends on: T11.03.01
- Spec: FR-TXT-060, FR-TXT-065, FR-TXT-066
- Files: src/PowerSharp/RichText/Effective/EffectiveBullet.cs, src/PowerSharp/RichText/Effective/BulletResolver.cs
- Done when: The four bullet groups resolve independently; follows-text colour, size and typeface come from the first run with text (or the end-of-paragraph properties), a gradient fill contributing its first stop; `IsVisible` is false for empty paragraphs and for `None`.
- Tests: tests/PowerSharp.Tests/RichText/Effective/BulletResolverTests.cs covers each group's inheritance, follows-text resolution with solid and gradient run fills, and empty-paragraph visibility.

#### T11.03.05 — [MS-OI29500] deviation register audit

- Status: done
- Estimate: M
- Depends on: T11.03.01
- Spec: FR-TXT-145
- Files: docs/spec/11-text-model.md, src/PowerSharp/RichText/Effective/OfficeDeviations.cs, tests/PowerSharp.Tests/RichText/Effective/DeviationRegisterTests.cs
- Done when: Every element of spec §5 has been checked against its [MS-OI29500] entry, section 6.9 lists each documented deviation with its decision and evidence, rows 4 and 5 (open question 2) are decided with team-made reference files, and every "follow Office" row is implemented in `OfficeDeviations`.
- Tests: tests/PowerSharp.Tests/RichText/Effective/DeviationRegisterTests.cs has one test per register row asserting the implemented behaviour.

#### T11.03.06 — Body property and autofit inheritance

- Status: done
- Estimate: S
- Depends on: T11.03.01
- Spec: FR-TXT-139
- Files: src/PowerSharp/RichText/Effective/EffectiveTextBodyProperties.cs, src/PowerSharp/RichText/Effective/BodyPropertiesResolver.cs
- Done when: Body properties resolve through the placeholder chain for placeholders and to the defaults otherwise; the autofit choice inherits as one unit; table cells resolve only warp and vertical type from their own body properties.
- Tests: tests/PowerSharp.Tests/RichText/Effective/BodyPropertiesResolverTests.cs covers per-attribute inheritance, autofit-as-a-unit (a layout `normAutofit` with `fontScale` versus a slide `noAutofit`), and non-placeholder defaults.

#### T11.03.07 — Built-in defaults, caching and concurrency

- Status: done
- Estimate: S
- Depends on: T11.03.01
- Spec: FR-TXT-140, FR-TXT-142
- Files: src/PowerSharp/RichText/Effective/TextDefaults.cs, src/PowerSharp/RichText/TextOptions.cs
- Done when: The defaults of spec §6.1.7 apply at level 11 with the language from `TextOptions.DefaultLanguage`; effective snapshots are cached per node and property group with the version stamp.
- Tests: tests/PowerSharp.Tests/RichText/Effective/TextDefaultsTests.cs asserts every default; a stress test reads effective values from 8 threads on an unmodified deck and compares results, then mutates and asserts recomputation.

#### T11.03.08 — Explanation JSON and list-style preview

- Status: done
- Estimate: S
- Depends on: T11.03.01
- Spec: FR-TXT-116, FR-TXT-141, FR-TXT-146
- Files: src/PowerSharp/RichText/Effective/TextExplanationJson.cs, src/PowerSharp/RichText/ListStyle.Materialize.cs
- Done when: `Explain(property)` returns the visited levels with source level, contributing ref and value, serialized by a source-generated JSON contract; `ListStyle.Materialize(level, context)` returns the effective paragraph properties for a level in a master, layout or shape context.
- Tests: tests/PowerSharp.Tests/RichText/Effective/TextExplanationTests.cs asserts the chain order and JSON for a run whose size comes from the master and colour from the shape style, and a materialized body-style level.

### S11.04 — PresentationML text styles mapping and defaults

- Status: todo
- Milestone: M1
- Priority: P0
- Depends on: S11.02, S21.04, T07.10.01
- Spec: SR-TXT-140..144, FR-TXT-111, FR-TXT-112
- Story: As a template author, I want master, notes and presentation text styles read and written exactly and new decks to start with sensible styles, so that inherited formatting survives round-trips and generated decks look finished.
- Acceptance criteria:
  1. `p:txStyles`, `p:notesStyle` and `p:defaultTextStyle` round-trip with all nine levels and the default level.
  2. `Presentation.Create()` produces team-authored text styles that open in PowerPoint without repair.

#### T11.04.01 — Master text styles

- Status: done
- Estimate: S
- Depends on: T11.02.04, T11.02.06
- Spec: SR-TXT-140, SR-TXT-141, FR-TXT-111
- Files: src/PowerSharp/Formats/Pptx/Text/ListStyleMapper.cs, src/PowerSharp/Formats/Pptx/Text/MasterTextStylesMapper.cs
- Done when: `a:lstStyle` maps both ways with the paragraph mapping per level in schema order, and `p:txStyles` maps to `MasterTextStyles`, missing children reading as empty styles and not written back unless they declare something.
- Tests: tests/PowerSharp.Tests/Formats/Pptx/Text/MasterTextStylesTests.cs round-trips a master with all three styles and nine levels and one with only `p:titleStyle`.

#### T11.04.02 — Notes style and default text style

- Status: done
- Estimate: S
- Depends on: T11.04.01
- Spec: SR-TXT-142, SR-TXT-143, FR-TXT-112
- Files: src/PowerSharp/Formats/Pptx/Text/NotesStyleMapper.cs, src/PowerSharp/Formats/Pptx/Text/DefaultTextStyleMapper.cs
- Done when: `p:notesStyle` maps on the notes master and `p:defaultTextStyle` on the presentation through hooks the E21 part writers call at the schema positions.
- Tests: tests/PowerSharp.Tests/Formats/Pptx/Text/PresentationTextStylesTests.cs round-trips both elements and asserts their position in the written parts.

#### T11.04.03 — Built-in default text styles

- Status: done
- Estimate: M
- Depends on: T11.04.02
- Spec: SR-TXT-144, FR-TXT-071
- Files: src/PowerSharp/Resources/Defaults/TextStyles.xml, src/PowerSharp/RichText/DefaultTextStyles.cs
- Done when: Team-authored default text and master text styles (44 pt major-font title; body levels 28, 24, 20, 18 pt and 18 pt below with character bullets and 0.25-inch hanging indents stepping 0.5 inch; 18 pt other style) are embedded and applied by `Presentation.Create()`; `ApplyDefaultIndents()` uses the same indent rule.
- Tests: tests/PowerSharp.Tests/RichText/DefaultTextStylesTests.cs asserts the effective values of a new deck's title and body levels; a manual check records that the saved deck opens in PowerPoint without repair.

### S11.05 — Fields

- Status: todo
- Milestone: M1
- Priority: P0
- Depends on: S11.01, S07.01, S21.02
- Spec: FR-TXT-160..168, FR-TXT-170..172
- Story: As a presentation developer, I want slide-number and date fields that evaluate like PowerPoint's and keep their cached text current, so that footers stay correct after slides move.
- Acceptance criteria:
  1. Slide numbers follow presentation order, hidden slides and `firstSlideNum`, and show `‹#›` on masters and layouts.
  2. Date-time fields format with the run's language and the options' `TimeProvider`.
  3. Unknown field types keep and show their cached text; caches refresh at save per `TextOptions.FieldCache`.

#### T11.05.01 — Field context and slide numbers

- Status: done
- Estimate: S
- Depends on: T11.01.03
- Spec: FR-TXT-162, FR-TXT-172
- Files: src/PowerSharp/RichText/Fields/FieldContext.cs, src/PowerSharp/RichText/Fields/FieldEvaluator.cs
- Done when: `FieldContext` carries slide number, slide count, `TimeProvider`, header and footer texts and language; `slidenum` evaluates per spec §6.4.1 for slides, notes slides, masters, layouts, the notes master and the handout master.
- Tests: tests/PowerSharp.Tests/RichText/Fields/SlideNumberFieldTests.cs covers reordering, hidden slides, `firstSlideNum` 0 and 10, notes slides and master placeholders.

#### T11.05.02 — Date-time evaluation

- Status: done
- Estimate: M
- Depends on: T11.05.01
- Spec: FR-TXT-163, FR-TXT-164, FR-TXT-165
- Files: src/PowerSharp/RichText/Fields/DateTimeFieldFormatter.cs, src/PowerSharp/RichText/Fields/FieldDateTimePatterns.cs
- Done when: `datetime`, `datetimeFigureOut` and `datetime1`–`datetime13` format the `TimeProvider`'s local time with the en-US table of spec §6.4.2 and the language fallback chain, using names from generated tables and never `CultureInfo`.
- Tests: tests/PowerSharp.Tests/RichText/Fields/DateTimeFieldTests.cs uses a fixed `TimeProvider` and asserts all 13 en-US formats, the fallback from `en-NZ` to `en-US` and from `de-AT` to the `de` entry, and identical output under `InvariantGlobalization`.

#### T11.05.03 — Header, footer and unknown fields

- Status: done
- Estimate: S
- Depends on: T11.05.01, T07.06.03
- Spec: FR-TXT-166, FR-TXT-167
- Files: src/PowerSharp/RichText/Fields/FieldEvaluator.cs
- Done when: `header` and `footer` fields evaluate to the slide's header or footer text (cached text when unset), and unknown types evaluate to their cached text and round-trip unchanged with PS1106 once per token.
- Tests: tests/PowerSharp.Tests/RichText/Fields/OtherFieldTests.cs covers header and footer with and without settings and an unknown `type="custom"` field.

#### T11.05.04 — Creating fields

- Status: done
- Estimate: S
- Depends on: T11.05.02, T11.10.02
- Spec: FR-TXT-011, FR-TXT-170, FR-TXT-171
- Files: src/PowerSharp/RichText/Paragraph.Fields.cs, src/PowerSharp/RichText/TextRange.Fields.cs
- Done when: `AppendField` and `TextRange.InsertField` create fields with deterministic ids, the requested type, run properties copied from the insertion point and cached text evaluated at creation; editing APIs treat fields as atomic and only `CachedText` changes their text.
- Tests: tests/PowerSharp.Tests/RichText/Fields/FieldCreationTests.cs asserts ids, inherited formatting, initial cached text and rejection of ranges inside a field.

#### T11.05.05 — Field cache refresh at save

- Status: done
- Estimate: S
- Depends on: T11.05.02, T11.02.07
- Spec: FR-TXT-168
- Files: src/PowerSharp/Formats/Pptx/Text/FieldCacheUpdater.cs
- Done when: The writer refreshes `a:t` of `slidenum` fields by default, of all known types with `FieldCache.All`, and of none with `None`, using `SaveOptions` time.
- Tests: tests/PowerSharp.Tests/Formats/Pptx/Text/FieldCacheTests.cs saves after reordering slides and asserts refreshed slide numbers, unchanged dates by default, refreshed dates with `All` and a fixed clock, and byte-identical output across two saves.

### S11.06 — Automatic numbering

- Status: todo
- Milestone: M1
- Priority: P0
- Depends on: S11.01
- Spec: FR-TXT-067..071, TR-TXT-005, TR-TXT-006
- Story: As a deck author, I want numbered lists to count and display exactly as PowerPoint does for every numbering scheme, so that generated and edited lists look right in every language.
- Acceptance criteria:
  1. Numbers follow the sequence rules of spec §6.2 per text body and level.
  2. Labels for all 41 schemes match spec §6.3 for every value 1–32767.
  3. Rows marked "verify" are confirmed or corrected with PowerPoint reference renders.

#### T11.06.01 — Numbering sequence

- Status: done
- Estimate: S
- Depends on: T11.03.04
- Spec: FR-TXT-067
- Files: src/PowerSharp/RichText/Numbering/NumberingSequencer.cs
- Done when: Numbers are computed per text body by the algorithm of spec §6.2 (per-level counters, restart on scheme or start change, deeper levels cleared, non-numbered visible paragraphs breaking their level, empty paragraphs neutral) and cached with the effective values.
- Tests: tests/PowerSharp.Tests/RichText/Numbering/NumberingSequencerTests.cs covers flat lists, nested levels, returning to an outer level, scheme and start changes, interruptions and empty paragraphs.

#### T11.06.02 — Decimal, Latin alphabetic and Roman labels

- Status: done
- Estimate: S
- Depends on: none
- Spec: FR-TXT-068
- Files: src/PowerSharp/RichText/Numbering/AutoNumberFormatter.cs, src/PowerSharp/RichText/Numbering/LatinCounters.cs
- Done when: `arabic*`, `alphaLc*`, `alphaUc*`, `romanLc*` and `romanUc*` schemes produce labels with the punctuation forms of spec §6.3, repeated letters above 26 and `m` prefixes from 4000.
- Tests: tests/PowerSharp.Tests/RichText/Numbering/LatinCounterTests.cs asserts the golden labels of TR-TXT-005 for these 17 schemes.

#### T11.06.03 — Sequence verification against PowerPoint

- Status: done
- Estimate: M
- Depends on: T11.06.01
- Spec: TR-TXT-006
- Files: corpus/reference/text/numbering-sequences.pptx, tests/PowerSharp.Conformance/Text/NumberingReferenceTests.cs, docs/spec/11-text-model.md
- Done when: A team-authored deck exercising the cases of T11.06.01 is rendered by PowerPoint (D-010), observed numbers are recorded, open question 3 (empty numbered paragraphs) is decided, and spec §6.2 is updated if PowerPoint differs.
- Tests: tests/PowerSharp.Conformance/Text/NumberingReferenceTests.cs asserts the computed numbers equal the recorded PowerPoint numbers for every paragraph of the deck.

#### T11.06.04 — Label verification for marked schemes

- Status: done
- Estimate: M
- Depends on: T11.06.05, T11.06.06
- Spec: TR-TXT-005
- Files: corpus/reference/text/numbering-labels.pptx, tests/PowerSharp.Conformance/Text/NumberingLabelReferenceTests.cs, docs/spec/11-text-model.md
- Done when: The rows of spec §6.3 marked "verify" are rendered by PowerPoint for the TR-TXT-005 values, the table is corrected where PowerPoint differs, and open question 9 is closed.
- Tests: tests/PowerSharp.Conformance/Text/NumberingLabelReferenceTests.cs compares formatter output with the recorded labels.

#### T11.06.05 — Circled, full-width and East Asian labels

- Status: done
- Estimate: M
- Depends on: T11.06.02
- Spec: FR-TXT-068, FR-TXT-069
- Files: src/PowerSharp/RichText/Numbering/EastAsianCounters.cs
- Done when: `circleNum*`, `arabicDb*`, `ea1Chs*`, `ea1Cht*`, `ea1JpnChsDbPeriod` and `ea1JpnKor*` produce labels per spec §6.3 using the CSS counter-style algorithms, with decimal fallback above each circled range.
- Tests: tests/PowerSharp.Tests/RichText/Numbering/EastAsianCounterTests.cs asserts goldens including 10, 11, 20, 21, 100, 101 and 10000 for the Chinese counting styles and the circled fallbacks at 21 and 51.

#### T11.06.06 — Arabic, Hebrew, Thai and Devanagari labels

- Status: done
- Estimate: M
- Depends on: T11.06.02
- Spec: FR-TXT-068, FR-TXT-069
- Files: src/PowerSharp/RichText/Numbering/ComplexScriptCounters.cs
- Done when: `arabic1Minus`, `arabic2Minus`, `hebrew2Minus`, `thaiAlpha*`, `thaiNum*`, `hindiAlphaPeriod`, `hindiAlpha1Period` and `hindiNum*` produce logical-order labels per spec §6.3.
- Tests: tests/PowerSharp.Tests/RichText/Numbering/ComplexScriptCounterTests.cs asserts goldens for 1, 2, 28, 29 and 100 per scheme.

#### T11.06.07 — Unknown schemes and default indents

- Status: done
- Estimate: S
- Depends on: T11.06.02
- Spec: FR-TXT-070, FR-TXT-071
- Files: src/PowerSharp/RichText/Numbering/AutoNumberFormatter.cs, src/PowerSharp/RichText/Paragraph.Indents.cs
- Done when: `Unknown` schemes number like `arabicPeriod` with PS1109 once per token, and `ApplyDefaultIndents()` sets the default hanging indent only where nothing in the chain declares margins.
- Tests: tests/PowerSharp.Tests/RichText/Numbering/UnknownSchemeTests.cs and tests/PowerSharp.Tests/RichText/DefaultIndentTests.cs.

### S11.07 — Date-time patterns by language

- Status: todo
- Milestone: M1
- Priority: P1
- Depends on: S11.05
- Spec: FR-TXT-164, TR-TXT-007
- Story: As a user in any of the supported languages, I want date fields to show the same text PowerPoint shows for my language, so that footers look native.
- Acceptance criteria:
  1. The 44 languages of spec §6.4.3 have 13 patterns each, authored from PowerPoint observations on team files.
  2. Month and day names come from generated CLDR tables; output never depends on host locale data.

#### T11.07.01 — CLDR name tables generator

- Status: done
- Estimate: M
- Depends on: none
- Spec: FR-TXT-164
- Files: tools/CldrGen/CldrGen.cs, eng/cldr/versions.json, src/PowerSharp/Resources/Fields/CalendarNames.g.cs
- Done when: A file-based C# tool reads pinned CLDR JSON (verified by SHA-256) and generates wide and abbreviated month and day names and AM/PM markers for the 44 languages; regeneration is byte-identical and CI checks it.
- Tests: tests/PowerSharp.Tests/RichText/Fields/CalendarNamesTests.cs spot-checks names for `de`, `ja`, `ar` and `ru` and asserts every language has 12 months and 7 days.

#### T11.07.02 — Patterns for European languages

- Status: done
- Estimate: M
- Depends on: T11.07.01
- Spec: FR-TXT-164
- Files: src/PowerSharp/Resources/Fields/DateTimePatterns.json, docs/research/field-patterns/european.md
- Done when: Patterns for the European and Latin-script languages of spec §6.4.3 are recorded from PowerPoint output on team-created files (one observation file per language with the 13 fields) and stored in the JSON table.
- Tests: tests/PowerSharp.Tests/RichText/Fields/DateTimePatternTests.cs asserts the recorded strings for a fixed date for each of these languages.

#### T11.07.03 — Patterns for Asian, right-to-left and Indic languages

- Status: done
- Estimate: M
- Depends on: T11.07.01
- Spec: FR-TXT-164
- Files: src/PowerSharp/Resources/Fields/DateTimePatterns.json, docs/research/field-patterns/asian-rtl.md
- Done when: Patterns for `ja-JP`, `zh-CN`, `zh-TW`, `ko-KR`, `he-IL`, `ar-SA`, `hi-IN`, `th-TH`, `vi-VN` and `id-ID` are recorded the same way; calendar and digit questions are logged for open question 4.
- Tests: tests/PowerSharp.Tests/RichText/Fields/DateTimePatternTests.cs asserts the recorded strings for these languages.

#### T11.07.04 — Field goldens for every language

- Status: in-progress (claude, 2026-12-22)
- Estimate: S
- Depends on: T11.07.02, T11.07.03
- Spec: TR-TXT-007
- Files: tests/PowerSharp.Tests/RichText/Fields/AllLanguageFieldTests.cs
- Done when: Golden strings exist for all 13 fields in all 44 languages for two fixed instants (morning and afternoon).
- Tests: tests/PowerSharp.Tests/RichText/Fields/AllLanguageFieldTests.cs runs under `InvariantGlobalization=true` and asserts every golden.

### S11.08 — Hyperlinks in runs

- Status: todo
- Milestone: M1
- Priority: P0
- Depends on: S11.02, T07.07.01
- Spec: FR-TXT-190..195
- Story: As a content developer, I want to link any span of text and find the links in a paragraph, so that decks carry working, readable links.
- Acceptance criteria:
  1. Setting a link on a range splits runs exactly at the range and removing it restores plain runs.
  2. Link ranges merge adjacent runs with the same target; copying text to another deck keeps working links.

#### T11.08.01 — Range hyperlinks

- Status: done
- Estimate: S
- Depends on: T11.10.02
- Spec: FR-TXT-190, FR-TXT-191
- Files: src/PowerSharp/RichText/TextRange.Hyperlinks.cs
- Done when: `SetHyperlink(click, hover)` splits runs at the boundaries, sets links on runs and fields in the range, never on breaks or end-of-paragraph properties, and `null` removes them.
- Tests: tests/PowerSharp.Tests/RichText/HyperlinkRangeTests.cs covers a range inside one run, across three runs, across a field and a break, and removal.

#### T11.08.02 — Link ranges and equality

- Status: done
- Estimate: S
- Depends on: T11.08.01
- Spec: FR-TXT-192, FR-TXT-193
- Files: src/PowerSharp/RichText/Paragraph.Hyperlinks.cs, src/PowerSharp/RichText/HyperlinkComparer.cs
- Done when: `GetHyperlinkRanges()` merges adjacent runs with equal hyperlinks and returns range, target and display text; equality compares resolved targets and action properties, not relationship IDs.
- Tests: tests/PowerSharp.Tests/RichText/HyperlinkRangeTests.cs covers merging, two adjacent different links, and equal targets with different relationship IDs.

#### T11.08.03 — Hyperlink appearance in effective values

- Status: done
- Estimate: S
- Depends on: T11.03.01
- Spec: FR-TXT-194
- Files: src/PowerSharp/RichText/Effective/HyperlinkAppearance.cs
- Done when: Runs with a click hyperlink get the theme `hlink` fill unless the colour source is `tx`, and a single underline unless `u` is declared at levels 1 or 2 (open question 5 recorded).
- Tests: tests/PowerSharp.Tests/RichText/Effective/HyperlinkAppearanceTests.cs covers both colour sources, a declared `u="none"`, and hover-only links.

#### T11.08.04 — Hyperlinks across parts and presentations

- Status: done
- Estimate: S
- Depends on: T11.08.01, S21.03, T07.07.05
- Spec: FR-TXT-195
- Files: src/PowerSharp/RichText/TextImport.cs
- Done when: Cloning or moving paragraphs and runs to another slide or presentation recreates their hyperlink relationships in the target part through the 01 §6.1 importer.
- Tests: tests/PowerSharp.Tests/RichText/TextImportTests.cs copies a linked paragraph to another deck, saves, reloads and asserts the target.

### S11.09 — Language and proofing tags

- Status: todo
- Milestone: M1
- Priority: P0
- Depends on: S11.01
- Spec: FR-TXT-210..214
- Story: As a localization engineer, I want correct language tags on text and proofing state that stays honest after edits, so that spell-checkers, screen readers and translation tools work.
- Acceptance criteria:
  1. Languages set through the API are valid BCP 47 tags; tags read from files round-trip verbatim.
  2. Edited runs lose stale spelling-error marks; split runs keep every attribute except the bookmark on the second half.

#### T11.09.01 — Language tag validation

- Status: done
- Estimate: S
- Depends on: none
- Spec: FR-TXT-210
- Files: src/PowerSharp/RichText/RunProperties.cs (the check is the existing src/PowerSharp.Primitives/Values/LanguageTag.cs)
- Done when: `LanguageTag.IsWellFormed` implements the RFC 5646 well-formedness grammar (language, extlang, script, region, variants, extensions, private use, grandfathered tags) without registry data, and run setters use it.
- Tests: tests/PowerSharp.Primitives.Tests/Text/LanguageTagTests.cs covers valid and invalid tags from RFC 5646 appendix A examples.

#### T11.09.02 — Setting languages and no-proof on ranges

- Status: done
- Estimate: S
- Depends on: T11.09.01, T11.10.02
- Spec: FR-TXT-211, FR-TXT-213
- Files: src/PowerSharp/RichText/TextRange.Language.cs
- Done when: `SetLanguage` sets `lang` and optional `altLang` on runs, breaks and fields in the range and on end-of-paragraph properties when the range reaches a paragraph end; `SetNoProof` does the same for `noProof`.
- Tests: tests/PowerSharp.Tests/RichText/LanguageRangeTests.cs covers partial runs, whole paragraphs and the end-of-paragraph rule.

#### T11.09.03 — Proofing maintenance on edits

- Status: done
- Estimate: S
- Depends on: T11.10.01
- Spec: FR-TXT-212, FR-TXT-214
- Files: src/PowerSharp/RichText/Run.cs, src/PowerSharp/RichText/RunSplitter.cs
- Done when: Changing run text removes `err` and `dirty`; splitting copies every declared property and preserved extension to both halves except `bmk`, which stays on the first.
- Tests: tests/PowerSharp.Tests/RichText/ProofingTests.cs asserts attributes after edit and split.

### S11.10 — Editing: set, insert, delete and paragraph structure

- Status: todo
- Milestone: M1
- Priority: P0
- Depends on: S11.01, T11.16.01
- Spec: FR-TXT-230..234, FR-TXT-237..241, FR-TXT-244, FR-TXT-245, IR-TXT-005
- Story: As a document-generation developer, I want to replace, insert and delete text and restructure paragraphs while the existing formatting is kept, so that filling templates never destroys their design.
- Acceptance criteria:
  1. `SetText`, `Paragraph.Text`, insertion and deletion follow the formatting-reuse rules of spec §6.6.
  2. Paragraph split, merge, insert, move and level changes keep paragraph and end-of-paragraph properties as specified.
  3. Fields, math and preserved items are never split; preserved extensions survive edits.

#### T11.10.01 — Setting text with formatting reuse

- Status: done
- Estimate: M
- Depends on: T11.01.03
- Spec: FR-TXT-230, FR-TXT-231
- Files: src/PowerSharp/RichText/TextBody.SetText.cs, src/PowerSharp/RichText/Paragraph.Text.cs
- Done when: `TextBody.SetText` splits on the separators of spec §6.6.1 and reuses template paragraphs (index or last) and their first-run properties; `Paragraph.Text` keeps the first run's properties and rejects paragraph separators; `TextSetMode.ClearFormatting` copies nothing.
- Tests: tests/PowerSharp.Tests/RichText/SetTextTests.cs uses golden XML for more, fewer and equal paragraph counts, line breaks via U+000B and U+2028, an empty string and `ClearFormatting`.

#### T11.10.02 — TextRange

- Status: done
- Estimate: S
- Depends on: T11.16.01
- Spec: IR-TXT-005, FR-TXT-237
- Files: src/PowerSharp/RichText/TextRange.cs
- Done when: `TextRange` holds body, start, length and the body version; any use after a mutation of that body throws `InvalidOperationException`; ranges splitting a field, math item, preserved item or surrogate pair throw `ArgumentException`.
- Tests: tests/PowerSharp.Tests/RichText/TextRangeTests.cs covers creation, stale-range detection and each forbidden boundary.

#### T11.10.03 — Inserting text and setting range text

- Status: done
- Estimate: S
- Depends on: T11.10.02
- Spec: FR-TXT-232, FR-TXT-233
- Files: src/PowerSharp/RichText/TextRange.Edit.cs
- Done when: Insertion takes the formatting of the item before the offset (after it at a paragraph start, end-of-paragraph properties in an empty paragraph), merges with an equal neighbour, and does not extend a hyperlink unless both neighbours carry it; `TextRange.SetText` replaces the range with text formatted like its start.
- Tests: tests/PowerSharp.Tests/RichText/InsertTextTests.cs covers each formatting source, merging, and typing after a link.

#### T11.10.04 — Deleting text across paragraphs

- Status: done
- Estimate: S
- Depends on: T11.10.02
- Spec: FR-TXT-234
- Files: src/PowerSharp/RichText/TextRange.Delete.cs
- Done when: Deletion removes covered items and empty runs, merges the first and last affected paragraphs (first paragraph's properties, last paragraph's end-of-paragraph properties), removes fully covered paragraphs, and keeps one paragraph.
- Tests: tests/PowerSharp.Tests/RichText/DeleteTextTests.cs covers within a run, across runs, across two and three paragraphs and the whole body.

#### T11.10.05 — Paragraph split, merge, insert, move and levels

- Status: done
- Estimate: M
- Depends on: T11.01.02
- Spec: FR-TXT-238, FR-TXT-239, FR-TXT-240, FR-TXT-241
- Files: src/PowerSharp/RichText/Paragraph.Structure.cs
- Done when: `SplitAt`, `MergeWithNext`, `InsertParagraph` with `FormatSource`, `MoveParagraph`, `IncreaseLevel` and `DecreaseLevel` behave as specified, levels staying within 0–8.
- Tests: tests/PowerSharp.Tests/RichText/ParagraphStructureTests.cs covers each method with golden XML, including split at offsets 0 and end.

#### T11.10.06 — Preservation and layout invalidation on edits

- Status: done
- Estimate: S
- Depends on: T11.10.03, T11.10.04
- Spec: FR-TXT-244, FR-TXT-245
- Files: src/PowerSharp/RichText/RunSplitter.cs, src/PowerSharp/RichText/TextBody.cs
- Done when: Preserved extensions of untouched runs stay in place and split runs carry them on both halves; every edit sets `IsLayoutDirty` and leaves `normAutofit` values unchanged.
- Tests: tests/PowerSharp.Tests/RichText/EditPreservationTests.cs injects an unknown extension into a run, edits around it, saves and compares XML.

### S11.11 — Range and bulk formatting, paste and materialize

- Status: todo
- Milestone: M1
- Priority: P0
- Depends on: S11.10
- Spec: FR-TXT-147, FR-TXT-235, FR-TXT-236, FR-TXT-242, FR-TXT-243, FR-TXT-246, FR-TXT-247
- Story: As a developer applying brand formatting, I want to format exact text spans, whole bodies or many shapes at once and to move text between decks with or without its look, so that formatting tasks are one call each.
- Acceptance criteria:
  1. Range formatting changes exactly the characters in the range; clearing makes properties inherit again.
  2. Bulk formatting reaches every paragraph, run, break, field and end-of-paragraph set of the targets.
  3. Pasting keeps source formatting or adopts destination styles as asked.

#### T11.11.01 — Range formatting and clearing

- Status: done
- Estimate: M
- Depends on: T11.10.02
- Spec: FR-TXT-235, FR-TXT-236
- Files: src/PowerSharp/RichText/RunFormatPatch.cs, src/PowerSharp/RichText/TextRange.Format.cs
- Done when: `ApplyRunFormat` splits at boundaries, patches runs, fields and breaks inside the range and end-of-paragraph properties per spec §6.6.4; `ClearRunFormat` removes the listed declared values; nothing outside the range changes.
- Tests: tests/PowerSharp.Tests/RichText/RangeFormatTests.cs uses golden XML for ranges inside one run, across runs and across paragraphs, and for clearing.

#### T11.11.02 — Bulk formatting

- Status: done
- Estimate: S
- Depends on: T11.11.01
- Spec: FR-TXT-242
- Files: src/PowerSharp/RichText/TextBody.Format.cs, src/PowerSharp/Shapes/ShapeTextFormatting.cs
- Done when: `ApplyRunFormat`/`ApplyParagraphFormat` exist on text bodies, shapes, groups and slides and reach every contained text body; table ranges get the same methods from E13.
- Tests: tests/PowerSharp.Tests/RichText/BulkFormatTests.cs applies a patch to a nested group and to a slide and asserts every run and end-of-paragraph set.

#### T11.11.03 — Format painter

- Status: done
- Estimate: S
- Depends on: T11.11.01
- Spec: FR-TXT-243
- Files: src/PowerSharp/RichText/TextRange.CopyFormat.cs
- Done when: `CopyFormatFrom(source, includeParagraph)` copies the declared run properties of the source's first run (and paragraph properties when asked) onto the target range.
- Tests: tests/PowerSharp.Tests/RichText/CopyFormatTests.cs covers same-body, cross-shape and cross-slide copies.

#### T11.11.04 — Materialize and paste modes

- Status: done
- Estimate: M
- Depends on: T11.11.01, T11.08.04
- Spec: FR-TXT-246, FR-TXT-247
- Files: src/PowerSharp/RichText/TextMaterializer.cs, src/PowerSharp/RichText/TextImport.cs
- Done when: `Materialize(scope)` writes effective values as declared values; paste with `KeepSourceFormatting` materializes before copying and with `UseDestinationStyles` copies declared values only.
- Tests: tests/PowerSharp.Tests/RichText/PasteModeTests.cs copies a placeholder paragraph to a deck with a different master in both modes and asserts effective values in the target.

#### T11.11.05 — Removing redundant formatting

- Status: in-progress (claude, 2026-12-22)
- Estimate: S
- Depends on: T11.11.04
- Spec: FR-TXT-147
- Files: src/PowerSharp/RichText/RedundantFormattingRemover.cs
- Done when: `RemoveRedundantFormatting(scope)` removes declared values equal to the inherited value without them, leaves effective values unchanged and returns the count.
- Tests: tests/PowerSharp.Tests/RichText/RedundantFormattingTests.cs asserts per-character effective values before and after on the inheritance-matrix fixtures.

### S11.12 — Markdown in and out

- Status: todo
- Milestone: M1
- Priority: P1
- Depends on: S11.01
- Spec: FR-TXT-251, FR-TXT-252
- Story: As an AI agent, I want to write and read text bodies as a small Markdown subset, so that I can produce formatted bullets and links in one step.
- Acceptance criteria:
  1. `SetMarkdown` maps the subset of spec §6.6.5 onto paragraphs and runs over the existing formatting and reports ignored constructs.
  2. `ToMarkdown` followed by `SetMarkdown` leaves text, levels, bullets, emphasis, code font and links unchanged.

#### T11.12.01 — Markdown subset parser

- Status: done
- Estimate: M
- Depends on: none
- Spec: FR-TXT-251
- Files: src/PowerSharp/RichText/Markdown/MarkdownSubsetParser.cs, src/PowerSharp/RichText/Markdown/MarkdownNodes.cs
- Done when: A parser produces blocks (paragraphs, bullet and ordered list items with depth) and inlines (strong, emphasis, strikethrough, code spans, links with titles, hard breaks) following CommonMark 0.31.2 rules for that subset, with other constructs kept as literal text plus a warning.
- Tests: tests/PowerSharp.Tests/RichText/Markdown/MarkdownSubsetParserTests.cs uses the CommonMark specification examples for emphasis, code spans, links and lists that fall in the subset.

#### T11.12.02 — Mapping Markdown to text

- Status: done
- Estimate: M
- Depends on: T11.12.01, T11.10.01, T11.08.01
- Spec: FR-TXT-251
- Files: src/PowerSharp/RichText/Markdown/MarkdownTextMapper.cs, src/PowerSharp/RichText/MarkdownTextOptions.cs
- Done when: Blocks map to paragraphs with levels and bullets (list-style bullets, else `•`; ordered lists as `arabicPeriod` with their first number), inlines to run properties and hyperlinks, code to `CodeFont`, over the template formatting of `SetText`; PS1112 reports ignored constructs.
- Tests: tests/PowerSharp.Tests/RichText/Markdown/MarkdownTextMapperTests.cs asserts golden XML for each construct and for a nested list.

#### T11.12.03 — Writing Markdown

- Status: done
- Estimate: S
- Depends on: T11.12.02
- Spec: FR-TXT-252
- Files: src/PowerSharp/RichText/Markdown/MarkdownTextWriter.cs
- Done when: `ToMarkdown` writes the subset with escaping of Markdown metacharacters and stable list markers.
- Tests: tests/PowerSharp.Tests/RichText/Markdown/MarkdownTextWriterTests.cs asserts goldens including text containing `*`, `_`, `[` and backticks.

#### T11.12.04 — Markdown round-trip properties

- Status: in-progress (claude, 2026-12-22)
- Estimate: S
- Depends on: T11.12.03
- Spec: FR-TXT-252, TR-TXT-008
- Files: tests/PowerSharp.Tests/RichText/Markdown/MarkdownRoundTripTests.cs
- Done when: Generated bodies round-trip through `ToMarkdown` and `SetMarkdown` with equal agent text, levels, bullets and formatting.
- Tests: tests/PowerSharp.Tests/RichText/Markdown/MarkdownRoundTripTests.cs runs 1,000 generated bodies with a fixed seed.

### S11.13 — Run normalization

- Status: todo
- Milestone: M1
- Priority: P0
- Depends on: S11.03
- Spec: FR-TXT-270..275, TR-TXT-010
- Story: As a developer processing decks from many tools, I want fragmented runs joined when their formatting is equal, so that text is easy to search, edit and diff.
- Acceptance criteria:
  1. Normalization merges equal adjacent runs and drops empty runs without changing any character's effective formatting.
  2. Proofing attributes are ignored by default; fields, breaks, math and preserved items are never merged.

#### T11.13.01 — Run property equality

- Status: done
- Estimate: M
- Depends on: T11.01.06, T11.08.02
- Spec: FR-TXT-271, FR-TXT-273
- Files: src/PowerSharp/RichText/RunPropertiesComparer.cs
- Done when: Structural equality covers every member, fill, line, effect and colour structures, hyperlinks by target, and preserved payloads by canonical XML, with a configurable ignored set (default: `dirty`, `err`, `smtClean`, `smtId`).
- Tests: tests/PowerSharp.Tests/RichText/RunPropertiesComparerTests.cs covers each member, the default ignored set and differing extensions.

#### T11.13.02 — NormalizeRuns

- Status: in-progress (claude, 2026-12-22)
- Estimate: S
- Depends on: T11.13.01
- Spec: FR-TXT-270, FR-TXT-272, FR-TXT-274
- Files: src/PowerSharp/RichText/RunNormalizer.cs, src/PowerSharp/RichText/RunNormalizationOptions.cs
- Done when: Normalization runs on paragraphs, bodies, shapes, slides and presentations, merges into the first run, removes empty runs, never merges across non-run items, is idempotent and returns merged and removed counts.
- Tests: tests/PowerSharp.Tests/RichText/RunNormalizerTests.cs covers each boundary item and counts.

#### T11.13.03 — Merging effectively equal runs

- Status: in-progress (claude, 2026-12-22)
- Estimate: S
- Depends on: T11.13.02
- Spec: FR-TXT-275
- Files: src/PowerSharp/RichText/RunNormalizer.cs
- Done when: `MergeEquivalentEffective` merges runs whose effective values are equal though declared values differ, keeping the first run's declarations.
- Tests: tests/PowerSharp.Tests/RichText/RunNormalizerTests.cs covers a run declaring the inherited size next to one declaring nothing.

#### T11.13.04 — Normalization property tests

- Status: in-progress (claude, 2026-12-22)
- Estimate: S
- Depends on: T11.13.02
- Spec: TR-TXT-010
- Files: tests/PowerSharp.Tests/RichText/RunNormalizerPropertyTests.cs
- Done when: Randomly generated paragraphs normalize idempotently with unchanged agent text and per-character effective formatting.
- Tests: tests/PowerSharp.Tests/RichText/RunNormalizerPropertyTests.cs runs 10,000 cases with a fixed seed.

### S11.14 — Text search

- Status: todo
- Milestone: M1
- Priority: P0
- Depends on: S11.16, S12.07
- Spec: FR-TXT-290..296, FR-TXT-301..304, FR-TXT-341, IR-TXT-006
- Story: As a content-processing developer, I want to find text across slides, notes, masters, tables and SmartArt with literal or regular-expression patterns, so that I can locate and fix content programmatically.
- Acceptance criteria:
  1. Matches are found across run boundaries, in document order, with refs usable as operation targets and context snippets.
  2. Case, whole-word and regex modes behave the same on every platform and culture.
  3. Regex timeouts and match limits stop work safely.

#### T11.14.01 — Searchable text and scope traversal

- Status: done
- Estimate: M
- Depends on: T11.16.01
- Spec: FR-TXT-290, FR-TXT-294, FR-TXT-295, FR-TXT-296
- Files: src/PowerSharp/RichText/Search/SearchableText.cs, src/PowerSharp/RichText/Search/TextScopeWalker.cs, src/PowerSharp/RichText/Search/TextSearchOptions.cs
- Done when: Searchable text per paragraph follows spec §6.8.1 (fields by option, math and preserved items as U+FFFC); the walker visits slides, notes, layouts, masters, notes master and handout master, groups, table cells, SmartArt and (with the option) chart text in the order of spec §6.8.1.
- Tests: tests/PowerSharp.Tests/RichText/Search/TextScopeWalkerTests.cs asserts the visit order on a deck with every container kind and the effect of each scope flag.

#### T11.14.02 — Literal and whole-word matching

- Status: in-progress (claude, 2026-12-22)
- Estimate: S
- Depends on: T11.14.01
- Spec: FR-TXT-291, FR-TXT-292, TR-TXT-009
- Files: src/PowerSharp/RichText/Search/LiteralMatcher.cs
- Done when: Literal search uses ordinal or ordinal ignore-case comparison and the whole-word rule of spec §6.8.2 with the General_Category table from `PowerSharp.Primitives`.
- Tests: tests/PowerSharp.Tests/RichText/Search/LiteralMatcherTests.cs covers case folding of non-ASCII letters, `C++` as a whole word, CJK text and results under `tr-TR` and invariant cultures.

#### T11.14.03 — Regular-expression matching

- Status: in-progress (claude, 2026-12-22)
- Estimate: S
- Depends on: T11.14.01
- Spec: FR-TXT-293, FR-TXT-301, FR-TXT-341, IR-TXT-006
- Files: src/PowerSharp/RichText/Search/RegexMatcher.cs
- Done when: Regex search uses culture-invariant options, ignore-case when requested, the validated timeout (no infinite or above-cap values) and never `RegexOptions.Compiled`; timeouts surface as `PowerSharpException`.
- Tests: tests/PowerSharp.Tests/RichText/Search/RegexMatcherTests.cs covers groups across runs, `\n` matching a line break, option validation and a catastrophic-backtracking pattern that times out.

#### T11.14.04 — Match results and limits

- Status: in-progress (claude, 2026-12-22)
- Estimate: S
- Depends on: T11.14.02, T11.14.03
- Spec: FR-TXT-302, FR-TXT-303, FR-TXT-304
- Files: src/PowerSharp/RichText/Search/TextMatch.cs, src/PowerSharp/RichText/Search/TextSearch.cs
- Done when: `FindText` on presentations, slides, shapes and bodies returns `TextMatch` values with canonical refs and 40-unit context snippets that never split surrogate pairs; `MaxMatches` stops with `LimitReached`; the multi-pattern overload returns per-pattern results in one pass.
- Tests: tests/PowerSharp.Tests/RichText/Search/TextSearchTests.cs asserts refs resolve to the matched text, snippet boundaries, the limit entry and multi-pattern results.

### S11.15 — Replace and highlight

- Status: todo
- Milestone: M1
- Priority: P0
- Depends on: S11.14, S11.10, S11.11
- Spec: FR-TXT-248, FR-TXT-297..301, FR-TXT-342
- Story: As a content-processing developer, I want to replace or highlight matches while each replacement keeps the formatting of the text it replaces, so that bulk edits do not damage slides.
- Acceptance criteria:
  1. Replacements take the formatting of the run where the match starts and may insert paragraph and line breaks.
  2. Matches that would split fields, math or preserved items are skipped and reported.
  3. A failing replace or highlight changes nothing.

#### T11.15.01 — Applying replacements

- Status: in-progress (claude, 2026-12-22)
- Estimate: M
- Depends on: T11.14.04, T11.10.03, T11.10.04
- Spec: FR-TXT-297
- Files: src/PowerSharp/RichText/Search/TextReplacer.cs
- Done when: All matches are computed first, then applied per paragraph from last to first with the start run's properties, `\n` splitting the paragraph and `\v` inserting a line break (spec §6.8.3); results carry refs computed after the change.
- Tests: tests/PowerSharp.Tests/RichText/Search/TextReplacerTests.cs uses golden XML for a match inside a run, across three differently formatted runs, a replacement with `\n` and one with `\v`.

#### T11.15.02 — Regex substitutions and skipped matches

- Status: in-progress (claude, 2026-12-22)
- Estimate: S
- Depends on: T11.15.01
- Spec: FR-TXT-298, FR-TXT-299
- Files: src/PowerSharp/RichText/Search/TextReplacer.cs
- Done when: `$n`, `${name}`, `$0` and `$$` are expanded, and matches touching a field, math item or preserved item are skipped with their reason.
- Tests: tests/PowerSharp.Tests/RichText/Search/RegexReplaceTests.cs covers each substitution and each skip reason.

#### T11.15.03 — Atomicity and limits

- Status: in-progress (claude, 2026-12-22)
- Estimate: S
- Depends on: T11.15.01
- Spec: FR-TXT-301, FR-TXT-342
- Files: src/PowerSharp/RichText/Search/TextReplacer.cs
- Done when: Timeouts, `MaxMatches` and results above `Text.MaxTotalLength` abort before any change.
- Tests: tests/PowerSharp.Tests/RichText/Search/ReplaceAtomicityTests.cs asserts an unchanged version and XML after each failure kind.

#### T11.15.04 — Highlighting matches

- Status: in-progress (claude, 2026-12-22)
- Estimate: S
- Depends on: T11.14.04, T11.11.01
- Spec: FR-TXT-300
- Files: src/PowerSharp/RichText/Search/TextHighlighter.cs
- Done when: `HighlightText` sets or removes `a:highlight` on exactly the matched characters and returns the count.
- Tests: tests/PowerSharp.Tests/RichText/Search/TextHighlighterTests.cs covers matches across runs and removal with a `null` colour.

#### T11.15.05 — Case-preserving replacement

- Status: in-progress (claude, 2026-12-22)
- Estimate: S
- Depends on: T11.15.01
- Spec: FR-TXT-248
- Files: src/PowerSharp/RichText/Search/CasePreserver.cs
- Done when: With `PreserveCase`, literal replacements follow the match's all-upper, all-lower or title case using invariant case mapping.
- Tests: tests/PowerSharp.Tests/RichText/Search/CasePreserverTests.cs covers the three casings and mixed-case matches left unchanged.

### S11.16 — Text projections: agent text, plain text and refs

- Status: todo
- Milestone: M1
- Priority: P0
- Depends on: S11.01, S38.01
- Spec: FR-TXT-320..324, FR-TXT-410, FR-TXT-411, TR-TXT-011
- Story: As an AI agent, I want one stable text projection with offsets I can address, so that what I read in DeckView is exactly what my ranges and guards refer to.
- Acceptance criteria:
  1. Agent text follows spec §6.5 for every inline item kind.
  2. Plain text follows its options, including bullet labels.
  3. Text refs and ranges round-trip through `ElementRef`.

#### T11.16.01 — Agent text and offsets

- Status: done
- Estimate: S
- Depends on: T11.01.03
- Spec: FR-TXT-320, FR-TXT-323
- Files: src/PowerSharp/RichText/AgentText.cs
- Done when: Paragraph and body agent text and offset conversion (body ↔ paragraph, item ↔ offset) follow spec §6.5, independent of culture and platform.
- Tests: tests/PowerSharp.Tests/RichText/AgentTextTests.cs covers runs, breaks, fields, math, preserved items, surrogate pairs and body offsets.

#### T11.16.02 — Plain text

- Status: done
- Estimate: S
- Depends on: T11.16.01, T11.06.02
- Spec: FR-TXT-321, FR-TXT-322
- Files: src/PowerSharp/RichText/PlainText.cs, src/PowerSharp/RichText/PlainTextOptions.cs
- Done when: `GetPlainText` honours the separators, field and math modes, and the bullet-label and indentation rules of FR-TXT-322.
- Tests: tests/PowerSharp.Tests/RichText/PlainTextTests.cs asserts goldens for each option.

#### T11.16.03 — Text refs

- Status: done
- Estimate: S
- Depends on: T11.16.01
- Spec: FR-TXT-324, FR-TXT-410, FR-TXT-411
- Files: src/PowerSharp/Agent/Refs/TextRefResolver.cs
- Done when: `text`, `para:` and `run:` steps and `@a..b` ranges resolve to bodies, paragraphs, items and `TextRange` values; `TextRange.ToRef()` returns the canonical paragraph-level form when possible.
- Tests: tests/PowerSharp.Tests/Agent/TextRefTests.cs round-trips refs for shapes, cells and notes and asserts errors for out-of-range indices.

#### T11.16.04 — Projection test suite

- Status: done
- Estimate: S
- Depends on: T11.16.02, T11.16.03
- Spec: TR-TXT-011
- Files: tests/PowerSharp.Tests/RichText/ProjectionSuiteTests.cs
- Done when: A fixture deck with every item kind has golden agent text, plain text and refs.
- Tests: tests/PowerSharp.Tests/RichText/ProjectionSuiteTests.cs.

### S11.17 — AI surface: DeckView text fields

- Status: todo
- Milestone: M1
- Priority: P0
- Depends on: S38.02, S11.16, S11.03, S11.06
- Spec: FR-TXT-400..405, TR-TXT-013
- Story: As an AI agent, I want text in DeckView at the detail I ask for, with paragraph refs, bullets, links, fields and only the formatting that differs, so that I understand slides with few tokens.
- Acceptance criteria:
  1. Each detail level emits the fields of spec §12.1 deterministically.
  2. Style output lists a dominant style plus differing ranges only.
  3. Truncation under a budget cuts at paragraph boundaries.

#### T11.17.01 — Outline and content fields

- Status: in-progress (claude, 2026-12-22)
- Estimate: M
- Depends on: T11.16.03
- Spec: FR-TXT-400, FR-TXT-401, FR-TXT-405
- Files: src/PowerSharp/Agent/Views/TextViewBuilder.cs, src/PowerSharp/Agent/Views/ContentContributor.cs
- Done when: Slide titles and per-body roles, paragraphs, levels, agent text, bullet labels, links, fields with evaluated values and math entries are emitted with source-generated contracts, truncating at paragraph boundaries.
- Tests: tests/PowerSharp.Tests/Agent/Views/TextContentViewTests.cs asserts JSON for a fixture deck and budgeted truncation.

#### T11.17.02 — Style fields

- Status: done
- Estimate: M
- Depends on: T11.17.01
- Spec: FR-TXT-403
- Files: src/PowerSharp/Agent/Views/TextStyleViewBuilder.cs
- Done when: Paragraph formatting and a dominant run style (by character count) are emitted with ranges whose style differs listed with only the differing members; colours as theme slot and hex.
- Tests: tests/PowerSharp.Tests/Agent/Views/TextStyleViewTests.cs asserts dominant-style selection and delta output.

#### T11.17.03 — Layout and full fields

- Status: done
- Estimate: S
- Depends on: T11.17.01
- Spec: FR-TXT-402, FR-TXT-404
- Files: src/PowerSharp/Agent/Views/TextLayoutViewBuilder.cs
- Done when: Body format and autofit state are emitted at `Layout` level (overflow fields are added by E12 when rendering is present) and full effective run formatting, list-style presence and preserved markers at `Full`.
- Tests: tests/PowerSharp.Tests/Agent/Views/TextLayoutViewTests.cs asserts both levels.

#### T11.17.04 — DeckView text snapshots

- Status: in-progress (claude, 2026-12-22)
- Estimate: S
- Depends on: T11.17.02, T11.17.03
- Spec: TR-TXT-013
- Files: tests/PowerSharp.Tests/Agent/Views/TextSnapshotTests.cs, tests/PowerSharp.Tests/Agent/Views/Snapshots/
- Done when: Golden JSON and prompt-text snapshots exist for every detail level of the golden corpus decks.
- Tests: tests/PowerSharp.Tests/Agent/Views/TextSnapshotTests.cs compares output with the snapshots.

### S11.18 — AI surface: text content operations

- Status: todo
- Milestone: M1
- Priority: P0
- Depends on: S38.03, S11.10, S11.12, S11.05
- Spec: FR-TXT-420, FR-TXT-421, FR-TXT-425, FR-TXT-429, FR-TXT-440, TR-TXT-014, IR-DOM-006, FR-TXT-250, FR-ARC-090
- Story: As an AI agent, I want operations to set, insert and delete text and paragraphs and insert fields, so that I can write slide content safely with validation and undo.
- Acceptance criteria:
  1. Each operation has a JSON schema, a validator and an applier on the shared engine, with the parameters of spec §12.3.
  2. Errors use PSA1101–PSA1103 and PSA1112 with the listed hints.
  3. Dry runs and rollback behave as [38] requires.

#### T11.18.01 — setText

- Status: done
- Estimate: M
- Depends on: T11.10.01, T11.12.02, T38.16.01
- Spec: FR-TXT-420
- Files: src/PowerSharp/Agent/Operations/Text/SetTextOperation.cs
- Done when: `setText` accepts exactly one of `text`, `paragraphs` and `markdown` on shapes, bodies, cells and paragraphs, validates characters, levels, sizes and colours, and applies through the typed API.
- Tests: tests/PowerSharp.Tests/Agent/Operations/Text/SetTextOperationTests.cs covers each input form, each validation error and dry run.

#### T11.18.02 — insertText and deleteText

- Status: done
- Estimate: S
- Depends on: T11.10.03, T11.10.04, T38.16.01
- Spec: FR-TXT-421
- Files: src/PowerSharp/Agent/Operations/Text/InsertTextOperation.cs, src/PowerSharp/Agent/Operations/Text/DeleteTextOperation.cs
- Done when: Both operations accept range refs with `expectText` and implement FR-TXT-233 and FR-TXT-234.
- Tests: tests/PowerSharp.Tests/Agent/Operations/Text/InsertDeleteTextOperationTests.cs covers offsets, guards and PSA1102/PSA1103.

#### T11.18.03 — Paragraph operations

- Status: done
- Estimate: M
- Depends on: T11.10.05, T38.16.01
- Spec: FR-TXT-425
- Files: src/PowerSharp/Agent/Operations/Text/ParagraphOperations.cs
- Done when: `insertParagraph`, `deleteParagraph`, `moveParagraph`, `splitParagraph` and `mergeParagraphs` implement their parameters and the last-paragraph rule with a warning.
- Tests: tests/PowerSharp.Tests/Agent/Operations/Text/ParagraphOperationTests.cs covers each operation, guards and rollback in an atomic batch.

#### T11.18.04 — insertField

- Status: done
- Estimate: S
- Depends on: T11.05.04, T38.16.01
- Spec: FR-TXT-429
- Files: src/PowerSharp/Agent/Operations/Text/InsertFieldOperation.cs
- Done when: `insertField` creates slide-number, date-time (format 1–13), header, footer or raw-token fields and rejects other types with PSA1112.
- Tests: tests/PowerSharp.Tests/Agent/Operations/Text/InsertFieldOperationTests.cs.

#### T11.18.05 — Text operation error catalogue

- Status: done
- Estimate: S
- Depends on: T11.18.01
- Spec: FR-TXT-440
- Files: src/PowerSharp/Agent/Errors/TextOperationErrors.cs, docs/agents/codes/PSA11xx.md
- Done when: PSA1101–PSA1112 exist with messages, `expected`/`found` values and the hints of spec §12.3, and catalogue entries with remediation text.
- Tests: tests/PowerSharp.Tests/Agent/Errors/TextOperationErrorTests.cs asserts code, pointer and hint for each error.

#### T11.18.06 — Typed document and text members through the operations engine

- Status: todo
- Estimate: M
- Depends on: S07.20, T11.18.01, T11.18.02, T11.18.03, T11.18.04
- Spec: IR-DOM-006, FR-TXT-250, FR-ARC-090
- Files: src/PowerSharp/Model, src/PowerSharp/RichText
- Done when: Each typed member that an operation of chapters 07 and 11 mirrors calls the shared engine, with the same journal entry and diagnostics on both paths.
- Tests: tests/PowerSharp.Tests/Agent/Operations/TypedApiEquivalenceTests.cs compares model, journal and diagnostics for each pair.

### S11.19 — AI surface: formatting operations

- Status: todo
- Milestone: M1
- Priority: P0
- Depends on: S38.03, S11.11, S11.06, S11.09
- Spec: FR-TXT-423, FR-TXT-424, FR-TXT-426..428, FR-TXT-432..434, FR-TXT-436, TR-TXT-014
- Story: As an AI agent, I want operations for run, paragraph, bullet, body, language, style and autofit formatting, so that every formatting capability of the typed API is available to me.
- Acceptance criteria:
  1. Each operation validates its parameters with the ranges of chapter 11 section 4 and applies through the typed API.
  2. `setAutofit` recomputes when rendering is present and warns PSA1110 otherwise.

#### T11.19.01 — formatText

- Status: in-progress (claude, 2026-12-22)
- Estimate: M
- Depends on: T11.11.01, T11.13.02, T38.16.01
- Spec: FR-TXT-423
- Files: src/PowerSharp/Agent/Operations/Text/FormatTextOperation.cs, src/PowerSharp/Agent/Operations/Text/RunFormatJson.cs
- Done when: `formatText` maps `RunFormat` JSON (with superscript and subscript shortcuts, per-slot fonts, `clear`) to patches on 1–1,000 targets and normalizes runs by default.
- Tests: tests/PowerSharp.Tests/Agent/Operations/Text/FormatTextOperationTests.cs covers every member, range errors and normalization.

#### T11.19.02 — setParagraphFormat and setBullets

- Status: done
- Estimate: M
- Depends on: T11.11.01, T38.16.01
- Spec: FR-TXT-424, FR-TXT-426
- Files: src/PowerSharp/Agent/Operations/Text/ParagraphFormatOperation.cs, src/PowerSharp/Agent/Operations/Text/SetBulletsOperation.cs
- Done when: Paragraph patches (with length strings and tab stops) and bullet specifications (kinds, follows-text members, schemes by ECMA token, start values, pictures) are validated (PSA1107, PSA1108) and applied.
- Tests: tests/PowerSharp.Tests/Agent/Operations/Text/ParagraphFormatOperationTests.cs and SetBulletsOperationTests.cs.

#### T11.19.03 — setTextBodyFormat and setAutofit

- Status: done
- Estimate: S
- Depends on: T11.01.04, T38.16.01
- Spec: FR-TXT-427, FR-TXT-428
- Files: src/PowerSharp/Agent/Operations/Text/TextBodyFormatOperation.cs, src/PowerSharp/Agent/Operations/Text/SetAutofitOperation.cs
- Done when: Body properties are set from JSON; `setAutofit` sets the choice and calls `ITextFitService` when `recompute` is set and the service is registered, else warns PSA1110.
- Tests: tests/PowerSharp.Tests/Agent/Operations/Text/TextBodyFormatOperationTests.cs uses a fake fit service to assert both paths.

#### T11.19.04 — setLanguage and setTextStyle

- Status: done
- Estimate: S
- Depends on: T11.09.02, T11.01.07, T38.16.01
- Spec: FR-TXT-432, FR-TXT-433
- Files: src/PowerSharp/Agent/Operations/Text/SetLanguageOperation.cs, src/PowerSharp/Agent/Operations/Text/SetTextStyleOperation.cs
- Done when: `setLanguage` validates tags (PSA1106) over all target kinds; `setTextStyle` patches a level of a master style, the notes style, the default style or a shape list style and rejects mismatched targets with PSA1109.
- Tests: tests/PowerSharp.Tests/Agent/Operations/Text/LanguageAndStyleOperationTests.cs.

#### T11.19.05 — copyFormat, materializeFormatting, removeRedundantFormatting and text hyperlinks

- Status: in-progress (claude, 2026-12-22)
- Estimate: S
- Depends on: T11.11.03, T11.11.04, T11.11.05, T11.08.01, T38.16.01
- Spec: FR-TXT-434, FR-TXT-436
- Files: src/PowerSharp/Agent/Operations/Text/FormattingMaintenanceOperations.cs, src/PowerSharp/Agent/Operations/Text/TextHyperlinkTargets.cs
- Done when: The three operations exist, and `setHyperlink` accepts text, paragraph, run and range targets with run splitting.
- Tests: tests/PowerSharp.Tests/Agent/Operations/Text/FormattingMaintenanceOperationTests.cs.

#### T11.19.06 — Formatting operation test matrix

- Status: in-progress (claude, 2026-12-22)
- Estimate: M
- Depends on: T11.19.01, T11.19.02, T11.19.03, T11.19.04, T11.19.05
- Spec: TR-TXT-014
- Files: tests/PowerSharp.Tests/Agent/Operations/Text/FormattingOperationMatrixTests.cs
- Done when: Every formatting operation has valid-apply, each-validation-error, dry-run and rollback cases.
- Tests: tests/PowerSharp.Tests/Agent/Operations/Text/FormattingOperationMatrixTests.cs.

### S11.20 — AI surface: search operations and explanations

- Status: todo
- Milestone: M1
- Priority: P0
- Depends on: S38.03, S11.15, S11.13
- Spec: FR-TXT-422, FR-TXT-430, FR-TXT-431, FR-TXT-440, FR-TXT-460
- Story: As an AI agent, I want replace, highlight and normalize operations and a formatting explanation call, so that I can clean up decks and understand inherited formatting.
- Acceptance criteria:
  1. `replaceText`, `highlightText` and `normalizeRuns` accept the parameters of spec §12.3 and report changed refs.
  2. `ExplainFormatting` returns the JSON chain of FR-TXT-146 without changing the deck.

#### T11.20.01 — replaceText and highlightText

- Status: in-progress (claude, 2026-12-22)
- Estimate: S
- Depends on: T11.15.01, T11.15.04, T38.16.01
- Spec: FR-TXT-422, FR-TXT-430
- Files: src/PowerSharp/Agent/Operations/Text/ReplaceTextOperation.cs, src/PowerSharp/Agent/Operations/Text/HighlightTextOperation.cs
- Done when: Both operations map their parameters to `TextSearchOptions`, apply atomically and return replaced, highlighted and skipped refs, with PSA1104, PSA1105 and PSA1111.
- Tests: tests/PowerSharp.Tests/Agent/Operations/Text/ReplaceTextOperationTests.cs covers scopes, regex, limits and errors.

#### T11.20.02 — normalizeRuns

- Status: in-progress (claude, 2026-12-22)
- Estimate: XS
- Depends on: T11.13.02, T38.16.01
- Spec: FR-TXT-431
- Files: src/PowerSharp/Agent/Operations/Text/NormalizeRunsOperation.cs
- Done when: `normalizeRuns` applies to scope refs with an optional ignored-property list and returns counts.
- Tests: tests/PowerSharp.Tests/Agent/Operations/Text/NormalizeRunsOperationTests.cs.

#### T11.20.03 — ExplainFormatting

- Status: in-progress (claude, 2026-12-22)
- Estimate: S
- Depends on: T11.03.08
- Spec: FR-TXT-460
- Files: src/PowerSharp/Agent/Reads/ExplainFormatting.cs
- Done when: `ExplainFormatting(ref)` returns the explanation JSON for runs, paragraphs and bodies and leaves the version unchanged.
- Tests: tests/PowerSharp.Tests/Agent/Reads/ExplainFormattingTests.cs asserts JSON for the inheritance-matrix deck.

#### T11.20.04 — Search operation tests

- Status: in-progress (claude, 2026-12-22)
- Estimate: S
- Depends on: T11.20.01, T11.20.02
- Spec: FR-TXT-440
- Files: tests/PowerSharp.Tests/Agent/Operations/Text/SearchOperationMatrixTests.cs
- Done when: Each search operation has valid, error, dry-run and rollback cases with the expected codes and hints.
- Tests: tests/PowerSharp.Tests/Agent/Operations/Text/SearchOperationMatrixTests.cs.

### S11.21 — Text lint rules

- Status: todo
- Milestone: M1
- Priority: P1
- Depends on: S38.04, S11.16, S12.07
- Spec: FR-TXT-450, FR-TXT-451, TR-TXT-015
- Story: As an AI agent, I want lint findings for dense, badly structured or mis-tagged text with ready fixes, so that I can improve slides without guessing.
- Acceptance criteria:
  1. PSL1101–PSL1109 report with the thresholds of spec §12.4, configurable through `LintOptions`.
  2. Findings with suggested operations clear when the operations are applied.

#### T11.21.01 — Density rules

- Status: in-progress (claude, 2026-12-22)
- Estimate: S
- Depends on: T11.16.01
- Spec: FR-TXT-450
- Files: src/PowerSharp/Agent/Lint/Text/TextDensityRules.cs
- Done when: PSL1101 (words per body, level-0 paragraphs), PSL1102 (words per bullet) and PSL1103 (bullet depth) report with configurable thresholds and suggested operations.
- Tests: tests/PowerSharp.Tests/Agent/Lint/Text/TextDensityRuleTests.cs.

#### T11.21.02 — Typed numbering and line-break paragraphs

- Status: in-progress (claude, 2026-12-22)
- Estimate: M
- Depends on: T11.21.01
- Spec: FR-TXT-450, FR-TXT-451
- Files: src/PowerSharp/Agent/Lint/Text/TextStructureRules.cs
- Done when: PSL1104 detects typed numbering or bullet prefixes and suggests `setBullets` plus `deleteText`; PSL1106 detects bulleted paragraphs made of line breaks and suggests `setText` with paragraphs.
- Tests: tests/PowerSharp.Tests/Agent/Lint/Text/TextStructureRuleTests.cs applies the suggested operations and asserts the findings disappear.

#### T11.21.03 — Fragmentation and autofit density

- Status: in-progress (claude, 2026-12-22)
- Estimate: S
- Depends on: T11.21.01
- Spec: FR-TXT-450, FR-TXT-451
- Files: src/PowerSharp/Agent/Lint/Text/TextHygieneRules.cs
- Done when: PSL1105 reports four or more equal adjacent runs with `normalizeRuns`, and PSL1107 reports declared font scales below the threshold.
- Tests: tests/PowerSharp.Tests/Agent/Lint/Text/TextHygieneRuleTests.cs.

#### T11.21.04 — Language mismatch and title overrides

- Status: in-progress (claude, 2026-12-22)
- Estimate: S
- Depends on: T11.21.01
- Spec: FR-TXT-450, FR-TXT-451
- Files: src/PowerSharp/Agent/Lint/Text/TextConsistencyRules.cs
- Done when: PSL1108 compares run languages with the dominant script from the core Unicode tables and suggests `setLanguage`; PSL1109 finds title runs overriding layout formatting on some slides and suggests `formatText` with `clear`.
- Tests: tests/PowerSharp.Tests/Agent/Lint/Text/TextConsistencyRuleTests.cs.

#### T11.21.05 — Lint fixtures

- Status: in-progress (claude, 2026-12-22)
- Estimate: S
- Depends on: T11.21.02, T11.21.03, T11.21.04
- Spec: TR-TXT-015
- Files: tests/PowerSharp.Tests/Agent/Lint/Text/Fixtures/, tests/PowerSharp.Tests/Agent/Lint/Text/TextLintFixtureTests.cs
- Done when: Each rule has positive and negative fixture decks, and every suggested fix is verified to clear its finding.
- Tests: tests/PowerSharp.Tests/Agent/Lint/Text/TextLintFixtureTests.cs.

### S11.22 — Enhancements: language tagging and typography

- Status: todo
- Milestone: M6
- Priority: P2
- Depends on: S11.09, S11.19, S12.07
- Spec: FR-TXT-215, FR-TXT-249, FR-TXT-435
- Story: As a localization engineer, I want untagged text tagged by script and optional typographic clean-up, so that decks assembled from many sources become consistent.
- Acceptance criteria:
  1. `TagLanguages` tags only runs without a document language, using the dominant script and the map.
  2. `ApplyTypography` changes only the requested categories and reports each change.

#### T11.22.01 — Script-based language tagging

- Status: todo
- Estimate: S
- Depends on: T11.09.02
- Spec: FR-TXT-215
- Files: src/PowerSharp/RichText/LanguageTagger.cs
- Done when: Runs whose effective language is only the built-in default get the tag for their dominant script from the map of spec §6.11 or the caller's map; `Latn` and `Hani` are left untagged by default.
- Tests: tests/PowerSharp.Tests/RichText/LanguageTaggerTests.cs covers Cyrillic, Arabic, mixed and Han-only runs.

#### T11.22.02 — Typographic clean-up

- Status: todo
- Estimate: M
- Depends on: T11.10.03
- Spec: FR-TXT-249
- Files: src/PowerSharp/RichText/TypographyFixer.cs
- Done when: Quotes and apostrophes follow the run language's quotation marks, `--` becomes an en dash, `...` an ellipsis, and French gets narrow no-break spaces before `:;!?`, each category opt-in and reported.
- Tests: tests/PowerSharp.Tests/RichText/TypographyFixerTests.cs covers English, German and French samples.

#### T11.22.03 — tagLanguages and applyTypography operations

- Status: todo
- Estimate: S
- Depends on: T11.22.01, T11.22.02, T38.16.01
- Spec: FR-TXT-435
- Files: src/PowerSharp/Agent/Operations/Text/EnhancementOperations.cs
- Done when: Both operations exist with schemas and validation and apply through the typed APIs.
- Tests: tests/PowerSharp.Tests/Agent/Operations/Text/EnhancementOperationTests.cs.

### S11.23 — Round-trip and conformance tests

- Status: todo
- Milestone: M1
- Priority: P0
- Depends on: S36.03, S36.05, S11.02, S11.04
- Spec: TR-TXT-002, TR-TXT-003, TR-TXT-004, SR-TXT-160, SR-TXT-161, TR-TXT-001, TR-PPTX-001, TR-CORE-001, TR-CORE-003, TR-PKG-001
- Story: As a maintainer, I want the text corpus and a PowerPoint-checked inheritance matrix in CI, so that regressions in mapping or inheritance are caught at once.
- Acceptance criteria:
  1. The text corpus round-trips with zero semantic diffs; written text validates against both schemas.
  2. The inheritance-matrix deck's expected values are confirmed against PowerPoint renders.

#### T11.23.01 — Text corpus round-trip suite

- Status: in-progress (claude, 2026-12-22)
- Estimate: M
- Depends on: T11.02.08
- Spec: TR-TXT-002
- Files: tests/PowerSharp.Conformance/Text/TextRoundTripTests.cs, corpus/manifest/text.json
- Done when: Corpus decks rich in text (bullets, fields, warps, vertical text, hyperlinks, extensions) are listed with licences and round-trip with zero semantic XML differences outside documented normalizations.
- Tests: tests/PowerSharp.Conformance/Text/TextRoundTripTests.cs runs the S36.03 harness over the manifest.

#### T11.23.02 — Schema validation of written text

- Status: in-progress (claude, 2026-12-22)
- Estimate: S
- Depends on: T11.23.01
- Spec: TR-TXT-003
- Files: tests/PowerSharp.Conformance/Text/TextSchemaTests.cs
- Done when: Text parts written from the corpus and from API-built decks validate against the Transitional and Strict schemas with the S36.05 harness.
- Tests: tests/PowerSharp.Conformance/Text/TextSchemaTests.cs.

#### T11.23.03 — Inheritance-matrix deck

- Status: in-progress (claude, 2026-12-22)
- Estimate: L
- Depends on: T11.03.05
- Spec: TR-TXT-004
- Files: corpus/reference/text/inheritance-matrix.pptx, tests/PowerSharp.Conformance/Text/InheritanceMatrixTests.cs, tests/PowerSharp.Conformance/Text/InheritanceMatrix.expected.json
- Done when: A team-authored deck covers every chain level of spec §6.1.1 for every property group (at least 120 cases), with expected effective values confirmed by PowerPoint renders (D-010).
- Tests: tests/PowerSharp.Conformance/Text/InheritanceMatrixTests.cs compares effective values with the expectations.

#### T11.23.04 — Strict conformance round trip

- Status: in-progress (claude, 2026-12-22)
- Estimate: S
- Depends on: T11.23.01
- Spec: SR-TXT-160, SR-TXT-161
- Files: tests/PowerSharp.Conformance/Text/TextStrictRoundTripTests.cs
- Done when: Decks saved as Strict and reloaded have the same text model as their Transitional originals.
- Tests: tests/PowerSharp.Conformance/Text/TextStrictRoundTripTests.cs.

#### T11.23.05 — Requirement traceability of chapters 04, 06, 11 and 21

- Status: in-progress (claude, 2026-12-22)
- Estimate: M
- Depends on: T36.01.01
- Spec: TR-TXT-001, TR-PPTX-001, TR-CORE-001, TR-CORE-003, TR-PKG-001
- Files: tests/PowerSharp.Tests/Traceability/TextAndFormatTraceabilityTests.cs, tests/PowerSharp.Primitives.Tests/Units/LengthConversionTests.cs
- Done when: Every requirement row of these chapters whose tasks are done is cited by a test, and every length unit converts at both coordinate bounds and one unit beyond.
- Tests: The test itself, with a negative fixture.

### S11.24 — Visual tests and rendering rules

- Status: todo
- Milestone: M2
- Priority: P0
- Depends on: S24.03, S36.04, S12.05
- Spec: FR-TXT-169, RR-TXT-001..017, TR-TXT-016
- Story: As a maintainer, I want text features compared with PowerPoint renders, so that the rendering rules of chapter 11 are proven, not assumed.
- Acceptance criteria:
  1. Fixture decks for hyperlinks, highlight, empty bullets, fields, gradient text and placeholder prompts meet the visual thresholds of [36].
  2. Each rendering rule has a display-list snapshot or visual test.

#### T11.24.01 — Text feature visual fixtures

- Status: in-progress (claude, 2026-12-22)
- Estimate: M
- Depends on: none
- Spec: TR-TXT-016, RR-TXT-002, RR-TXT-009, RR-TXT-015
- Files: corpus/reference/text/visual-features.pptx, tests/PowerSharp.Visual/Text/TextFeatureVisualTests.cs
- Done when: A team-authored deck with the listed features has PowerPoint reference renders and passes the S36.04 harness thresholds.
- Tests: tests/PowerSharp.Visual/Text/TextFeatureVisualTests.cs.

#### T11.24.02 — Gradient text mapping

- Status: in-progress (claude, 2026-12-22)
- Estimate: S
- Depends on: T11.24.01
- Spec: RR-TXT-012
- Files: tests/PowerSharp.Visual/Text/GradientTextVisualTests.cs, docs/spec/11-text-model.md
- Done when: Reference renders decide open question 11 and the mapping box is recorded in RR-TXT-012.
- Tests: tests/PowerSharp.Visual/Text/GradientTextVisualTests.cs.

#### T11.24.03 — Render-time field evaluation

- Status: in-progress (claude, 2026-12-22)
- Estimate: S
- Depends on: T11.05.02
- Spec: FR-TXT-169, RR-TXT-010
- Files: src/PowerSharp.Rendering/Text/FieldRendering.cs
- Done when: Scene construction evaluates known fields with the render options' `TimeProvider` and slide index, and `RenderOptions.Fields = Cached` uses cached text.
- Tests: tests/PowerSharp.Rendering.Tests/Text/FieldRenderingTests.cs asserts display-list text for both modes with a fixed clock.

#### T11.24.04 — Rendering-rule checklist

- Status: in-progress (claude, 2026-12-22)
- Estimate: M
- Depends on: T11.24.01
- Spec: RR-TXT-001, RR-TXT-003..008, RR-TXT-011, RR-TXT-013, RR-TXT-014, RR-TXT-016, RR-TXT-017
- Files: tests/PowerSharp.Rendering.Tests/Text/TextRenderingRuleTests.cs
- Done when: Each listed rule has a display-list snapshot test built from a minimal deck.
- Tests: tests/PowerSharp.Rendering.Tests/Text/TextRenderingRuleTests.cs.

### S11.25 — Limits, security and fuzzing

- Status: todo
- Milestone: M1
- Priority: P0
- Depends on: S05.02, S36.06
- Spec: FR-TXT-340..345, TR-TXT-012
- Story: As a server operator, I want hostile text content to fail safely and within limits, so that untrusted decks cannot exhaust memory or CPU.
- Acceptance criteria:
  1. The limits of spec §8.2 are registered and enforced with PS1111.
  2. The text reader survives one CPU-hour of fuzzing per release.

#### T11.25.01 — Text limits

- Status: done
- Estimate: S
- Depends on: T11.02.07
- Spec: FR-TXT-340, FR-TXT-342
- Files: src/PowerSharp/RichText/TextLimits.cs
- Done when: The six limits are registered with S05.02 and checked by readers, `SetText`, replace and insertion, failing with `ResourceLimitExceededException` and PS1111 before partial changes.
- Tests: tests/PowerSharp.Tests/RichText/TextLimitTests.cs exceeds each limit.

#### T11.25.02 — Untrusted content guarantees

- Status: done
- Estimate: S
- Depends on: T11.02.07
- Spec: FR-TXT-343, FR-TXT-344
- Files: src/PowerSharp/Formats/Pptx/Text/TextReaderSettings.cs
- Done when: Field evaluation and hyperlink handling never resolve URLs or files; invalid character references follow the [06] reader policy, becoming U+FFFD with PS1103 in tolerant mode.
- Tests: tests/PowerSharp.Tests/Formats/Pptx/Text/UntrustedTextTests.cs.

#### T11.25.03 — Text fuzz harness

- Status: done
- Estimate: M
- Depends on: T11.25.01
- Spec: FR-TXT-345, TR-TXT-012
- Files: fuzz/PowerSharp.Fuzz/Targets/TextBodyTarget.cs, fuzz/seeds/text-body/
- Done when: A fuzz target feeds mutated `p:txBody` parts through the reader and writer with seeds from the corpus, runs in the S36.06 harness and has run one CPU-hour clean.
- Tests: fuzz/Text/TextBodyFuzzTarget.cs run report attached to the PR.

### S11.26 — Performance

- Status: todo
- Milestone: M1
- Priority: P1
- Depends on: S11.03, S11.14, S11.16
- Spec: NFR-TXT-001..008, TR-TXT-017
- Story: As a server developer, I want text resolution, search and projections to stay fast and small, so that batch conversion and agent loops scale.
- Acceptance criteria:
  1. Benchmarks for NFR-TXT-001 to NFR-TXT-007 run nightly and meet their budgets.
  2. Text APIs pass AOT and trimming analysis with zero warnings.

#### T11.26.01 — Effective-value benchmarks

- Status: in-progress (claude, 2026-12-22)
- Estimate: S
- Depends on: T11.03.07
- Spec: NFR-TXT-001, NFR-TXT-002, TR-TXT-017
- Files: benchmarks/PowerSharp.Benchmarks/Text/EffectiveTextBenchmarks.cs
- Done when: Benchmarks resolve every run of a 50-slide, 20,000-run deck and measure cached lookups, with results stored by the trend job.
- Tests: benchmarks/PowerSharp.Benchmarks/Text/EffectiveTextBenchmarks.cs results within budget.

#### T11.26.02 — Compact run and property storage

- Status: in-progress (claude, 2026-12-22)
- Estimate: M
- Depends on: T11.26.01
- Spec: NFR-TXT-003
- Files: src/PowerSharp/RichText/RunProperties.cs, src/PowerSharp/RichText/Internal/PropertyBag.cs
- Done when: Run properties store declared values in a compact bag (bit mask plus packed values) so runs stay under 160 bytes plus text and sparse property sets under 120 bytes.
- Tests: benchmarks/PowerSharp.Benchmarks/Text/TextMemoryBenchmarks.cs measures object sizes.

#### T11.26.03 — Search, reader and projection benchmarks

- Status: in-progress (claude, 2026-12-22)
- Estimate: S
- Depends on: T11.26.01
- Spec: NFR-TXT-004, NFR-TXT-005, NFR-TXT-006, NFR-TXT-007
- Files: benchmarks/PowerSharp.Benchmarks/Text/TextSearchBenchmarks.cs, benchmarks/PowerSharp.Benchmarks/Text/TextReaderBenchmarks.cs
- Done when: Benchmarks cover literal and regex search over 100,000 paragraphs, reader throughput, normalization scaling and agent-text production.
- Tests: Benchmark results within budget in the nightly report.

#### T11.26.04 — AOT and trimming check

- Status: in-progress (claude, 2026-12-22)
- Estimate: XS
- Depends on: T11.26.03
- Spec: NFR-TXT-008
- Files: tests/PowerSharp.Aot.Smoke/TextScenario.cs
- Done when: The AOT smoke app exercises text editing, search, Markdown and DeckView text with zero trim or AOT warnings.
- Tests: AOT smoke publish and run on Tier 1 RIDs.

### S11.27 — Documentation and samples

- Status: todo
- Milestone: M1
- Priority: P1
- Depends on: S11.18, S11.19
- Spec: FR-TXT-141, FR-TXT-440, FR-TXT-450
- Story: As a new user, I want guides and samples for text, inheritance and agent text, so that I can use the text API correctly from day one.
- Acceptance criteria:
  1. Guides explain the model, inheritance with explanations, agent text and offsets, search and replace.
  2. Every PS11xx, PSA11xx and PSL11xx code has a catalogue entry with remediation text.

#### T11.27.01 — Text guides

- Status: in-progress (claude, 2026-12-22)
- Estimate: S
- Depends on: none
- Spec: FR-TXT-141
- Files: docs/user/text/model.md, docs/user/text/inheritance.md, docs/user/text/agent-text.md, docs/user/text/search-replace.md
- Done when: The four guides exist with runnable snippets checked by the docs build.
- Tests: Docs build compiles every snippet.

#### T11.27.02 — Text samples

- Status: in-progress (claude, 2026-12-22)
- Estimate: S
- Depends on: T11.27.01
- Spec: FR-TXT-141
- Files: samples/Text/BulletsAndNumbering/Program.cs, samples/Text/FormattingPreservingReplace/Program.cs, samples/Text/FieldsAndFooters/Program.cs
- Done when: Three samples run in CI and produce decks that open in PowerPoint.
- Tests: CI runs each sample and validates the output with the S36.05 harness.

#### T11.27.03 — Code catalogue entries

- Status: in-progress (claude, 2026-12-22)
- Estimate: S
- Depends on: T11.18.05
- Spec: FR-TXT-440, FR-TXT-450
- Files: docs/ai/codes/PS11xx.md, docs/ai/codes/PSA11xx.md, docs/ai/codes/PSL11xx.md
- Done when: Every diagnostic, operation error and lint code of chapter 11 has an entry with meaning, example and remediation.
- Tests: The FR-AIX-091 catalogue check passes for the PS11, PSA11 and PSL11 ranges.

### S11.28 — Run fills, outlines, effects and 3D text

- Status: todo
- Milestone: M1
- Priority: P0
- Depends on: S11.02, S11.03, S10.01, S10.02, S10.03, S10.04
- Spec: FR-TXT-029, FR-TXT-086, FR-TXT-088, SR-TXT-027, SR-TXT-095, SR-TXT-097
- Story: As a designer, I want text fills, outlines, effects, underline formatting and 3D text modelled with the shared fill, line, effect and 3D types, so that WordArt-style text round-trips and renders.
- Acceptance criteria:
  1. Every fill choice, `a:ln`, effect choice and underline line and fill choice in run properties maps both ways and resolves as a group.
  2. `a:scene3d`, `a:sp3d` and `a:flatTx` on text bodies map both ways.
  3. Content preserved by S11.02 before this story is read into the model with identical output.

#### T11.28.01 — Fill, outline, effect and underline slots

- Status: done
- Estimate: S
- Depends on: T11.01.06
- Spec: FR-TXT-086, FR-TXT-088
- Files: src/PowerSharp/RichText/RunProperties.Formatting.cs, src/PowerSharp/RichText/UnderlineFormatting.cs
- Done when: `RunProperties` gains `Fill`, `Outline`, `Effects`, `UnderlineLine` and `UnderlineFill` using the E10 `FillSpec`, `LineSpec` and `EffectSpec` types, with follows-text versus explicit choices.
- Tests: tests/PowerSharp.Tests/RichText/RunFormattingSlotTests.cs covers each slot, clearing and cloning.

#### T11.28.02 — Mapping run fills, outlines, effects and underlines

- Status: done
- Estimate: M
- Depends on: T11.28.01, T11.02.06
- Spec: SR-TXT-095, SR-TXT-097
- Files: src/PowerSharp/Formats/Pptx/Text/RunFormattingMapper.cs
- Done when: `a:ln`, `a:noFill`, `a:solidFill`, `a:gradFill`, `a:blipFill`, `a:pattFill`, `a:grpFill`, `a:effectLst`, `a:effectDag`, `a:uLnTx`, `a:uLn`, `a:uFillTx` and `a:uFill` inside `a:rPr`, `a:defRPr` and `a:endParaRPr` read and write through the E10 mappers at the positions of SR-TXT-094.
- Tests: tests/PowerSharp.Tests/Formats/Pptx/Text/RunFormattingMappingTests.cs round-trips each choice and a WordArt fixture with gradient fill, outline, shadow and underline fill.

#### T11.28.03 — Effective fills, outlines and effects

- Status: in-progress (claude, 2026-12-22)
- Estimate: S
- Depends on: T11.28.01, T11.03.04
- Spec: FR-TXT-086, FR-TXT-088
- Files: src/PowerSharp/RichText/Effective/RunFormattingResolver.cs
- Done when: Fill, outline, effects and underline line and fill resolve as groups through the run chain (shape-style colour at level 7), and follows-text bullet colours use the first stop of a gradient fill.
- Tests: tests/PowerSharp.Tests/RichText/Effective/RunFormattingResolverTests.cs covers group inheritance, the shape-style level and gradient bullet colours.

#### T11.28.04 — 3D text slots and mapping

- Status: done
- Estimate: S
- Depends on: T11.01.04, T11.02.02
- Spec: FR-TXT-029, SR-TXT-027
- Files: src/PowerSharp/RichText/TextBodyProperties.ThreeD.cs, src/PowerSharp/Formats/Pptx/Text/Text3DMapper.cs
- Done when: `Scene3D` and `Text3D` slots use the E10 3D types, and `a:scene3d`, `a:sp3d` and `a:flatTx@z` read and write at their `a:bodyPr` positions.
- Tests: tests/PowerSharp.Tests/Formats/Pptx/Text/Text3DMappingTests.cs round-trips extruded and flat text fixtures.

#### T11.28.05 — Upgrade of preserved formatting

- Status: in-progress (claude, 2026-12-22)
- Estimate: S
- Depends on: T11.28.02, T11.28.04
- Spec: SR-TXT-095, SR-TXT-097, SR-TXT-027
- Files: tests/PowerSharp.Conformance/Text/TextFormattingRoundTripTests.cs
- Done when: Corpus decks with text fills, outlines, effects and 3D text produce byte-identical parts whether those elements are preserved (before this story) or modelled (after).
- Tests: tests/PowerSharp.Conformance/Text/TextFormattingRoundTripTests.cs compares written parts over the text corpus manifest.

### S11.29 — Picture bullets and text warp

- Status: todo
- Milestone: M1
- Priority: P0
- Depends on: S11.01
- Spec: SR-IMG-041, FR-TXT-027, FR-TXT-010
- Story: As a developer, I want picture bullets and the guides of warped text in the model, so that text formatting is complete.
- Acceptance criteria:
  1. A paragraph is never written with two bullets.

#### T11.29.01 — Picture bullets and text warp guides

- Status: done
- Estimate: S
- Depends on: T14.01.02, T09.03.06, T11.02.03
- Spec: SR-IMG-041, FR-TXT-027
- Files: src/PowerSharp/RichText/BulletValues.cs, src/PowerSharp/RichText/TextBodyProperties.cs, src/PowerSharp/RichText/TextWarp.cs
- Done when: Both members exist and map both ways, a picture bullet counts as a use of its image, and setting a bullet replaces a kept one.
- Tests: tests/PowerSharp.Tests/RichText/PictureBulletTests.cs and TextWarpTests.cs.

#### T11.29.02 — Clone of text bodies and paragraphs

- Status: done
- Estimate: S
- Depends on: T11.01.02, T11.01.03, T01.05.02
- Spec: FR-TXT-010
- Files: src/PowerSharp/RichText/TextBody.Clone.cs, src/PowerSharp/RichText/Paragraph.Clone.cs
- Done when: `TextBody.Clone()` and `Paragraph.Clone()` deep-copy declared values, every kind of inline item and preserved content, give fields new identifiers, and return detached nodes that share nothing with the source.
- Tests: tests/PowerSharp.Tests/RichText/TextCloneTests.cs has a case for each member and item kind and fails when a new member is not copied.
