# E07 — Presentation document model

- Status: todo
- Milestones: M1, M2, M3
- Priority: P0
- Spec: [07-document-model.md](../spec/07-document-model.md)
- Depends on: E01, E04, E05, E06
- Goal: The page hierarchy, placeholders, headers and footers, sections, comments, properties, custom data, hyperlinks, view and show settings, cloning and import exist as a tested, format-agnostic model with PPTX mappings and a complete AI surface, so every other area epic can attach its content to slides.

## Scope

Model types, editing operations, effective placeholder chain, deterministic identifiers, PPTX mappings for placeholders, headers and footers, sections, comments, document properties, custom XML, tags and hyperlinks, default content authored by the team, load options and inspection contracts, DeckView/TemplateView fields, operations and lint rules for this area, page composition rules for rendering, and the tests and benchmarks for all of it. The PPTX part framework and the presentation, slide, master, layout, notes, presProps and viewProps part readers and writers are E21 (S21.04). Shapes, text, themes, fills, charts and media are their own epics; PPT and ODP mappings are E22 and E23.

## Exit criteria

1. Every requirement in chapter 07 sections 4, 5, 7, 9 and 12 is implemented and cited by at least one passing test (TR-DOM-001).
2. The M1 corpus round-trips with zero semantic diffs in every element chapter 07 maps (TR-DOM-014), and fixtures for placeholders, headers and footers, comments, properties and hyperlinks pass (TR-DOM-002..008).
3. `Presentation.Create()` plus one slide per default layout validates against the schemas and opens in PowerPoint and LibreOffice without repair (TR-DOM-010).
4. All operations, DeckView fields and lint rules of chapter 07 section 12 exist with schema, validation, apply, dry-run and rollback tests.
5. Benchmarks NFR-DOM-001..006 meet their budgets on the reference machine.

## Stories

### S07.01 — Presentation and slide hierarchy model

- Status: todo
- Milestone: M1
- Priority: P0
- Depends on: S01.04, S01.06, S04.01
- Spec: FR-DOM-001..007, FR-DOM-020, FR-DOM-026, FR-DOM-027, FR-DOM-031, FR-DOM-032, FR-DOM-040..042, FR-DOM-055, FR-DOM-080..082, FR-DOM-084, FR-DOM-085, IR-DOM-001..004
- Story: As a model implementer, I want the presentation root and the six page kinds with their identities and sizes, so that every area epic has pages to attach content to.
- Acceptance criteria:
  1. The six sealed page kinds exist under `SlideBase`, owned by a `Presentation`, with no content members owned by other epics yet.
  2. Slide, master and layout IDs follow INV-DOM-2 and are never reused.
  3. Slide size, notes size, first slide number and presentation settings hold declared values with the chapter 07 defaults.

#### T07.01.01 — Page kinds and SlideBase

- Status: done
- Estimate: M
- Depends on: T01.04.01
- Spec: FR-DOM-005, IR-DOM-001
- Files: src/PowerSharp/Slides/SlideBase.cs, src/PowerSharp/Slides/Slide.cs, src/PowerSharp/Slides/SlideLayout.cs, src/PowerSharp/Slides/SlideMaster.cs, src/PowerSharp/Slides/NotesSlide.cs, src/PowerSharp/Slides/NotesMaster.cs, src/PowerSharp/Slides/HandoutMaster.cs, src/PowerSharp/Slides/PageKind.cs
- Done when: The six sealed classes derive from abstract `SlideBase` (a `ModelNode`) with `Kind`, `Name` and `CreationId`; members owned by other epics (shapes, background, theme, controls, timing) are absent and documented as added by those epics; every setter raises the version through `OnChanged`.
- Tests: tests/PowerSharp.Tests/Slides/PageKindTests.cs asserts kinds, parent ownership, name changes incrementing `Version` once, and that a page cannot be attached to two presentations.

#### T07.01.02 — Presentation root collections and lookup

- Status: done
- Estimate: M
- Depends on: T07.01.01, T01.09.02
- Spec: FR-DOM-001, FR-DOM-002, FR-DOM-004, IR-DOM-002
- Files: src/PowerSharp/Presentation.cs, src/PowerSharp/Slides/SlideCollection.cs, src/PowerSharp/Slides/MasterCollection.cs, src/PowerSharp/Slides/LayoutCollection.cs, src/PowerSharp/Slides/PresentationLayouts.cs, src/PowerSharp/Slides/PageIndex.cs
- Done when: `Presentation` exposes `Slides`, `Masters`, `Layouts`, `NotesMaster`, `HandoutMaster` and `SourceFormat`; collections implement `IReadOnlyList<T>` with internal attach and detach for readers; `FindById` uses an index maintained on attach and detach.
- Tests: tests/PowerSharp.Tests/Slides/PresentationRootTests.cs covers empty collections never null, master-then-layout order in `Layouts`, `FindById` for every page kind with IDs and after removal, and `SourceFormat` null after `Create`.

#### T07.01.03 — Slide, master and layout ID spaces

- Status: done
- Estimate: S
- Depends on: T01.04.02, T07.01.02
- Spec: FR-DOM-042, FR-DOM-020
- Files: src/PowerSharp/Slides/PageIdSpace.cs
- Done when: Slide IDs are allocated per FR-DOM-021 within 256..2147483647 (largest ever used + 1, then lowest never used, then `ResourceLimitExceededException`); masters and layouts share one space ≥ 2147483648; IDs read from files are reserved.
- Tests: tests/PowerSharp.Tests/Slides/PageIdSpaceTests.cs covers range bounds, shared master/layout space, the next-ID rule after deletions, the fallback at the maximum and exhaustion.

#### T07.01.04 — Slide size, notes size and first slide number

- Status: done
- Estimate: S
- Depends on: T07.01.02
- Spec: FR-DOM-080..082, FR-DOM-084, FR-DOM-085
- Files: src/PowerSharp/Slides/SlideSize.cs, src/PowerSharp/Slides/SlideSizePreset.cs, src/PowerSharp/Presentation.cs
- Done when: `SlideSize` derives orientation, `FromPreset` returns the chapter 07 §6.4 table (measured presets throw `NotSupportedException` until T07.13.04 fills them), `NotesSize` accepts positive values up to 51206400 EMU and `FirstSlideNumber` accepts 0..9999 through the setter while keeping loaded values.
- Tests: tests/PowerSharp.Tests/Slides/SlideSizeTests.cs covers every confirmed preset in both orientations, orientation derivation for square sizes, and validation failures.

#### T07.01.05 — Presentation settings and page flags

- Status: done
- Estimate: S
- Depends on: T07.01.01
- Spec: FR-DOM-003, FR-DOM-026, FR-DOM-027, FR-DOM-031, FR-DOM-032, FR-DOM-040, FR-DOM-041, FR-DOM-055
- Files: src/PowerSharp/Slides/PresentationSettings.cs, src/PowerSharp/Slides/SlideLayoutType.cs, src/PowerSharp/Slides/Slide.cs, src/PowerSharp/Slides/SlideLayout.cs, src/PowerSharp/Slides/SlideMaster.cs, src/PowerSharp/Slides/NotesSlide.cs
- Done when: `PresentationSettings` holds the ten nullable attributes with defaults; slides expose `Hidden`, `Index`, `Number`, `ShowMasterShapes` and `ShowMasterPlaceholderAnimations`; layouts expose `LayoutType` (36 values plus `Unknown` with raw token), `MatchingName`, `Preserve`, `UserDrawn`; masters expose `Preserve`.
- Tests: tests/PowerSharp.Tests/Slides/PageFlagsTests.cs covers defaults when null, `Number` with hidden slides and `FirstSlideNumber` changes, and `Unknown` layout tokens keeping their spelling.

#### T07.01.06 — Deterministic identifier service

- Status: done
- Estimate: S
- Depends on: T01.04.02
- Spec: FR-DOM-006, FR-DOM-150
- Files: src/PowerSharp/Model/DeterministicIds.cs, src/PowerSharp/CreateOptions.cs, src/PowerSharp/LoadOptions.cs
- Done when: Seeds follow chapter 07 §6.10 (option, main-part hash, or `TimeProvider` ticks for `Create`); GUIDs are UUID version 5 with kind and counter names; creation IDs skip 0 and used values; counters only increase.
- Tests: tests/PowerSharp.Tests/Model/DeterministicIdsTests.cs asserts golden GUIDs and creation IDs for a fixed seed, independence of kinds, and identical sequences for identical seeds.

### S07.02 — Placeholders and the placeholder chain

- Status: todo
- Milestone: M1
- Priority: P0
- Depends on: S07.01, S09.01, S01.06
- Spec: FR-DOM-100..111, SR-DOM-030..033
- Story: As a text and shape implementer, I want placeholders to bind to their layout and master counterparts exactly as PowerPoint does, so that inherited position, formatting and text styles resolve correctly.
- Acceptance criteria:
  1. Matching follows chapter 07 §6.1, including index matching per [MS-OI29500] 2.1.1127 and the 4294967295 sentinel.
  2. Effective values report `Layout` and `Master` levels through the shared resolver.
  3. The PowerPoint-authored fixture set matches its golden bindings.

#### T07.02.01 — Placeholder value type and enums

- Status: done
- Estimate: S
- Depends on: T07.01.01
- Spec: FR-DOM-100, FR-DOM-101, FR-DOM-111
- Files: src/PowerSharp/Placeholders/Placeholder.cs, src/PowerSharp/Placeholders/PlaceholderType.cs, src/PowerSharp/Placeholders/PlaceholderSize.cs, src/PowerSharp/Placeholders/PlaceholderOrientation.cs, src/PowerSharp/Placeholders/PlaceholderKind.cs
- Done when: `Placeholder` is a readonly record struct with nullable `Index`, `EffectiveIndex`, `NoLayoutCounterpart`, and `Unknown` type keeping the raw token (including the `cameo` extension token).
- Tests: tests/PowerSharp.Tests/Placeholders/PlaceholderTests.cs covers defaults, effective index, equality and raw-token retention.

#### T07.02.02 — Shape placeholder member and prompt text

- Status: done
- Estimate: S
- Depends on: T07.02.01
- Spec: FR-DOM-100, FR-DOM-108
- Files: src/PowerSharp/Shapes/Shape.Placeholder.cs
- Done when: A partial of the chapter 09 `Shape` class adds `Placeholder?` and `PromptText` (text of layout and master placeholders); setting `Placeholder` raises the version and invalidates chain caches.
- Tests: tests/PowerSharp.Tests/Placeholders/ShapePlaceholderTests.cs covers set and clear, prompt text on layouts and null on slides.

#### T07.02.03 — Placeholder matcher

- Status: done
- Estimate: M
- Depends on: T07.02.02
- Spec: FR-DOM-101..104, FR-DOM-110
- Files: src/PowerSharp/Placeholders/PlaceholderMatcher.cs, src/PowerSharp/Placeholders/PlaceholderBinding.cs
- Done when: Slide-to-layout, layout-to-master and notes-to-notes-master matching implement every step of chapter 07 §6.1 with the type classes; `ExplainPlaceholderBinding` returns the rule and candidates; type-fallback and unmatched cases emit `PS0710` through the diagnostics sink.
- Tests: tests/PowerSharp.Tests/Placeholders/PlaceholderMatcherTests.cs builds synthetic layouts for index match, absent idx (0), 4294967295, title-class and singleton fallbacks, body-class layout-to-master mapping, and notes types.

#### T07.02.04 — Chain levels in the effective-value resolver

- Status: done
- Estimate: M
- Depends on: T07.02.03, T01.06.02
- Spec: FR-DOM-105, FR-DOM-106
- Files: src/PowerSharp/Placeholders/PlaceholderChain.cs, src/PowerSharp/Model/Effective/ChainLevels.Placeholder.cs
- Done when: `GetPlaceholderParent` and `GetPlaceholderChain` are cached per presentation version; the resolver exposes `Layout` and `Master` levels that area chapters plug property groups into.
- Tests: tests/PowerSharp.Tests/Placeholders/PlaceholderChainTests.cs asserts cache reuse, invalidation after a layout change, and source levels for a synthetic property group.

#### T07.02.05 — Text-style class for orphan placeholders

- Status: done
- Estimate: XS
- Depends on: T07.02.03
- Spec: FR-DOM-107
- Files: src/PowerSharp/Placeholders/PlaceholderChain.cs
- Done when: `GetTextStyleClass(shape)` returns `Title`, `Body` or `Other` from the placeholder type class, for use by chapter 11 when no parent exists.
- Tests: tests/PowerSharp.Tests/Placeholders/TextStyleClassTests.cs covers every `PlaceholderType`.

#### T07.02.06 — PPTX mapping of p:ph

- Status: done
- Estimate: S
- Depends on: T07.02.01, S21.01, S21.02, S21.03
- Spec: SR-DOM-030..033
- Files: src/PowerSharp/Formats/Pptx/Mapping/PlaceholderMapper.cs
- Done when: Read and write helpers map every attribute with defaults and absent `idx`, keep unknown type tokens, and preserve the [MS-PPTX] 2.22 type extension; the chapter 09 `p:nvPr` reader calls them.
- Tests: tests/PowerSharp.Tests/Formats/Pptx/PlaceholderMapperTests.cs round-trips every token, the defaults and the cameo extension byte for byte.

#### T07.02.07 — PowerPoint placeholder fixture set

- Status: done
- Estimate: M
- Depends on: T07.02.04, S21.04, T36.01.01
- Spec: FR-DOM-102..104, FR-DOM-111
- Files: corpus/fixtures/placeholders/ (generators), corpus/manifest/team-authored.json, tests/PowerSharp.Tests/Placeholders/PlaceholderFixtureTests.cs, tests/PowerSharp.Conformance/DocumentModel/placeholder-bindings.json
- Done when: Team-authored PowerPoint files cover every rule of chapter 07 §6.1 and a cameo placeholder, with golden bindings in JSON (TR-DOM-002).
- Tests: The fixture test loads each file and compares every placeholder's parent ref and rule with the golden JSON.

