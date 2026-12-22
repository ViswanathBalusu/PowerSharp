# PowerSharp.Export.Svg

SVG export of slides and presentations (chapter 29 of the PowerSharp specification).

> **Status: pre-release.** The API may still change. Not available yet: the export of single shapes (`Shape.SaveAsSvg` throws `NotSupportedException`), links between slides, and the EMF writer.

## Install

```shell
dotnet add package PowerSharp.Export.Svg
```

## Sample

```csharp
using PowerSharp;
using PowerSharp.Export.Svg;

using var presentation = Presentation.Load("deck.pptx");

// One slide to a stream, or to a string.
using (var file = File.Create("slide1.svg"))
{
    presentation.Slides[0].SaveAsSvg(file);
}

string svg = presentation.Slides[0].ToSvgString(SvgExportOptions.Default with { Profile = SvgProfile.Svg11 });
```

`Presentation.SaveAsSvg(IExportOutput, SvgDeckOptions?)` writes one file for each slide.

Parts of a slide that SVG cannot express are written as PNG pictures. With `DeleteCroppedAreas` (the default) no file holds the hidden parts of cropped pictures.

## License

MIT. Third-party notices are in `THIRD-PARTY-NOTICES.md` in this package.
