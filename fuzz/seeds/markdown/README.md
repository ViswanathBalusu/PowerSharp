# Seeds of the Markdown targets

The corpus of the fuzz targets `markdown`, `markdown-blocks`, `markdown-inlines` and `markdown-link-references`
(`fuzz/PowerSharp.Fuzz/Targets/MarkdownTargets.cs`, T40.37.02, FR-ENH-401). 716 seeds, each at most 4096 bytes (the engine cuts inputs to that
length), named after the first 16 hexadecimal characters of the SHA-256 of their content ([layout](../README.md)).

| Source | Seeds | What |
|---|---|---|
| Specification examples | 680 | Every example of the CommonMark Spec 0.31.2 (652) and of the extension sections of the GFM Spec 0.29-gfm (28) that fits the length: the `markdown` field of `tests/PowerSharp.Import.Markdown.Tests/Conformance/SpecExamples/*.json`, unchanged. |
| Deck syntax | 5 | The input of the Markdown-to-deck import of spec 40 section 4.4 (FR-ENH-061..064): front matter, slide splitting on `---` and on headings, `<!-- layout: -->` and `<!-- notes: -->` directives, `$$` math and fenced code. |
| Pathological inputs | 31 | The shapes of the reference implementations' suites, as in `Parsing/PathologicalInputTests.cs`, and the limits of `MarkdownLimits`: block quotes and list markers nested 70 and 300 deep (limit 64), 70 nested links, 1,500 unclosed `[` and 1,000 unclosed `![`, runs of `*`, `_` and `~` delimiters, backtick runs of every length up to 60 and a run of 4,000, unclosed `<`, `<!--` and `<url`, character references and backslash runs, 200 link reference definitions and 600 unclosed ones, extended autolinks, a table of 1,001 columns (over the limit of 1,000) and one of 600 rows, 1,500 setext candidate lines, 1,000 fence lines, tabs and spaces, 4,000 blank lines, 1,000 thematic break candidates, task list items, and a NUL byte with a lone carriage return. |

The seed files are copies of their sources. The specification examples are CC BY-SA 4.0 (CommonMark Spec by John MacFarlane, GFM Spec by
GitHub), see `tests/PowerSharp.Import.Markdown.Tests/Conformance/LICENSE.md`; they are test data and are not part of any package.

## Rebuilding

Write the sources as files (the spec examples from the JSON files, the pathological inputs generated from the shapes above), then:

```bash
dotnet run --project fuzz/PowerSharp.Fuzz -c Release -- seeds markdown --from <folder> --no-distill --no-minimize --max-seeds 1000
```

Distilling by behaviour signature would keep 12 of the 716 (the signature of the Markdown targets is the node count and the outcome, which
cannot tell two syntax constructs apart), and minimizing would cut each example down to whatever keeps its node-count bucket, so both are off:
the corpus is the specification and the pathological shapes, not their shadow.

`Seeds_TheCorpusHoldsEverySpecificationExample` in `tests/PowerSharp.Import.Markdown.Tests/FuzzSmokeTests.cs` fails when a specification
example is missing from this folder.
