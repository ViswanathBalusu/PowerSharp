# E30 — HTML, HTML5, Markdown, XAML, GIF and frame player

- Status: todo
- Milestones: M6
- Priority: P1
- Spec: [30-web-exports.md](../spec/30-web-exports.md)
- Depends on: E11, E12, E15, E19, E20, E24, E25, E27, E28, E29, E38
- Goal: Decks export to accessible, safe and deterministic static HTML, animated HTML5 with a self-contained player, Markdown in all 24 flavors plus an LLM-friendly profile, WPF XAML, animated GIF and rendered frame sequences, all through typed APIs, a safe templating pipeline and the shared `exportPresentation` request.

## Scope

The `PowerSharp.Export.Web` package (HTML, text-to-HTML, HTML5, templating pipeline, Markdown, XAML, GIF), the rendered-frame layer in `PowerSharp.Rendering.Animation` on top of the chapter 20 timeline engine, the HTML5 player script and stylesheet, and the web request parameters, read-only requests and preflight rules. Slide SVG and EMF come from E29, the XPS markup writer from E28, shared export types and the request envelope from E27, timeline evaluation and transition composition from E20, captions and media from E15, MathML and LaTeX from E19, and raster encoders from E25.

## Exit criteria

1. HTML exports of the corpus validate with the Nu Html Checker and show zero automated accessibility violations on the accessibility fixtures (TR-WEB-003, TR-WEB-004).
2. HTML5 animation states and transitions match the timeline engine and `TransitionComposer` within RR-WEB-002 and RR-WEB-003 in three browsers.
3. Markdown goldens pass for every flavor; LLM-profile output is prefix-stable under the property test.
4. GIF and frame exports meet RR-WEB-004 and RR-WEB-005; the security corpus produces no script execution or CSP violation.
5. TR-WEB-015 exit conditions hold.

## Stories

### S30.01 — Web output infrastructure

- Status: todo
- Milestone: M6
- Priority: P1
- Depends on: S27.02, S01.08
- Spec: IR-WEB-001..005, FR-WEB-001..015
- Story: As an exporter implementer, I want shared escaping, URL filtering, resource naming and output handling for every web format, so that no web exporter can emit unsafe or nondeterministic output.
- Acceptance criteria:
  1. Every escaping context of spec §6.4 has unit tests including hostile inputs.
  2. Forbidden URL schemes never reach output; resource paths are deterministic and validated.

#### T30.01.01 — Project skeleton and options validation

- Status: done
- Estimate: S
- Depends on: T01.01.01
- Spec: IR-WEB-001..004
- Files: src/PowerSharp.Export.Web/PowerSharp.Export.Web.csproj, src/PowerSharp.Export.Web/WebOptionsValidation.cs
- Done when: The project exists with internal writer types; shared validation helpers enforce the ranges of IR-WEB-002 with property names; only the four extension-point interfaces are public.
- Tests: tests/PowerSharp.Export.Web.Tests/WebOptionsValidationTests.cs (each range, path and format-string rule).

#### T30.01.02 — Context-aware escaper

- Status: done
- Estimate: M
- Depends on: T30.01.01
- Spec: FR-WEB-004, FR-WEB-009
- Files: src/PowerSharp.Export.Web/Html/HtmlEscaper.cs, src/PowerSharp.Export.Web/Html/HtmlWriter.cs
- Done when: Text, attribute, URL, CSS and script-JSON escaping follow spec §6.4; the HTML writer emits lowercase names, void elements without end tags and double-quoted attributes in a fixed order.
- Tests: tests/PowerSharp.Export.Web.Tests/Html/HtmlEscaperTests.cs (an XSS payload corpus per context, U+2028/U+2029 in JSON, attribute-order stability).

#### T30.01.03 — URL policy

- Status: done
- Estimate: S
- Depends on: T30.01.02
- Spec: FR-WEB-005, FR-WEB-006
- Files: src/PowerSharp.Export.Web/Html/UrlPolicy.cs
- Done when: Only the allowed schemes, relative references and fragments pass, `data:` only for images and fonts; others are dropped with `PS3002`; new-tab links get `target` and `rel`.
- Tests: tests/PowerSharp.Export.Web.Tests/Html/UrlPolicyTests.cs (case, whitespace, control-character and entity-encoded scheme tricks).

#### T30.01.04 — Resource registry and naming

- Status: done
- Estimate: M
- Depends on: T30.01.01, T30.01.02, T27.02.03
- Spec: FR-WEB-003, FR-WEB-013..015
- Files: src/PowerSharp.Export.Web/Resources/WebResourceRegistry.cs, src/PowerSharp.Export.Web/Resources/WebResource.cs
- Done when: Resources get sequential IDs and deterministic paths, are deduplicated by content, are written once through `IExportOutput` (or embedded in single-file mode), and their URLs come from `ResourceUrl` or the relative-path default.
- Tests: tests/PowerSharp.Export.Web.Tests/Resources/WebResourceRegistryTests.cs (dedupe across slides, relative URLs from nested pages, custom URL mapping).

#### T30.01.05 — Page header, CSP and determinism

- Status: done
- Estimate: S
- Depends on: T30.01.02
- Spec: FR-WEB-002, FR-WEB-007, FR-WEB-008, FR-WEB-010, IR-WEB-005
- Files: src/PowerSharp.Export.Web/Html/HtmlDocumentHeader.cs, src/PowerSharp.Export.Web/Html/ContentSecurityPolicyBuilder.cs
- Done when: Pages start with the doctype, language, charset, viewport and generator; SHA-256 hashes of inline scripts and styles feed the CSP string in the result; output does not depend on culture or time.
- Tests: tests/PowerSharp.Export.Web.Tests/Html/ContentSecurityPolicyBuilderTests.cs (hash correctness against the written bytes, determinism under two cultures).

### S30.02 — HTML entry points, options and layouts

- Status: todo
- Milestone: M6
- Priority: P1
- Depends on: S30.01, S24.01, S29.02, S05.03
- Spec: FR-WEB-001, FR-WEB-011, FR-WEB-012, FR-WEB-020..024, FR-WEB-037
- Story: As a developer, I want `SaveAsHtml` with document, slide-show and per-slide layouts, so that I can publish decks as web pages.
- Acceptance criteria:
  1. Each layout produces the structure of spec §6.1 for the fixture decks.
  2. Document and per-slide layouts work without script.

#### T30.02.01 — Options and entry points

- Status: done
- Estimate: M
- Depends on: T30.01.01, T01.09.01
- Spec: FR-WEB-001, FR-WEB-011, FR-WEB-012
- Files: src/PowerSharp.Export.Web/HtmlExportOptions.cs, src/PowerSharp.Export.Web/HtmlExport.cs, src/PowerSharp.Export.Web/HtmlPageExporter.cs
- Done when: The options of spec §3.3 exist with validation; `SaveAsHtml` (output and single-file stream) and `Slide.ToHtml` exist; selection, hidden slides, progress, cancellation and the version-change check (`PS3001`) work.
- Tests: tests/PowerSharp.Export.Web.Tests/HtmlExportTests.cs (hidden slides, cancellation), tests/PowerSharp.Export.Web.Tests/Hooks/HtmlHooksTests.cs (mutating hook).

#### T30.02.02 — Document layout

- Status: done
- Estimate: M
- Depends on: T30.02.01
- Spec: FR-WEB-020, FR-WEB-023, FR-WEB-024
- Files: src/PowerSharp.Export.Web/Layouts/DocumentLayoutWriter.cs
- Done when: `index.html` has the skip link, header, slide navigation, main, sections with headings that never skip levels (with deck sections as h2 and slide titles as h3), in the assembly order of spec §6.1.
- Tests: tests/PowerSharp.Export.Web.Tests/Layouts/LayoutTests.cs (golden HTML with and without sections).

#### T30.02.03 — Slide-show layout

- Status: done
- Estimate: M
- Depends on: T30.02.02
- Spec: FR-WEB-021
- Files: src/PowerSharp.Export.Web/Layouts/SlideShowLayoutWriter.cs, src/PowerSharp.Export.Web/Assets/slideshow.js
- Done when: The carousel structure, buttons, keyboard handling and live region are written; without script the page shows all slides as in the document layout.
- Tests: tests/PowerSharp.Export.Web.Tests/Layouts/LayoutTests.cs (carousel markup; the keys in an installed browser, inconclusive without one).

#### T30.02.04 — Per-slide-file layout

- Status: done
- Estimate: S
- Depends on: T30.02.02
- Spec: FR-WEB-022, FR-WEB-037
- Files: src/PowerSharp.Export.Web/Layouts/SlidePerFileLayoutWriter.cs
- Done when: `index.html` and `slide-<n>.html` files with first, previous, next and index navigation (`rel` links) are written and work without script.
- Tests: tests/PowerSharp.Export.Web.Tests/Layouts/LayoutTests.cs (links of the pages in order).

### S30.03 — Semantic layer

- Status: todo
- Milestone: M6
- Priority: P1
- Depends on: S30.01, S11.03, S13.01, S16.01, T18.01.03, T18.01.06, S19.09, S38.01
- Spec: FR-WEB-025..028, SR-WEB-001..008
- Story: As a reader using assistive technology or search, I want every slide's content as structured HTML, so that exported decks are accessible and indexable whatever the visual format.
- Acceptance criteria:
  1. Headings, paragraphs, nested lists, tables with headers, figures with alternate text, links, formulas and notes appear in reading order with `data-ref`.
  2. The visual layer is hidden from assistive technology whenever the semantic layer is present.

#### T30.03.01 — Text structure and list nesting

