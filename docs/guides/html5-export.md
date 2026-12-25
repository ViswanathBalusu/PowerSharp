# HTML5 player export

`SaveAsHtml5` writes a slide show that runs in a browser: slides, click steps, animations, transitions, keyboard control and links. It needs no server.

<!-- snippet-context
using PowerSharp;
using PowerSharp.Export.Web;
using PowerSharp.Rendering.Export;
static Presentation presentation = null!;
static Stream output = null!;
static string folder = null!;
-->

```csharp
_ = presentation.SaveAsHtml5(output);
_ = presentation.SaveAsHtml5(new DirectoryExportOutput(folder), new Html5ExportOptions { Resources = HtmlResourceMode.Link });
```

## Options

- `AnimateTransitions` and `AnimateShapes` (on by default). Without shape animation each slide shows its last state.
- `Player`: `Keyboard`, `Controls`, `HashNavigation`, `AutoPlay`, `Loop`, `RespectReducedMotion`, `ExternalScript`.
- `Resources`: everything in the page (default) or files beside it. A stream export always has everything in it.
- `SemanticLayer`, `Notes`, `Fonts`, `Media`, `Images` and `Pages` work as in the [HTML export](html-export.md).

## Limits

The animations are those that PowerSharp's frame evaluation supports; effects that cannot be reproduced are approximated and reported in the diagnostics of the result. The content security policy of the page allows only the player's own script and styles, so a template that adds others is blocked by the browser.

Sample: [Html5](../../samples/WebExport/Html5/Program.cs).
