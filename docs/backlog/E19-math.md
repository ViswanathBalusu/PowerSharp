# E19 — Math (OMML)

- Status: todo
- Milestones: M4, M6
- Priority: P1
- Spec: [19-math.md](../spec/19-math.md)
- Depends on: E01, E06, E11, E12, E21, E36, E38
- Goal: Equations are modelled with every Office Math structure, read and written exactly as PowerPoint stores them (including the fallback picture), built fluently in C#, converted to and from LaTeX, MathML and UnicodeMath, laid out with the OpenType MATH table, rendered in every backend, and fully operable by agents in LaTeX.

## Scope

The math model, builder, conversions and OMML mapping in the document core (`PowerSharp.Equations`, name pending D-006); the PresentationML `a14:m` embedding with `mc:AlternateContent` and fallbacks; the math layout engine, rendering contribution and fallback-picture service in `PowerSharp.Rendering`; the math AI surface and lint; round-trip, visual, fuzz and performance tests.

Not in this epic: paragraphs and agent-text rules around math (E11); fonts, shaping and inline-object layout (E12); display-list construction for text (E24); Equation Editor 3.0 and MathType OLE objects (E15); PPT and ODP math mappings (E22, E23); MathML placement in HTML and PDF tagging (E30, E27).

## Exit criteria

1. All P0 and P1 requirements of chapter 19 are implemented and tested on Tier 1 RIDs.
2. The equation deck and every corpus file with math round-trip without semantic differences, and written math validates.
3. LaTeX, MathML and UnicodeMath conversions pass their suites, and DeckView shows LaTeX for every equation.
4. Visual tests meet TR-MTH-008, and decks with equations created by PowerSharp open in PowerPoint with editable equations.

## Stories

### S19.01 — Math model

- Status: todo
- Milestone: M4
- Priority: P0
- Depends on: S11.01, S01.04
- Spec: FR-MTH-001..010, FR-MTH-012, FR-MTH-013, FR-MTH-020..034, FR-MTH-050, FR-MTH-051, FR-MTH-054, IR-MTH-001, IR-MTH-002
- Story: As a developer, I want a typed model of every Office Math structure with nullable declared properties, so that I can inspect and edit equations without XML.
- Acceptance criteria:
  1. Every structure, argument, run property and enumeration of chapter 19 §3.3 exists with ranges and defaults.
  2. Invariants hold: fixed arguments, rectangular matrices, nesting limit, single ownership.

#### T19.01.01 — Math enumerations and value types

- Status: done
- Estimate: S
- Depends on: none
- Spec: FR-MTH-003, IR-MTH-001
- Files: src/PowerSharp/Equations/MathEnums.cs, src/PowerSharp/Equations/MathBreak.cs
- Done when: `MathJustification`, `MathFractionKind`, `MathDelimiterShape`, `MathLimitLocation`, `MathVerticalPosition`, `MathVerticalAlignment`, `MathHorizontalAlignment`, `MathSpacingRule`, `MathScript`, `MathStyle` (each with `Unknown` and token tables) and `MathBreak` exist.
- Tests: tests/PowerSharp.Tests/Equations/MathEnumTests.cs round-trips every token.

#### T19.01.02 — Items, paragraphs, zones and arguments

- Status: done
- Estimate: M
- Depends on: T19.01.01
- Spec: FR-MTH-001, FR-MTH-002, FR-MTH-004, FR-MTH-005, FR-MTH-009, FR-MTH-010, IR-MTH-002
- Files: src/PowerSharp/Equations/MathItemContent.cs, src/PowerSharp/Equations/MathContent.cs, src/PowerSharp/Equations/MathParagraph.cs, src/PowerSharp/Equations/MathZone.cs, src/PowerSharp/Equations/MathArgument.cs, src/PowerSharp/Equations/MathNode.cs
- Done when: `MathItem` (the [11] inline item) holds a `MathParagraph` or `MathZone`; zones, paragraphs and arguments follow single ownership with `Clone`, argument sizes −2..2, the last-zone rule, version increments and layout-dirty marking; the assembly has no rendering references.
- Tests: tests/PowerSharp.Tests/Equations/MathContainerTests.cs.

#### T19.01.03 — Runs and control properties

- Status: done
- Estimate: S
- Depends on: T19.01.02
- Spec: FR-MTH-006, FR-MTH-050, FR-MTH-051, FR-MTH-054
- Files: src/PowerSharp/Equations/MathRun.cs, src/PowerSharp/Equations/MathRunProperties.cs
- Done when: `MathRun` carries text, math run properties and DrawingML run properties; structures expose control properties created on demand; runs created by PowerSharp declare `Cambria Math`.
- Tests: tests/PowerSharp.Tests/Equations/MathRunTests.cs.

#### T19.01.04 — Structures: accent to group character

- Status: done
- Estimate: M
- Depends on: T19.01.02
- Spec: FR-MTH-020..028
- Files: src/PowerSharp/Equations/Structures/MathAccent.cs, src/PowerSharp/Equations/Structures/MathBar.cs, src/PowerSharp/Equations/Structures/MathBorderBox.cs, src/PowerSharp/Equations/Structures/MathBox.cs, src/PowerSharp/Equations/Structures/MathDelimiter.cs, src/PowerSharp/Equations/Structures/MathEquationArray.cs, src/PowerSharp/Equations/Structures/MathFraction.cs, src/PowerSharp/Equations/Structures/MathFunction.cs, src/PowerSharp/Equations/Structures/MathGroupCharacter.cs
- Done when: Each structure exposes its arguments and nullable properties with the defaults of chapter 19 §5.2 reported as effective values.
- Tests: tests/PowerSharp.Tests/Equations/StructureTestsA.cs covers properties, defaults and argument invariants.

#### T19.01.05 — Structures: limits to scripts

- Status: done
- Estimate: M
- Depends on: T19.01.02
- Spec: FR-MTH-007, FR-MTH-029..034
- Files: src/PowerSharp/Equations/Structures/MathLimits.cs, src/PowerSharp/Equations/Structures/MathMatrix.cs, src/PowerSharp/Equations/Structures/MathNary.cs, src/PowerSharp/Equations/Structures/MathPhantom.cs, src/PowerSharp/Equations/Structures/MathRadical.cs, src/PowerSharp/Equations/Structures/MathScripts.cs
- Done when: Limits, matrices (rectangular grids with column properties), n-ary operators (limit location default by operator), phantoms, radicals and the four script structures exist with their properties.
- Tests: tests/PowerSharp.Tests/Equations/StructureTestsB.cs.

#### T19.01.06 — Nesting limit, preserved nodes and effective defaults

- Status: done
- Estimate: S
- Depends on: T19.01.04, T19.01.05
- Spec: FR-MTH-008, FR-MTH-012, FR-MTH-013
- Files: src/PowerSharp/Equations/PreservedMathNode.cs, src/PowerSharp/Equations/MathDefaults.cs
- Done when: Insertion beyond `Math.MaxNestingDepth` throws, unknown OMML is held as `PreservedMathNode`, and effective values resolve to the defaults of chapter 19 §6.1 with run formatting from the [11] chain.
- Tests: tests/PowerSharp.Tests/Equations/MathDefaultsTests.cs.

### S19.02 — OMML reader

- Status: todo
- Milestone: M4
- Priority: P0
- Depends on: S19.01, S11.02, S21.01, S06.03
- Spec: SR-MTH-001..003, SR-MTH-009, SR-MTH-011, SR-MTH-020..038, SR-MTH-050..057, FR-MTH-052, FR-MTH-053
- Story: As a server developer, I want every OMML element read into the model exactly, from PowerPoint and from content pasted from Word, so that equations survive any processing.
- Acceptance criteria:
  1. Every element and property of chapter 19 §5 reads with its defaults.
  2. Damaged structures are repaired with PS1907; unknown content is preserved.
  3. The [MS-OI29500] notes for math are audited.

#### T19.02.01 — Containers and arguments

- Status: done
- Estimate: M
- Depends on: none
- Spec: SR-MTH-001, SR-MTH-002, SR-MTH-003, SR-MTH-009, SR-MTH-037
- Files: src/PowerSharp/Formats/Pptx/Math/MathReader.cs, src/PowerSharp/Formats/Pptx/Math/OnOffValue.cs
- Done when: `a14:m` with `m:oMathPara` or `m:oMath` reads into a `MathItem`, other content becomes `PreservedInline`, `ST_OnOff` forms and value-less elements read correctly, and arguments read with size and control properties.
- Tests: tests/PowerSharp.Tests/Formats/Pptx/Math/MathContainerReadTests.cs.

#### T19.02.02 — Structures: accent to group character

- Status: done
- Estimate: M
- Depends on: T19.02.01
- Spec: SR-MTH-020..028
- Files: src/PowerSharp/Formats/Pptx/Math/StructureReadersA.cs
- Done when: `m:acc`, `m:bar`, `m:borderBox`, `m:box`, `m:d`, `m:eqArr`, `m:f`, `m:func` and `m:groupChr` read with every property and default, including empty `m:val` delimiter characters.
- Tests: tests/PowerSharp.Tests/Formats/Pptx/Math/StructureReadTestsA.cs uses one fixture per element and property.

