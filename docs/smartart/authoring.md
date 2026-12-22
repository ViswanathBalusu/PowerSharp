# Writing SmartArt definitions

How the layouts, color styles and quick styles in `src/PowerSharp/SmartArt/Library` are made ([spec 18 §4.6](../spec/18-smartart.md#46-built-in-library), FR-SMA-090 to FR-SMA-102). The rule comes from [ADR-0006](../spec/adr/0006-clean-room-process.md): every definition is written by the PowerSharp team. Nothing is copied from Microsoft.

## The rule

PowerPoint adds its own definitions to every deck it saves that has a diagram. Those parts (`ppt/diagrams/layout*.xml`, `colors*.xml`, `quickStyle*.xml`) are Microsoft's text.

- Never open them, print them, or paste from them. Definitions on the web, in books and in the Office installation are off limits too.
- Never commit a deck that PowerPoint saved with a built-in diagram. It carries those parts.
- Allowed sources are ECMA-376, Microsoft's open specifications, and what PowerPoint does: the names, categories and identifiers it reports, and the shapes it draws for decks that we make.
- The drawing part (`drawing*.xml`) and the data model (`data*.xml`) describe what PowerPoint did with our diagram. Read those.
- The names of presentation points in a data model come from the layout definition. Do not record them and do not reuse them: a definition of ours has names of its own.

One program opens the definition parts: `tools/SmartArtIdentity/DefinitionHashes.cs`. It writes hashes and shows nothing. `ProvenanceTests` compares our definitions with them.

## Procedure

1. **Ask PowerPoint.** Write a deck with a diagram of our own text that names the built-in identifier and leaves the definition part out. PowerPoint then uses its own definition. The tools in `tools/SmartArtIdentity` write such decks.
2. **Let PowerPoint draw it.** Open the deck without a window, set `RemovePersonalInformation`, and save it under another name (`Save-Decks.ps1`).
3. **Record the observations as data.** Read the drawing with the tool and commit the numbers, not the deck: `corpus/smartart/oracle/<family>/<Layout>.json` for layouts, `corpus/smartart/observations/colors.json` and `quickstyles.json` for styles. Vary one thing at a time: number of nodes, levels, text length, frame, direction, branch style.
4. **Work out the rule.** Find the ratios and the conditions that explain the numbers. Test an idea with a probe definition of your own, never by looking at theirs.
5. **Write the definition from an empty file**, with element names of our own and the provenance comment below.
6. **Compare in PowerPoint.** Write the same cases with our definition under another identifier (`--library`), let PowerPoint lay them out, and run the tool with `--check`. Every case must be equal: positions, sizes and connector paths within 2 EMU, colors, theme references, fonts and text properties exactly. Then export the slides of both decks as pictures from PowerPoint and compare the pixels, because the tool sees only what it reads: it found nothing when the elbows of a connector were wrong, and the pictures showed it.
7. **Add the entry** to `layouts.json` or `styles.json` with `definition` set and `status` `authored`. The status becomes `verified` when the engine of PowerSharp passes the same cases (TR-SMA-005).

The commands of steps 1 to 6 are at the top of each tool.

### What PowerPoint is strict about

PowerPoint does not report an invalid definition. It lays the diagram out as Basic Block List, which looks like a wrong definition. Look for these first:

- Two layout nodes, loops, `choose` or `if` elements with one name, even in different branches of a `choose`, or a loop with the name of a layout node.
- A layout node without an `alg`.
- An `if` whose `val` the schema type `ST_FunctionValue` does not allow.
- A constraint that refers to a value of another node which no earlier constraint of the same list sets.
- A `schemeClr` with a value that is no scheme color.

`AcceptedByPowerPointTests` finds the first three in every layout of the library. The other two show only in step 6.

## Provenance comment

Every XML file of the library starts with this comment, directly after the XML declaration:

```xml
<!--
  PowerSharp layout BasicProcess. Licensed under the MIT license.
  Author: PowerSharp team. Date: 2026-12-22.
  Observations: corpus/smartart/oracle/process/BasicProcess.json.
  Written from the positions PowerPoint gives its shapes, not from a definition of Microsoft (docs/smartart/authoring.md).
-->
```

| Line | Content |
|---|---|
| 1 | `layout`, `color style` or `quick style`, and the enumeration member, which is also the file name |
| 2 | The author and the date of the last change to the content |
| 3 | The observation file, which must exist |
| 4 | The statement of origin; a style says "Written from what PowerPoint draws" |

`ProvenanceTests` checks it in every embedded resource. The loader drops comments, so it does not reach the decks of users.

## Review checklist

Copy this list into every pull request that adds or changes a file of the library. The author answers each point; the reviewer checks it.

- [ ] The author has not seen Microsoft's definition of this entry, in a deck, in a program or on the web. If the author has, somebody else writes it.
- [ ] The provenance comment is complete, and the observation file is in the same pull request or already there.
- [ ] The observation file was written by the tool from decks that the team made, and it names the PowerPoint build.
- [ ] The names of layout nodes, loops and conditions are ours.
- [ ] The title is the one PowerPoint reports. The description is empty: PowerPoint's description is Microsoft's text.
- [ ] No deck, drawing or definition that PowerPoint saved is in the pull request.
- [ ] `--check` ran on decks with our definition, and its last line is in the pull request. The pictures that PowerPoint exports of both decks are equal.
- [ ] `ProvenanceTests` pass, and `definition-hashes.json` covers the identifier.
- [ ] `Validate()` finds nothing, and the definition is read in less than 1 ms after warm-up (NFR-SMA-005). `OrganizationChart` takes about 3 ms, because it repeats its units for each branch style and level.
- [ ] The difference from PowerPoint, if any, is stated in the pull request and in the engine notes.

## Observed facts that definitions rely on

Measured with PowerPoint 16.0 build 20625. [engine-notes.md](engine-notes.md) has what matters to the engine.

| Fact | Measured with |
|---|---|
| A definition of ours under a built-in identifier is used as it is. PowerPoint then reports and saves the identifier with the suffix `#1`. | All five layouts, a color style and a quick style |
| When a definition part is missing, PowerPoint uses its own for the identifier in the data model. Identifiers are case-sensitive; an unknown one gives Basic Block List. | 146 identifiers |
| PowerPoint 16.0 build 20625 has no quick style `3d8` (Sunset Scene) and draws `simple1` for it. | Quick-style deck |
