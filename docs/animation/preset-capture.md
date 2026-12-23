# Capturing effect presets

Presets are made by looking at what PowerPoint writes, never from memory, and never from the strings or resources of a program ([ADR-0006](../spec/adr/0006-clean-room-process.md), FR-ANI-175). The numbers of the presets that no deck shows come from the published tables of [MS-PPT] (`TimeEffectID`).

## Procedure

1. Add the effect to the list in `corpus/animation/presets/New-PresetDecks.ps1`, with a slide for each option; there is one deck for each class. The script adds effects through the object model, whose numbers (`MsoAnimEffect`, `MsoAnimDirection`) are documented on learn.microsoft.com. For each it makes a blank slide with a name, a rectangle of 240 by 120 points with the paragraphs "One" and "Two", and the effect that starts on a click; and it makes no other edit.
2. Set `RemovePersonalInformation` before the save, as the script does, and scan the decks for names, paths and addresses.
3. Add the decks to the corpus as `team-authored/<deck>` with the manual tag `feature:fixture-animation-presets` ([corpus.md](../testing/corpus.md)). Decks are not in git.
4. Add a record to `corpus/animation/presets/provenance.json`.
5. Read the markup of the slide, and write the preset or the subtype into the source of its class ([preset-format.md](preset-format.md)), with the deck and the slide as its `source` (`animations-entrance/wipe-left`).
6. Run the preset compiler, then `PresetTemplateConformanceTests`, which creates each effect again and compares it with its slide, and `PresetProvenanceTests`.

An option that the object model refuses can be captured from the ribbon by hand, with the same slide. Say so in the notes of the deck.

## Provenance record

`provenance.json` has one entry in `decks` for each deck:

| Field | Meaning |
|---|---|
| `file` | The name in the corpus, without the group and the extension |
| `sha256` | The hash of the file, the same as in the manifest |
| `application`, `version`, `build` | What saved it |
| `date` | The day on which it was made |
| `author` | Who made it |

## After-animations and sounds

They are the same for each preset, so they are in code and not in the sources of the presets: `AfterAnimation.cs` and `EffectSound.cs` in `src/PowerSharp/Animation`. They follow the slides `after …` and `sound …` of the deck `animations-builds` ([README](../../corpus/animation/presets/README.md)), and `AfterAnimationTests` and `EffectSoundTests` compare what they write with those slides.
