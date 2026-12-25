# Decks as text files

A PPTX file is a ZIP package, so version control cannot show what changed in it. PowerSharp can write the same deck as text files and read them back.

The code of this guide is the program [samples/PowerSharp.Samples.DeckAsCode](../../samples/PowerSharp.Samples.DeckAsCode/Program.cs).

```bash
dotnet run --project samples/PowerSharp.Samples.DeckAsCode -c Release
```

## A folder

<!-- snippet-context
using PowerSharp;
using PowerSharp.AgentInterface.Operations;
using PowerSharp.AgentInterface.Tools;
using PowerSharp.DeckAsCode;
static Presentation deck = null!;
static string before = null!;
static string after = null!;
-->

```csharp
DeckAsCodeExporter.ToFolder(deck, before);
```

The folder holds `deck.json` and one file for each slide, and folders for masters, layouts, themes and media. If you change a text on one slide, no other slide file changes. `deck.json` can change too, because it holds document properties such as the word count. Put the folder under version control, and read it back with:

```csharp
using Presentation fromFolder = DeckAsCodeImporter.FromFolder(after);
```

The import checks every file against the published format. It refuses files that the layout of the folder does not have, links and members that occur twice. Names in the root of the folder that begin with a dot are ignored, so `.git` can stay.

## One text

For an API or a model, the whole deck is one JSON text:

```csharp
SingleFileDeck single = DeckAsCodeExporter.ToSingleFile(deck);
using Presentation fromText = DeckAsCodeImporter.FromSingleFile(single.Json);
```

## With an agent

A host of agent tools uses `ExportDeckAsCodeTool` to give a model the text, and `ImportDeckAsCodeOperation` to make a new deck of it. The import does not change an open deck. It hands the new deck to your code, which gives back the name under which it keeps it.

```csharp
ExportDeckAsCodeResult exported = ExportDeckAsCodeTool.Run(deck);
var kept = new List<Presentation>();
NewDeckResult imported = ImportDeckAsCodeOperation.Run(exported.Deck!.Json, made =>
{
    kept.Add(made);
    return "copy";
});
```

A text that does not fit the format gives the error `PSA4012` with a pointer to the place.

## On the command line

```bash
powersharp code export plan.pptx plan-text
powersharp code import plan-text plan.pptx
```

With `--single-file`, given to both commands, the deck is one JSON file instead of a folder.
