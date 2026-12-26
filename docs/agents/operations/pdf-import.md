# PDF import operation

The operation of spec 31 section 12.3 for PDF files. It is in the package `PowerSharp.Import.Pdf` and not among the core operations: a host adds it with `new OperationRegistryBuilder().AddCore().Add(PdfImportOperationModule.Instance).Build()`. A host that can draw pages adds `PdfImportOperationModule.Create(rasterizer)` instead. The operation is atomic: when it reports an error, nothing changes. Its schema is `schemas/agent/operations/importPdfPages.schema.json`.

A file is untrusted: its scripts, forms and attachments do not run, and nothing is loaded from the network. The operation takes no password. When a file needs one (`PSA3103`), the user gives it to the host.

## importPdfPages

Makes a slide of each page in `pages`, which is `all` (the default) or a list such as `1-3,5,9-`. `source` has one of `blob`, `dataUri` and `path`. The slides go to the end or to `position`. `layout` names their layout; without it they are blank.

`mode` says what a page becomes:

| Mode | Result |
|---|---|
| `editable` | Shapes, text and pictures that can be edited. This is the default. |
| `picture` | One picture. The host must be able to draw pages. |
| `pictureWithText` | One picture with invisible text over it, for search and copying. The host must be able to draw pages. |
| `auto` | For each page the mode that suits it. |

`textGrouping` is `lines`, `paragraphs` or `blocks` (the default), and says what one text box holds. `textMode` is `editable`, `outlines` (the letters become shapes) or `hybrid` (outlines only where the file does not say which characters it shows). `detectTables` makes tables of text in a grid of lines, and `semanticPlaceholders` puts the title and the text of a page into the placeholders of `layout`. `fit` is `contain`, `cover`, `stretch` or `none`, and `resizeSlides` gives the slides the size of the first page. `recordProvenance` (true when absent) records the hash of the file and the page, never its name or path.

```json
{ "op": "importPdfPages", "source": { "path": "report.pdf" } }
```

```json
{ "op": "importPdfPages", "source": { "path": "report.pdf" }, "pages": "2,1", "position": 0, "textGrouping": "paragraphs", "detectTables": true }
```

The result has the refs of the new slides and the import report: the mode and the shapes of each page, the fonts that were replaced, and what was left out or changed.

## Errors

| Code | Meaning |
|---|---|
| `PSA3101` | The host has no such source. |
| `PSA3102` | The source is no PDF file that can be read. |
| `PSA3103` | The file needs a password. |
| `PSA3104` | `pages` is no list of pages, or names a page that the file does not have. |
| `PSA3105` | The permissions of the file deny the mode. |
| `PSA3110` | More than 200 pages are selected, or the file is too large. |
| `PSA3113` | The host cannot draw pages, so there are no picture modes. |
| `PSA3803` | There is no such layout. |
| `PSA3806` | `position` is out of range. |