### S07.03 — Sections

- Status: todo
- Milestone: M1
- Priority: P0
- Depends on: S07.01, S21.03
- Spec: FR-DOM-140..150, SR-DOM-012
- Story: As a deck author, I want named sections that always stay consistent with the slide order, so that large decks stay organized after any edit.
- Acceptance criteria:
  1. INV-DOM-5 holds after every slide and section operation (property-based test).
  2. Sections round-trip through `p14:sectionLst`, and inconsistent files are repaired with `PS0705`.

#### T07.03.01 — Section model and partition index

- Status: done
- Estimate: M
- Depends on: T07.01.02, T07.01.06
- Spec: FR-DOM-140, FR-DOM-141, FR-DOM-150
- Files: src/PowerSharp/Sections/Section.cs, src/PowerSharp/Sections/SectionCollection.cs, src/PowerSharp/Sections/SectionIndex.cs
- Done when: Sections are stored as ordered (section, start, count) runs; `Section.Slides`, `FirstSlide` and `Slide.Section` are O(log n); GUIDs and ref numbers come from the deterministic service.
- Tests: tests/PowerSharp.Tests/Sections/SectionIndexTests.cs covers empty sections at start, middle and end, lookup by slide, and ref-number allocation.

#### T07.03.02 — Section operations

- Status: done
- Estimate: M
- Depends on: T07.03.01
- Spec: FR-DOM-142..147, FR-DOM-149
- Files: src/PowerSharp/Sections/SectionCollection.cs
- Done when: `Add` (split and "Default Section" creation), `AddEmpty`, `Append`, `Remove` in both modes, `Move`, `MoveSlides` and `Clear` behave as specified; removal with slides uses the slide-removal cascade hook.
- Tests: tests/PowerSharp.Tests/Sections/SectionOperationTests.cs has one test per requirement including first-section removal and removing the last section.

#### T07.03.03 — Section maintenance on slide changes

- Status: done
- Estimate: S
- Depends on: T07.03.01
- Spec: FR-DOM-141, FR-DOM-148
- Files: src/PowerSharp/Sections/SectionIndex.cs, src/PowerSharp/Slides/SlideCollection.cs
- Done when: Internal insert, move and remove paths update section runs per chapter 07 §6.5 in O(number of sections).
- Tests: tests/PowerSharp.Tests/Sections/SectionPropertyTests.cs runs 10000 random operation sequences and asserts INV-DOM-5 after each step (TR-DOM-004).

#### T07.03.04 — p14:sectionLst mapping and load repair

- Status: done
- Estimate: M
- Depends on: T07.03.02, S21.01, S21.02
- Spec: SR-DOM-012, FR-DOM-141
- Files: src/PowerSharp/Formats/Pptx/Mapping/SectionListMapper.cs
- Done when: The extension is read and written with braced upper-case GUIDs; repairs of chapter 07 §6.5 run on load with `PS0705`; files without sections write no extension.
- Tests: tests/PowerSharp.Tests/Formats/Pptx/SectionListMapperTests.cs round-trips fixtures and checks each repair case (unknown IDs, duplicates, unlisted slides, non-contiguous runs).

### S07.04 — Comments

- Status: todo
- Milestone: M1
- Priority: P0
- Depends on: S07.01
- Spec: FR-DOM-160..174
- Story: As a reviewer-tool developer, I want one comment model for legacy and modern threaded comments, so that I can read, add, reply to and resolve comments regardless of how the file stores them.
- Acceptance criteria:
  1. Authors, comments, replies, status and anchors behave as specified for both storages.
  2. Conversion between storages follows chapter 07 §6.8 and reports losses.

#### T07.04.01 — Comment authors

- Status: done
- Estimate: S
- Depends on: T07.01.06
- Spec: FR-DOM-160..162
- Files: src/PowerSharp/Comments/CommentAuthor.cs, src/PowerSharp/Comments/CommentAuthorCollection.cs
- Done when: Authors carry legacy and modern identities, `Add` assigns both, finders compare ordinally, and removal cascades to the author's comments and replies.
- Tests: tests/PowerSharp.Tests/Comments/CommentAuthorTests.cs covers ID allocation, finders and cascade removal.

#### T07.04.02 — Comment model and slide comment collection

- Status: done
- Estimate: M
- Depends on: T07.04.01
- Spec: FR-DOM-163, FR-DOM-164, FR-DOM-173, FR-DOM-174
- Files: src/PowerSharp/Comments/Comment.cs, src/PowerSharp/Comments/SlideCommentCollection.cs, src/PowerSharp/Comments/CommentStorage.cs, src/PowerSharp/Presentation.cs
- Done when: `Slide.Comments.Add` picks storage per FR-DOM-164 and takes `Created` from the `TimeProvider`; `EnumerateComments` is depth-first in slide order; ref numbers are allocated and never reused.
- Tests: tests/PowerSharp.Tests/Comments/CommentModelTests.cs uses a fixed `TimeProvider` and asserts storage choice, ordering and ref numbers after deletions.

#### T07.04.03 — Replies and status

- Status: done
- Estimate: S
- Depends on: T07.04.02
- Spec: FR-DOM-165, FR-DOM-166, FR-DOM-172
- Files: src/PowerSharp/Comments/Comment.cs
- Done when: Replies attach to top-level comments in both storages; status works on modern comments and throws on legacy ones; the optional modern attributes are exposed.
- Tests: tests/PowerSharp.Tests/Comments/CommentReplyTests.cs covers reply-to-reply flattening, legacy status failure and attribute defaults.

#### T07.04.04 — Anchors and shape-deletion retargeting

- Status: done
- Estimate: S
- Depends on: T07.04.02, S09.01
- Spec: FR-DOM-167, FR-DOM-168
- Files: src/PowerSharp/Comments/CommentAnchor.cs, src/PowerSharp/Comments/CommentAnchorTracker.cs
- Done when: Anchors validate against the comment's slide; deleting an anchored shape retargets its comments to `SlideAnchor` and reports `PS0709`.
- Tests: tests/PowerSharp.Tests/Comments/CommentAnchorTests.cs covers each anchor kind, invalid anchors and the deletion hook.

#### T07.04.05 — Legacy indexes and positions

- Status: done
- Estimate: S
- Depends on: T07.04.02
- Spec: FR-DOM-169, FR-DOM-175
- Files: src/PowerSharp/Comments/LegacyCommentIndex.cs, src/PowerSharp/Model/MasterUnits.cs
- Done when: Indexes are `lastIdx + 1` per author; eighth-point and master-unit conversions round half away from zero and round-trip exactly.
- Tests: tests/PowerSharp.Tests/Comments/LegacyCommentIndexTests.cs and tests/PowerSharp.Tests/Model/MasterUnitsTests.cs (exhaustive round trip for 0..100000).

#### T07.04.06 — Storage conversion

- Status: done
- Estimate: M
- Depends on: T07.04.03, T07.04.04, T07.04.05
- Spec: FR-DOM-170, FR-DOM-171
- Files: src/PowerSharp/Comments/CommentStorageConverter.cs
- Done when: Both directions follow chapter 07 §6.8, rich modern bodies survive while text is unchanged, and losses are reported once per slide as `PS0721`.
- Tests: tests/PowerSharp.Tests/Comments/CommentStorageConverterTests.cs converts threaded comments both ways and checks positions, replies, dropped fields and diagnostics.

### S07.05 — Document properties, custom XML, tags and customer data

- Status: todo
- Milestone: M1
- Priority: P0
- Depends on: S07.01, S01.07
- Spec: FR-DOM-180..190, FR-DOM-200..207
- Story: As a content-processing developer, I want typed document properties and the custom data stores, so that metadata and integration data survive edits and can be queried.
- Acceptance criteria:
  1. Core, extended and custom properties hold every value kind and keep raw variants.
  2. Custom XML parts, tags and customer data lists behave as specified on the presentation and every page.

#### T07.05.01 — Core and extended properties

- Status: done
- Estimate: S
- Depends on: T07.01.02
- Spec: FR-DOM-180, FR-DOM-181, FR-DOM-187
- Files: src/PowerSharp/Properties/DocumentProperties.cs, src/PowerSharp/Properties/CoreProperties.cs, src/PowerSharp/Properties/ExtendedProperties.cs, src/PowerSharp/Properties/HeadingPair.cs
- Done when: All listed properties exist as nullable declared values; statistics are read-only; `ClearBuiltIn` and `Clone` behave as specified.
- Tests: tests/PowerSharp.Tests/Properties/BuiltInPropertiesTests.cs covers nulls, read-only statistics, `ClearBuiltIn` and deep clones.

#### T07.05.02 — PropertyValue

- Status: done
- Estimate: M
- Depends on: none
- Spec: FR-DOM-184, FR-DOM-185
- Files: src/PowerSharp/Properties/PropertyValue.cs, src/PowerSharp/Properties/PropertyValueKind.cs
- Done when: The struct represents all fifteen kinds without boxing, `TryGet` overloads return false for other kinds, `Raw` keeps the variant XML, and equality is by kind and value.
- Tests: tests/PowerSharp.Tests/Properties/PropertyValueTests.cs covers every kind, conversions that must fail and raw retention.

#### T07.05.03 — Custom property collection

- Status: done
- Estimate: S
- Depends on: T07.05.02
- Spec: FR-DOM-183, FR-DOM-190
- Files: src/PowerSharp/Properties/CustomPropertyCollection.cs, src/PowerSharp/Properties/CustomProperty.cs
- Done when: Names compare ordinally ignoring case, invalid names throw, order is kept, and duplicates from files keep the first and preserve the rest with `PS0714`.
- Tests: tests/PowerSharp.Tests/Properties/CustomPropertyCollectionTests.cs covers set, replace, remove, case-insensitive lookup, limits and duplicate handling.

#### T07.05.04 — Timestamp and revision policy

- Status: done
- Estimate: S
- Depends on: T07.05.01, T01.08.01
- Spec: FR-DOM-188, FR-DOM-189
- Files: src/PowerSharp/Properties/PropertyUpdatePolicy.cs, src/PowerSharp/SaveOptions.cs
- Done when: `Create` sets `Created` from the `TimeProvider`; writers ask the policy to apply `UpdateModifiedTime`, `IncrementRevision` and `removePersonalInfoOnSave` to a copy of the properties before serializing.
- Tests: tests/PowerSharp.Tests/Properties/PropertyUpdatePolicyTests.cs with a fixed `TimeProvider` asserts each flag alone and combined, and that the model itself is not mutated by saving.

#### T07.05.05 — Document statistics

- Status: done
- Estimate: M
- Depends on: T07.05.01, S09.01, S11.01
- Spec: FR-DOM-182
- Files: src/PowerSharp/Properties/DocumentStatistics.cs
- Done when: Statistics, heading pairs and titles of parts are computed per chapter 07 §6.9 for the `Always` and `UpdateIfModified` policies.
- Tests: tests/PowerSharp.Tests/Properties/DocumentStatisticsTests.cs compares golden values for three synthetic decks (words with non-ASCII white space, hidden slides, media).

#### T07.05.06 — Custom XML parts

- Status: done
- Estimate: M
- Depends on: T07.01.06, S06.02
- Spec: FR-DOM-200..202, FR-DOM-204, FR-DOM-206, FR-DOM-207
- Files: src/PowerSharp/CustomData/CustomXmlPart.cs, src/PowerSharp/CustomData/CustomXmlPartCollection.cs
- Done when: Bytes live in the blob store; well-formedness is checked with the secure reader factory; item IDs are unique with deterministic new GUIDs; references are counted and cleared on removal.
- Tests: tests/PowerSharp.Tests/CustomData/CustomXmlPartTests.cs covers UTF-8 and UTF-16 inputs kept byte for byte, malformed input, DTD rejection, ID collisions and shared references.

#### T07.05.07 — Tags and customer data

- Status: done
- Estimate: S
- Depends on: T07.05.06
- Spec: FR-DOM-203, FR-DOM-205
- Files: src/PowerSharp/CustomData/CustomData.cs, src/PowerSharp/CustomData/TagCollection.cs, src/PowerSharp/CustomData/Tag.cs, src/PowerSharp/Slides/SlideBase.cs
- Done when: `CustomData` exists on the presentation and every page (shapes get it from E09), tags keep order and spelling with case-insensitive names, and empty names are rejected.
- Tests: tests/PowerSharp.Tests/CustomData/TagCollectionTests.cs covers indexer set and get, case-insensitive lookup, order after removal and rejection rules.

### S07.06 — Headers and footers

- Status: todo
- Milestone: M1
- Priority: P0
- Depends on: S07.02, S11.01
- Spec: FR-DOM-120..129, SR-DOM-026
- Story: As a document-generation developer, I want to show footers, dates and slide numbers on every page kind the way PowerPoint's dialog does, so that generated decks look correct in PowerPoint.
- Acceptance criteria:
  1. Visibility and text changes on slides, notes, layouts, masters and handouts follow chapter 07 §6.2.
  2. Applying settings through the API produces the same XML as PowerPoint for the fixture decks.

#### T07.06.01 — Header/footer flags

- Status: done
- Estimate: XS
- Depends on: T07.01.05
- Spec: FR-DOM-120
- Files: src/PowerSharp/HeaderFooter/HeaderFooterFlags.cs, src/PowerSharp/HeaderFooter/HeaderFooterRules.cs
- Done when: `HeaderFooterFlags` exists on masters, layouts and the notes and handout masters, and `GetEffectiveFlags(layout)` implements chapter 07 §6.2 step 1.
- Tests: tests/PowerSharp.Tests/HeaderFooter/HeaderFooterFlagsTests.cs covers null versus present flags and layout-over-master precedence.

#### T07.06.02 — Item visibility on slides and notes slides