- Status: done
- Estimate: M
- Depends on: T30.01.02
- Spec: FR-WEB-026, SR-WEB-002, SR-WEB-008
- Files: src/PowerSharp.Export.Web/Semantic/SemanticTextWriter.cs, src/PowerSharp.Export.Web/Semantic/ListNester.cs
- Done when: Paragraphs, inline semantics, language and direction attributes are written, and lists nest by the algorithm of spec §6.3 with numbering types and starts.
- Tests: tests/PowerSharp.Export.Web.Tests/Semantic/SemanticLayerTests.cs (level changes, kind changes, numbering starts).

#### T30.03.02 — Tables

- Status: done
- Estimate: S
- Depends on: T30.03.01
- Spec: FR-WEB-026, SR-WEB-003
- Files: src/PowerSharp.Export.Web/Semantic/SemanticTableWriter.cs
- Done when: Tables get captions, header sections, `th` with row or column scope from the table flags, and spans for merged cells.
- Tests: tests/PowerSharp.Export.Web.Tests/Semantic/SemanticLayerTests.cs (merges, header row and first-column flags).

#### T30.03.03 — Figures, charts, SmartArt and formulas

- Status: done
- Estimate: M
- Depends on: T30.03.01
- Spec: FR-WEB-026, FR-WEB-027, SR-WEB-004
- Files: src/PowerSharp.Export.Web/Semantic/SemanticFigureWriter.cs, src/PowerSharp.Export.Web/Semantic/SemanticChartTableWriter.cs
- Done when: Pictures and graphic frames become figures with alternate text and captions; charts add a data table; SmartArt adds nested lists; formulas become MathML Core; decorative content is skipped.
- Tests: tests/PowerSharp.Export.Web.Tests/Semantic/SemanticLayerTests.cs (figures with captions, chart data tables, SmartArt hierarchy, MathML output), the golden files of tests/PowerSharp.Export.Web.Tests/Snapshots/HtmlSnapshotTests.cs.

#### T30.03.04 — Slide traversal, refs and visibility modes

- Status: done
- Estimate: S
- Depends on: T30.03.01, T30.03.02, T30.03.03
- Spec: FR-WEB-025, FR-WEB-028, SR-WEB-001
- Files: src/PowerSharp.Export.Web/Semantic/SemanticLayerBuilder.cs
- Done when: Shapes are walked in reading order per spec §6.2 with `data-ref` on every element; `VisuallyHidden`, `Visible` and `None` modes apply, and the visual layer gets `aria-hidden` when the semantic layer is present.
- Tests: tests/PowerSharp.Export.Web.Tests/Semantic/SemanticLayerTests.cs (refs, modes), tests/PowerSharp.Export.Web.Tests/Visual/SlideVisualTests.cs (alt fallback for `None`).

### S30.04 — Slide visuals, responsive layout and link overlays

- Status: todo
- Milestone: M6
- Priority: P1
- Depends on: S30.02, S29.08, T25.07.01
- Spec: FR-WEB-050..056, FR-WEB-031, RR-WEB-001
- Story: As a web publisher, I want slides shown as inline or external SVG or as bitmaps that scale to the viewport with working links, so that pages look right on any device.
- Acceptance criteria:
  1. Visual parity meets RR-WEB-001 in three browsers for each slide-image format.
  2. Pages reflow at 320 CSS px without horizontal scrolling.

#### T30.04.01 — Inline and external SVG slides

- Status: done
- Estimate: S
- Depends on: T30.02.01
- Spec: FR-WEB-050, FR-WEB-051, FR-WEB-055
- Files: src/PowerSharp.Export.Web/Visual/SvgSlideWriter.cs
- Done when: Inline SVG uses per-slide ID prefixes and page-level fonts; external SVG files are self-contained and referenced by `<img>` with dimensions.
- Tests: tests/PowerSharp.Export.Web.Tests/Visual/SlideVisualTests.cs (ID uniqueness across 50 slides, self-contained external files).

#### T30.04.02 — Bitmap slides

- Status: done
- Estimate: S
- Depends on: T30.02.01
- Spec: FR-WEB-052
- Files: src/PowerSharp.Export.Web/Visual/BitmapSlideWriter.cs
- Done when: Slides render at the chosen scale as PNG or JPEG with dimensions and a 2× `srcset` candidate.
- Tests: tests/PowerSharp.Export.Web.Tests/Visual/SlideVisualTests.cs (pixel sizes, srcset).

#### T30.04.03 — Responsive containers and link overlays

- Status: done
- Estimate: M
- Depends on: T30.04.01, T30.04.02
- Spec: FR-WEB-031, FR-WEB-053, FR-WEB-054, FR-WEB-056
- Files: src/PowerSharp.Export.Web/Visual/SlideContainerWriter.cs, src/PowerSharp.Export.Web/Visual/LinkOverlayWriter.cs
- Done when: Containers keep the slide aspect ratio and scale to the width; bitmap and external-SVG slides get percentage-positioned link overlays with accessible names; static pages contain no animation.
- Tests: tests/PowerSharp.Export.Web.Tests/Visual/SlideVisualTests.cs (link geometry; reflow at 320 px in an installed browser, inconclusive without one).

### S30.05 — Fonts in pages

- Status: todo
- Milestone: M6
- Priority: P1
- Depends on: S30.04, S12.06
- Spec: FR-WEB-070..075
- Story: As a web publisher, I want fonts embedded once per page or export as subsets, with exclusions, so that pages render with the deck's fonts and stay small.
- Acceptance criteria:
  1. A 50-slide page embeds each face once with glyphs from all slides.
  2. Excluded and non-embeddable fonts are never embedded.

#### T30.05.01 — Page font collector and WOFF2 embedding

- Status: done
- Estimate: M
- Depends on: T30.04.01
- Spec: FR-WEB-070, FR-WEB-072, FR-WEB-073
- Files: src/PowerSharp.Export.Web/Fonts/PageFontCollector.cs, src/PowerSharp.Export.Web/Fonts/FontFaceWriter.cs
- Done when: Glyph usage from every slide's SVG text accumulates per face; subsets are WOFF2-encoded after the last slide and written at the end of `<body>` (single file) or as shared files; excluded families and non-embeddable fonts are skipped.
- Tests: tests/PowerSharp.Export.Web.Tests/Fonts/PageFontTests.cs (one face per page, exclusions, fsType).

#### T30.05.02 — WOFF, EOT and linked fonts

- Status: done
- Estimate: S
- Depends on: T30.05.01
- Spec: FR-WEB-071
- Files: src/PowerSharp.Export.Web/Fonts/FontFaceWriter.cs
- Done when: `Woff` writes WOFF 1.0, `Link` writes font files referenced by URL, and `Eot` (P3) adds an `embedded-opentype` source.
- Tests: tests/PowerSharp.Export.Web.Tests/Fonts/PageFontTests.cs (files in the formats of each mode).

#### T30.05.03 — Font hook and transcript fonts

- Status: done
- Estimate: XS
- Depends on: T30.05.01
- Spec: FR-WEB-074, FR-WEB-075
- Files: src/PowerSharp.Export.Web/Fonts/FontHookInvoker.cs
- Done when: The `Font` hook sees each embedded face and can skip it; transcripts and notes use theme font names with generic fallbacks and no data.
- Tests: tests/PowerSharp.Export.Web.Tests/Fonts/PageFontTests.cs (the hook is asked once for each face and can refuse).

### S30.06 — Notes and comments

- Status: todo
- Milestone: M6
- Priority: P1
- Depends on: S30.03, S07.04
- Spec: FR-WEB-080..084, SR-WEB-006
- Story: As a presenter sharing a deck online, I want speaker notes and comments as readable HTML next to the slides, so that the page carries the full context.
- Acceptance criteria:
  1. Notes and comments render below or beside slides with semantic markup and dates.
  2. Comment markers link to their comments.

#### T30.06.01 — Notes placement

- Status: done
- Estimate: S
- Depends on: T30.03.01
- Spec: FR-WEB-080, FR-WEB-083, FR-WEB-084
- Files: src/PowerSharp.Export.Web/Notes/NotesWriter.cs
- Done when: Notes become labelled `<aside>` elements below or beside the slide using the text converter at `ParagraphOnly` scope; layout options from chapter 24 map to placements.
- Tests: tests/PowerSharp.Export.Web.Tests/Notes/NotesAndCommentsTests.cs (notes, and `Aside` on a narrow and a wide page in an installed browser).

#### T30.06.02 — Comments and markers

- Status: done
- Estimate: S
- Depends on: T30.06.01
- Spec: FR-WEB-081, FR-WEB-082, SR-WEB-006
- Files: src/PowerSharp.Export.Web/Notes/CommentsWriter.cs
- Done when: Comments become articles with author, `<time>` and replies, filtered by `CommentsWithoutAuthor`, with numbered on-slide markers linking to them.
- Tests: tests/PowerSharp.Export.Web.Tests/Notes/NotesAndCommentsTests.cs (comments, replies, no-author filter, markers).

### S30.07 — Media players and captions

- Status: todo
- Milestone: M6
- Priority: P1
- Depends on: S30.04, S15.01, S15.04, S15.06
- Spec: FR-WEB-090..096, SR-WEB-007
- Story: As a viewer, I want videos and audio from slides playable in the page with captions, so that exported decks keep their media.
- Acceptance criteria:
  1. Video and audio play in three browsers with posters, captions and trims.
  2. Nothing autoplays in static HTML; online videos are links.

#### T30.07.01 — Video and audio elements

- Status: done
- Estimate: M
- Depends on: T30.04.03
- Spec: FR-WEB-090, FR-WEB-095, SR-WEB-007
- Files: src/PowerSharp.Export.Web/Media/MediaPlayerWriter.cs
- Done when: Media frames become positioned `<video>` and `<audio>` elements with posters, sources, accessible names, loop flags and media-fragment trims, without autoplay.
- Tests: tests/PowerSharp.Export.Web.Tests/Media/MediaTests.cs (markup goldens, trim fragments).

