# Formatting operations

The operations of spec 10 section 12. Refs come from the `DeckView`: in the examples `@slide` stands for the ref of a slide, `@a` and `@b` for shapes on it and `@picture` for a picture. Every operation is atomic: when it reports an error, nothing changes. The schema of each operation is `schemas/agent/operations/<name>.schema.json`.

Value types:

- **Color**: `#RRGGBB`, a theme slot such as `accent1`, a preset color name, or an object with one base (`theme`, `rgb`, `system` or `hsl`) and adjustments such as `lumMod`.
- **Fill**: a string (`none`, `inherit`, `group`, `background` or a color) or an object with `type`.
- **Line width**: a length from 0 to 1584 pt. **Ratios** are numbers from 0 to 1, **angles** are degrees.

## setFill

Sets the fill. A string is `none`, `inherit` (removes the declared fill), `group`, `background` or a color; an object has a `type` of `solid`, `gradient`, `pattern` or `picture`.

```json
{ "op": "setFill", "targets": ["@a"], "fill": { "type": "gradient", "angle": 90, "stops": [{ "position": 0, "color": "accent1" }, { "position": 1, "color": "#FFFFFF" }] } }
```

## setLine

Sets the outline. An object changes the members that it names: `width`, `color` or `fill`, `dash`, `cap`, `join`, `compound`, `alignment`, `head`, `tail`, `sketch`. `none` draws no line, `inherit` removes the declared one.

```json
{ "op": "setLine", "targets": ["@a"], "line": { "width": "2pt", "color": "accent2", "dash": "dash" } }
```

## setEffects

Sets shadows, glow, soft edge, reflection, blur and fill overlay. A string is `none`, `inherit` or a quick preset such as `mediumShadow`; in an object each effect is its parameters, a preset name or `null` to remove it. `merge` (default `true`) keeps the effects that are not named.

```json
{ "op": "setEffects", "targets": ["@a"], "effects": { "outerShadow": "mediumShadow", "glow": null } }
```

## setImageEffects

Recolors pictures and picture fills, with `effects` (one or a list, in chain order) or a recolor `preset` such as `grayscale` or `sepia`. `append` adds to the effects that the picture has.

```json
{ "op": "setImageEffects", "targets": ["@picture"], "preset": "grayscale" }
```

## set3D

Sets the 3D `scene` (camera, light rig) and `shape` (bevel, extrusion, contour, material); `null` removes one, an object changes the members that it names. A group takes only `scene`.

`preset` names a quick 3D preset, which sets the camera and the light and, where it has them, the bevels, the extrusion, the contour and the material; `scene` and `shape` of the same operation then change members of it:

- the surface, seen from the front: `softBevel`, `crispBevel`, `pillow`, `pressedInset`, `metalPlate`, `glassTile`
- the view, also for groups: `isometricLeft`, `isometricRight`, `isometricFloor`, `perspectiveTilt`, `perspectiveLeft`, `perspectiveRight`
- a solid that is turned: `isometricBlock`, `obliqueBlock`, `raisedCard`

```json
{ "op": "set3D", "targets": ["@a"], "preset": "softBevel" }
```

```json
{ "op": "set3D", "targets": ["@a"], "scene": { "camera": { "preset": "perspectiveFront" } }, "shape": { "bevelTop": { "preset": "circle", "width": "6pt", "height": "6pt" } } }
```

## setBackground

Sets the background of a slide, layout, master, notes slide, notes master or handout master with a `fill`, a `themeStyle` (`index`, `color`) or `effects`; `shadeToTitle` shades a gradient toward the title.

```json
{ "op": "setBackground", "target": "@slide", "fill": "bg2" }
```

## copyFormat

Copies formatting from one shape to others. `parts` is any of `fill`, `line`, `effects`, `threeD` and `style`; all that apply by default. With a text source it copies text formatting.

```json
{ "op": "copyFormat", "source": "@a", "targets": ["@b"], "parts": ["fill", "line"] }
```

## Error codes

Color strings also report `PSA0404`, `PSA0405` and `PSA0410`.

