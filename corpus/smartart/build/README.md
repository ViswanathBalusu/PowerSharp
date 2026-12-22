# SmartArt build decks

The decks `smartart-build-select`, `smartart-build-branch` and `smartart-build-link` are in the corpus store, not in git. `corpus/manifest/team-authored.json` lists them; fetch them with `dotnet run --project tools/corpus -c Release -- fetch`.

They hold 89 diagrams, one per slide, that show how PowerPoint builds the presentation points of a diagram. `select.xml`, `branch.xml` and `link.xml` have a case for each: a root layout node written by hand from ECMA-376 part 1 clause 21.4, and the outline of the nodes. In an outline, `A{B *C} D` is a node A with the child B and the assistant C, and a node D. Four cases have a `data` element instead of a new data model: a diagram that PowerPoint had saved before with another definition.

PowerPoint 16.0 build 20625 built the points and wrote them into the data parts. The alternative text of each frame lists the nodes that its object model calls hidden. `New-SmartArtBuildDecks.ps1` makes the decks again: it takes the PowerPoint application object and an output directory.

`tests/PowerSharp.Tests/SmartArt/Presentation/PowerPointTreeTests.cs` compares the builds of PowerSharp with them. The [engine notes](../../../docs/smartart/engine-notes.md) say which case shows which rule.
