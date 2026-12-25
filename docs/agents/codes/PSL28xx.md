# XPS preflight lint rules PSL2801 to PSL2801

Every code is in the embedded catalog (`codes.json`, generated from `eng/diagnostics/registry.json` and listed in [the code reference](../../reference/codes.md)), with the remediation text below (spec 28 section 12.3). The rules run only under an export profile, such as `export:pdf:pdfa-2b`, and in the `preflight` of an export request.

This page is written by hand; the test `ExportCodeCatalogTests` checks it.

## PSL2801

- Name: `ContentXPSCannotExpressAsVectors`
- Meaning: Content XPS cannot express as vectors (blend modes, non-gradient luminosity masks, shape gradients, focal-radius radial gradients) will be rasterized.
- Severity: info
- Cause: XPS has no blend modes and few kinds of gradients, so these parts become images.

Remediation: Nothing is needed for the look. Export to pdf, which keeps these parts as vectors, when the file is zoomed or printed large.
