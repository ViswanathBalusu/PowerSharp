# Slides inside .NET apps: WPF, .NET MAUI and WinUI

An app can show slides that were exported before it was built, or export them while it runs. PowerSharp generates no project and no app template: it writes files, and you add them to the app that you have.

| App | What it can show |
|---|---|
| WPF | The XAML pages: vector shapes and text at any size |
| WinUI 3 | Images of the slides |
| .NET MAUI | Images of the slides |

**The XAML pages are written for WPF.** Each page is a WPF `Canvas`, with members such as `ClipToBounds` that WinUI does not have, and .NET MAUI has a XAML dialect of its own with no `Canvas` and no `Glyphs`. Do not load the pages in those two frameworks; show images there.

<!-- snippet-context
using PowerSharp;
using PowerSharp.Export.Web;
using PowerSharp.Rendering;
using PowerSharp.Rendering.Raster;
using PowerSharp.Rendering.Export;
-->

## WPF: XAML pages

Export with the package `PowerSharp.Export.Web`:

```csharp
using var presentation = Presentation.Load("deck.pptx");
WebExportResult result = presentation.SaveAsXaml(new DirectoryExportOutput("Slides", overwrite: true));
foreach (string file in result.Files)
{
    Console.WriteLine(file);
}
```

The folder has `slide-<number>.xaml` for each slide, and `fonts/` and `images/` with what the pages refer to by relative addresses. Keep them together. `XamlExportOptions` selects slides, and `Text = XamlTextMode.Outlines` draws the text as shapes, so that there are no font files.

To ship the files with the app, add them to your project as content:

```xml
<ItemGroup>
  <Content Include="Slides\**" CopyToOutputDirectory="PreserveNewest" />
</ItemGroup>
```

Give the window a place for a slide. A page has a fixed size, and a `Viewbox` scales it to the room that there is:

```xml
<Viewbox x:Name="SlideHost" Stretch="Uniform" />
```

Load a page with `XamlReader` and give it the address of the page, so that it finds its fonts and images. This code needs WPF, so it is not compiled with the other code of this guide:

<!-- snippet: fragment -->
```csharp
// using System.Windows; using System.Windows.Markup;
string path = Path.Combine(AppContext.BaseDirectory, "Slides", "slide-1.xaml");
using FileStream page = File.OpenRead(path);
var context = new ParserContext { BaseUri = new Uri(path) };
SlideHost.Child = (UIElement)XamlReader.Load(page, context);
```

`XamlReader` can create any object that a file names. Load pages that your own program exported, not XAML that somebody else gave you.

The pages have no links, animations or transitions. The export reports dropped links in the diagnostics of `result.Summary`.

## WinUI 3 and .NET MAUI: images

Write one PNG file for each slide, at the width that the app shows at most:

```csharp
using var presentation = Presentation.Load("deck.pptx");
Directory.CreateDirectory("Slides");
foreach (Slide slide in presentation.Slides)
{
    using RenderedImage image = slide.RenderToImage(new RasterOptions { Width = 1920 });
    image.Save(Path.Combine("Slides", $"slide_{slide.Number}.png"));
}
```

The names have lower-case letters, digits and underscores only, as .NET MAUI wants them for its resources.

In a WinUI 3 app, add the folder as content, as above, and show a file of the package. An app without a package sets `Source` in code, with the full path of the file.

```xml
<Image Source="ms-appx:///Slides/slide_1.png" Stretch="Uniform" />
```

In a .NET MAUI app, add the files as images of the app and name one:

```xml
<ItemGroup>
  <MauiImage Include="Slides\*.png" />
</ItemGroup>
```

```xml
<Image Source="slide_1.png" Aspect="AspectFit" />
```

An app that exports while it runs writes into its own data folder and sets `Source` to the path of the file. For slides that keep their text selectable on every system, show the [HTML5 export](html5-export.md) in a web view.
