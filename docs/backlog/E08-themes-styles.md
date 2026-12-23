# E08 — Themes, color mapping and style matrix

- Status: todo
- Milestones: M1, M2
- Priority: P0
- Spec: [08-themes-styles.md](../spec/08-themes-styles.md)
- Depends on: E04, E07, E21
- Goal: Themes, theme overrides, color maps, color resolution, style matrix references and theme fonts are modelled, mapped to PPTX, resolved for every page, editable through the typed API and operations, and drawn correctly, with team-authored default themes.

## Scope

Theme and theme-override models and parts, color maps, the `IColorContext` implementation behind chapter 04's color resolver, style matrix and theme font resolution, applying themes, color variants and designs, `.thmx` files, default themes authored by the team, the theme AI surface (DeckView, TemplateView, operations, lint), the theme contribution to scene construction, and tests and benchmarks. Fill, line, effect and 3D property models are E10; color specifications and transforms are E04; chart theme-override parts are E16.

## Exit criteria

1. Every requirement of chapter 08 sections 4, 5, 7 and 12 is cited by a passing test (TR-THM-001).
2. Theme fixtures round-trip without semantic diff (TR-THM-002) and the theme readers pass fuzzing (TR-THM-009).
3. Swatch, style-matrix and theme-font fixtures match PowerPoint within the tolerances of TR-THM-003..005.
4. The default themes meet the accessibility thresholds and open in PowerPoint without repair (TR-THM-007).
5. Benchmarks NFR-THM-001..004 meet their budgets.

## Stories

### S08.01 — Theme model and PPTX mapping

- Status: todo
- Milestone: M1
- Priority: P0
- Depends on: S07.01, S04.03, S21.01, S21.02, S21.03
- Spec: FR-THM-001..005, FR-THM-020..023, FR-THM-040..042, FR-THM-064, FR-THM-080, FR-THM-082, FR-THM-083, FR-THM-100..103, SR-THM-001..009, SR-THM-020, SR-THM-021, FR-THM-002, FR-THM-100, FR-THM-101
- Story: As a template author, I want themes and theme overrides read, held and written exactly, so that every deck keeps its colors, fonts and effects through edits.
- Acceptance criteria:
  1. Color schemes, font schemes with per-script fonts, format schemes, object defaults, extra color schemes, custom colors, theme families and theme overrides round-trip without semantic diff.
  2. Each master owns its theme; shared theme parts are split on load and written once per master.

#### T08.01.01 — Theme and color scheme model

- Status: done
- Estimate: S
- Depends on: T07.01.01, S04.03
- Spec: FR-THM-001, FR-THM-002, FR-THM-020..023
- Files: src/PowerSharp/Themes/Theme.cs, src/PowerSharp/Themes/ColorScheme.cs, src/PowerSharp/Themes/ThemeColorSlot.cs
- Done when: `Theme` and `ColorScheme` exist with the members of chapter 08 §3.3; slots reject scheme colors; `Clone` and `CopyFrom` are deep.
- Tests: tests/PowerSharp.Tests/Themes/ColorSchemeTests.cs covers every slot by property and index, scheme-color rejection, system colors with `lastClr`, and clone independence.

#### T08.01.02 — Font scheme and script fonts

- Status: done
- Estimate: S
- Depends on: T08.01.01
- Spec: FR-THM-040..042
- Files: src/PowerSharp/Themes/FontScheme.cs, src/PowerSharp/Themes/ThemeFontCollection.cs, src/PowerSharp/Themes/ThemeFont.cs, src/PowerSharp/Themes/ScriptFont.cs
- Done when: Major and minor collections hold Latin, East Asian and complex-script fonts and an ordered script list keyed case-insensitively by ISO 15924 code, accepting `Viet` and `Uigh` and keeping invalid codes with `PS0808`.
- Tests: tests/PowerSharp.Tests/Themes/FontSchemeTests.cs covers set, replace, remove, order, empty typefaces, PANOSE retention and invalid codes.

#### T08.01.03 — Format scheme container and other theme components

- Status: done
- Estimate: M
- Depends on: T08.01.01
- Spec: FR-THM-064, FR-THM-080, FR-THM-082, FR-THM-083, FR-THM-005
- Files: src/PowerSharp/Themes/FormatScheme.cs, src/PowerSharp/Themes/ObjectDefaults.cs, src/PowerSharp/Themes/ExtraColorScheme.cs, src/PowerSharp/Themes/CustomColor.cs, src/PowerSharp/Themes/ThemeFamily.cs
- Done when: Format-scheme entries and object defaults are held as preserved XML payloads behind the final API shape (typed access arrives in S08.04 and S08.05); extra color schemes, custom colors and the theme family are modelled; editing a theme clears `Family` unless set again.
- Tests: tests/PowerSharp.Tests/Themes/ThemeComponentsTests.cs covers list counts, extra scheme lookup by name, custom colors and the family reset rule.

#### T08.01.04 — Theme ownership and overrides

- Status: done
- Estimate: S
- Depends on: T08.01.03
- Spec: FR-THM-003, FR-THM-100..103
- Files: src/PowerSharp/Themes/ThemeOverride.cs, src/PowerSharp/Slides/SlideMaster.Theme.cs, src/PowerSharp/Slides/NotesMaster.Theme.cs, src/PowerSharp/Slides/HandoutMaster.Theme.cs, src/PowerSharp/Slides/PageThemeOverride.cs
- Done when: Masters own settable themes (stored as clones); slides, layouts and notes slides expose nullable overrides with independent components, `IsEmpty`, `InitializeFromInherited` and `Clear`.
- Tests: tests/PowerSharp.Tests/Themes/ThemeOwnershipTests.cs asserts clone-on-assign, override component independence and `IsEmpty`.

#### T08.01.05 — Theme part reader

