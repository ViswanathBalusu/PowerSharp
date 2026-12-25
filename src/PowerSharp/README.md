# PowerSharp

The core package: the presentation document model (slides, shapes, text, tables, themes) and the readers and writers for PPTX, PPT and ODP.

> **Status: pre-release.** The API can still change before 1.0.

What it can do today:

- Create, load and save presentations: PPTX and its template, slide show and macro-enabled variants, flat XML, binary PPT, and ODP.
- Edit slides, layouts, masters, shapes, text, tables, charts, SmartArt, pictures, audio, video, animations, transitions and comments.
- Protect decks with passwords and digital signatures, and read and edit VBA projects.
- Compare and merge decks, fill templates with data, check decks with lint rules, and remove hidden content.
- Change a deck with JSON operations and describe it for an AI agent.
- It does not render. Images, PDF and other exports come from the other PowerSharp packages.

## Install

```shell
dotnet add package PowerSharp
```

To only convert a file from one format to another, install `PowerSharp.Conversion`. To get all the libraries with one reference, install `PowerSharp.All`.

## Sample

```csharp
using PowerSharp;
using PowerSharp.Primitives;
using PowerSharp.Primitives.Geometry;
using PowerSharp.Shapes;
using PowerSharp.Shapes.Geometry;

using var presentation = Presentation.Create();
Slide slide = presentation.Slides.Add(presentation.Layouts[0]);
var bounds = new Rect2D(Length.FromInches(1), Length.FromInches(1), Length.FromInches(4), Length.FromInches(1));
slide.Shapes.Shapes.AddAutoShape(PresetShape.Rectangle, bounds, "Hello");
presentation.Save("hello.pptx");
```

Open an existing file:

```csharp
using PowerSharp;

using var presentation = Presentation.Load("deck.pptx");
Console.WriteLine($"{presentation.Slides.Count} slides");
presentation.Save("copy.odp");
```

## License

MIT. Third-party notices are in `THIRD-PARTY-NOTICES.md` in this package.
