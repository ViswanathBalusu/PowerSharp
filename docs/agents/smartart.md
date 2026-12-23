# SmartArt operations

The operations of spec 18. Refs come from the `DeckView`: `@slide` stands for the ref of a slide, `@frame` for the ref of a diagram, and `@plan`, `@scope` and `@build` for the refs of its nodes "Plan", "Scope" (a child of Plan) and "Build". Every operation is atomic: when it reports an error, nothing changes; correct what the error names and apply the batch again. The schema of each operation is `schemas/agent/operations/<name>.schema.json`, and `llms-full.txt` lists them.

## DeckView fields

A diagram is a node with `smartArt` (the layout as `member`, its styles and, from the Layout detail level, the category and the recommended number of nodes) and `nodes`; `smartArt.summary` is a sentence about its content (document text). At the Full level a hidden node has `hidden` and `hiddenReason`, and a view whose scope is one diagram has `smartArt.trace` with the reasons and, with a layout provider, the steps of the layout engine. Each node has its own ref, its text and its child nodes. Node refs stay valid while the node exists, also after it moves.

## addSmartArt

Adds a diagram. `layout` is a built-in layout name (`BasicBlockList` when left out) or `auto` for the one that is recommended for the nodes; the result then names it, with its reasons and two alternatives. `nodes` is the text tree; `outline` gives it as nested list text instead, one line per node (`"- Plan\n  - Scope\n- Build"`).

```json
{ "op": "addSmartArt", "target": "@slide", "layout": "BasicProcess", "bounds": { "x": "1in", "y": "1in", "width": "8in", "height": "4in" }, "nodes": [ { "text": "Plan" }, { "text": "Build" } ] }
```

Errors: PSA1803 names the layouts when the name is unknown; PSA1816 names the outline line with inconsistent indentation.

## addSmartArtNode

Adds a node under the diagram (`@frame`) or under a node, at `position` or last.

```json
{ "op": "addSmartArtNode", "target": "@frame", "text": "Ship" }
```

Errors: PSA1809 gives the valid positions.

## setSmartArtNodes

Replaces the whole tree, given as `nodes` or as `outline`.

```json
{ "op": "setSmartArtNodes", "target": "@frame", "nodes": [ { "text": "One" }, { "text": "Two", "children": [ { "text": "Detail" } ] } ] }
```

Errors: PSA1805 says what is wrong with the tree.

## setSmartArtNodeText

Sets the text of a node.

```json
{ "op": "setSmartArtNodeText", "target": "@plan", "text": "Design" }
```

Errors: PSA1802: take the node ref from a fresh `DeckView`.

## moveSmartArtNode

Moves a node below `parent` (a node or the diagram) at `position`.

```json
{ "op": "moveSmartArtNode", "target": "@scope", "parent": "@build", "position": 0 }
```

Errors: PSA1808: a node cannot move below itself.

## promoteSmartArtNode

Moves a node one level up.

```json
{ "op": "promoteSmartArtNode", "target": "@scope" }
```

Errors: PSA1806: a top node cannot be promoted.

## demoteSmartArtNode

Moves a node below the node before it.

```json
{ "op": "demoteSmartArtNode", "target": "@build" }
```

Errors: PSA1807: the first node of its level cannot be demoted.

## deleteSmartArtNode

Removes a node with its subtree, or, with `mode` `promoteChildren`, without it.

```json
{ "op": "deleteSmartArtNode", "target": "@plan", "mode": "promoteChildren" }
```

Errors: PSA1802: the node is gone already.

## setSmartArtNodeAssistant

Makes a node an assistant, in organization charts.

```json
{ "op": "setSmartArtNodeAssistant", "target": "@scope", "isAssistant": true }
```

Errors: PSA1810: the layout has no assistants; change it first.

## setOrgChartBranch

Sets how the branch below a node hangs, in organization charts.

```json
{ "op": "setOrgChartBranch", "target": "@plan", "branch": "bothHanging" }
```

Errors: PSA1810: the diagram is not an organization chart.

## setSmartArtLayout

Changes the layout and keeps the node formatting unless `keepNodeFormatting` is false. `auto` picks the recommended layout and reports the choice.

```json
{ "op": "setSmartArtLayout", "target": "@frame", "layout": "VerticalBulletList" }
```

Errors: PSA1803: use one of the names it lists.

## setSmartArtStyle

Sets the color style, the quick style or both.

```json
{ "op": "setSmartArtStyle", "target": "@frame", "colorStyle": "ColorfulAccentColors", "quickStyle": "IntenseEffect" }
```

Errors: PSA1804: use one of the names it lists.

## setSmartArtReversed

Turns the flow from right to left, or back.

```json
{ "op": "setSmartArtReversed", "target": "@frame", "reversed": true }
```

Errors: PSA1810: the layout has no direction.

## setSmartArtNodeFormat

Sets fill, line, effects or geometry of the shape of a node, or removes the overrides with `reset`.

```json
{ "op": "setSmartArtNodeFormat", "target": "@plan", "fill": "accent2" }
```

Errors: PSA1812: use one of the shape names it lists.

## setSmartArtNodePicture

Gives a node its picture, in picture layouts.

```json
{ "op": "setSmartArtNodePicture", "target": "@plan", "image": { "dataUri": "data:image/png;base64,iVBORw0KGgoAAAANSUhEUgAAAAEAAAABCAYAAAAfFcSJAAAADUlEQVR4nGP4z8DwHwAFAAH/iZk9HQAAAABJRU5ErkJggg==" } }
```

Errors: PSA1815: the node has no picture shape in this layout. The layout of this example shows none, so the batch is rejected with that code.

## setSmartArtBackground

Sets fill, line or effects behind the diagram.

```json
{ "op": "setSmartArtBackground", "target": "@frame", "fill": "accent1" }
```

Errors: PSA1801: the target is not a diagram frame.

## refreshSmartArtDrawing

Lays the diagram out again. It needs the layout service of `PowerSharp.Rendering` in the options of the engine.

```json
{ "op": "refreshSmartArtDrawing", "target": "@frame" }
```

Errors: PSA1811: no layout service. This example is run without one, so the batch is rejected with that code.

## convertSmartArtToShapes

Replaces the diagram with a group of shapes. A diagram without a fresh drawing needs the layout service.

```json
{ "op": "convertSmartArtToShapes", "target": "@frame" }
```

Errors: PSA1811: give the engine a layout service. This example is run without one, so the batch is rejected with that code.

## convertTextToSmartArt

Replaces a text box or shape with text by a diagram with the same ID and place; each paragraph that is not empty becomes a node at its level. `layout` is `auto` when left out; `colorStyle` and `quickStyle` are optional. This example first makes a text box of the diagram.

```json
{ "op": "convertSmartArtToText", "target": "@frame" }, { "op": "convertTextToSmartArt", "target": "@frame" }
```

Errors: PSA1817: the shape has no paragraph with text.

## convertSmartArtToText

Replaces a diagram by a bulleted text box with the same ID; `includeHiddenNodes` also writes the nodes that the layout does not show.

```json
{ "op": "convertSmartArtToText", "target": "@frame", "includeHiddenNodes": true }
```

Errors: PSA1801: the target is not a diagram frame.
