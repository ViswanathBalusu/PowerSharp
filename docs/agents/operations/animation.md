# Animation and transition operations

The operations of spec 20 section 12.3. Refs come from the `DeckView`: `@slide` stands for the ref of a slide, `@title`, `@picture` and `@button` for refs of shapes on it, and `@effect` for the ref of an effect, such as `slide:256/timing/main/effect:0`. Effects count from 0, and the refs of the effects behind an effect change when it is added, moved or removed, so read them again after such an operation. Every operation is atomic: when it reports an error, nothing changes. The schema of each operation is `schemas/agent/operations/<name>.schema.json`.

The result of a batch says what happened to each operation: `status`, and the refs in `created`, `changed` and `deleted`. Take the ref of a new effect from `created`.

Value types:

- **Effect**: the name of a preset (`fade`, `fly`, `growShrink`), or `{ "class": "entrance", "presetId": 10 }`. A name that several classes have, such as `fade`, needs `class`: `entrance`, `exit`, `emphasis` or `path`. [presets.md](../../animation/presets.md) says how to list them.
- **Trigger**: `onClick` (the default), `withPrevious`, `afterPrevious`, `{ "onShapeClick": "@button" }`, or `{ "onBookmark": { "media": "@video", "name": "Start" } }`.
- **Times**: whole milliseconds.
- **Coordinates of a path**: parts of the slide, so `x` 0.5 is half of its width to the right of where the shape stands.

Start with `animateIntent` when the request says what is meant ("show the bullets one by one"), and with `setAnimation` when it names an effect.

## setAnimation

Adds an effect to a shape, a paragraph, a series or point of a chart, or a node of a SmartArt graphic. `textBuild`, `chartBuild` and `smartArtBuild` let the parts of the target come in one after the other; `replace` removes the effects of the same class from the target first.

```json
{ "op": "setAnimation", "target": "@title", "effect": "fly", "class": "entrance", "direction": "left", "trigger": "afterPrevious", "durationMs": 700 }
```

A direction that the preset does not have is refused, and `expected` lists those that it has:

```json refused PSA2002
{ "op": "setAnimation", "target": "@title", "effect": "fly", "class": "entrance", "direction": "horizontal" }
```

## removeAnimation

Removes the effect with the ref `target`, or all effects of the shape with that ref. `expectPreset` and `expectTarget` refuse the operation when the ref names something else by now.

```json
{ "op": "removeAnimation", "target": "@effect" }
```

```json refused PSA2005
{ "op": "removeAnimation", "target": "@slide/timing/main/effect:99" }
```

## moveAnimation

Moves an effect to `toIndex`, or `before` or `after` another one, within its sequence or to another one with `toSequence`.

```json
{ "op": "moveAnimation", "effect": "@effect", "toIndex": 2 }
```

Give exactly one destination:

```json refused PSA2015
{ "op": "moveAnimation", "effect": "@effect" }
```

## clearAnimations

Removes the effects of a slide: `all` (the default), those of the `main` sequence, or the `interactive` ones that start with a click on a shape.

```json
{ "op": "clearAnimations", "slide": "@slide", "scope": "interactive" }
```

## setAnimationTiming

Changes when an effect starts and how long it runs. What is left out stays. `repeat` is a number, `untilNextClick` or `untilEndOfSlide`.

```json
{ "op": "setAnimationTiming", "effect": "@effect", "trigger": "withPrevious", "delayMs": 250, "durationMs": 500 }
```

`accelerate` and `decelerate` are parts of the duration and are at most 1 together:

```json refused PSA2007
{ "op": "setAnimationTiming", "effect": "@effect", "accelerate": 0.7, "decelerate": 0.6 }
```

## setTextBuild

Shows the text of an effect as a `whole`, with `allParagraphs` at once, or `byLevel`; and each paragraph by `element`, `word` or `letter`.

```json
{ "op": "setTextBuild", "effect": "@effect", "build": "byLevel", "level": 1 }
```

## setMotionPath

Gives the shape `target` a new path, or changes the path of `effect`. A path is a preset or a list of segments: `M` and `L` with one point, `C` with three, `Z` with none.

```json
{ "op": "setMotionPath", "target": "@picture", "path": { "segments": [ { "cmd": "M", "points": [ { "x": 0, "y": 0 } ] }, { "cmd": "L", "points": [ { "x": 0.25, "y": 0.1 } ] } ] } }
```

A path starts with `M`:

```json refused PSA2011
{ "op": "setMotionPath", "target": "@picture", "path": { "segments": [ { "cmd": "L", "points": [ { "x": 0.25, "y": 0.1 } ] } ] } }
```

## setEffectBehaviors

