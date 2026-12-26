# Fonts in containers and WASM

A container image usually has few fonts or none, and in the browser there is no system font folder. In both cases supply the fonts yourself. The options are described in [Configuring fonts](configuring-fonts.md).

## The same output on every server

Turn system fonts off and name every source. The result then does not depend on what the machine has installed. `regular` is the content of a font file that you ship with your application and `deck` the content of a PPTX file; this code runs in a test.

```csharp
var fonts = new FontOptions
{
    Sources = new FontSources { MemoryFonts = [regular], IncludeSystemFonts = false },
    DefaultRegularFont = "Noto Sans",
};
using var stream = new MemoryStream(deck);
using var presentation = Presentation.Load(stream, new LoadOptions { Fonts = fonts });
using var provider = FontProvider.Create(fonts);
LayoutServices layout = RenderingLayoutServices.Create(provider);
```

Pass the `FontOptions` in `LoadOptions.Fonts`: layout, rendering and export of that presentation use them, unless the render or export options name fonts of their own. When saving has to lay text out, give `SaveOptions.Layout` the services that `RenderingLayoutServices.Create` makes from your provider.

- Set `DefaultRegularFont` to a family that you supply, because the default, Calibri, is not on Linux images.
- Supply the metric-compatible families (for example Carlito for Calibri) to keep the line breaks of decks made with the Microsoft fonts.
- Embedded fonts are part of the document and stay on by default; set `IncludeDocumentFonts = false` to ignore them.

## WASM

On the browser, WASI, iOS, tvOS and watchOS there are no default system font folders, so only your sources and the embedded fonts are used. Download the font bytes with your application and pass them in `MemoryFonts`, as above. WOFF2 files are accepted as they are.