#### T19.02.03 — Structures: limits to scripts, with repairs

- Status: done
- Estimate: M
- Depends on: T19.02.01
- Spec: SR-MTH-029..036, SR-MTH-038
- Files: src/PowerSharp/Formats/Pptx/Math/StructureReadersB.cs
- Done when: `m:limLow`, `m:limUpp`, `m:m` (with `m:mcs`), `m:nary`, `m:phant`, `m:rad`, `m:sPre`, `m:sSub`, `m:sSup` and `m:sSubSup` read; ragged matrices are padded, inconsistent column counts normalized and missing arguments added, each with PS1907.
- Tests: tests/PowerSharp.Tests/Formats/Pptx/Math/StructureReadTestsB.cs covers each element and each repair.

#### T19.02.04 — Runs and control properties

- Status: done
- Estimate: M
- Depends on: T19.02.01
- Spec: SR-MTH-050..055, FR-MTH-052, FR-MTH-053
- Files: src/PowerSharp/Formats/Pptx/Math/MathRunReader.cs
- Done when: `m:r` reads `m:rPr`, `a:rPr` (through the [11] run mapping) or preserved `w:rPr`, concatenated `m:t` with whitespace, preserved Word run content, mathematical alphanumeric characters verbatim, and `m:ctrlPr` with preserved revision marks; `ST_Char` values keep one code point.
- Tests: tests/PowerSharp.Tests/Formats/Pptx/Math/MathRunReadTests.cs uses a PowerPoint-authored and a Word-pasted fixture.

#### T19.02.05 — Preservation, clamping and Strict math

- Status: done
- Estimate: S
- Depends on: T19.02.02, T19.02.03, T19.02.04
- Spec: SR-MTH-011, SR-MTH-056, SR-MTH-057, FR-MTH-012
- Files: src/PowerSharp/Formats/Pptx/Math/MathPreservation.cs
- Done when: Unknown elements and attributes are preserved at their positions, out-of-range `m:argSz` and `m:alnAt` are clamped with PS1907 keeping the original token, and the Strict math namespace reads.
- Tests: tests/PowerSharp.Tests/Formats/Pptx/Math/MathPreservationTests.cs.

#### T19.02.06 — Math deviation register audit

- Status: done
- Estimate: M
- Depends on: T19.02.05
- Spec: SR-MTH-004, FR-MTH-053
- Files: docs/spec/19-math.md, docs/research/math/powerpoint-math-storage.md
- Done when: Every §22.1 element is checked against its [MS-OI29500] entry, chapter 19 §6.9 lists each documented deviation with evidence from team-made PowerPoint files, and the "to verify" rows are confirmed or corrected.
- Tests: tests/PowerSharp.Tests/Formats/Pptx/Math/MathDeviationTests.cs has one test per register row.

### S19.03 — OMML writer

- Status: todo
- Milestone: M4
- Priority: P0
- Depends on: S19.02, S21.02
- Spec: SR-MTH-010, SR-MTH-020..038, SR-MTH-050, SR-MTH-052, SR-MTH-054, SR-MTH-057, SR-MTH-058
- Story: As a server developer, I want equations written in canonical OMML that PowerPoint opens, so that edited and generated equations stay editable.
- Acceptance criteria:
  1. Every structure writes its property element first and its arguments in schema order with only declared properties.
  2. Output is deterministic and validates against the math schema.

#### T19.03.01 — Structure writers

- Status: done
- Estimate: M
- Depends on: T19.02.05
- Spec: SR-MTH-010, SR-MTH-020..038
- Files: src/PowerSharp/Formats/Pptx/Math/MathWriter.cs, src/PowerSharp/Formats/Pptx/Math/StructureWriters.cs
- Done when: Every structure, argument and property writes in schema order with `ST_OnOff` as `1`/`0`, normalized matrix column properties and preserved content at its anchors.
- Tests: tests/PowerSharp.Tests/Formats/Pptx/Math/StructureWriteTests.cs compares golden XML per element.

#### T19.03.02 — Runs and control properties

- Status: done
- Estimate: S
- Depends on: T19.03.01
- Spec: SR-MTH-050, SR-MTH-052, SR-MTH-054
- Files: src/PowerSharp/Formats/Pptx/Math/MathRunWriter.cs
- Done when: Runs write `m:rPr`, `a:rPr` and `m:t` (with `xml:space="preserve"` when needed), preserved `w:rPr` stays untouched, and control properties write their `a:rPr`.
- Tests: tests/PowerSharp.Tests/Formats/Pptx/Math/MathRunWriteTests.cs.

#### T19.03.03 — Strict output and determinism

- Status: done
- Estimate: S
- Depends on: T19.03.02
- Spec: SR-MTH-057, SR-MTH-058
- Files: src/PowerSharp/Formats/Pptx/Math/MathNamespaces.cs
- Done when: Strict output uses the Strict math namespace, prefixes are `m`, `a14`, `a`, `mc`, and identical models give identical bytes.
- Tests: tests/PowerSharp.Tests/Formats/Pptx/Math/MathDeterminismTests.cs saves twice and compares bytes.

#### T19.03.04 — Element round-trip fixtures

- Status: done
- Estimate: M
- Depends on: T19.03.03
- Spec: SR-MTH-020..038
- Files: tests/PowerSharp.Tests/Formats/Pptx/Math/Fixtures/, tests/PowerSharp.Tests/Formats/Pptx/Math/MathRoundTripTests.cs
- Done when: Every element and property has a fixture that reads and writes back without semantic difference.
- Tests: tests/PowerSharp.Tests/Formats/Pptx/Math/MathRoundTripTests.cs.

### S19.04 — PresentationML embedding and fallback pictures

- Status: todo
- Milestone: M4
- Priority: P0
- Depends on: S19.03, S06.03, S21.02, S21.03, S14.01
- Spec: SR-MTH-004..008, FR-MTH-212, FR-MTH-213, RR-MTH-011
- Story: As a deck author, I want shapes with equations wrapped and given fallbacks exactly as PowerPoint does, so that the files work in every PowerPoint version and other readers.
- Acceptance criteria:
  1. Wrapped shapes read from the `a14` choice with the fallback preserved; unchanged fallbacks write back verbatim.
  2. Changed math gets a matching picture fallback with the snapshot service, linear text without it, or none on request; stale pictures are never written.

#### T19.04.01 — Reading wrapped shapes

- Status: done
- Estimate: M
- Depends on: T19.02.01
- Spec: SR-MTH-004, SR-MTH-008
- Files: src/PowerSharp/Formats/Pptx/Math/MathShapeWrapperReader.cs
- Done when: Shape-level `mc:AlternateContent` with `Requires="a14"` reads its choice through the [06] MCE processor, and the fallback with its relationships is preserved and tied to the shape with a change marker.
- Tests: tests/PowerSharp.Tests/Formats/Pptx/Math/MathWrapperReadTests.cs.

#### T19.04.02 — Writing the wrapper and picture fallback structure

- Status: done
- Estimate: M
- Depends on: T19.04.01, T19.03.03
- Spec: SR-MTH-005, SR-MTH-006
- Files: src/PowerSharp/Formats/Pptx/Math/MathShapeWrapperWriter.cs
- Done when: Every shape or graphic frame with math is wrapped; picture fallbacks repeat the shape with `a:blipFill` and a single invisible space run; unchanged fallbacks are written verbatim with remapped relationships.
- Tests: tests/PowerSharp.Tests/Formats/Pptx/Math/MathWrapperWriteTests.cs compares XML with a PowerPoint-authored file.

#### T19.04.03 — Linear-text and no fallback modes

- Status: done
- Estimate: S
- Depends on: T19.04.02, T19.11.01
- Spec: SR-MTH-007, FR-MTH-213
- Files: src/PowerSharp/Formats/Pptx/Math/MathFallbackPolicy.cs, src/PowerSharp/Formats/Pptx/PptxSaveOptions.Math.cs
- Done when: `MathFallback` chooses `Picture`, `LinearText` or `None` with the defaults of FR-MTH-213, linear fallbacks carry UnicodeMath text with the math formatting, and changed math never keeps its old picture.
- Tests: tests/PowerSharp.Tests/Formats/Pptx/Math/MathFallbackModeTests.cs.

#### T19.04.04 — Fallback picture service

- Status: done
- Estimate: M
- Depends on: T19.04.02, S24.03, S25.07
- Spec: FR-MTH-212, RR-MTH-011
- Files: src/PowerSharp.Rendering/Equations/MathSnapshotService.cs, src/PowerSharp.Rendering/RenderingLayoutServices.cs
- Done when: `IMathSnapshotService` renders a changed shape alone at 192 DPI with transparency to PNG, adds it to the image collection and is registered in `RenderingLayoutServices.Default`.
- Tests: tests/PowerSharp.Rendering.Tests/Equations/MathSnapshotServiceTests.cs saves an edited equation and compares the fallback with a fresh render.

