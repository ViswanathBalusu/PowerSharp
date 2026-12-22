# SmartArt picture deck

The deck `smartart-pictures` is in the corpus store, not in git. `corpus/manifest/team-authored.json` lists it; fetch it with `dotnet run --project tools/corpus -c Release -- fetch`.

It shows a diagram of three nodes, each with a picture placeholder and a caption, and arrows between them. The first caption is filled with a picture; the second one is turned by 15 degrees and red. Its data, layout, colors and quick style were written by hand from ECMA-376 part 1 clause 21.4; PowerPoint 16.0 build 20625 added the picture and the formats, laid the diagram out and wrote the drawing part. `New-SmartArtPictures.ps1` makes it again: it takes the PowerPoint application object, an output directory and a PNG file.

`tests/PowerSharp.Conformance/SmartArt/DrawingConventionTests.cs` checks with it the form of a drawing part ([engine notes](../../../docs/smartart/engine-notes.md)).