- Status: done
- Estimate: M
- Depends on: T07.06.01, T07.02.03
- Spec: FR-DOM-121, FR-DOM-122, FR-DOM-126
- Files: src/PowerSharp/HeaderFooter/SlideHeaderFooter.cs
- Done when: Visibility reads placeholder presence; showing an item copies it from the layout or master with the same idx and no transform; hiding deletes it; header items work only on notes slides.
- Tests: tests/PowerSharp.Tests/HeaderFooter/SlideHeaderFooterTests.cs covers each item, layout-less fallback to the master, the missing-source exception and header rejection on slides.

#### T07.06.03 — Item text and date fields

- Status: done
- Estimate: S
- Depends on: T07.06.02, S11.01
- Spec: FR-DOM-123..125, FR-DOM-129
- Files: src/PowerSharp/HeaderFooter/SlideHeaderFooter.cs, src/PowerSharp/HeaderFooter/DateTimeItem.cs
- Done when: Footer and header text live in placeholder text; date items support fixed text and `datetime`/`datetime1`..`datetime13` fields with language and deterministic field GUIDs; slide-number items contain a `slidenum` field.
- Tests: tests/PowerSharp.Tests/HeaderFooter/HeaderFooterTextTests.cs inspects the generated text bodies and fields.

#### T07.06.04 — Apply to dependents and presentation-wide apply

- Status: done
- Estimate: M
- Depends on: T07.06.03
- Spec: FR-DOM-127, FR-DOM-128
- Files: src/PowerSharp/HeaderFooter/PresentationHeaderFooter.cs, src/PowerSharp/HeaderFooter/HeaderFooterSettings.cs, src/PowerSharp/Slides/SlideLayout.cs, src/PowerSharp/Slides/SlideMaster.cs
- Done when: `ApplyHeaderFooterToDependents` and `Presentation.HeaderFooter.Apply` follow chapter 07 §6.2 step 4 for every scope, including `ExcludeTitleSlides` and flag updates.
- Tests: tests/PowerSharp.Tests/HeaderFooter/PresentationHeaderFooterTests.cs covers slides, notes and handout scopes and title exclusion.

#### T07.06.05 — p:hf mapping

- Status: done
- Estimate: XS
- Depends on: T07.06.01, S21.01, S21.02
- Spec: SR-DOM-026
- Files: src/PowerSharp/Formats/Pptx/Mapping/HeaderFooterMapper.cs
- Done when: `p:hf` is read and written on the four page kinds with true defaults, and null flags write no element.
- Tests: tests/PowerSharp.Tests/Formats/Pptx/HeaderFooterMapperTests.cs round-trips absent, empty and partial elements.

#### T07.06.06 — PowerPoint parity fixtures

- Status: done
- Estimate: S
- Depends on: T07.06.04, S21.04, S36.03
- Spec: FR-DOM-128, FR-DOM-129, TR-DOM-003
- Files: corpus/fixtures/header-footer/, tests/PowerSharp.Conformance/DocumentModel/HeaderFooterParityTests.cs
- Done when: Decks saved by PowerPoint after "Apply to All" (with and without title exclusion, notes and handouts) match the API result on the same source after semantic diff (TR-DOM-003).
- Tests: The parity test applies the recorded settings to each source deck and diffs against the PowerPoint output.

### S07.07 — Hyperlinks and actions

- Status: todo
- Milestone: M1
- Priority: P0
- Depends on: S07.01
- Spec: FR-DOM-220..229, SR-DOM-080..084
- Story: As a document-generation developer, I want one hyperlink value for every PowerPoint action, so that links on shapes and text behave in slide shows and exports exactly as authored.
- Acceptance criteria:
  1. Every action kind of chapter 07 §6.11 parses, formats and round-trips.
  2. Deleting a target slide or custom show resets dependent hyperlinks with `PS0703`.

#### T07.07.01 — Hyperlink record and factories

- Status: done
- Estimate: S
- Depends on: T07.01.01
- Spec: FR-DOM-220..222, FR-DOM-226
- Files: src/PowerSharp/Hyperlinks/Hyperlink.cs, src/PowerSharp/Hyperlinks/HyperlinkActionType.cs, src/PowerSharp/Hyperlinks/HyperlinkSound.cs, src/PowerSharp/Hyperlinks/HyperlinkColorSource.cs
- Done when: The record and all static factories exist with the specified defaults, and `Unknown` keeps the raw action and target.
- Tests: tests/PowerSharp.Tests/Hyperlinks/HyperlinkTests.cs covers each factory, defaults and value equality.

#### T07.07.02 — ppaction URI parser and formatter

- Status: done
- Estimate: S
- Depends on: T07.07.01
- Spec: FR-DOM-222, SR-DOM-081
- Files: src/PowerSharp/Hyperlinks/PpActionUri.cs
- Done when: Parsing and formatting follow the chapter 07 §6.11 table with case-insensitive comparison and percent-encoding of parameters.
- Tests: tests/PowerSharp.Tests/Hyperlinks/PpActionUriTests.cs covers every row, mixed case, missing and extra parameters, and malformed URIs yielding `Unknown`.

#### T07.07.03 — URL handling and safety classification

- Status: done
- Estimate: S
- Depends on: T07.07.01
- Spec: FR-DOM-223, FR-DOM-228, FR-DOM-229
- Files: src/PowerSharp/Hyperlinks/HyperlinkUrl.cs, src/PowerSharp/Hyperlinks/HyperlinkRisk.cs
- Done when: Original strings are kept exactly, `IsValidUri` follows RFC 3986, unsafe schemes are rejected unless allowed, and `Classify` returns the six risk classes.
- Tests: tests/PowerSharp.Tests/Hyperlinks/HyperlinkUrlTests.cs covers relative references, `mailto`, invalid strings, unsafe schemes and each risk class.

#### T07.07.04 — Hyperlink query and target invalidation

- Status: done
- Estimate: M
- Depends on: T07.07.01, S09.01, S11.01
- Spec: FR-DOM-224, FR-DOM-225
- Files: src/PowerSharp/Hyperlinks/HyperlinkQuery.cs, src/PowerSharp/Hyperlinks/HyperlinkTargetTracker.cs
- Done when: Queries enumerate shape and run hyperlinks with container ref and trigger; `RemoveAll(trigger)` clears them; deleting a slide or custom show resets dependent links and reports `PS0703`.
- Tests: tests/PowerSharp.Tests/Hyperlinks/HyperlinkQueryTests.cs covers enumeration order, trigger filters and invalidation.

#### T07.07.05 — PPTX mapping of CT_Hyperlink

- Status: done
- Estimate: M
- Depends on: T07.07.02, T07.07.03, S21.01, S21.02, S21.03
- Spec: SR-DOM-080..084, FR-DOM-227
- Files: src/PowerSharp/Formats/Pptx/Mapping/HyperlinkMapper.cs
- Done when: Shapes and runs read and write click and hover hyperlinks with external and internal relationships, sounds, the color-source extension and `noaction` rules.
- Tests: tests/PowerSharp.Tests/Formats/Pptx/HyperlinkMapperTests.cs round-trips each action and attribute and checks relationship targets and modes.

#### T07.07.06 — Hyperlink round-trip fixtures

- Status: done
- Estimate: S
- Depends on: T07.07.05, S21.04, S36.03
- Spec: FR-DOM-222, FR-DOM-223, TR-DOM-007
- Files: corpus/fixtures/hyperlinks/, tests/PowerSharp.Conformance/DocumentModel/HyperlinkRoundTripTests.cs
- Done when: One PowerPoint-authored fixture per action, for shapes and runs and both triggers, round-trips without semantic diff (TR-DOM-007).
- Tests: The round-trip test runs the chapter 36 harness on the fixture folder.

### S07.08 — Presentation-wide settings

- Status: todo
- Milestone: M1
- Priority: P1
- Depends on: S07.01, S04.03
- Spec: FR-DOM-240..246, FR-DOM-260..267
- Story: As an application developer, I want view, guide, slide-show, custom-show, print, photo-album and kinsoku settings in the model, so that they survive edits and can be changed.
- Acceptance criteria:
  1. All settings expose ECMA-376 defaults and validation rules.
  2. Custom shows stay consistent when slides or shows are deleted.

#### T07.08.01 — View properties

- Status: done
- Estimate: M
- Depends on: T07.01.02
- Spec: FR-DOM-240..244
- Files: src/PowerSharp/Views/ViewProperties.cs, src/PowerSharp/Views/NormalViewProperties.cs, src/PowerSharp/Views/CommonSlideViewProperties.cs, src/PowerSharp/Views/OutlineViewProperties.cs, src/PowerSharp/Views/ViewType.cs, src/PowerSharp/Views/SplitterBarState.cs
- Done when: All view property classes exist with defaults; the outline collapse list drops deleted slides.
- Tests: tests/PowerSharp.Tests/Views/ViewPropertiesTests.cs covers defaults, scale ratios and collapse-list maintenance.

#### T07.08.02 — Drawing guides

- Status: done
- Estimate: S
- Depends on: T07.08.01, T07.04.05
- Spec: FR-DOM-245, FR-DOM-246
- Files: src/PowerSharp/Views/DrawingGuide.cs, src/PowerSharp/Views/DrawingGuideCollection.cs
- Done when: Guide collections exist on masters, layouts, notes and handout masters and at presentation level, with API validation against the slide size.
- Tests: tests/PowerSharp.Tests/Views/DrawingGuideTests.cs covers add, remove, validation bounds and loaded out-of-range values kept.

#### T07.08.03 — Slide show settings

- Status: done
- Estimate: S
- Depends on: T07.01.02, S04.03
- Spec: FR-DOM-260, FR-DOM-261, FR-DOM-267
- Files: src/PowerSharp/SlideShow/SlideShowSettings.cs, src/PowerSharp/SlideShow/SlideShowMode.cs, src/PowerSharp/SlideShow/SlideShowRange.cs
- Done when: Modes, flags, colors, media controls and ranges exist with defaults and range validation.
- Tests: tests/PowerSharp.Tests/SlideShow/SlideShowSettingsTests.cs covers defaults and invalid ranges.

#### T07.08.04 — Custom shows

- Status: done
- Estimate: S
- Depends on: T07.08.03
- Spec: FR-DOM-262, FR-DOM-263
- Files: src/PowerSharp/SlideShow/CustomShow.cs, src/PowerSharp/SlideShow/CustomShowCollection.cs
- Done when: IDs and names are unique, slide lists may repeat slides, and removing a show resets ranges and hyperlinks with `PS0706`.
- Tests: tests/PowerSharp.Tests/SlideShow/CustomShowTests.cs covers creation, renaming conflicts, slide deletion and show deletion effects.

#### T07.08.05 — Print, photo album and kinsoku settings

- Status: done
- Estimate: XS
- Depends on: T07.01.02
- Spec: FR-DOM-264..266
- Files: src/PowerSharp/SlideShow/PrintSettings.cs, src/PowerSharp/SlideShow/PhotoAlbumSettings.cs, src/PowerSharp/SlideShow/KinsokuSettings.cs
- Done when: The three settings classes exist with ECMA-376 enumerations and defaults.
- Tests: tests/PowerSharp.Tests/SlideShow/PrintAndAlbumSettingsTests.cs covers defaults and enum tokens.

### S07.09 — Slide collection editing

- Status: todo
- Milestone: M1
- Priority: P0
- Depends on: S07.02, S07.03, S07.04, T07.06.02
- Spec: FR-DOM-008, FR-DOM-021..025, FR-DOM-028..030
- Story: As a document-generation developer, I want to add, remove, move and re-layout slides safely, so that decks stay consistent after any edit.
- Acceptance criteria:
  1. New slides get the layout's placeholders and header/footer items per chapter 07 §6.2.
  2. Removal runs the full cascade of chapter 07 §6.6.
  3. `ApplyLayout` and `Reset` follow chapter 07 §6.3 without changing the appearance of kept content.

#### T07.09.01 — Add and insert slides

- Status: done
- Estimate: M
- Depends on: T07.06.02, T07.01.03, T07.30.01
- Spec: FR-DOM-021..023
- Files: src/PowerSharp/Slides/SlideCollection.cs, src/PowerSharp/Slides/SlideFactory.cs
- Done when: `Add` and `Insert` create slides with empty placeholders and header/footer items per the effective flags, allocate IDs and creation IDs, and join sections per FR-DOM-148.
- Tests: tests/PowerSharp.Tests/Slides/SlideAddTests.cs covers every default layout type, flag combinations and index validation.

#### T07.09.02 — Remove and move with cascade

- Status: done
- Estimate: M
- Depends on: T07.09.01, T07.07.04, T07.08.04
- Spec: FR-DOM-024, FR-DOM-025
- Files: src/PowerSharp/Slides/SlideCollection.cs, src/PowerSharp/Slides/SlideRemovalCascade.cs
- Done when: Removal performs every step of chapter 07 §6.6 and moves keep group order and sections consistent, each raising the version once.
- Tests: tests/PowerSharp.Tests/Slides/SlideRemoveMoveTests.cs checks notes, comments, sections, custom shows, outline list, hyperlinks and blob reference counts.

#### T07.09.03 — Effective-value baking service

- Status: in-progress (claude, 2026-12-22)
- Estimate: M
- Depends on: T07.02.04, S09.06, S10.05, S11.03
- Spec: FR-DOM-028, FR-DOM-109
- Files: src/PowerSharp/Placeholders/PlaceholderBaker.cs
- Done when: Baking copies a shape's effective transform, geometry, fill, line, effects, body properties and list styles into declared values so that resolving them again yields identical effective values.
- Tests: tests/PowerSharp.Tests/Placeholders/PlaceholderBakerTests.cs compares effective-value snapshots before and after baking for title, body and picture placeholders.

#### T07.09.04 — ApplyLayout and Reset

