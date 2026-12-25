# SVG and EMF request error codes PSA2901 to PSA2904

Every code is in the embedded catalog (`codes.json`, generated from `eng/diagnostics/registry.json` and listed in [the code reference](../../reference/codes.md)), with the remediation text below (spec 29 section 12.3).

This page is written by hand; the test `ExportCodeCatalogTests` checks it.

## PSA2901

- Name: `ShapesEntryIsNotShape`
- Meaning: A shapes entry is not a shape on an exported slide.
- Cause: A ref in shapes is not a shape, or its slide is not exported.

Remediation: Use one of the refs in expected, which are the nearest shapes, or read the deck again.

## PSA2902

- Name: `ShapeAttributesEntryIsInvalid`
- Meaning: A shapeAttributes entry is invalid (ID not an XML name or duplicate, bad class token or data name).
- Cause: An id, a class or a data name of shapeAttributes is no valid name, or two shapes have the same id.

Remediation: Correct the member that jsonPointer names: an id starts with a letter and is used once, and data names are lower case letters, digits and hyphens.

## PSA2903

- Name: `MultiFileExport`
- Meaning: A multi-file export (several pages, shapes or external resources) targets a single file.
- Cause: The request makes several files, and its target is one file.

Remediation: Use a target that ends in .zip, or select one slide and keep pictures and fonts inside the file.

## PSA2904

- Name: `RequestTriesToSetEventHandlers`
- Meaning: The request tries to set event handlers or scripts.
- Cause: The request has event handlers or scripts, which are code.

Remediation: Leave the handlers out. Code that uses the library can set them with a callback; a request cannot.