#### T19.04.05 — Math in tables and notes

- Status: done
- Estimate: S
- Depends on: T19.04.02
- Spec: SR-MTH-004, SR-MTH-005
- Files: src/PowerSharp/Formats/Pptx/Math/MathGraphicFrameWrapper.cs
- Done when: Table graphic frames and notes shapes with math read and write with the wrapper and fallbacks.
- Tests: tests/PowerSharp.Tests/Formats/Pptx/Math/MathInTablesAndNotesTests.cs.

### S19.05 — Builder and editing API

- Status: todo
- Milestone: M4
- Priority: P0
- Depends on: S19.01
- Spec: FR-MTH-070..076, FR-MTH-090..095
- Story: As a C# developer, I want to build and edit equations fluently, so that generated slides can contain formulas without writing OMML or LaTeX.
- Acceptance criteria:
  1. Every structure has a builder factory and fluent extensions mirroring the inventory's capabilities.
  2. Matrix, delimiter, equation-array and zone editing keep their invariants.

#### T19.05.01 — Builder factories

- Status: done
- Estimate: M
- Depends on: none
- Spec: FR-MTH-090, FR-MTH-095
- Files: src/PowerSharp/Equations/MathBuilder.cs
- Done when: `MathBuilder` creates detached, valid nodes for every structure, throws for attached inputs and leaves optional properties undeclared.
- Tests: tests/PowerSharp.Tests/Equations/MathBuilderTests.cs builds the quadratic formula, a matrix, an integral and a cases expression and compares OMML with goldens.

#### T19.05.02 — MathSpec conversions

- Status: done
- Estimate: S
- Depends on: T19.05.01
- Spec: FR-MTH-091
- Files: src/PowerSharp/Equations/MathSpec.cs
- Done when: `MathSpec` converts from strings (runs), nodes and zones and is accepted by every factory.
- Tests: tests/PowerSharp.Tests/Equations/MathSpecTests.cs.

#### T19.05.03 — Fluent extensions

- Status: done
- Estimate: M
- Depends on: T19.05.02
- Spec: FR-MTH-092
- Files: src/PowerSharp/Equations/MathFluent.cs
- Done when: `Then`, `Over` (fraction kinds), `InParentheses`, `InDelimiters`, `AsArgumentOf`, `Sub`, `Sup`, `SubSup`, `PreSubSup`, `Sqrt`, `Root`, `WithLimitBelow`, `WithLimitAbove`, `Nary`, `Integral`, `Accent`, `Overbar`, `Underbar`, `GroupBelow`, `GroupAbove`, `Boxed`, `Box` and `ToEquationArray` exist.
- Tests: tests/PowerSharp.Tests/Equations/MathFluentTests.cs.

#### T19.05.04 — Operator, integral and function catalogues

- Status: done
- Estimate: S
- Depends on: T19.05.01
- Spec: FR-MTH-093, FR-MTH-094
- Files: src/PowerSharp/Equations/MathNaryOperator.cs, src/PowerSharp/Equations/MathIntegralKind.cs, src/PowerSharp/Equations/MathFunctionName.cs
- Done when: Operators and integral kinds map to their characters and function names cover the one-argument and limit-taking functions of FR-MTH-094.
- Tests: tests/PowerSharp.Tests/Equations/MathCatalogueTests.cs.

#### T19.05.05 — Editing structures and items

- Status: done
- Estimate: M
- Depends on: T19.05.01, T11.11.01
- Spec: FR-MTH-070..076
- Files: src/PowerSharp/Equations/Structures/MathMatrix.Editing.cs, src/PowerSharp/Equations/MathZone.Editing.cs, src/PowerSharp/Equations/MathItemFormatting.cs, src/PowerSharp/RichText/Paragraph.Math.cs
- Done when: Matrix row and column insertion and removal with column alignment ranges, `Delimit`, delimiter and equation-array argument editing, `Join`, `SetContent`, `ApplyFormat` and paragraph insertion of inline and display math behave as specified.
- Tests: tests/PowerSharp.Tests/Equations/MathEditingTests.cs.

### S19.06 — LaTeX input

- Status: todo
- Milestone: M4
- Priority: P1
- Depends on: S19.01, S19.08
- Spec: FR-MTH-110, FR-MTH-112..121, FR-MTH-231
- Story: As an AI agent or developer, I want to write equations in LaTeX, so that I can produce native, editable PowerPoint equations from the notation I already use.
- Acceptance criteria:
  1. The constructs of chapter 19 §6.3 parse into the OMML structures listed there.
  2. Errors report position and suggestions; macros are rejected; limits hold.

#### T19.06.01 — Tokenizer and parser core

- Status: done
- Estimate: M
- Depends on: none
- Spec: FR-MTH-110, FR-MTH-231
- Files: src/PowerSharp/Equations/Latex/LatexTokenizer.cs, src/PowerSharp/Equations/Latex/LatexParser.cs, src/PowerSharp/Equations/Latex/MathParseException.cs
- Done when: The grammar of chapter 19 §6.3 parses groups, commands with optional and required arguments, scripts and environments in linear time with depth bounded by `Math.MaxNestingDepth`, tracking source positions.
- Tests: tests/PowerSharp.Tests/Equations/Latex/LatexParserCoreTests.cs.

#### T19.06.02 — Scripts, fractions, radicals, operators and functions

- Status: done
- Estimate: M
- Depends on: T19.06.01
- Spec: FR-MTH-110, FR-MTH-118, FR-MTH-119
- Files: src/PowerSharp/Equations/Latex/LatexStructureMapper.cs
- Done when: Scripts, primes, prescripts, the fraction and binomial commands, radicals, large operators with limits and body rule, functions and `\operatorname` map per chapter 19 §6.3.
- Tests: tests/PowerSharp.Tests/Equations/Latex/LatexStructureTests.cs compares OMML goldens.

#### T19.06.03 — Delimiters, accents, braces and boxes

- Status: done
- Estimate: M
- Depends on: T19.06.02
- Spec: FR-MTH-110, FR-MTH-114
- Files: src/PowerSharp/Equations/Latex/LatexDecorationMapper.cs
- Done when: `\left`/`\middle`/`\right`, accent commands, over- and under-braces and brackets, `\overset`/`\underset`/`\stackrel`, extensible arrows, boxes, cancels and phantoms map per chapter 19 §6.3.
- Tests: tests/PowerSharp.Tests/Equations/Latex/LatexDecorationTests.cs.

#### T19.06.04 — Environments

- Status: done
- Estimate: M
- Depends on: T19.06.02
- Spec: FR-MTH-113
- Files: src/PowerSharp/Equations/Latex/LatexEnvironmentMapper.cs
- Done when: Matrix, array, cases, alignment and gathering environments map to matrices, delimiters and equation arrays with column alignment and alignment points.
- Tests: tests/PowerSharp.Tests/Equations/Latex/LatexEnvironmentTests.cs.

#### T19.06.05 — Fonts, text, spacing, colour and Unicode input

- Status: done
- Estimate: S
- Depends on: T19.06.02, T11.28.01
- Spec: FR-MTH-115, FR-MTH-116, FR-MTH-117, FR-MTH-120, FR-MTH-121
- Files: src/PowerSharp/Equations/Latex/LatexRunMapper.cs
- Done when: Font commands set style and script, text commands make normal-text runs, spacing commands map to Unicode spaces (`\!` dropped with a warning), colours set solid fills, and Unicode characters pass through.
- Tests: tests/PowerSharp.Tests/Equations/Latex/LatexRunTests.cs.

#### T19.06.06 — Errors, suggestions and macro rejection

- Status: done
- Estimate: S
- Depends on: T19.06.01
- Spec: FR-MTH-112, FR-MTH-231
- Files: src/PowerSharp/Equations/Latex/LatexDiagnostics.cs
- Done when: Unknown commands raise errors with positions and up to three suggestions within edit distance 2 (or become text with the option), and macro definitions are rejected.
- Tests: tests/PowerSharp.Tests/Equations/Latex/LatexErrorTests.cs.

### S19.07 — LaTeX output and agent text

- Status: todo
- Milestone: M4
- Priority: P1
- Depends on: S19.06
- Spec: FR-MTH-011, FR-MTH-122..124
- Story: As an AI agent, I want every equation shown as canonical LaTeX, so that I can read, compare and rewrite equations in the notation I know.
- Acceptance criteria:
  1. `ToLatex` follows chapter 19 §6.4 and is idempotent.
  2. Parsing the output gives back the same structure, and lossy constructs are reported.
  3. Agent text of math items uses the LaTeX form.

#### T19.07.01 — Canonical LaTeX writer