| Code | Meaning | What to do |
|---|---|---|
| `PSA1001` | Invalid color value. | The color object is not valid. Give exactly one base member (theme, rgb, system or hsl), optionally with lumMod, lumOff, tint, shade, satMod or alpha where the base takes them (theme: all six; rgb and hsl: alpha only; system: none), for example {"theme": "accent1", "lumMod": 0.75}. The error names the member that is wrong. A color written as a string has its own codes: PSA0404 for an invalid color, PSA0405 for an unknown name, PSA0410 for a string that is too long. |
| `PSA1002` | Invalid gradient (fewer than two stops, more than 1,024, or a position outside 0–1). | A gradient needs 2 to 1024 stops, each with a position from 0 to 1 and a color. |
| `PSA1003` | Unknown pattern preset. | The pattern preset is not known. Use one of the preset names that the error lists. |
| `PSA1004` | Picture-fill image not found or not decodable. | The picture of a fill cannot be used. Give an image: ref of the deck, a data URI or a path of a PNG, JPEG, GIF, BMP or TIFF image. |
| `PSA1005` | Line width out of range. | A line is 0 to 1584 pt wide. Give a width in that range, such as 2pt. |
| `PSA1006` | Unknown dash preset or invalid custom dash. | Give a dash preset such as dash or sysDot, or an array of positive dash and space lengths in multiples of the width. |
| `PSA1007` | Effect or 3D parameter out of range. | An effect or 3D value is outside its range. Give a value in the range that the error names. |
| `PSA1008` | Target kind does not support this formatting. | This kind of element does not have that formatting. Give auto shapes, connectors, pictures or groups, or use the operations of tables and charts. |
| `PSA1009` | Preserved-only content cannot be edited this way. | The shape has an effect graph that cannot be edited effect by effect. Set merge to false to replace it, or remove it with none or inherit. |
| `PSA1010` | Unknown 3D preset (camera, light rig, material, bevel). | The 3D preset is not known. Use one of the preset names that the error lists. |
| `PSA1011` | Background target must be a slide, layout, master, notes slide, notes master or handout master. | A background belongs to a slide, layout, master, notes slide, notes master or handout master. Use setFill for shapes. |
| `PSA1012` | Theme style index out of range. | The theme has no background style of that index. Give an index from 1 to the number that the error names. |
| `PSA1013` | Group fill used on a shape outside a group. | The fill group is for shapes inside a group. Give the shape a fill of its own, or group it first. |
| `PSA1014` | Unknown image effect or parameter. | The image effect cannot be applied. Use an effect and values that the error lists. |
| `PSA1015` | copyFormat parts incompatible with the target kind. | A requested part does not apply to the target. Leave parts out, or name only parts that both shapes have. |

## Lint rules

| Rule | Severity | Finding | Fix |
|---|---|---|---|
| `PSL1001` | info | Gradient whose stops all resolve to the same color. | setFill solid with that color |
| `PSL1002` | warning | Invisible shape: no fill, no visible line, no text, no effects (not a placeholder, picture or graphic frame). | deleteElement, or setLine |
| `PSL1003` | info | Fill alpha below 5% on a shape without line and text. | setFill "none" |
| `PSL1004` | info | Line thinner than 0.25 pt that is not a hairline (width > 0). | setLine width 0.75 pt |
| `PSL1005` | warning | Stretched picture fill whose aspect ratio deviates more than 2% from the image. | setFill picture mode: "cover" |
| `PSL1006` | info | Blur, glow or soft-edge radius above 25% of the shape's short side. | setEffects with a smaller radius |
| `PSL1007` | info | Formatting that renders approximately (3D, effect DAG, sketched lines). | set3D null, setEffects, or setLine sketch none |
| `PSL1008` | warning | Linked picture fill or background that cannot be resolved. | setFill with an embedded image |
| `PSL1009` | info | Picture fill or background image below 150 DPI at its displayed size. | Replace the image (no mechanical fix) |
| `PSL1010` | info | More than three effects on one shape. | setEffects removing the extra effects |