- Status: in-progress (claude, 2026-12-22)
- Estimate: M
- Depends on: T07.09.03
- Spec: FR-DOM-028..030
- Files: src/PowerSharp/Slides/LayoutApplier.cs, src/PowerSharp/Slides/Slide.cs
- Done when: Both methods implement every step of chapter 07 §6.3 and cross-presentation layouts throw with the importer hint.
- Tests: tests/PowerSharp.Tests/Slides/LayoutApplierTests.cs covers matched, unmatched-with-content, unmatched-empty and added placeholders, header/footer items, `ResetPositions` false, and `Reset`.

#### T07.09.05 — Model invariant validator

- Status: done
- Estimate: S
- Depends on: T07.09.02
- Spec: FR-DOM-008
- Files: src/PowerSharp/Slides/ModelValidator.cs
- Done when: `ValidateModel()` checks INV-DOM-1..8 and returns findings with refs and suggested fixes, in under 5 ms for a 500-slide deck.
- Tests: tests/PowerSharp.Tests/Slides/ModelValidatorTests.cs builds one corrupted model per invariant and asserts the finding.

### S07.10 — Masters, layouts and placeholder management

- Status: todo
- Milestone: M1
- Priority: P0
- Depends on: S11.01
- Spec: FR-DOM-040, FR-DOM-043..054, FR-DOM-064
- Story: As a template author, I want to add, clone, reorder and remove layouts and masters and to add placeholders to layouts, so that I can build and clean up templates in code.
- Acceptance criteria:
  1. Layout and master removal never leaves slides without a layout and respects `Preserve`.
  2. New layouts and placeholders follow the team-authored templates and the kind mapping.

#### T07.10.01 — Master and notes text style slots

- Status: done
- Estimate: XS
- Depends on: S11.01
- Spec: FR-DOM-040, FR-DOM-064
- Files: src/PowerSharp/Slides/SlideMaster.cs, src/PowerSharp/Slides/NotesMaster.cs
- Done when: `TitleStyle`, `BodyStyle`, `OtherStyle` and `NotesStyle` expose chapter 11 `ListStyle` instances owned by their page.
- Tests: tests/PowerSharp.Tests/Slides/MasterTextStyleSlotTests.cs asserts ownership, non-null defaults and version increments on edits.

#### T07.10.02 — Add, insert and move layouts

- Status: done
- Estimate: M
- Depends on: T07.12.03, T07.10.01
- Spec: FR-DOM-043, FR-DOM-049, FR-DOM-050
- Files: src/PowerSharp/Slides/LayoutCollection.cs, src/PowerSharp/Slides/PresentationLayouts.cs
- Done when: `Add`, `Insert`, `Move`, `FindByType` and `FindByName` work per master, new layouts use the layout-type templates bound to the master by type, and `Presentation.Layouts.Add` delegates.
- Tests: tests/PowerSharp.Tests/Slides/LayoutCollectionTests.cs covers each of the 36 layout types, name lookup ignoring case and ordering.

#### T07.10.03 — Removal, reassignment and unused cleanup

- Status: in-progress (claude, 2026-12-22)
- Estimate: M
- Depends on: T07.10.02, T07.09.04
- Spec: FR-DOM-044..047
- Files: src/PowerSharp/Slides/LayoutCollection.cs, src/PowerSharp/Slides/MasterCollection.cs
- Done when: Removal throws or reassigns per FR-DOM-044 and FR-DOM-047, `RemoveUnused` honours `Preserve` and keeps one layout per master and one master, and both return counts.
- Tests: tests/PowerSharp.Tests/Slides/LayoutRemovalTests.cs covers dependents, reassignment by type and name, preserve flags and the last-layout rule.

#### T07.10.04 — Dependents index

- Status: done
- Estimate: S
- Depends on: T07.09.01
- Spec: FR-DOM-048
- Files: src/PowerSharp/Slides/DependentsIndex.cs
- Done when: `DependentSlides` on layouts and masters is maintained on add, remove, clone and rebind without scanning slides.
- Tests: tests/PowerSharp.Tests/Slides/DependentsIndexTests.cs compares the index with a full scan after 5000 random operations.

#### T07.10.05 — Layout placeholders and moving layouts between masters

- Status: done
- Estimate: S
- Depends on: T07.10.02
- Spec: FR-DOM-051, FR-DOM-052
- Files: src/PowerSharp/Slides/SlideLayout.cs, src/PowerSharp/Placeholders/PlaceholderKindMap.cs
- Done when: `AddPlaceholder` maps each kind per chapter 07 §6.12 with the idx rule and custom prompt, and `MoveToMaster` rebinds placeholders by type.
- Tests: tests/PowerSharp.Tests/Slides/LayoutPlaceholderTests.cs covers each kind, idx allocation and rebinding after a move.

#### T07.10.06 — Clone layouts and masters within a presentation

- Status: done
- Estimate: M
- Depends on: T07.10.02, T07.01.06
- Spec: FR-DOM-053, FR-DOM-054
- Files: src/PowerSharp/Slides/PageCloner.cs
- Done when: Layout and master clones are deep copies with new IDs and creation IDs; master clones include all layouts and the theme; preserved content is cloned with remapped references.
- Tests: tests/PowerSharp.Tests/Slides/PageClonerTests.cs asserts independence of the copies and preserved-payload remapping.

### S07.11 — Notes slides, notes master and handout master

- Status: todo
- Milestone: M1
- Priority: P0
- Depends on: T07.06.02, S11.01
- Spec: FR-DOM-060..066
- Story: As a presenter-tool developer, I want to read and write speaker notes and manage the notes and handout masters, so that notes are never lost or orphaned.
- Acceptance criteria:
  1. `EnsureNotes` creates notes slides with the placeholders the notes master requires.
  2. INV-DOM-4 holds after every notes and master operation.

#### T07.11.01 — Notes slide creation and removal

- Status: done
- Estimate: M
- Depends on: T07.12.04, T07.06.02, T07.30.01
- Spec: FR-DOM-060, FR-DOM-061, FR-DOM-063
- Files: src/PowerSharp/Slides/NotesSlide.cs, src/PowerSharp/Slides/Slide.cs
- Done when: `EnsureNotes` returns or creates the notes slide with slide-image, body and flag-driven header/footer placeholders, creating the default notes master if needed; `RemoveNotes` deletes it.
- Tests: tests/PowerSharp.Tests/Slides/NotesSlideTests.cs covers creation with and without a notes master, flags, idempotence and removal.

#### T07.11.02 — Notes text accessors

- Status: done
- Estimate: S
- Depends on: T07.11.01
- Spec: FR-DOM-062
- Files: src/PowerSharp/Slides/NotesSlide.cs
- Done when: `NotesText` returns the body placeholder's `TextBody`, and setting `Text` splits on LF, CR LF and CR while keeping the first run's formatting.
- Tests: tests/PowerSharp.Tests/Slides/NotesTextTests.cs covers each separator, empty text and formatting retention.

#### T07.11.03 — Notes and handout master lifecycle

- Status: done
- Estimate: S
- Depends on: T07.12.04
- Spec: FR-DOM-064..066
- Files: src/PowerSharp/Presentation.cs, src/PowerSharp/Slides/NotesMaster.cs, src/PowerSharp/Slides/HandoutMaster.cs
- Done when: `EnsureNotesMaster`, `EnsureHandoutMaster`, `RemoveNotesMaster` (throws while notes exist) and `RemoveHandoutMaster` behave as specified.
- Tests: tests/PowerSharp.Tests/Slides/MasterLifecycleTests.cs covers each method and the invariant.

### S07.12 — Default presentation content

- Status: todo
- Milestone: M1
- Priority: P0
- Depends on: S07.01, S21.04, S08.07
- Spec: FR-DOM-320..323
- Story: As any PowerSharp user, I want `Presentation.Create()` to give a clean, modern, team-authored template, so that new decks look professional and open everywhere without repair.
- Acceptance criteria:
  1. The default master, 11 layouts, notes master and handout master are authored from scratch by the team and validate against the schemas.
  2. `Create()` produces the content of FR-DOM-320; templates passed in `CreateOptions.Template` replace it.

#### T07.12.01 — Author the default master and layouts

- Status: done
- Estimate: L
- Depends on: S08.07
- Spec: FR-DOM-320, FR-DOM-321
- Files: src/PowerSharp/Resources/DefaultTemplate/slideMaster1.xml, src/PowerSharp/Resources/DefaultTemplate/slideLayout1.xml … slideLayout11.xml, src/PowerSharp/Resources/DefaultTemplate/presentation.xml, docs/design/default-template.md
- Done when: Hand-written PresentationML (no content copied from Office templates) defines the master with title, body, date, footer and slide-number placeholders and team-chosen positions, and the 11 layouts of chapter 07 §6.12; the design note records the grid, sizes and authorship.
- Tests: tests/PowerSharp.Tests/Defaults/DefaultTemplateResourceTests.cs validates every resource against the ECMA-376 schemas with the chapter 36 harness.

#### T07.12.02 — Presentation.Create from resources and templates

- Status: done
- Estimate: S
- Depends on: T07.12.01, S21.04
- Spec: FR-DOM-320, FR-DOM-322, FR-DOM-323
- Files: src/PowerSharp/Defaults/DefaultTemplate.cs, src/PowerSharp/CreateOptions.cs, src/PowerSharp/Presentation.cs
- Done when: `Create` loads the embedded resources through the PPTX reader; `CreateOptions.Template` (PPTX, POTX, flat XML) replaces them, dropping slides unless `KeepSlides`; `PromptTexts` replaces the English prompts.
- Tests: tests/PowerSharp.Tests/Defaults/CreateTests.cs asserts sizes, master and layout names and types, template replacement and prompt overrides.

#### T07.12.03 — Placeholder templates for all layout types

- Status: done
- Estimate: M
- Depends on: T07.12.01
- Spec: FR-DOM-043
- Files: src/PowerSharp/Resources/DefaultTemplate/layout-types.xml, src/PowerSharp/Defaults/LayoutTemplates.cs
- Done when: A team-authored placeholder arrangement exists for each of the 36 `SlideLayoutType` values and is loaded on demand.
- Tests: tests/PowerSharp.Tests/Defaults/LayoutTemplatesTests.cs asserts one template per type and placeholder types consistent with the layout type.

#### T07.12.04 — Default notes and handout masters

- Status: done
- Estimate: S
- Depends on: T07.12.01
- Spec: FR-DOM-065
- Files: src/PowerSharp/Resources/DefaultTemplate/notesMaster1.xml, src/PowerSharp/Resources/DefaultTemplate/handoutMaster1.xml, src/PowerSharp/Defaults/DefaultTemplate.cs
- Done when: Team-authored notes and handout masters with their placeholders and own themes are created on demand.
- Tests: tests/PowerSharp.Tests/Defaults/DefaultNotesMasterTests.cs checks the placeholder sets and theme ownership.

#### T07.12.05 — PowerPoint and LibreOffice acceptance

- Status: todo
- Estimate: S
- Depends on: T07.12.02, S36.05
- Spec: FR-DOM-320, FR-DOM-321, TR-DOM-010
- Files: tests/PowerSharp.Conformance/DocumentModel/DefaultTemplateAcceptanceTests.cs, docs/testing/manual/default-template.md
- Done when: A deck with one slide per default layout validates against the schemas and the manual check on the Windows runner records "opened without repair" in PowerPoint and LibreOffice (TR-DOM-010).
- Tests: The acceptance test saves the deck and runs schema validation; the manual record lists the PowerPoint and LibreOffice versions used.

### S07.13 — Slide size changes and scaling

- Status: todo
- Milestone: M1
- Priority: P0
- Depends on: S07.01, S09.01, S11.01, S13.01
- Spec: FR-DOM-080..083
- Story: As a deck converter, I want to change slide size with PowerPoint's scaling choices, so that 4:3 decks become 16:9 decks without manual fixing.
- Acceptance criteria:
  1. `DoNotScale`, `EnsureFit` and `Maximize` follow chapter 07 §6.4 on slides, layouts and masters.
  2. Preset dimensions are confirmed against PowerPoint reference files.

#### T07.13.01 — SetSlideSize without scaling

- Status: done
- Estimate: XS
- Depends on: T07.01.04
- Spec: FR-DOM-081, FR-DOM-083
- Files: src/PowerSharp/Slides/SlideSizeChanger.cs, src/PowerSharp/Presentation.cs
- Done when: `SetSlideSize` validates the range, updates the size and preset, and with `DoNotScale` leaves shapes unchanged.
- Tests: tests/PowerSharp.Tests/Slides/SlideSizeChangerTests.cs covers validation and the no-scale path.

#### T07.13.02 — Scaling of shape transforms

- Status: done
- Estimate: M
- Depends on: T07.13.01, S09.01
- Spec: FR-DOM-083
- Files: src/PowerSharp/Slides/SlideSizeChanger.cs
- Done when: Top-level shapes on every slide, layout and master are transformed by chapter 07 §6.4 step 3 for both modes, with EMU rounding.
- Tests: tests/PowerSharp.Tests/Slides/SlideSizeScalingTests.cs checks exact transforms for 4:3 → 16:9 and 16:9 → 4:3 in both modes, including groups.

#### T07.13.03 — Scaling of font sizes and tables

- Status: in-progress (claude, 2026-12-22)
- Estimate: S
- Depends on: T07.13.02, S11.01, S13.01
- Spec: FR-DOM-083
- Files: src/PowerSharp/Slides/SlideSizeChanger.cs
- Done when: Declared font sizes (runs, list styles, master text styles) scale with rounding to 1/100 pt and clamping, and table column widths and row heights scale.
- Tests: tests/PowerSharp.Tests/Slides/SlideSizeTextScalingTests.cs asserts scaled sizes, clamping and untouched notes pages.

#### T07.13.04 — Measure preset dimensions

