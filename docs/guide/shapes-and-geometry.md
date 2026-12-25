# Shapes and geometry

The shape tree of a page, frames and groups, preset and custom geometry, connectors, and the arrangement of shapes (spec 09). `tests/PowerSharp.Tests/Docs/ShapeGuideSnippetTests.cs` compiles and runs the code of this page.

Lengths are `Length` values in EMU (914,400 to the inch), and angles are `Angle` values. The origin is the top left corner, y grows downward, and a positive rotation is clockwise.

## The shape tree

Every page (slide, layout, master, notes) has a `ShapeTree`. Its `Shapes` are in paint order: the first is at the back, the last at the front. A `GroupShape` has a `Shapes` collection of its own; `Descendants()` walks all levels, a group before its shapes. In the file this is `p:spTree` with `p:sp`, `p:grpSp`, `p:cxnSp`, `p:pic` and `p:graphicFrame`.

```csharp
using var presentation = Presentation.Create();
Slide slide = presentation.Slides.Add(presentation.Masters[0].Layouts[0]);
ShapeCollection shapes = slide.Shapes.Shapes;
AutoShape start = shapes.AddAutoShape(PresetShape.Rectangle, new Rect2D(Length.FromInches(1), Length.FromInches(2), Length.FromInches(2), Length.FromInches(1)), "Start");
start.Name = "Start";
start.AltText = "The first step";
AutoShape decision = shapes.AddAutoShape(PresetShape.FlowChartDecision, new Rect2D(Length.FromInches(5), Length.FromInches(2), Length.FromInches(2), Length.FromInches(1)), "Ready?");
Shape? found = slide.Shapes.FindById(start.Id);
```

The ID of a shape is unique on its page and stays when the shape moves in the tree; animations, connectors and hyperlinks refer to it. Names need not be unique: `FindByName` returns a list.

`BringToFront`, `SendToBack`, `BringForward` and `SendBackward` change the paint order. One step passes the next shape that overlaps, as in PowerPoint; `ZOrderStep.OnePosition` moves one place in the list.

```csharp
shapes.SendToBack(decision);
shapes.BringForward(decision, ZOrderStep.OnePosition);
```

## Frames

`Transform` is what the shape itself declares (`a:xfrm`): offset, extent, rotation and flips, each of which can be missing. A placeholder without a transform takes that of its layout. `GetEffectiveFrame()` gives the frame that counts, with the level that it comes from.

A frame is not rotated: it is the box before the rotation about its center. `GetSlideBounds` gives the box on the slide, by default around the rotated frame.

```csharp
start.Transform = start.Transform! with { Rotation = Angle.FromDegrees(90) };
ShapeFrame frame = start.GetEffectiveFrame().Value;
Rect2D before = frame.Bounds;
Rect2D after = start.GetSlideBounds(BoundsKind.RotatedFrame);
start.Transform = start.Transform with { Rotation = null };
```

## Groups

A group has a frame on its parent and a child space, `ChildOffset` and `ChildExtent` (`a:chOff`, `a:chExt`). The frames of its shapes are in the child space, which is mapped onto the frame: a group with an extent of twice its child extent shows its shapes at twice their size, and their own frames do not change. `GetLocalToSlideTransform` composes all groups around a shape.

`Group` keeps every shape where it is; `Ungroup` does too, and tells what the group itself had that is lost.

```csharp
AutoShape left = shapes.AddAutoShape(PresetShape.Ellipse, new Rect2D(Length.FromInches(1), Length.FromInches(4), Length.FromInches(1), Length.FromInches(1)));
AutoShape right = shapes.AddAutoShape(PresetShape.Ellipse, new Rect2D(Length.FromInches(3), Length.FromInches(4), Length.FromInches(1), Length.FromInches(1)));
GroupShape group = slide.Shapes.Group([left, right]);
DeclaredGroupTransform space = group.Transform!;
group.Transform = space with { Extent = new Size2D(space.Extent!.Value.Width * 2, space.Extent.Value.Height * 2) };
Rect2D doubled = left.GetSlideBounds();
UngroupResult parts = slide.Shapes.Ungroup(group);
UngroupDrops lost = parts.Dropped;
```

After you add, move or remove shapes in a group, `RecalculateBounds()` fits its frame around them.

## Preset geometry and adjust values