- Status: done
- Estimate: M
- Depends on: T08.01.04, S21.01, S04.07
- Spec: SR-THM-001..009
- Files: src/PowerSharp/Formats/Pptx/Themes/ThemePartReader.cs
- Done when: Theme parts are read with the streaming reader into the model with every element of chapter 08 §5.1, unknown content preserved at its anchors, and colors read with the chapter 04 mapping.
- Tests: tests/PowerSharp.Tests/Formats/Pptx/Themes/ThemePartReaderTests.cs parses team-authored theme XML covering every element and checks preserved extensions.

#### T08.01.06 — Theme part writer

- Status: done
- Estimate: M
- Depends on: T08.01.05, S21.02, S04.08
- Spec: SR-THM-001..009
- Files: src/PowerSharp/Formats/Pptx/Themes/ThemePartWriter.cs
- Done when: Theme parts are written in schema order with empty `a:objectDefaults` and `a:extraClrSchemeLst` when there is no content, and preserved payloads re-emitted at their anchors.
- Tests: tests/PowerSharp.Tests/Formats/Pptx/Themes/ThemePartWriterTests.cs round-trips the reader fixtures byte-equivalently after canonicalization.

#### T08.01.07 — Theme override parts and shared themes

- Status: done
- Estimate: S
- Depends on: T08.01.06
- Spec: SR-THM-020, SR-THM-021, FR-THM-003, FR-THM-102
- Files: src/PowerSharp/Formats/Pptx/Themes/ThemeOverridePartMapper.cs, src/PowerSharp/Formats/Pptx/Themes/ThemePartWiring.cs
- Done when: Override parts are read and written for slides, layouts and notes slides (empty overrides write no part); unparsable overrides are preserved unused with `PS0806`; a theme part shared by several masters is split with `PS0810`.
- Tests: tests/PowerSharp.Tests/Formats/Pptx/Themes/ThemeOverridePartTests.cs covers partial overrides, empty overrides, malformed parts and shared themes.

#### T08.01.08 — Theme round-trip fixtures

- Status: done
- Estimate: S
- Depends on: T08.01.07, S21.04, S36.03
- Spec: FR-THM-004, SR-THM-009
- Files: corpus/fixtures/themes/, tests/PowerSharp.Conformance/Themes/ThemeRoundTripTests.cs
- Done when: Team-authored PowerPoint and LibreOffice decks with every theme component, variants, custom colors, families and overrides round-trip without semantic diff (TR-THM-002).
- Tests: The round-trip test runs the chapter 36 harness on the fixture folder.

#### T08.01.09 — Pictures of themes assigned to another owner

- Status: done
- Estimate: M
- Depends on: T08.01.07
- Spec: FR-THM-002, FR-THM-100, FR-THM-101, SR-THM-020
- Files: src/PowerSharp/Formats/Pptx/Themes/ThemePartWiring.cs, src/PowerSharp/Formats/Pptx/Themes/ThemeOverridePartMapper.cs, src/PowerSharp/Themes/ThemeOverride.cs
- Done when: A cloned theme or override carries the targets of its relationships, and the writer gives them identifiers in the new part, also for a master of another presentation.
- Tests: tests/PowerSharp.Tests/Formats/Pptx/Themes/ThemeAssignmentTests.cs assigns a theme with a picture background to another master, the notes master, a master of another presentation and an override.

### S08.02 — Color map and color resolution

- Status: todo
- Milestone: M1
- Priority: P0
- Depends on: S08.01, S04.03
- Spec: FR-THM-024, FR-THM-104..106, FR-THM-120..126, SR-THM-030..033, FR-THM-127
- Story: As a rendering and export implementer, I want one resolver that turns any color on any page into the color PowerPoint shows, so that every backend agrees.
- Acceptance criteria:
  1. Effective themes and color maps follow chapter 08 §6.1 and §6.2 with source levels.
  2. `EffectiveTheme` implements chapter 04's `IColorContext`, including `phClr` scope.

#### T08.02.01 — Color map model and page members

- Status: done
- Estimate: S
- Depends on: T08.01.04
- Spec: FR-THM-120, FR-THM-121
- Files: src/PowerSharp/Themes/ColorMap.cs, src/PowerSharp/Slides/PageColorMap.cs
- Done when: `ColorMap` has twelve mappings with defaults, `Default`, `Inverted` and `Map`; masters always have a map and slides, layouts and notes slides have nullable overrides.
- Tests: tests/PowerSharp.Tests/Themes/ColorMapTests.cs covers defaults, inverted maps and mapping of every `SchemeColor`.

#### T08.02.02 — clrMap and clrMapOvr mapping

- Status: done
- Estimate: S
- Depends on: T08.02.01, S21.01, S21.02
- Spec: SR-THM-030..033, FR-THM-125
- Files: src/PowerSharp/Formats/Pptx/Themes/ColorMapMapper.cs
- Done when: Maps and overrides are read and written (null overrides as `a:masterClrMapping` on every slide, layout and notes slide); missing or invalid attributes use defaults with `PS0803`.
- Tests: tests/PowerSharp.Tests/Formats/Pptx/Themes/ColorMapMapperTests.cs covers every token, overrides, extra-scheme maps and repairs.

#### T08.02.03 — Effective theme composition and cache

- Status: done
- Estimate: M
- Depends on: T08.02.01, T01.06.02
- Spec: FR-THM-104, FR-THM-126, IR-THM-003
- Files: src/PowerSharp/Themes/EffectiveTheme.cs, src/PowerSharp/Themes/EffectiveThemeComposer.cs, src/PowerSharp/Slides/SlideBase.Theme.cs
- Done when: `GetEffectiveTheme()` composes colors, fonts, formats and the color map per chapter 08 §6.1 and §6.2 for every page kind, reports source levels and caches per version.
- Tests: tests/PowerSharp.Tests/Themes/EffectiveThemeComposerTests.cs covers each level for each component, notes and handout masters, and cache invalidation.

#### T08.02.04 — IColorContext and placeholder-color scope

