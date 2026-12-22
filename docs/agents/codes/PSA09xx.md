# Shape operation error codes PSA0901 to PSA0918

The error catalog of the shape operations (spec 09 section 12.4, FR-SHP-402). Every code is in the embedded catalog (`codes.json`, generated from `eng/diagnostics/registry.json` and listed in [the code reference](../../reference/codes.md)), with the remediation text below; the operation sets `hint` from the facts of the request, so the hint of a real error is more specific than the text here. The warnings (PSA0907, PSA0911, PSA0912, PSA0918) are attached to the result of an operation that succeeded and never fail it.

This page is written by hand next to `src/PowerSharp/Agent/Operations/Shapes/ShapeOperationErrors.cs`; the test `ShapeErrorCatalogTests` checks that it has a section with the catalog remediation text for each code.

## PSA0901

- Name: `UnknownPresetGeometryName`
- Meaning: Unknown preset geometry name.
- Severity: error
- Raised by: `addShape` and `setGeometry` (the `preset` member)

Remediation: The preset geometry name is not an ST_ShapeType token. Use one of the nearest tokens the error lists, written exactly as listed (case-sensitive, such as rect or roundRect); the display name beside each token says what the shape looks like.

Example: The preset 'trapezoid2' is not an ST_ShapeType token. Hint: Did you mean one of: trapezoid (Trapezoid), triangle (Isosceles Triangle)? Tokens are case-sensitive.

## PSA0902

- Name: `UnknownAdjustmentNameOrValueOutside`
- Meaning: Unknown adjustment name or value outside the preset's range.
- Severity: error
- Raised by: `addShape` and `setGeometry` (the `adjustments` member)

Remediation: The adjustment name is not one of the preset's adjustments, or its value is outside the allowed range. Use a name from the list in the error and a value between the minimum and maximum it gives; omit the adjustment to keep the default.

Example: The preset 'roundRect' has no adjustment 'adj9'. Hint: Use one of these adjustments: adj (default 16667, from 0 to 50000).

## PSA0903

- Name: `ParentCannotContainShapes`
- Meaning: The parent cannot contain shapes.
- Severity: error
- Raised by: `addShape` (the `parent` member) and `duplicateShape` (the `toParent` member)

Remediation: The parent you named cannot contain shapes, for example a picture, a table or a chart. Use a slide, layout, master, notes page or group as the parent; the error names the parent kinds that are valid for this operation.

Example: A parent of kind 'table' cannot contain shapes. Hint: Use a parent of one of these kinds: slide, layout, master, notes, group.

## PSA0904

- Name: `GroupingNeedsTwoOrMoreShapes`
- Meaning: Grouping needs two or more shapes with the same parent.
- Severity: error
- Raised by: `group` (the `targets` member)

Remediation: Grouping needs at least two shapes, and all of them must have the same parent. List two or more targets from one slide or one group; the error lists the parent of each target so you can drop or move the odd one out.

Example: Grouping needs two or more shapes; the request has 1. Hint: List at least two shapes of one parent in targets.

## PSA0905

- Name: `ShapeIsLockedAgainstThisChange`
- Meaning: The shape is locked against this change.
- Severity: error
- Raised by: `setBounds`, `setRotation`, `group`, `ungroup`, `setCustomGeometry` and the other operations that change a locked aspect of a shape (the message names the lock)

Remediation: The shape has a lock that forbids this change. The error names the lock. Remove the lock with setLocks, or repeat the operation with overrideLocks set to true when the change is intended.

Example: The shape slide:257/shape:4 has the lock 'move', which forbids this change. Hint: Repeat the operation with overrideLocks: true if the change is intended.

## PSA0906

- Name: `PlaceholdersCannotBeGrouped`
- Meaning: Placeholders cannot be grouped.
- Severity: error
- Raised by: `group` (the `targets` member)

Remediation: Placeholders cannot be grouped, because a placeholder takes its place from the layout. Leave the placeholder targets out of the group (the error names them), or convert the placeholder to an ordinary shape first.

Example: The targets include placeholders: slide:257/shape:2. Hint: Remove these placeholders from targets, or turn them into ordinary shapes before grouping.

## PSA0907

- Name: `UngroupDroppedGroupLevelFormatting`
- Meaning: Ungroup dropped group-level formatting or animations (warning).
- Severity: warning
- Raised by: `ungroup`

Remediation: Warning: ungrouping dropped formatting or animations that belonged to the group itself, since the children cannot hold them. The warning lists what was dropped; apply the formatting to the child shapes again if it is still wanted.

Example: Ungrouping dropped: shadow, animation. Hint: Apply the dropped formatting to the child shapes again if it is still wanted.

## PSA0908

- Name: `ShapeKindDoesNotSupportRotation`
- Meaning: The shape kind does not support rotation or flips.
- Severity: error
- Raised by: `setRotation`, `setFlip`

Remediation: The shape kind does not support rotation or flips, for example a table or a chart frame. The error names the kind. Rotate or flip only auto shapes, text boxes, lines, pictures and groups.

Example: A shape of kind 'table' cannot be rotated. Hint: Only shapes of these kinds can be rotated: autoShape, textBox, line, picture, group.

## PSA0909

