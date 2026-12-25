# PowerSharp.Generators

Roslyn incremental source generator for typed templates. Build-time only: the package is a development dependency and adds nothing to your output.

## Install

```shell
dotnet add package PowerSharp
dotnet add package PowerSharp.Generators
```

The package is a development dependency: it is used while you build and is not added to the dependencies of your own package.

## Usage

Declare a template (`.potx` or `.pptx`) in the project file.

```xml
<ItemGroup>
  <AdditionalFiles Include="Contoso.potx" PowerSharpTemplate="true" />
</ItemGroup>
```

Each layout of the template becomes a class in the namespace `<RootNamespace>.Contoso`, with a property for each placeholder. Names are those of the template without what cannot be in an identifier: the layout "Title Slide" is the class `TitleSlide`, the placeholder "Title 1" the property `Title1`. The date, the footer and the slide number have no property.

<!-- snippet: fragment -->

```csharp
using MyApp.Contoso;

using var deck = Presentation.Load("Contoso.potx");
TitleSlide first = TitleSlide.AddSlide(deck);
first.Title1.Text = "Quarterly results";
```

The type of a property says what the placeholder takes: `TextPlaceholder`, `PicturePlaceholder`, `TablePlaceholder`, `ChartPlaceholder`, `ContentPlaceholder` (any of them) or `OtherPlaceholder`.

When the presentation at run time does not have the layout or one of its placeholders, `AddSlide` throws `TemplateMismatchException` with the names of both and does not change the presentation.

| Setting | Where | What |
|---|---|---|
| `PowerSharpTemplate` | metadata of `AdditionalFiles` | `true` for a template |
| `PowerSharpTemplateNamespace` | metadata of `AdditionalFiles` | The namespace of the classes; two templates with the same file name need it |
| `PowerSharpTemplateMaxBytes` | property | The largest template that is read, 67108864 by default |

| Diagnostic | Meaning |
|---|---|
| `PS4020` | The template cannot be read |
| `PS4021` | Two layouts have the same name |
| `PS4022` | Two placeholders of a layout have the same name |
| `PS4023` | The template is larger than the limit |
| `PS4024` | The template has no layouts |

## License

MIT. Third-party notices are in `THIRD-PARTY-NOTICES.md` in this package.
