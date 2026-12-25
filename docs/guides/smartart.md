# SmartArt

A SmartArt diagram is made from a tree of nodes and a layout. When you save with layout services, the drawing that other programs show is written too.

<!-- snippet-context
using PowerSharp;
using PowerSharp.Primitives;
using PowerSharp.Primitives.Geometry;
using PowerSharp.Rendering;
using PowerSharp.Shapes;
using PowerSharp.SmartArt;
static Presentation presentation = null!;
static Slide slide = null!;
static Rect2D bounds;
static SmartArtDiagram diagram = null!;
static Stream output = null!;
-->

## Create

```csharp
var team = new SmartArtCreateOptions
{
    Nodes = [new SmartArtNodeSpec("Director", [new SmartArtNodeSpec("Engineering"), new SmartArtNodeSpec("Sales")])],
};
SmartArtDiagram diagram = slide.Shapes.Shapes.AddSmartArt(bounds, SmartArtLayout.OrganizationChart, team).Diagram;
```

## Restyle and save

```csharp
diagram.SetLayout(SmartArtLayout.BasicChevronProcess);
diagram.SetColorStyle(SmartArtColorStyle.ColorfulAccentColors);
diagram.SetQuickStyle(SmartArtQuickStyle.ModerateEffect);
presentation.Save(output, DocumentFormat.Pptx, new SaveOptions { Layout = RenderingLayoutServices.Default });
```

See the samples [CreateOrgChart](../../samples/SmartArt/CreateOrgChart/Program.cs), [ProcessFromData](../../samples/SmartArt/ProcessFromData/Program.cs) and [RestyleDiagrams](../../samples/SmartArt/RestyleDiagrams/Program.cs).
