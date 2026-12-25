# Scenario format

A scenario is a JSON file under `Scenarios/` that does to a deck what an agent would do: it describes the deck, applies operations, lints, renders and undoes, and says what must be true after each
step (story S38.15, TR-AIX-005). The runner is `ScenarioRunner`; `ScenarioTests` runs every file as one test case. There is no model, no network and no `PowerSharp.Ai` in it (FR-TST-412): the script is
the recorded answer.

To add a scenario, add a file. Its `id` is its path below `Scenarios/` without the extension.

```json
{
  "schemaVersion": 1,
  "id": "create-edit-undo/example",
  "goal": "Add a slide, then take it back.",
  "start": { "empty": {} },
  "steps": [
    { "do": "checkpoint", "name": "start" },
    {
      "do": "apply",
      "ops": [ { "op": "addSlide", "layout": { "type": "titleOnly" }, "placeholders": { "title": "Plan" } } ],
      "bind": { "slide": { "at": "/operations/0/created/0" } }
    },
    { "do": "describe", "expect": [ { "ref": "${slide}", "at": "/title", "equals": "Plan" } ] },
    { "do": "undo", "to": "start" }
  ]
}
```

An unknown member, an unknown name and a wrong type are errors, so that a misspelt assertion cannot pass. `RunnerSelfTests` tests the runner.

## Start

Exactly one of these members:

| Member | Deck |
|---|---|
| `empty` | `{}`: a new presentation. |
| `outline` | A `DeckOutline`, built with `DeckBuilder`. The result of the step is the build report. |
| `deck` | The name of a deck of `ScenarioDecks`, for what no operation can make, such as a damaged file. |

A built deck and a named deck are saved and loaded again, as an agent opens a file. `start` can have `expect` and `bind` like a step.

## Steps

`do` names the step. Every step can have `note` (shown when it fails), `expect` and `bind`.

| `do` | Members | Result that `expect` and `bind` read |
|---|---|---|
| `describe` | `detail` (`outline`, `content`, `layout`, `style`, `full`; default `content`), `scope` (refs), `includeHidden`, `maxTokens` | the `DeckView` |
| `apply` | `ops`, `atomic`, `dryRun`, `ifMatchVersion`, `lint`, as in a request; `status` (default `applied`): the status that the batch must have | the `ApplyResult` |
| `build` | `outline` (a `DeckOutline`) | the build report; the new deck takes the place of the deck so far, and it is not saved and loaded again |
| `lint` | `rules` (only these), `scope`, `thresholds` (`{ "PSL1303": { "name": 1 } }`), `targetFormats` (what the deck is to be saved as, `[ "odp" ]`) | the `LintReport` |
| `fix` | `rule`; `scope`, `thresholds` and `targetFormats` as in `lint`, or `brandKit` (then `checkBrandKit` finds); `rounds` (default 1) | `findings` (count before) and `ops` (what was applied) |
| `render` | `slide`, `marks` (default true), `crop` (ref), `keepAs`, `compareTo` (names of images) | `width`, `height`, `mediaType`, `deckVersion`, `marks`; with `compareTo` also `changedPixels` and `changedRefs` |
| `checkpoint` | `name` | `name`, `version` |
| `undo` | `to` (a checkpoint); without it, one batch | `batches`, `version`, `canUndo`, `canRedo` |
| `redo` | | as `undo` |
| `reopen` | | `bytes`; the deck is saved and loaded, and the checkpoints are gone |

Some steps check more than their assertions:

- `apply` fails when the batch does not have the expected `status`.
- `lint` fails when a rule could not run, so that this does not look like a deck without findings.
- `fix` needs at least one finding, needs an operation for each of them, applies them as one batch from the last finding to the first, and fails when the rule still finds something after `rounds` batches.
- `undo` with `to` compares the full view and every part of the saved file with those of the checkpoint.

## Assertions

An assertion selects a value and has exactly one check.

| Selector | Meaning |
|---|---|
| `ref` | The element with this ref, wherever it is in the result. |
| `at` | A JSON Pointer, from the element or from the start of the result. |
| `where` | Keeps the items of an array that have these members. |
| `get` | A JSON Pointer into the one item that `where` left. |

| Check | Passes when the value |
|---|---|
| `equals` | is exactly this value |
| `contains` | is an array with this item, a text with this part, or an object with these members; the item and the object can have more members than the given ones |
| `exists` | is there (`true`) or is not (`false`); an empty array counts as not there |
| `count` | is an array with this number of items |
| `atLeast`, `atMost` | is a number in this range |

## Names

`bind` gives names to values: `"bind": { "slide": { "at": "/operations/0/created/0" } }`. Later steps write `${slide}`. A text that is only `${slide}` becomes the value with its type; inside a longer text,
as in `${slide}/shape:2`, it becomes the text of the value. Inside one batch, `"as": "x"` and `$x` of the operations work too, except in the operations of animations, which take refs only.

## Fonts and pictures

Texts are measured with synthetic fonts named Aptos, Aptos Display, Arial, Calibri and Calibri Light, in which every character is half an em wide; only Arial has a bold face. Every picture path has the
form `photo-400x300.png` or `drawing-200x100.svg` and is made with that size. So the results do not depend on the machine.

## Failures

A failure names the scenario, the step, its place in the file, each operation of the last batch with its status and errors, the failed assertions, and a diff. To see a whole result while you write a
scenario, add an assertion that fails, such as `{ "at": "/deck", "equals": null }`.

## Folders

| Folder | Task | Content |
|---|---|---|
| `create-edit-undo/` | T38.15.02 | Decks from an outline and from nothing, edits with version guards, dry runs, undo and redo |
| `fix-lint/` | T38.15.03 | For every lint rule that suggests operations: a deck with the problem, and a `fix` step |

`FixLintCoverageTests` fails when a rule has no `fix` step and is in none of its two lists: rules that suggest nothing, and rules that no scenario can show, with the reason.
