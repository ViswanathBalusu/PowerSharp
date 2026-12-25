# HTML import operations

The operations of spec 31 section 12.3 for HTML. They are in the package `PowerSharp.Import.Html` and not among the core operations: a host adds them with `new OperationRegistryBuilder().AddCore().Add(HtmlImportOperationModule.Instance).Build()`. In the examples `@slide` stands for the ref of a slide and `@text` for the ref of a shape with text. Every operation is atomic: when it reports an error, nothing changes. The schema of each operation is `schemas/agent/operations/<name>.schema.json`.

A document is untrusted. No script runs, and nothing is loaded from the network or from files; images come from `data:` URLs and from what the host resolves. Give the document in `html`, or in `source` with one of `blob`, `dataUri` and `path`, and at most 1 MiB of it. `baseUri` is the address that relative links start from. The result has the import report, which says what was left out or changed.

## importHtml

Puts a document into the text of a shape or a table cell. `insert` is `append` (the default), `replace` or `at`, which needs the index in `paragraph`. Only what the document formats itself is written, so the text looks like that around it; `inheritFormatting` set to `false` writes everything that a browser would show. `images` is `ignore` or `altText`.

```json
{ "op": "importHtml", "target": "@text", "html": "<p>Sales grew by <b>12 %</b>.</p><ul><li>North</li><li>South</li></ul>", "insert": "replace" }
```

## importHtmlSlides

Makes slides. Each heading up to the level `splitAtHeading` (1 when absent, 0 for none) starts a slide and becomes its title. Content that is too much for a slide continues on another one, unless `overflow` is `shrink` or `none`. Tables become tables unless `tablesAsShapes` is `false`, and `images` can also be `pictures`. The slides go to the end, to `position`, or behind `startSlide`, whose text the content continues. `layout` names the layout of the new slides.

```json
{ "op": "importHtmlSlides", "html": "<h1>Results</h1><p>Sales grew.</p><table><tr><th>Region</th><th>Sales</th></tr><tr><td>North</td><td>12</td></tr></table>" }
```

```json
{ "op": "importHtmlSlides", "html": "<h2>Costs</h2><p>Costs fell.</p>", "startSlide": "@slide", "splitAtHeading": 2, "overflow": "shrink" }
```

## Errors

| Code | Meaning |
|---|---|
| `PSA3101` | The host has no such source. |
| `PSA3102` | The source is no HTML document. |
| `PSA3110` | The document has more than 1 MiB, or it would make more than 200 slides. |
| `PSA3111` | The layout has no placeholder for text. |
| `PSA3803` | There is no such target or slide. |
| `PSA3804` | The target has no text. |
| `PSA3805` | Members are missing or exclude each other, such as `html` and `source`, or `position` and `startSlide`. |
| `PSA3806` | An index or a level is out of range. |
