# PowerSharp.Text

Fonts and text: font parsing and substitution, Unicode algorithms, OpenType shaping and paragraph layout.

> **Status: pre-release.** The API can still change before 1.0.

What it can do today:

- Read TrueType and OpenType fonts, find installed fonts, and substitute missing ones.
- Bidirectional text, line breaking, grapheme and word boundaries, and normalization.
- Shape text and lay out paragraphs.
- Subset and embed fonts, and read and write WOFF, WOFF2 and EOT.

## Install

```shell
dotnet add package PowerSharp.Text
```

To only convert a file from one format to another, install `PowerSharp.Conversion`. To get all the libraries with one reference, install `PowerSharp.All`.

## Sample

```csharp
using PowerSharp.Text.Fonts;

byte[] data = File.ReadAllBytes("MyFont.ttf");
foreach (FontFace face in FontFace.Load(data))
{
    Console.WriteLine($"{face.FamilyName} {face.SubfamilyName}, {face.GlyphCount} glyphs");
}
```

## License

MIT. Third-party notices are in `THIRD-PARTY-NOTICES.md` in this package.