#### T30.07.02 — Media files, embedding and base URI

- Status: done
- Estimate: S
- Depends on: T30.07.01, T30.01.04
- Spec: FR-WEB-091, FR-WEB-092, FR-WEB-094, FR-WEB-096
- Files: src/PowerSharp.Export.Web/Media/MediaResourcePolicy.cs
- Done when: Media are linked or embedded within `MaxEmbeddedBytes` (`PS3009` when linked instead), external media keep filtered URLs, `BaseUri` prefixes URLs, `Posters` and `Omit` modes apply, and online videos become poster links.
- Tests: tests/PowerSharp.Export.Web.Tests/Media/MediaTests.cs.

#### T30.07.03 — Caption tracks

- Status: done
- Estimate: S
- Depends on: T30.07.01
- Spec: FR-WEB-093
- Files: src/PowerSharp.Export.Web/Media/CaptionTrackWriter.cs
- Done when: Caption tracks become WebVTT files or data URIs referenced by `<track kind="captions" srclang label>`.
- Tests: tests/PowerSharp.Export.Web.Tests/Media/MediaTests.cs (caption files and track elements).

### S30.08 — Hooks and the safe HTML builder

- Status: todo
- Milestone: M6
- Priority: P1
- Depends on: S30.02
- Spec: FR-WEB-100..105
- Story: As a developer, I want hooks at document, slide and shape boundaries with a builder that escapes by construction, so that I can customize pages without opening injection holes.
- Acceptance criteria:
  1. Hooks run once per event in document order with correct context values.
  2. The builder rejects dangerous elements, attributes and URLs.

#### T30.08.01 — Hook invocation and context

- Status: done
- Estimate: S
- Depends on: T30.02.02
- Spec: FR-WEB-100, FR-WEB-104, FR-WEB-105
- Files: src/PowerSharp.Export.Web/HtmlHooks.cs, src/PowerSharp.Export.Web/Hooks/HtmlHookContext.cs
- Done when: Document, slide and shape hooks are invoked at the points of spec §6.1 with slide indices, neighbour indices and slide image size and unit; exceptions abort with `PS3005` and the ref.
- Tests: tests/PowerSharp.Export.Web.Tests/Hooks/HtmlHooksTests.cs (call order, context, exceptions of hooks).

#### T30.08.02 — Safe HTML builder

- Status: done
- Estimate: M
- Depends on: T30.01.03
- Spec: FR-WEB-101..103
- Files: src/PowerSharp.Export.Web/Hooks/HtmlBuilder.cs, src/PowerSharp.Export.Web/Hooks/IHtmlBuilder.cs
- Done when: Names are validated, dangerous elements and `on*` attributes are rejected, URL attributes are scheme-checked, `style` values sanitized, unclosed elements are closed with `PS3004`, over-closing throws, and `TrustedHtml` writes verbatim and is counted.
- Tests: tests/PowerSharp.Export.Web.Tests/Hooks/HtmlHooksTests.cs (each rejection, balancing, attack texts through `Text` and `Attribute`).

#### T30.08.03 — Custom stylesheet sanitizer

- Status: done
- Estimate: S
- Depends on: T30.01.02
- Spec: FR-WEB-034
- Files: src/PowerSharp.Export.Web/Html/CssCheck.cs
- Done when: The custom stylesheet is tokenized per CSS Syntax Level 3; imports, remote `url()` values and legacy script constructs are removed with `PS3003`; `</` is escaped.
- Tests: tests/PowerSharp.Export.Web.Tests/Resources/ResourcePolicyTests.cs (what the check refuses), tests/PowerSharp.Export.Web.Tests/HtmlExportTests.cs (`PS3003`).

### S30.09 — Resource policy and pictures

- Status: todo
- Milestone: M6
- Priority: P1
- Depends on: S30.01, S29.07
- Spec: FR-WEB-110..113, FR-WEB-120..122
- Story: As a web publisher, I want to decide per resource whether to embed, link or skip it, and get right-sized pictures, so that pages fit my hosting and stay fast.
- Acceptance criteria:
  1. Each decision kind behaves as specified, including caller-provided URLs.
  2. Pictures are downsampled, re-encoded and cropped per options.

#### T30.09.01 — Resource policy

- Status: done
- Estimate: M
- Depends on: T30.01.04
- Spec: FR-WEB-110..113
- Files: src/PowerSharp.Export.Web/Resources/ResourcePolicyEvaluator.cs
- Done when: Every resource passes the policy: default, link (optionally with a validated caller URL and no file), embed, or ignore with the referring element omitted (`PS3006`); oversized resources in single-file exports fail with `PS3010` unless linked or ignored.
- Tests: tests/PowerSharp.Export.Web.Tests/Resources/ResourcePolicyTests.cs (each decision).

#### T30.09.02 — Pictures for pages

- Status: done
- Estimate: S
- Depends on: T30.09.01
- Spec: FR-WEB-120..122
- Files: src/PowerSharp.Export.Web/Resources/WebPictureWriter.cs
- Done when: Pictures are cropped, downsampled to `SufficientResolution`, re-encoded at `JpegQuality` or passed through, SVG pictures re-serialized through E29, and semantic-layer images get dimensions, `decoding="async"` and lazy loading after the first slide.
- Tests: tests/PowerSharp.Export.Web.Tests/Resources/ResourcePolicyTests.cs (picture elements, lazy loading).

### S30.10 — Text-to-HTML conversion

- Status: todo
- Milestone: M6
- Priority: P1
- Depends on: S30.01, S11.03, S19.09
- Spec: FR-WEB-130..139
- Story: As a developer integrating with editors and the clipboard, I want any text body or paragraph range as clean HTML with chosen inheritance, so that formatted slide text can be pasted and reused.
- Acceptance criteria:
  1. Property mappings of FR-WEB-132 and FR-WEB-133 hold for the text fixtures at each inheritance scope.
  2. Clipboard fragments re-parse with correct offsets.

#### T30.10.01 — Inheritance scopes and run styles

- Status: done
- Estimate: M
- Depends on: T30.01.02
- Spec: FR-WEB-130..132
- Files: src/PowerSharp.Export.Web/Text/TextHtmlConverter.cs, src/PowerSharp.Export.Web/Text/RunStyleMapper.cs
- Done when: Paragraph and run structure is written with run properties resolved at `All`, `TextBody` or `ParagraphOnly` scope and mapped to CSS per FR-WEB-132.
- Tests: tests/PowerSharp.Export.Web.Tests/Text/RunStyleMapperTests.cs (table-driven over every run property and scope).

#### T30.10.02 — Paragraph styles and bullets

- Status: done
- Estimate: M
- Depends on: T30.10.01
- Spec: FR-WEB-133, FR-WEB-134
- Files: src/PowerSharp.Export.Web/Text/ParagraphStyleMapper.cs, src/PowerSharp.Export.Web/Text/BulletMapper.cs
- Done when: Alignment, margins, indents, spacing, line spacing and direction map to CSS; character, numbered and picture bullets map to lists, counter styles or explicit spans.
- Tests: tests/PowerSharp.Export.Web.Tests/Text/BulletMapperTests.cs (every auto-number scheme, colored bullets, picture bullets).

#### T30.10.03 — Links, breaks, fields and math

- Status: done
- Estimate: S
- Depends on: T30.10.01
- Spec: FR-WEB-135, FR-WEB-136, FR-WEB-139
- Files: src/PowerSharp.Export.Web/Text/InlineContentMapper.cs
- Done when: Hyperlinks, line breaks, tabs, fields, empty paragraphs and formulas (MathML or linear text) map as specified; out-of-range paragraph ranges throw.
- Tests: tests/PowerSharp.Export.Web.Tests/Text/InlineContentMapperTests.cs.

#### T30.10.04 — Clipboard header and encodings

- Status: done
- Estimate: S
- Depends on: T30.10.01
- Spec: FR-WEB-137, FR-WEB-138
- Files: src/PowerSharp.Export.Web/Text/ClipboardHtmlWriter.cs
- Done when: `ToHtmlBytes` writes the CF_HTML header with fixed-width offsets per spec §6.7 (forcing UTF-8 with `PS3008`) and encodes plain fragments in any runtime encoding with numeric references for unrepresentable characters.
- Tests: tests/PowerSharp.Export.Web.Tests/Text/ClipboardHtmlWriterTests.cs (offsets re-parsed, windows-1252 and shift_jis outputs).

### S30.11 — Accessibility chrome and page quality

- Status: todo
- Milestone: M6
- Priority: P1
- Depends on: S30.02, T30.03.04
- Spec: FR-WEB-029..038
- Story: As a reader with a disability, I want navigation, focus, contrast, target sizes and reflow that meet WCAG 2.2 AA, so that every exported page is usable by keyboard and screen reader.
- Acceptance criteria:
  1. The accessibility fixtures show zero automated violations.
  2. Chrome contrast, focus visibility and target sizes meet their thresholds in light and dark schemes.

#### T30.11.01 — Default stylesheet

- Status: done
- Estimate: M
- Depends on: T30.02.02
- Spec: FR-WEB-030..033, FR-WEB-036
- Files: src/PowerSharp.Export.Web/Assets/slide.css, src/PowerSharp.Export.Web/Assets/page.css, src/PowerSharp.Export.Web/Assets/StylesheetProvider.cs
- Done when: The versioned stylesheet provides themeable custom properties, visually-hidden class, focus styles, 24 px targets, light and dark chrome with the contrast thresholds, reflow at 320 px and a print style; it is inlined or written as an asset.
- Tests: tests/PowerSharp.Export.Web.Tests/Assets/StylesheetTests.cs (contrast of declared colors computed in the test) and print-media visual tests.

#### T30.11.02 — Focus order and duplicate tab stops

