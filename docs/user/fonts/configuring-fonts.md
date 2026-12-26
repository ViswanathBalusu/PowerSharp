# Configuring fonts

Layout and rendering need font data. You describe where fonts come from and what stands in for a missing font with a `FontOptions` record. It is plain, immutable data: pass it through `LoadOptions.Fonts` or the render and export options, or build a `FontProvider` from it with `FontProvider.Create`. There is no global font setting. The code on this page runs in a test.

## Sources

```csharp
var options = new FontOptions
{
    Sources = new FontSources
    {
        Folders = [folder],
        Files = [file],
        IncludeSystemFonts = false,
    },
};
using var provider = FontProvider.Create(options);
IReadOnlyList<FontFamilyInfo> families = provider.GetFamilies();
```

| Member of `FontSources` | Meaning | Default |
|---|---|---|
| `Folders` | Folders scanned recursively for `.ttf`, `.otf`, `.ttc`, `.otc`, `.woff` and `.woff2` files | empty |
| `Files` | Single font files | empty |
| `MemoryFonts` | Fonts that you hold in memory (sfnt, collections, WOFF, WOFF2 or EOT); the bytes are not copied | empty |
| `IncludeSystemFonts` | Index the fonts of the operating system | `true` |
| `IncludeDocumentFonts` | Use the fonts embedded in the presentation | `true` |
| `PreferInstalledOverDocument` | An installed font wins over an embedded one of the same family | `false` |
| `IndexCacheDirectory` | Keep the font index on disk between runs; it never changes the result | none |

A folder or file that cannot be read is skipped and reported to the diagnostics sink of `FontProvider.Create`.

With `IndexCacheDirectory`, the names and styles of the font files are kept in one file for each set of sources, in a directory that is created when it is missing. The folders are still listed on every start, and a font whose size, time or first 64 KiB changed is parsed again. A damaged file or one of another version is ignored and written anew. Nothing is written without this option.

## Rules

`folder` and `file` above are paths of yours, `regular` below is the content of a font file and `presentation` an open presentation.

```csharp
var options = new FontOptions
{
    Sources = new FontSources { MemoryFonts = [regular], IncludeSystemFonts = false },
    SubstitutionRules = [new FontSubstitutionRule("Contoso Sans", "Noto Sans")],
    FallbackRules = [new FontFallbackRule(0x0370, 0x03FF, ["Noto Sans"])],
    DefaultRegularFont = "Noto Sans",
};
using var provider = FontProvider.Create(options);

// What was replaced, by what and why, for the text of a presentation.
IReadOnlyList<FontSubstitutionUse> used = presentation.GetSubstitutions(provider);
```

- `SubstitutionRules` name the family that stands for another, by default only when the requested family is missing (`FontSubstitutionCondition.WhenMissing`).
- `FallbackRules` name the families that are tried for characters of a code point range that the chosen font lacks.
- `DefaultRegularFont` is used when a run has no typeface and when substitution fails. The default is Calibri.

## Metric-compatible substitutes

With `UseBuiltInSubstitutions` (on by default), a missing family is replaced by an open family with the same metrics when you have it, so that line breaks stay where they were:

| Missing | Tried in this order |
|---|---|
| Calibri, Calibri Light | Carlito |
| Cambria | Caladea |
| Arial | Liberation Sans, Arimo, Helvetica |
| Arial Narrow | Liberation Sans Narrow |
| Helvetica | Liberation Sans, Arimo, Arial |
| Times New Roman | Liberation Serif, Tinos, Times |
| Times | Liberation Serif, Tinos, Times New Roman |
| Courier New | Liberation Mono, Cousine, Courier |
| Courier | Liberation Mono, Cousine, Courier New |
| Georgia | Gelasio |
| Segoe UI | Selawik |

PowerSharp does not ship these fonts: install them or supply them as sources. The symbol fonts (Symbol, Wingdings, Webdings) have no substitute family; their characters are remapped.

## What is missing

```csharp
using var provider = FontProvider.Create(new FontOptions { Sources = new FontSources { MemoryFonts = [regular], IncludeSystemFonts = false }, DefaultRegularFont = "Noto Sans" });
IReadOnlyList<FontSubstitutionUse> substitutions = presentation.GetSubstitutions(provider);
GlyphCoverageReport coverage = presentation.AnalyzeGlyphCoverage(provider);
```

For servers, containers and the browser see [Containers and WASM](containers-and-wasm.md).