- Status: done
- Estimate: S
- Depends on: T07.01.04
- Spec: FR-DOM-082, TR-DOM-013
- Files: corpus/fixtures/slide-sizes/, src/PowerSharp/Slides/SlideSizePreset.cs, docs/spec/07-document-model.md
- Done when: Reference files created in PowerPoint for every preset are measured, the remaining presets in chapter 07 §6.4 are filled in, and `FromPreset` supports them (TR-DOM-013).
- Tests: tests/PowerSharp.Tests/Slides/SlideSizePresetFixtureTests.cs loads each fixture and compares `p:sldSz` with `FromPreset`.

### S07.14 — Slide cloning and the cross-presentation importer

- Status: todo
- Milestone: M1
- Priority: P0
- Depends on: S07.09, S07.10, S07.05, S07.07, S01.05, S01.07, S21.02
- Spec: FR-DOM-280..289
- Story: As a deck assembler, I want to copy slides within and between presentations with a clear formatting policy, so that merged decks keep their look and stay valid.
- Acceptance criteria:
  1. Same-deck clones and cross-deck imports follow chapter 07 §6.7 with all three layout policies.
  2. Imports are atomic and report reused and copied masters and layouts.
  3. Imported decks open in PowerPoint and LibreOffice without repair.

#### T07.14.01 — Same-presentation slide clone

- Status: in-progress (claude, 2026-12-22)
- Estimate: M
- Depends on: T07.09.01
- Spec: FR-DOM-280, FR-DOM-288, IR-DOM-003
- Files: src/PowerSharp/Import/SlideCloner.cs, src/PowerSharp/Import/CloneOptions.cs, src/PowerSharp/Slides/SlideCollection.cs
- Done when: `AddClone` and `InsertClone` copy the slide, notes, optional comments, customer data, tags, timing, transition and preserved content with new slide and creation IDs and the same layout and shape IDs.
- Tests: tests/PowerSharp.Tests/Import/SlideClonerTests.cs asserts deep independence, ID rules, `IncludeComments` and section placement.

#### T07.14.02 — Canonical content hashing of pages

- Status: in-progress (claude, 2026-12-22)
- Estimate: M
- Depends on: S21.02
- Spec: FR-DOM-282
- Files: src/PowerSharp/Import/ContentHasher.cs
- Done when: A page's hash is SHA-256 over the chapter 21 canonical serialization with relationship IDs replaced by target content hashes, so equal masters in different decks hash equally.
- Tests: tests/PowerSharp.Tests/Import/ContentHasherTests.cs shows equal hashes for the same master in two decks with different part names and rIds, and different hashes after one edit.

#### T07.14.03 — Layout policy and master/layout copy

- Status: in-progress (claude, 2026-12-22)
- Estimate: L
- Depends on: T07.14.02, T07.10.06
- Spec: FR-DOM-281, FR-DOM-282
- Files: src/PowerSharp/Import/Importer.cs, src/PowerSharp/Import/LayoutResolver.cs
- Done when: `MatchDestination`, `KeepSourceFormatting` and `UseLayout` choose or copy layouts per chapter 07 §6.7 step 2, reusing hash-equal masters, layouts and themes.
- Tests: tests/PowerSharp.Tests/Import/LayoutResolverTests.cs covers each policy, missing layouts with and without `AllowCopyMissingLayout`, and deduplication.

#### T07.14.04 — Dependency copy and clone hooks

- Status: in-progress (claude, 2026-12-22)
- Estimate: M
- Depends on: T07.14.03
- Spec: FR-DOM-283
- Files: src/PowerSharp/Import/CloneHooks.cs, src/PowerSharp/Import/BlobTransfer.cs
- Done when: Blobs are copied with `BlobId` deduplication, and a static clone-hook table lets E12, E14, E15, E16 and E18 register part-level copies for fonts, pictures, media, OLE, charts and SmartArt.
- Tests: tests/PowerSharp.Tests/Import/CloneHooksTests.cs uses a fake hook to assert invocation order and blob deduplication counts.

#### T07.14.05 — Reference remapping

- Status: in-progress (claude, 2026-12-22)
- Estimate: M
- Depends on: T07.14.04, T07.07.04, T07.04.01
- Spec: FR-DOM-284..286
- Files: src/PowerSharp/Import/ReferenceRemapper.cs
- Done when: Hyperlinks within the batch are remapped and others reset with `PS0717`; authors merge by modern ID then name and initials; custom XML item IDs are renewed on collision; macro dependencies report `PS0718`.
- Tests: tests/PowerSharp.Tests/Import/ReferenceRemapperTests.cs covers each remap rule.

#### T07.14.06 — Batch import, placement and rollback

- Status: in-progress (claude, 2026-12-22)
- Estimate: M
- Depends on: T07.14.05, T01.04.03
- Spec: FR-DOM-287..289
- Files: src/PowerSharp/Import/Importer.cs, src/PowerSharp/Import/ImportResult.cs, src/PowerSharp/Importing/ImportTransaction.cs
- Done when: `ImportSlides` imports batches sharing copied masters, places slides per `TargetSection`, rolls back on any failure through the model change log, and returns `ImportResult`.
- Tests: tests/PowerSharp.Tests/Import/ImporterBatchTests.cs injects a failing clone hook and asserts the destination is unchanged.

#### T07.14.07 — Importer conformance

- Status: in-progress (claude, 2026-12-22)
- Estimate: M
- Depends on: T07.14.06, S36.03
- Spec: FR-DOM-281, FR-DOM-283, TR-DOM-008
- Files: tests/PowerSharp.Conformance/DocumentModel/ImporterConformanceTests.cs, corpus/fixtures/import/
- Done when: Cross-deck imports of the fixture set under each policy validate against the schemas and are recorded as opening without repair in PowerPoint and LibreOffice (TR-DOM-008).
- Tests: The conformance test imports, saves, validates and diffs master and layout counts against expectations.

### S07.15 — Load options, inspection and property-only updates

- Status: todo
- Milestone: M1
- Priority: P0
- Depends on: S07.05, S01.08, S01.09
- Spec: FR-DOM-300..309
- Story: As a server developer, I want load options, cheap inspection and property-only rewrites, so that I can triage and tag large numbers of files without full loads.
- Acceptance criteria:
  1. `LoadOptions` validates and every member reaches its consumer.
  2. `Inspect` and `UpdateProperties` have format-independent contracts implemented by fakes in tests and by E21 for PPTX.

#### T07.15.01 — LoadOptions record

- Status: done
- Estimate: S
- Depends on: T01.08.01
- Spec: FR-DOM-300
- Files: src/PowerSharp/LoadOptions.cs, src/PowerSharp/RepairPolicy.cs
- Done when: All members of chapter 07 §3.4 exist with defaults, compose the chapter 01 shared options, and `Validate` names invalid members.
- Tests: tests/PowerSharp.Tests/Loading/LoadOptionsTests.cs covers defaults, `with` copies and validation messages.

#### T07.15.02 — Format hint and repair policy

- Status: done
- Estimate: S
- Depends on: T07.15.01, T05.01.01
- Spec: FR-DOM-301, FR-DOM-304
- Files: src/PowerSharp/Loading/RepairingDiagnosticsSink.cs, src/PowerSharp/Loading/FormatHint.cs
- Done when: A mismatched hint warns `PS0719` and uses the detected format; with `RepairPolicy.Strict` a sink wrapper turns repair warnings into `CorruptDocumentException` except the codes exempted in chapter 07 §8.1.
- Tests: tests/PowerSharp.Tests/Loading/RepairPolicyTests.cs drives a fake reader that reports repairs.

#### T07.15.03 — Drop embedded binaries and default language

- Status: done
- Estimate: S
- Depends on: T07.15.01
- Spec: FR-DOM-302, FR-DOM-303
- Files: src/PowerSharp/Loading/LoadContext.cs
- Done when: `LoadContext` exposes `DropEmbeddedBinaries` and `DefaultTextLanguage` to format readers, and collects the counts reported once as `PS0716`.
- Tests: tests/PowerSharp.Tests/Loading/LoadContextTests.cs asserts the flags and the single summary diagnostic.

#### T07.15.04 — PresentationInfo and Inspect contract

- Status: done
- Estimate: M
- Depends on: T07.15.01, T01.09.02
- Spec: FR-DOM-305, FR-DOM-306, FR-DOM-308, FR-DOM-309
- Files: src/PowerSharp/Loading/PresentationInfo.cs, src/PowerSharp/Loading/InspectOptions.cs, src/PowerSharp/Loading/PresentationContentSummary.cs, src/PowerSharp/Formats/IPresentationInspector.cs
- Done when: `Inspect` dispatches to a per-format inspector without building the model; `ReadProperties` and the password and write-protection checks delegate as specified; encrypted inputs follow FR-DOM-308.
- Tests: tests/PowerSharp.Tests/Loading/InspectContractTests.cs uses a fake inspector to assert dispatch, laziness and encrypted-file behaviour.

#### T07.15.05 — UpdateProperties contract

- Status: done
- Estimate: S
- Depends on: T07.15.04
- Spec: FR-DOM-307
- Files: src/PowerSharp/Loading/PropertyUpdater.cs, src/PowerSharp/Presentation.cs
- Done when: `Presentation.UpdateProperties` reads properties, calls the edit delegate and asks the per-format updater to write the copy; signed inputs report `PS0722`.
- Tests: tests/PowerSharp.Tests/Loading/UpdatePropertiesContractTests.cs uses a fake updater and asserts the edit is applied once.

### S07.16 — PPTX mapping: comments

- Status: todo
- Milestone: M1
- Priority: P0
- Depends on: S07.04, S21.01, S21.02, S21.03
- Spec: FR-DOM-175, SR-DOM-040..044, SR-DOM-050..057
- Story: As a reviewer-tool developer, I want legacy and modern comments to read and write exactly as PowerPoint stores them, so that comment threads survive any round trip.
- Acceptance criteria:
  1. Legacy and modern comment parts, authors, replies, anchors and extensions round-trip without semantic diff.
  2. The units of `p188:pos` are confirmed against PowerPoint files.

#### T07.16.01 — Legacy comment authors part

- Status: done
- Estimate: S
- Depends on: T07.04.01
- Spec: SR-DOM-040, SR-DOM-041
- Files: src/PowerSharp/Formats/Pptx/Mapping/LegacyCommentAuthorsMapper.cs
- Done when: `p:cmAuthorLst` and `p15:presenceInfo` are read and written.
- Tests: tests/PowerSharp.Tests/Formats/Pptx/LegacyCommentAuthorsMapperTests.cs round-trips authors with and without presence info.

#### T07.16.02 — Legacy comments part with threading

- Status: done
- Estimate: M
- Depends on: T07.16.01, T07.04.05
- Spec: SR-DOM-042..044, FR-DOM-175
- Files: src/PowerSharp/Formats/Pptx/Mapping/LegacyCommentsMapper.cs
- Done when: `p:cmLst` with positions in eighth points, `dt` handling per SR-DOM-044 and `p15:threadingInfo` replies are read and written; unknown authors create a placeholder author with `PS0707` and duplicate indexes are renumbered with `PS0708`.
- Tests: tests/PowerSharp.Tests/Formats/Pptx/LegacyCommentsMapperTests.cs covers threads, time-zone bias, missing authors and duplicate indexes.

#### T07.16.03 — Modern authors part

- Status: done
- Estimate: S
- Depends on: T07.04.01
- Spec: SR-DOM-050, SR-DOM-057
- Files: src/PowerSharp/Formats/Pptx/Mapping/ModernAuthorsMapper.cs
- Done when: `p188:authorLst` is read and written with braced upper-case GUIDs.
- Tests: tests/PowerSharp.Tests/Formats/Pptx/ModernAuthorsMapperTests.cs round-trips authors including provider and user IDs.

#### T07.16.04 — Modern comments part with replies and status

- Status: done
- Estimate: M
- Depends on: T07.16.03, T07.04.03
- Spec: SR-DOM-051..053, SR-DOM-057
- Files: src/PowerSharp/Formats/Pptx/Mapping/ModernCommentsMapper.cs
- Done when: `p188:cmLst` with all attributes, `p188:pos`, reply lists, rich bodies kept while unchanged and extension lists are read and written in schema order.
- Tests: tests/PowerSharp.Tests/Formats/Pptx/ModernCommentsMapperTests.cs round-trips status values, optional attributes, replies and rich bodies.

#### T07.16.05 — Modern comment anchors

- Status: done
- Estimate: M
- Depends on: T07.16.04, T07.04.04
- Spec: SR-DOM-054
- Files: src/PowerSharp/Formats/Pptx/Mapping/CommentMonikerMapper.cs
- Done when: Slide, drawing-element and text monikers and `p188:unknownAnchor` map to the anchor types; monikers for groups, connectors, pictures and ink keep their kind; missing targets retarget with `PS0709`.
- Tests: tests/PowerSharp.Tests/Formats/Pptx/CommentMonikerMapperTests.cs covers each moniker, `ac:context` retention and dangling anchors.

#### T07.16.06 — Comment part wiring

- Status: done
- Estimate: S
- Depends on: T07.16.02, T07.16.04, S21.04
- Spec: SR-DOM-055, FR-DOM-170
- Files: src/PowerSharp/Formats/Pptx/Mapping/CommentPartsWiring.cs
- Done when: Authors and comment parts are related from the presentation and slide parts, the `p188:commentRel` extension is written, part names come from the chapter 21 allocator, and storage conversion runs on save when `CommentStorage` forces one.
- Tests: tests/PowerSharp.Tests/Formats/Pptx/CommentPartsWiringTests.cs inspects relationships, content types and extension placement in saved packages.

#### T07.16.07 — Comment round-trip and unit fixtures

