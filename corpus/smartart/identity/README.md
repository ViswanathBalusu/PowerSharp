# Identifiers of the built-in SmartArt layouts

`observations.json` lists the 146 layout identifiers that PowerPoint 16.0 build 20625 (English) knows, with what it reports and draws for each. `tools/SmartArtIdentity/SmartArtIdentity.cs compile` makes `src/PowerSharp/SmartArt/Library/layouts.json` from it.

## Method

PowerPoint cannot be asked for its list without a window. Instead, a probe deck names one candidate identifier on each slide and leaves the definition out. PowerPoint replaces an identifier that it does not know by its default, so a candidate is confirmed when PowerPoint reports it unchanged. The candidates were made from the English titles in the gallery and the identifiers fixed in spec 18 section 3.8.

```powershell
dotnet run tools/SmartArtIdentity/SmartArtIdentity.cs -- probe --base <deck> --candidates <file> --out <dir>\identity.pptx
tools/SmartArtIdentity/Read-Identity.ps1 -Application <PowerPoint.Application> -Directory <dir> -Name identity
```

The base is a deck with one blank slide made in PowerPoint. The decks are not kept: they contain Microsoft's definitions once PowerPoint has saved them.

## Fields

| Field | Meaning | How it was measured |
|---|---|---|
| `uniqueId`, `title`, `category` | Identifier, English title, category | `SmartArt.Layout.Id`, `Name`, `Category` |
| `inIdentityTable` | False for 11 layouts that spec 18 does not list; `IdentifyLayout` reports them as `Custom` | Compared with the list of the spec |
| `defaultTopLevelNodes`, `defaultNodes`, `defaultLevels`, `defaultHasAssistant` | The nodes of a new diagram | The data model that PowerPoint writes for a diagram without nodes |
| `shownLevels` | The levels of a chain of 5 nodes whose text appears | The drawing |
| `pictureShapesPerNode` | Picture placeholders of one node | Shapes with a picture style label, for layouts with "Picture" in the title; at least 1 for those (derived) |
| `textFit` | For 3 to 12 top-level nodes with texts of five letters: how many show, and the smallest font size in hundredths of a point | The drawing, in a frame of 6096000 by 4064000 EMU |

The sort priority inside a category and further categories of a layout cannot be observed, so `pri` is null in `layouts.json` and each layout has one category.