- Status: done
- Estimate: S
- Depends on: T30.03.04
- Spec: FR-WEB-029
- Files: src/PowerSharp.Export.Web/Semantic/FocusOrderPolicy.cs
- Done when: Interactive elements follow DOM order; links inside hidden visual layers get `tabindex="-1"` so each link has one tab stop.
- Tests: tests/PowerSharp.Export.Web.Tests/Assets/StylesheetTests.cs (one tab stop per link; a browser tab-order test waits for D-075).

#### T30.11.03 — Title, description and page metadata

- Status: done
- Estimate: XS
- Depends on: T30.02.01
- Spec: FR-WEB-035
- Files: src/PowerSharp.Export.Web/Html/HtmlDocumentHeader.cs
- Done when: `<title>` and `<meta name="description">` follow FR-WEB-035.
- Tests: tests/PowerSharp.Export.Web.Tests/Html/HtmlDocumentHeaderTests.cs.

#### T30.11.04 — Automated accessibility gate

- Status: done
- Estimate: S
- Depends on: T30.11.01, T30.11.02
- Spec: FR-WEB-038, TR-WEB-004
- Files: tests/PowerSharp.Export.Web.Tests/Visual/AccessibilityTests.cs, corpus/accessibility/README.md
- Done when: axe-core runs in Playwright over every layout of the accessibility fixtures with WCAG 2.2 A and AA rules and fails on any violation not attributable to deck content.
- Tests: The accessibility tests themselves.

### S30.12 — Safe template engine

- Status: todo
- Milestone: M6
- Priority: P2
- Depends on: S30.01
- Spec: FR-WEB-201..206
- Story: As a developer or agent customizing pages, I want a logic-less template language that escapes by context and cannot run code, so that custom templates are safe even from untrusted sources.
- Acceptance criteria:
  1. The grammar of spec §6.9 parses and renders with correct contextual escaping.
  2. The XSS corpus in model values never produces active content; limits stop runaway templates.

#### T30.12.01 — Lexer and parser

- Status: done
- Estimate: M
- Depends on: T30.01.01
- Spec: FR-WEB-201, FR-WEB-203
- Files: src/PowerSharp.Export.Web/Templating/TemplateLexer.cs, src/PowerSharp.Export.Web/Templating/TemplateParser.cs
- Done when: The EBNF of spec §6.9 is parsed into an immutable tree; errors carry key, line, column and message (`PS3015`).
- Tests: tests/PowerSharp.Export.Web.Tests/Templating/TemplateParserTests.cs (every construct, malformed tags, error positions).

#### T30.12.02 — Compile-time escaping contexts

- Status: done
- Estimate: M
- Depends on: T30.12.01
- Spec: FR-WEB-202
- Files: src/PowerSharp.Export.Web/Templating/HtmlContextAnalyzer.cs
- Done when: An HTML tokenizer over the template text assigns each placeholder a context (text, attribute, URL attribute, script, style) and rejects placeholders in comments, unquoted attributes and names.
- Tests: tests/PowerSharp.Export.Web.Tests/Templating/HtmlContextAnalyzerTests.cs.

#### T30.12.03 — Renderer, values and helpers

- Status: done
- Estimate: M
- Depends on: T30.12.02
- Spec: FR-WEB-201, FR-WEB-204, FR-WEB-205
- Files: src/PowerSharp.Export.Web/Templating/SafeTemplateEngine.cs, src/PowerSharp.Export.Web/Templating/WebValue.cs, src/PowerSharp.Export.Web/Templating/TrustedHtml.cs
- Done when: Paths resolve over `WebValue` trees (with `this`, `../`, `@index`, `@first`, `@last`, storage paths), sections and partials render, helpers `json`, `url`, `css` and `resource` work, triple braces accept only trusted HTML (`PS3014` otherwise), and strict mode reports misses.
- Tests: tests/PowerSharp.Export.Web.Tests/Templating/SafeTemplateEngineTests.cs (truthiness table, nesting, XSS corpus per context).

#### T30.12.04 — Limits and fuzzing

- Status: done
- Estimate: S
- Depends on: T30.12.03
- Spec: FR-WEB-206, TR-WEB-007
- Files: src/PowerSharp.Export.Web/Templating/WebTemplateLimits.cs, fuzz/PowerSharp.Fuzz/Targets/WebTemplateTarget.cs
- Done when: Template size, partial depth, output size and iteration limits fail with `PS3016`; fuzzed templates and models never hang or throw undocumented exceptions.
- Tests: tests/PowerSharp.Export.Web.Tests/Templating/TemplateLimitsTests.cs and the fuzz target.

### S30.13 — Web export pipeline

- Status: todo
- Milestone: M6
- Priority: P2
- Depends on: S30.12
- Spec: FR-WEB-200, FR-WEB-207..212
- Story: As a developer building custom web output, I want a pipeline of templates, outputs, storage and sinks with a standard deck model, so that I can produce my own site layouts from decks.
- Acceptance criteria:
  1. A custom template set renders the standard model into several files through a custom sink.
  2. Built-in templates can be replaced by key.

#### T30.13.01 — Pipeline, template set and storage

- Status: done
- Estimate: M
- Depends on: T30.12.03
- Spec: FR-WEB-200, FR-WEB-209, FR-WEB-211
- Files: src/PowerSharp.Export.Web/Templating/WebExportPipeline.cs, src/PowerSharp.Export.Web/Templating/WebTemplateSet.cs, src/PowerSharp.Export.Web/Templating/WebStorage.cs, src/PowerSharp.Export.Web/Templating/WebTemplateContext.cs
- Done when: Templates register and compile on add; global and local storage hold `WebValue` entries readable from templates; custom engines plug in for the typed API; `SaveAsync` renders files one at a time.
- Tests: tests/PowerSharp.Export.Web.Tests/Templating/WebExportPipelineTests.cs.

#### T30.13.02 — Outputs, resource binding and sinks

- Status: done
- Estimate: M
- Depends on: T30.13.01
- Spec: FR-WEB-208, FR-WEB-210
- Files: src/PowerSharp.Export.Web/Templating/WebOutput.cs, src/PowerSharp.Export.Web/Templating/WebOutputFile.cs, src/PowerSharp.Export.Web/Templating/WebOutputSinks.cs
- Done when: Template, image, media, font and text files are registered with validated unique paths; model objects bind to files and resolve through the `resource` helper; sinks receive each file once.
- Tests: tests/PowerSharp.Export.Web.Tests/Templating/WebOutputTests.cs (duplicate paths, binding, sink calls).

#### T30.13.03 — Standard web model

- Status: done
- Estimate: M
- Depends on: T30.13.01, T30.03.04
- Spec: FR-WEB-205, FR-WEB-212
- Files: src/PowerSharp.Export.Web/Templating/WebModel.cs
- Done when: `WebModel.FromPresentation` builds the model of spec §6.10 without reflection, with trusted values for SVG, semantic layers and notes and embedding and animation flags applied.
- Tests: tests/PowerSharp.Export.Web.Tests/Templating/WebModelTests.cs (snapshot of the model JSON for a fixture deck).

### S30.14 — Built-in templates on the pipeline

- Status: todo
- Milestone: M6
- Priority: P1
- Depends on: S30.13, S30.02
- Spec: FR-WEB-207
- Story: As a maintainer, I want the built-in HTML and HTML5 exports implemented as replaceable templates on the pipeline, so that customization and the default output share one code path.
- Acceptance criteria:
  1. The built-in exports produce byte-identical output through the pipeline.
  2. Replacing one template by key changes only that part of the output.

#### T30.14.01 — HTML template set

