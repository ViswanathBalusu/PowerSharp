# SVG and EMF preflight lint rules PSL2901 to PSL2903

Every code is in the embedded catalog (`codes.json`, generated from `eng/diagnostics/registry.json` and listed in [the code reference](../../reference/codes.md)), with the remediation text below (spec 29 section 12.3). The rules run only under an export profile, such as `export:pdf:pdfa-2b`, and in the `preflight` of an export request.

This page is written by hand; the test `ExportCodeCatalogTests` checks it.

## PSL2901

- Name: `EffectsSVGFiltersCannotReproduce`
- Meaning: Effects SVG filters cannot reproduce in the chosen profile will be rasterized, or dropped with effects: "drop".
- Severity: info
- Cause: An effect has no SVG filter that looks the same, such as a reflection or a scaled shadow.

Remediation: Nothing is needed when images are fine. Set svg.effects to raster, or the preset wysiwyg, when the effects are dropped and have to be seen.

## PSL2902

- Name: `TextThatHybridRuleWrites`
- Meaning: Text that the hybrid rule writes as outlines (complex scripts, vertical text, contextual substitutions).
- Severity: info
- Cause: A browser would not show the glyphs of the layout from the characters, as in Arabic, vertical text or alternate glyphs.

Remediation: Nothing is needed: the look is exact, and an invisible text over the outlines keeps them searchable and selectable.

## PSL2903

- Name: `EMFGDIFallbackWillRasterizeTransparent`
- Meaning: EMF GDI fallback will rasterize transparent, blended or gradient content.
- Severity: info
- Cause: The GDI records of a metafile have no transparency, so these parts are images in them.

Remediation: Set emf.mode to emfPlusOnly when the program that reads the file knows EMF+, as Office does, or make the fills opaque with setFill.