- Status: done
- Estimate: M
- Depends on: none
- Spec: FR-MTH-122
- Files: src/PowerSharp/Equations/Latex/LatexWriter.cs
- Done when: Every structure serializes by the rules of chapter 19 §6.4 with braces, spacing and delimiter conventions, deterministically.
- Tests: tests/PowerSharp.Tests/Equations/Latex/LatexWriterTests.cs compares goldens per structure.

#### T19.07.02 — Letters and symbols

- Status: done
- Estimate: S
- Depends on: T19.07.01
- Spec: FR-MTH-122, FR-MTH-053
- Files: src/PowerSharp/Equations/Latex/LatexRunWriter.cs
- Done when: Mathematical alphanumeric characters become base letters inside font commands, upright and normal-text runs use `\mathrm` and `\text` with escapes, and symbol characters use their commands unless `UseUnicodeSymbols`.
- Tests: tests/PowerSharp.Tests/Equations/Latex/LatexRunWriterTests.cs uses PowerPoint-authored runs.

#### T19.07.03 — Conversion report

- Status: done
- Estimate: S
- Depends on: T19.07.01
- Spec: FR-MTH-124
- Files: src/PowerSharp/Equations/ConversionReport.cs
- Done when: Lossy constructs (partial borders, skewed fractions, distribution flags, dropped style switches) are listed with refs and PS1909.
- Tests: tests/PowerSharp.Tests/Equations/ConversionReportTests.cs.

#### T19.07.04 — Round-trip properties and agent text

- Status: done
- Estimate: M
- Depends on: T19.07.02
- Spec: FR-MTH-011, FR-MTH-123
- Files: tests/PowerSharp.Tests/Equations/Latex/LatexRoundTripTests.cs, src/PowerSharp/Equations/MathAgentText.cs
- Done when: Generated formulas satisfy `ParseLatex(ToLatex(x)) == x` and idempotence, and `MathItem.AgentLength` and agent text use `$…$` and `$$…$$` instead of U+FFFC.
- Tests: tests/PowerSharp.Tests/Equations/Latex/LatexRoundTripTests.cs runs 5,000 generated formulas with a fixed seed; tests/PowerSharp.Tests/Equations/MathAgentTextTests.cs.

### S19.08 — Symbol, class and accent tables

- Status: todo
- Milestone: M4
- Priority: P1
- Depends on: S12.07
- Spec: FR-MTH-111, FR-MTH-183, FR-MTH-187
- Story: As a converter and layout implementer, I want authoritative tables for LaTeX symbols, math atom classes and accent forms, so that conversions and spacing are consistent.
- Acceptance criteria:
  1. At least 600 LaTeX commands map to Unicode from W3C and Unicode data.
  2. Atom classes come from `MathClass.txt`; accent and delimiter forms are mapped.

#### T19.08.01 — LaTeX symbol table

- Status: done
- Estimate: M
- Depends on: none
- Spec: FR-MTH-111
- Files: tools/MathTablesGen/MathTablesGen.cs, src/PowerSharp/Equations/Latex/Symbols.json, src/PowerSharp/Equations/Latex/LatexSymbols.g.cs
- Done when: A team-authored table built from the W3C entity definitions and UTR #25 maps at least 600 commands (Greek, relations, operators, arrows, large operators, delimiters, miscellaneous, `amssymb`) to code points and is compiled at build time.
- Tests: tests/PowerSharp.Tests/Equations/Latex/LatexSymbolTests.cs checks counts, uniqueness and sample mappings.

#### T19.08.02 — Math class table

- Status: done
- Estimate: S
- Depends on: none
- Spec: FR-MTH-183
- Files: tools/MathTablesGen/MathClassGen.cs, src/PowerSharp/Equations/MathClass.g.cs
- Done when: `MathClass.txt` (pinned with the UCD) generates the atom-class lookup of chapter 19 §6.6.2.
- Tests: tests/PowerSharp.Tests/Equations/MathClassTests.cs.

#### T19.08.03 — Accent and delimiter forms

- Status: done
- Estimate: S
- Depends on: none
- Spec: FR-MTH-187
- Files: src/PowerSharp/Equations/AccentForms.cs
- Done when: Combining accents map to their spacing forms and stretchiness for layout and MathML, and delimiter characters map to their LaTeX names.
- Tests: tests/PowerSharp.Tests/Equations/AccentFormTests.cs.

### S19.09 — MathML output

- Status: todo
- Milestone: M4
- Priority: P1
- Depends on: S19.01, S19.08
- Spec: FR-MTH-140..143, TR-MTH-005
- Story: As a web or PDF exporter, I want MathML Core for every equation with a LaTeX annotation, so that HTML shows real math and tagged PDF carries accessible formulas.
- Acceptance criteria:
  1. Core output follows chapter 19 §6.5.1–§6.5.2 and passes conformance checks.
  2. The full profile and the LaTeX annotation work on request.

#### T19.09.01 — Structure mapping

- Status: done
- Estimate: M
- Depends on: none
- Spec: FR-MTH-140, FR-MTH-143
- Files: src/PowerSharp/Equations/MathML/MathMLWriter.cs
- Done when: Every structure maps per chapter 19 §6.5.1 in the MathML namespace with `display` from the item kind, deterministically.
- Tests: tests/PowerSharp.Tests/Equations/MathML/MathMLStructureTests.cs.

#### T19.09.02 — Token classification

- Status: done
- Estimate: S
- Depends on: T19.09.01
- Spec: FR-MTH-140
- Files: src/PowerSharp/Equations/MathML/MathMLTokens.cs
- Done when: Runs split into `mn`, `mi`, `mo`, `mtext` and `mspace` per chapter 19 §6.5.2 with styled letters as alphanumeric characters.
- Tests: tests/PowerSharp.Tests/Equations/MathML/MathMLTokenTests.cs.

#### T19.09.03 — Full profile and annotation

- Status: done
- Estimate: S
- Depends on: T19.09.01, T19.07.01
- Spec: FR-MTH-141, FR-MTH-142
- Files: src/PowerSharp/Equations/MathML/MathMLWriter.Full.cs
- Done when: `MathMLProfile.Full` adds `menclose`, `columnalign` and `mpadded` forms, and `IncludeLatexAnnotation` wraps output in `semantics` with the LaTeX.
- Tests: tests/PowerSharp.Tests/Equations/MathML/MathMLProfileTests.cs.

#### T19.09.04 — MathML goldens and validation

- Status: done
- Estimate: S
- Depends on: T19.09.02, T19.09.03
- Spec: TR-MTH-005
- Files: tests/PowerSharp.Tests/Equations/MathML/MathMLGoldenTests.cs, tests/PowerSharp.Tests/Equations/MathML/Goldens/
- Done when: The equation deck's items have golden MathML that validates against the MathML schema and the MathML Core element set.
- Tests: tests/PowerSharp.Tests/Equations/MathML/MathMLGoldenTests.cs.

### S19.10 — MathML and UnicodeMath input

- Status: todo
- Milestone: M6
- Priority: P2
- Depends on: S19.09, S19.11
- Spec: FR-MTH-144, FR-MTH-145, FR-MTH-161, FR-MTH-232
- Story: As an importer of documents and web content, I want MathML and UnicodeMath turned into native equations, so that formulas from other tools become editable.
- Acceptance criteria:
  1. Presentation MathML imports securely with entities, `mfenced` and supported `mstyle` attributes; content MathML is ignored with a warning.
  2. UnicodeMath linear format builds up into OMML.

#### T19.10.01 — Secure MathML parser

- Status: done
- Estimate: M
- Depends on: none
- Spec: FR-MTH-144, FR-MTH-232
- Files: src/PowerSharp/Equations/MathML/MathMLReader.cs, src/PowerSharp/Equations/MathML/MathMLEntities.g.cs
- Done when: MathML parses with DTDs prohibited and named entities resolved from the generated W3C table.
- Tests: tests/PowerSharp.Tests/Equations/MathML/MathMLReaderTests.cs includes a DTD and an external entity attempt.

#### T19.10.02 — MathML to OMML mapping

- Status: done
- Estimate: M
- Depends on: T19.10.01
- Spec: FR-MTH-144
- Files: src/PowerSharp/Equations/MathML/MathMLImporter.cs
- Done when: The inverse of chapter 19 §6.5.1 plus `mfenced` and `mstyle` token attributes builds OMML.
- Tests: tests/PowerSharp.Tests/Equations/MathML/MathMLImportTests.cs round-trips the S19.09 goldens.

#### T19.10.03 — Content MathML handling

- Status: done
- Estimate: S
- Depends on: T19.10.02
- Spec: FR-MTH-145
- Files: src/PowerSharp/Equations/MathML/MathMLImporter.cs
- Done when: Content MathML elements are ignored with a conversion warning while sibling presentation markup imports.
- Tests: tests/PowerSharp.Tests/Equations/MathML/ContentMathMLTests.cs.

#### T19.10.04 — UnicodeMath import