- Status: in-progress (claude, 2026-12-21)
- Estimate: S
- Depends on: T07.16.06, S36.03
- Spec: SR-DOM-056, FR-DOM-175, TR-DOM-005
- Files: corpus/fixtures/comments/, tests/PowerSharp.Conformance/DocumentModel/CommentRoundTripTests.cs, docs/spec/07-document-model.md
- Done when: PowerPoint-authored fixtures (legacy, threaded legacy, modern with every anchor) round-trip without semantic diff, and the measured `p188:pos` unit is recorded in chapter 07 section 5 (TR-DOM-005, TR-DOM-012).
- Tests: The round-trip test runs the chapter 36 harness; a unit test places a comment at a known point and compares coordinates.

### S07.17 — PPTX mapping: properties, custom XML, tags and customer data

- Status: todo
- Milestone: M1
- Priority: P0
- Depends on: S07.05, S21.01, S21.02, S21.03
- Spec: SR-DOM-010, SR-DOM-060..066, SR-DOM-070..072, FR-PKG-202, FR-PKG-205
- Story: As a content-processing developer, I want metadata and custom data parts to round-trip exactly, so that integrations relying on them keep working.
- Acceptance criteria:
  1. Core, extended and custom property parts round-trip, including raw variants.
  2. Custom XML parts, tags parts and customer data lists round-trip on the presentation, pages and shapes.

#### T07.17.01 — Core properties part

- Status: done
- Estimate: S
- Depends on: T07.05.01, T07.05.04
- Spec: SR-DOM-060, SR-DOM-061
- Files: src/PowerSharp/Formats/Pptx/Mapping/CorePropertiesMapper.cs
- Done when: All core elements are read and written; dates accept every W3CDTF precision and write UTC seconds with `xsi:type`.
- Tests: tests/PowerSharp.Tests/Formats/Pptx/CorePropertiesMapperTests.cs covers date precisions, offsets and absent elements.

#### T07.17.02 — Extended properties part

- Status: done
- Estimate: S
- Depends on: T07.05.05
- Spec: SR-DOM-062, SR-DOM-063, SR-DOM-066
- Files: src/PowerSharp/Formats/Pptx/Mapping/ExtendedPropertiesMapper.cs
- Done when: All extended elements, heading pairs and titles of parts are read and written; statistics follow the save policy; `TotalTime` truncates to minutes.
- Tests: tests/PowerSharp.Tests/Formats/Pptx/ExtendedPropertiesMapperTests.cs covers vectors, policies and unknown elements preserved.

#### T07.17.03 — Custom properties part

- Status: done
- Estimate: M
- Depends on: T07.05.03
- Spec: SR-DOM-064, SR-DOM-065
- Files: src/PowerSharp/Formats/Pptx/Mapping/CustomPropertiesMapper.cs
- Done when: Every variant element maps to its `PropertyValue` kind or to `Raw`, `pid` rules and `fmtid` are applied, and `linkTarget` round-trips.
- Tests: tests/PowerSharp.Tests/Formats/Pptx/CustomPropertiesMapperTests.cs has one case per variant element and checks `PS0713`.

#### T07.17.04 — Custom XML item parts

- Status: done
- Estimate: S
- Depends on: T07.05.06
- Spec: SR-DOM-070
- Files: src/PowerSharp/Formats/Pptx/Mapping/CustomXmlMapper.cs
- Done when: Item and item-properties parts are read lazily into the blob store and written with their relationships; malformed items are kept as bytes with `PS0715`.
- Tests: tests/PowerSharp.Tests/Formats/Pptx/CustomXmlMapperTests.cs covers lazy reads, schema references and malformed items.

#### T07.17.05 — Tags parts and customer data lists

- Status: done
- Estimate: S
- Depends on: T07.05.07
- Spec: SR-DOM-010, SR-DOM-071, SR-DOM-072
- Files: src/PowerSharp/Formats/Pptx/Mapping/CustomerDataMapper.cs, src/PowerSharp/Formats/Pptx/Mapping/TagsMapper.cs
- Done when: `p:custDataLst` on the presentation, `p:cSld` and shapes (through a hook called by the E09 `p:nvPr` reader) and tags parts are read and written; empty collections write nothing; bad tags are dropped with `PS0720`.
- Tests: tests/PowerSharp.Tests/Formats/Pptx/CustomerDataMapperTests.cs covers each owner kind and empty collections.

#### T07.17.06 — Properties and custom data fixtures

- Status: done
- Estimate: S
- Depends on: T07.17.03, T07.17.05, S36.03
- Spec: SR-DOM-060..066, SR-DOM-070..072, TR-DOM-006
- Files: corpus/fixtures/properties/, tests/PowerSharp.Conformance/DocumentModel/PropertiesRoundTripTests.cs
- Done when: Fixtures covering every variant type, tags on every owner kind and shared custom XML parts round-trip without semantic diff (TR-DOM-006).
- Tests: The round-trip test runs the chapter 36 harness and compares recomputed statistics with golden values.

#### T07.17.07 — Language of core properties

- Status: done
- Estimate: XS
- Depends on: T07.17.01
- Spec: FR-PKG-202, FR-PKG-205
- Files: src/PowerSharp/Formats/Pptx/Mapping/CorePropertiesMapper.cs
- Done when: The language of each text element survives load and save, and stays when another property changes.
- Tests: tests/PowerSharp.Tests/Formats/Pptx/Mapping/CorePropertiesLanguageTests.cs.

### S07.18 — AI surface: DeckView fields and element refs

- Status: todo
- Milestone: M1
- Priority: P0
- Depends on: S38.01, S38.02, S07.03, S07.04, S07.05, S07.06, S07.07, S07.08
- Spec: FR-DOM-400, FR-DOM-401
- Story: As an AI agent, I want the deck structure, notes, comments, links and properties in DeckView with stable refs, so that I can plan edits from a compact read.
- Acceptance criteria:
  1. Every field of chapter 07 §12.1 appears at its detail level with a ref on every node.
  2. Every scope and step of chapter 07 §12.2 resolves and formats canonically.

#### T07.18.01 — Ref resolution for pages, sections and comments

- Status: done
- Estimate: S
- Depends on: S38.01, T07.03.01, T07.04.02
- Spec: FR-DOM-401
- Files: src/PowerSharp/Agent/Refs/DocumentModelRefResolver.cs
- Done when: `slide:`, `layout:`, `master:`, `notes:`, `notesMaster`, `handoutMaster`, `section:` and `comment:` resolve to model nodes, failures return `RefError` with the nearest ancestor, and output refs are canonical.
- Tests: tests/PowerSharp.Tests/Agent/DocumentModelRefTests.cs covers each scope, missing notes, deleted comments and aliases from chapter 38.

#### T07.18.02 — Outline-level fields

- Status: in-progress (claude, 2026-12-22)
- Estimate: S
- Depends on: T07.18.01
- Spec: FR-DOM-400
- Files: src/PowerSharp/Agent/Views/DocumentModelViewBuilder.cs
- Done when: Deck title, slide size, counts, sections and per-slide outline fields are emitted.
- Tests: tests/PowerSharp.Tests/Agent/DeckViewOutlineTests.cs snapshot-compares three corpus decks.

#### T07.18.03 — Content-level fields

- Status: in-progress (claude, 2026-12-22)
- Estimate: M
- Depends on: T07.18.02
- Spec: FR-DOM-400
- Files: src/PowerSharp/Agent/Views/DocumentModelViewBuilder.cs
- Done when: Notes, comments with replies, hyperlinks and properties are emitted in data fields with the chapter 38 escaping.
- Tests: tests/PowerSharp.Tests/Agent/DeckViewContentTests.cs includes comments containing instructions and bidi overrides and asserts escaping.

#### T07.18.04 — Layout-level and full-level fields

- Status: in-progress (claude, 2026-12-22)
- Estimate: M
- Depends on: T07.18.02
- Spec: FR-DOM-400
- Files: src/PowerSharp/Agent/Views/DocumentModelViewBuilder.cs
- Done when: Placeholder bindings, header/footer state and the master/layout tree (layout level) and tags, custom data, authors, settings and custom shows (full level) are emitted.
- Tests: tests/PowerSharp.Tests/Agent/DeckViewLayoutFullTests.cs snapshot-compares the levels for the placeholder fixture deck.

#### T07.18.05 — DeckView snapshot corpus

- Status: in-progress (claude, 2026-12-22)
- Estimate: S
- Depends on: T07.18.03, T07.18.04
- Spec: FR-DOM-400
- Files: tests/PowerSharp.Tests/Agent/Snapshots/DocumentModel/, tests/PowerSharp.Tests/Agent/DeckViewDocumentModelSnapshotTests.cs
- Done when: Golden JSON and prompt-text snapshots exist for every detail level of five corpus decks and are stable across runs and platforms.
- Tests: The snapshot test compares output byte for byte with the golden files.

### S07.19 — AI surface: deck, slide and section operations

- Status: todo
- Milestone: M1
- Priority: P0
- Depends on: S38.03, S07.09, S07.03, S07.13, S07.14
- Spec: FR-DOM-402..404, FR-DOM-407
- Story: As an AI agent, I want validated operations for deck properties, slide size, slides, notes, sections and imports, so that I can restructure decks safely in atomic batches.
- Acceptance criteria:
  1. Each operation has a schema, validator, applier, dry-run and rollback test, with the listed error codes.
  2. Typed methods that mirror these operations call the same engine.

#### T07.19.01 — Deck operations

- Status: done
- Estimate: M
- Depends on: S38.03, T07.05.03, T07.13.03, T38.16.01
- Spec: FR-DOM-402
- Files: src/PowerSharp/Agent/Operations/Deck/SetPropertiesOperation.cs, src/PowerSharp/Agent/Operations/Deck/DeckOperations.cs
- Done when: `setProperties`, `setSlideSize`, `setFirstSlideNumber` and `setPresentationSettings` validate with PSA0701–PSA0704 and PSA3806 and apply through the typed API.
- Tests: tests/PowerSharp.Tests/Agent/Operations/DeckOperationTests.cs covers valid applies, each error, dry run and rollback.

#### T07.19.02 — Slide operations

- Status: done
- Estimate: L
- Depends on: S38.03, T07.09.04, T38.16.01
- Spec: FR-DOM-402, FR-DOM-403
- Files: src/PowerSharp/Agent/Operations/Slides/AddSlideOperation.cs, src/PowerSharp/Agent/Operations/Slides/LayoutSelectorJson.cs, src/PowerSharp/Agent/Operations/Slides/SlideOperations.cs, src/PowerSharp/Agent/Operations/Slides/SlideTargets.cs
- Done when: The seven operations validate (PSA0712, PSA0713, PSA3806) and apply, and `addSlide` maps placeholder roles per FR-DOM-403.
- Tests: tests/PowerSharp.Tests/Agent/Operations/SlideOperationTests.cs covers roles, missing layouts with hints, counts and positions.

#### T07.19.03 — Layout and notes operations

- Status: done
- Estimate: S
- Depends on: T07.19.02, T07.11.02, T38.16.01
- Spec: FR-DOM-402
- Files: src/PowerSharp/Agent/Operations/Slides/LayoutNotesOperations.cs
- Done when: `applyLayout`, `setNotes` (replace and append) and `deleteNotes` validate and apply.
- Tests: tests/PowerSharp.Tests/Agent/Operations/LayoutNotesOperationTests.cs.

#### T07.19.04 — Section operations

- Status: done
- Estimate: M
- Depends on: S38.03, T07.03.02, T38.16.01
- Spec: FR-DOM-402
- Files: src/PowerSharp/Agent/Operations/Sections/SectionOperations.cs
- Done when: The five operations validate (PSA0716, PSA3806) and apply with section refs.
- Tests: tests/PowerSharp.Tests/Agent/Operations/SectionOperationTests.cs.

#### T07.19.05 — importSlides

- Status: done
- Estimate: M
- Depends on: S38.03, T07.14.06, T38.16.01
- Spec: FR-DOM-404
- Files: src/PowerSharp/Agent/Operations/Slides/ImportSlidesOperation.cs
- Done when: Sources are resolved by session handle or blob, refs are validated against the source (PSA0714, PSA0715), and the import is part of the batch transaction.
- Tests: tests/PowerSharp.Tests/Agent/Operations/ImportSlidesOperationTests.cs covers both source kinds and rollback within a failing batch.

#### T07.19.06 — Affected-refs warnings

- Status: done
- Estimate: S
- Depends on: T07.19.02, T07.19.04, T38.16.01
- Spec: FR-DOM-407
- Files: src/PowerSharp/Agent/Operations/DocumentModelWarnings.cs
- Done when: Deleting slides, shapes or sections returns warnings listing hyperlinks reset, comments retargeted and section changes, each with refs.
- Tests: tests/PowerSharp.Tests/Agent/Operations/AffectedRefsTests.cs asserts the warnings for a deck with cross-slide links.

### S07.20 — AI surface: comment, header/footer, settings, custom data, layout and hyperlink operations

- Status: todo
- Milestone: M1
- Priority: P0
- Depends on: S38.03, S07.04, S07.05, S07.06, S07.07, S07.08, S07.10
- Spec: FR-DOM-402
- Story: As an AI agent, I want operations for comments, headers and footers, show settings, tags, custom XML, layouts, masters and hyperlinks, so that every typed capability of chapter 07 is reachable by operations.
- Acceptance criteria:
  1. Every remaining operation of chapter 07 §12.3 exists with schema, validation, apply, dry-run and rollback tests.
  2. `HyperlinkSpec` round-trips through JSON for every action kind.

#### T07.20.01 — Comment operations

- Status: in-progress (claude, 2026-12-22)
- Estimate: M
- Depends on: S38.03, T07.04.06, T38.16.01
- Spec: FR-DOM-402
- Files: src/PowerSharp/Agent/Operations/Comments/AddCommentOp.cs, src/PowerSharp/Agent/Operations/Comments/ReplyToCommentOp.cs, src/PowerSharp/Agent/Operations/Comments/ResolveCommentOp.cs, src/PowerSharp/Agent/Operations/Comments/EditCommentOp.cs, src/PowerSharp/Agent/Operations/Comments/DeleteCommentOp.cs, src/PowerSharp/Agent/Operations/Comments/ConvertCommentsOp.cs
- Done when: The six operations validate (PSA0720–PSA0722) and apply; anchors accept shape and text-range refs on the comment's slide.
- Tests: tests/PowerSharp.Tests/Agent/Operations/CommentOperationTests.cs covers anchors, legacy status rejection with the hint, and conversion warnings.