- Status: done
- Estimate: M
- Depends on: T08.02.03, S04.03
- Spec: FR-THM-105, FR-THM-106, FR-THM-123, FR-THM-124, FR-THM-107
- Files: src/PowerSharp/Themes/EffectiveTheme.cs, src/PowerSharp/Themes/EffectiveColorScheme.cs
- Done when: `GetSchemeColor`, `SystemColors`, `WithPlaceholderColor`, `Resolve`, `Explain` and `GetColorScheme` follow chapter 08 §6.3, including nested `phClr` resolving as `tx1` with `PS0809`.
- Tests: tests/PowerSharp.Tests/Themes/ThemeColorContextTests.cs resolves every scheme name under default and inverted maps, `phClr` in and out of scope, and system colors.

#### T08.02.05 — Missing themes and incomplete schemes

- Status: done
- Estimate: S
- Depends on: T08.02.04, T08.07.03
- Spec: FR-THM-024, SR-THM-030
- Files: src/PowerSharp/Formats/Pptx/Themes/ThemeRepairs.cs
- Done when: Masters without themes get the default theme (`PS0801`) and missing color slots are filled from it (`PS0802`).
- Tests: tests/PowerSharp.Tests/Formats/Pptx/Themes/ThemeRepairsTests.cs covers each repair and strict-mode escalation.

#### T08.02.06 — Inheritance fixtures

- Status: done
- Estimate: S
- Depends on: T08.02.03, S21.04
- Spec: FR-THM-122, FR-THM-104, TR-THM-006
- Files: corpus/fixtures/themes/inheritance/, tests/PowerSharp.Conformance/Themes/ThemeInheritanceTests.cs, docs/spec/08-themes-styles.md
- Done when: Team-built decks with layout-level theme and color-map overrides record which colors PowerPoint shows on slides; the tests assert the composer matches, and the answer to chapter 08 open question 1 is written into sections 6.1 and 6.2 (TR-THM-006).
- Tests: The inheritance test compares effective slot colors with the recorded expectations.

#### T08.02.07 — Nearest theme slot of a color

- Status: done
- Estimate: S
- Depends on: T08.02.04
- Spec: FR-THM-127
- Files: src/PowerSharp/Themes/EffectiveTheme.NearestSlot.cs
- Done when: The closest scheme name by CIEDE2000 and its distance are returned, with a fixed rule for ties.
- Tests: tests/PowerSharp.Tests/Themes/NearestSlotTests.cs covers exact, near and tied colors and an inverted map.

### S08.03 — Style matrix references

- Status: todo
- Milestone: M1
- Priority: P0
- Depends on: S08.02, S09.01
- Spec: FR-THM-043, FR-THM-044, FR-THM-140, FR-THM-143, FR-THM-144, FR-THM-146, SR-THM-040..043
- Story: As a shape and text implementer, I want style references and theme font references resolved the way PowerPoint does, so that theme-styled shapes and text look right.
- Acceptance criteria:
  1. `p:style` round-trips on every shape kind that has it.
  2. Index rules, placeholder-color binding and theme font resolution follow chapter 08 §6.4 and §6.5.

#### T08.03.01 — Style reference types

- Status: done
- Estimate: XS
- Depends on: T08.01.01
- Spec: FR-THM-140, IR-THM-002
- Files: src/PowerSharp/Themes/ShapeStyleReference.cs, src/PowerSharp/Themes/StyleMatrixReference.cs, src/PowerSharp/Themes/FontReference.cs, src/PowerSharp/Themes/ThemeFontCollectionIndex.cs
- Done when: The types of chapter 08 §3.3 exist and chapter 09's `Shape.Style` uses `ShapeStyleReference`.
- Tests: tests/PowerSharp.Tests/Themes/StyleReferenceTests.cs covers construction and equality.

#### T08.03.02 — p:style mapping

- Status: done
- Estimate: S
- Depends on: T08.03.01, S21.01, S21.02, S04.07, S04.08
- Spec: SR-THM-040..042
- Files: src/PowerSharp/Formats/Pptx/Themes/ShapeStyleMapper.cs
- Done when: `p:style` is read and written in order with optional colors and font collection tokens, called from the chapter 09 shape readers and writers.
- Tests: tests/PowerSharp.Tests/Formats/Pptx/Themes/ShapeStyleMapperTests.cs round-trips each reference with and without colors and unusual indexes.

#### T08.03.03 — Index rules and placeholder-color binding

- Status: done
- Estimate: S
- Depends on: T08.03.01, T08.02.04
- Spec: FR-THM-143, SR-THM-042
- Files: src/PowerSharp/Themes/StyleMatrix.cs
- Done when: `GetFillStyle`, `GetLineStyle`, `GetEffectStyle` and `GetBackgroundStyle` apply the chapter 08 §6.4 table (including 1000 and past-end indexes with `PS0804`) and return entries with a color context bound through `WithPlaceholderColor`.
- Tests: tests/PowerSharp.Tests/Themes/StyleMatrixTests.cs covers indexes 0, 1, 3, 4, 999, 1000, 1001, 1003, 1004 and binding.

#### T08.03.04 — Theme font reference resolution

- Status: done
- Estimate: S
- Depends on: T08.02.03, T08.01.02
- Spec: FR-THM-043, FR-THM-044, FR-THM-146, SR-THM-043
- Files: src/PowerSharp/Themes/ThemeFontResolver.cs
- Done when: `ResolveTypeface` implements chapter 08 §6.5 for all six tokens with script fallback, and missing Latin typefaces resolve to the default theme's with `PS0805`.
- Tests: tests/PowerSharp.Tests/Themes/ThemeFontResolverTests.cs covers each token, empty slots with and without script entries, pseudo-scripts and missing Latin fonts.

#### T08.03.05 — Font reference defaults for text

- Status: done
- Estimate: XS
- Depends on: T08.03.04
- Spec: FR-THM-144
- Files: src/PowerSharp/Themes/StyleMatrix.cs
- Done when: Chapter 11 can query a shape's font reference collection and color as the style level of its text chain.
- Tests: tests/PowerSharp.Tests/Themes/FontReferenceDefaultsTests.cs.

### S08.04 — Typed format-scheme styles

