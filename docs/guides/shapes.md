# Shapes and geometry

The shape tree of a slide is `slide.Shapes.Shapes`. A position and size is a `Rect2D` of `Length` values, so units are always explicit.

<!-- snippet-context
using PowerSharp;
using PowerSharp.Primitives;
using PowerSharp.Primitives.Geometry;
using PowerSharp.Shapes;
using PowerSharp.Shapes.Geometry;
static Slide slide = null!;
-->

## Add shapes and connect them

```csharp
ShapeCollection shapes = slide.Shapes.Shapes;
AutoShape start = shapes.AddAutoShape(PresetShape.RoundRectangle, new Rect2D(Length.FromInches(1), Length.FromInches(2), Length.FromInches(2), Length.FromInches(1)), "Start");
AutoShape end = shapes.AddAutoShape(PresetShape.Ellipse, new Rect2D(Length.FromInches(5), Length.FromInches(2), Length.FromInches(2), Length.FromInches(1)), "End");
_ = shapes.AddConnector(ConnectorRouting.Elbow, ConnectorEndpoint.To(start, 3), ConnectorEndpoint.To(end, 1));
shapes.BringToFront(start);
```

## Find shapes and their place

`Descendants` goes into groups too. `GetSlideBounds` gives the bounds on the slide, after the rotation and the groups of the shape.

```csharp
foreach (Shape shape in slide.Shapes.Descendants())
{
    Rect2D bounds = shape.GetSlideBounds();
    Console.WriteLine($"{shape.Name}: {bounds}");
}
```

See [BuildFromTemplate](../../samples/DocumentModel/BuildFromTemplate/Program.cs) and [StylingSample](../../samples/Formatting/StylingSample/Program.cs).