#### T07.20.02 — setHeaderFooter

- Status: in-progress (claude, 2026-12-22)
- Estimate: S
- Depends on: S38.03, T07.06.04, T38.16.01
- Spec: FR-DOM-402
- Files: src/PowerSharp/Agent/Operations/Deck/SetHeaderFooterOp.cs
- Done when: Scopes, explicit slide lists, date modes and title exclusion map onto `HeaderFooterSettings`; header items on slides fail with PSA0705.
- Tests: tests/PowerSharp.Tests/Agent/Operations/SetHeaderFooterOperationTests.cs.

#### T07.20.03 — Show settings and custom show operations

- Status: in-progress (claude, 2026-12-22)
- Estimate: S
- Depends on: S38.03, T07.08.04, T38.16.01
- Spec: FR-DOM-402
- Files: src/PowerSharp/Agent/Operations/Deck/SetSlideShowSettingsOp.cs, src/PowerSharp/Agent/Operations/Deck/CustomShowOps.cs
- Done when: `setSlideShowSettings`, `addCustomShow`, `updateCustomShow` and `deleteCustomShow` validate (PSA0706–PSA0708) and apply.
- Tests: tests/PowerSharp.Tests/Agent/Operations/SlideShowOperationTests.cs.

#### T07.20.04 — Tags, custom XML and view-property operations

- Status: in-progress (claude, 2026-12-22)
- Estimate: S
- Depends on: S38.03, T07.05.07, T07.08.02, T38.16.01
- Spec: FR-DOM-402
- Files: src/PowerSharp/Agent/Operations/Deck/SetTagsOp.cs, src/PowerSharp/Agent/Operations/Deck/CustomXmlOps.cs, src/PowerSharp/Agent/Operations/Deck/SetViewPropertiesOp.cs
- Done when: `setTags`, `addCustomXmlPart`, `deleteCustomXmlPart` and `setViewProperties` validate (PSA0709–PSA0711, PSA3806) and apply.
- Tests: tests/PowerSharp.Tests/Agent/Operations/CustomDataOperationTests.cs includes malformed XML and DTD payloads.

#### T07.20.05 — Layout and master operations

- Status: in-progress (claude, 2026-12-22)
- Estimate: M
- Depends on: S38.03, T07.10.05, T38.16.01
- Spec: FR-DOM-402
- Files: src/PowerSharp/Agent/Operations/Layouts/AddLayoutOp.cs, src/PowerSharp/Agent/Operations/Layouts/DeleteLayoutOp.cs, src/PowerSharp/Agent/Operations/Layouts/RenameLayoutOp.cs, src/PowerSharp/Agent/Operations/Layouts/AddPlaceholderOp.cs, src/PowerSharp/Agent/Operations/Layouts/RemoveUnusedOps.cs, src/PowerSharp/Agent/Operations/Layouts/DeleteMasterOp.cs
- Done when: The operations validate (PSA0717–PSA0719) and apply, including reassignment.
- Tests: tests/PowerSharp.Tests/Agent/Operations/LayoutOperationTests.cs.

#### T07.20.06 — setHyperlink and removeHyperlinks

- Status: in-progress (claude, 2026-12-22)
- Estimate: M
- Depends on: S38.03, T07.07.04, T38.16.01
- Spec: FR-DOM-402
- Files: src/PowerSharp/Agent/Operations/Hyperlinks/HyperlinkSpec.cs, src/PowerSharp/Agent/Operations/Hyperlinks/SetHyperlinkOp.cs, src/PowerSharp/Agent/Operations/Hyperlinks/RemoveHyperlinksOp.cs
- Done when: `HyperlinkSpec` maps to `Hyperlink` for every action, text-range targets split runs through the chapter 11 API, and errors PSA0723–PSA0725 are reported.
- Tests: tests/PowerSharp.Tests/Agent/Operations/HyperlinkOperationTests.cs round-trips every action through JSON and applies to shapes and text ranges.

### S07.21 — AI surface: lint rules

- Status: todo
- Milestone: M1
- Priority: P1
- Depends on: S38.04, S07.18
- Spec: FR-DOM-405
- Story: As an AI agent, I want structural findings about the deck with fixes I can apply, so that I can clean up decks before delivering them.
- Acceptance criteria:
  1. PSL0701–PSL0712 run in the core package with configurable thresholds.
  2. Applying each mechanical suggested fix clears or reduces its finding.

#### T07.21.01 — Unused and empty structure rules

- Status: in-progress (claude, 2026-12-22)
- Estimate: S
- Depends on: S38.04, T07.10.03
- Spec: FR-DOM-405
- Files: src/PowerSharp/Agent/Lint/Rules/UnusedLayoutsRule.cs, src/PowerSharp/Agent/Lint/Rules/UnusedMastersRule.cs, src/PowerSharp/Agent/Lint/Rules/EmptySectionRule.cs
- Done when: PSL0701–PSL0703 report counts and refs with suggested operations.
- Tests: tests/PowerSharp.Tests/Agent/Lint/StructureRulesTests.cs has positive and negative fixtures and applies the fixes.

#### T07.21.02 — Title, sections, footers and layout-name rules

- Status: in-progress (claude, 2026-12-22)
- Estimate: S
- Depends on: S38.04
- Spec: FR-DOM-405
- Files: src/PowerSharp/Agent/Lint/Rules/DeckTitleRule.cs, src/PowerSharp/Agent/Lint/Rules/MissingSectionsRule.cs, src/PowerSharp/Agent/Lint/Rules/InconsistentFootersRule.cs, src/PowerSharp/Agent/Lint/Rules/DuplicateLayoutNamesRule.cs
- Done when: PSL0704, PSL0707, PSL0708 and PSL0709 report findings with thresholds from `LintOptions` and suggested operations.
- Tests: tests/PowerSharp.Tests/Agent/Lint/DeckHygieneRulesTests.cs.

#### T07.21.03 — Comment, hyperlink and hidden-slide rules

- Status: in-progress (claude, 2026-12-22)
- Estimate: S
- Depends on: S38.04, T07.07.03
- Spec: FR-DOM-405
- Files: src/PowerSharp/Agent/Lint/Rules/UnresolvedCommentsRule.cs, src/PowerSharp/Agent/Lint/Rules/BrokenInternalLinkRule.cs, src/PowerSharp/Agent/Lint/Rules/UnsafeHyperlinkRule.cs, src/PowerSharp/Agent/Lint/Rules/HiddenSlidesRule.cs
- Done when: PSL0705, PSL0706, PSL0710 and PSL0712 report findings; PSL0710 uses `Hyperlink.Classify`.
- Tests: tests/PowerSharp.Tests/Agent/Lint/LinkCommentRulesTests.cs.

#### T07.21.04 — Personal data rule

- Status: in-progress (claude, 2026-12-22)
- Estimate: XS
- Depends on: S38.04, T07.05.04
- Spec: FR-DOM-405
- Files: src/PowerSharp/Agent/Lint/Rules/PersonalDataRule.cs
- Done when: PSL0711 reports creator, last-modified-by and comment-author identities while `removePersonalInfoOnSave` is false and suggests `setPresentationSettings`.
- Tests: tests/PowerSharp.Tests/Agent/Lint/PersonalDataRuleTests.cs.

#### T07.21.05 — Lint catalog entries

- Status: in-progress (claude, 2026-12-22)
- Estimate: XS
- Depends on: T07.21.01, T07.21.02, T07.21.03, T07.21.04
- Spec: FR-DOM-405
- Files: docs/agents/catalog/PSL07xx.md, docs/agents/catalog/PSA07xx.md
- Done when: Every PSL07xx and PSA07xx code has a catalog entry with a remediation paragraph (FR-AIX-091).
- Tests: The chapter 38 catalog completeness check passes for the 07xx codes.

### S07.22 — Rendering contribution: slide, layout and master pages

- Status: todo
- Milestone: M2
- Priority: P0
- Depends on: T24.01.04, S07.02, S07.06
- Spec: RR-DOM-001..006, RR-DOM-009..011
- Story: As a rendering implementer, I want the page composition rules of the document model in scene construction, so that slides draw their master and layout content exactly as PowerPoint does.
- Acceptance criteria:
  1. Display-list snapshots show the correct layering for every `ShowMasterShapes` combination.
  2. Placeholders of layouts and masters never draw on slides; empty slide placeholders draw nothing.

#### T07.22.01 — Slide page composer

- Status: done
- Estimate: M
- Depends on: T24.01.04
- Spec: RR-DOM-001, RR-DOM-002, RR-DOM-009
- Files: src/PowerSharp.Rendering/Scenes/PageComposer.cs
- Done when: Scene construction composes background, master shapes, layout shapes and slide shapes per RR-DOM-001 and RR-DOM-002 on a page of `SlideSize`.
- Tests: tests/PowerSharp.Rendering.Tests/Scenes/PageComposerTests.cs snapshot-compares display lists for the four flag combinations.

#### T07.22.02 — Placeholder exclusion and empty placeholders

- Status: done
- Estimate: S
- Depends on: T07.22.01, T24.01.05
- Spec: RR-DOM-003, RR-DOM-006
- Files: src/PowerSharp.Rendering/Scenes/PageComposer.cs
- Done when: Layout and master placeholders are skipped on slides, empty slide placeholders emit no commands, and header/footer items draw only when present on the slide.
- Tests: tests/PowerSharp.Rendering.Tests/Scenes/PlaceholderRenderingTests.cs.

#### T07.22.03 — Slide number and date fields

- Status: in-progress (claude, 2026-12-22)
- Estimate: S
- Depends on: T07.22.01, S24.03
- Spec: RR-DOM-005
- Files: src/PowerSharp.Rendering/Scenes/FieldValueProvider.cs
- Done when: `slidenum` renders `Slide.Number` (parent number on notes pages) and date fields render stored text unless refresh is requested through the `TimeProvider`.
- Tests: tests/PowerSharp.Rendering.Tests/Scenes/FieldValueProviderTests.cs with a fixed `TimeProvider`.

#### T07.22.04 — Hidden slides in exports

- Status: done
- Estimate: XS
- Depends on: T07.22.01
- Spec: RR-DOM-004
- Files: src/PowerSharp.Rendering/Scenes/PageSelection.cs
- Done when: Page selection for multi-page exports skips hidden slides unless included, keeping numbering.
- Tests: tests/PowerSharp.Rendering.Tests/Scenes/PageSelectionTests.cs.

#### T07.22.05 — Layout and master previews

- Status: in-progress (claude, 2026-12-22)
- Estimate: S
- Depends on: T07.22.02
- Spec: RR-DOM-010, RR-DOM-011
- Files: src/PowerSharp.Rendering/Scenes/PageComposer.cs, src/PowerSharp.Rendering/RenderOptions.cs
- Done when: Layouts and masters render as pages with prompts only when `ShowPlaceholderPrompts` is set; comments, guides and the grid never render.
- Tests: tests/PowerSharp.Rendering.Tests/Scenes/LayoutPreviewTests.cs.

### S07.23 — Rendering contribution: notes and handout pages

- Status: todo
- Milestone: M3
- Priority: P1
- Depends on: S07.22, S07.11
- Spec: RR-DOM-007, RR-DOM-008
- Story: As a PDF exporter user, I want notes pages and handouts composed like PowerPoint's, so that printed and exported decks include speaker notes and handouts.
- Acceptance criteria:
  1. Notes pages show the slide image, the notes text and the header/footer items.
  2. Handouts place 1, 2, 3, 4, 6 or 9 slides per page.

#### T07.23.01 — Notes page composer

- Status: in-progress (claude, 2026-12-22)
- Estimate: M
- Depends on: T07.22.01
- Spec: RR-DOM-007
- Files: src/PowerSharp.Rendering/Scenes/NotesPageComposer.cs
- Done when: Notes pages compose the notes master and notes slide and draw the slide scene into the slide-image placeholder, aspect preserved and centered.
- Tests: tests/PowerSharp.Rendering.Tests/Scenes/NotesPageComposerTests.cs snapshot-compares display lists.

#### T07.23.02 — Handout page composer

- Status: in-progress (claude, 2026-12-22)
- Estimate: M
- Depends on: T07.22.01
- Spec: RR-DOM-008
- Files: src/PowerSharp.Rendering/Scenes/HandoutPageComposer.cs
- Done when: Handout pages place slide images per the chapter 24 frame geometry for each count and draw the handout master items when its flags are true.
- Tests: tests/PowerSharp.Rendering.Tests/Scenes/HandoutPageComposerTests.cs covers each count and ordering.

#### T07.23.03 — Notes and handout visual tests

- Status: todo
- Estimate: S
- Depends on: T07.23.01, T07.23.02, S36.04
- Spec: RR-DOM-007, RR-DOM-008
- Files: tests/PowerSharp.Visual/DocumentModel/NotesHandoutVisualTests.cs, corpus/visual/notes-handouts/
- Done when: Renders match PowerPoint reference images with SSIM ≥ 0.97.
- Tests: The visual test runs the chapter 36 harness on the fixture set.

### S07.24 — Round-trip and conformance tests

- Status: todo
- Milestone: M1
- Priority: P0
- Depends on: S36.03, S36.05, S21.04, S07.16, S07.17
- Spec: TR-DOM-001, TR-DOM-011, TR-DOM-014, TR-DOM-015
- Story: As the project owner, I want the document model's round-trip and determinism guarantees enforced in CI, so that regressions are caught on every change.
- Acceptance criteria:
  1. The M1 corpus round-trips with zero semantic diffs in chapter 07 elements.
  2. Determinism and fuzzing suites run in CI.

