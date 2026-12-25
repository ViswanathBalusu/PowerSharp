# PowerSharp.Import.Html

Reads HTML into the text of a shape or into slides: headings, formatted text, lists, links, tables and pictures, with the styles that the document declares.

> **Status: pre-release.** The API follows chapter 31 (import) of the PowerSharp specification.

## Install

```shell
dotnet add package PowerSharp.Import.Html
```

## HTML into a text

```csharp
using PowerSharp;
using PowerSharp.Import.Html;
using PowerSharp.Primitives;
using PowerSharp.Primitives.Geometry;
using PowerSharp.Shapes;

using var presentation = Presentation.Create();
Slide slide = presentation.Slides.Add(presentation.Layouts[0]);
AutoShape box = slide.Shapes.Shapes.AddTextBox(new Rect2D(Length.FromInches(1), Length.FromInches(1), Length.FromInches(6), Length.FromInches(3)));
HtmlImportResult result = HtmlImporter.ImportParagraphs(box.TextBody!, "<p>Sales <b>grew</b>.</p><ul><li>North</li><li>South</li></ul>");
```

Only what the document formats itself is written, and the rest looks like the text around it; `HtmlImportOptions.InheritTargetFormatting = false` writes everything that a browser would show. `Insert` says whether the paragraphs are appended, replace the text or stand before a paragraph.

## HTML into slides

```csharp
using PowerSharp;
using PowerSharp.Import.Html;

using var presentation = Presentation.Create();
HtmlSlidesImportResult result = HtmlImporter.ImportSlides(presentation, "<h1>Plan</h1><p>We grow.</p><table><tr><th>Region</th><th>Sales</th></tr><tr><td>North</td><td>12</td></tr></table>");
```

Each heading up to `HtmlSlideImportOptions.SplitAtHeadingLevel` starts a slide and becomes its title. What is too much for a slide continues on the next one, shrinks or runs over (`Overflow`). Tables become tables, and with `HtmlImagePolicy.Pictures` images become pictures.

## What it does not do

- It runs no script and loads nothing from the network or from files. Images come from `data:` URLs and from the resolver in `HtmlImportOptions.Resources` only; style sheets that a document links to are not read.
- It is no browser: positions, floats, columns, grids, background images and forms are not laid out. The text comes in the order of the document.
- `HtmlImportLimits` bounds the length, the nesting, the paragraphs, the slides and the resources. An import over a limit fails with `ResourceLimitExceededException` and changes nothing.

What was left out or changed is in `result.Report` and in the diagnostics `PS3130` to `PS3137`.

## For agents

`HtmlImportOperationModule.Instance` has the operations `importHtml` and `importHtmlSlides`. A host adds it to its `OperationRegistryBuilder`; they are not among the core operations.

## License

MIT. Third-party notices are in `THIRD-PARTY-NOTICES.md` in this package.