- Status: done
- Estimate: L
- Depends on: none
- Spec: FR-MTH-161
- Files: src/PowerSharp/Equations/UnicodeMath/UnicodeMathParser.cs
- Done when: UnicodeMath build-up rules for fractions, scripts, n-ary operators, radicals, delimiters, matrices and equation arrays produce OMML for the UTN #28 examples.
- Tests: tests/PowerSharp.Tests/Equations/UnicodeMath/UnicodeMathImportTests.cs uses the UTN #28 examples.

### S19.11 — UnicodeMath output and plain text

- Status: todo
- Milestone: M4
- Priority: P1
- Depends on: S19.01
- Spec: FR-MTH-160, FR-MTH-162, FR-MTH-163, TR-MTH-006
- Story: As a text-extraction user, I want equations as UnicodeMath linear text, so that plain-text output, fallbacks and search show readable math.
- Acceptance criteria:
  1. Every structure writes UnicodeMath per chapter 19 §6.5.3.
  2. Plain-text extraction and accessible text use UnicodeMath or LaTeX as configured.

#### T19.11.01 — UnicodeMath writer

- Status: done
- Estimate: M
- Depends on: none
- Spec: FR-MTH-160
- Files: src/PowerSharp/Equations/UnicodeMath/UnicodeMathWriter.cs
- Done when: Every structure writes its UTN #28 linear form with operand parenthesization rules.
- Tests: tests/PowerSharp.Tests/Equations/UnicodeMath/UnicodeMathWriterTests.cs.

#### T19.11.02 — Plain text and accessible text

- Status: done
- Estimate: S
- Depends on: T19.11.01, T19.07.01
- Spec: FR-MTH-162, FR-MTH-163
- Files: src/PowerSharp/Equations/MathPlainText.cs
- Done when: [11] plain-text extraction uses UnicodeMath by default and LaTeX on request, and export accessible text defaults to LaTeX.
- Tests: tests/PowerSharp.Tests/Equations/MathPlainTextTests.cs.

#### T19.11.03 — UTN #28 examples

- Status: done
- Estimate: S
- Depends on: T19.11.01
- Spec: TR-MTH-006
- Files: tests/PowerSharp.Tests/Equations/UnicodeMath/Utn28ExampleTests.cs
- Done when: The UTN #28 examples built as OMML export to their published linear text.
- Tests: tests/PowerSharp.Tests/Equations/UnicodeMath/Utn28ExampleTests.cs.

### S19.12 — Math layout foundations

- Status: todo
- Milestone: M4
- Priority: P1
- Depends on: S19.01, S12.01, S12.02
- Spec: FR-MTH-180..182, FR-LYT-021, RR-MTH-009
- Story: As a rendering developer, I want math fonts, MATH-table data, style levels and a degraded fallback in one layout foundation, so that every structure lays out from the same parameters.
- Acceptance criteria:
  1. MATH constants, glyph info and variants are available per face and size.
  2. Math fonts resolve through the fallback list, and without any MATH font the degraded constants and synthesized glyphs are used with PS1906.

#### T19.12.01 — MATH data access

- Status: done
- Estimate: M
- Depends on: none
- Spec: FR-MTH-180, FR-LYT-021
- Files: src/PowerSharp.Rendering/Equations/Layout/MathFontData.cs
- Done when: Constants scaled to the current size, italics corrections, top-accent attachments, extended-shape flags, math kerning and vertical and horizontal constructions are exposed per face from the E12 `MATH` reader.
- Tests: tests/PowerSharp.Rendering.Tests/Equations/MathFontDataTests.cs checks values for an openly licensed math font.

#### T19.12.02 — Math font selection

- Status: done
- Estimate: S
- Depends on: T19.12.01
- Spec: FR-MTH-181
- Files: src/PowerSharp.Rendering/Equations/Layout/MathFontSelector.cs
- Done when: The run's typeface is used when it has a `MATH` table, otherwise the first available font of `FontOptions.MathFallbackFonts` (built-in list of chapter 19 §6.7) with PS1905, otherwise the degraded mode.
- Tests: tests/PowerSharp.Rendering.Tests/Equations/MathFontSelectorTests.cs covers each branch with fixture providers.

#### T19.12.03 — Degraded constants and synthesized glyphs

- Status: done
- Estimate: M
- Depends on: T19.12.02
- Spec: FR-MTH-181, RR-MTH-009
- Files: src/PowerSharp.Rendering/Equations/Layout/DegradedMathConstants.cs, src/PowerSharp.Rendering/Equations/Layout/SynthesizedMathGlyphs.cs
- Done when: The constants table of chapter 19 §6.7 derives values from the text font, large operators scale to the display height, and stretchy delimiters, radicals, braces and arrows are synthesized as paths, with PS1906 once per render.
- Tests: tests/PowerSharp.Rendering.Tests/Equations/DegradedMathTests.cs renders an equation with a non-math font and compares display-list snapshots.

#### T19.12.04 — Layout boxes, styles and sizes

- Status: done
- Estimate: S
- Depends on: T19.12.01
- Spec: FR-MTH-182
- Files: src/PowerSharp.Rendering/Equations/Layout/MathLayoutBox.cs, src/PowerSharp.Rendering/Equations/Layout/MathStyleLevel.cs, src/PowerSharp.Rendering/Equations/MathLayoutEngine.cs
- Done when: Layout boxes (width, ascent, descent, italic correction, positioned children) and the style table of chapter 19 §6.6.1 with `argSz` and size scaling exist.
- Tests: tests/PowerSharp.Rendering.Tests/Equations/MathStyleTests.cs.

### S19.13 — Math layout: atoms, runs and placement

- Status: todo
- Milestone: M4
- Priority: P1
- Depends on: S19.12, S19.08, S12.04
- Spec: FR-MTH-183, FR-MTH-184, FR-MTH-188, FR-MTH-189, FR-MTH-193, RR-MTH-007, RR-MTH-008
- Story: As a reader of slides, I want math letters, operators and spacing to look like PowerPoint's and equations placed correctly inline and on their own lines, so that formulas read naturally.
- Acceptance criteria:
  1. Spacing follows the atom-class table and letters use the right alphanumeric forms.
  2. Inline math sits on the text baseline; display math follows its justification.

#### T19.13.01 — Atom classes and spacing

- Status: done
- Estimate: M
- Depends on: T19.12.04
- Spec: FR-MTH-183
- Files: src/PowerSharp.Rendering/Equations/Layout/AtomSpacing.cs
- Done when: Runs and structures get atom classes (with Bin re-classing) and spacing from the table of chapter 19 §6.6.2 in mu.
- Tests: tests/PowerSharp.Rendering.Tests/Equations/AtomSpacingTests.cs covers every table cell and the re-classing rules.

#### T19.13.02 — Letter styles and run shaping

- Status: done
- Estimate: M
- Depends on: T19.12.04
- Spec: FR-MTH-184
- Files: src/PowerSharp.Rendering/Equations/Layout/MathAlphanumerics.cs, src/PowerSharp.Rendering/Equations/Layout/MathRunLayout.cs
- Done when: Style and script map letters to alphanumeric forms (with Letterlike exceptions) under the italic convention, stored alphanumerics render unchanged, and runs are shaped with the math font.
- Tests: tests/PowerSharp.Rendering.Tests/Equations/MathAlphanumericTests.cs covers every style and script combination and the holes.

#### T19.13.03 — Inline and display placement

- Status: done
- Estimate: M
- Depends on: T19.13.01, T12.05.08
- Spec: FR-MTH-188, FR-MTH-189, RR-MTH-007, RR-MTH-008
- Files: src/PowerSharp.Rendering/Equations/MathInlineObjectProvider.cs, src/PowerSharp.Rendering/Equations/Layout/DisplayMathLayout.cs
- Done when: Inline math is an inline object of [12] with its metrics and baseline, and display math occupies its paragraph with `left`, `right`, `center` and `centerGroup` justification.
- Tests: tests/PowerSharp.Rendering.Tests/Equations/MathPlacementTests.cs.

#### T19.13.04 — Math layout cache

- Status: done
- Estimate: S
- Depends on: T19.13.02
- Spec: FR-MTH-193
- Files: src/PowerSharp.Rendering/Equations/MathLayoutCache.cs
- Done when: Layouts are cached per math item version, size and provider version and are deterministic.
- Tests: tests/PowerSharp.Rendering.Tests/Equations/MathLayoutCacheTests.cs.

### S19.14 — Math layout: fractions, radicals, scripts and operators

- Status: todo
- Milestone: M4
- Priority: P1
- Depends on: S19.13
- Spec: FR-MTH-180, FR-MTH-185, FR-MTH-186
- Story: As a reader, I want fractions, roots, scripts, limits and large operators placed with the math font's own parameters, so that equations look typeset.
- Acceptance criteria:
  1. Each structure follows the algorithm and constants of chapter 19 §6.6.4.
  2. Italic correction and math kerning apply to scripts.

#### T19.14.01 — Fractions

