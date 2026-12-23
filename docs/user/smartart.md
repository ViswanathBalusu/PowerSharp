# SmartArt

A SmartArt diagram is a frame on a slide that holds a tree of text nodes and names a layout, a color style and a quick style. The layout decides which shapes show the nodes. The specification is [spec 18](../spec/18-smartart.md).

## Create a diagram

```csharp
using var presentation = Presentation.Create();
Slide slide = presentation.Slides.Add(presentation.Masters[0].Layouts[0]);
var bounds = new Rect2D(Length.FromPoints(40), Length.FromPoints(100), Length.FromPoints(640), Length.FromPoints(360));
var options = new SmartArtCreateOptions { Nodes = [new SmartArtNodeSpec("Plan"), new SmartArtNodeSpec("Build"), new SmartArtNodeSpec("Ship")] };
SmartArtFrame frame = slide.Shapes.Shapes.AddSmartArt(bounds, SmartArtLayout.BasicProcess, options);
SmartArtDiagram diagram = frame.Diagram;
```

`SmartArtLayout` names the built-in layouts. PowerSharp has definitions of its own for `BasicBlockList`, `BasicChevronProcess`, `BasicProcess`, `OrganizationChart` and `VerticalBulletList` so far; creating or changing to another one throws `FeatureNotSupportedException`. A diagram of any layout that a file holds is read and kept. The same call takes a `LayoutDefinition` of your own.

## The node model

`diagram.Nodes` holds the top nodes; each node has `Children`, a `Level`, a `Position` and a `Kind`. The diagram and the node have the methods that change the tree. The data model behind the tree (`diagram.Data`: points and connections) is there for inspection.

```csharp
SmartArtNode test = diagram.InsertNode(2, "Test");
SmartArtNode unit = test.AddChild("Unit tests");
unit.SetText("Unit and fuzz tests");
_ = test.MoveUp();
test.Remove(NodeRemoval.PromoteChildren);
```

`SetNodes` replaces the whole tree in one change. `SetAssistant` and `SetBranchStyle` are for organization charts, `SetPicture` for picture layouts.

## Layouts and styles

```csharp
diagram.SetLayout(SmartArtLayout.BasicChevronProcess);
diagram.SetColorStyle(SmartArtColorStyle.ColorfulAccentColors);
diagram.SetQuickStyle(SmartArtQuickStyle.IntenseEffect);
diagram.SetReversed(true);
```

A layout change keeps the formatting of the nodes unless `LayoutChangeOptions.KeepNodeFormatting` is false. Colors follow the theme, so a theme change recolors the diagram. Per-node formatting is read through `SmartArtNode.GetDrawingShapes()`, which gives the shapes that show a node with their fill, line, effects and text.

## The drawing and what is saved without rendering

PowerPoint stores, next to the data model, a drawing: the shapes of the diagram as they were last laid out. `diagram.DrawingState` tells whether it is `Fresh`, `Stale` (the diagram changed) or `Absent`. Laying out needs a layout service, which `PowerSharp.Rendering` has:

```csharp
diagram.RefreshDrawing(RenderingLayoutServices.Default.SmartArt!);
```

A save with `SaveOptions.Layout = RenderingLayoutServices.Default` refreshes the drawings that are not fresh. Without `PowerSharp.Rendering`, the file is saved with the data model, the layout and the styles, and without a drawing that would be out of date; PowerPoint lays the diagram out when it opens the file, and other programs show nothing for it.

## Convert to shapes

```csharp
GroupShape group = frame.ConvertToShapes(RenderingLayoutServices.Default.SmartArt);
```

The group takes the place, ID, name and alternative text of the frame. The nodes are gone afterwards. Animations of single parts of the diagram are removed, which `PS1814` reports.

## Limits

A diagram has at most `MaxSmartArtNodes` nodes (1,000 for untrusted input) and `SmartArtMaxPoints` points and connections (5,000 for untrusted input); a loaded diagram with more is kept as it is and is not editable. Layout definitions are bounded by `SmartArtMaxDefinitionDepth`, `SmartArtMaxPresentationPoints`, `SmartArtMaxIterationResults` and `SmartArtMaxConstraintEvaluations`. [spec 05](../spec/05-diagnostics-limits-resources.md) lists every value of every profile.