Replaces the behaviors of an effect. It is for effects that no preset has; use a preset where there is one, because PowerPoint shows an effect with other behaviors as a custom one.

```json
{ "op": "setEffectBehaviors", "effect": "@effect", "behaviors": [ { "kind": "set", "attributes": ["style.visibility"], "to": "visible", "durationMs": 1 }, { "kind": "effect", "filter": "fade", "transition": "in", "durationMs": 500 } ] }
```

## normalizeTiming

Rebuilds the timing of a slide in the form that PowerPoint writes, so that the other operations can edit it. Only needed after `PSA2012`.

```json
{ "op": "normalizeTiming", "slide": "@slide" }
```

## setTransition

Sets how slides come in, and when they go on. `slides` is a list of refs or `all`. What is left out stays; `"advanceAfterMs": null` turns the automatic advance off.

```json
{ "op": "setTransition", "slides": "all", "kind": "push", "options": { "direction": "up" }, "durationMs": 700 }
```

Every kind has options of its own, and `expected` lists the valid values:

```json refused PSA2009
{ "op": "setTransition", "slides": "all", "kind": "push", "options": { "direction": "diagonal" } }
```

`honeycomb`, `vortex`, `shred` and the other kinds that [transitions.md](../../animation/transitions.md) lists as not matching look different in pictures and videos that PowerSharp makes. The file is right, and PowerPoint plays it as its own.

## removeTransition

Removes the transition of slides, with its sound and its automatic advance.

```json
{ "op": "removeTransition", "slides": ["@slide"] }
```

## applyTransitionToAll

Gives every slide the transition of one slide.

```json
{ "op": "applyTransitionToAll", "from": "@slide" }
```

## animateIntent

Animates by what is meant. The target is a slide or a shape. `pacing` is `onClick` or `auto` with a pause of `gapMs`; `data` of the result lists the `setAnimation` operations that it stands for.

| Intent | What it does |
|---|---|
| `introduceTitle` | the title fades in |
| `revealBulletsOneByOne` | the paragraphs of a text come in one after the other |
| `fadeEverythingIn` | all shapes fade in |
| `emphasizeShape` | a shape that is there draws attention |
| `focusThenDim` | parts come in and are dimmed when the next one comes |
| `buildChartBySeries`, `buildChartByCategory` | a chart builds up |
| `sequenceSmartArtNodes` | the nodes of a SmartArt graphic come in |

```json
{ "op": "animateIntent", "intent": "emphasizeShape", "target": "@picture" }
```

The schema refuses any other intent with its general code; `PSA2017` comes only from an operation that a program makes without JSON.

```json refused PSA3805
{ "op": "animateIntent", "intent": "dazzle", "target": "@slide" }
```

## Errors

[PSA20xx](../codes/PSA20xx.md) has an example and the way out for each code.

| Code | When |
|---|---|
| `PSA2001` | No preset has this name or number. |
| `PSA2002` | The preset has no such option. |
| `PSA2003` | The target cannot take the effect or the build. |
| `PSA2004` | The paragraph or the characters are not in the text. |
| `PSA2005` | The ref names no effect. |
| `PSA2006` | The trigger shape is not on the slide. |
| `PSA2007` | Times that do not go together. |
| `PSA2008` | No transition has this name. |
| `PSA2009` | The transition has no such option. |
| `PSA2010` | The sound is missing or not audio. |
| `PSA2011` | The path cannot be read. |
| `PSA2012` | The timing is not in the form that can be edited; run `normalizeTiming`. |
| `PSA2013` | The media has no such bookmark. |
| `PSA2014` | A behavior is not valid. |
| `PSA2015` | The destination of the move is missing or not there. |
| `PSA2016` | The slide has no transition to apply. |
| `PSA2017` | No intent has this name, in an operation that was not made from JSON. |

## Lint rules

[PSL20xx](../codes/PSL20xx.md) has the details.

| Rule | Finds |
|---|---|
| `PSL2001` | more than 15 effects on a slide |
| `PSL2002` | more than 20 seconds or 10 clicks on a slide |
| `PSL2003` | many kinds of transitions in a deck, or only some slides with one |
| `PSL2004` | a slide that goes on before it can be read |
| `PSL2005` | an effect whose target is gone |
| `PSL2006` | a large shape that flashes more than three times a second |
| `PSL2007` | Morph with nothing to morph |
| `PSL2008` | an exit before the entrance, or a second entrance |
| `PSL2009` | an effect that nobody sees |
| `PSL2010` | a trigger that nobody can click |
| `PSL2011` | a movement that leaves the slide |
| `PSL2012` | effects under 0.1 or over 10 seconds |
| `PSL2013` | endless effects on a slide that goes on by itself |
| `PSL2014` | shapes that come in against the reading order |