- Status: todo
- Milestone: M1
- Priority: P0
- Depends on: S08.01, S08.03, S10.01, S10.02, S10.03, S10.04
- Spec: FR-THM-060..063, FR-THM-141, FR-THM-142, FR-THM-145
- Story: As a formatting implementer, I want the format scheme's fills, lines and effects as chapter 10 types, so that style references resolve to real formatting.
- Acceptance criteria:
  1. The four lists expose typed entries and keep `phClr` unresolved.
  2. Background style references resolve with the fill rule.

#### T08.04.01 — Typed fill and background fill lists

- Status: done
- Estimate: S
- Depends on: S10.01
- Spec: FR-THM-060, FR-THM-063, FR-THM-141
- Files: src/PowerSharp/Themes/FormatScheme.cs, src/PowerSharp/Formats/Pptx/Themes/FormatSchemeMapper.cs
- Done when: `FillStyles` and `BackgroundFillStyles` read and write chapter 10 `Fill` values instead of preserved payloads, keeping `phClr`.
- Tests: tests/PowerSharp.Tests/Themes/FormatSchemeFillTests.cs round-trips solid, gradient, pattern, picture and no fills in both lists.

#### T08.04.02 — Typed line style list

- Status: done
- Estimate: S
- Depends on: S10.02, T08.04.01
- Spec: FR-THM-060, FR-THM-142
- Files: src/PowerSharp/Themes/FormatScheme.cs, src/PowerSharp/Formats/Pptx/Themes/FormatSchemeMapper.cs
- Done when: `LineStyles` uses chapter 10 `LineProperties`.
- Tests: tests/PowerSharp.Tests/Themes/FormatSchemeLineTests.cs round-trips widths, dashes, compound lines and ends.

#### T08.04.03 — Typed effect styles with 3D

- Status: done
- Estimate: S
- Depends on: S10.03, S10.04, T08.04.01
- Spec: FR-THM-062
- Files: src/PowerSharp/Themes/EffectStyle.cs, src/PowerSharp/Formats/Pptx/Themes/FormatSchemeMapper.cs
- Done when: `EffectStyles` holds effect lists or DAGs, scene 3D and shape 3D from chapter 10.
- Tests: tests/PowerSharp.Tests/Themes/FormatSchemeEffectTests.cs round-trips empty, shadow, glow, DAG and 3D styles.

#### T08.04.04 — Background style references

- Status: done
- Estimate: S
- Depends on: T08.04.01, T08.03.03
- Spec: FR-THM-145
- Files: src/PowerSharp/Themes/StyleMatrix.cs
- Done when: Chapter 10 `BackgroundStyleReference` values resolve through `GetBackgroundStyle` with the fill rule and the reference color.
- Tests: tests/PowerSharp.Tests/Themes/BackgroundStyleTests.cs covers indexes 0, 1, 1001 and past-end.

#### T08.04.05 — Format scheme editing

- Status: done
- Estimate: S
- Depends on: T08.04.03
- Spec: FR-THM-060, FR-THM-061
- Files: src/PowerSharp/Themes/FormatScheme.cs
- Done when: `Set`, `Add` and `Remove` work per list, removing below three throws, and short lists read from files are kept with `PS0807`.
- Tests: tests/PowerSharp.Tests/Themes/FormatSchemeEditingTests.cs.

### S08.05 — Object defaults and color variants

- Status: todo
- Milestone: M1
- Priority: P1
- Depends on: S08.04, S11.01
- Spec: FR-THM-080..084
- Story: As a document-generation developer, I want theme object defaults and color variants usable from code, so that new shapes match the theme and variants can be switched.
- Acceptance criteria:
  1. Object defaults expose typed shape, body, list-style and style values.
  2. Applying a color variant changes the scheme and, when given, the master's map.

#### T08.05.01 — Typed object defaults

- Status: done
- Estimate: M
- Depends on: S11.01, T08.04.03
- Spec: FR-THM-080, FR-THM-081
- Files: src/PowerSharp/Themes/ObjectDefaults.cs, src/PowerSharp/Themes/ShapeDefaults.cs, src/PowerSharp/Formats/Pptx/Themes/ObjectDefaultsMapper.cs
- Done when: Shape, line and text defaults expose chapter 10 shape properties, chapter 11 body properties and list styles and a style reference; transforms are preserved and ignored.
- Tests: tests/PowerSharp.Tests/Themes/ObjectDefaultsTests.cs round-trips each default and checks that the transform is ignored.

#### T08.05.02 — Applying color variants

- Status: done
- Estimate: S
- Depends on: T08.02.01
- Spec: FR-THM-084
- Files: src/PowerSharp/Themes/Theme.cs
- Done when: `ApplyColorVariant` copies colors and sets the owning master's color map when the variant has one.
- Tests: tests/PowerSharp.Tests/Themes/ColorVariantTests.cs covers variants with and without maps and themes not owned by a master.

#### T08.05.03 — Custom colors editing

- Status: done
- Estimate: XS
- Depends on: T08.01.03
- Spec: FR-THM-083
- Files: src/PowerSharp/Themes/CustomColor.cs
- Done when: Custom colors can be added and removed in order with optional names.
- Tests: tests/PowerSharp.Tests/Themes/CustomColorTests.cs.

### S08.06 — Applying themes and designs, theme files

- Status: todo
- Milestone: M1
- Priority: P0
- Depends on: S08.02, S07.14, S07.13
- Spec: FR-THM-160..165, SR-THM-050, SR-THM-051
- Story: As a deck author, I want to load theme files and apply themes and whole designs, so that I can rebrand decks in one call.
- Acceptance criteria:
  1. Themes load from `.thmx`, theme XML and PPTX-family files and save as `.thmx`.
  2. `ApplyTheme` and `ApplyDesign` follow chapter 08 §6.6 and §6.7.

#### T08.06.01 — Theme.Load

