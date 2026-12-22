# Imported slides

Slides that `Importer.ImportSlides` copied between decks (T07.14.07, TR-DOM-008). No deck is committed: `ImporterConformanceTests`
builds its matrix through the public API and imports every deck of PowerPoint in the corpus (`team-authored/`), each once with
`MatchDestination` and once with `KeepSourceFormatting`, into a new presentation.

| Measured on 2026-12-22 | Result |
|---|---|
| Tool | PowerPoint 16.0 build 20625, 32-bit (Office Home & Business 2019, retail), opened through automation without a window |
| Decks | 101 decks of the corpus, 202 results |
| Opened without an error | 198 results |
| Refused (0x80070570) | 4 results of `placeholder-patched-cameo` and `placeholder-patched-layout-header-slide-image`; PowerPoint refuses the two source decks as well (chapter 07, open question 19) |

What the comparison with PowerPoint found (the same build, slides inserted with `Slides.InsertFromFile`, then the design of the source assigned):

- Without the source formatting PowerPoint keeps the master of the target and matches layouts by their name; new slides get IDs above the
  highest one; comments, notes and links between the inserted slides stay, and sections of the source are not brought.
- With the source formatting PowerPoint adds the master with all of its layouts. The importer adds the layouts that the slides use (section 6.7).
- A part `authors.xml` in which an author has no `userId` or no `providerId` makes PowerPoint refuse the file, so both are always written.

LibreOffice 26.8.3.1 converted all 202 results to PDF (headless, a fresh profile), the four that PowerPoint refuses included.
