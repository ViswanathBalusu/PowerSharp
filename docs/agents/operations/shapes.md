# Shape operations

The operations of spec 09 section 12.3. Refs come from the `DeckView`: in the examples `@slide` stands for the ref of a slide, `@a`, `@b` and `@c` for shapes on it, `@group` for a group and `@connector` for a connector. Every operation is atomic: when it reports an error, nothing changes. The schema of each operation is `schemas/agent/operations/<name>.schema.json`.

Value types:

- **Length**: a number of EMU or a string such as `"1in"`, `"2.5cm"`, `"12pt"` or `"50%"`. A percentage of `x` and `width` is of the slide width, of `y` and `height` of the slide height.
- **Bounds**: `{ "x": ..., "y": ..., "width": ..., "height": ... }`, all four lengths.
- **Lock names**: `grouping`, `ungrouping`, `select`, `rotate`, `aspectRatio`, `move`, `resize`, `editPoints`, `adjustHandles`, `changeArrowheads`, `changeShapeType`, `editText`, `drilldown` and `crop`; which ones a shape supports depends on its kind.

A shape with a lock refuses the change unless the operation says `overrideLocks: true` (where the operation has that member).

## addShape

Adds a shape to `parent`: an `autoShape` with a `preset`, a `textBox`, a `line` from `from` to `to`, or a `connector` between `start` and `end`. An end is a shape with a `site` (an index or `"auto"`) or a point `x`, `y`. `text` is a string or a list of paragraphs; `adjustments` sets adjust values by name; `zIndex` 0 is the back.

```json
{ "op": "addShape", "parent": "@slide", "kind": "autoShape", "preset": "roundRect", "bounds": { "x": "1in", "y": "1in", "width": "3in", "height": "1in" }, "text": "Revenue" }
```

```json
{ "op": "addShape", "parent": "@slide", "kind": "connector", "preset": "bentConnector3", "start": { "shape": "@a", "site": "auto" }, "end": { "shape": "@b", "site": "auto" } }
```

## duplicateShape

Copies a shape and what is inside it, by default 12 points right and down on the same slide. `toParent` copies it elsewhere; `offset` gives the distance.

```json
{ "op": "duplicateShape", "target": "@a", "offset": { "dx": "1in", "dy": 0 } }
```

## setZOrder

Changes the drawing order of shapes that have the same parent: `bringToFront`, `sendToBack`, `bringForward`, `sendBackward`, or `moveTo` with `index`. A step goes to the next overlapping shape unless `step` is `onePosition`.

```json
{ "op": "setZOrder", "targets": ["@a"], "action": "bringToFront" }
```

## setRotation

Sets the clockwise rotation in degrees, or adds it with `relative`.

```json
{ "op": "setRotation", "target": "@a", "degrees": 45 }
```

## setFlip

Sets `horizontal` and `vertical` flips, or with `toggle` reverses the ones that are `true`.

```json
{ "op": "setFlip", "target": "@a", "horizontal": true, "toggle": true }
```

## alignShapes

Aligns shapes of one parent `left`, `center`, `right`, `top`, `middle` or `bottom`, against the selection (default), the `slide` or a `keyShape`. `bounds` says what is measured: `frame`, `rotatedFrame` (default) or `visual`.

```json
{ "op": "alignShapes", "targets": ["@a", "@b"], "alignment": "left" }
```

## distributeShapes

Spaces shapes evenly along `direction`, or with a fixed gap `spacing`. Distributing the selection with equal gaps needs three shapes.

```json
{ "op": "distributeShapes", "targets": ["@a", "@b", "@c"], "direction": "horizontal", "relativeTo": "slide" }
```

## group

Groups two or more shapes of one parent. Placeholders cannot be grouped.

```json
{ "op": "group", "targets": ["@a", "@b"], "name": "Legend" }
```

## ungroup

Puts the children of a group back into its parent, where they are on the slide.

```json
{ "op": "ungroup", "target": "@group" }
```

## deleteElement

Deletes shapes and what depends on them. The operation is destructive.

```json
{ "op": "deleteElement", "targets": ["@c"] }
```

## setBounds

Moves and resizes a shape. The values are those of the frame without rotation, in the space of the parent. `anchor` says which point `x` and `y` give; `keepAspect` keeps the proportions; `connectors` is `follow`, `reroute` or `none`; `snap` snaps to other shapes and the slide.

```json
{ "op": "setBounds", "target": "@a", "x": "1in", "width": "25%", "keepAspect": true }
```

## setGeometry