- Status: done
- Estimate: M
- Depends on: T08.01.05
- Spec: FR-THM-160, SR-THM-050
- Files: src/PowerSharp/Themes/ThemeFile.cs
- Done when: Theme-manager packages, direct theme packages, theme XML and PPTX/POTX/PPSX inputs load through the secure readers; other inputs throw `UnsupportedFormatException`.
- Tests: tests/PowerSharp.Tests/Themes/ThemeLoadTests.cs uses team-made `.thmx`, XML and POTX fixtures and malformed packages.

#### T08.06.02 — Theme.Save

- Status: done
- Estimate: S
- Depends on: T08.06.01, T08.01.06
- Spec: FR-THM-161, SR-THM-051
- Files: src/PowerSharp/Themes/ThemeFile.cs
- Done when: `.thmx` packages are written with a theme manager main part and the theme part.
- Tests: tests/PowerSharp.Tests/Themes/ThemeSaveTests.cs reloads saved files; the manual check records that PowerPoint lists the saved theme.

#### T08.06.03 — ApplyTheme

- Status: done
- Estimate: S
- Depends on: T08.02.03
- Spec: FR-THM-162, FR-THM-164
- Files: src/PowerSharp/Themes/ThemeApplier.cs, src/PowerSharp/Presentation.Themes.cs
- Done when: `Presentation.ApplyTheme` follows chapter 08 §6.6 for selected or all masters, with variants and override clearing.
- Tests: tests/PowerSharp.Tests/Themes/ApplyThemeTests.cs checks that declared colors stay and resolved colors change.

#### T08.06.04 — ApplyExternalTheme on masters

- Status: done
- Estimate: XS
- Depends on: T08.06.01, T08.06.03
- Spec: FR-THM-165
- Files: src/PowerSharp/Slides/SlideMaster.Theme.cs
- Done when: `ApplyExternalTheme(path)` and `(stream)` load and apply in one call.
- Tests: tests/PowerSharp.Tests/Themes/ApplyExternalThemeTests.cs.

#### T08.06.05 — ApplyDesign

- Status: in-progress (claude, 2026-12-22)
- Estimate: M
- Depends on: T08.06.03, S07.14, S07.13
- Spec: FR-THM-163
- Files: src/PowerSharp/Themes/DesignApplier.cs
- Done when: Designs import the template's masters through the importer, rebind slides per chapter 08 §6.7, remove unused old masters and optionally take the template's slide size.
- Tests: tests/PowerSharp.Tests/Themes/ApplyDesignTests.cs checks layout rebinding, preserved content and master cleanup.

### S08.07 — Default themes authored by the PowerSharp team

- Status: todo
- Milestone: M1
- Priority: P0
- Depends on: S08.01
- Spec: FR-THM-180..185
- Story: As any PowerSharp user, I want accessible, modern default themes authored by the PowerSharp team, so that new decks look good and stay clear of third-party content.
- Acceptance criteria:
  1. The default theme and its dark variant are written from scratch and documented.
  2. The palette meets the contrast and distinguishability thresholds of FR-THM-181 and FR-THM-182.

#### T08.07.01 — Palette and font design

- Status: done
- Estimate: M
- Depends on: none
- Spec: FR-THM-180, FR-THM-181, FR-THM-183
- Files: docs/design/default-theme.md
- Done when: The design note records the team's chosen colors for all twelve slots and the dark variant, the typefaces (after owner decision on chapter 08 open question 4), the script fonts, the format-scheme intent and a statement that nothing was copied from Office or third-party themes.
- Tests: Review by the owner recorded in docs/decisions.md.

#### T08.07.02 — Theme resources

- Status: done
- Estimate: S
- Depends on: T08.07.01, T08.01.05
- Spec: FR-THM-182, FR-THM-184, FR-THM-185
- Files: src/PowerSharp/Resources/Themes/PowerSharp.theme.xml
- Done when: The theme XML holds the designed colors, dark variant with inverted map, fonts with script fonts, three-entry format lists using `phClr` and empty object defaults, and loads with the theme reader.
- Tests: tests/PowerSharp.Tests/Themes/DefaultThemeResourceTests.cs loads the resource and checks components and schema validity.

#### T08.07.03 — BuiltInThemes API

- Status: done
- Estimate: S
- Depends on: T08.07.02
- Spec: FR-THM-185
- Files: src/PowerSharp/Themes/BuiltInThemes.cs
- Done when: `Default`, `Names` and `Get(name)` return fresh clones of embedded themes; unknown names throw `ArgumentException` listing valid names.
- Tests: tests/PowerSharp.Tests/Themes/BuiltInThemesTests.cs.

#### T08.07.04 — Accessibility report and threshold tests

- Status: done
- Estimate: S
- Depends on: T08.07.03, T08.02.04
- Spec: FR-THM-181, FR-THM-182
- Files: src/PowerSharp/Themes/ThemeAccessibilityReport.cs, src/PowerSharp/Themes/Theme.cs
- Done when: `Theme.CheckAccessibility()` reports contrast for dk1/lt1, dk2/lt2 and each accent against lt1 (and dk1 for the dark variant) and pairwise CIEDE2000 between accents, using chapter 04 `ColorMetrics`.
- Tests: tests/PowerSharp.Tests/Themes/DefaultThemeAccessibilityTests.cs asserts every threshold for the default theme and its variant.

### S08.08 — AI surface: DeckView fields and operations

- Status: todo
- Milestone: M1
- Priority: P0
- Depends on: S38.02, S38.03, S08.03, S08.06
- Spec: FR-THM-200, FR-THM-201, FR-THM-203
- Story: As an AI agent, I want to read a deck's theme and change themes, colors, fonts, color maps, overrides and shape styles through operations, so that I can restyle decks consistently.
- Acceptance criteria:
  1. DeckView emits the theme fields of chapter 08 §12.1.
  2. Every operation of chapter 08 §12.2 has schema, validation, apply, dry-run and rollback tests.

#### T08.08.01 — DeckView theme fields

- Status: todo
- Estimate: S
- Depends on: S38.02, T08.02.04
- Spec: FR-THM-200
- Files: src/PowerSharp/Agent/View/DeckViewThemes.cs
- Done when: Outline, Style and Full fields are emitted, including slot names for effective element colors.
- Tests: tests/PowerSharp.Tests/Agent/DeckViewThemeTests.cs snapshot-compares three decks.

