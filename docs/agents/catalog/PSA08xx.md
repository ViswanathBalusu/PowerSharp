# Theme operation error codes PSA0801 to PSA0810

The error catalog of the theme operations (spec 08 section 12.4). The operation sets `hint` from the facts of the request, so the hint of a real error is more specific than the remediation here.

## PSA0801

- Name: `ThemeSourceInvalid`
- Meaning: The source is not a theme or a deck.
- Severity: error

Remediation: Give exactly one source that can be read: a built-in theme name, the blob of a theme file or deck, or the name of a deck that the host opened for this batch.

## PSA0802

- Name: `UnknownBuiltInTheme`
- Meaning: The built-in theme name is unknown.
- Severity: error

Remediation: The hint lists the available names.

## PSA0803

- Name: `InvalidThemeColor`
- Meaning: A theme color is an invalid literal or scheme reference.
- Severity: error

Remediation: Write a theme color as a hex color, a named color or a color object; a theme slot cannot refer to another theme color.

## PSA0804

- Name: `InvalidScriptCode`
- Meaning: A script code is not four letters.
- Severity: error

Remediation: Name a script with its four-letter ISO 15924 code, for example Jpan, Hans, Arab or Hebr.

## PSA0805

- Name: `FormatStyleIndexOutOfRange`
- Meaning: The format style index is outside the list.
- Severity: error

Remediation: Use an index from 1 to the number of entries of the list; the error says how many the list has.

## PSA0806

- Name: `UnknownColorVariant`
- Meaning: The color variant is unknown.
- Severity: error

Remediation: Use the name or the zero-based index of a color variant that the theme has; the error lists the names.

## PSA0807

- Name: `InvalidColorMap`
- Meaning: The color map is "master" on a master, or a mapping misses names.
- Severity: error

Remediation: Use "default", "inverted" or an object that names all twelve mappings with their slots; "master" is only for a slide, layout or notes page.

## PSA0808

- Name: `ThemeOverrideTargetNotAllowed`
- Meaning: The target kind cannot carry a theme override.
- Severity: error

Remediation: Target a slide, layout or notes page; change the theme of a master with setThemeColors, setThemeFonts or setThemeFormatStyle.

## PSA0809

- Name: `ShapeStyleIndexOutOfRange`
- Meaning: The shape style index is past the end of the list.
- Severity: error

Remediation: The hint gives the list sizes.

## PSA0810

- Name: `ShapeKindHasNoStyle`
- Meaning: The shape kind has no style reference.
- Severity: error

Remediation: Target an autoshape, a connector or a picture; other shape kinds have no style reference, so set their formatting instead.
