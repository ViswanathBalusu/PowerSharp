# PowerSharp.Import.Html

The HTML import of PowerSharp. It is not usable yet.

> **Status: pre-release.** The API can still change before 1.0.
> The package contains the parts that read HTML and CSS, but no public importer.

## Install

```shell
dotnet add package PowerSharp.Import.Html
```

To build slides from text today, install `PowerSharp.Import.Markdown`.

## Sample

There is no call that turns HTML into slides or text yet. The one public type holds the limits for reading HTML:

```csharp
using PowerSharp.Import.Html;

HtmlImportLimits limits = HtmlImportLimits.Default with { MaxSlides = 100 };
```

## License

MIT. Third-party notices are in `THIRD-PARTY-NOTICES.md` in this package.