#### T08.08.02 — Theme and design operations

- Status: in-progress (claude, 2026-12-22)
- Estimate: M
- Depends on: S38.03, T08.06.05, T38.16.01
- Spec: FR-THM-201
- Files: src/PowerSharp/Agent/Operations/Themes/ApplyThemeOp.cs, src/PowerSharp/Agent/Operations/Themes/ApplyDesignOp.cs, src/PowerSharp/Agent/Operations/Themes/ApplyColorVariantOp.cs, src/PowerSharp/Agent/Operations/Themes/RenameThemeOp.cs
- Done when: The four operations validate (PSA0801, PSA0802, PSA0806) and apply.
- Tests: tests/PowerSharp.Tests/Agent/Operations/ThemeOperationTests.cs.

#### T08.08.03 — Theme color, font and format operations

- Status: in-progress (claude, 2026-12-22)
- Estimate: M
- Depends on: S38.03, T08.04.05, T38.16.01
- Spec: FR-THM-201
- Files: src/PowerSharp/Agent/Operations/Themes/SetThemeColorsOp.cs, src/PowerSharp/Agent/Operations/Themes/SetThemeFontsOp.cs, src/PowerSharp/Agent/Operations/Themes/SetThemeFormatStyleOp.cs
- Done when: The operations validate (PSA0803–PSA0805) and apply to one or all masters.
- Tests: tests/PowerSharp.Tests/Agent/Operations/ThemeComponentOperationTests.cs.

#### T08.08.04 — Color map and override operations

- Status: in-progress (claude, 2026-12-22)
- Estimate: S
- Depends on: S38.03, T08.02.03, T38.16.01
- Spec: FR-THM-201
- Files: src/PowerSharp/Agent/Operations/Themes/SetColorMapOp.cs, src/PowerSharp/Agent/Operations/Themes/ThemeOverrideOps.cs
- Done when: `setColorMap`, `setThemeOverride` and `clearThemeOverride` validate (PSA0807, PSA0808) and apply.
- Tests: tests/PowerSharp.Tests/Agent/Operations/ColorMapOperationTests.cs.

#### T08.08.05 — setShapeStyle

- Status: in-progress (claude, 2026-12-22)
- Estimate: S
- Depends on: S38.03, T08.03.03, T38.16.01
- Spec: FR-THM-201
- Files: src/PowerSharp/Agent/Operations/Themes/SetShapeStyleOp.cs
- Done when: Style references are set or removed with PSA0809 and PSA0810 validation and list sizes in hints.
- Tests: tests/PowerSharp.Tests/Agent/Operations/SetShapeStyleOperationTests.cs.

#### T08.08.06 — convertColorsToTheme

- Status: in-progress (claude, 2026-12-22)
- Estimate: M
- Depends on: T08.08.05, T08.02.04, T38.16.01
- Spec: FR-THM-203
- Files: src/PowerSharp/Themes/ThemeColorConverter.cs, src/PowerSharp/Agent/Operations/Themes/ConvertColorsToThemeOp.cs
- Done when: Literal colors within `maxDeltaE` of a theme color become scheme references with transforms reproducing the literal within 0.5 CIEDE2000, in fills, lines, effects and text of the scope.
- Tests: tests/PowerSharp.Tests/Themes/ThemeColorConverterTests.cs checks round-trip color accuracy and untouched colors outside the threshold.

### S08.09 — AI surface: lint rules

- Status: todo
- Milestone: M1
- Priority: P1
- Depends on: S38.04, S08.08
- Spec: FR-THM-202
- Story: As an AI agent, I want theme findings with fixes, so that I can keep decks accessible and on-theme.
- Acceptance criteria:
  1. PSL0801–PSL0806 run in the core package with configurable thresholds.
  2. Suggested fixes clear or reduce their findings.

#### T08.09.01 — Contrast and distinguishability rules

- Status: in-progress (claude, 2026-12-22)
- Estimate: S
- Depends on: S38.04, T08.07.04
- Spec: FR-THM-202
- Files: src/PowerSharp/Agent/Lint/Rules/ThemeContrastRule.cs, src/PowerSharp/Agent/Lint/Rules/AccentDistinctnessRule.cs
- Done when: PSL0801 and PSL0802 report measured ratios and distances; PSL0801 suggests adjusted colors.
- Tests: tests/PowerSharp.Tests/Agent/Lint/ThemeContrastRulesTests.cs.

#### T08.09.02 — Missing script font rule

- Status: in-progress (claude, 2026-12-22)
- Estimate: S
- Depends on: S38.04, T08.03.04
- Spec: FR-THM-202
- Files: src/PowerSharp/Agent/Lint/Rules/MissingScriptFontRule.cs
- Done when: PSL0803 detects scripts in text with the chapter 11 UCD tables and reports empty theme slots without script entries.
- Tests: tests/PowerSharp.Tests/Agent/Lint/MissingScriptFontRuleTests.cs uses Japanese, Arabic and Thai fixtures.

#### T08.09.03 — Off-theme literal colors rule

- Status: in-progress (claude, 2026-12-22)
- Estimate: S
- Depends on: S38.04, T08.08.06
- Spec: FR-THM-202
- Files: src/PowerSharp/Agent/Lint/Rules/LiteralThemeColorRule.cs
- Done when: PSL0804 reports literal colors within the threshold and suggests `convertColorsToTheme`.
- Tests: tests/PowerSharp.Tests/Agent/Lint/LiteralThemeColorRuleTests.cs applies the fix and re-runs the rule.

#### T08.09.04 — Multiple themes and override rules

- Status: in-progress (claude, 2026-12-22)
- Estimate: XS
- Depends on: S38.04
- Spec: FR-THM-202
- Files: src/PowerSharp/Agent/Lint/Rules/MultipleThemesRule.cs, src/PowerSharp/Agent/Lint/Rules/ThemeOverrideRule.cs
- Done when: PSL0805 and PSL0806 report findings with suggested operations.
- Tests: tests/PowerSharp.Tests/Agent/Lint/ThemeStructureRulesTests.cs.

