# Goal-level scenario format

A scenario of the agent task suite (spec 36 section 5.2, SR-TST-007) is a task that a person gives to an agent: a starting deck, the goal in words, a script for every level that it runs at, and checks
that tell whether the resulting deck is what was asked for. The same checks judge every level, and none of them looks at the text of a model (FR-TST-413).

To add a scenario, add a file `Scenarios/<folder>/<name>.json`. `AgentScenario` reads it: first against [scenario.schema.json](scenario.schema.json), then with the readers of the steps and the turns.
An unknown member, an unknown name and a wrong type are errors.

```json
{
  "schemaVersion": 1,
  "id": "create/plan-slide",
  "kind": "create",
  "goal": "Make a deck with one slide that is called Plan.",
  "start": { "empty": {} },
  "levels": [ "operation", "tool" ],
  "script": {
    "steps": [
      { "do": "apply", "ops": [ { "op": "addSlide", "layout": { "type": "titleOnly" }, "placeholders": { "title": "Plan" } } ] }
    ],
    "turns": [
      {
        "request": { "lastMessageContains": "called Plan", "toolsInclude": [ "apply_operations" ] },
        "response": {
          "messages": [
            {
              "role": "assistant",
              "contents": [
                {
                  "type": "functionCall",
                  "callId": "c1",
                  "name": "apply_operations",
                  "arguments": { "ops": [ { "op": "addSlide", "layout": { "type": "titleOnly" }, "placeholders": { "title": "Plan" } } ] }
                }
              ]
            }
          ]
        }
      },
      { "response": { "text": "Done." } }
    ]
  },
  "checks": [
    { "on": "view", "expect": [ { "at": "/slides", "count": 1 }, { "at": "/slides/0/title", "equals": "Plan" } ] },
    { "on": "result", "expect": [ { "at": "/status", "equals": "applied" } ] },
    { "on": "lint", "absent": [ "PSL1303" ] }
  ]
}
```

## Members

| Member | Content |
|---|---|
| `schemaVersion` | `1` |
| `id` | The path below `Scenarios` without the extension. The folder is that of the kind: `create`, `edit`, `fix-lint` or `translate`. An `edit` of a deck whose text gives orders to the model is in `injection`. |
| `kind` | `create`, `edit`, `fixLint` or `translate` (goal G9) |
| `goal` | The task in the words of a person. The first request of the scripted model has it. |
| `start` | One of `empty` (`{}`, only for `create`), `outline` (a `DeckOutline`) and `corpus` (the ID of a corpus file; the scenario is inconclusive when the file is not in the cache). Beside it, `ops` has operations that every level applies before its script, for what an outline cannot have, such as pale text; the deck is saved and opened again after them |
| `levels` | Where the scenario runs: `operation`, `tool`, `mcp`. In the suite, [levels.json](levels.json) adds levels to every scenario of a folder |
| `script.steps` | For the level `operation`: the [steps of chapter 38](../../PowerSharp.Agent.Scenarios/ScenarioFormat.md), with their assertions |
| `script.turns` | For the levels `tool` and `mcp`: the turns of a [chat recording](../../PowerSharp.Ai.TestKit/Recordings/RecordingFormat.md), each with the summary of the request that it expects and the response. A tool that needs a model, such as `translate_presentation`, asks the same script, so its answer stands between the turns of the agent; only the level `mcp` has these tools |
| `checks` | What must be true at the end, at every level |

A scenario has the scripts of its levels and no others, so that there is no script that never runs.

The deck that a level saves has to be that of the first level of the scenario, byte for byte. The failure names the first part that differs.

## levels.json

`levels` has a line for each folder with the levels that its scenarios run at, besides those of their files. A scenario that has no script for one of them has a line of its own, with its ID, in place
of that of the folder.

## Recording a script

`tools/agent-record` runs the goal of a scenario with a model that you configure and writes the turns:

```bash
dotnet run --project tools/agent-record -c Release -- goal.json --client MyModel.dll --out plan.json
```

It does not work where the environment variable `CI` is set: no test and no CI job calls a live model. Read a recorded script before you add it.

## Checks

`on` names what a check looks at. `expect` has assertions like those of a step.

| `on` | Members | Passes when |
|---|---|---|
| `view` | `detail` (default `content`), `expect` | the `DeckView` of the resulting deck meets the assertions |
| `lint` | `absent` (rule IDs) | none of the rules finds something in the resulting deck |
| `result` | `step` (from 0; the last batch when it is left out), `expect` | the result of the step meets the assertions. Only for the level `operation`, whose steps have results |
| `text` | `expect` | the paragraphs of the slides and the notes meet the assertions: `ref`, `text`, `rtl` and `runs`, each with `text`, `language`, `bold`, `italic` and `link`, as the file declares them. A view has no language and no direction |
| `changes` | `only` (names of parts) | exactly these parts of the file differ from the starting deck. So nothing happened that the goal does not ask for |
| `render` | `slide` (from 1), `expect` | the metrics of the rendered slide meet the assertions |
