# Formatting operation error codes PSA1001 to PSA1015

The error catalog of the formatting operations (spec 10 section 12.5). Every code is in the embedded catalog (`codes.json`, generated from `eng/diagnostics/registry.json` and listed in [the code reference](../../reference/codes.md)), with the remediation text below; the operation sets `hint` from the facts of the request.

This page is written by hand next to `src/PowerSharp/Agent/Operations/Formatting/FormattingOperationErrors.cs`; the test `FormattingErrorCatalogTests` checks it.

## PSA1001

- Name: `InvalidColorValue`
- Meaning: Invalid color value.
- Severity: error
- Raised by: every formatting operation

Remediation: The color object is not valid. Give exactly one base member (theme, rgb, system or hsl), optionally with lumMod, lumOff, tint, shade, satMod or alpha where the base takes them (theme: all six; rgb and hsl: alpha only; system: none), for example {"theme": "accent1", "lumMod": 0.75}. The error names the member that is wrong. A color written as a string has its own codes: PSA0404 for an invalid color, PSA0405 for an unknown name, PSA0410 for a string that is too long.

## PSA1002

- Name: `InvalidGradient`
- Meaning: Invalid gradient (fewer than two stops, more than 1,024, or a position outside 0–1).
- Severity: error
- Raised by: `setFill`, `setLine`, `setBackground`

Remediation: A gradient needs 2 to 1024 stops, each with a position from 0 to 1 and a color.

## PSA1003

- Name: `UnknownPatternPreset`
- Meaning: Unknown pattern preset.
- Severity: error
- Raised by: `setFill`, `setLine`, `setBackground`

Remediation: The pattern preset is not known. Use one of the preset names that the error lists.

## PSA1004

- Name: `PictureFillImageNotFound`
- Meaning: Picture-fill image not found or not decodable.
- Severity: error
- Raised by: `setFill`, `setBackground`

Remediation: The picture of a fill cannot be used. Give an image: ref of the deck, a data URI or a path of a PNG, JPEG, GIF, BMP or TIFF image.

## PSA1005

- Name: `LineWidthOutOfRange`
- Meaning: Line width out of range.
- Severity: error
- Raised by: `setLine`

Remediation: A line is 0 to 1584 pt wide. Give a width in that range, such as 2pt.

## PSA1006

- Name: `UnknownDashPresetOrInvalidCustom`
- Meaning: Unknown dash preset or invalid custom dash.
- Severity: error
- Raised by: `setLine`

Remediation: Give a dash preset such as dash or sysDot, or an array of positive dash and space lengths in multiples of the width.

## PSA1007

- Name: `EffectOr3DParameterOut`
- Meaning: Effect or 3D parameter out of range.
- Severity: error
- Raised by: `setFill`, `setEffects`, `set3D`

Remediation: An effect or 3D value is outside its range. Give a value in the range that the error names.

## PSA1008

- Name: `TargetKindDoesNotSupport`
- Meaning: Target kind does not support this formatting.
- Severity: error
- Raised by: `setFill`, `setLine`, `setEffects`, `set3D`, `copyFormat`

Remediation: This kind of element does not have that formatting. Give auto shapes, connectors, pictures or groups, or use the operations of tables and charts.

## PSA1009

- Name: `PreservedOnlyContentCannotBeEdited`
- Meaning: Preserved-only content cannot be edited this way.
- Severity: error
- Raised by: `setEffects`

Remediation: The shape has an effect graph that cannot be edited effect by effect. Set merge to false to replace it, or remove it with none or inherit.

## PSA1010

- Name: `Unknown3DPreset`
- Meaning: Unknown 3D preset (camera, light rig, material, bevel).
- Severity: error
- Raised by: `set3D`

Remediation: The 3D preset is not known. Use one of the preset names that the error lists.

## PSA1011

- Name: `BackgroundTargetMustBeSlideLayout`
- Meaning: Background target must be a slide, layout, master, notes slide, notes master or handout master.
- Severity: error
- Raised by: `setBackground`

Remediation: A background belongs to a slide, layout, master, notes slide, notes master or handout master. Use setFill for shapes.

## PSA1012

- Name: `ThemeStyleIndexOutOfRange`
- Meaning: Theme style index out of range.
- Severity: error
- Raised by: `setBackground`

Remediation: The theme has no background style of that index. Give an index from 1 to the number that the error names.

## PSA1013

- Name: `GroupFillUsedOnShapeOutside`
- Meaning: Group fill used on a shape outside a group.
- Severity: error
- Raised by: `setFill`

Remediation: The fill group is for shapes inside a group. Give the shape a fill of its own, or group it first.

## PSA1014

- Name: `UnknownImageEffectOrParameter`
- Meaning: Unknown image effect or parameter.
- Severity: error
- Raised by: the picture operations

Remediation: The image effect cannot be applied. Use an effect and values that the error lists.

## PSA1015

- Name: `CopyFormatPartsIncompatibleWithTargetKind`
- Meaning: copyFormat parts incompatible with the target kind.
- Severity: error
- Raised by: `copyFormat`

Remediation: A requested part does not apply to the target. Leave parts out, or name only parts that both shapes have.