- Status: done
- Estimate: M
- Depends on: none
- Spec: FR-MTH-180
- Files: src/PowerSharp.Rendering/Equations/Layout/FractionLayout.cs
- Done when: Bar, no-bar, skewed and linear fractions lay out with their constants in display and text styles.
- Tests: tests/PowerSharp.Rendering.Tests/Equations/FractionLayoutTests.cs asserts box metrics against computed expectations.

#### T19.14.02 — Radicals

- Status: done
- Estimate: M
- Depends on: none
- Spec: FR-MTH-180, FR-MTH-185
- Files: src/PowerSharp.Rendering/Equations/Layout/RadicalLayout.cs
- Done when: Radical signs stretch to the radicand, the overbar and extra ascender apply, and degrees are kerned and raised per the constants.
- Tests: tests/PowerSharp.Rendering.Tests/Equations/RadicalLayoutTests.cs.

#### T19.14.03 — Scripts and pre-scripts

- Status: done
- Estimate: M
- Depends on: none
- Spec: FR-MTH-180, FR-MTH-186
- Files: src/PowerSharp.Rendering/Equations/Layout/ScriptLayout.cs
- Done when: Subscripts, superscripts, both and pre-scripts follow the shift, gap and drop constants with italic correction, math kerning, align-scripts and space after scripts.
- Tests: tests/PowerSharp.Rendering.Tests/Equations/ScriptLayoutTests.cs.

#### T19.14.04 — N-ary operators and limits

- Status: done
- Estimate: M
- Depends on: T19.14.03
- Spec: FR-MTH-180
- Files: src/PowerSharp.Rendering/Equations/Layout/NaryLayout.cs, src/PowerSharp.Rendering/Equations/Layout/LimitLayout.cs
- Done when: Large operators take display sizes or grow to the body, limits sit under and over or as scripts, hidden limits are omitted, and lower and upper limit structures use the limit constants.
- Tests: tests/PowerSharp.Rendering.Tests/Equations/NaryLayoutTests.cs.

### S19.15 — Math layout: stretching, delimiters, accents and bars

- Status: todo
- Milestone: M4
- Priority: P1
- Depends on: S19.13
- Spec: FR-MTH-180, FR-MTH-185, FR-MTH-187
- Story: As a reader, I want brackets, braces, arrows and accents sized to their contents, so that tall and wide expressions look right.
- Acceptance criteria:
  1. Stretching uses variants then assemblies per chapter 19 §6.6.6.
  2. Delimiters, accents, bars and group characters follow their constants.

#### T19.15.01 — Stretchy constructions

- Status: done
- Estimate: M
- Depends on: none
- Spec: FR-MTH-185
- Files: src/PowerSharp.Rendering/Equations/Layout/StretchyGlyphs.cs
- Done when: Vertical and horizontal targets pick variants or build assemblies with connector overlap, falling back to the largest variant or synthesized shapes.
- Tests: tests/PowerSharp.Rendering.Tests/Equations/StretchyGlyphTests.cs.

#### T19.15.02 — Delimiters

- Status: done
- Estimate: S
- Depends on: T19.15.01
- Spec: FR-MTH-180, FR-MTH-185
- Files: src/PowerSharp.Rendering/Equations/Layout/DelimiterLayout.cs
- Done when: Begin, separator and end characters stretch for `centered` and `match` shapes, respect grow and the minimum height, and empty characters draw nothing.
- Tests: tests/PowerSharp.Rendering.Tests/Equations/DelimiterLayoutTests.cs.

#### T19.15.03 — Accents

- Status: done
- Estimate: M
- Depends on: T19.15.01, T19.08.03
- Spec: FR-MTH-187
- Files: src/PowerSharp.Rendering/Equations/Layout/AccentLayout.cs
- Done when: Accents attach at top-accent points, rise above tall bases, use flattened forms and stretch when wide.
- Tests: tests/PowerSharp.Rendering.Tests/Equations/AccentLayoutTests.cs.

#### T19.15.04 — Bars and group characters

- Status: done
- Estimate: S
- Depends on: T19.15.01
- Spec: FR-MTH-180
- Files: src/PowerSharp.Rendering/Equations/Layout/BarLayout.cs, src/PowerSharp.Rendering/Equations/Layout/GroupCharacterLayout.cs
- Done when: Over and under bars use their rule constants, and group characters stretch horizontally with position and vertical justification.
- Tests: tests/PowerSharp.Rendering.Tests/Equations/BarGroupLayoutTests.cs.

### S19.16 — Math layout: tables, boxes and breaking

- Status: todo
- Milestone: M4
- Priority: P1
- Depends on: S19.13
- Spec: FR-MTH-190..192, RR-MTH-005, RR-MTH-006
- Story: As a reader, I want matrices, aligned equations, boxes, phantoms and long equations laid out cleanly, so that multi-line math is legible.
- Acceptance criteria:
  1. Matrices and equation arrays follow the spacing and alignment rules of chapter 19 §6.6.5.
  2. Boxes, phantoms and border boxes behave as specified; long display equations break when enabled.

#### T19.16.01 — Matrices

- Status: done
- Estimate: M
- Depends on: none
- Spec: FR-MTH-191
- Files: src/PowerSharp.Rendering/Equations/Layout/MatrixLayout.cs
- Done when: Row-spacing and column-gap rules, minimum column widths, column alignment and base justification apply, and empty cells render nothing.
- Tests: tests/PowerSharp.Rendering.Tests/Equations/MatrixLayoutTests.cs.

#### T19.16.02 — Equation arrays

- Status: done
- Estimate: M
- Depends on: T19.16.01
- Spec: FR-MTH-191
- Files: src/PowerSharp.Rendering/Equations/Layout/EquationArrayLayout.cs
- Done when: Rows align at their alignment points with the row-spacing rule and base justification.
- Tests: tests/PowerSharp.Rendering.Tests/Equations/EquationArrayLayoutTests.cs.

#### T19.16.03 — Boxes, phantoms and border boxes

- Status: done
- Estimate: S
- Depends on: none
- Spec: FR-MTH-192, RR-MTH-005, RR-MTH-006
- Files: src/PowerSharp.Rendering/Equations/Layout/BoxLayout.cs
- Done when: Boxes affect only spacing and breaking, phantoms keep or zero their metrics without drawing when hidden, and border boxes draw sides and strikes with padding.
- Tests: tests/PowerSharp.Rendering.Tests/Equations/BoxLayoutTests.cs.

#### T19.16.04 — Display math line breaking

- Status: done
- Estimate: M
- Depends on: T19.16.02
- Spec: FR-MTH-190
- Files: src/PowerSharp.Rendering/Equations/Layout/MathLineBreaker.cs
- Done when: Display equations wider than the available width break before top-level Bin and Rel atoms, honour no-break boxes and manual breaks with align-at, and indent continuation lines.
- Tests: tests/PowerSharp.Rendering.Tests/Equations/MathLineBreakerTests.cs.

### S19.17 — Math rendering contribution

- Status: todo
- Milestone: M4
- Priority: P1
- Depends on: S19.14, S19.15, S19.16, S24.03, S03.07
- Spec: FR-MTH-210, FR-MTH-211, RR-MTH-001..006, RR-MTH-010, TR-MTH-007
- Story: As an exporter developer, I want math emitted into the display list with structure tags, so that every backend draws equations identically and PDF/UA sees formulas.
- Acceptance criteria:
  1. Glyph runs, rules and paths come from the layout with the run formatting.
  2. Each math item is a `Formula` structure with accessible text.

#### T19.17.01 — Display-list emission

- Status: done
- Estimate: M
- Depends on: none
- Spec: FR-MTH-210, RR-MTH-001..006
- Files: src/PowerSharp.Rendering/Equations/MathSceneBuilder.cs
- Done when: Layout boxes become glyph runs in the math font, filled rectangles for rules and filled paths for synthesized shapes, with fills, outlines and effects from the effective run and control formatting.
- Tests: tests/PowerSharp.Rendering.Tests/Equations/MathSceneBuilderTests.cs.

#### T19.17.02 — Formula structure tags

- Status: done
- Estimate: S
- Depends on: T19.17.01, T19.11.02
- Spec: FR-MTH-211, RR-MTH-010
- Files: src/PowerSharp.Rendering/Equations/MathStructureTags.cs
- Done when: Each item is wrapped in a `Formula` tag with its accessible text and a MathML payload exposed to [27].
- Tests: tests/PowerSharp.Rendering.Tests/Equations/MathStructureTagTests.cs.

#### T19.17.03 — Display-list snapshots per structure

- Status: done
- Estimate: M
- Depends on: T19.17.01
- Spec: TR-MTH-007
- Files: tests/PowerSharp.Rendering.Tests/Equations/MathSnapshotTests.cs, tests/PowerSharp.Rendering.Tests/Equations/Snapshots/
- Done when: Every structure in display and text style has snapshots with three openly licensed math fonts and in degraded mode.
- Tests: tests/PowerSharp.Rendering.Tests/Equations/MathSnapshotTests.cs.

### S19.18 — AI surface: math fields, refs and operations

