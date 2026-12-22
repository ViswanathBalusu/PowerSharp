# SmartArt library

The layouts, color styles and quick styles that PowerSharp creates diagrams with. `SmartArtLibrary` reads them from the assembly when they are first asked for.

**Read [docs/smartart/authoring.md](../../../../docs/smartart/authoring.md) before you change a file here.** Every definition is written by the PowerSharp team from what PowerPoint draws. Never paste a definition of Microsoft, or part of one, from a deck, a program or the web.

| Path | Content |
|---|---|
| `layouts.json` | The 135 built-in layouts ([spec 18 §3.8](../../../../docs/spec/18-smartart.md#38-built-in-identity-tables)). `tools/SmartArtIdentity/SmartArtIdentity.cs` writes it from `corpus/smartart/identity/observations.json`. Edit only `definition`, `status` and `textCapacity` by hand. |
| `styles.json` | The 38 color styles and 14 quick styles with their identifiers, titles and categories |
| `Layouts/*.xml` | Layout definitions, named by `SmartArtLayout` member |
| `Colors/*.xml` | Color definitions, named by `SmartArtColorStyle` member |
| `QuickStyles/*.xml` | Quick-style definitions, named by `SmartArtQuickStyle` member |

An entry whose `definition` is null is known by name but cannot be created (`IsAvailable` is false). To add one, follow the procedure of the authoring guide, then set `definition` to the path and `status` to `authored`.

`status` is `identified` (identifier and metadata only), `authored` (our definition gives the same drawing as the original in PowerPoint) or `verified` (our engine gives it too). In `styles.json`, `unconfirmed` marks an identifier that PowerPoint 16.0 build 20625 does not know.
