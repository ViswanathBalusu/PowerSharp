# PowerSharp.Export.Web

Writes presentations as HTML, Markdown and other formats for the web.

> **Status: pre-release.** The API can still change before 1.0.

What it can do today:

- HTML pages, and HTML5 pages that play animations and transitions in a browser.
- Markdown and XAML.
- Animated GIF, and the frames of an animation.

## Install

```shell
dotnet add package PowerSharp.Export.Web
```

To only convert a file from one format to another, install `PowerSharp.Conversion`. To get all the libraries with one reference, install `PowerSharp.All`.

## Sample

```csharp
using PowerSharp;
using PowerSharp.Export.Web;

using var presentation = Presentation.Load("deck.pptx");
using (var html = File.Create("deck.html"))
{
    presentation.SaveAsHtml(html);
}

File.WriteAllText("deck.md", presentation.ToMarkdown());
```

## License

MIT. Third-party notices are in `THIRD-PARTY-NOTICES.md` in this package.
