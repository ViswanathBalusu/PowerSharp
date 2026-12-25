# PowerSharp.Import.Markdown

CommonMark and GitHub Flavored Markdown parser and Markdown-to-deck conversion.

> **Status: pre-release.** The API follows chapter 40 (enhancements, EN-04 Markdown to deck) of the PowerSharp specification.

## Install

```shell
dotnet add package PowerSharp.Import.Markdown
```

## Usage

```csharp
using PowerSharp;
using PowerSharp.Formats;
using PowerSharp.Import.Markdown;

MarkdownImportResult result = MarkdownImporter.Import("# Plan\n\nby the team\n\n## Goals\n\n- Grow\n- Save\n");
using Presentation deck = result.Presentation!;
using FileStream file = File.Create("plan.pptx");
deck.Save(file, DocumentFormat.Pptx);
```

`result.Report` has the report of the deck builder, the lines of the Markdown that each item comes from, and what was left out. A document that cannot be read gives no deck and errors with `PSA4004`, the line and the column. Images come from `data:` URIs and from `MarkdownImportOptions.ResourceResolver` only; nothing is fetched. LaTeX between `$$` pairs that stands alone, and between single `$` with `EnableInlineMath`, becomes an equation; LaTeX that cannot be read stays as code with a note. The front matter may have `title`, `template`, `theme`, `size`, `footer` and `paginate`. `ImportMarkdownOperation` is the same import for agent hosts.

## License

MIT. Third-party notices are in `THIRD-PARTY-NOTICES.md` in this package.
