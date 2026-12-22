# Default master and layouts — proposal for review

**Status:** proposal; the owner has not reviewed it. It covers what `Presentation.Create()` gives (spec 07 FR-DOM-320, FR-DOM-321). Colors and fonts are in [default-theme.md](default-theme.md).
**One place to change it:** `src/PowerSharp/Resources/DefaultTemplate/`: `presentation.xml`, `slideMaster1.xml`, `slideLayout1.xml` to `slideLayout11.xml`, `layout-types.xml`, `notesMaster1.xml` and `handoutMaster1.xml`. The text styles are in `src/PowerSharp/Resources/Defaults/TextStyles.xml`. The code repeats no size, position or text of these files.

## What to decide

| # | Question | Proposed | Easy alternatives |
|---|---|---|---|
| 1 | Titles left aligned, at the bottom of their box | Yes: a one-line and a two-line title both end at the same distance from the content | Center them in `titleStyle` of `TextStyles.xml` |
| 2 | One accent bar on Title Slide and Section Header, nothing on the others | Yes | Remove the two shapes |
| 3 | Bullets in the text color, a dot and a dash in turn | Yes | Add `a:buClr` with `accent1` to `bodyStyle` of `TextStyles.xml` |
| 4 | Prompts "Add a title", "Add text" … | Yes; `CreateOptions.PromptTexts` replaces them | Other wording |

## Grid

The slide is 13.333 × 7.5 in (12192000 × 6858000 EMU); notes pages are 7.5 × 10 in.

| Part | EMU | Inches |
|---|---|---|
| Margins left and right | 609600 | 0.667 |
| 12 columns, each | 704850 | 0.771 |
| Gap between columns | 228600 | 0.25 |
| Title: top, height | 381000, 1066800 | 0.417, 1.167 |
| Body: top, height | 1600200, 4419600 | 1.75, 4.833 |
| Footer row: top, height | 6248400, 304800 | 6.833, 0.333 |

Text boxes have no left and right inset, so text lines up with the edges of pictures and tables. The footer row holds the date (3 columns), the footer (6) and the slide number (3).

## Layouts

| # | Name | `type` | Content placeholders, in columns |
|---|---|---|---|
| 1 | Title Slide | `title` | Centered-title and subtitle types, left aligned, beside a vertical accent bar |
| 2 | Title and Content | `obj` | Title; content 1–12 |
| 3 | Section Header | `secHead` | Title 1–8, accent bar, text 1–8 |
| 4 | Two Content | `twoObj` | Title; content 1–6 and 7–12 |
| 5 | Comparison | `twoTxTwoObj` | Title; a heading and content in 1–6 and in 7–12 |
| 6 | Title Only | `titleOnly` | Title |
| 7 | Blank | `blank` | None |
| 8 | Content with Caption | `objTx` | Title and text 1–4; content 5–12 |
| 9 | Picture with Caption | `picTx` | Picture 1–8; title and text 9–12 |
| 10 | Title and Vertical Text | `vertTx` | Title; vertical text 1–12 |
| 11 | Vertical Title and Text | `vertTitleAndTx` | Vertical text 1–9; vertical title 10–12 |

Every layout also has the date, footer and slide number.

## Templates of the other layout types

`Layouts.Add(type, name)` takes its placeholders from a template for each of the 36 layout types. The 11 types above use their default layout without its decoration; the other 25 are in `layout-types.xml`, on the same grid: halves of 6 columns, quarters of 2095500 EMU height with the 0.25 in gap, and for vertical titles the split of layout 11. Every template has the date, footer and slide number; `cust` has a title besides them, and `objOnly` one content box without a title. Text and content boxes have the team prompts; table, chart, diagram, clip art and media boxes have none, so the application shows its own.

## Notes and handout masters

They are made when first needed (`notesMaster1.xml`, `handoutMaster1.xml`), not by `Presentation.Create()`. Each has a copy of the default theme of its own, so both are light unless that theme is changed. The page is 7.5 × 10 in with margins of 0.5 in; another notes size stretches the frames in proportion. Footer items are 12 pt in the second text color.

| Part | Top, height (EMU) | Across |
|---|---|---|
| Header, date | 304800, 304800 | Half the width each |
| Slide image (notes only), 16:9 with a thin outline | 838200, 3343275 | Full width |
| Notes text (notes only) | 4419600, 3962400 | Full width |
| Footer, page number | 8534400, 304800 | Half the width each |

The notes text is 12 pt on every level, each level 0.5 in further in (`notesStyle` in `TextStyles.xml`).

## Text sizes

Title 44 pt in the heading font. Body levels 28, 24, 20, then 18 pt, in the body font, each hanging by 0.25 in and 0.5 in further in than the last. Other text 18 pt. These values of spec 11 section 6.1.8 are in `TextStyles.xml`, not in the master. Captions, subtitles and comparison headings set their own sizes in their layout.

## Authorship

The PowerSharp contributors wrote every part from scratch from the public ECMA-376 schemas and the project's own spec. No name, color, geometry or text comes from an Office or third-party template or from a product file (ADR-0006). The layout names and types are those of spec 07 section 6.12. The files are under the MIT license of the repository.
