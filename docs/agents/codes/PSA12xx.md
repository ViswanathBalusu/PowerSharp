# Font operation error codes PSA1201 to PSA1208

The error catalog of the font operations (spec 12 section 12.3, FR-LYT-455). Every code is in the embedded catalog (`codes.json`, generated from `eng/diagnostics/registry.json`); the operation sets `hint` from the facts of the request.

The codes are written next to `src/PowerSharp/Agent/Errors/FontOperationErrors.cs`; the test `FontOperationMatrixTests` checks them.

## PSA1201

- Name: `FontDataCannotBeParsed`
- Meaning: Font data cannot be parsed.
- Severity: error
- Raised by: embedFont

Remediation: Give a TrueType or OpenType font, a collection, of which the first font counts, or a WOFF or WOFF2 file as a base64 data URI.

## PSA1202

- Name: `FontMayNotBeEmbedded`
- Meaning: Font may not be embedded (fsType).
- Severity: error
- Raised by: embedFont

Remediation: The license of the font forbids embedding; the message names the permission. Choose another font, or replace the typeface with replaceFont.

## PSA1203

- Name: `TypefaceNotFoundInAvailableFonts`
- Meaning: Typeface not found in the available fonts.
- Severity: error
- Raised by: embedFont

Remediation: Use one of the similar names in expected, give the font file in data, or make the font available to the layout services.

## PSA1204

- Name: `FromTypefaceIsNotUsed`
- Meaning: From typeface is not used in the scope (warning).
- Severity: warning
- Raised by: replaceFont

Remediation: The hint lists the typefaces of the presentation. Set includeTheme to replace a typeface that only the theme names.

## PSA1205

- Name: `FontDataExceedsFontMaxFileSize`
- Meaning: Font data exceeds Font.MaxFileSize.
- Severity: error
- Raised by: embedFont

Remediation: The hint gives the limit in bytes. Embed a smaller font file, or one file for each style.

## PSA1206

- Name: `TypefaceIsNotEmbedded`
- Meaning: Typeface is not embedded.
- Severity: error
- Raised by: removeEmbeddedFont

Remediation: The hint lists the embedded typefaces. Use one of them, or leave the operation out.

## PSA1207

- Name: `TextDoesNotFitAtMinSize`
- Meaning: Text does not fit at minSize (warning).
- Severity: warning
- Raised by: fitText, and the deck builder when text does not fit

Remediation: The message gives the overflow in points. Shorten the text, split it over two slides, or make the shape larger.

## PSA1208

- Name: `FontOperationNeedsRenderingLayoutServices`
- Meaning: The font operation needs the rendering layout services.
- Severity: error
- Raised by: embedFont, compressEmbeddedFonts and fitText

Remediation: Embedding fonts and fitting text need the layout services of the package PowerSharp.Rendering. Reference it and set ApplyOptions.Layout to RenderingLayoutServices.Default.
