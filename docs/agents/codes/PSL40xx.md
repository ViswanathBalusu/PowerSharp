# Enhancement lint rules PSL4001 to PSL4044

The lint rules of the enhancements (spec 40 section 12): brand kits, localization, AI disclosure, security and hidden data. A finding has the ref of the element, what was measured and, where an operation fixes it, that operation, ready to send to Apply. No message has the source of a macro, bytes of an object or a personal value. Every code is in the embedded catalog (`codes.json`, generated from `eng/diagnostics/registry.json` and listed in [the code reference](../../reference/codes.md)).

## PSL4001

- Name: `FontFamilyNotInBrandKit`
- Meaning: Font family not in the brand kit.
- Severity: warning
- Raised by: lint with a brand kit in `LintOptions`, `checkBrandKit`
- Threshold: none
- Suggested operation: `applyBrandKit`
- Cause: A text uses a font that `allowedFonts` of the kit does not have.
- Example: A pasted paragraph in Comic Sans MS in a deck whose kit allows Aptos.

Remediation: Apply the suggested applyBrandKit, which gives the text an allowed font family of the kit, or set one with formatText. If the font is right, add its family to allowedFonts of the kit.

## PSL4002

- Name: `ColorOutsidePaletteTolerance`
- Meaning: Color outside the palette tolerance.
- Severity: warning
- Raised by: lint with a brand kit in `LintOptions`, `checkBrandKit`
- Threshold: `colorTolerance` of the kit (CIEDE2000)
- Suggested operation: `applyBrandKit`
- Cause: A fill, a line or a text has a fixed color that is farther from every color of the palette than the tolerance.
- Example: A box with the red `#FF0000` where the nearest color of the palette is `#C00000`.

Remediation: Apply the suggested applyBrandKit, which replaces the color with the nearest one of the palette; its kit has the colorTolerance that this color needs. A theme color is never reported, so setFill, setLine or formatText with one also clears the finding. If the color is right, add it to the palette of the kit.

## PSL4003

- Name: `RequiredLogoMissingOrOutsideAllowed`
- Meaning: Required logo missing or outside allowed bounds.
- Severity: warning
- Raised by: lint with a brand kit in `LintOptions`, `checkBrandKit`
- Threshold: the allowed area of the logo rule
- Suggested operation: none, because the kit has no image data
- Cause: No picture on the slide has the image data of the logo, or it is outside its place.
- Example: A title slide on which the logo was deleted.

Remediation: No operation is suggested, because the kit holds no image data. Missing logo: add the original image file with addPicture inside the allowed area of the kit, or use a layout that shows it. Logo in a wrong place or size: correct it with setBounds. The logo is known by the hash of its image data, so a recompressed copy does not count.

## PSL4004

- Name: `ShapePositionOffSpacingGridBeyond`
- Meaning: Shape position off the spacing grid beyond tolerance.
- Severity: info
- Raised by: lint with a brand kit in `LintOptions`, `checkBrandKit`
- Threshold: `maxOffsetPt`, 0.5 pt
- Suggested operation: `applyBrandKit`, when the shape is within `snapTolerance` of the kit
- Cause: An edge of a shape lies between two lines of the spacing grid.
- Example: A box at 101.7 pt with a grid of 8 pt.

Remediation: Apply the suggested applyBrandKit, which moves the edges to the nearest grid lines. Without a suggestion the shape is farther from the grid than snapTolerance of the kit, or locked: move it with setBounds so that its edges are at multiples of gridSpacing from the top left corner of the slide.

## PSL4005

- Name: `TitlePositionDiffersFromKitS`
- Meaning: Title position differs from the kit's title rule for its layout.
- Severity: info
- Raised by: lint with a brand kit in `LintOptions`, `checkBrandKit`
- Threshold: the tolerance of the title rule
- Suggested operation: `applyBrandKit`, unless the title is locked
- Cause: The title was moved away from the place that the kit has for the layout.
- Example: A title that is 12 pt lower than on the other slides of the same layout.

