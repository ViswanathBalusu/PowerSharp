# Exporting a deck

`export_presentation` writes a file in another format. The request names the format and the place:

```json
{ "format": "pdf", "output": { "target": "plan.pdf" }, "slides": "1-2" }
```

Ask first what the request would do. The answer has the number of pages and what the format cannot show:

```json
{ "format": "pdf", "dryRun": true, "pdf": { "compliance": "pdfua-1" } }
```

| Wish | Format |
|---|---|
| To print or to send | `pdf`; with `"layout": { "kind": "handout" }` several slides on a page |
| Pictures for a page or a chat | `png` or `jpeg`, `svg` for lines that stay sharp |
| A page for a browser | `html5` |
| The text | `markdown` |

- Lint the deck before you export it. A finding is easier to correct in the deck than in a PDF.
- The host decides where files can go. When it refuses a place, ask the person; do not try others.
- A file that exists is replaced only with `"overwrite": true` in `output`, and only when the person wants that.