Changes the preset and the adjust values and keeps frame, formatting and text. `resetAdjustments` first restores the defaults.

```json
{ "op": "setGeometry", "target": "@a", "preset": "roundRect", "adjustments": { "adj": 25000 } }
```

## setCustomGeometry

Gives a shape its own outline, from `paths` with commands such as `["M", x, y]`, `["L", x, y]`, `["Q", ...]`, `["C", ...]`, `["A", wR, hR, start, swing]` and `["Z"]`, or from SVG path data in `svgPath` with a `viewBox`.

```json
{ "op": "setCustomGeometry", "target": "@a", "paths": [{ "width": 100, "height": 100, "commands": [["M", 0, 0], ["L", 100, 0], ["L", 50, 100], ["Z"]] }] }
```

## connectShapes

Glues a connector to two shapes and routes it. Without `connector` it adds one, which needs `start` and `end`.

```json
{ "op": "connectShapes", "start": { "shape": "@a", "site": "auto" }, "end": { "shape": "@b", "site": 1 }, "routing": "elbow" }
```

## rerouteConnector

Routes connectors again between the nearest connection sites, as PowerPoint does, or around other shapes with `mode` `smart`.

```json
{ "op": "rerouteConnector", "targets": ["@connector"] }
```

## setAltText

Sets the alternative text of a shape; `null` removes it. `title` sets a title of the text.

```json
{ "op": "setAltText", "target": "@a", "altText": "Revenue grew from 2 to 5 million euros in 2026." }
```

## setDecorative

Marks a shape as decoration, which screen readers skip; the alternative text is removed unless `clearAltText` is `false`.

```json
{ "op": "setDecorative", "target": "@a", "decorative": true }
```

## setShapeName

Renames a shape.

```json
{ "op": "setShapeName", "target": "@a", "name": "Revenue chart" }
```

## setHidden

Hides shapes or shows them again.

```json
{ "op": "setHidden", "targets": ["@a"], "hidden": true }
```

## setLocks

Sets (`true`) or removes (`false`) locks; a lock that is not named stays.

```json
{ "op": "setLocks", "target": "@a", "locks": { "move": true, "resize": true } }
```

## setHyperlink

Sets or removes (`"link": null`) the `click` or `hover` action of a shape or of text.

```json
{ "op": "setHyperlink", "target": "@a", "event": "click", "link": { "action": "url", "url": "https://example.com" } }
```

## removeHyperlinks

Removes the hyperlinks and click or hover actions of every shape and text of the `scope` (the `deck` or a slide); `trigger` is `any` (default), `click` or `hover`. The operation is destructive.

```json
{ "op": "removeHyperlinks", "scope": "deck", "trigger": "hover" }
```

## mergeTextBoxes

Joins 2 to 100 text boxes of one slide, such as the lines of an imported page. The first one gets the paragraphs of the others with their formatting and the frame around all of them; the others are deleted. `order` is `reading`, as the texts are read on the slide, or `given`, as `targets` lists them. The text boxes have to be in the same group or in none (`PSA3112`).

```json
{ "op": "addShape", "parent": "@slide", "kind": "textBox", "bounds": { "x": "1in", "y": "1in", "width": "4in", "height": "0.5in" }, "text": "First line", "as": "one" },
{ "op": "addShape", "parent": "@slide", "kind": "textBox", "bounds": { "x": "1in", "y": "1.5in", "width": "4in", "height": "0.5in" }, "text": "Second line", "as": "two" },
{ "op": "mergeTextBoxes", "targets": ["$one", "$two"] }
```

## Error codes

