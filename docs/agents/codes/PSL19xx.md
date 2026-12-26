# Math lint rules PSL1901 to PSL1905

The lint rules about equations (spec 19 section 12.4, FR-MTH-407). PSL1902, PSL1903 and PSL1905 are core rules; PSL1901 and PSL1904 read the layout that rendering uses, so they need a layout measurement service, and without one they are skipped with a note. All look at the visible text of slides, that of groups and table cells included. Every code is in the code registry ([the code reference](../../reference/codes.md)).

## PSL1901

- Name: `EquationWasLaidOutWithoutMATH`
- Meaning: An equation was laid out without a MATH-table font (degraded layout).
- Severity: warning
- Raised by: lint
- Example: A fraction on a server without math fonts, whose bar and brackets are drawn from a text font.

The rule needs `PowerSharp.Rendering`. It looks at the font that lays the equation out: that of its first run that names one, or the first available font of `FontOptions.MathFallbackFonts`. An equation that a fallback font draws is no finding.

Remediation: Apply the suggested setMathFormat, which gives the equation a math font that is there. Without a suggestion no font with a MATH table is available: install or embed one, such as Cambria Math or STIX Two Math, or name one in FontOptions.MathFallbackFonts.

## PSL1902

- Name: `MathRunsUseTypeface`
- Meaning: Math runs use a typeface that is not a known math font.
- Severity: info
- Raised by: lint
- Example: An equation pasted from a page whose runs are in Calibri.

A font counts as one for math when its name has the word Math. Runs of ordinary text in an equation (`m:nor`) may have any font, and so may runs that name none or a font of the theme.

Remediation: Apply the suggested setMathFormat with font Cambria Math. A text font has no MATH table, so roots, brackets and scripts are not built from it. Words in an equation can keep a text font: write them as \text{...}.

## PSL1903

- Name: `PictureWhoseAltTextOrName`
- Meaning: A picture whose alt text or name parses as LaTeX looks like an equation image.
- Severity: info
- Raised by: lint
- Example: A picture with the alternative text `\frac{a}{b}`.

The alternative text is read first, then the name, with or without `$`, `\(` or `\[` around the LaTeX. Nearly every text can be read as LaTeX, so only one with a command, a superscript or a subscript in an equation counts, and none with words outside `\text{...}`.

Remediation: Compare the picture with the LaTeX of the message, then apply the suggested operations: a text box in the place of the picture, insertMath with that LaTeX, and deleteElement for the picture. A picture that shows something else needs another alternative text.

## PSL1904

- Name: `EquationIsWiderThanItsText`
- Meaning: An equation is wider than its text area.
- Severity: warning
- Raised by: lint
- Example: A sum of thirty terms in a text box 3 inches wide.

The rule needs `PowerSharp.Rendering`. Thresholds: `minFontSize` (10 points), the smallest size that a suggestion gives. Text that does not wrap has no width to keep to and is left out.

Remediation: Apply the suggested setMathFormat with a smaller size. Without a suggestion the equation has no room at the smallest readable size: make the shape wider with setBounds, or split the equation into several with setMath.

## PSL1905

- Name: `RunTextContainsOrSpans`
- Meaning: Run text contains $…$ or $$…$$ spans that parse as LaTeX.
- Severity: info
- Raised by: lint
- Example: A paragraph with the text: the area is `$\pi r^2$`.

One finding for each text. What counts as a span is what `convertLatexText` converts, so prices such as `$5` do not.

Remediation: Apply the suggested convertLatexText, which puts equations in the place of the spans. When the text is meant to show the source, or the $ signs are prices or variables of a program, leave it as it is.
