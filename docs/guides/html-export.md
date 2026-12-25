# HTML export

`PowerSharp.Export.Web` writes a deck as static HTML. Each slide is a picture (SVG by default) and, for search engines and screen readers, its content is also written as structured HTML. For a slide show with animations see the [HTML5 guide](html5-export.md).

<!-- snippet-context
using PowerSharp;
using PowerSharp.Export.Web;
using PowerSharp.Rendering.Export;
static Presentation presentation = null!;
static Stream output = null!;
static string folder = null!;
-->

## Write

```csharp
WebExportResult result = presentation.SaveAsHtml(output);
_ = presentation.SaveAsHtml(new DirectoryExportOutput(folder), new HtmlExportOptions { Layout = HtmlLayout.SlidePerFile });
string one = presentation.Slides[0].ToHtml();
```

One stream gives one file with everything in it. An output gives a folder of pages and resources.

## Layouts

`Document` (default) is one page with all slides below each other, `SlideShow` one page that shows one slide at a time, `SlidePerFile` a table of contents and one page per slide. `Responsive` (on by default) scales slides to the window. `Notes` puts speaker notes and comments below or beside the slide.

## The semantic layer

`SemanticLayer` is `VisuallyHidden` (default): headings, text, lists, tables and alternative texts are in the page but only assistive technology sees them. `Visible` shows them, `None` leaves them out, and then a screen reader gets only the pictures.

## Fonts

`Fonts.Embedding` is `Woff2`, `Woff`, `Eot`, `Link` or `None`. Fonts are cut to the glyphs that are used. A font that may not be embedded is not. `Fonts.ExcludedFamilies` leaves families out.

## Media

`Media.Mode` is `Players` (audio and video elements), `Posters` (a picture only) or `Omit`. Media that the deck only links to are linked, not downloaded.

## Hooks

Hooks of the caller add markup at the start and end of a page, a slide or a shape.

```csharp
var options = new HtmlExportOptions
{
    Hooks = new HtmlHooks(SlideEnd: static (context, builder) => builder.StartElement("p").Text("End of slide").EndElement()),
};
_ = presentation.SaveAsHtml(output, options);
```

Text given to the builder as text is escaped. `IHtmlBuilder` also takes markup that you mark as trusted: give it only strings from your own code, never text of a deck or of a user. A hook that throws ends the export (`PS3005`), and a hook must not change the deck.

## Safety

Text and links from the deck are escaped, and addresses with schemes that could run code are dropped. A `Css` value with `@import`, `url()` or a script construct is left out as a whole (`PS3003`). The result names the content security policy that the page needs (`result.ContentSecurityPolicy`); send it as a header when you serve the page.

## Templates

The pages are templates that you can replace; see [web templates](web-templates.md). Sample: [Html](../../samples/WebExport/Html/Program.cs).
