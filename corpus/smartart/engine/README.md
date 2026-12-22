# SmartArt engine observations

Small diagrams that show how PowerPoint evaluates constraints and rules and what its algorithms do ([engine notes](../../../docs/smartart/engine-notes.md#layout-of-the-diagram)). The layout definitions are ours, written from ECMA-376 part 1 clause 21.4. The files have the form of [corpus/smartart/units](../units/README.md), and the same tool makes the decks again.

The classes under `tests/PowerSharp.Rendering.Tests/SmartArt` lay every case out and compare it with the shapes (TR-SMA-005). Cases in which PowerSharp is different are not here; the engine notes list them. `hierarchy.json` has the hierarchies and their connectors, `routing.json` the connectors in other layouts and `text.json` the place, the format and the fitting of text.