- Status: done
- Estimate: M
- Depends on: T30.13.03
- Spec: FR-WEB-207
- Files: src/PowerSharp.Export.Web/Templates/Html/*.pst, src/PowerSharp.Export.Web/Templates/HtmlTemplateSet.cs
- Done when: The document, slide-show and per-slide layouts are rendered from embedded templates with keys documented for replacement, producing the same bytes as the direct writers.
- Tests: tests/PowerSharp.Export.Web.Tests/Templates/HtmlTemplateSetTests.cs (byte identity with the layout writers, single-template replacement).

#### T30.14.02 — HTML5 template set

- Status: done
- Estimate: S
- Depends on: T30.14.01, T30.17.01
- Spec: FR-WEB-207
- Files: src/PowerSharp.Export.Web/Templates/Html5/*.pst, src/PowerSharp.Export.Web/Templates/Html5TemplateSet.cs
- Done when: The HTML5 page shell, slide sections, player assets and timeline data block render from embedded templates.
- Tests: tests/PowerSharp.Export.Web.Tests/Templates/Html5TemplateSetTests.cs.

### S30.15 — HTML5 timeline data

- Status: todo
- Milestone: M6
- Priority: P1
- Depends on: S30.01, S20.03, S20.19
- Spec: FR-WEB-162..167, SR-WEB-040..043
- Story: As a viewer of an HTML5 export, I want slide animations reproduced from the deck's timing, so that builds and emphasis effects play as in PowerPoint.
- Acceptance criteria:
  1. Timeline JSON for the animation fixtures matches its schema and golden files.
  2. Sampled states match the timeline engine within RR-WEB-002.

#### T30.15.01 — Timeline JSON contracts

- Status: done
- Estimate: S
- Depends on: T30.01.02
- Spec: FR-WEB-162, SR-WEB-040..043
- Files: src/PowerSharp.Export.Web/Html5/TimelineJson.cs, src/PowerSharp.Export.Web/Html5/TimelineJsonContext.cs
- Done when: Source-generated contracts for the schema of spec §6.13 exist with fixed property order and rounding, written inside a JSON script block with script-safe escaping.
- Tests: tests/PowerSharp.Export.Web.Tests/Html5/TimelineJsonTests.cs (schema snapshot, `</script>` in text values).

#### T30.15.02 — Steps, triggers and effect metadata

- Status: done
- Estimate: M
- Depends on: T30.15.01
- Spec: FR-WEB-166, FR-WEB-167, SR-WEB-041, SR-WEB-042
- Files: src/PowerSharp.Export.Web/Html5/TimelineBuilder.cs
- Done when: Click groups, with-previous and after-previous timing, timed triggers, interactive sequences, repeat, auto-reverse, restart and after-effects are taken from the compiled `SlideTimeline` into steps, triggers and effect entries.
- Tests: tests/PowerSharp.Export.Web.Tests/Html5/TimelineBuilderTests.cs (fixtures for each trigger kind and after-effect).

#### T30.15.03 — Track sampling and keyframe reduction

- Status: done
- Estimate: M
- Depends on: T30.15.02
- Spec: FR-WEB-163..165
- Files: src/PowerSharp.Export.Web/Html5/TrackSampler.cs, src/PowerSharp.Export.Web/Html5/KeyframeReducer.cs
- Done when: Target states are sampled at 60 Hz over each effect's active interval and reduced with Ramer–Douglas–Peucker to keyframes within the tolerances of spec §6.14; text-range states produce paragraph, word and letter tracks; unsupported effects fall back per the table with `PS3011`.
- Tests: tests/PowerSharp.Export.Web.Tests/Html5/KeyframeReducerTests.cs (tolerance bounds, monotonic times) and fallback-table tests.

### S30.16 — HTML5 player

- Status: todo
- Milestone: M6
- Priority: P1
- Depends on: S30.15, S20.20
- Spec: FR-WEB-168..178, FR-WEB-180, FR-WEB-182, FR-WEB-183, RR-WEB-003
- Story: As a viewer, I want a self-contained, accessible player that runs transitions and builds with keyboard, screen-reader and reduced-motion support, so that HTML5 exports work as presentations anywhere.
- Acceptance criteria:
  1. Keyboard, controls, live region, pause and reduced-motion behaviour pass the scripted browser tests.
  2. Transitions match `TransitionComposer` within RR-WEB-003; the script stays within 40 KB minified.

#### T30.16.01 — Player core and step engine

- Status: done
- Estimate: L
- Depends on: T30.15.01
- Spec: FR-WEB-169, FR-WEB-175, FR-WEB-178, FR-WEB-180
- Files: src/PowerSharp.Export.Web/Assets/player/player.js, src/PowerSharp.Export.Web/Assets/player/steps.js, src/PowerSharp.Export.Web/Assets/player/animations.js
- Done when: The team-authored player reads the timeline JSON, plays steps with the Web Animations API, advances on click, key or timing, pauses when hidden, navigates links and named actions, uses no `eval` and no network, and builds to one versioned script under 40 KB minified with the in-house minifier.
- Tests: tests/PowerSharp.Export.Web.Tests/Html5/PlayerStepTests.cs with a clock that the test moves, in an installed Chrome or Edge over the DevTools protocol (Microsoft.Playwright is not on the allow-list); inconclusive without a browser.

#### T30.16.02 — Transitions in the player

- Status: done
- Estimate: M
- Depends on: T30.16.01
- Spec: FR-WEB-168, FR-WEB-183, RR-WEB-003
- Files: src/PowerSharp.Export.Web/Assets/player/transitions.js
- Done when: Fade, push, wipe, split, reveal, cover, uncover, cut, zoom, shape, random bars, clock and dissolve play with directions and durations; others fade with `PS3012`; sounds are skipped with `PS3013`; morph plays as fade until P2 interpolation lands.
- Tests: tests/PowerSharp.Export.Web.Tests/Html5/PlayerTransitionTests.cs comparing captured frames with `TransitionComposer` output at three progress values.

#### T30.16.03 — Controls, keyboard and announcements

- Status: done
- Estimate: M
- Depends on: T30.16.01
- Spec: FR-WEB-170..173, FR-WEB-176
- Files: src/PowerSharp.Export.Web/Assets/player/controls.js, src/PowerSharp.Export.Web/Assets/player/a11y.js
- Done when: Previous, next, play/pause, restart and full-screen controls with names and 24 px targets, the key map of FR-WEB-171 scoped to the player, the polite slide announcement, full semantic content from the start and hash navigation work.
- Tests: tests/PowerSharp.Export.Web.Tests/Html5/PlayerAccessibilityTests.cs (key map, focus order and visibility, live-region text, roles, names and sizes; axe-core is not on the allow-list).

#### T30.16.04 — Reduced motion, media and presenter panel

- Status: done
- Estimate: S
- Depends on: T30.16.01
- Spec: FR-WEB-174, FR-WEB-177, FR-WEB-182
- Files: src/PowerSharp.Export.Web/Assets/player/motion.js, src/PowerSharp.Export.Web/Assets/player/media.js, src/PowerSharp.Export.Web/Assets/player/presenter.js
- Done when: Reduced motion turns transitions into cuts and steps into end states; media actions control slide media after a user gesture; the S key toggles the notes panel when notes are included.
- Tests: tests/PowerSharp.Export.Web.Tests/Html5/PlayerMotionTests.cs with emulated `prefers-reduced-motion`.

### S30.17 — HTML5 page assembly

- Status: todo
- Milestone: M6
- Priority: P1
- Depends on: S30.15, S30.04, S29.08
- Spec: FR-WEB-160, FR-WEB-161, FR-WEB-179, FR-WEB-181, RR-WEB-002
- Story: As a developer, I want `SaveAsHtml5` to produce one self-contained page or a folder with layered slides and the player, so that animated decks can be hosted or mailed as a single file.
- Acceptance criteria:
  1. Layer splitting keeps z-order and the static rendering equals the slide's final state without script.
  2. Single-file pages need no other files.

#### T30.17.01 — Entry points, options and page shell

- Status: done
- Estimate: M
- Depends on: T30.02.01
- Spec: FR-WEB-160, FR-WEB-179
- Files: src/PowerSharp.Export.Web/Html5ExportOptions.cs, src/PowerSharp.Export.Web/Html5Export.cs, src/PowerSharp.Export.Web/Html5/Html5PageWriter.cs
- Done when: Options of spec §3.5 and both overloads exist; the page holds slide sections, semantic layers, styles, timeline data and the player (inline or external); without script slides show their final state.
- Tests: tests/PowerSharp.Export.Web.Tests/Html5/Html5PageWriterTests.cs (single-file self-containment, script-off rendering).

#### T30.17.02 — Animated layer splitting

- Status: done
- Estimate: M
- Depends on: T30.17.01, T30.15.02
- Spec: FR-WEB-161
- Files: src/PowerSharp.Export.Web/Html5/LayerSplitter.cs
- Done when: Each slide's SVG is split into groups per animation target (shape, paragraph, word or letter, from element markers) and static groups between them, preserving z-order.
- Tests: tests/PowerSharp.Export.Web.Tests/Html5/LayerSplitterTests.cs and a visual identity test of the split slide against the unsplit SVG.

#### T30.17.03 — Viewport scaling

- Status: done
- Estimate: S
- Depends on: T30.17.01
- Spec: FR-WEB-181
- Files: src/PowerSharp.Export.Web/Assets/player/viewport.js, src/PowerSharp.Export.Web/Assets/powersharp-html5.css
- Done when: Slides scale to the viewport with letterboxing and re-layout on resize and full screen.
- Tests: resize tests in tests/PowerSharp.Export.Web.Tests/Html5/PlayerViewportTests.cs.

### S30.18 — Markdown structure and export types

- Status: todo
- Milestone: M6
- Priority: P1
- Depends on: S11.01, S38.01, S27.02
- Spec: FR-WEB-230, FR-WEB-232..236, FR-WEB-252, FR-WEB-253, SR-WEB-020, SR-WEB-021
- Story: As a developer feeding decks into documentation or language models, I want Markdown with a clear heading structure and three export types, so that deck content is readable as plain text.
- Acceptance criteria:
  1. Text-only, sequential and visual exports of the fixtures match their goldens.
  2. Output is deterministic and free of trailing whitespace.

#### T30.18.01 — Options, entry points and document skeleton

- Status: done
- Estimate: M
- Depends on: T30.01.01
- Spec: FR-WEB-230, FR-WEB-232, FR-WEB-253, SR-WEB-020
- Files: src/PowerSharp.Export.Web/Markdown/MarkdownExportOptions.cs, src/PowerSharp.Export.Web/Markdown/MarkdownExport.cs, src/PowerSharp.Export.Web/Markdown/MarkdownWriter.cs
- Done when: Options of spec §3.7 exist; `SaveAsMarkdown` and `ToMarkdown` write the deck title, slide headings with fallbacks and block spacing deterministically.
- Tests: tests/PowerSharp.Export.Web.Tests/Markdown/MarkdownWriterTests.cs.

#### T30.18.02 — Paragraphs, breaks and lists

- Status: done
- Estimate: S
- Depends on: T30.18.01
- Spec: FR-WEB-236, FR-WEB-252, SR-WEB-021
- Files: src/PowerSharp.Export.Web/Markdown/MarkdownBlockWriter.cs
- Done when: Paragraphs, hard breaks in the feature-set style, subtitles and nested lists with 4-space indentation and start numbers are written in reading order.
- Tests: tests/PowerSharp.Export.Web.Tests/Markdown/MarkdownBlockWriterTests.cs.

#### T30.18.03 — Export types

- Status: done
- Estimate: S
- Depends on: T30.18.02, T29.02.02
- Spec: FR-WEB-233..235
- Files: src/PowerSharp.Export.Web/Markdown/MarkdownExportTypes.cs
- Done when: `TextOnly`, `Sequential` and `Visual` produce the content of FR-WEB-233 to FR-WEB-235, `Visual` rendering slides through `VisualImages`.
- Tests: tests/PowerSharp.Export.Web.Tests/Markdown/MarkdownExportTypesTests.cs.

### S30.19 — Markdown flavors, inline formatting and escaping

- Status: todo
- Milestone: M6
- Priority: P1
- Depends on: S30.18, S19.07
- Spec: FR-WEB-231, FR-WEB-237, FR-WEB-238, FR-WEB-240, FR-WEB-241, SR-WEB-024
- Story: As a developer targeting a specific Markdown dialect, I want the output to use only constructs my renderer understands, so that pages render correctly on my platform.
- Acceptance criteria:
  1. Each of the 24 flavors uses exactly its feature set from spec §6.11.
  2. Escaping prevents accidental syntax for the escape corpus in every flavor.

#### T30.19.01 — Flavor feature sets

- Status: done
- Estimate: S
- Depends on: T30.18.01
- Spec: FR-WEB-231
- Files: src/PowerSharp.Export.Web/Markdown/MarkdownFlavors.cs
- Done when: Each flavor maps to its `MarkdownFeatureSet` per the table of spec §6.11 and the result reports it.
- Tests: tests/PowerSharp.Export.Web.Tests/Markdown/MarkdownFlavorsTests.cs (table equality for all 24 flavors).

#### T30.19.02 — Inline formatting and links

- Status: done
- Estimate: M
- Depends on: T30.19.01
- Spec: FR-WEB-237, SR-WEB-024
- Files: src/PowerSharp.Export.Web/Markdown/MarkdownInlineWriter.cs
- Done when: Emphasis, strikethrough, underline, super- and subscripts, code spans with the backtick rule, filtered links with titles and autolinks follow the feature set and its fallbacks.
- Tests: tests/PowerSharp.Export.Web.Tests/Markdown/MarkdownInlineWriterTests.cs (per-flavor goldens).

#### T30.19.03 — Escaping

- Status: done
- Estimate: M
- Depends on: T30.19.02
- Spec: FR-WEB-238
- Files: src/PowerSharp.Export.Web/Markdown/MarkdownEscaper.cs
- Done when: CommonMark and Gruber escape sets, line-start markers, table-cell vertical bars and HTML-sensitive characters are escaped per flavor.
- Tests: tests/PowerSharp.Export.Web.Tests/Markdown/MarkdownEscaperTests.cs (escape corpus parsed back with the reference implementation for CommonMark and GFM).

#### T30.19.04 — Math and image sizes

- Status: done
- Estimate: S
- Depends on: T30.19.02
- Spec: FR-WEB-240, FR-WEB-241
- Files: src/PowerSharp.Export.Web/Markdown/MarkdownMathWriter.cs
- Done when: Formulas are written as LaTeX in the flavor's math syntax or as linear text in code spans; image sizes use the flavor's syntax or are omitted.
- Tests: tests/PowerSharp.Export.Web.Tests/Markdown/MarkdownMathWriterTests.cs.

### S30.20 — Markdown tables, pictures, notes, comments and options

- Status: todo
- Milestone: M6
- Priority: P1
- Depends on: S30.18, S29.07
- Spec: FR-WEB-239, FR-WEB-242..251, SR-WEB-022, SR-WEB-023
- Story: As a developer, I want tables, pictures, charts, notes and comments in Markdown with control over line endings, spaces and numbering, so that the output fits my pipeline.
- Acceptance criteria:
  1. Tables, charts and SmartArt render as tables and lists in GFM viewers.
  2. Every option of spec §3.7 changes the output as specified.

#### T30.20.01 — Tables, charts and SmartArt

- Status: done
- Estimate: M
- Depends on: T30.19.03
- Spec: FR-WEB-239, FR-WEB-251, SR-WEB-022
- Files: src/PowerSharp.Export.Web/Markdown/MarkdownTableWriter.cs
- Done when: Pipe tables with alignment rows, merged-cell flattening (`PS3017`), cell line breaks, HTML or line fallbacks, chart data tables and SmartArt lists are written.
- Tests: tests/PowerSharp.Export.Web.Tests/Markdown/MarkdownTableWriterTests.cs.

#### T30.20.02 — Pictures and the image-saving callback

- Status: done
- Estimate: S
- Depends on: T30.18.03, T27.02.03
- Spec: FR-WEB-249, FR-WEB-250, SR-WEB-023
- Files: src/PowerSharp.Export.Web/Markdown/MarkdownImageWriter.cs
- Done when: Raster and SVG pictures call `ImageSaving` with their context; returned links are used after scheme checks; otherwise images are saved under `ImagesFolder` with hashed names and linked with `BaseUrl`; alternate text is escaped.
- Tests: tests/PowerSharp.Export.Web.Tests/Markdown/MarkdownImageWriterTests.cs (callback replace, default save, SVG flag).

#### T30.20.03 — Notes, comments, hidden slides and numbers

- Status: done
- Estimate: S
- Depends on: T30.18.02
- Spec: FR-WEB-242..245
- Files: src/PowerSharp.Export.Web/Markdown/MarkdownSlideExtras.cs
- Done when: Notes and comments become blockquotes, hidden slides are included and marked only on request, and slide-number lines follow `SlideNumberFormat`.
- Tests: tests/PowerSharp.Export.Web.Tests/Markdown/MarkdownSlideExtrasTests.cs.

#### T30.20.04 — Spaces, empty lines and line endings

- Status: done
- Estimate: S
- Depends on: T30.18.02
- Spec: FR-WEB-246..248
- Files: src/PowerSharp.Export.Web/Markdown/MarkdownTextPostProcessor.cs
- Done when: Repeated-space handling, empty-line removal and the three line-ending styles apply to all output including code blocks and tables.
- Tests: tests/PowerSharp.Export.Web.Tests/Markdown/MarkdownTextPostProcessorTests.cs (each mode on runs of 2 to 5 spaces, entity versus U+00A0 per flavor).

#### T30.20.05 — The profile PowerSharpRoundTrip

- Status: done
- Priority: P2
- Estimate: M
- Depends on: T30.20.04
- Spec: FR-ENH-065, FR-WEB-256
- Files: src/PowerSharp.Export.Web/Markdown/MarkdownExportOptions.cs, src/PowerSharp.Import.Markdown/Highlighting/CodeLanguageTags.cs, src/PowerSharp.Export.Web/Markdown/MarkdownRoundTripWriter.cs
- Done when: The profile writes what the Markdown importer reads back: layouts and notes as comments, fenced code with its language, and formulas with `$$`; and what it cannot write is reported.
- Tests: tests/PowerSharp.Export.Web.Tests/Markdown/MarkdownRoundTripWriterTests.cs.

### S30.21 — LLM-friendly Markdown profile

- Status: todo
- Milestone: M6
- Priority: P1
- Depends on: S30.20
- Spec: FR-WEB-254, FR-WEB-255, FR-WEB-346
- Story: As an AI developer, I want a prefix-stable Markdown view of a deck with refs, so that prompt caches stay valid and model answers can cite slides and shapes.
- Acceptance criteria:
  1. The profile writes refs, hashed image names and no totals.
  2. The prefix-stability property test passes for random decks.

#### T30.21.01 — Profile writer

- Status: done
- Estimate: S
- Depends on: T30.20.03
- Spec: FR-WEB-254
- Files: src/PowerSharp.Export.Web/Markdown/LlmMarkdownProfile.cs
- Done when: The profile forces the Default feature set, LF, refs as HTML comments for slides and shapes, `## Slide <n>: <title>` headings, hashed image names and data-table charts, and omits counts and trailing summaries.
- Tests: tests/PowerSharp.Export.Web.Tests/Markdown/LlmMarkdownProfileTests.cs (golden output).

#### T30.21.02 — Prefix-stability property test

- Status: done
- Estimate: S
- Depends on: T30.21.01
- Spec: FR-WEB-255, TR-WEB-008
- Files: tests/PowerSharp.Export.Web.Tests/Markdown/PrefixStabilityTests.cs
- Done when: Random decks with slides appended, removed after k or edited after k keep the output up to the end of slide k byte-identical.
- Tests: The property test with 1,000 generated cases and a fixed seed.

### S30.22 — Frame generator and animation players

- Status: todo
- Milestone: M6
- Priority: P1
- Depends on: S20.19, S20.20, S24.01, S25.01
- Spec: FR-WEB-320..331, RR-WEB-005
- Story: As a developer producing video frames or previews, I want rendered frames of slides, transitions and animations as an async stream, so that I can encode videos or check animations without a player.
- Acceptance criteria:
  1. Frames follow chapter 20's timing exactly and render bit-identically to the per-time display lists.
  2. Memory stays at two frames; cancellation stops promptly.

#### T30.22.01 — Rendered frames over timeline frames

- Status: done
- Estimate: M
- Depends on: none
- Spec: FR-WEB-320, FR-WEB-321, FR-WEB-324, FR-WEB-325
- Files: src/PowerSharp.Rendering/Animation/FrameGenerator.cs, src/PowerSharp.Rendering/Animation/RenderedFrame.cs, src/PowerSharp.Rendering/Animation/FrameGenerationOptions.cs
- Done when: Options map onto `FrameEnumerationOptions` and `TimelineOptions`; `PresentationTimeline.EnumerateFrames` drives the schedule with the final holds of spec §6.16; phases, times, durations and `SameAsPrevious` are reported; `MaxFrames` is checked before the first frame (`PS3020`).
- Tests: tests/PowerSharp.Rendering.Tests/Animation/FrameGeneratorTests.cs (frame counts and times for fixture timings, phase assignment, limit).

#### T30.22.02 — Rendering frames lazily

- Status: done
- Estimate: M
- Depends on: T30.22.01
- Spec: FR-WEB-322, FR-WEB-323, FR-WEB-329, FR-WEB-331, RR-WEB-005
- Files: src/PowerSharp.Rendering/Animation/FrameRenderer.cs
- Done when: Each timeline state becomes a display list through scene construction and, for `Images`, a pooled raster image returned on `Dispose`; generation is lazy with at most two frames alive; sync and async enumerations are identical; video frames show posters.
- Tests: tests/PowerSharp.Rendering.Tests/Animation/FrameRendererTests.cs (bit identity with per-time rendering, allocation and memory checks, cancellation).

#### T30.22.03 — Transition frames

- Status: done
- Estimate: S
- Depends on: T30.22.02
- Spec: FR-WEB-326
- Files: src/PowerSharp.Rendering/Animation/TransitionFrameRenderer.cs
- Done when: Transition frames are rendered from `TransitionComposer.Compose` with the outgoing final and incoming initial display lists at the frame's progress.
- Tests: tests/PowerSharp.Rendering.Tests/Animation/TransitionFrameRendererTests.cs.

#### T30.22.04 — Slide animation players

- Status: done
- Estimate: S
- Depends on: T30.22.02
- Spec: FR-WEB-327, FR-WEB-328
- Files: src/PowerSharp.Rendering/Animation/SlideAnimationPlayer.cs
- Done when: Players wrap `SlideTimeline`, report duration and step starts, and return display lists or rendered frames for clamped times; `CreatePlayers` returns one per selected slide.
- Tests: tests/PowerSharp.Rendering.Tests/Animation/SlideAnimationPlayerTests.cs.

#### T30.22.05 — Frames export format

- Status: done
- Estimate: S
- Depends on: T30.22.02, T27.02.03
- Spec: FR-WEB-330
- Files: src/PowerSharp.Export.Web/Frames/FramesExport.cs
- Done when: The `frames` format writes `frames/frame-<index:D6>.png` and a `frames.json` manifest through the export output.
- Tests: tests/PowerSharp.Export.Web.Tests/Frames/FramesExportTests.cs (manifest contents and file names).

### S30.23 — Animated GIF

- Status: todo
- Milestone: M6
- Priority: P1
- Depends on: S30.22, T25.07.04
- Spec: FR-WEB-300..308, SR-WEB-060, SR-WEB-061, RR-WEB-004
- Story: As a marketer, I want a deck exported as an animated GIF with transitions and timings, so that I can share it where only images are allowed.
- Acceptance criteria:
  1. GIFs decode in the chapter 14 decoder and in browsers with the expected timing and looping.
  2. Optimized and unoptimized encodings composite to identical frames.

#### T30.23.01 — GIF container writer

- Status: done
- Estimate: M
- Depends on: none
- Spec: FR-WEB-300, SR-WEB-060, SR-WEB-061
- Files: src/PowerSharp.Export.Web/Gif/GifAnimationWriter.cs
- Done when: Header, logical screen descriptor, global or local color tables, the NETSCAPE2.0 loop extension, graphic control extensions, image descriptors and the trailer are written around LZW data from the chapter 25 GIF encoder.
- Tests: tests/PowerSharp.Export.Web.Tests/Gif/GifAnimationWriterTests.cs (block-level byte goldens).

#### T30.23.02 — Frame schedule and delays

- Status: done
- Estimate: S
- Depends on: T30.23.01
- Spec: FR-WEB-301..303
- Files: src/PowerSharp.Export.Web/Gif/GifFramePlanner.cs, src/PowerSharp.Export.Web/Gif/GifExportOptions.cs
- Done when: Frames come from the frame generator at `TransitionFramesPerSecond` with holds; delays use cumulative centisecond rounding with a 2 cs minimum; null frame sizes follow the 1,280 px rule and explicit sizes letterbox.
- Tests: tests/PowerSharp.Export.Web.Tests/Gif/GifFramePlannerTests.cs (total-duration error under 1 cs, minimum delay).

#### T30.23.03 — Quantization, palettes and dithering

- Status: done
- Estimate: M
- Depends on: T30.23.01
- Spec: FR-WEB-304, FR-WEB-306, FR-WEB-308
- Files: src/PowerSharp.Export.Web/Gif/GifQuantizer.cs
- Done when: Deterministic quantization to at most 256 colors (255 with transparency), global and per-frame palettes and deterministic Floyd–Steinberg dithering are implemented.
- Tests: tests/PowerSharp.Export.Web.Tests/Gif/GifQuantizerTests.cs (determinism, palette sizes, SSIM of RR-WEB-004 on fixtures).

#### T30.23.04 — Frame optimization and size limit

- Status: done
- Estimate: S
- Depends on: T30.23.03, T30.23.02
- Spec: FR-WEB-305, FR-WEB-307
- Files: src/PowerSharp.Export.Web/Gif/GifFrameOptimizer.cs, src/PowerSharp.Export.Web/Gif/GifExport.cs
- Done when: Changed-rectangle frames with transparency and frame merging (including `SameAsPrevious`) are written; output above the export byte limit fails with `PS3019`.
- Tests: tests/PowerSharp.Export.Web.Tests/Gif/GifFrameOptimizerTests.cs (composited frames equal unoptimized ones).

#### T30.23.05 — MaxExportBytes as a resource limit

- Status: done
- Estimate: S
- Depends on: T30.23.04
- Spec: FR-WEB-307
- Files: src/PowerSharp.Primitives/Limits/ResourceLimits.cs, src/PowerSharp.Export.Web/Gif/GifExport.cs, src/PowerSharp.Export.Svg/SvgDocumentWriter.cs
- Done when: `ResourceLimits.MaxExportBytes` exists with a default of 256 MiB, and the GIF, SVG and EMF exports read it in place of their constants.
- Tests: tests/PowerSharp.Export.Web.Tests/Gif/GifExportTests.cs and the limit tests of the SVG export set a small limit.

### S30.24 — XAML export

- Status: todo
- Milestone: M6
- Priority: P2
- Depends on: S28.03, S28.04, S28.06
- Spec: FR-WEB-280..284, RR-WEB-006
- Story: As a WPF developer, I want slides as XAML canvases with fonts and images alongside, so that I can show slides natively in desktop apps.
- Acceptance criteria:
  1. Every corpus slide exports to well-formed XAML that WPF loads.
  2. Rendering matches the XPS output within RR-WEB-006.

#### T30.24.01 — XAML page writer

- Status: done
- Estimate: M
- Depends on: none
- Spec: FR-WEB-280, FR-WEB-281, FR-WEB-284
- Files: src/PowerSharp.Export.Web/Xaml/XamlExport.cs, src/PowerSharp.Export.Web/Xaml/XamlExportOptions.cs, src/PowerSharp.Export.Web/Xaml/XamlPageWriter.cs
- Done when: Pages are WPF canvases with the presentation and `x:` namespaces and a DIP scale transform, using the XPS markup writer without XPS-only attributes (links omitted with `PS3018`), written per page through the export output.
- Tests: tests/PowerSharp.Export.Web.Tests/Xaml/XamlPageWriterTests.cs (golden markup, namespace checks).

#### T30.24.02 — Text, fonts and images

- Status: done
- Estimate: S
- Depends on: T30.24.01
- Spec: FR-WEB-282, FR-WEB-283
- Files: src/PowerSharp.Export.Web/Xaml/XamlResourceWriter.cs
- Done when: `Glyphs` text with unobfuscated subset fonts (outlines for non-embeddable fonts) or outline paths, and images as relative files with natural-size viewboxes, are written.
- Tests: tests/PowerSharp.Export.Web.Tests/Xaml/XamlResourceWriterTests.cs.

#### T30.24.03 — WPF load check

- Status: todo
- Estimate: S
- Depends on: T30.24.02
- Spec: RR-WEB-006, TR-WEB-012
- Files: tests/PowerSharp.Export.Web.Tests/Visual/XamlWpfTests.cs
- Done when: On the Windows runner (when approved), each exported page loads with `XamlReader` and renders within RR-WEB-006 of the XPS rendering.
- Tests: The WPF tests themselves.

### S30.25 — AI surface: web format parameters

- Status: todo
- Milestone: M6
- Priority: P1
- Depends on: T27.22.02, T27.22.03, S30.02, S30.17, S30.18
- Spec: FR-WEB-340..343, FR-WEB-346, FR-WEB-348, FR-WEB-399
- Story: As an AI agent, I want to export HTML, HTML5, Markdown, XAML, GIF and frames through the same request with every safe option, so that I can publish decks in any web format.
- Acceptance criteria:
  1. Every option except hooks, trusted HTML and custom engines is reachable.
  2. Code-carrying fields are refused with `PSA3004`; SWF requests get the chapter 37 hint.

#### T30.25.01 — Format objects and mapping

- Status: done
- Estimate: M
- Depends on: T27.22.06
- Spec: FR-WEB-340, FR-WEB-348
- Files: src/PowerSharp.Export.Web/Requests/WebExportRequests.cs, src/PowerSharp.Export.Web/Requests/WebRequestMapper.cs, src/PowerSharp.Conversion/Export/ExportFormatCatalog.cs
- Done when: The objects of spec §12.1 map to their options with ranges and JSON Pointers, a coverage test fails when an option has no field, and the format catalog lists the web formats with media types.
- Tests: tests/PowerSharp.Export.Web.Tests/Requests/WebRequestMapperTests.cs.

#### T30.25.02 — Templates, CSS and attributes from requests

- Status: todo
- Estimate: S
- Depends on: T30.25.01, T30.12.03
- Spec: FR-WEB-341..343
- Files: src/PowerSharp.Export.Web/Requests/WebRequestValidator.cs
- Done when: Template overrides compile with the safe engine (`PSA3001` with positions), CSS is sanitized, shape attributes are validated (`PSA3002`), and hook, script, trusted-HTML and engine fields fail with `PSA3004`.
- Tests: tests/PowerSharp.Export.Web.Tests/Requests/WebRequestValidatorTests.cs.

#### T30.25.03 — Inline Markdown results and SWF refusal

- Status: todo
- Estimate: XS
- Depends on: T30.25.01
- Spec: FR-WEB-346, FR-WEB-399
- Files: src/PowerSharp.Export.Web/Requests/InlineMarkdownResult.cs
- Done when: Markdown with an inline output returns the text up to 1 MiB in the result; `swf` requests fail with `PSA2701` and the hint pointing to HTML5.
- Tests: tests/PowerSharp.Export.Web.Tests/Requests/InlineMarkdownResultTests.cs.

### S30.26 — AI surface: read-only requests and preflight

- Status: todo
- Milestone: M6
- Priority: P1
- Depends on: S30.10, S30.22, S38.05
- Spec: FR-WEB-344, FR-WEB-345, FR-WEB-347, TR-WEB-014
- Story: As an AI agent, I want text-to-HTML conversion, animation frame renders and web preflight findings, so that I can reuse slide text and check animations and web readiness myself.
- Acceptance criteria:
  1. `convertTextToHtml` and `renderAnimationFrames` validate and answer as specified.
  2. PSL3001–PSL3006 have positive and negative fixtures; PSL3002's suggested operation clears it.

#### T30.26.01 — convertTextToHtml

- Status: done
- Estimate: S
- Depends on: T30.10.04
- Spec: FR-WEB-344
- Files: src/PowerSharp.Export.Web/Requests/ConvertTextToHtmlRequest.cs
- Done when: Text-shape and paragraph-range refs resolve, options map to `TextToHtmlOptions`, the fragment returns in `text` with encoding and byte length, and targets without text fail with `PSA3005`.
- Tests: tests/PowerSharp.Export.Web.Tests/Requests/ConvertTextToHtmlRequestTests.cs.

#### T30.26.02 — renderAnimationFrames

- Status: done
- Estimate: S
- Depends on: T30.22.04
- Spec: FR-WEB-345
- Files: src/PowerSharp.Export.Web/Requests/RenderAnimationFramesRequest.cs
- Done when: Up to 16 times or click steps render with the vision budget and marks of chapter 38; invalid values fail with `PSA3006`.
- Tests: tests/PowerSharp.Export.Web.Tests/Requests/RenderAnimationFramesRequestTests.cs (budget honoured, mark maps present).

#### T30.26.03 — Web preflight rules

- Status: done
- Estimate: M
- Depends on: T27.23.01
- Spec: FR-WEB-347
- Files: src/PowerSharp.Export.Web/Lint/AnimationFallbackRule.cs, src/PowerSharp/Agent/Lint/Export/UnsupportedTransitionRule.cs, src/PowerSharp/Agent/Lint/Export/OfflineMediaRule.cs, src/PowerSharp/Agent/Lint/Export/MarkdownFlavorRule.cs, src/PowerSharp.Export.Web/Lint/GifBudgetRule.cs, src/PowerSharp.Export.Web/Lint/WebFontFallbackRule.cs, docs/codes/PS30xx.md, docs/codes/PSA30xx.md, docs/codes/PSL30xx.md
- Done when: PSL3001–PSL3006 run under the web profiles with the shared rules, PSL3002 suggests `setTransition`, and every chapter 30 code has a catalog entry.
- Tests: tests/PowerSharp.Export.Web.Tests/Lint/WebPreflightRuleTests.cs.

### S30.27 — Browser, validation and security testing

- Status: todo
- Milestone: M6
- Priority: P1
- Depends on: T30.11.01, T30.11.02, T30.11.03, S30.16, S36.04
- Spec: TR-WEB-001..006, TR-WEB-008..011, TR-WEB-013, RR-WEB-001..004
- Story: As a maintainer, I want web outputs validated, rendered and attacked in real browsers, so that regressions and injection bugs are caught before release.
- Acceptance criteria:
  1. Nu Html Checker, browser visual, timing and Markdown reference checks run nightly.
  2. The XSS corpus never runs script in any browser.

#### T30.27.01 — HTML validation and snapshots

- Status: in-progress (snapshots and the own checks of HTML pass over the corpus; the Nu Html Checker is not on this computer)
- Estimate: S
- Depends on: none
- Spec: TR-WEB-001..003
- Files: tests/PowerSharp.Conformance/Web/HtmlValidationTests.cs, tests/PowerSharp.Export.Web.Tests/Snapshots/HtmlSnapshotTests.cs
- Done when: Every corpus export validates with the Nu Html Checker CI tool and fixture layouts match their golden HTML.
- Tests: The validation and snapshot tests themselves.

#### T30.27.02 — Browser visual and HTML5 timing tests

- Status: done
- Estimate: M
- Depends on: none
- Spec: TR-WEB-005, TR-WEB-006, RR-WEB-001..003
- Files: tests/PowerSharp.Export.Web.Tests/Visual/WebVisualTests.cs, tests/PowerSharp.Export.Web.Tests/Visual/Html5TimingTests.cs
- Done when: Static pages and HTML5 states render in three browsers against the raster and timeline references, using Playwright's virtual clock for timing.
- Tests: The visual and timing tests with per-slide reports.

#### T30.27.03 — Markdown reference parsing

- Status: in-progress (the structure check passes with the parser of the repository; cmark-gfm is not on this computer)
- Estimate: S
- Depends on: none
- Spec: TR-WEB-008
- Files: tests/PowerSharp.Conformance/Web/MarkdownReferenceTests.cs
- Done when: CommonMark and GFM outputs are parsed by the reference implementation CI tool and the resulting HTML structure matches the expected headings, lists, tables and links.
- Tests: The reference tests over all fixture decks.

#### T30.27.04 — GIF and frame conformance

- Status: done
- Estimate: S
- Depends on: none
- Spec: TR-WEB-010, TR-WEB-011, RR-WEB-004
- Files: tests/PowerSharp.Conformance/Web/GifConformanceTests.cs
- Done when: Exported GIFs decode in the chapter 14 decoder and a browser with expected duration and loops; frame outputs pass the count, timing and determinism checks.
- Tests: The conformance tests themselves.

#### T30.27.05 — Security corpus in browsers

- Status: done
- Estimate: M
- Depends on: none
- Spec: TR-WEB-013
- Files: tests/PowerSharp.Export.Web.Tests/Visual/WebSecurityTests.cs, corpus/security/web-xss/README.md
- Done when: Decks carrying XSS payloads in text, alternate text, links, notes, comments, names and template models are exported in every web format and opened in three browsers with dialog, console and CSP-violation listeners; any script execution or violation fails the test.
- Tests: The security tests themselves.

### S30.28 — Performance

- Status: todo
- Milestone: M6
- Priority: P2
- Depends on: S30.17, S30.21, S30.23
- Spec: NFR-WEB-001..009
- Story: As a server developer, I want web exports fast and compact, so that decks can be published on demand.
- Acceptance criteria:
  1. NFR-WEB-001 to NFR-WEB-009 are measured nightly with regression gates.
  2. The AOT smoke app exports HTML, Markdown and GIF with zero warnings.

#### T30.28.01 — Web export benchmarks

- Status: done
- Estimate: M
- Depends on: none
- Spec: NFR-WEB-001, NFR-WEB-002, NFR-WEB-004..006, NFR-WEB-008, NFR-WEB-009
- Files: benchmarks/PowerSharp.Benchmarks/Web/WebExportBenchmarks.cs
- Done when: HTML, HTML5, Markdown, frame and GIF throughput, template rendering speed and page weight are measured nightly with a 10% regression gate.
- Tests: The nightly benchmark run.

#### T30.28.02 — Player performance

- Status: done
- Estimate: S
- Depends on: none
- Spec: NFR-WEB-003
- Files: tests/PowerSharp.Export.Web.Tests/Visual/PlayerPerformanceTests.cs
- Done when: Step latency and frame rate for a 20-layer slide are measured in Chromium through Playwright tracing and gated.
- Tests: The performance tests themselves.

#### T30.28.03 — AOT smoke

- Status: done
- Estimate: XS
- Depends on: none
- Spec: NFR-WEB-007
- Files: tests/PowerSharp.Aot.Smoke/WebSmoke.cs
- Done when: The AOT smoke app exports HTML, HTML5, Markdown and GIF with zero trim and AOT warnings on Tier 1 RIDs.
- Tests: The AOT smoke job.

### S30.29 — Documentation and samples

- Status: todo
- Milestone: M6
- Priority: P2
- Depends on: S30.14, S30.21
- Spec: IR-WEB-001, FR-WEB-207, FR-WEB-254
- Story: As a developer, I want guides for every web format, the template language and the LLM Markdown profile, so that I can adopt them quickly and safely.
- Acceptance criteria:
  1. Guides cover each format, accessibility defaults, the template language and security guidance for hooks.
  2. Samples build and run in CI.

#### T30.29.01 — Web export guides

- Status: done
- Estimate: M
- Depends on: none
- Spec: IR-WEB-001, FR-WEB-207
- Files: docs/guides/html-export.md, docs/guides/html5-export.md, docs/guides/web-templates.md, docs/guides/markdown-export.md, docs/guides/gif-and-frames.md
- Done when: Guides explain layouts, the semantic layer, fonts, media, hooks and their safety, the template language with examples, Markdown flavors and the LLM profile, GIF options and the frame generator.
- Tests: Docs link checker and snippet compilation.

#### T30.29.02 — Samples

- Status: todo
- Estimate: S
- Depends on: none
- Spec: IR-WEB-001, FR-WEB-254
- Files: samples/WebExport/Html/Program.cs, samples/WebExport/Html5/Program.cs, samples/WebExport/Markdown/Program.cs, samples/WebExport/Gif/Program.cs, samples/WebExport/Templates/Program.cs
- Done when: Samples publish a deck as HTML and HTML5, write LLM-profile Markdown, export a GIF, and render a custom template set.
- Tests: CI builds and runs each sample and validates the HTML outputs.
