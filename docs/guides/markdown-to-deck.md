# From Markdown to a deck

`PowerSharp.Import.Markdown` makes a presentation from a Markdown file: headings become titles, lists become bullets, tables become tables. You keep the text in a repository, and the template gives the look.

The code of this guide is the program [samples/PowerSharp.Samples.MarkdownToDeck](../../samples/PowerSharp.Samples.MarkdownToDeck/Program.cs), which reads [plan.md](../../samples/PowerSharp.Samples.MarkdownToDeck/plan.md).

```bash
dotnet run --project samples/PowerSharp.Samples.MarkdownToDeck -c Release
```

<!-- snippet-context
using PowerSharp;
using PowerSharp.Import.Markdown;
using PowerSharp.Primitives.Resources;
using PowerSharp.Rendering;
static string source = null!;
static MarkdownImportResult result = null!;
-->

## Import

```csharp
var options = new MarkdownImportOptions
{
    ResourceResolver = ResourceResolvers.FileSystem(new FileSystemResolverOptions([Path.GetDirectoryName(source)!])),
    Layout = RenderingLayoutServices.Default,
};
MarkdownImportResult result = MarkdownImporter.Import(File.ReadAllText(source), options: options);
```

- The document is not trusted. No path and no address in it is opened: pictures come from `data:` addresses and from the `ResourceResolver`. Here it may read files of one folder and nothing else.
- `Layout` measures the text, so that a long slide is continued on a second one. Without it the import estimates how much room the text needs.
- Give a deck as `template` to use its masters and layouts. The same document, template and options give the same deck.

## Where a slide begins

| The document has | A slide begins at |
|---|---|
| A line `---` between blocks | Each such line |
| No such line | Each heading `##`; a heading `#` starts a section slide |

What stands before the first of these is the title slide. `MarkdownImportOptions.SplitOn` sets another rule.

## What becomes what

| Markdown | In the deck |
|---|---|
| First heading of a slide | Title |
| Paragraph after the title of the title slide | Subtitle |
| Further headings | Bold text |
| Lists, also nested and numbered ones | Bullets with levels |
| Table | Table with a header row; one for each slide |
| Picture | Picture with its alternative text; one for each slide |
| Block quote | A slide of the kind quote |
| Code between fences | Text in a monospace font, with colors for the languages that the library knows |
| LaTeX between two lines `$$` | An equation. `EnableInlineMath` also reads `$x$` in a line |
| Bold, italic, code, links to `http`, `https` and `mailto` | The same in the text |
| HTML | Left out, with a note |

## Front matter

Lines between `---` at the start of the file set what belongs to the whole deck:

| Key | Meaning |
|---|---|
| `title` | Title in the document properties |
| `size` | `16:9`, `16:10`, `4:3`, `A4`, `A3` or `letter` |
| `footer`, `paginate` | Text of the footer, and `true` for slide numbers |
| `template`, `theme` | Names that your program resolves; `ResolveTemplate` gets the name of the template |

Only `key: value` lines are read, not the rest of YAML.

## Directives

Two comments say something about the slide that they stand in:

```markdown
<!-- layout: Title Only -->
<!-- notes:
Say thank you first.
Then the numbers.
-->
```

`layout` names a layout of the template, and `notes` are the speaker notes. All other comments are ignored.

## Read the report

```csharp
foreach (MarkdownNote note in result.Report.Notes)
{
    Console.WriteLine($"line {note.Line}: {note.Message}");
}
```

| Member | Content |
|---|---|
| `Errors` | Why there is no deck: code `PSA4004` with the line and the column. `Presentation` is `null` then |
| `Notes` | What was left out or changed, such as a second table on a slide |
| `Sources` | Which lines each item came from |
| `Build` | The slides that were made, and what the linter found |

An agent does the same with the operation `importMarkdown`, whose result is a new deck.

## Back to Markdown

`ToMarkdown` and `SaveAsMarkdown` of `PowerSharp.Export.Web` write a deck as Markdown. With the profile `MarkdownProfile.PowerSharpRoundTrip` the text has the front matter, the directives, the languages of the code and the formulas that this import reads, so a deck that was made from Markdown comes back with the same content. Import it with the same template, because each slide names its layout. What the import would lose, such as a second table on a slide, is reported with the code `PS3022`.

Look at the new deck before you send it: [Accessibility](accessibility.md) shows how to check it, and [Inspect and sanitize](inspect-and-sanitize.md) how to see what else is in a file.