`PresetShape` has all presets of ECMA-376 (`a:prstGeom`). The yellow handles of PowerPoint change adjust values (`a:avLst`). `DescribeAdjustments` lists those of a preset with their name, value, range and unit, so code does not have to know them; most are parts of 100,000 of the shorter side.

A geometry is an immutable value: change it by assigning another one. Assigning a preset keeps the frame, the text and the formatting.

```csharp
start.Geometry = PresetGeometry.Create(PresetShape.RoundRectangle);
var rounded = (PresetGeometry)start.Geometry;
AdjustmentInfo corner = rounded.DescribeAdjustments()[0];
start.Geometry = rounded.WithAdjustment(corner.Name, 40_000);
```

## Custom geometry

A `CustomGeometry` (`a:custGeom`) has paths of lines, curves and arcs, and optionally guides, adjust values, handles, connection sites and a text rectangle. The builder takes lengths in the space of the path, which is stretched to the frame of the shape.

```csharp
CustomGeometry flag = CustomGeometry.CreateBuilder()
    .BeginPath(Length.FromInches(2), Length.FromInches(1))
    .MoveTo(Length.Zero, Length.Zero)
    .LineTo(Length.FromInches(2), Length.Zero)
    .LineTo(Length.FromInches(1.5), Length.FromInches(0.5))
    .LineTo(Length.FromInches(2), Length.FromInches(1))
    .LineTo(Length.Zero, Length.FromInches(1))
    .Close()
    .EndPath()
    .AddConnectionSite(Length.Zero, Length.FromInches(0.5), Angle.FromDegrees(180))
    .Build();
decision.Geometry = flag;
```

SVG path data becomes a custom geometry too, and every geometry can be written as path data at a size.

```csharp
AutoShape drop = shapes.AddAutoShape(PresetShape.Rectangle, new Rect2D(Length.FromInches(8), Length.FromInches(4), Length.FromInches(1), Length.FromInches(1)));
drop.Geometry = CustomGeometry.FromSvgPathData("M50 0 C80 40 90 55 90 70 A40 30 0 0 1 10 70 C10 55 20 40 50 0 Z", new SvgImportOptions { ViewBox = new SvgViewBox(0, 0, 100, 100) });
string path = SvgPathWriter.ToSvgPathData(drop.Geometry, Length.FromInches(1), Length.FromInches(1));
var star = PresetGeometry.Create(PresetShape.Star5).ToCustomGeometry(Length.FromInches(1), Length.FromInches(1));
```

## Connectors

A `Connector` (`p:cxnSp`) is a line between two ends. An end is a point, or a connection site of a shape: the sites are numbered from 0 in the order of the geometry, for a rectangle top, left, bottom, right. `Straight`, `Elbow` and `Curved` are the routes of PowerPoint; `Smart` looks for a way around other shapes.

```csharp
Connector arrow = shapes.AddConnector(ConnectorRouting.Elbow, ConnectorEndpoint.To(start, 3), ConnectorEndpoint.To(decision, 0));
Connector line = shapes.AddLine(new Point2D(Length.FromInches(1), Length.FromInches(6)), new Point2D(Length.FromInches(9), Length.FromInches(6)));
ConnectionEnd glued = arrow.Start!.Value;
```

When a shape moves, its connectors follow: `Presentation.ConnectorUpdate` says whether their ends only follow (the default), whether they are routed again, or whether they stay. `Reroute` picks the nearest sites, as the command Reroute Connectors does.

```csharp
presentation.ConnectorUpdate = ConnectorUpdate.Reroute;
decision.Transform = decision.Transform! with { Offset = new Point2D(Length.FromInches(5), Length.FromInches(3)) };
arrow.Reroute();
```

## Arrangement

`Align` and `Distribute` move shapes that have the same parent and never change a size. The reference is the selection, the slide or a key shape that stays where it is. Each call is one step of the undo history.

```csharp
slide.Shapes.Align([left, right, drop], ShapeAlignment.Middle, new AlignOptions { RelativeTo = AlignReference.KeyShape, KeyShape = left });
slide.Shapes.Distribute([left, right, drop], DistributeDirection.Horizontal, new DistributeOptions { Spacing = Length.FromInches(0.5) });
```

## Agents

Agents change the same things with [shape operations](../agents/operations/shapes.md). Fills, lines and effects of shapes are on the page about [formatting](formatting.md).