#### T08.09.05 — Catalog entries

- Status: in-progress (claude, 2026-12-22)
- Estimate: XS
- Depends on: T08.09.01, T08.09.02, T08.09.03, T08.09.04
- Spec: FR-THM-202
- Files: docs/agents/catalog/PSL08xx.md, docs/agents/catalog/PSA08xx.md
- Done when: Every PSL08xx and PSA08xx code has a catalog entry with remediation text.
- Tests: The chapter 38 catalog completeness check passes for the 08xx codes.

### S08.10 — Rendering contribution

- Status: todo
- Milestone: M2
- Priority: P0
- Depends on: T24.01.08, S24.02, S08.04
- Spec: RR-THM-001..005, RR-THM-007
- Story: As a rendering implementer, I want scene construction to use each page's effective theme, so that colors, style-matrix formatting and theme fonts render as in PowerPoint.
- Acceptance criteria:
  1. Display-list snapshots show slide-level color maps applied to master shapes.
  2. Style-matrix paints and background styles bind `phClr` correctly.

#### T08.10.01 — Page color context in scene construction

- Status: in-progress (claude, 2026-12-22)
- Estimate: S
- Depends on: T24.01.08, T08.02.04
- Spec: RR-THM-001
- Files: src/PowerSharp.Rendering/Scenes/PageColorContext.cs
- Done when: Scene construction resolves every color with the effective theme of the page being drawn, including inherited master and layout shapes.
- Tests: tests/PowerSharp.Rendering.Tests/Scenes/PageColorContextTests.cs snapshot-compares a slide with an inverted map over a master with themed shapes.

#### T08.10.02 — Style-matrix paints

- Status: in-progress (claude, 2026-12-22)
- Estimate: S
- Depends on: T08.10.01, S24.02
- Spec: RR-THM-002
- Files: src/PowerSharp.Rendering/Scenes/StyleMatrixPaints.cs
- Done when: Fills, lines and effects from style references are emitted with `phClr` bound to the reference color.
- Tests: tests/PowerSharp.Rendering.Tests/Scenes/StyleMatrixPaintsTests.cs.

#### T08.10.03 — Background styles

- Status: done
- Estimate: S
- Depends on: T08.10.01, T08.04.04
- Spec: RR-THM-003
- Files: src/PowerSharp.Rendering/Scenes/BackgroundPainter.cs
- Done when: `p:bgRef` backgrounds draw the selected background style with the reference color.
- Tests: tests/PowerSharp.Rendering.Tests/Scenes/BackgroundStyleRenderingTests.cs.

#### T08.10.04 — Theme fonts and fontRef colors in text rendering

- Status: in-progress (claude, 2026-12-22)
- Estimate: S
- Depends on: T08.10.01, S24.03, S12.02
- Spec: RR-THM-004, RR-THM-005
- Files: src/PowerSharp.Rendering/Scenes/TextThemeResolution.cs
- Done when: Text uses `fontRef` colors at the style level and theme typefaces resolve before chapter 12 matching.
- Tests: tests/PowerSharp.Rendering.Tests/Scenes/TextThemeResolutionTests.cs.

#### T08.10.05 — Notes and handout theme context

- Status: in-progress (claude, 2026-12-22)
- Estimate: XS
- Depends on: T08.10.01
- Spec: RR-THM-007
- Files: src/PowerSharp.Rendering/Scenes/PageColorContext.cs
- Done when: Notes pages and handouts use the notes and handout masters' themes and maps.
- Tests: tests/PowerSharp.Rendering.Tests/Scenes/NotesThemeContextTests.cs.

### S08.11 — Round-trip, conformance and fuzz tests

- Status: todo
- Milestone: M1
- Priority: P0
- Depends on: S36.03, S36.05, S36.06, S08.03, S07.12
- Spec: TR-THM-001, TR-THM-007, TR-THM-009
- Story: As the project owner, I want theme correctness and robustness enforced in CI, so that theme regressions and hostile theme files are caught.
- Acceptance criteria:
  1. Traceability, schema validation and fuzzing run in CI.
  2. The default theme deck opens in PowerPoint without repair.

#### T08.11.01 — Requirement traceability

- Status: in-progress (claude, 2026-12-22)
- Estimate: S
- Depends on: T36.01.01
- Spec: TR-THM-001
- Files: tests/PowerSharp.Tests/Traceability/ThemeTraceabilityTests.cs
- Done when: Every FR, SR, RR and IR row of chapter 08 is cited by at least one test.
- Tests: The traceability test with a negative fixture.

#### T08.11.02 — Default theme acceptance

- Status: todo
- Estimate: S
- Depends on: S07.12, S36.05
- Spec: TR-THM-007
- Files: tests/PowerSharp.Conformance/Themes/DefaultThemeAcceptanceTests.cs, docs/testing/manual/default-theme.md
- Done when: A deck created with `Create()` using the default theme and its dark variant validates against the schemas, and the manual record notes that PowerPoint opens it without repair.
- Tests: The acceptance test validates the saved deck.

#### T08.11.03 — Schema validation of theme parts

- Status: todo
- Estimate: S
- Depends on: S36.05, T08.01.07
- Spec: TR-THM-002
- Files: tests/PowerSharp.Conformance/Themes/ThemeSchemaTests.cs
- Done when: Theme and override parts written by PowerSharp validate against the ECMA-376 schemas.
- Tests: The schema test saves the fixture decks and validates the parts.

#### T08.11.04 — Theme reader fuzzing

- Status: in-progress (claude, 2026-12-22)
- Estimate: S
- Depends on: S36.06, T08.01.07
- Spec: TR-THM-009
- Files: fuzz/ThemeReader/Program.cs
- Done when: The theme and override readers are fuzzed nightly from the fixture seeds with no crash, hang or limit breach.
- Tests: Seed replay in tests/PowerSharp.Tests/Fuzz/ThemeFuzzReplayTests.cs.

