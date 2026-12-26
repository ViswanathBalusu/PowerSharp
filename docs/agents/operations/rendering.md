# Rendering operations and measured fields

The operations of spec 24 section 12.2 set how pages are drawn, and the fields of section 12.1 say how they are drawn. Refs come from the `DeckView`: in the examples `@slide` stands for the ref of a slide, `@layout` for its layout, and `@a` and `@b` for shapes on the slide. Both operations are atomic: when one reports an error, nothing changes. The schema of each operation is `schemas/agent/operations/<name>.schema.json`.

## setBlackWhiteMode

Sets how shapes are drawn when a page is printed or exported in grayscale or in black and white. In color nothing changes. `mode` is one of these, or `null`, which removes the mode, so that the shape has that of its group, else `automatic`:

| Mode | How the shape is drawn |
|---|---|
| `color` | in its colors |
| `automatic` | as PowerPoint chooses for its fill, line and text |
| `gray` | in shades of gray |
| `lightGray` | in light shades of gray |
| `inverseGray` | in shades of gray with light and dark exchanged |
| `grayWhite` | in gray and white |
| `blackGray` | in black and gray |
| `blackWhite` | in black and white only |
| `black` | all in black |
| `white` | all in white |
| `hidden` | not at all |

`targets` has the refs of the shapes. A shape that has the mode already is not in `changed`.

```json
{ "op": "setBlackWhiteMode", "targets": ["@a", "@b"], "mode": "automatic" }
```

```json
{ "op": "setBlackWhiteMode", "targets": ["@a"], "mode": null }
```

## setBackgroundGraphicsVisible

Shows or hides the graphics of the master behind a slide or a layout, such as logos and lines. On a slide this concerns the graphics of its layout too. The background and the placeholders stay. On a layout it changes every slide that uses the layout.

```json
{ "op": "setBackgroundGraphicsVisible", "target": "@slide", "visible": false }
```

```json
{ "op": "setBackgroundGraphicsVisible", "target": "@layout", "visible": true }
```

## Measured fields of the view

`presentation.Describe(options, measure: true)` of the package `PowerSharp.Rendering` lays out and draws the slides as an export does, without making pixels, and adds these fields to the view. The same deck with the same fonts always gives the same values. A field is absent when an element cannot be measured, for example because it is hidden: absent means unknown, never zero.

| Field | Detail | On | Value |
|---|---|---|---|
| `backgroundGraphicsHidden` | outline | slide | `true` when the slide hides the graphics of its layout and master; absent otherwise |
| `visualBounds` | layout | shape | `{ xPt, yPt, cxPt, cyPt, xPct, yPct, cxPct, cyPct }`: the box of all that the shape draws, with its line, effects and rotation, in points and in percent of the slide |
| `offSlideFraction` | layout | shape | the share of the shape beside the slide, from 0 to 1 |
| `occludedBy` | layout | shape | the refs of the opaque elements above that each cover more than half of the shape; empty when there are none |
| `textOverflow` | layout | shape with text | `{ points, lines }`: how much higher the text is than its area, and how many lines reach out of it; zeros when it fits |
| `minFontSize` | layout | shape with text | the smallest size of the text in points as it is drawn, after shrinking to fit |
| `bwMode` | style | shape | the mode of `setBlackWhiteMode`, when the shape has one of its own |
| `renderComplexity` | full | slide | `{ commands, rasterIslands, rasterIslandShare }`: the drawing commands of the slide, the areas that a PDF export has to store as pictures, and their area as a share of the slide, above 1 when they lie on each other |

What to do with them: `offSlideFraction` above 0 asks for `setBounds`, an entry in `occludedBy` for `setBounds` or `setZOrder`, and `textOverflow` above 0 for shorter text, `fitText` or `setAutofit`.

## Error codes

| Code | Meaning | What to do |
|---|---|---|
| `PSA2401` | A measuring request needs `PowerSharp.Rendering`, which is not available. | Use the `Describe` of that package, or ask for the view without `measure`. See [PSA24xx](../codes/PSA24xx.md). |
| `PSA3803` | The target does not exist. | Read the deck again and use a ref from it. |
| `PSA3804` | The target has another kind: `setBlackWhiteMode` takes shapes, and `setBackgroundGraphicsVisible` a slide or a layout. | Give a ref of the kind that `expected` lists. |
| `PSA3805` | The mode is not one of the table above. | Give a mode that `expected` lists, or `null`. |
| `PSA3806` | `targets` is empty. | List the refs of one or more shapes. |

## Lint rules

These rules are about what is drawn. All but `PSL2403` need `PowerSharp.Rendering`; without it they are skipped with a note. The thresholds, examples and remediation of each are in [PSL24xx](../codes/PSL24xx.md).

| Rule | Severity | Reports | Suggested operation |
|---|---|---|---|
| `PSL2401` | warning | An element that opaque elements above it hide by 90 percent or more. | `setZOrder`, when it hides nothing else |
| `PSL2402` | info | A visible slide that draws nothing but its background and master graphics. | none |
| `PSL2403` | warning | A link to a hidden or missing slide. | `setSlideHidden` or `setHyperlink` |
| `PSL2404` | info | Notes that overflow their placeholder on the notes page. | `setAutofit` |
| `PSL2405` | info | Fills that differ in hue and not in gray. | none |
| `PSL2406` | info | An element that is seen in color and not in black and white. | `setBlackWhiteMode` |
| `PSL2407` | info | A slide that is slow to export to a fixed-layout file. | none |

## Where this is tested

| What | Test |
|---|---|
| Both operations: valid values, each error, dry run, undo, rollback, and the examples of this page | `tests/PowerSharp.Tests/Agent/Operations/RenderingOperationsTests.cs` |
| Both operations: a dry run saves the same file | `tests/PowerSharp.Tests/Agent/Operations/DryRunSaveTests.cs` |
| The measured fields, and `PSA2401` | `tests/PowerSharp.Rendering.Tests/Agent/View/MeasuredDeckViewTests.cs` |
| `PSL2401` to `PSL2404`: positive and negative decks, and the suggested operations resolve the finding | `tests/PowerSharp.Rendering.Tests/Agent/Lint/SceneLintRulesTests.cs` |
| `PSL2405` and `PSL2407`: positive and negative decks, and the thresholds | `tests/PowerSharp.Rendering.Tests/Agent/Lint/ColorAndComplexityLintTests.cs` |
| `PSL2406`: positive and negative decks, and the suggested operation resolves the finding | `tests/PowerSharp.Rendering.Tests/Agent/Lint/BlackWhiteLintTests.cs` |
