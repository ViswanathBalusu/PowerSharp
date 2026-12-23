# Animation check in PowerPoint

Checks that PowerPoint opens every timing and transition that PowerSharp writes without a repair, and that its animation pane shows the expected entries (TR-ANI-004, T20.27.04). It needs Windows with PowerPoint installed, takes about five minutes, and is recorded below for each release candidate.

## Procedure

1. Write the decks to a folder outside the repository:

   ```powershell
   $env:POWERSHARP_CHECK_DECKS = '<folder>'
   dotnet test --project tests/PowerSharp.Integration.Tests -c Release --filter "FullyQualifiedName~GenerateCheckDecks"
   ```

   | Deck | Slides |
   |---|---|
   | `check-presets.pptx` | one for each preset and subtype that has a template, except the verbs of embedded objects |
   | `check-transitions.pptx` | one for each transition kind and each combination of its options |
   | `check-builds.pptx` | each build of a text, a chart and a diagram; each unit of an iteration; triggers, sounds, after-animations and timing settings |

   The `.tsv` file beside a deck lists what its slides hold, in the order of the animation pane. The same tests check without PowerPoint that the decks are valid against the schemas and come back with the same effects.
2. Compare them with what PowerPoint shows:

   ```powershell
   $app = New-Object -ComObject PowerPoint.Application
   ./tools/PowerPointCheck/Check-Animations.ps1 $app <folder> <report.tsv>
   $app.Quit()
   ```

   Each deck is opened read-only with `OpenAndRepair` off, so that a deck that PowerPoint would have to repair is refused. The script reads the main sequence and the interactive sequences of every slide through the object model, which has the entries of the animation pane in its order, and compares the shape, the class and the trigger of each.
3. The run passes when no deck is refused and the report has no line that is not explained under "Expected differences". Record it.

## Expected differences

- **Shimmer as an emphasis.** `MsoAnimEffect` has one number for Shimmer as an entrance and as an emphasis, so the script calls the emphasis an entrance.
- **Transitions without a number.** `PpEntryEffect` has numbers only for the options that the ribbon of PowerPoint offers. For the others, `EntryEffect` is 0 although the slide has the transition: Wheel in reverse with any number of spokes but one, and the inversions of the 2013 transitions that the ribbon leaves out.
- **Verbs of embedded objects** are in no deck, because they need an object of another program.

## Record

| Date | PowerPoint | Decks | Result |
|---|---|---|---|
| 2026-12-23 | 16.0 build 20625, 32-bit, Office Home & Business 2019 retail | 3 decks, 507 slides, 404 entries | No repair. Every entry has its shape, class and trigger, in order. 1 emphasis is reported as an entrance and 32 transitions without a number, all as described above. |