- Status: todo
- Milestone: M4
- Priority: P0
- Depends on: S38.01, T38.02.05, T38.02.08, S38.03, S19.05, S19.07
- Spec: FR-MTH-077, FR-MTH-400..406, TR-MTH-010
- Story: As an AI agent, I want to read equations as LaTeX, address them, and insert, replace, format, convert or delete them by operations, so that I can work with math the same way I work with text.
- Acceptance criteria:
  1. DeckView shows math fields at each detail level and `math:` refs resolve.
  2. Every math operation of chapter 19 §12.3 validates and applies through the shared engine with its error codes.

#### T19.18.01 — DeckView math fields

- Status: done
- Estimate: S
- Depends on: none
- Spec: FR-MTH-400
- Files: src/PowerSharp/Agent/DeckView/MathViewBuilder.cs
- Done when: `Content` lists math with ref, range, LaTeX and display flag; `Style` adds font, size, colour and justification; `Full` adds structure counts; `Layout` metrics come from the rendering package when present.
- Tests: tests/PowerSharp.Tests/Agent/DeckView/MathViewTests.cs.

#### T19.18.02 — The math ref step

- Status: done
- Estimate: S
- Depends on: none
- Spec: FR-MTH-401
- Files: src/PowerSharp/Agent/Refs/CoreStepResolvers.cs
- Done when: `math:k` resolves to the paragraph's k-th math item and round-trips through `ElementRef`.
- Tests: tests/PowerSharp.Tests/Agent/MathRefTests.cs.

#### T19.18.03 — insertMath

- Status: done
- Estimate: M
- Depends on: T19.18.02
- Spec: FR-MTH-402
- Files: src/PowerSharp/Agent/Operations/Math/InsertMathOperation.cs
- Done when: `insertMath` accepts LaTeX, MathML (when S19.10 is done), UnicodeMath (P2) or validated OMML, inline or display, with justification, font, size and colour.
- Tests: tests/PowerSharp.Tests/Agent/Operations/Math/InsertMathOperationTests.cs.

#### T19.18.04 — setMath, deleteMath and setMathFormat

- Status: done
- Estimate: S
- Depends on: T19.18.03
- Spec: FR-MTH-403, FR-MTH-404
- Files: src/PowerSharp/Agent/Operations/Math/MathEditOperations.cs
- Done when: Items are replaced with the `expectLatex` guard, deleted, and formatted across targets.
- Tests: tests/PowerSharp.Tests/Agent/Operations/Math/MathEditOperationTests.cs.

#### T19.18.05 — convertLatexText and convertMathToText

- Status: done
- Estimate: M
- Depends on: T19.18.03
- Spec: FR-MTH-077, FR-MTH-405
- Files: src/PowerSharp/Equations/LatexTextConverter.cs, src/PowerSharp/Agent/Operations/Math/MathConversionOperations.cs
- Done when: `$…$` and `$$…$$` spans that parse become math items (others reported), and math items convert to linear text in the math formatting.
- Tests: tests/PowerSharp.Tests/Agent/Operations/Math/MathConversionOperationTests.cs.

#### T19.18.06 — Math error catalogue and operation tests

- Status: done
- Estimate: S
- Depends on: T19.18.04, T19.18.05
- Spec: FR-MTH-406, TR-MTH-010
- Files: src/PowerSharp/Agent/Errors/MathOperationErrors.cs, docs/agents/codes/PSA19xx.md, tests/PowerSharp.Tests/Agent/Operations/Math/MathOperationMatrixTests.cs
- Done when: PSA1901–PSA1907 exist with hints and catalogue entries, and every operation has valid, error, dry-run and rollback tests.
- Tests: tests/PowerSharp.Tests/Agent/Operations/Math/MathOperationMatrixTests.cs.

### S19.19 — Math lint rules

- Status: todo
- Milestone: M4
- Priority: P1
- Depends on: S38.04
- Spec: FR-MTH-407, TR-MTH-010
- Story: As an AI agent, I want findings for equations without math fonts, equation pictures and unconverted LaTeX, with fixes, so that decks use native, accessible math.
- Acceptance criteria:
  1. PSL1901–PSL1905 report as chapter 19 §12.4 says.
  2. Suggested operations clear their findings.

#### T19.19.01 — Core math rules

- Status: done
- Estimate: S
- Depends on: T19.18.04, T19.18.05
- Spec: FR-MTH-407
- Files: src/PowerSharp/Agent/Lint/Math/CoreMathRules.cs
- Done when: PSL1902 (non-math typeface), PSL1903 (picture whose alt text or name parses as LaTeX) and PSL1905 (unconverted LaTeX spans) run in the core with suggested operations.
- Tests: tests/PowerSharp.Tests/Agent/Lint/Math/CoreMathRuleTests.cs.

#### T19.19.02 — Rendering math rules

- Status: done
- Estimate: S
- Depends on: T19.18.04
- Spec: FR-MTH-407
- Files: src/PowerSharp.Rendering/Agent/Lint/MathLayoutRules.cs
- Done when: PSL1901 (degraded layout) and PSL1904 (equation wider than its area) use the layout engine and suggest `setMathFormat`.
- Tests: tests/PowerSharp.Rendering.Tests/Agent/Lint/MathLayoutRuleTests.cs.

#### T19.19.03 — Math lint fixtures

- Status: todo
- Estimate: S
- Depends on: T19.19.01, T19.19.02
- Spec: TR-MTH-010
- Files: tests/PowerSharp.Tests/Agent/Lint/Math/Fixtures/, tests/PowerSharp.Tests/Agent/Lint/Math/MathLintFixtureTests.cs
- Done when: Each rule has positive and negative fixtures and verified fixes.
- Tests: tests/PowerSharp.Tests/Agent/Lint/Math/MathLintFixtureTests.cs.

### S19.20 — Round-trip and conformance tests

- Status: todo
- Milestone: M4
- Priority: P0
- Depends on: S19.04, S19.07, S36.03, S36.05
- Spec: TR-MTH-002, TR-MTH-003, TR-MTH-004
- Story: As a maintainer, I want an equation deck, the corpus and a LaTeX corpus in CI, so that math regressions are caught at once.
- Acceptance criteria:
  1. The equation deck and corpus math round-trip with zero semantic differences and validate.
  2. At least 1,000 LaTeX formulas have golden OMML.

#### T19.20.01 — Equation deck

- Status: todo
- Estimate: M
- Depends on: none
- Spec: TR-MTH-002
- Files: corpus/reference/math/equation-deck.pptx, docs/research/math/equation-deck.md
- Done when: A team-authored deck in PowerPoint covers every structure, property, inline and display math, tables and notes with math.
- Tests: Used by T19.20.02 and the visual tests.

#### T19.20.02 — Math round-trip suite

- Status: todo
- Estimate: S
- Depends on: T19.20.01
- Spec: TR-MTH-002
- Files: tests/PowerSharp.Conformance/Math/MathRoundTripTests.cs, corpus/manifest/math.json
- Done when: The equation deck and every corpus file with math round-trip with zero semantic XML differences outside documented normalizations.
- Tests: tests/PowerSharp.Conformance/Math/MathRoundTripTests.cs.

#### T19.20.03 — Math schema validation

- Status: todo
- Estimate: S
- Depends on: T19.20.02
- Spec: TR-MTH-003
- Files: tests/PowerSharp.Conformance/Math/MathSchemaTests.cs
- Done when: Written math from the suite and from builder output validates against the math schema.
- Tests: tests/PowerSharp.Conformance/Math/MathSchemaTests.cs.

#### T19.20.04 — LaTeX corpus

- Status: done
- Estimate: M
- Depends on: none
- Spec: TR-MTH-004
- Files: tests/PowerSharp.Tests/Equations/Latex/Corpus/formulas.tsv, tests/PowerSharp.Tests/Equations/Latex/LatexCorpusTests.cs
- Done when: At least 1,000 team-written formulas across all supported constructs have golden OMML.
- Tests: tests/PowerSharp.Tests/Equations/Latex/LatexCorpusTests.cs.

#### T19.20.05 — Bold and italic of LaTeX text

- Status: done
- Estimate: S
- Depends on: T19.20.04
- Spec: FR-MTH-116
- Files: src/PowerSharp/Equations/Latex/LatexStructureMapper.cs
- Done when: `\textbf` and `\textit` keep bold and italic in a saved file: `CT_RPR` excludes `m:sty` beside `m:nor`, so they are written as `b` and `i` of the `a:rPr` of the run, read back by the importer, the LaTeX writer and the layout, and section 6.3 says so.
- Tests: tests/PowerSharp.Tests/Equations/Latex/LatexCorpusTests.cs has them in the round trip through a file.

### S19.21 — Visual tests and calibration

- Status: todo
- Milestone: M4
- Priority: P1
- Depends on: S19.17, S19.04, S36.04
- Spec: TR-MTH-008, TR-MTH-012, FR-MTH-183, FR-MTH-184, FR-MTH-212
- Story: As a maintainer, I want equations compared with PowerPoint renders and spacing calibrated, so that PowerSharp equations look like PowerPoint's.
- Acceptance criteria:
  1. Equation crops reach SSIM ≥ 0.95 against PowerPoint references.
  2. Spacing and letter-style conventions are measured and recorded.