Remediation: Apply the suggested applyBrandKit, which moves the title to the place that the kit has for the layout of the slide, or move it with setBounds. Without a suggestion the title is locked. If all slides of the layout have it there on purpose, change the title rule of the kit.

## PSL4010

- Name: `PseudoLocalizedTextOverflows`
- Meaning: Pseudo-localized text overflows (translation risk).
- Severity: warning
- Raised by: no rule yet; it comes with pseudo-localization (FR-ENH-911)
- Threshold: none yet
- Suggested operation: `setAutofit` or `formatText`
- Cause: The text fills its shape, so that a longer translation does not fit.
- Example: A button with the text "Continue" that is as wide as the word.

Remediation: The finding states by how much the text would overflow once a translation makes it longer; the deck is unchanged. Apply the suggested setAutofit or formatText with a smaller size, or make room: enlarge the shape with setBounds or shorten the text.

## PSL4011

- Name: `ManualLineBreaksInsideLocalizableSentences`
- Meaning: Manual line breaks inside localizable sentences.
- Severity: info
- Raised by: no rule yet; it comes with pseudo-localization (FR-ENH-911)
- Threshold: none
- Suggested operation: none, because joining the lines is a decision about the text
- Cause: A line break stands in the middle of a sentence.
- Example: "We grow in<line break>every region."

Remediation: The finding gives the place of a break that cuts a sentence in two, which translation tools then see as two texts. Replace the break with a space and let the text wrap by itself; set the width of the shape with setBounds if the line should end there.

## PSL4020

- Name: `AIGeneratedContentWithoutDisclosureWhere`
- Meaning: AI-generated content without disclosure where policy requires it.
- Severity: warning
- Raised by: lint, when `LintOptions.AiDisclosure` asks for it
- Threshold: none
- Suggested operation: `addShape` with the visible text; none where the policy asks for a manifest, which needs the credentials of the owner
- Cause: The deck has a record of AI-generated content and nothing visible says so.
- Example: A slide with a generated picture and no note about it.

Remediation: The disclosure policy of the lint options asks for a disclosure of AI-generated content, and the slide has none. Apply the suggested operation, which adds the disclosure. Do not remove the record of the generation to clear the finding.

## PSL4030

- Name: `VBAAutoRunEntryPointPresent`
- Meaning: VBA auto-run entry point present.
- Severity: error
- Raised by: lint, `scanSecurity`
- Threshold: none
- Suggested operation: `sanitizeDocument` with `macros`
- Cause: The macro project has a procedure such as `Auto_Open`.
- Example: A `.pptm` file whose module runs `Auto_Open`.

Remediation: The macro project has a procedure that runs without a click when the file is opened or closed. Do not run it. Apply the suggested sanitizeDocument, which removes the macros, unless the user confirms that the deck needs them and trusts their source.

## PSL4031

- Name: `OLEPackageContainsExecutableOrScript`
- Meaning: OLE package contains an executable or script.
- Severity: error
- Raised by: lint, `scanSecurity`
- Threshold: none
- Suggested operation: `sanitizeDocument` with `oleExecutables`
- Cause: An embedded object has the signature or the extension of a program or a script.
- Example: An embedded package `invoice.pdf.exe`.

Remediation: An embedded object holds a program or a script, which a double click can start. Do not open it. Apply the suggested sanitizeDocument, which removes the object, unless the user confirms that the deck needs it and trusts its source.

## PSL4032

- Name: `ExternalLinkUsesNonHTTPSScheme`
- Meaning: External link uses a non-HTTPS scheme.
- Severity: warning
- Raised by: lint, `scanSecurity`
- Threshold: none
- Suggested operation: `sanitizeDocument` with `externalLinks`
- Cause: A link has the scheme `http`, `ftp` or another one, or is relative.
- Example: A picture that is linked from `http://example.com/logo.png`.

Remediation: The link leads outside the deck by an address that is not https, so what it returns can be read or changed on the way. Change it to the https address with setHyperlink if there is one, or apply the suggested sanitizeDocument, which removes the link.

## PSL4033

