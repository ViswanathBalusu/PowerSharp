# Accessibility fixtures

The decks are made in code, so that they need no file and no font of the computer: `tests/PowerSharp.Export.Web.Tests/Visual/AccessibleDeck.cs` has one deck with everything that has a role in a page: titles,
a list, a link with a screen tip, a table with a header row, a described picture, chart and group, a decorative shape, a text in another language, sections, notes and comments, and a slide without a title.

| Check | Where |
|---|---|
| axe-core with the rules of WCAG 2.2 A and AA, in Chromium, Firefox and WebKit, over every layout (T30.11.04, FR-WEB-038, TR-WEB-004) | `tests/PowerSharp.Export.Web.Tests/Visual/AccessibilityTests.cs` |
| The checker of this repository for language, alternative texts, headings, table headers and contrast, over the deck and the corpus (T35.13.02, NFR-NFR-212) | `tests/PowerSharp.Conformance/Accessibility/` |

Both checks have pages with faults that they have to find. axe-core is a development package of `apps/web`, whose lock file pins it: run `npm ci --ignore-scripts` there, or name another copy with
`POWERSHARP_AXE`. Without it or without a browser the tests are inconclusive.