| Code | Meaning | What to do |
|---|---|---|
| `PSA0901` | Unknown preset geometry name. | The preset geometry name is not an ST_ShapeType token. Use one of the nearest tokens the error lists, written exactly as listed (case-sensitive, such as rect or roundRect); the display name beside each token says what the shape looks like. |
| `PSA0902` | Unknown adjustment name or value outside the preset's range. | The adjustment name is not one of the preset's adjustments, or its value is outside the allowed range. Use a name from the list in the error and a value between the minimum and maximum it gives; omit the adjustment to keep the default. |
| `PSA0903` | The parent cannot contain shapes. | The parent you named cannot contain shapes, for example a picture, a table or a chart. Use a slide, layout, master, notes page or group as the parent; the error names the parent kinds that are valid for this operation. |
| `PSA0904` | Grouping needs two or more shapes with the same parent. | Grouping needs at least two shapes, and all of them must have the same parent. List two or more targets from one slide or one group; the error lists the parent of each target so you can drop or move the odd one out. |
| `PSA0905` | The shape is locked against this change. | The shape has a lock that forbids this change. The error names the lock. Remove the lock with setLocks, or repeat the operation with overrideLocks set to true when the change is intended. |
| `PSA0906` | Placeholders cannot be grouped. | Placeholders cannot be grouped, because a placeholder takes its place from the layout. Leave the placeholder targets out of the group (the error names them), or convert the placeholder to an ordinary shape first. |
| `PSA0907` | Ungroup dropped group-level formatting or animations (warning). | Warning: ungrouping dropped formatting or animations that belonged to the group itself, since the children cannot hold them. The warning lists what was dropped; apply the formatting to the child shapes again if it is still wanted. |
| `PSA0908` | The shape kind does not support rotation or flips. | The shape kind does not support rotation or flips, for example a table or a chart frame. The error names the kind. Rotate or flip only auto shapes, text boxes, lines, pictures and groups. |
| `PSA0909` | Invalid custom geometry. | The custom geometry is invalid. The error points at the path and the command that is wrong. Fix that command: every path needs a start point, a command needs the number of points its kind takes, and all numbers must be finite. |
| `PSA0910` | Connection site index out of range. | The connection site index is outside the target shape's sites. The error gives the number of sites the target has; use an index from 0 up to that number minus one, or use "auto" to let the library pick the nearest site. |
| `PSA0911` | Decorative shape given alternative text (warning). | Warning: the shape is marked decorative but was given alternative text. Decorative shapes should have none. Call setDecorative with false when the shape carries meaning, or remove the alternative text. |
| `PSA0912` | Duplicate shape name on the slide (warning). | Warning: another shape on the slide has the same name. Names do not have to be unique, but lookups by name become ambiguous. Use the suggested unique name with setShapeName, or refer to shapes by ref instead of by name. |
| `PSA0913` | Lock not applicable to the shape kind. | The lock does not apply to this kind of shape. The error lists the locks that the kind supports; use one of those names, or leave the lock out. |
| `PSA0914` | Too few shapes for the arrangement. | There are too few shapes for the arrangement. The error states the minimum (distributeShapes needs three shapes when it distributes the selection without spacing; alignShapes warns that one shape aligned to the selection changes nothing). Add the missing targets, or set spacing. |
| `PSA0915` | Targets have different parents, trees or presentations. | The targets do not share one parent, one tree or one presentation. The error lists the parents. Pick targets that all belong to the same slide or group in the same presentation, or run the operation once for each parent. |
| `PSA0916` | SVG path data error. | The SVG path data is invalid or too large. The error gives the character offset of the problem and the token that was expected there; fix the text at that offset. The grammar is the SVG path d attribute (M, L, H, V, C, S, Q, T, A, Z); at most 1 MiB and 100,000 commands are accepted. |
| `PSA0917` | Coordinate out of range. | A coordinate is outside the range that a presentation can hold. The error gives the allowed range in EMU. Use a smaller value, or a value that keeps the shape on the slide. |
| `PSA0918` | Smart routing fell back to standard routing (warning). | Warning: smart routing could not be used and the connector was routed with standard routing instead. The warning names the blocking reason, such as no free route or a target on another slide. Choose routing straight, elbow or curved to avoid the warning. |

## Lint rules

| Rule | Severity | Finding | Fix |
|---|---|---|---|
| `PSL0901` | info | Shapes on one slide share a name, or a shape has an empty name. | setShapeName with unique names |
| `PSL0902` | info | Group with a single child. | ungroup |
| `PSL0903` | info | Connector end unattached but within 6 pt of a connection site. | connectShapes with that site |
| `PSL0904` | warning | Connector end references a missing shape or site. | rerouteConnector, or connectShapes |
| `PSL0905` | info | Rotation within 1° of a multiple of 90° but not equal to it. | setRotation to the multiple |
| `PSL0906` | warning | Degenerate shape: zero width or height for a non-line kind, or geometry without a visible path. | deleteElement |
| `PSL0907` | info | Exact duplicate shapes stacked (same kind, frame, geometry, formatting and text). | deleteElement on the upper duplicate |
| `PSL0908` | info | Upside-down text: text shape with flipV or rotation between 91° and 269° and horizontal text. | setFlip or setRotation |
| `PSL0909` | info | Uneven spacing: three or more shapes in a row or column whose gaps differ by 0.5–4 pt. | distributeShapes |
| `PSL0910` | info | Groups nested deeper than 5 levels. | ungroup on inner levels |