#### T19.21.01 — Reference renders and visual suite

- Status: todo
- Estimate: M
- Depends on: none
- Spec: TR-MTH-008
- Files: tests/PowerSharp.Rendering.Tests/Visual/Math/MathVisualTests.cs, corpus/reference/math/renders/
- Done when: The equation deck has PowerPoint reference renders (D-010) and per-equation crops pass SSIM ≥ 0.95.
- Tests: tests/PowerSharp.Rendering.Tests/Visual/Math/MathVisualTests.cs.

#### T19.21.02 — Spacing and letter-style calibration

- Status: todo
- Estimate: M
- Depends on: T19.21.01
- Spec: FR-MTH-183, FR-MTH-184
- Files: docs/research/math/calibration.md, src/PowerSharp.Rendering/Equations/Layout/MathCalibration.json, docs/spec/19-math.md
- Done when: Inter-atom spacing and the upper-case Greek convention are measured on the reference renders, recorded, applied, and open questions 4 and 5 are closed.
- Tests: tests/PowerSharp.Rendering.Tests/Visual/Math/MathCalibrationTests.cs.

#### T19.21.03 — Fallback picture verification

- Status: todo
- Estimate: S
- Depends on: T19.20.01
- Spec: FR-MTH-212
- Files: tests/PowerSharp.Rendering.Tests/Visual/Math/MathFallbackVisualTests.cs
- Done when: Fallback pictures written by PowerSharp match the normal rendering, and a deck with PowerSharp fallbacks shows them in a reader that ignores `a14`.
- Tests: tests/PowerSharp.Rendering.Tests/Visual/Math/MathFallbackVisualTests.cs.

#### T19.21.04 — Tagged PDF formulas

- Status: todo
- Estimate: S
- Depends on: T19.20.01, S27.01
- Spec: TR-MTH-012
- Files: tests/PowerSharp.Conformance/Math/MathPdfUaTests.cs
- Done when: Tagged PDF of the equation deck passes PDF/UA formula checks with veraPDF.
- Tests: tests/PowerSharp.Conformance/Math/MathPdfUaTests.cs.

### S19.22 — Limits, security and fuzzing

- Status: todo
- Milestone: M4
- Priority: P0
- Depends on: S05.02, S36.06, S19.02, S19.06
- Spec: FR-MTH-230, FR-MTH-231, FR-MTH-233, TR-MTH-009
- Story: As a server operator, I want hostile equations and formulas to fail safely within limits, so that untrusted input cannot exhaust the service.
- Acceptance criteria:
  1. The limits of chapter 19 §8.2 are registered and enforced.
  2. The OMML reader and LaTeX parser survive their fuzzing campaigns.

#### T19.22.01 — Math limits

- Status: done
- Estimate: S
- Depends on: none
- Spec: FR-MTH-230
- Files: src/PowerSharp/Equations/MathLimits.cs
- Done when: The six limits are registered with S05.02 and enforced by the reader, builder, converters and layout; content beyond them is preserved with PS1904.
- Tests: tests/PowerSharp.Tests/Equations/MathLimitTests.cs exceeds each limit.

#### T19.22.02 — OMML fuzzing

- Status: done
- Estimate: M
- Depends on: T19.22.01
- Spec: FR-MTH-233, TR-MTH-009
- Files: fuzz/Math/OmmlFuzzTarget.cs, fuzz/Math/seeds/
- Done when: A target feeds mutated `a14:m` content through the reader and writer and has run one CPU-hour clean.
- Tests: Fuzz run report attached to the PR.

#### T19.22.03 — LaTeX fuzzing

- Status: done
- Estimate: S
- Depends on: T19.22.01
- Spec: FR-MTH-231, FR-MTH-233, TR-MTH-009
- Files: fuzz/PowerSharp.Fuzz/Targets/LatexTarget.cs
- Done when: A target feeds mutated formulas through the parser and writer, checks linear time, and has run one CPU-hour clean.
- Tests: Fuzz run report attached to the PR.

### S19.23 — Performance

- Status: todo
- Milestone: M4
- Priority: P2
- Depends on: S19.13, S19.07, S19.04
- Spec: NFR-MTH-001..006, TR-MTH-011
- Story: As a server developer, I want math parsing, layout and I/O fast and compact, so that equation-heavy decks convert quickly.
- Acceptance criteria:
  1. Benchmarks cover every budget of chapter 19 §9 and meet them.

#### T19.23.01 — Parser and converter benchmarks

- Status: done
- Estimate: S
- Depends on: none
- Spec: NFR-MTH-001, NFR-MTH-004, TR-MTH-011
- Files: benchmarks/PowerSharp.Benchmarks/Math/MathConversionBenchmarks.cs
- Done when: LaTeX parsing and LaTeX and MathML output are benchmarked.
- Tests: Nightly benchmark report within budget.

#### T19.23.02 — Layout benchmarks

- Status: done
- Estimate: S
- Depends on: none
- Spec: NFR-MTH-002, TR-MTH-011
- Files: benchmarks/PowerSharp.Benchmarks/Math/MathLayoutBenchmarks.cs
- Done when: Typical equation layout is benchmarked.
- Tests: Nightly benchmark report within budget.

#### T19.23.03 — I/O, memory and fallback benchmarks

- Status: done
- Estimate: S
- Depends on: none
- Spec: NFR-MTH-003, NFR-MTH-005, NFR-MTH-006, TR-MTH-011
- Files: benchmarks/PowerSharp.Benchmarks/Math/MathIoBenchmarks.cs
- Done when: OMML reading and writing, node sizes and fallback picture rendering are benchmarked.
- Tests: Nightly benchmark report within budget.

#### T19.23.04 — Smaller math nodes

- Status: done
- Estimate: M
- Depends on: T19.23.03
- Spec: NFR-MTH-005
- Files: src/PowerSharp/Equations
- Done when: A math run keeps its drawing properties only when they differ from the declared math font, and a node stays within 120 bytes on average (measured on 2026-12-23: 320 to 331 bytes), or the budget is corrected with the reason.
- Tests: The benchmark of T19.23.03 reports the size.

#### T19.23.05 — Read equations within the budget

- Status: todo
- Estimate: M
- Depends on: T19.23.03
- Spec: NFR-MTH-003
- Files: src/PowerSharp/Equations
- Done when: 1,000 equations are read in 50 ms (measured on 2026-12-23 under load: 169 ms with 131 KB allocated for each equation) with the same model.
- Tests: The benchmark of T19.23.03 reports the time; a test holds the allocation.

#### T19.23.06 — LaTeX, MathML and layout within their budgets

- Status: done
- Estimate: M
- Depends on: T19.23.01, T19.23.02
- Spec: NFR-MTH-001, NFR-MTH-002, NFR-MTH-004
- Files: src/PowerSharp/Equations, src/PowerSharp.Rendering/Equations
- Done when: Measured first on an idle computer, then brought within the budgets: short LaTeX 0.05 ms (0.09 to 0.16 under load), layout of 50 atoms 0.5 ms (1.4), MathML 0.05 ms (0.09).
- Tests: The benchmarks of T19.23.01 and T19.23.02 report the times.

### S19.24 — Documentation and samples

- Status: todo
- Milestone: M4
- Priority: P1
- Depends on: S19.05, S19.07
- Spec: FR-MTH-090, FR-MTH-110, FR-MTH-406
- Story: As a new user, I want guides and samples for building, converting and inserting equations, so that adding math to decks is straightforward.
- Acceptance criteria:
  1. Guides cover the model, builder, LaTeX, MathML and fallback behaviour.
  2. Samples run in CI, and every math code has a catalogue entry.

#### T19.24.01 — Math guide

- Status: done
- Estimate: S
- Depends on: none
- Spec: FR-MTH-090, FR-MTH-110
- Files: docs/guides/math.md
- Done when: The guide explains the model, the builder, LaTeX and MathML conversion, fallbacks and fonts, with runnable snippets.
- Tests: Docs build compiles the snippets.

#### T19.24.02 — Math samples

- Status: done
- Estimate: S
- Depends on: none
- Spec: FR-MTH-090, FR-MTH-110
- Files: samples/Math/EquationsFromLatex/Program.cs, samples/Math/BuilderApi/Program.cs
- Done when: Two samples produce decks with editable equations that validate.
- Tests: CI runs both samples.

#### T19.24.03 — Math code catalogue

- Status: done
- Estimate: S
- Depends on: none
- Spec: FR-MTH-406
- Files: eng/diagnostics/registry.json, docs/reference/codes.md
- Done when: Every PS19xx diagnostic and PSL19xx lint code has a catalogue entry with remediation text (PSA19xx entries come from T19.18.06).
- Tests: The FR-AIX-091 catalogue check passes for the PS19, PSA19 and PSL19 ranges.