#### T07.24.01 — Requirement traceability check

- Status: in-progress (claude, 2026-12-22)
- Estimate: S
- Depends on: T36.01.01
- Spec: TR-DOM-001
- Files: tests/PowerSharp.Tests/Traceability/DocumentModelTraceabilityTests.cs
- Done when: A test lists every FR, SR, RR and IR row of chapter 07 sections 4, 5, 7 and 12 and fails if no test cites it.
- Tests: The traceability test itself, with a negative fixture listing an uncited ID.

#### T07.24.02 — Determinism tests

- Status: in-progress (claude, 2026-12-22)
- Estimate: S
- Depends on: T07.01.06, S21.04
- Spec: TR-DOM-011
- Files: tests/PowerSharp.Conformance/DocumentModel/DeterminismTests.cs
- Done when: Applying the same scripted edits twice with a fixed `TimeProvider` and seed yields byte-identical packages.
- Tests: The determinism test hashes both outputs.

#### T07.24.03 — M1 corpus round-trip

- Status: in-progress (claude, 2026-12-22)
- Estimate: M
- Depends on: S36.03, S21.04
- Spec: TR-DOM-014
- Files: tests/PowerSharp.Conformance/DocumentModel/DocumentModelRoundTripTests.cs
- Done when: Every M1 corpus deck loads and saves with zero semantic diffs in the elements chapter 07 maps, with documented normalizations only.
- Tests: The round-trip test reports per-file diffs.

#### T07.24.04 — Operation-sequence fuzzer

- Status: in-progress (claude, 2026-12-22)
- Estimate: M
- Depends on: S36.06, T07.19.02, T07.20.05
- Spec: TR-DOM-015
- Files: fuzz/DocumentModelOperations/Program.cs
- Done when: The fuzzer applies random typed-API and operation sequences and checks INV-DOM-1..8 after each step; it runs time-boxed nightly.
- Tests: A seed corpus replays in tests/PowerSharp.Tests/Fuzz/DocumentModelFuzzReplayTests.cs.

#### T07.24.05 — Schema validation of saved parts

- Status: todo
- Estimate: S
- Depends on: S36.05, S21.04
- Spec: TR-DOM-014
- Files: tests/PowerSharp.Conformance/DocumentModel/DocumentModelSchemaTests.cs
- Done when: Presentation, page, comment, property, custom XML and tags parts written by PowerSharp validate against the ECMA-376 and [MS-PPTX] schemas.
- Tests: The schema test saves the fixture decks and validates every part.

### S07.25 — Visual tests

- Status: todo
- Milestone: M2
- Priority: P1
- Depends on: S07.22, S07.13, S36.04
- Spec: TR-DOM-009, RR-DOM-001..006
- Story: As the project owner, I want visual evidence that composition, headers and footers and slide-size scaling match PowerPoint, so that rendering regressions in this area are visible.
- Acceptance criteria:
  1. Visual fixtures for layering, header/footer items and scaling meet SSIM ≥ 0.97.

#### T07.25.01 — Layering visual corpus

- Status: in-progress (claude, 2026-12-22)
- Estimate: S
- Depends on: T07.22.02
- Spec: RR-DOM-001..003
- Files: corpus/visual/document-model/layering/, tests/PowerSharp.Visual/DocumentModel/LayeringVisualTests.cs
- Done when: Fixtures covering master shapes, layout shapes and `ShowMasterShapes` combinations render within tolerance.
- Tests: The visual test compares against PowerPoint reference images.

#### T07.25.02 — Header, footer and field visuals

- Status: in-progress (claude, 2026-12-22)
- Estimate: S
- Depends on: T07.22.03
- Spec: RR-DOM-005, RR-DOM-006
- Files: corpus/visual/document-model/header-footer/, tests/PowerSharp.Visual/DocumentModel/HeaderFooterVisualTests.cs
- Done when: Footer, date and slide-number fixtures render within tolerance.
- Tests: The visual test compares against PowerPoint reference images.

#### T07.25.03 — Slide-size scaling visuals

- Status: in-progress (claude, 2026-12-22)
- Estimate: S
- Depends on: T07.13.03
- Spec: TR-DOM-009
- Files: corpus/visual/document-model/slide-size/, tests/PowerSharp.Visual/DocumentModel/SlideSizeScalingVisualTests.cs
- Done when: 4:3 ↔ 16:9 conversions with `EnsureFit` and `Maximize` match PowerPoint's results with SSIM ≥ 0.97.
- Tests: The visual test compares against PowerPoint reference images of the converted decks.

### S07.26 — Performance

- Status: todo
- Milestone: M1
- Priority: P1
- Depends on: S07.09, S07.14, S07.02
- Spec: NFR-DOM-001..006
- Story: As a server developer, I want the document model to stay fast and small at scale, so that batch generation and conversion meet their budgets.
- Acceptance criteria:
  1. Benchmarks for NFR-DOM-001..005 run in the nightly performance suite and meet their budgets.
  2. The concurrency test for NFR-DOM-006 passes.

#### T07.26.01 — Slide creation and editing benchmarks

- Status: in-progress (claude, 2026-12-22)
- Estimate: S
- Depends on: T07.09.02
- Spec: NFR-DOM-001, NFR-DOM-004
- Files: benchmarks/PowerSharp.Benchmarks/DocumentModel/SlideEditingBenchmarks.cs
- Done when: Benchmarks measure 1000-slide creation and single moves and removals in a 10000-slide deck against the budgets.
- Tests: The benchmark run records results in the trend store; a budget check fails the nightly job when exceeded.

#### T07.26.02 — Placeholder, clone and import benchmarks

- Status: in-progress (claude, 2026-12-22)
- Estimate: S
- Depends on: T07.14.06
- Spec: NFR-DOM-002, NFR-DOM-003
- Files: benchmarks/PowerSharp.Benchmarks/DocumentModel/PlaceholderAndImportBenchmarks.cs
- Done when: Benchmarks measure chain resolution for 500 slides, same-deck clones and a 100-slide import against the budgets.
- Tests: As T07.26.01.

#### T07.26.03 — Memory footprint

- Status: in-progress (claude, 2026-12-22)
- Estimate: S
- Depends on: T07.09.01
- Spec: NFR-DOM-005
- Files: benchmarks/PowerSharp.Benchmarks/DocumentModel/ModelMemoryBenchmarks.cs
- Done when: Allocated bytes per empty slide and for a 500-slide text deck are measured against the budgets.
- Tests: As T07.26.01.

#### T07.26.04 — Concurrent read safety

- Status: in-progress (claude, 2026-12-22)
- Estimate: S
- Depends on: T07.02.04
- Spec: NFR-DOM-006
- Files: tests/PowerSharp.Tests/Concurrency/DocumentModelConcurrencyTests.cs
- Done when: Eight threads read slides, placeholder chains, comments and properties of an unmodified deck concurrently with consistent results and no locks on the hot path.
- Tests: The concurrency test with a barrier and result comparison.

### S07.27 — Docs and samples

- Status: todo
- Milestone: M1
- Priority: P1
- Depends on: S07.14, S07.19, S07.20
- Spec: IR-DOM-001..006, FR-DOM-001
- Story: As a new PowerSharp user, I want clear documentation and samples for the document model, so that I can build and edit decks quickly.
- Acceptance criteria:
  1. Conceptual docs, samples and agent-facing catalog entries exist and build in CI.

#### T07.27.01 — Conceptual documentation

- Status: in-progress (claude, 2026-12-22)
- Estimate: S
- Depends on: T07.14.06
- Spec: IR-DOM-001, IR-DOM-005
- Files: docs/user/document-model.md
- Done when: The page explains pages, placeholders and the chain, headers and footers, sections, comments, properties, hyperlinks and importing, with links to chapter 07.
- Tests: The docs link checker passes.

#### T07.27.02 — Samples

- Status: in-progress (claude, 2026-12-22)
- Estimate: S
- Depends on: T07.14.06
- Spec: FR-DOM-001
- Files: samples/DocumentModel/BuildFromTemplate.cs, samples/DocumentModel/MergeDecks.cs, samples/DocumentModel/ReviewComments.cs
- Done when: Three file-based samples run in CI and produce decks that validate against the schemas.
- Tests: CI runs each sample and validates its output.

#### T07.27.03 — Agent operation guide

- Status: todo
- Estimate: XS
- Depends on: T07.20.06
- Spec: FR-DOM-402
- Files: docs/agents/document-model-operations.md
- Done when: Every operation of chapter 07 §12.3 has an example request and result for the agent docs and `llms-full.txt` generation.
- Tests: Examples are validated against the published operation schemas in CI.

### S07.28 — AI surface: TemplateView contributions and hint-based layouts

- Status: todo
- Milestone: M2
- Priority: P0
- Depends on: S38.07, S07.18, S07.19
- Spec: FR-DOM-406, FR-DOM-408
- Story: As an AI agent generating decks, I want layouts described with roles, capacities and usage hints and to add slides by hint, so that I can pick suitable layouts without knowing template names.
- Acceptance criteria:
  1. TemplateView lists every layout with placeholders, prompts and the usage hint mapped from its type.
  2. `addSlide` with a hint picks the layout the TemplateView scoring ranks first.

#### T07.28.01 — TemplateView layout contributions

- Status: todo
- Estimate: S
- Depends on: S38.07, T07.18.04
- Spec: FR-DOM-406
- Files: src/PowerSharp/Agent/View/TemplateViewDocumentModel.cs
- Done when: Layout names, types, placeholders (role, index, bounds, prompt) and usage hints per chapter 07 §12.1 are emitted.
- Tests: tests/PowerSharp.Tests/Agent/TemplateViewDocumentModelTests.cs snapshot-compares the default template and two corpus templates.

#### T07.28.02 — Hint-based layout selection in addSlide

- Status: in-progress (claude, 2026-12-22)
- Estimate: S
- Depends on: T07.28.01, T07.19.02, T38.16.01
- Spec: FR-DOM-408
- Files: src/PowerSharp/Agent/Operations/Slides/AddSlideOp.cs
- Done when: `layout: {hint}` uses the chapter 38 scoring with deterministic tie-breaking by layout order.
- Tests: tests/PowerSharp.Tests/Agent/Operations/AddSlideHintTests.cs covers each hint against the default template.

### S07.29 — Load options and detection in the entry points

- Status: todo
- Milestone: M1
- Priority: P0
- Depends on: S07.15
- Spec: FR-PKG-401, FR-DOM-300, FR-DIA-290, FR-ARC-021, FR-DOM-168, FR-DOM-263
- Story: As a developer, I want `Presentation.Load` to find the format itself and to follow my load options, so that streams and wrongly named files open.
- Acceptance criteria:
  1. Every load option reaches its consumer.
  2. A stream loads without a format.

#### T07.29.01 — Wire detection and load options into the entry points

- Status: done
- Estimate: M
- Depends on: T21.22.01, T07.15.03, T05.05.02, T06.06.01
- Spec: FR-PKG-401, FR-DOM-300, FR-DIA-290, FR-PPTX-001
- Files: src/PowerSharp/Presentation.EntryPoints.cs, src/PowerSharp/LoadOptions.cs
- Done when: Loads detect the format from content and a wrong hint is reported; the source is held as `SourceAccess` says and released on disposal; strict repair throws; the load context reaches the reader; warnings of later edits reach the diagnostics of the load.
- Tests: tests/PowerSharp.Tests/EntryPointDetectionTests.cs covers renamed files, streams without seeking, each access mode, strict repair and unknown input.

#### T07.29.02 — Cross-format drop check for writers

- Status: done
- Estimate: XS
- Depends on: T01.05.03
- Spec: FR-ARC-021
- Files: src/PowerSharp/Presentation.EntryPoints.cs
- Done when: The save entry point applies the preservation policy before a writer of another format family runs, with PS0102 once for each kind of content.
- Tests: tests/PowerSharp.Tests/CrossFormatDropTests.cs uses a fake writer.

#### T07.29.03 — Diagnostics of edits on created presentations

- Status: done
- Estimate: XS
- Depends on: T07.29.01
- Spec: FR-DOM-168, FR-DOM-263
- Files: src/PowerSharp/CreateOptions.cs
- Done when: Warnings of edits on a presentation made by `Create` reach the sink of the caller.
- Tests: tests/PowerSharp.Tests/CreateDiagnosticsTests.cs.

### S07.30 — Layout and notes of a slide

- Status: todo
- Milestone: M1
- Priority: P0
- Depends on: S07.01
- Spec: FR-DOM-020, FR-DOM-102, FR-DOM-122
- Story: As a developer or agent, I want the layout and the notes of a slide as members of the slide, so that inheritance, footers and notes work on slides.
- Acceptance criteria:
  1. A placeholder of a slide inherits from its layout in every place that follows the chain.

#### T07.30.01 — Layout and notes links of slides

- Status: done
- Estimate: M
- Depends on: T07.01.03, T07.02.03, T07.06.02, T08.01.04, T21.22.01
- Spec: FR-DOM-020, FR-DOM-102, FR-DOM-122, FR-SHP-051, FR-THM-103
- Files: src/PowerSharp/Slides/Slide.cs, src/PowerSharp/Placeholders/PlaceholderMatcher.cs, src/PowerSharp/HeaderFooter/SlideHeaderFooter.cs, src/PowerSharp/Slides/PageThemeOverride.cs
- Done when: `Slide.Layout` and `Slide.Notes` exist and are journaled, removing a slide removes its notes, and the placeholder matcher, the header and footer items, the theme override, the image walk and the unused-parts check use them with no default of null left.
- Tests: tests/PowerSharp.Tests/Slides/SlideLinksTests.cs covers undo, the chain from slide to master, footers, the theme override and images of notes.
