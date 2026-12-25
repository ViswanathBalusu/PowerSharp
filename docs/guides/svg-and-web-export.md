# SVG, HTML and Markdown export

`PowerSharp.Export.Svg` writes slides and shapes as SVG. `PowerSharp.Export.Web` writes HTML, Markdown and other web formats.

<!-- snippet-context
using PowerSharp;
using PowerSharp.Export.Svg;
using PowerSharp.Export.Web;
static Presentation presentation = null!;
static Stream output = null!;
-->

## SVG

```csharp
string svg = presentation.Slides[0].ToSvgString(SvgExportOptions.Default with { Profile = SvgProfile.Svg11 });
_ = presentation.Slides[0].SaveAsSvg(output);
```

## HTML and Markdown

```csharp
string html = presentation.Slides[0].ToHtml();
_ = presentation.SaveAsHtml(output);
string markdown = presentation.ToMarkdown();
```

The tests are in [the SVG tests](../../tests/PowerSharp.Export.Svg.Tests) and [the web tests](../../tests/PowerSharp.Export.Web.Tests).
