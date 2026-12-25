# Template binding

`Presentation.Bind` fills a template with JSON data. A template is an ordinary deck: its texts hold tags such as `{{customer.name}}`, and shapes and slides that repeat or depend on a condition have a marker in their name or alternative text. Everything can be typed in a presentation program. The types are in the namespace `PowerSharp.Binding`. The code below is that of the sample `samples/PowerSharp.Samples.TemplateBinding`, which runs in the tests.

<!-- snippet-context
using System.Text.Json;
using PowerSharp;
using PowerSharp.Binding;
static Stream file = null!;
static string json = null!;
static Presentation template = null!;
static BindResult result = null!;
-->

```csharp
using var template = Presentation.Load(file);
using var document = JsonDocument.Parse(json);
BindResult result = template.Bind(document.RootElement);
using Presentation report = result.Presentation;
```

The report is a new deck, and the template stays as it is. With `BindOptions.InPlace` the deck itself is bound, as one step that can be undone. When a binding fails, nothing has changed.

## Tags in texts

| Tag | Meaning |
|---|---|
| `{{customer.name}}`, `{{items[0].name}}`, `{{["full name"]}}` | The value at a path. |
| `{{amount \| number("#,##0.00")}}` | The value with a filter; several filters are applied from left to right. |
| `{{#each items}}` … `{{/each}}` | Repeats what is between the tags for each item of an array. |
| `{{#if paid}}` … `{{else}}` … `{{/if}}` | Keeps one of the parts. `{{else}}` can be left out. |
| `{{@index}}`, `{{@first}}`, `{{@last}}` | The place of the item, counted from 0, and whether it is the first or the last one. |
| `{{../title}}` | A value of the scope around the item. |
| `\{{` | The characters `{{`. |

The first name of a path is looked for in the item, then in the scopes around it. The [grammar](../binding/grammar.md) has the whole language. It has no operators and calls no functions, so a template can read and format the data and nothing else.

- A value takes the formatting of the run where its tag starts, also when the tag is split across several runs. A line break in a value becomes a line break.
- When `{{#each}}` or `{{#if}}` and its closing tag are in different paragraphs, whole paragraphs are repeated or removed. Each tag is then the first or the last thing of its paragraph; a paragraph with nothing but such tags goes away.
- When both are in one paragraph, the text between them is repeated or removed.
- A block begins and ends in the same text. In a table, a row whose first cell starts with `{{#each}}` and whose last cell ends with `{{/each}}` is repeated as a row. Without items it goes away.
- False are `false`, `null`, `0`, an empty text, an empty array and a missing value.

### Filters

| Filter | Example | Result |
|---|---|---|
| `number` | `number("#,##0.00")` | A number with a format. |
| `percent` | `percent(1)` | A share as a percentage, with this many decimals. |
| `currency` | `currency("EUR")` | An amount with its currency. |
| `date` | `date("d MMMM yyyy")` | An ISO 8601 date with a format. |
| `upper`, `lower` | `upper` | Capital or small letters. |
| `truncate` | `truncate(40)` | At most this many characters. |

`BindOptions.Culture` has the culture of numbers and dates. The default is the invariant culture, not that of the computer.

## Markers of shapes and slides

A marker is a word in the name or the alternative text of a shape. It is removed when the shape is bound, and the other words stay.

| Marker | On | Does |
|---|---|---|
| `bind:path` | a text box or placeholder | Replaces its text and keeps the formatting of the first run. |
| `bind:path` | a picture or picture placeholder | Replaces the image. `;fit=contain`, `;fit=cover` or `;fit=stretch` after the path says how it fills the frame. |
| `bind:path` | a chart | Replaces the data, in the chart and in its workbook. |
| `bind:if=path`, `bind:if=!path` | a shape | Keeps the shape only when the value is true, or false. |
| `bind:each=path` | any shape of a slide | Repeats the slide for each item. The slides of the items take its place. |
| `bind:if=path` | an empty shape without fill and outline, or a hidden one | Keeps the slide only when the value is true. The marker shape itself is always removed. |

An image is a data URI (`data:image/png;base64,…` with PNG, JPEG, GIF or SVG). Any other text is a reference that goes to `BindOptions.ImageResolver`, which the caller writes. Without a resolver the image has no value: the library opens no file and no address by itself.

A chart takes this object. Series keep their look by position, and a new one looks like the last one of the template.

```json
{ "categories": ["Q1", "Q2"], "series": [{ "name": "2026", "values": [4, 5] }] }
```

## Paths without a value

`BindOptions.Unresolved` says what happens when the data has no value for a path:

| Policy | Result |
|---|---|
| `Keep` (default) | The tag or the marker stays as it is written. |
| `Blank` | The tag goes away, and so does a block, a picture or a chart without data. |
| `Error` | The binding fails with `PSA4003`, and each error names a path and its shape. |

The result lists the paths in every case:

```csharp
foreach (UnresolvedBinding missing in result.UnresolvedPaths)
{
    Console.WriteLine($"{missing.Ref}: no value for {missing.Path}");
}
```

It also has the slides that were made and removed. With `BindOptions.Layout` of the package `PowerSharp.Rendering`, `OverflowedShapes` has the bound shapes whose text is too long for them.

## The schema of the data

`ExtractBindingSchema` reads the tags and the markers and gives a JSON Schema of the data. Give it to the person or the program that writes the data.

```csharp
JsonElement schema = template.ExtractBindingSchema();
```

A path is required when it is used outside of a condition. With the schema in the options, data that does not follow it is refused, whatever the policy says:

```csharp
var options = new BindOptions { Schema = template.ExtractBindingSchema() };
```

## Data from others

Data is never code. A value that contains `{{…}}` or `bind:` is inserted as it is written and is not read again. `BindOptions.Limits` bounds what a binding makes; more fails with `PSA4002`:

| Limit | Default |
|---|---|
| `MaxGeneratedParagraphs` | 10,000 |
| `MaxGeneratedSlides` | 1,000 |
| `MaxBindingNestingDepth` | 16 |

A binding also inserts at most 64 Mi characters.

## For agents

The operation `bindTemplate` binds the open deck with the same code. `extractBindingSchema` (`ExtractBindingSchemaTool.Run`) is the tool that reads the schema.

```json
{ "op": "bindTemplate", "data": { "title": "Report" }, "culture": "en-US", "unresolved": "error" }
```

The members `maxGeneratedParagraphs`, `maxGeneratedSlides` and `maxNestingDepth` lower the limits of the host. `BindTemplateOperation.RunAsNewDeck` binds a copy instead and returns the handle of the new deck.
