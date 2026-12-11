# PowerSharp.Text

Font parsing and substitution, Unicode algorithms (bidi, line breaking, normalization), OpenType shaping and paragraph layout.

> **Status: pre-release skeleton.** This package currently contains no public API. Its API is planned for milestone M2; it follows chapter 11 (text model) and 12 (fonts and text layout) of the PowerSharp specification. The sample below shows the planned entry point and does not compile yet.

## Install

```shell
dotnet add package PowerSharp.Text
```

## Sample

Planned API (arrives in milestone M2):

```csharp
using PowerSharp.Text.Fonts;

byte[] data = File.ReadAllBytes("MyFont.ttf");
IReadOnlyList<FontFace> faces = FontFace.Load(data);
```

## License

MIT. Third-party notices are in `THIRD-PARTY-NOTICES.md` in this package.
