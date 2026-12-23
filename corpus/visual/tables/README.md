# Table reference decks and renders

`New-TableDecks.ps1` makes them in PowerPoint 16.0, build 20625, 32-bit, from an Office Home & Business 2019 retail installation. License MIT, author PowerSharp team, personal information removed. Nothing of it is in git (docs/testing/corpus.md); the corpus store holds the files with these manual tags.

| File | Tag | Content |
|---|---|---|
| `builtin-styles.pptx` | `feature:table-render-styles` | One slide per built-in style with eight tables: default flags, each single flag, all flags |
| `builtin-styles-renders.zip` | `feature:table-render-styles-reference` | `slide<n>.png`, PowerPoint's export at 1280 x 720 |
| `builtin-styles-notext.pptx` | `feature:table-render-chrome` | The same slides with empty cells, for fills and borders without glyphs |
| `builtin-styles-notext-renders.zip` | `feature:table-render-chrome-reference` | Their exports |
| `row-growth.pptx` | `feature:table-row-growth` | Long text, spans, vertical text and empty rows. Every row asks for 10 points; the name of each table holds the heights that PowerPoint reports |
| `borders-text.pptx` | `feature:table-render-borders-text` | Borders, diagonals, anchors, vertical text, an overflowing word, transparency, right to left |
| `borders-text-notext.pptx` | `feature:table-render-borders-notext` | The same slides with every cell emptied, made by `New-TextlessTwin.ps1`: a picture with text minus the one without is the text alone |
| `borders-text-notext-renders.zip` | `feature:table-render-borders-notext-reference` | Their exports |
| `borders-text-renders.zip` | `feature:table-render-borders-text-reference` | The exports of its slides |