- Name: `JavascriptVbscript`
- Meaning: javascript:, vbscript: or file: hyperlink.
- Severity: error
- Raised by: lint, `scanSecurity`
- Threshold: none
- Suggested operation: `sanitizeDocument` with `unsafeLinks`
- Cause: A click runs a script or opens a local file or a program.
- Example: A button with the link `javascript:...`.

Remediation: The link runs a script or opens a local file when it is clicked. Apply the suggested sanitizeDocument or remove the link with removeHyperlinks. If a page was meant, set its https address with setHyperlink.

## PSL4034

- Name: `LinkTextDomainDiffersFromTarget`
- Meaning: Link text domain differs from the target domain.
- Severity: warning
- Raised by: lint, `scanSecurity`
- Threshold: none
- Suggested operation: `sanitizeDocument` with `unsafeLinks`
- Cause: The text of a link names another domain than its address.
- Example: The text `www.contoso.com` with a link to `https://example.org`.

Remediation: The text of the link shows one domain and the link leads to another, as in phishing. Ask the user which one is right, then correct the address with setHyperlink or the text with setText, or apply the suggested sanitizeDocument, which removes the link.

## PSL4040

- Name: `HiddenSlideOrHiddenShapeContains`
- Meaning: Hidden slide or hidden shape contains content.
- Severity: info
- Raised by: lint, `inspectDocument`
- Threshold: none
- Suggested operation: `sanitizeDocument` with `hiddenSlides` or `hiddenShapes`
- Cause: A slide or a shape is hidden and has content.
- Example: A hidden slide with salaries.

Remediation: Everyone who gets the file can read hidden slides and shapes. Tell the user what is hidden. Show it with setSlideHidden or setHidden if it belongs to the deck, or apply the suggested sanitizeDocument, which removes it.

## PSL4041

- Name: `ContentOutsideSlideArea`
- Meaning: Content outside the slide area.
- Severity: info
- Raised by: lint, `inspectDocument`
- Threshold: none
- Suggested operation: `sanitizeDocument` with `offSlideContent`
- Cause: A shape lies completely outside the slide.
- Example: A text box beside the slide with a remark for colleagues.

Remediation: The content lies outside the slide: the show leaves it out, but everyone who gets the file can read it. Move it onto the slide with setBounds if it belongs there, or apply the suggested sanitizeDocument, which removes it.

## PSL4042

- Name: `PersonalInformationInDocumentProperties`
- Meaning: Personal information in document properties.
- Severity: warning
- Raised by: lint, `inspectDocument`
- Threshold: none
- Suggested operation: `sanitizeDocument` with `personalDocumentProperties`
- Cause: The author, the last editor, the manager or the company has a value.
- Example: The author that an office program wrote when the file was made.

Remediation: The document properties name a person or an organization (author, last modified by, company or manager). Before the deck leaves the organization, apply the suggested sanitizeDocument, which removes them. Leave them if the user wants to be named.

## PSL4043

- Name: `CommentsPresent`
- Meaning: Comments present.
- Severity: info
- Raised by: lint, `inspectDocument`
- Threshold: none
- Suggested operation: `sanitizeDocument` with `comments`
- Cause: A slide has comments.
- Example: A comment of a review that ended.

Remediation: Everyone who gets the file can read the comments and the names of their authors. Settle the open ones first, then apply the suggested sanitizeDocument, which removes the comments. Leave them while the deck is under review.

## PSL4044

- Name: `PIIPatternDetected`
- Meaning: PII pattern detected (category and count; values are never echoed).
- Severity: warning
- Raised by: lint, `inspectDocument`
- Threshold: none
- Suggested operation: `sanitizeDocument` with `piiRedaction`
- Cause: A text looks like an e-mail address, a phone number or another personal value.
- Example: Two phone numbers in the notes of a slide.

Remediation: The finding gives the kind of personal data and the count, never the value. Read the text at the refs. If the data should not be there, apply the suggested sanitizeDocument, which replaces it with a mask, or rewrite the text with setText. Do not repeat the value in answers or logs.