### S08.12 — Visual tests

- Status: todo
- Milestone: M2
- Priority: P0
- Depends on: S08.10, S36.04
- Spec: TR-THM-003..005, TR-THM-008
- Story: As the project owner, I want visual proof that theme colors, style-matrix formatting and theme fonts match PowerPoint, so that themed decks look identical.
- Acceptance criteria:
  1. Swatch, style-matrix, theme-font and theme-application fixtures meet their tolerances.

#### T08.12.01 — Color swatch decks

- Status: in-progress (claude, 2026-12-22)
- Estimate: M
- Depends on: T08.10.01
- Spec: TR-THM-003
- Files: corpus/visual/themes/swatches/, tests/PowerSharp.Visual/Themes/SwatchColorTests.cs
- Done when: Swatch decks for every slot, mapped name, inverted map, override and transform are within CIEDE2000 1.0 of PowerPoint renders.
- Tests: The swatch test samples each swatch center and compares colors.

#### T08.12.02 — Style-matrix visual fixtures

- Status: in-progress (claude, 2026-12-22)
- Estimate: S
- Depends on: T08.10.02, T08.10.03
- Spec: TR-THM-004
- Files: corpus/visual/themes/style-matrix/, tests/PowerSharp.Visual/Themes/StyleMatrixVisualTests.cs
- Done when: Fixtures for every index class and reference-color case meet SSIM ≥ 0.98, and the answers to chapter 08 open questions 2 and 3 are recorded.
- Tests: The visual test compares against PowerPoint references.

#### T08.12.03 — Theme font fixtures

- Status: in-progress (claude, 2026-12-22)
- Estimate: M
- Depends on: T08.10.04
- Spec: TR-THM-005
- Files: corpus/fixtures/themes/fonts/, tests/PowerSharp.Conformance/Themes/ThemeFontFixtureTests.cs, docs/testing/manual/theme-fonts.md
- Done when: Resolved typefaces for the multilingual fixtures match those recorded from PowerPoint's PDF export.
- Tests: The fixture test compares resolved typefaces per run with the recorded list.

#### T08.12.04 — Theme and design application visuals

- Status: in-progress (claude, 2026-12-22)
- Estimate: S
- Depends on: T08.12.01, T08.06.05
- Spec: TR-THM-008
- Files: corpus/visual/themes/apply/, tests/PowerSharp.Visual/Themes/ApplyThemeVisualTests.cs
- Done when: `ApplyTheme` and `ApplyDesign` results match PowerPoint's Design-tab results with SSIM ≥ 0.97.
- Tests: The visual test compares against PowerPoint references.

### S08.13 — Performance, documentation and samples

- Status: todo
- Milestone: M1
- Priority: P1
- Depends on: S08.06, S08.08
- Spec: NFR-THM-001..004, FR-THM-162
- Story: As a server developer and new user, I want fast theme resolution and clear guidance, so that theming is cheap and easy to adopt.
- Acceptance criteria:
  1. Benchmarks meet NFR-THM-001..004.
  2. Documentation and a sample cover themes, color maps, style references and applying themes.

#### T08.13.01 — Theme benchmarks

- Status: in-progress (claude, 2026-12-22)
- Estimate: S
- Depends on: T08.06.03
- Spec: NFR-THM-001..004
- Files: benchmarks/PowerSharp.Benchmarks/Themes/ThemeBenchmarks.cs
- Done when: Benchmarks measure effective-theme lookup and composition, bulk color resolution, theme parsing and `ApplyTheme` on 500 slides against the budgets.
- Tests: The nightly budget check.

#### T08.13.02 — Theme documentation

- Status: todo
- Estimate: S
- Depends on: T08.06.05
- Spec: FR-THM-162
- Files: docs/user/themes.md
- Done when: The page explains themes, overrides, color maps, `phClr`, style references, theme fonts and applying themes and designs.
- Tests: The docs link checker passes.

#### T08.13.03 — Rebranding sample

- Status: todo
- Estimate: XS
- Depends on: T08.06.05
- Spec: FR-THM-162
- Files: samples/Themes/Rebrand.cs
- Done when: A sample loads a deck, applies a team-authored theme and color variant and saves a valid deck in CI.
- Tests: CI runs the sample and validates its output.

### S08.14 — AI surface: TemplateView theme contributions

- Status: todo
- Milestone: M2
- Priority: P0
- Depends on: S38.07, S08.08
- Spec: FR-THM-204
- Story: As an AI agent generating decks, I want the template's theme colors and fonts in TemplateView, so that I can choose on-brand colors and fonts.
- Acceptance criteria:
  1. TemplateView lists each master's theme colors with slot names and hex values, and its fonts.

#### T08.14.01 — TemplateView theme fields

- Status: todo
- Estimate: S
- Depends on: S38.07, T08.08.01
- Spec: FR-THM-204
- Files: src/PowerSharp/Agent/View/TemplateViewThemes.cs
- Done when: Colors and fonts per master are emitted with deterministic ordering.
- Tests: tests/PowerSharp.Tests/Agent/TemplateViewThemeTests.cs snapshot-compares the default template and a corpus template.

#### T08.14.02 — Variant listing

- Status: in-progress (claude, 2026-12-22)
- Estimate: XS
- Depends on: T08.14.01
- Spec: FR-THM-204
- Files: src/PowerSharp/Agent/View/TemplateViewThemes.cs
- Done when: Extra color schemes are listed by name with their slot colors so agents can pick `applyColorVariant` arguments.
- Tests: tests/PowerSharp.Tests/Agent/TemplateViewThemeTests.cs covers the default theme's dark variant.

#### T08.14.03 — Agent theme guide

- Status: in-progress (claude, 2026-12-22)
- Estimate: XS
- Depends on: T08.14.02
- Spec: FR-THM-204
- Files: docs/agents/theme-operations.md
- Done when: Each theme operation has an example request and result validated against the published schemas.
- Tests: CI validates the examples against the operation schemas.