- Name: `InvalidCustomGeometry`
- Meaning: Invalid custom geometry.
- Severity: error
- Raised by: `setCustomGeometry`

Remediation: The custom geometry is invalid. The error points at the path and the command that is wrong. Fix that command: every path needs a start point, a command needs the number of points its kind takes, and all numbers must be finite.

Example: The custom geometry is invalid at path 0, command 2: a path must start with M. Hint: Fix path 0, command 2.

## PSA0910

- Name: `ConnectionSiteIndexOutOfRange`
- Meaning: Connection site index out of range.
- Severity: error
- Raised by: `addShape`, `connectShapes` (the `site` member)

Remediation: The connection site index is outside the target shape's sites. The error gives the number of sites the target has; use an index from 0 up to that number minus one, or use "auto" to let the library pick the nearest site.

Example: The connection site 9 does not exist; the shape has 4 sites. Hint: Use a site from 0 to 3, or "auto".

## PSA0911

- Name: `DecorativeShapeGivenAlternativeText`
- Meaning: Decorative shape given alternative text (warning).
- Severity: warning
- Raised by: `addShape`, `setAltText`

Remediation: Warning: the shape is marked decorative but was given alternative text. Decorative shapes should have none. Call setDecorative with false when the shape carries meaning, or remove the alternative text.

Example: Decorative shapes are hidden from assistive technology, so the alternative text will not be read. Hint: Call setDecorative with false if the shape carries meaning.

## PSA0912

- Name: `DuplicateShapeNameOnSlide`
- Meaning: Duplicate shape name on the slide (warning).
- Severity: warning
- Raised by: `addShape`, `setShapeName`

Remediation: Warning: another shape on the slide has the same name. Names do not have to be unique, but lookups by name become ambiguous. Use the suggested unique name with setShapeName, or refer to shapes by ref instead of by name.

Example: Another shape on the slide is already named 'Title'. Hint: Use a unique name such as 'Title 2' with setShapeName.

## PSA0913

- Name: `LockNotApplicableToShapeKind`
- Meaning: Lock not applicable to the shape kind.
- Severity: error
- Raised by: `setLocks`

Remediation: The lock does not apply to this kind of shape. The error lists the locks that the kind supports; use one of those names, or leave the lock out.

Example: The lock 'editPoints' does not apply to a shape of kind 'picture'. Hint: This kind supports these locks: select, move, resize, rotate, aspectRatio, crop.

## PSA0914

- Name: `TooFewShapesForArrangement`
- Meaning: Too few shapes for the arrangement.
- Severity: error
- Raised by: `distributeShapes`, `alignShapes`

Remediation: There are too few shapes for the arrangement. The error states the minimum (distributeShapes needs three shapes when it distributes the selection without spacing; alignShapes warns that one shape aligned to the selection changes nothing). Add the missing targets, or set spacing.

Example: 'distributeShapes' needs at least 3 shapes; the request has 2. Hint: Add targets until there are 3 or more, or give spacing.

## PSA0915

- Name: `TargetsHaveDifferentParentsTrees`
- Meaning: Targets have different parents, trees or presentations.
- Severity: error
- Raised by: `duplicateShape`, `setZOrder`, `alignShapes`, `distributeShapes`, `connectShapes`

Remediation: The targets do not share one parent, one tree or one presentation. The error lists the parents. Pick targets that all belong to the same slide or group in the same presentation, or run the operation once for each parent.

Example: The targets do not all belong to one parent in one presentation. Hint: Choose targets with one parent, or run the operation once for each parent.

## PSA0916

- Name: `SVGPathDataError`
- Meaning: SVG path data error.
- Severity: error
- Raised by: `setCustomGeometry` (the `svgPath` member)

Remediation: The SVG path data is invalid or too large. The error gives the character offset of the problem and the token that was expected there; fix the text at that offset. The grammar is the SVG path d attribute (M, L, H, V, C, S, Q, T, A, Z); at most 1 MiB and 100,000 commands are accepted.

Example: The SVG path data is invalid at character 14: expected a number. Hint: Fix the path text at character offset 14 (zero-based).

## PSA0917

- Name: `CoordinateOutOfRange`
- Meaning: Coordinate out of range.
- Severity: error
- Raised by: `addShape`, `setBounds` and every operation with a Length, Point or Bounds value

Remediation: A coordinate is outside the range that a presentation can hold. The error gives the allowed range in EMU. Use a smaller value, or a value that keeps the shape on the slide.

Example: The coordinate 27273042316901 EMU is outside -27273042329600 to 27273042316900 EMU. Hint: Use a coordinate from -27273042329600 to 27273042316900 EMU.

## PSA0918

- Name: `SmartRoutingFellBackToStandard`
- Meaning: Smart routing fell back to standard routing (warning).
- Severity: warning
- Raised by: `rerouteConnector`, `connectShapes` with `routing: smart`

Remediation: Warning: smart routing could not be used and the connector was routed with standard routing instead. The warning names the blocking reason, such as no free route or a target on another slide. Choose routing straight, elbow or curved to avoid the warning.

Example: Reason: no free route between the shapes. Hint: Remove the blocking reason, or set routing to straight, elbow or curved.
