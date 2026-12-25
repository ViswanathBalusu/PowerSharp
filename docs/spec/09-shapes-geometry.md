# 09. Shapes and geometry

Status: Draft 0.1 · Area code: SHP · Epic: [E09](../backlog/E09-shapes-geometry.md) · Depends on: [01](01-architecture.md), [03](03-display-list.md), [04](04-core-primitives.md), [05](05-diagnostics-limits-resources.md), [06](06-packaging.md), [07](07-document-model.md), [08](08-themes-styles.md), [21](21-pptx-io.md), [38](38-ai-agent-interface.md)

## 1. Scope

In scope:

- The shape tree (`p:spTree`) of slides, layouts, masters, notes slides, notes masters and handout masters, and every shape kind it can contain: auto shapes and text boxes (`p:sp`), groups (`p:grpSp`), picture frames (`p:pic`, members owned by [14](14-pictures-imaging.md)), graphic frames (`p:graphicFrame`, contents owned by the chapters in section 3.3), connectors (`p:cxnSp`), content parts (`p:contentPart`, ink owned by [15](15-media-ole-ink-zoom.md)), shapes wrapped in `mc:AlternateContent`, and unknown elements.
- Non-visual properties: shape ID, name, alternative text (`descr`), alternative-text title, hidden flag, decorative flag (`adec:decorative`), creation ID (`a16:creationId`), shape-level hyperlink slots, `isPhoto`/`userDrawn` flags, black-and-white mode attribute.
- Locks for every shape kind.
- Transforms: offset, extent, rotation, flips, group child offsets and extents, placeholder transform inheritance, local-to-slide matrices, bounds and hit testing.
- The preset geometry engine: all 187 presets of ECMA-376 `presetShapeDefinitions.xml`, the guide formula language with all 17 operators, built-in guides, adjust values and handles, connection sites, text rectangles, path commands and path fill modes; preset text warp geometry (41 presets of `presetTextWarpDefinitions.xml`).
- Custom geometry (`a:custGeom`): model, read, write and an editing API, including conversion of presets to custom geometry and (Enhancement) SVG path data import and export.
- Connectors: connection ends, connection-site resolution, following moved shapes, PowerPoint-compatible rerouting, and (Enhancement) obstacle-avoiding smart routing.
- Groups (group, ungroup, bounds recomputation), z-order, alignment and distribution (`ShapesAlignmentType` vocabulary), and (Enhancement) smart guides.
- Shape editing: add, insert, remove, clone, move between parents, default object styles and default names.
- Duplicate shape ID repair on read (diagnostic `PS0902`, required by FR-AIX-003).
- The shape AI surface: operations, `DeckView` fields and lint rules (section 12).

Out of scope:

- Fill, line, effects and 3D formatting in `spPr`, and the effective-format chain: [10](10-fill-line-effects-3d.md). This chapter owns geometry and transform parts of `spPr`; chapter 10 owns the formatting parts.
- Text bodies (`p:txBody`), body properties and the attachment of text warps to text: [11](11-text-model.md); glyph warping and text layout: [12](12-fonts-text-layout.md), [24](24-scene-construction.md).
- Placeholder matching and the placeholder chain: [07](07-document-model.md). Hyperlink values (`Hyperlink`): [07](07-document-model.md). Shape style references (`p:style`): [08](08-themes-styles.md).
- Picture frame members, image data and picture locks semantics beyond the shared lock enumeration: [14](14-pictures-imaging.md). Tables: [13](13-tables.md). Charts: [16](16-charts-model-data.md). SmartArt: [18](18-smartart.md). Media, OLE, ActiveX, zoom, ink, 3D models and camera feeds: [15](15-media-ole-ink-zoom.md).
- Shape thumbnails, black-and-white rendering and SVG export of single shapes: [24](24-scene-construction.md), [29](29-svg-emf-export.md).
- PPT binary and ODP mappings of shapes and geometry: [22](22-ppt-binary-io.md), [23](23-odp-io.md).
- Slide-size reflow, RTL mirroring of slide geometry, reading-order repair and document sanitization: chapter 40.

## 2. Normative references

Per [ADR-0008](adr/0008-latest-standards-policy.md) the newest edition or revision is normative; `docs/standards/README.md` records the revision used.

| Reference | Used for |
|---|---|
| ECMA-376-1:2016 (5th edition), PresentationML | `p:spTree`, `p:sp`, `p:grpSp`, `p:pic`, `p:graphicFrame`, `p:cxnSp`, `p:contentPart`, `p:nvSpPr`, `p:nvGrpSpPr`, `p:nvGraphicFramePr`, `p:nvCxnSpPr`, `p:cNvPr` (§19.3.1.12), `p:cNvSpPr`, `p:cNvGrpSpPr`, `p:cNvGraphicFramePr`, `p:cNvCxnSpPr`, `p:nvPr`, `p:xfrm` |
| ECMA-376-1:2016, DrawingML | `a:xfrm`, `a:off`, `a:ext`, `a:chOff`, `a:chExt`, `a:prstGeom`, `a:custGeom`, `a:avLst`, `a:gdLst`, `a:gd`, `a:ahLst`, `a:ahXY`, `a:ahPolar`, `a:cxnLst`, `a:cxn`, `a:rect`, `a:pathLst`, `a:path`, `a:moveTo`, `a:lnTo`, `a:arcTo`, `a:quadBezTo`, `a:cubicBezTo`, `a:close`, `a:pt`, `a:pos`, `a:spLocks`, `a:grpSpLocks`, `a:graphicFrameLocks`, `a:cxnSpLocks`, `a:picLocks`, `a:stCxn`, `a:endCxn`, `a:graphic`, `a:graphicData`, `a:prstTxWarp`; simple types `ST_ShapeType`, `ST_TextShapeType`, `ST_Coordinate`, `ST_PositiveCoordinate`, `ST_Angle`, `ST_DrawingElementId`, `ST_GeomGuideName`, `ST_GeomGuideFormula`, `ST_AdjCoordinate`, `ST_AdjAngle`, `ST_PathFillMode`, `ST_BlackWhiteMode` |
| ECMA-376-1:2016 electronic attachments `presetShapeDefinitions.xml` and `presetTextWarpDefinitions.xml` | Definitions of the 187 preset shapes and 41 preset text warps |
| ECMA-376-3 (Markup Compatibility and Extensibility), current edition | `mc:AlternateContent`, `mc:Choice@Requires`, `mc:Fallback`, `mc:Ignorable` at shape-tree level |
| [MS-OI29500], latest revision | PowerPoint deviations for the elements above (cited per requirement as "[MS-OI29500] notes on element …") |
| [MS-ODRAWXML], latest revision | `a16:creationId`, `a16:predDERef`, `adec:decorative`, `a14:cpLocks`, `a14:hiddenFill` presence (formatting in chapter 10) |
| [MS-PPTX], latest revision | `p14:contentPart`, `p14:nvContentPartPr`, `p14:xfrm`, PresentationML shape extensions |
| W3C SVG 1.1 Second Edition §8.3 and Appendix F.6 | Path data grammar and elliptical-arc conversion for the SVG import Enhancement |
| WCAG 2.2 §1.1.1 | Alternative text and decorative marking |

## 3. Concepts and model

### 3.1 Terms

| Term | Meaning |
|---|---|
| Shape tree | The ordered tree of shapes of one slide-like part. Document order is z-order: the first child is backmost. |
| Shape kind | The model class of a shape element, decided by its element name, `graphicData@uri` or non-visual children (section 3.3). |
| Frame | The rectangle (offset and extent) plus rotation and flips of a shape in its parent's coordinate space. |
| Child space | The coordinate space of a group's children, defined by `chOff`/`chExt` and mapped onto the group's frame. |
| Slide space | EMU coordinates of the slide-like part, origin at the top-left corner. |
| Geometry | Preset or custom description of a shape's outline as guides, paths, handles, connection sites and a text rectangle. |
| Guide | A named value computed by a formula (`a:gd`). Adjust values are guides whose values the user can change. |
| Handle | An interactive control (`a:ahXY`, `a:ahPolar`) bound to one or two adjust values. |
| Connection site | A point and outward angle on the geometry where connector ends attach (`a:cxn`). |
| Text rectangle | The rectangle inside the shape where text is laid out before body insets (`a:rect`). |
| Evaluated geometry | Paths, sites, handles and text rectangle computed for a concrete width and height. |

### 3.2 Coordinate spaces, units and invariants

- All model lengths are EMU (`long`) exposed as `Length`; angles are `Angle` (60,000ths of a degree, positive clockwise in the y-down slide space); ratios are `Ratio` (1/100,000) ([04](04-core-primitives.md)).
- Offsets lie in the `ST_Coordinate` range (−27,273,042,329,600 to 27,273,042,316,900 EMU); extents lie in `ST_PositiveCoordinate` (0 to 27,273,042,316,900 EMU).
- Geometry evaluation uses `double` and keeps results in EMU-valued doubles until scene construction converts them to points ([03](03-display-list.md) §3).
- Shape IDs are unique across one shape tree, including the tree root, all nested groups and graphic frames ([38](38-ai-agent-interface.md) §4.2). The shape inside every branch of one `mc:AlternateContent` shares one ID.
- Every shape has exactly one parent: the shape tree root or a group ([01](01-architecture.md) §6.1).
- Index 0 of a shape collection is backmost. `ZIndex` is the position in the parent collection; the slide-wide paint order is the depth-first order of the tree.

### 3.3 Shape kinds

| Element | Condition | Model class | Members owned by |
|---|---|---|---|
| `p:sp` | any | `AutoShape` (text box when `cNvSpPr@txBox="1"`) | 09 (text body: 11) |
| `p:grpSp` | any | `GroupShape` | 09 |
| `p:cxnSp` | any | `Connector` | 09 |
| `p:pic` | no media element in `nvPr` | `PictureFrame` | 14 |
| `p:pic` | `a:videoFile`, `a:quickTimeFile` or video `p14:media` | `VideoFrame` | 15 |
| `p:pic` | `a:audioFile`, `a:wavAudioFile`, `a:audioCd` or audio `p14:media` | `AudioFrame` | 15 |
| `p:graphicFrame` | `graphicData@uri` = `http://schemas.openxmlformats.org/drawingml/2006/table` | `Table` | 13 |
| `p:graphicFrame` | `…/drawingml/2006/chart` or `http://schemas.microsoft.com/office/drawing/2014/chartex` | `ChartFrame` | 16 |
| `p:graphicFrame` | `…/drawingml/2006/diagram` | `SmartArtFrame` | 18 |
| `p:graphicFrame` | `…/presentationml/2006/ole` | `OleObjectFrame` | 15 |
| `p:graphicFrame` | `http://schemas.openxmlformats.org/drawingml/2006/compatibility` whose `com:legacyDrawing` refers to a VML diagram | `LegacyDiagramFrame` (other legacy drawings: `UnknownGraphicFrame`) | 15 |
| `p:graphicFrame` | `http://schemas.microsoft.com/office/powerpoint/2016/slidezoom`, `…/sectionzoom`, `…/summaryzoom` | `SlideZoomFrame`, `SectionZoomFrame`, `SummaryZoomFrame` | 15 |
| `p:graphicFrame` | `http://schemas.microsoft.com/office/drawing/2017/model3d` | `Model3DFrame` | 15 |
| `p:graphicFrame` | any other URI | `UnknownGraphicFrame` | 09 |
| `p:contentPart`, `p14:contentPart` | target part is InkML | `InkShape` or `InkActionsShape` | 15 |
| `p:contentPart`, `p14:contentPart` | other target | `UnknownContentPart` | 09 |
| `mc:AlternateContent` | wraps one shape per branch | class of the selected branch's shape | 09 + owner |
| any other element | — | `UnknownShape` | 09 |

Camera-feed (Cameo) objects and slide-recording media are recognized by their Office extension markup inside the shape's non-visual properties and modeled by [15](15-media-ole-ink-zoom.md).

### 3.4 Shape model (C# sketch)

Geometry primitives (`LengthPoint`, `LengthSize`, `LengthRect`) are the chapter 04 types; the names here are placeholders until E04 API review.

```csharp
namespace PowerSharp.Shapes;

[ModelHierarchy] // allowed non-sealed model hierarchy (analyzer rule PSR001 in E01)
public abstract class Shape : ModelNode
{
    public uint Id { get; }                              // cNvPr@id, unique in the tree
    public ShapeKind Kind { get; }
    public string Name { get; set; }                     // cNvPr@name ("" allowed)
    public string? AltText { get; set; }                 // cNvPr@descr
    public string? AltTextTitle { get; set; }            // cNvPr@title
    public bool IsHidden { get; set; }                   // cNvPr@hidden
    public bool IsDecorative { get; set; }               // adec:decorative
    public Guid? CreationId { get; }                     // a16:creationId
    public Hyperlink? ClickAction { get; set; }          // cNvPr/a:hlinkClick (type: chapter 07)
    public Hyperlink? HoverAction { get; set; }          // cNvPr/a:hlinkHover
    public bool IsPhoto { get; set; }                    // nvPr@isPhoto
    public bool IsUserDrawn { get; set; }                // nvPr@userDrawn
    public BlackWhiteMode? BlackWhiteMode { get; set; }  // @bwMode (rendering semantics: chapter 24, SR-SCN-001)
    public DeclaredTransform? Transform { get; set; }    // xfrm; null = inherit (placeholders) or not declared
    public ShapeLockFlags Locks { get; set; }            // validated against SupportedLocks
    public abstract ShapeLockFlags SupportedLocks { get; }
    public PlaceholderInfo? Placeholder { get; }         // chapter 07
    public GroupShape? ParentGroup { get; }
    public ShapeTree Tree { get; }
    public int ZIndex { get; }
    public AlternateContentInfo? AlternateContent { get; } // selected branch and preserved branches

    public EffectiveValue<ShapeFrame> GetEffectiveFrame();   // after placeholder inheritance
    public ShapeTransform GetLocalToSlideTransform();         // composed through all groups
    public LengthRect GetSlideBounds(BoundsKind kind = BoundsKind.RotatedFrame);
    public bool HitTest(Point2D slidePoint, HitTestOptions? options = null); // MinimumLineWidth (3 pt), RequiresVisibleFill (false)
}

public sealed class AutoShape : Shape
{
    public bool IsTextBox { get; set; }                  // cNvSpPr@txBox
    public bool UseBackgroundFill { get; set; }          // p:sp@useBgFill (rendering: chapter 10)
    public ShapeGeometry? Geometry { get; set; }         // null = inherit (placeholders) else rectangle
    public ShapeFormat Format { get; }                   // spPr formatting: chapter 10
    public ShapeStyleReference? Style { get; set; }      // p:style: chapter 08
    public TextBody? TextBody { get; }                   // chapter 11
    public TextBody EnsureTextBody();
    public EffectiveValue<ShapeGeometry> GetEffectiveGeometry();
}

public sealed class GroupShape : Shape
{
    public new DeclaredGroupTransform? Transform { get; set; } // adds chOff/chExt
    public ShapeCollection Shapes { get; }
    public GroupFormat Format { get; }                   // grpSpPr fill/effects/scene3d: chapter 10
    public void RecalculateBounds();                     // frame = union of children; chOff/chExt reset
}

public sealed class Connector : Shape
{
    public ShapeGeometry Geometry { get; set; }          // usually line/straightConnector1/bent*/curved*
    public ConnectionEnd? Start { get; set; }            // stCxn
    public ConnectionEnd? End { get; set; }              // endCxn
    public ShapeFormat Format { get; }
    public ShapeStyleReference? Style { get; set; }
    public void Reroute(RerouteOptions? options = null);
}

public readonly record struct ConnectionEnd(uint ShapeId, int SiteIndex);

public abstract class GraphicFrame : Shape { public string GraphicDataUri { get; } }
public sealed class UnknownGraphicFrame : GraphicFrame { public PreservedPayload GraphicData { get; } }
public abstract class ContentPart : Shape { public PartReference Target { get; } }
public sealed class UnknownContentPart : ContentPart { }
public sealed class UnknownShape : Shape { public PreservedPayload Element { get; } }

public sealed class ShapeTree : ModelNode               // owned by Slide, SlideLayout, SlideMaster, NotesSlide, NotesMaster, HandoutMaster
{
    public ShapeCollection Shapes { get; }
    public PreservedPayload RootProperties { get; }      // nvGrpSpPr and grpSpPr of p:spTree
    public Shape? FindById(uint id);
    public IReadOnlyList<Shape> FindByName(string name);
    public Shape? FindByAltText(string altText);
    public IEnumerable<Shape> Descendants();             // depth-first paint order
    public GroupShape Group(IReadOnlyList<Shape> shapes);
    public IReadOnlyList<Shape> Ungroup(GroupShape group, UngroupOptions? options = null);
    public void Align(IReadOnlyList<Shape> shapes, ShapeAlignment alignment, AlignOptions? options = null);
    public void Distribute(IReadOnlyList<Shape> shapes, DistributeDirection direction, DistributeOptions? options = null);
}

public sealed class ShapeCollection : IReadOnlyList<Shape>
{
    public AutoShape AddAutoShape(PresetShape preset, LengthRect bounds);
    public AutoShape InsertAutoShape(int index, PresetShape preset, LengthRect bounds);
    public AutoShape AddTextBox(LengthRect bounds, string? text = null);
    public Connector AddLine(LengthPoint from, LengthPoint to);
    public Connector AddConnector(ConnectorRouting routing, ConnectorEndpoint start, ConnectorEndpoint end);
    public GroupShape AddGroup();
    public T InsertClone<T>(int index, T source, LengthPoint? position = null) where T : Shape;
    public void Remove(Shape shape);
    public void RemoveAt(int index);
    public void Clear();
    public void Move(int fromIndex, int toIndex);
    public void BringToFront(Shape shape);
    public void SendToBack(Shape shape);
    public void BringForward(Shape shape, ZOrderStep step = ZOrderStep.NextOverlapping);
    public void SendBackward(Shape shape, ZOrderStep step = ZOrderStep.NextOverlapping);
    public int IndexOf(Shape shape);
    // Kind-specific factories (AddPicture, AddTable, AddChart, AddSmartArt, AddVideo, AddOleObject, AddZoom, AddInk…)
    // are defined by the owning chapters on this type.
}

[Flags]
public enum ShapeLockFlags
{
    None = 0, Grouping = 1 << 0, Ungrouping = 1 << 1, Select = 1 << 2, Rotate = 1 << 3, AspectRatio = 1 << 4,
    Move = 1 << 5, Resize = 1 << 6, EditPoints = 1 << 7, AdjustHandles = 1 << 8, ChangeArrowheads = 1 << 9,
    ChangeShapeType = 1 << 10, EditText = 1 << 11, Drilldown = 1 << 12, Crop = 1 << 13,
}

public sealed record DeclaredTransform(LengthPoint? Offset, LengthSize? Extent, Angle? Rotation, bool? FlipHorizontal, bool? FlipVertical);
public sealed record DeclaredGroupTransform(LengthPoint? Offset, LengthSize? Extent, LengthPoint? ChildOffset, LengthSize? ChildExtent,
    Angle? Rotation, bool? FlipHorizontal, bool? FlipVertical);

public readonly record struct ShapeFrame(Length X, Length Y, Length Width, Length Height, Angle Rotation, bool FlipHorizontal, bool FlipVertical)
{
    public LengthPoint Center { get; }
    public LengthRect Bounds { get; }        // unrotated frame
    public LengthRect RotatedBounds { get; } // axis-aligned bounds of the rotated frame
}

public enum ShapeAlignment { Left, Center, Right, Top, Middle, Bottom }
public enum DistributeDirection { Horizontal, Vertical }
public enum BoundsKind { Frame, RotatedFrame, Visual }
```

### 3.5 Geometry model (C# sketch)

Geometry is an immutable value replaced as a whole (`shape.Geometry = geometry.WithAdjustment("adj", 25000)`), which keeps undo, caching and sharing simple.

```csharp
namespace PowerSharp.Shapes.Geometry;

public enum PresetShape { Line, LineInverse, Triangle, RightTriangle, Rectangle, /* … 187 members, ST_ShapeType order … */ ChartPlus, Unknown }

public abstract record ShapeGeometry;

public sealed record PresetGeometry(PresetShape Preset, IReadOnlyList<GeometryGuide> Adjustments, string? RawToken = null) : ShapeGeometry
{
    public static PresetGeometry Create(PresetShape preset);
    public long GetAdjustment(string name);                 // declared, else the preset default
    public PresetGeometry WithAdjustment(string name, long value);
    public PresetGeometry WithDefaultAdjustments();
    public IReadOnlyList<AdjustmentInfo> DescribeAdjustments();
    public CustomGeometry ToCustomGeometry(Length width, Length height); // "Edit Points"
}

public sealed record CustomGeometry(
    IReadOnlyList<GeometryGuide> AdjustValues,               // avLst
    IReadOnlyList<GeometryGuide> Guides,                     // gdLst
    IReadOnlyList<AdjustHandle> Handles,                     // ahLst
    IReadOnlyList<ConnectionSite> ConnectionSites,           // cxnLst
    GeometryTextRect? TextRect,                              // rect
    IReadOnlyList<GeometryPath> Paths) : ShapeGeometry       // pathLst
{
    public static CustomGeometryBuilder CreateBuilder();
    public static CustomGeometry FromSvgPathData(string pathData, SvgImportOptions? options = null); // Enhancement
    public string ToSvgPathData(Length width, Length height);                                         // Enhancement
}

public readonly record struct GeometryGuide(string Name, GuideFormula Formula);
public sealed record GuideFormula(GuideOperator Operator, GeometryValue A, GeometryValue? B = null, GeometryValue? C = null)
{
    public static GuideFormula Parse(string fmla);   // throws FormatException with the token position
    public override string ToString();               // canonical "op a b c"
}
public enum GuideOperator { MultiplyDivide, AddSubtract, AddDivide, IfElse, Absolute, ArcTan2, CosArcTan2, Cosine, Maximum,
    Minimum, Modulus, Pin, SinArcTan2, Sine, SquareRoot, Tangent, Value }
public readonly record struct GeometryValue(long Literal, string? GuideName)   // either a literal or a guide reference
{
    public static GeometryValue Of(long literal);
    public static GeometryValue Guide(string name);
}
public readonly record struct GeometryPoint(GeometryValue X, GeometryValue Y);

public abstract record AdjustHandle(GeometryPoint Position);
public sealed record XYHandle(GeometryPoint Position, string? GuideX, GeometryValue? MinX, GeometryValue? MaxX,
    string? GuideY, GeometryValue? MinY, GeometryValue? MaxY) : AdjustHandle(Position);
public sealed record PolarHandle(GeometryPoint Position, string? GuideRadius, GeometryValue? MinRadius, GeometryValue? MaxRadius,
    string? GuideAngle, GeometryValue? MinAngle, GeometryValue? MaxAngle) : AdjustHandle(Position);

public readonly record struct ConnectionSite(GeometryValue Angle, GeometryPoint Position);
public sealed record GeometryTextRect(GeometryValue Left, GeometryValue Top, GeometryValue Right, GeometryValue Bottom);

public sealed record GeometryPath(long Width, long Height, PathFillMode Fill, bool Stroke, bool ExtrusionOk,
    IReadOnlyList<PathCommand> Commands);
public enum PathFillMode { None, Normal, Lighten, LightenLess, Darken, DarkenLess }

public abstract record PathCommand;
public sealed record MoveToCommand(GeometryPoint Point) : PathCommand;
public sealed record LineToCommand(GeometryPoint Point) : PathCommand;
public sealed record ArcToCommand(GeometryValue WidthRadius, GeometryValue HeightRadius, GeometryValue StartAngle, GeometryValue SwingAngle) : PathCommand;
public sealed record QuadraticBezierToCommand(GeometryPoint Control, GeometryPoint End) : PathCommand;
public sealed record CubicBezierToCommand(GeometryPoint Control1, GeometryPoint Control2, GeometryPoint End) : PathCommand;
public sealed record CloseCommand : PathCommand;

public sealed record AdjustmentInfo(string Name, long DefaultValue, long Value, long? Minimum, long? Maximum,
    AdjustmentUnit Unit, AdjustmentRole Role, int? HandleIndex);
public enum AdjustmentUnit { ShortSideRatio, WidthRatio, HeightRatio, Angle, Ratio, Coordinate }
public enum AdjustmentRole { Custom, CornerSize, LeftUpCorner, RightUpCorner, UpCorners, DownCorners, Thickness, ArrowTailThickness,
    ArrowheadLength, ArrowheadWidth, Radius, Depth, ShapePartOffset, Angle, StartAngle, EndAngle, StartPointX, StartPointY,
    ConnectorPoint1X, ConnectorPoint1Y, ConnectorPoint2X, ConnectorPoint2Y, ConnectorBendPositionX, ConnectorBendPositionY,
    AttachX, AttachY, CalloutHeight, CalloutWidth, CalloutSize, Curvature, HorizontalThickness, VerticalThickness,
    VerticalSize, HorizontalSize, Top }

public sealed class CustomGeometryBuilder
{
    public CustomGeometryBuilder BeginPath(Length? width = null, Length? height = null, PathFillMode fill = PathFillMode.Normal, bool stroke = true);
    public CustomGeometryBuilder MoveTo(Length x, Length y);
    public CustomGeometryBuilder LineTo(Length x, Length y);
    public CustomGeometryBuilder ArcTo(Length widthRadius, Length heightRadius, Angle start, Angle swing);
    public CustomGeometryBuilder QuadraticBezierTo(Length cx, Length cy, Length x, Length y);
    public CustomGeometryBuilder CubicBezierTo(Length c1x, Length c1y, Length c2x, Length c2y, Length x, Length y);
    public CustomGeometryBuilder Close();
    public CustomGeometryBuilder EndPath();
    public CustomGeometryBuilder AddConnectionSite(Length x, Length y, Angle direction);
    public CustomGeometryBuilder SetTextRect(Length left, Length top, Length right, Length bottom);
    public CustomGeometry Build();      // validates; throws ArgumentException naming the offending command index
}

public enum PresetTextWarp { NoShape, Plain, Stop, Triangle, TriangleInverted, Chevron, ChevronInverted, RingInside, RingOutside,
    ArchUp, ArchDown, Circle, Button, ArchUpPour, ArchDownPour, CirclePour, ButtonPour, CurveUp, CurveDown, CanUp, CanDown,
    Wave1, Wave2, DoubleWave1, Wave4, Inflate, Deflate, InflateBottom, DeflateBottom, InflateTop, DeflateTop, DeflateInflate,
    DeflateInflateDeflate, FadeRight, FadeLeft, FadeUp, FadeDown, SlantUp, SlantDown, CascadeUp, CascadeDown, Unknown }
```

### 3.6 Evaluated geometry

```csharp
public static class GeometryEvaluator
{
    public static EvaluatedGeometry Evaluate(ShapeGeometry geometry, Length width, Length height);   // pure, cached by callers
    public static EvaluatedTextWarp EvaluateWarp(PresetTextWarp warp, IReadOnlyList<GeometryGuide> adjustments, Length width, Length height);
}

public sealed class EvaluatedGeometry
{
    public IReadOnlyList<EvaluatedPath> Paths { get; }                  // shape-local EMU (double), arcs converted to cubics
    public IReadOnlyList<EvaluatedConnectionSite> ConnectionSites { get; } // local point and outward direction (radians)
    public IReadOnlyList<EvaluatedHandle> Handles { get; }              // local point, bound guides, limits
    public EvaluatedRect TextRect { get; }
    public double GetGuide(string name);                                // every built-in, adjust value and guide
    public EvaluatedRect PathBounds { get; }
}

public sealed record EvaluatedPath(PathFillMode Fill, bool Stroke, bool ExtrusionOk, IReadOnlyList<EvaluatedSegment> Segments);
public readonly record struct EvaluatedSegment(SegmentKind Kind, double X1, double Y1, double X2, double Y2, double X3, double Y3);
public enum SegmentKind { MoveTo, LineTo, QuadTo, CubicTo, Close }
```

`EvaluatedPath` is PowerSharp's equivalent of a "shape element": one renderable outline with its fill source (`Fill`) and stroke source (`Stroke`).

### 3.7 Invariants enforced by the model

1. A shape belongs to exactly one collection; inserting an attached shape throws `InvalidOperationException` naming the current owner.
2. `Shape.Id` is unique in its tree; allocation never reuses an ID within the presentation's lifetime (IR-ARC-011).
3. `Locks` contains only flags in `SupportedLocks`.
4. `ConnectionEnd.SiteIndex` is ≥ 0; a connection end may reference a shape that no longer exists only when it was read that way (it is then reported and treated as unattached).
5. A group contains at least one child after any API operation; a group left empty by removals is removed with it.
6. Geometry values are immutable and can be shared between shapes.

## 4. Functional requirements

### 4.1 Public API shape

| ID | Requirement | Pri | MS | Verify |
|---|---|---|---|---|
| IR-SHP-001 | `Shape` MUST be an abstract model class marked `[ModelHierarchy]` whose concrete kinds are sealed (`AutoShape`, `GroupShape`, `Connector`, `UnknownShape`, and the subclasses of the abstract `GraphicFrame` and `ContentPart`); `PictureFrame` ([14](14-pictures-imaging.md)) MAY stay unsealed only to admit the media frames of [15](15-media-ole-ink-zoom.md). | P0 | M1 | A |
| IR-SHP-002 | `ShapeCollection` MUST implement `IReadOnlyList<Shape>` and expose only explicit mutation methods (section 3.4); kind-specific factories of other chapters MUST be members of the same type so every shape kind is created through one collection. | P0 | M1 | A |
| IR-SHP-003 | Transforms, frames, geometry, guides, handles, sites and path commands MUST be immutable records or record structs built on `Length`, `Angle` and `Ratio`, with no `float` coordinates in public API. | P0 | M1 | A |
| IR-SHP-004 | `PresetShape` MUST have exactly one member per `ST_ShapeType` token (187) plus `Unknown`, and `PresetShapeTokens.ToToken` and `TryParse` MUST map members and tokens both ways without loss. | P0 | M1 | U |
| IR-SHP-005 | `ShapeLockFlags` MUST cover every lock attribute of section 5.3; each kind MUST expose `SupportedLocks`, and setting an unsupported flag MUST throw `ArgumentException` naming the flag. | P0 | M1 | U |
| IR-SHP-006 | `ShapeFrame` MUST be a `readonly record struct` exposing offset, extent, rotation, flips, center, unrotated bounds and rotated bounds. | P0 | M1 | U |
| IR-SHP-007 | `GeometryEvaluator.Evaluate` MUST be a pure public function returning `EvaluatedGeometry` for any preset or custom geometry and size. | P0 | M1 | U |
| IR-SHP-008 | `CustomGeometryBuilder` MUST build custom geometry from `Length` and `Angle` arguments and validate it in `Build()`. | P0 | M1 | U |
| IR-SHP-009 | `GetEffectiveFrame` and `GetEffectiveGeometry` MUST return `EffectiveValue<T>` carrying the source level ([01](01-architecture.md) §6.3). | P0 | M1 | U |
| IR-SHP-010 | Arrangement APIs (group, ungroup, align, distribute, z-order, reroute) MUST be members of `ShapeTree`, `ShapeCollection` or `Connector` and MUST run through the shared operations engine (FR-ARC-090). | P0 | M1 | U |
| IR-SHP-011 | Public setters MUST validate `ST_Coordinate` and `ST_PositiveCoordinate` ranges, non-negative extents and finite values, and throw `ArgumentOutOfRangeException` with the parameter name. | P0 | M1 | U |
| IR-SHP-012 | Every public type and member of this chapter MUST carry XML documentation whose remarks cite the ECMA-376 element it maps to (API9). | P1 | M1 | A |

### 4.2 Shape tree and kinds

| ID | Requirement | Pri | MS | Verify |
|---|---|---|---|---|
| FR-SHP-001 | Every slide, slide layout, slide master, notes slide, notes master and handout master MUST own exactly one `ShapeTree`. | P0 | M1 | U |
| FR-SHP-002 | The reader MUST classify each shape-tree child by the rules of section 3.3 and create the corresponding model class. | P0 | M1 | U |
| FR-SHP-003 | Shape collections MUST keep document order as z-order at every nesting level, with index 0 backmost. | P0 | M1 | R |
| FR-SHP-004 | `ShapeTree.Descendants()` MUST enumerate shapes depth-first in paint order, entering each group at its position. | P0 | M1 | U |
| FR-SHP-005 | A graphic frame with an unrecognized `graphicData@uri` MUST be modeled as `UnknownGraphicFrame`, keeping frame, non-visual properties and locks editable and preserving `a:graphicData` verbatim. | P0 | M1 | R |
| FR-SHP-006 | A content part whose target is not InkML MUST be modeled as `UnknownContentPart` with its relationship and target part preserved. | P0 | M1 | R |
| FR-SHP-007 | An unrecognized shape-tree element MUST be modeled as `UnknownShape` at its z position and re-emitted verbatim. | P0 | M1 | R |
| FR-SHP-008 | The tree root's `nvGrpSpPr` and `grpSpPr` MUST be preserved; a new tree MUST get root ID 1, an empty name and an all-zero group transform. | P0 | M1 | R |
| FR-SHP-009 | Shapes wrapped in `mc:AlternateContent` MUST be modeled from the selected branch (SR-SHP-070) and expose `AlternateContentInfo` (required namespaces of the selected branch, fallback kind). | P0 | M1 | R |
| FR-SHP-010 | `ShapeKind` MUST distinguish auto shape, text box, group, connector, picture, audio, video, table, chart, SmartArt, OLE object, legacy diagram, slide zoom, section zoom, summary zoom, 3D model, camera feed, ink, ink actions, unknown graphic frame, unknown content part and unknown shape. | P0 | M1 | U |
| FR-SHP-011 | `FindById`, `FindByName` and `FindByAltText` MUST search nested groups; `FindByName` MUST return all matches in paint order. | P1 | M1 | U |
| FR-SHP-012 | Moving a shape between parents MUST be a remove plus insert that keeps its ID inside the same tree and allocates a new ID when the target tree differs. | P0 | M1 | U |

### 4.3 Non-visual properties

| ID | Requirement | Pri | MS | Verify |
|---|---|---|---|---|
| FR-SHP-020 | `Name` MUST round-trip exactly, including empty names, surrounding spaces and non-ASCII characters; assigning `null` MUST throw. | P0 | M1 | R |
| FR-SHP-021 | `AltText` and `AltTextTitle` MUST distinguish absent (`null`) from empty (`""`) and round-trip both. | P0 | M1 | R |
| FR-SHP-022 | `IsHidden` MUST map to `cNvPr@hidden`; hidden shapes MUST stay in the model, in z-order and in `DeckView` when `IncludeHidden` is set. | P0 | M1 | R |
| FR-SHP-023 | `IsDecorative` MUST map to the `adec:decorative` extension; setting it through the typed API MUST NOT clear alternative text (the operation default does, FR-SHP-430). | P0 | M1 | R |
| FR-SHP-024 | `CreationId` MUST be read from `a16:creationId`; shapes created or cloned by PowerSharp MUST get a creation ID derived deterministically from the presentation's ID seed, the page (its kind, ID and creation ID) and the new shape ID (constraint C8). The page is part of it because shape IDs are unique only within a page: without it the shapes with the same ID on two slides had the same creation ID. IDs that a file has are never changed. | P1 | M1 | U |
| FR-SHP-025 | `ClickAction` and `HoverAction` MUST map to `a:hlinkClick` and `a:hlinkHover` inside `cNvPr` using the chapter 07 hyperlink model, with relationship targets remapped on clone. | P0 | M1 | R |
| FR-SHP-026 | `IsPhoto` and `IsUserDrawn` MUST round-trip; shapes added by PowerSharp to layouts and masters MUST set `userDrawn="1"` as PowerPoint does for user-added master content. | P1 | M1 | R |
| FR-SHP-027 | `BlackWhiteMode` MUST round-trip all 11 `ST_BlackWhiteMode` tokens on `spPr`, `grpSpPr`, `p:graphicFrame` and content parts. | P1 | M1 | R |
| FR-SHP-028 | Unknown extensions in `cNvPr`, the kind-specific `cNvXxPr`, `nvPr` and shape-level `extLst` (including `a16:predDERef`) MUST be preserved in order (FR-ARC-020). | P0 | M1 | R |
| FR-SHP-029 | Alternative text MUST be stored exactly as given; setters MUST reject strings containing U+0000. | P0 | M1 | U |
| FR-SHP-030 | Enhancement: `Shape.GetAccessibleName()` MUST return the alternative-text title, else the alternative text, else a text summary, else the name, so agents and accessible exporters ([27](27-pdf-export.md), [30](30-web-exports.md)) share one rule. | P1 | M1 | U |

### 4.4 Locks

| ID | Requirement | Pri | MS | Verify |
|---|---|---|---|---|
| FR-SHP-040 | Lock flags MUST be read from and written to the lock element of each kind (`spLocks`, `grpSpLocks`, `graphicFrameLocks`, `cxnSpLocks`, `picLocks`, `a14:cpLocks`) with the attribute sets of SR-SHP-030..035. | P0 | M1 | R |
| FR-SHP-041 | The typed API MUST NOT enforce locks; locks are user-interface hints, as in PowerPoint. | P0 | M1 | U |
| FR-SHP-042 | Enhancement: operations (section 12) MUST enforce locks by default and fail with `PSA0905` unless the operation sets `overrideLocks: true`, protecting templates from accidental agent edits. | P1 | M1 | U |
| FR-SHP-043 | Under `noChangeAspect`, operation-driven resizes MUST keep the current aspect ratio and report the adjusted extent as a warning. | P1 | M1 | U |
| FR-SHP-044 | A lock element present on read with no flag set MUST be re-emitted as present. | P2 | M1 | R |
| FR-SHP-045 | `ShapeLockFlags.Crop` MUST be supported only by picture frames and the media frames derived from them. | P1 | M1 | U |

### 4.5 Transforms and bounds

| ID | Requirement | Pri | MS | Verify |
|---|---|---|---|---|
| FR-SHP-050 | `Transform` MUST keep declared offset, extent, rotation and flips as nullable components so partial `a:xfrm` elements round-trip. | P0 | M1 | R |
| FR-SHP-051 | `GetEffectiveFrame` MUST resolve each transform component from the shape, then the layout placeholder, then the master placeholder (chain from [07](07-document-model.md)), then zero for offset, extent and rotation and false for flips. | P0 | M1 | U |
| FR-SHP-052 | Effective rotation MUST be normalized to [0, 21,600,000) while the declared value is kept as read. | P0 | M1 | U |
| FR-SHP-053 | `GetLocalToSlideTransform` MUST compose the matrices of section 6.2 through all ancestor groups. | P0 | M1 | U |
| FR-SHP-054 | Group child mapping MUST scale child offsets and extents before applying the child's own rotation, so rotated children are never sheared by non-uniform group scale; a child on its side takes the scales of the other axes (section 6.2). | P0 | M2 | V |
| FR-SHP-055 | A group with a zero child-extent component MUST use scale 1 on that axis and report `PS0904`. | P0 | M1 | U |
| FR-SHP-056 | `GetSlideBounds` MUST return, for `Frame`, the unrotated frame mapped to slide space; for `RotatedFrame`, the axis-aligned bounds of the rotated frame; for `Visual`, the rotated-frame bounds extended by line, arrowhead and effect extents supplied by [10](10-fill-line-effects-3d.md). | P0 | M1 | U |
| FR-SHP-057 | `HitTest` MUST test a slide point against the evaluated fill area and, for shapes with a line, against the stroke outline widened to at least 3 pt, in the shape's local space. | P2 | M2 | U |
| FR-SHP-058 | Setting part of a placeholder's transform MUST write a full `a:xfrm` whose other components come from the effective frame, so position and size stop inheriting together. | P0 | M1 | U |
| FR-SHP-059 | Setting a group's frame MUST scale its children by changing only the group's offset and extent (child space unchanged), matching PowerPoint's group resize. | P0 | M1 | U |
| FR-SHP-060 | Graphic-frame rotation and flips MUST be preserved for every kind and applied in rendering only for kinds whose owning chapter allows rotation (tables and charts render unrotated, section 6.2). | P1 | M2 | V |
| FR-SHP-061 | A placeholder without declared geometry MUST inherit geometry through the placeholder chain, defaulting to the `rect` preset; a non-placeholder auto shape without geometry MUST be treated as `rect`. | P0 | M1 | U |

### 4.6 Preset geometry

| ID | Requirement | Pri | MS | Verify |
|---|---|---|---|---|
| FR-SHP-080 | The engine MUST implement all 187 presets of ECMA-376 `presetShapeDefinitions.xml` with their adjust defaults, guides, handles, connection sites, text rectangles and paths. | P0 | M1–M2 | U |
| FR-SHP-081 | Preset definitions MUST be compiled at build time from the ECMA-376 attachment by a generator in `tools/` into compact tables, with no XML parsing at run time. | P0 | M1 | C |
| FR-SHP-082 | The generator MUST fail the build when a definition references a guide that is neither defined earlier in the preset nor built in (section 6.6), or uses an unknown operator or path command. | P0 | M1 | C |
| FR-SHP-083 | Declared adjust values MUST override preset defaults by name; names not defined by the preset MUST be preserved and ignored in evaluation. | P0 | M1 | R |
| FR-SHP-084 | Adjust values outside the range a preset pins them to MUST be kept as declared and limited only by the preset's own `pin` guides during evaluation. | P0 | M1 | U |
| FR-SHP-085 | `DescribeAdjustments` MUST return, for each adjust value, its default, current value, minimum and maximum from the bound handle, unit and semantic role. | P1 | M1 | U |
| FR-SHP-086 | Semantic roles (`AdjustmentRole`) for every adjust value of every preset MUST come from a team-authored table covering the inventoried `ShapeAdjustmentType` vocabulary. | P2 | M2 | U |
| FR-SHP-087 | An unknown `prst` token MUST be preserved (`PresetShape.Unknown` with `RawToken`), reported `PS0906`, and evaluated as `rect`. | P0 | M1 | R |
| FR-SHP-088 | Changing a shape's preset MUST keep frame, formatting and text, reset adjust values to the new preset's defaults unless the caller supplies values, and keep connector attachments whose site index still exists. | P0 | M1 | U |
| FR-SHP-089 | `ToCustomGeometry` MUST convert a preset at a given size into custom geometry with literal coordinates that evaluates to the same paths within 1 EMU, including connection sites and text rectangle. | P1 | M2 | U |
| FR-SHP-090 | Enhancement: the engine MUST expose team-authored preset metadata for agents: display name, category (lines, rectangles, basic shapes, block arrows, equation shapes, flowchart, stars and banners, callouts, action buttons, connectors) and search keywords. | P1 | M1 | U |
| FR-SHP-091 | The Ecma International copyright notice for the generated preset tables MUST ship in the package's third-party notices, as redistribution under the MIT license requires ([ADR-0009](adr/0009-mit-license.md)). | P0 | M1 | M |

### 4.7 Guide formulas

| ID | Requirement | Pri | MS | Verify |
|---|---|---|---|---|
| FR-SHP-100 | The formula parser MUST accept `ST_GeomGuideFormula` text: an operator token followed by one to three operands separated by one or more spaces, each operand a signed integer literal or a guide name. | P0 | M1 | U |
| FR-SHP-101 | The parser MUST reject unknown operators, wrong operand counts and empty names with `FormatException` (API) or `PS0907` (read), naming the guide and the token position. | P0 | M1 | U |
| FR-SHP-102 | `*/ x y z` MUST evaluate to x·y/z, and to 0 when z is 0. | P0 | M1 | U |
| FR-SHP-103 | `+- x y z` MUST evaluate to x + y − z. | P0 | M1 | U |
| FR-SHP-104 | `+/ x y z` MUST evaluate to (x + y)/z, and to 0 when z is 0. | P0 | M1 | U |
| FR-SHP-105 | `?: x y z` MUST evaluate to y when x > 0 and to z otherwise. | P0 | M1 | U |
| FR-SHP-106 | `abs x` MUST evaluate to the absolute value of x. | P0 | M1 | U |
| FR-SHP-107 | `at2 x y` MUST evaluate to atan2(y, x) in 60,000ths of a degree, and to 0 when both operands are 0. | P0 | M1 | U |
| FR-SHP-108 | `cat2 x y z` MUST evaluate to x·cos(atan2(z, y)). | P0 | M1 | U |
| FR-SHP-109 | `cos x y` MUST evaluate to x·cos(y), with y in 60,000ths of a degree. | P0 | M1 | U |
| FR-SHP-110 | `max x y` and `min x y` MUST evaluate to the larger and the smaller operand. | P0 | M1 | U |
| FR-SHP-111 | `mod x y z` MUST evaluate to √(x² + y² + z²). | P0 | M1 | U |
| FR-SHP-112 | `pin x y z` MUST evaluate to x when y < x, else to z when y > z, else to y. | P0 | M1 | U |
| FR-SHP-113 | `sat2 x y z` MUST evaluate to x·sin(atan2(z, y)). | P0 | M1 | U |
| FR-SHP-114 | `sin x y` MUST evaluate to x·sin(y), with y in 60,000ths of a degree. | P0 | M1 | U |
| FR-SHP-115 | `sqrt x` MUST evaluate to √x, and to 0 when x is negative. | P0 | M1 | U |
| FR-SHP-116 | `tan x y` MUST evaluate to x·tan(y), with y in 60,000ths of a degree; non-finite results MUST become 0. | P0 | M1 | U |
| FR-SHP-117 | `val x` MUST evaluate to x. | P0 | M1 | U |
| FR-SHP-118 | Evaluation MUST use IEEE double precision without intermediate rounding, in definition order (adjust values, then guides), each guide seeing only built-ins, adjust values and earlier guides. | P0 | M1 | U |
| FR-SHP-119 | Every built-in guide of section 6.6 MUST be available to formulas, path values, handle limits, site values and text-rectangle values. | P0 | M1 | U |
| FR-SHP-120 | In custom geometry, a guide that references itself or a later guide MUST be reported `PS0907` and evaluate to 0 while the rest of the geometry stays usable. | P0 | M1 | U |
| FR-SHP-121 | A custom guide MAY reuse a built-in name; the definition MUST shadow the built-in for later formulas. | P2 | M1 | U |
| FR-SHP-122 | Unchanged formula text MUST be preserved verbatim; edited guides MUST be written in canonical single-space form. | P1 | M1 | R |

### 4.8 Paths, handles, connection sites and text rectangle

| ID | Requirement | Pri | MS | Verify |
|---|---|---|---|---|
| FR-SHP-130 | Each path MUST evaluate in its own coordinate space: when `w` (or `h`) is greater than 0, every x (or y) value of the evaluated path MUST be scaled by shape width ÷ `w` (or shape height ÷ `h`), arcs after their conversion to curves with the unscaled radii and angles, as PowerPoint 16.0 build 20625 does; otherwise values are shape-local EMU. | P0 | M1 | U |
| FR-SHP-131 | `moveTo`, `lnTo`, `quadBezTo`, `cubicBezTo` and `close` MUST produce the corresponding segments; a path whose first drawing command is not `moveTo` MUST start at (0, 0). | P0 | M1 | U |
| FR-SHP-132 | `arcTo` MUST use geometric (not parametric) start and swing angles as specified in section 6.7 and emit cubic Béziers of at most 90° each. | P0 | M1 | U |
| FR-SHP-133 | A swing angle whose magnitude is at least 21,600,000 MUST produce full turns plus the remainder; a zero radius MUST produce a line to the computed end point. | P0 | M1 | U |
| FR-SHP-134 | Path attributes `fill`, `stroke` and `extrusionOk` MUST be exposed on `EvaluatedPath` with defaults `norm`, true and true. | P0 | M1 | U |
| FR-SHP-135 | Connection sites MUST evaluate to shape-local points with outward directions, in `cxnLst` order (site index = position in the list). | P0 | M1 | U |
| FR-SHP-136 | The text rectangle MUST evaluate from `a:rect`, default to the full shape rectangle when absent, and be normalized so left ≤ right and top ≤ bottom. | P0 | M1 | U |
| FR-SHP-137 | Handles MUST evaluate to shape-local positions with their bound guide names and evaluated limits. | P1 | M1 | U |
| FR-SHP-138 | Enhancement: `PresetGeometry.WithHandlePosition(handleIndex, localPoint, size)` MUST compute the adjust values that bring the handle nearest the point by bisection within the handle limits, so agents can "drag" handles numerically. | P2 | M6 | U |
| FR-SHP-139 | A path whose evaluation yields non-finite coordinates MUST be dropped and reported `PS0910` once per shape. | P0 | M1 | U |
| FR-SHP-140 | `EvaluatedGeometry.PathBounds` MUST be the tight bounds of all segments, including Bézier extrema. | P1 | M1 | U |

### 4.9 Preset text warps

| ID | Requirement | Pri | MS | Verify |
|---|---|---|---|---|
| FR-SHP-150 | The engine MUST evaluate all 41 presets of ECMA-376 `presetTextWarpDefinitions.xml`, compiled by the generator of FR-SHP-081. | P0 | M2 | U |
| FR-SHP-151 | `EvaluateWarp` MUST return the warp's envelope paths (upper and lower for two-path warps, a single path for one-path warps) in the text box's local space for the given adjust values. | P0 | M2 | U |
| FR-SHP-152 | Text-warp adjust values MUST follow FR-SHP-083 and FR-SHP-084. | P0 | M2 | U |
| FR-SHP-153 | `PresetTextWarp` MUST have one member per `ST_TextShapeType` token plus `Unknown`; unknown tokens MUST be preserved and treated as `textNoShape`. | P0 | M1 | R |
| FR-SHP-154 | Attaching warps to text bodies (`a:bodyPr/a:prstTxWarp`) MUST use these types in the model of [11](11-text-model.md); mapping glyphs onto the envelope is specified by [24](24-scene-construction.md). | P0 | M2 | A |

### 4.10 Custom geometry

| ID | Requirement | Pri | MS | Verify |
|---|---|---|---|---|
| FR-SHP-160 | `CustomGeometry` MUST represent every child of `a:custGeom` (adjust values, guides, handles, connection sites, text rectangle, paths and commands) and round-trip them. | P0 | M1 | R |
| FR-SHP-161 | Custom geometry MUST evaluate with the same engine as presets (FR-SHP-100..140). | P0 | M1 | U |
| FR-SHP-162 | `CustomGeometryBuilder.Build` MUST reject commands without required points, negative path extents and non-finite values, naming the path and command index. | P0 | M1 | U |
| FR-SHP-163 | Builder output MUST use literal EMU coordinates; a path built with an explicit width and height MUST set `w` and `h` so it scales with the shape. | P0 | M1 | U |
| FR-SHP-164 | Editing MUST support inserting, replacing and removing commands and paths by index through `With…` methods that return new geometry. | P1 | M1 | U |
| FR-SHP-165 | Enhancement: `FromSvgPathData` MUST import SVG 1.1 path data (all commands, absolute and relative, implicit repetition, elliptical arcs converted per SVG Appendix F.6) into custom geometry scaled from a caller-given viewBox to the shape size. | P1 | M2 | U |
| FR-SHP-166 | Enhancement: `ToSvgPathData` MUST export evaluated geometry as SVG path data with caller-chosen unit and precision. | P2 | M2 | U |
| FR-SHP-167 | Custom geometry without connection sites MUST behave as having none; the builder MUST offer `AddConnectionSite`. | P1 | M1 | U |
| FR-SHP-168 | Enhancement: `PathGeometryConverter.FromPath(Path)` of the rendering package (the core does not know display lists) MUST convert a display-list path ([03](03-display-list.md) §4.2) into custom geometry, so outlines from imports and boolean operations become editable shapes. | P2 | M6 | U |

### 4.11 Connectors

| ID | Requirement | Pri | MS | Verify |
|---|---|---|---|---|
| FR-SHP-180 | `Connector.Start` and `End` MUST map to `a:stCxn` and `a:endCxn` (`id`, `idx`). | P0 | M1 | R |
| FR-SHP-181 | Resolving a connection end MUST yield the slide-space point and outward direction of the referenced site, from the target's evaluated geometry and local-to-slide transform. | P0 | M1 | U |
| FR-SHP-182 | An end that references a missing shape or a site index outside the target's sites MUST be kept as read, reported `PS0908`, and treated as unattached. | P0 | M1 | U |
| FR-SHP-183 | `AddConnector` MUST create a `p:cxnSp` whose geometry passes through the resolved end points, choosing `straightConnector1`, `bentConnector2`–`5` or `curvedConnector2`–`5` by routing kind as specified in section 6.9. | P0 | M1 | U |
| FR-SHP-184 | Moving, resizing, rotating or flipping a connected shape through the API MUST update attached connectors by default (`ConnectorUpdate.FollowEndpoints`): same sites and preset family, recomputed frame, flips and adjust values. | P0 | M1 | U |
| FR-SHP-185 | `Reroute` MUST choose new connection sites by the PowerPoint-compatible rule of section 6.9 and rebuild the geometry. | P0 | M1 | U |
| FR-SHP-186 | Removing a shape MUST detach every connector end that references it and keep the connector's current geometry, as PowerPoint does. | P0 | M1 | U |
| FR-SHP-187 | Bent-connector frames MUST use rotation 0 for horizontal-first routes and 5,400,000 for vertical-first routes, with flips and adjust values from section 6.9, and a minimum extent of 12,700 EMU on any axis whose span is smaller. | P0 | M1 | U |
| FR-SHP-188 | Connectors MUST be able to attach to the sites of any shape that has sites, including shapes inside groups; groups themselves have no sites. | P1 | M1 | U |
| FR-SHP-189 | Enhancement: `ConnectorRouting.Smart` MUST route orthogonal connectors around other shapes on the slide (section 6.10), emitting a bent-connector preset when the route fits one and custom geometry otherwise, keeping `stCxn` and `endCxn`. | P2 | M6 | V |
| FR-SHP-190 | Enhancement: smart routing MUST be deterministic and MUST fall back to PowerPoint-compatible routing when no obstacle-free route exists, reporting the fallback in the result. | P2 | M6 | U |
| FR-SHP-191 | Curved connectors MUST map routes to `curvedConnector2`–`5` with the frame and adjust computation of their bent counterparts. | P1 | M2 | U |
| FR-SHP-192 | Connectors MUST NOT carry text; a `p:txBody` found inside `p:cxnSp` MUST be preserved as unknown content. | P1 | M1 | R |

### 4.12 Groups

| ID | Requirement | Pri | MS | Verify |
|---|---|---|---|---|
| FR-SHP-200 | `ShapeTree.Group` MUST create a group from two or more shapes with the same parent, placed at the z position of the frontmost member, with children in their original relative order. | P0 | M1 | U |
| FR-SHP-201 | A new group's frame MUST be the union of the members' rotated-frame bounds in the parent space, with child offset and extent equal to that frame. | P0 | M1 | U |
| FR-SHP-202 | Grouping MUST reject placeholders, shapes with different parents and shapes from different trees. | P0 | M1 | U |
| FR-SHP-203 | `Ungroup` MUST replace the group by its children at its z position and compute each child's frame, rotation and flips by section 6.11 so the rendering is unchanged. | P0 | M1 | V |
| FR-SHP-204 | Ungrouping MUST materialize the group's effective fill into children that use `grpFill`, and drop group-level effects, 3D, hyperlinks and animations targeting the group, listing each drop in the result. | P1 | M1 | U |
| FR-SHP-205 | `RecalculateBounds` MUST set the group frame to the union of the children's rotated bounds and reset child offset and extent to match, without moving any child on the slide. | P1 | M1 | U |
| FR-SHP-206 | Nested groups MUST be supported up to the depth limit of section 8; deeper levels MUST be preserved but not rendered. | P0 | M1 | U |
| FR-SHP-207 | Removing the last child of a group through the API MUST remove the group too. | P1 | M1 | U |
| FR-SHP-208 | Grouping and ungrouping MUST keep all child IDs; the new group gets a new ID. | P0 | M1 | U |

### 4.13 Z-order

| ID | Requirement | Pri | MS | Verify |
|---|---|---|---|---|
| FR-SHP-220 | `BringToFront` and `SendToBack` MUST move a shape to the end or the start of its parent collection. | P0 | M1 | U |
| FR-SHP-221 | `BringForward` and `SendBackward` with `ZOrderStep.NextOverlapping` MUST move the shape past the nearest sibling in that direction whose rotated bounds intersect it, or by one position when none intersects. | P0 | M1 | U |
| FR-SHP-222 | `ZOrderStep.OnePosition` MUST move the shape by exactly one index. | P0 | M1 | U |
| FR-SHP-223 | Moving several shapes forward, backward, to the front or to the back MUST keep their relative order. | P1 | M1 | U |
| FR-SHP-224 | Z-order changes MUST NOT change shape IDs or animation targets. | P0 | M1 | U |

### 4.14 Alignment and distribution

| ID | Requirement | Pri | MS | Verify |
|---|---|---|---|---|
| FR-SHP-230 | `Align` MUST implement left, center, right, top, middle and bottom alignment of one or more shapes by translation only. | P0 | M1 | U |
| FR-SHP-231 | Alignment MUST support the references `Selection` (union of the targets' bounds) and `Slide`, and, as an Enhancement, `KeyShape` (a chosen target stays fixed). | P0 | M1 | U |
| FR-SHP-232 | Alignment and distribution MUST measure `BoundsKind.RotatedFrame` by default and accept `Frame` and `Visual`. | P0 | M1 | U |
| FR-SHP-233 | `Distribute` with the selection reference MUST space three or more shapes so the gaps between consecutive bounds are equal, keeping the first and last fixed and ordering by leading edge, then z-order. | P0 | M1 | U |
| FR-SHP-234 | `Distribute` with the slide reference MUST put the first shape at the slide's leading edge and the last at its trailing edge with equal gaps, and centre a single shape. | P0 | M1 | U |
| FR-SHP-235 | Enhancement: `DistributeOptions.Spacing` MUST place shapes with a fixed gap, starting at the first shape (selection) or centred on the slide (slide). | P1 | M1 | U |
| FR-SHP-236 | Targets inside one group MUST be aligned in that group's child space; targets with different parents MUST be rejected. | P1 | M1 | U |
| FR-SHP-237 | Enhancement: a smart-guide engine MUST snap a moved or resized shape's edges and centre to other shapes' edges and centres, slide edges and centre, and equal-spacing positions within a tolerance (default 4 pt), reporting the guides used. | P1 | M2 | U |
| FR-SHP-238 | Enhancement: smart guides MUST serve the `snap` parameter of `addShape`, `setBounds` and `alignShapes`, and the near-alignment lint PSL3825 ([38](38-ai-agent-interface.md) §7), through one engine. | P1 | M2 | U |

### 4.15 Editing

| ID | Requirement | Pri | MS | Verify |
|---|---|---|---|---|
| FR-SHP-250 | `AddAutoShape` MUST create a `p:sp` with the given preset and bounds, a new ID, a default name and the default style of section 6.16. | P0 | M1 | U |
| FR-SHP-251 | `AddTextBox` MUST create a `p:sp` with `txBox="1"`, `rect` geometry, no fill, no line and the text-box defaults of section 6.16. | P0 | M1 | U |
| FR-SHP-252 | `AddLine` MUST create a `p:cxnSp` with the `line` preset (or `straightConnector1` when an end is attached) whose frame and flips map its start and end to the given points. | P0 | M1 | U |
| FR-SHP-253 | `InsertClone` MUST deep-copy a shape and its descendants within one presentation, allocate new IDs, keep names, remap relationship targets, deduplicate images by hash, and detach connector ends that reference shapes outside the copied set. | P0 | M1 | U |
| FR-SHP-254 | Cloning across presentations MUST use the importer of [01](01-architecture.md) §6.1 with the same rules plus theme, layout and resource remapping. | P0 | M1 | U |
| FR-SHP-255 | Removing a shape MUST remove its preserved payloads, detach connectors (FR-SHP-186) and notify [20](20-animation-transitions.md) so animations that target it are removed. | P0 | M1 | U |
| FR-SHP-256 | Every mutating member MUST increment the presentation version exactly once and invalidate effective-value caches (FR-ARC-031). | P0 | M1 | U |
| FR-SHP-257 | Shapes added to layouts and masters MUST NOT become placeholders unless created through the placeholder API of [07](07-document-model.md). | P0 | M1 | U |
| FR-SHP-258 | `AddAutoShape` and `AddTextBox` MAY take initial text, which MUST be applied through the text model of [11](11-text-model.md). | P1 | M1 | U |
| FR-SHP-259 | Enhancement: `Shape.MoveTo(ShapeCollection target, int index)` MUST move a shape between groups or to the tree root while keeping its slide-space position, rotation and flips. | P1 | M1 | U |

### 4.16 Identity and duplicate IDs

| ID | Requirement | Pri | MS | Verify |
|---|---|---|---|---|
| FR-SHP-270 | The reader MUST detect duplicate `cNvPr@id` values within one shape tree (root, groups, frames, content parts and the selected branches of `mc:AlternateContent`) and repair them by section 6.14, reporting `PS0902` per renumbered shape with old and new ID (FR-AIX-003). | P0 | M1 | R |
| FR-SHP-271 | Repair MUST keep the first occurrence in document order and renumber later ones to the lowest unused IDs above the tree's maximum ID. | P0 | M1 | U |
| FR-SHP-272 | Connector ends, animation targets and other references to a duplicated ID MUST keep pointing at the first occurrence. | P0 | M1 | U |
| FR-SHP-273 | The writer MUST never emit duplicate IDs within a shape tree. | P0 | M1 | R |
| FR-SHP-274 | New IDs MUST come from the per-tree allocator (IR-ARC-011), increasing from above the tree's maximum ID and never exceeding 2,147,483,647. | P0 | M1 | U |
| FR-SHP-275 | ID 0 read from a file MUST be preserved unless duplicated; PowerSharp MUST never allocate 0. | P1 | M1 | U |

## 5. Serialization mapping

PPTX mapping only. PPT ([MS-PPT] `OfficeArtSpContainer`, [MS-ODRAW] shape types and geometry properties) and ODP (`draw:custom-shape`, `draw:enhanced-geometry`) mappings are specified by [22](22-ppt-binary-io.md) and [23](23-odp-io.md); the model above is the target of both. Writers emit children in schema order, omit attributes equal to their schema default unless they were present on read, and re-emit preserved payloads at their anchors (FR-ARC-020).

### 5.1 Shape tree elements

| ID | Requirement | Pri | MS | Verify |
|---|---|---|---|---|
| SR-SHP-001 | `p:spTree` (`CT_GroupShape`) MUST map to `ShapeTree`: `p:nvGrpSpPr` and `p:grpSpPr` of the root to `RootProperties`, the shape choices in document order to `Shapes`, and `p:extLst` to preserved content. | P0 | M1 | R |
| SR-SHP-002 | Shape choices MUST map as: `p:sp` → `AutoShape`; `p:grpSp` → `GroupShape`; `p:graphicFrame` → the `GraphicFrame` subclass chosen by `a:graphic/a:graphicData@uri` (section 3.3); `p:cxnSp` → `Connector`; `p:pic` → `PictureFrame` or a media frame ([14](14-pictures-imaging.md), [15](15-media-ole-ink-zoom.md)); `p:contentPart` → `ContentPart`; `mc:AlternateContent` → section 5.6; any other element → `UnknownShape`. | P0 | M1 | R |
| SR-SHP-003 | `p:sp` MUST map attribute `useBgFill` (default false) to `UseBackgroundFill` and children `p:nvSpPr`, `p:spPr`, `p:style` ([08](08-themes-styles.md)), `p:txBody` ([11](11-text-model.md)) and `p:extLst` in that order. | P0 | M1 | R |
| SR-SHP-004 | `p:grpSp` MUST map `p:nvGrpSpPr`, `p:grpSpPr` (transform here; fill, effects and 3D in [10](10-fill-line-effects-3d.md)), the child shapes and `p:extLst`. | P0 | M1 | R |
| SR-SHP-005 | `p:cxnSp` MUST map `p:nvCxnSpPr` (`p:cNvPr`, `p:cNvCxnSpPr` with `a:cxnSpLocks`, `a:stCxn@id/@idx`, `a:endCxn@id/@idx`, then `p:nvPr`), `p:spPr`, `p:style` and `p:extLst`. | P0 | M1 | R |
| SR-SHP-006 | `p:graphicFrame` MUST map attribute `bwMode`, `p:nvGraphicFramePr` (`p:cNvPr`, `p:cNvGraphicFramePr` with `a:graphicFrameLocks`, `p:nvPr`), `p:xfrm` (`CT_Transform2D`), `a:graphic/a:graphicData` (delegated by URI) and `p:extLst`. | P0 | M1 | R |
| SR-SHP-007 | `p:contentPart` (ECMA-376: attribute `r:id`) and its Office form `p14:contentPart` ([MS-PPTX]: `p14:nvContentPartPr` with `p14:cNvPr`, `p14:cNvContentPartPr` holding `a14:cpLocks`, `p14:nvPr`; `p14:xfrm`; `p14:extLst`; attributes `r:id`, `bwMode`) MUST map to `ContentPart` with the target relationship preserved. | P0 | M4 | R |
| SR-SHP-008 | The writer MUST emit shape choices in model z-order and each shape's children in schema order. | P0 | M1 | C |
| SR-SHP-009 | `p:graphicFrame` with an unrecognized URI MUST be re-emitted with its `a:graphicData` payload byte-identical (namespace declarations included). | P0 | M1 | R |

### 5.2 Non-visual properties

| ID | Requirement | Pri | MS | Verify |
|---|---|---|---|---|
| SR-SHP-020 | `p:cNvPr` MUST map attributes `id` (required, `ST_DrawingElementId`) → `Id`, `name` (required) → `Name`, `descr` (optional) → `AltText`, `hidden` (default false) → `IsHidden`, `title` (optional) → `AltTextTitle`, and children `a:hlinkClick` → `ClickAction`, `a:hlinkHover` → `HoverAction` ([07](07-document-model.md)), `a:extLst`. | P0 | M1 | R |
| SR-SHP-021 | `a16:creationId@id` inside the `cNvPr` extension with URI `{FF2B5EF4-FFF2-40B4-BE49-F238E27FC236}` ([MS-ODRAWXML]) MUST map to `CreationId`; the writer MUST emit it for shapes that have one. | P1 | M1 | R |
| SR-SHP-022 | `adec:decorative@val` inside the `cNvPr` extension with URI `{C183D7F6-B498-43B3-948B-1728B52AA6E4}` (namespace `http://schemas.microsoft.com/office/drawing/2017/decorative`) MUST map to `IsDecorative`; the writer MUST emit `val="1"` when true and re-emit an explicit `val="0"` read from the file. | P0 | M1 | R |
| SR-SHP-023 | Other `cNvPr` extensions (for example `a16:predDERef`) MUST be preserved in order at the extension-list anchor. | P0 | M1 | R |
| SR-SHP-024 | `p:cNvSpPr@txBox` (default false) MUST map to `IsTextBox`; its child `a:spLocks` to `Locks`; its `a:extLst` to preserved content. | P0 | M1 | R |
| SR-SHP-025 | `p:nvPr` MUST map attributes `isPhoto` (default false) and `userDrawn` (default false), and delegate `p:ph` to [07](07-document-model.md), media children (`a:audioCd`, `a:wavAudioFile`, `a:audioFile`, `a:videoFile`, `a:quickTimeFile`) and media extensions to [15](15-media-ole-ink-zoom.md), and `p:custDataLst` to [07](07-document-model.md); other `p:extLst` entries MUST be preserved. | P0 | M1 | R |
| SR-SHP-026 | `p:cNvGrpSpPr`, `p:cNvGraphicFramePr`, `p:cNvPicPr` ([14](14-pictures-imaging.md)) and `p14:cNvContentPartPr` MUST map their lock child to `Locks` and preserve their `a:extLst`. | P0 | M1 | R |
| SR-SHP-027 | `bwMode` on `p:spPr`, `p:grpSpPr`, `p:graphicFrame` and content parts MUST map to `BlackWhiteMode` using the `ST_BlackWhiteMode` tokens `clr`, `auto`, `gray`, `ltGray`, `invGray`, `grayWhite`, `blackGray`, `blackWhite`, `black`, `white`, `hidden`; how each mode renders is SR-SCN-001 in [24](24-scene-construction.md). | P1 | M1 | R |
| SR-SHP-028 | The writer MUST always emit `cNvPr@name` (empty string allowed), as PowerPoint requires it ([MS-OI29500] notes on element `p:cNvPr`). | P0 | M1 | C |

### 5.3 Locks

All lock attributes are `xsd:boolean` with default false.

| ID | Requirement | Pri | MS | Verify |
|---|---|---|---|---|
| SR-SHP-030 | `a:spLocks` MUST map `noGrp` → Grouping, `noSelect` → Select, `noRot` → Rotate, `noChangeAspect` → AspectRatio, `noMove` → Move, `noResize` → Resize, `noEditPoints` → EditPoints, `noAdjustHandles` → AdjustHandles, `noChangeArrowheads` → ChangeArrowheads, `noChangeShapeType` → ChangeShapeType, `noTextEdit` → EditText. | P0 | M1 | R |
| SR-SHP-031 | `a:grpSpLocks` MUST map `noGrp`, `noUngrp` → Ungrouping, `noSelect`, `noRot`, `noChangeAspect`, `noMove`, `noResize`. | P0 | M1 | R |
| SR-SHP-032 | `a:graphicFrameLocks` MUST map `noGrp`, `noDrilldown` → Drilldown, `noSelect`, `noChangeAspect`, `noMove`, `noResize`. | P0 | M1 | R |
| SR-SHP-033 | `a:cxnSpLocks` MUST map `noGrp`, `noSelect`, `noRot`, `noChangeAspect`, `noMove`, `noResize`, `noEditPoints`, `noAdjustHandles`, `noChangeArrowheads`, `noChangeShapeType`. | P0 | M1 | R |
| SR-SHP-034 | `a:picLocks` MUST map the `a:cxnSpLocks` set plus `noCrop` → Crop ([14](14-pictures-imaging.md) owns the picture semantics). | P0 | M1 | R |
| SR-SHP-035 | `a14:cpLocks` MUST map the `a:cxnSpLocks` set. | P1 | M4 | R |
| SR-SHP-036 | The writer MUST emit a lock element only when a flag is set or the element was present on read (FR-SHP-044), and MUST preserve its `a:extLst`. | P0 | M1 | R |

### 5.4 Transforms

| ID | Requirement | Pri | MS | Verify |
|---|---|---|---|---|
| SR-SHP-040 | `a:xfrm` (`CT_Transform2D`, in `p:spPr`) and `p:xfrm` (in `p:graphicFrame`) MUST map attributes `rot` (`ST_Angle`, default 0), `flipH` and `flipV` (default false), and children `a:off` (`x`, `y`: `ST_Coordinate`) and `a:ext` (`cx`, `cy`: `ST_PositiveCoordinate`) to `DeclaredTransform`. | P0 | M1 | R |
| SR-SHP-041 | `a:xfrm` in `p:grpSpPr` (`CT_GroupTransform2D`) MUST additionally map `a:chOff` (`x`, `y`) and `a:chExt` (`cx`, `cy`) to `DeclaredGroupTransform`. | P0 | M1 | R |
| SR-SHP-042 | An absent `a:xfrm` MUST map to `Transform = null`; for non-placeholders the effective frame is zero-sized at (0, 0) and `PS0903` is reported. | P0 | M1 | U |
| SR-SHP-043 | An `a:xfrm` with only `a:off` or only `a:ext` MUST keep the declared component and report `PS0903`; the missing one resolves by FR-SHP-051. | P0 | M1 | R |
| SR-SHP-044 | `rot` values outside [0, 21,600,000) and negative values MUST be preserved as read (FR-SHP-052). | P1 | M1 | R |
| SR-SHP-045 | When a declared transform exists, the writer MUST emit both `a:off` and `a:ext` (and `a:chOff`/`a:chExt` for groups) unless the file declared only one and the shape is unchanged. | P0 | M1 | R |
| SR-SHP-046 | Coordinates outside their simple-type range MUST be clamped on read with `PS0909`; the writer MUST never emit out-of-range values. | P0 | M1 | U |

### 5.5 Geometry

| ID | Requirement | Pri | MS | Verify |
|---|---|---|---|---|
| SR-SHP-050 | `a:prstGeom@prst` (required, `ST_ShapeType`) MUST map to `PresetGeometry.Preset` through the 187-entry token table, and its child `a:avLst/a:gd` (`name`, `fmla`) to `Adjustments` (declared values only). | P0 | M1 | R |
| SR-SHP-051 | Adjust guides in `a:prstGeom` normally use `fmla="val N"`; other formulas MUST be evaluated with built-in guides only and preserved verbatim; the writer MUST write `val N` for values set through the API. | P0 | M1 | R |
| SR-SHP-052 | `a:custGeom` MUST map children `a:avLst`, `a:gdLst`, `a:ahLst`, `a:cxnLst`, `a:rect` (all optional) and `a:pathLst` (required) in that order to `CustomGeometry`. | P0 | M1 | R |
| SR-SHP-053 | `a:gd` MUST map `name` (`ST_GeomGuideName`) and `fmla` (`ST_GeomGuideFormula`) to `GeometryGuide`, keeping the original formula text for verbatim output (FR-SHP-122). | P0 | M1 | R |
| SR-SHP-054 | `a:ahXY` MUST map `gdRefX`, `minX`, `maxX`, `gdRefY`, `minY`, `maxY` (`ST_AdjCoordinate`: literal or guide name) and child `a:pos` (`x`, `y`) to `XYHandle`. | P0 | M1 | R |
| SR-SHP-055 | `a:ahPolar` MUST map `gdRefR`, `minR`, `maxR`, `gdRefAng`, `minAng`, `maxAng` (`ST_AdjAngle` for angles) and child `a:pos` to `PolarHandle`. | P0 | M1 | R |
| SR-SHP-056 | `a:cxn` MUST map `ang` (`ST_AdjAngle`) and child `a:pos` to `ConnectionSite`. | P0 | M1 | R |
| SR-SHP-057 | `a:rect` MUST map `l`, `t`, `r`, `b` (`ST_AdjCoordinate`) to `GeometryTextRect`. | P0 | M1 | R |
| SR-SHP-058 | `a:path` MUST map `w` and `h` (`ST_PositiveCoordinate`, default 0), `fill` (`ST_PathFillMode`: `none`, `norm`, `lighten`, `lightenLess`, `darken`, `darkenLess`; default `norm`), `stroke` (default true) and `extrusionOk` (default true) to `GeometryPath`. | P0 | M1 | R |
| SR-SHP-059 | Path commands MUST map in order: `a:moveTo` (one `a:pt`), `a:lnTo` (one `a:pt`), `a:arcTo` (`wR`, `hR`: `ST_AdjCoordinate`; `stAng`, `swAng`: `ST_AdjAngle`), `a:quadBezTo` (two `a:pt`), `a:cubicBezTo` (three `a:pt`), `a:close`; `a:pt` has `x`, `y` (`ST_AdjCoordinate`). | P0 | M1 | R |
| SR-SHP-060 | For custom geometry created through the API the writer MUST emit the PowerPoint form: empty `a:avLst`, `a:gdLst`, `a:ahLst`, `a:cxnLst` when empty, and `a:rect l="l" t="t" r="r" b="b"` when no text rectangle is set. | P1 | M1 | R |
| SR-SHP-061 | Geometry in `p:spPr` of `p:cxnSp` and `p:pic` MUST use the same mapping; `p:graphicFrame` has no geometry. | P0 | M1 | R |

### 5.6 Markup compatibility and extensions

| ID | Requirement | Pri | MS | Verify |
|---|---|---|---|---|
| SR-SHP-070 | For `mc:AlternateContent` in a shape tree the reader MUST select the first `mc:Choice` whose `Requires` prefixes are all supported (MCE processing of [06](06-packaging.md); supported set listed by each owning chapter, at least `p14`, `p15`, `a14`, `a16`, `adec`, `asvg`, `ask`, `am3d`, `pslz`, `psez`, `psuz`), else the `mc:Fallback`, model the single shape of that branch, and preserve the entire element. | P0 | M1 | R |
| SR-SHP-071 | The writer MUST re-emit an unmodified AlternateContent shape verbatim; for a modified one it MUST regenerate the selected branch from the model, keep the other `mc:Choice` branches, and regenerate `mc:Fallback` when the owning chapter provides a fallback generator, else keep it and report `PS0905` once per save. | P0 | M1 | R |
| SR-SHP-072 | Edits to non-visual properties (`id`, `name`, `descr`, `title`, `hidden`, decorative flag) and to the transform MUST be applied to the same elements in every branch, so all branches stay consistent. | P0 | M1 | R |
| SR-SHP-073 | When only the `mc:Fallback` branch is supported, the fallback shape MUST be modeled and edits limited to those of SR-SHP-072 MUST keep the unsupported `mc:Choice` branches; other edits MUST keep them and report `PS0905`. | P1 | M1 | R |
| SR-SHP-074 | Shape-level `p:extLst` entries MUST be preserved in order; recognized entries are mapped by their owning chapters. | P0 | M1 | R |
| SR-SHP-075 | `mc:Ignorable` prefixes on shape elements MUST be honoured during reading and the original attributes re-emitted ([06](06-packaging.md)). | P0 | M1 | R |

### 5.7 PowerPoint compatibility notes

| ID | Requirement | Pri | MS | Verify |
|---|---|---|---|---|
| SR-SHP-080 | The writer MUST NOT emit `rot`, `flipH` or `flipV` on graphic frames of kinds that do not support rotation (section 6.17) unless they were present on read. A frame that was restored from the private tag of a PPT file counts as read with its rotation. | P1 | M1 | R |
| SR-SHP-081 | The writer MUST allocate shape IDs ≤ 2,147,483,647 even though `ST_DrawingElementId` allows larger values, because PowerPoint treats larger IDs as invalid ([MS-OI29500] notes on attribute `cNvPr@id`; to be confirmed, section 13). | P1 | M1 | R |
| SR-SHP-082 | Files repaired for duplicate IDs (FR-SHP-270) MUST open in PowerPoint without the repair prompt. | P0 | M1 | M |
| SR-SHP-083 | Every `p:sp` written MUST contain `p:spPr` (possibly empty) and every `p:cxnSp`/`p:pic` its `p:spPr`, as the schema requires. | P0 | M1 | C |

## 6. Behaviour and algorithms

### 6.1 Effective frame and geometry

For each component (offset, extent, rotation, flipH, flipV) independently: declared value on the shape; else, for placeholders, the declared value on the matching layout placeholder, then on the matching master placeholder (matching rules: [07](07-document-model.md)); else the default (0 or false). Geometry resolves the same way as one unit, defaulting to `rect`. The result carries its source level for explanation (FR-ARC-030).

### 6.2 Transform composition

Notation: points are row vectors (`p' = p × M`, [03](03-display-list.md) §3). For a frame (x, y, w, h, θ, fh, fv) define F = diag(fh ? −1 : 1, fv ? −1 : 1), R(θ) = [[cos θ, sin θ], [−sin θ, cos θ]] (clockwise in y-down space), and center c = (x + w/2, y + h/2). The rigid placement of a box of size (w, h) is P(frame) = T(−w/2, −h/2) · F · R(θ) · T(c): flip about the center, then rotate about the center, then translate.

Group mapping propagates scale into frames, never into points:

1. Top-level shape S: its local box is (0..w, 0..h) and its local-to-slide matrix is M_S = P(frame_S).
2. Child S of group G, where G's local box is (0..W, 0..H) with local-to-slide matrix M_G and child space (cx₀, cy₀, cW, cH): let sx = W/cW and sy = H/cH (1 when the denominator is 0, `PS0904`). The child's frame in G-local coordinates is L_S = ((x − cx₀)·sx, (y − cy₀)·sy, w·sx, h·sy, θ, fh, fv). S's local box is (0..w·sx, 0..h·sy) and M_S = P(L_S) · M_G. When the child lies on its side the scales change places for its size (measured in PowerPoint 16.0 build 20625): with θ in [45°, 135°) or [225°, 315°) the box is w·sy by h·sx about the same scaled centre; one flip of the child (fh ≠ fv) reverses the direction of θ for this test.
3. A nested group uses its scaled local box (step 2) as W, H for its own children, so scales multiply down the tree while every matrix stays rigid.
4. Geometry evaluates at the local box size from steps 1–3 (RR-SHP-002), so rounded corners, arrowheads and other ss-based guides keep their proportions under group scaling, as in PowerPoint.

Tables, charts, SmartArt frames and legacy diagrams ignore rotation and flips in rendering (section 6.17).

### 6.3 Bounds

- `Frame`: the four corners of the local box mapped by M_S without rotation and flips (equivalently the frame in slide space when no ancestor rotates).
- `RotatedFrame`: axis-aligned bounds of the four corners mapped by M_S.
- `Visual`: `RotatedFrame` of the path bounds (FR-SHP-140) unioned with stroke extents (half the line width times the miter factor), arrowheads and effects as reported by [10](10-fill-line-effects-3d.md), and text overflow when a layout service is present ([12](12-fonts-text-layout.md)).

### 6.4 Geometry evaluation

1. Seed built-ins (section 6.6) from (w, h).
2. Adjust values: for each preset or `avLst` entry in order, take the declared value by name when present, else evaluate the default formula.
3. Guides: evaluate `gdLst` entries in order (FR-SHP-118).
4. Paths: for each path compute its scale (FR-SHP-130), evaluate point and arc values, convert commands to segments (section 6.7 for arcs), keep fill mode and stroke flags.
5. Connection sites, handles and the text rectangle: evaluate their values in shape coordinates (not path coordinates).
6. Validate: drop non-finite paths (FR-SHP-139); compute path bounds.

The result is immutable and cached by callers under the key (geometry instance, w, h); preset geometry with default adjust values shares one cache entry per size.

### 6.5 Formula operators

| Token | Operands | Value | Edge cases |
|---|---|---|---|
| `*/` | x y z | x·y/z | z = 0 → 0 |
| `+-` | x y z | x + y − z | |
| `+/` | x y z | (x + y)/z | z = 0 → 0 |
| `?:` | x y z | x > 0 ? y : z | |
| `abs` | x | \|x\| | |
| `at2` | x y | atan2(y, x) · 60,000 · 180/π | x = y = 0 → 0 |
| `cat2` | x y z | x · cos(atan2(z, y)) | y = z = 0 → x |
| `cos` | x y | x · cos(y · π/(180 · 60,000)) | |
| `max` | x y | max(x, y) | |
| `min` | x y | min(x, y) | |
| `mod` | x y z | √(x² + y² + z²) | |
| `pin` | x y z | y < x ? x : (y > z ? z : y) | |
| `sat2` | x y z | x · sin(atan2(z, y)) | y = z = 0 → 0 |
| `sin` | x y | x · sin(y · π/(180 · 60,000)) | |
| `sqrt` | x | √x | x < 0 → 0 |
| `tan` | x y | x · tan(y · π/(180 · 60,000)) | non-finite → 0 |
| `val` | x | x | |

### 6.6 Built-in guides

| Name | Value | Name | Value |
|---|---|---|---|
| `l`, `t` | 0 | `r` | w |
| `b` | h | `w`, `h` | width, height |
| `hc` | w/2 | `vc` | h/2 |
| `ls` | max(w, h) | `ss` | min(w, h) |
| `wd2`, `wd3`, `wd4`, `wd5`, `wd6`, `wd8`, `wd10`, `wd32` | w/2 … w/32 | `hd2`, `hd3`, `hd4`, `hd5`, `hd6`, `hd8` | h/2 … h/8 |
| `ssd2`, `ssd4`, `ssd6`, `ssd8`, `ssd16`, `ssd32` | ss/2 … ss/32 | `cd2`, `cd4`, `cd8` | 10,800,000; 5,400,000; 2,700,000 |
| `3cd4`, `3cd8`, `5cd8`, `7cd8` | 16,200,000; 8,100,000; 13,500,000; 18,900,000 | | |

The generator verifies this list against every name used in the two definition files (FR-SHP-082); any name missing here fails the build and is added from the standard.

### 6.7 `arcTo` conversion

Given current point P₀, radii wR and hR (in the coordinate space of the path, before it is scaled), start angle θ₁ and swing Δ (radians, from 60,000ths of a degree):

0. The radii, angles and points of steps 1–6 are those of the path coordinate space; the Béziers are scaled to the shape afterwards (FR-SHP-130). Scaling the radii first gives other end points when the two scales differ (`cloud` at 2 : 1).
1. If wR = 0 and hR = 0, do nothing. Otherwise compute the parametric start angle t₁ = atan2(wR·sin θ₁, hR·cos θ₁).
2. Centre C = P₀ − (wR·cos t₁, hR·sin t₁).
3. End geometric angle θ₂ = θ₁ + Δ and t₂′ = atan2(wR·sin θ₂, hR·cos θ₂).
4. Parametric sweep Δt = Δ + wrap(t₂′ − θ₂) − wrap(t₁ − θ₁), where wrap maps into (−π, π]. This keeps the sign and turn count of Δ.
5. If either radius is 0, emit a line to C + (wR·cos(t₁ + Δt), hR·sin(t₁ + Δt)); otherwise emit cubic Béziers over [t₁, t₁ + Δt] in pieces of at most π/2 with control distance (4/3)·tan(φ/4) per piece of sweep φ.
6. The current point becomes the arc's end point.

Geometric angles are what the presets assume: they compute arc start points with `cat2`/`sat2` on the same angles (for example the `arc` preset), so this rule reproduces PowerPoint's outlines.

### 6.8 Handle inversion (Enhancement)

For `WithHandlePosition`: an XY handle with `gdRefX` binds the handle's x position to that adjust value; evaluate the handle position for the limit values minX and maxX, then bisect on the adjust value (at most 40 iterations, stop when the position error is below 1 EMU) assuming monotonicity, falling back to sampling 64 values when the endpoints do not bracket the target. Polar handles bisect on radius and angle separately, the angle first, since at the end of a radius range an ellipse can be flat. The y coordinate is solved independently when `gdRefY` is set. Because one value can move the position of the other, the two are solved again until neither changes (at most 8 times).

### 6.9 Connector geometry and PowerPoint-compatible rerouting

Inputs: start point p₁ and end point p₂ in the connector's parent space, optional outward directions d₁, d₂ (unit vectors from site angles; for free ends the direction toward the other end along its dominant axis), routing kind, stub length s = 228,600 EMU (18 points, measured in PowerPoint 16 with `corpus/shapes/connectors`, TR-SHP-006). s is the distance between a line that passes a shape and the frame of that shape; a line between the two shapes is in the middle of the gap between their frames. The frames are those without the rotation of the shapes, as in PowerPoint, though the sites are the turned ones, so a route can cross a strongly turned shape. A site that points at 45 degrees between two axes counts as the next axis clockwise.

Straight routes use `straightConnector1` (or `line` for free lines): off = (min x, min y), ext = (|Δx|, |Δy|), flipH = Δx < 0, flipV = Δy < 0, rot = 0.

Elbow topologies (first segment along d₁, last segment entering p₂ against d₂):

| Case | Route | Preset |
|---|---|---|
| d₁ ⟂ d₂ and the corner (p₂ on d₁'s axis, p₁ on the other) is ahead of p₁ along d₁ and behind p₂ along d₂ | p₁ → corner → p₂ | `bentConnector2` |
| d₁ = −d₂ and p₂ is ahead of p₁ along d₁ | p₁ → mid-line → p₂ (middle segment in the middle of the gap between the frames) | `bentConnector3`, adj1 = 50,000 when both sites are on the frames |
| d₁ = d₂ | p₁ → line at s beyond the farther point → p₂ | `bentConnector3` (adj1 may exceed 100,000 or be negative) |
| d₁ ⟂ d₂, corner not reachable | p₁ → s ahead → past p₂ by s → p₂ | `bentConnector4` |
| d₁ = −d₂ and p₂ behind p₁ along d₁ | p₁ → s ahead → midway between the shapes → s behind p₂ → p₂ | `bentConnector5` |

Frame and adjust values: let D = p₂ − p₁ and c = (p₁ + p₂)/2. Horizontal-first routes use rot = 0, ext = (max(|Dx|, e), max(|Dy|, e)), fx = sign(Dx), fy = sign(Dy) (sign 0 → +1), flipH = fx < 0, flipV = fy < 0. Vertical-first routes use rot = 5,400,000, ext = (max(|Dy|, e), max(|Dx|, e)), fx = sign(Dy), fy = −sign(Dx). In both cases off = c − ext/2 and e = 12,700 EMU (FR-SHP-187). A slide point q maps to local coordinates by u = (q − c) × R(−θ) × F + ext/2; the preset coordinates of the interior bend points then give adj1 = 100,000·x₁/ext.cx, adj2 = 100,000·y₂/ext.cy, adj3 = 100,000·x₃/ext.cx for the presets' paths (0,0)→(x₁,0)→(x₁,h)→(w,h) (`bentConnector3`), (0,0)→(x₁,0)→(x₁,y₂)→(w,y₂)→(w,h) (`bentConnector4`) and (0,0)→(x₁,0)→(x₁,y₂)→(x₃,y₂)→(x₃,h)→(w,h) (`bentConnector5`). Curved connectors use the same frame and adjust values with `curvedConnectorN`.

Rerouting: of all site pairs (i, j) of the start and end shapes pick the one with the least Euclidean distance, for straight, bent and curved connectors alike, breaking ties (less than 1 EMU) by lower i, then lower j; the length of the route plays no part, as measured in PowerPoint 16. A free end keeps its point; PowerPoint refuses to reroute such a connector. The target is agreement with PowerPoint's site choice on at least 90% of the reroute corpus (TR-SHP-006).

### 6.10 Smart routing (Enhancement)

1. Obstacles: rotated-frame bounds of visible shapes in the same tree (all depths), excluding the connector, other connectors and the corridor of length s in front of each connected site, inflated by the padding (default 6 pt).
2. Ports: q₁ = p₁ + d₁·padding, q₂ = p₂ + d₂·padding.
3. Graph: orthogonal visibility graph on the x and y coordinates of obstacle edges, ports and slide edges; nodes outside obstacles, edges along free segments.
4. Search: A* with cost = Manhattan length + bend penalty (default 24 pt) per direction change, heuristic = Manhattan distance, ties broken by (cost, bends, x, y).
5. Simplify collinear segments and prepend p₁, append p₂.
6. Emit: a route of 1–4 bends that alternates axes starting along d₁ becomes `bentConnector2`–`5` (section 6.9); any other route becomes one open custom-geometry path (fill none, stroke on) in a rot-0 frame covering the route.
7. Fallback: no route within the node limit (section 8) → section 6.9 routing and a `routingFallback` warning.

### 6.11 Group and ungroup

Group: U = union of the members' `RotatedFrame` bounds in the parent space; group frame = U, child offset = U.min, child extent = U.size, rotation 0, no flips; members keep their frames (identity mapping).

Ungroup child S of group G, where G's declared frame (X, Y, W, H, Θ, F_G) lives in the space of G's parent: compute L_S as in section 6.2 step 2, its centre c_L in G-local coordinates, then

- new centre c′ = (c_L − (W/2, H/2)) × F_G × R(Θ) + (X + W/2, Y + H/2);
- new extent = (L_S.w, L_S.h); new offset = c′ − extent/2;
- new flips = (fh_S ⊕ fh_G, fv_S ⊕ fv_G);
- new rotation = Θ + θ_S when G has zero or two flips, Θ − θ_S when it has exactly one (because R(θ)·F = F·R(−θ) for a single-axis flip), normalized.

A child group keeps its child space; its children therefore keep their rendering. `RecalculateBounds` computes the union of the children's rotated bounds in child space, sets child offset and extent to it, and sets the group frame to the matching scaled box placed so that its centre maps to the same slide point; rotation and flips stay.

### 6.12 Z-order

`NextOverlapping` forward: scan siblings above the shape in index order; the first whose rotated bounds intersect the shape's rotated bounds is the target; move the shape to directly above it (index of target, after removal). If none intersects, move up one index. Backward mirrors this. Multiple shapes are processed front-most first (forward) or back-most first (backward) to keep relative order.

### 6.13 Alignment, distribution and smart guides

Alignment computes the reference rectangle (selection union, slide rectangle mapped into the parent space, or key shape), then for each target the translation that aligns the chosen edge or centre of its measured bounds; rotation and size do not change. Distribution sorts targets by leading edge (ties by z-order), keeps the outer targets (selection) or places them at the slide edges (slide), and assigns positions so that gaps equal (span − Σ sizes)/(n − 1); negative gaps are allowed and distribute overlap evenly.

Smart guides (Enhancement): candidate lines are the left, centre and right x-coordinates and top, middle and bottom y-coordinates of every other visible shape with the same parent, the slide's edges and centre, and equal-gap positions between the nearest neighbours in the same row or column. For a move, the shape's three x-lines and three y-lines snap independently to the nearest candidate within the tolerance; for a resize only the moving edges snap. The result lists each guide (kind, coordinate, partner refs). A `snap` object asks to snap unless its `enabled` is false. `addShape` snaps the position of auto shapes and text boxes and not their size; `setBounds` does not snap a resize of a turned shape or of one that keeps its aspect ratio; `alignShapes` snaps the line the shapes share and does not snap with a key shape.

### 6.14 Duplicate ID repair

1. Walk the tree in document order. For a shape in `mc:AlternateContent`, use the selected branch's ID and record the other branches' IDs as aliases.
2. max = largest ID seen anywhere in the tree, aliases included.
3. For each shape whose ID is already in the seen set: assign max + 1 (then increment max), rewrite the ID in every branch of its AlternateContent payload, and report `PS0902` (part, old ID, new ID, name). Otherwise add its ID to the seen set.
4. References (connector ends, animation targets, comments anchored to shapes) are not rewritten, so they keep pointing at the first occurrence (FR-SHP-272).

### 6.15 Cloning

Clone order: deep-copy the shape node and descendants; allocate IDs in depth-first order; copy preserved payloads with relationship remapping ([01](01-architecture.md) §6.4); register image and media references with the target presentation's blob store (deduplicated by content hash); rewrite connector ends whose targets were copied to the copies' IDs and detach the others; assign new creation IDs (FR-SHP-024). Animations and comments are not copied with shapes.

### 6.16 Default names and object defaults

- Name: `"<display name> <n>"` with n = new ID − 1 (PowerPoint's convention), where the display name is the team-authored English name of the preset or kind (`TextBox`, `Straight Connector`, `Connector: Elbow`, `Connector: Curved`, `Group`); `ShapeNamingOptions` can supply other names.
- Formatting defaults: the theme's object defaults (`a:objectDefaults/a:spDef`, `a:lnDef`, `a:txDef`, [08](08-themes-styles.md)) when present, applied without their transform and geometry; otherwise team-authored built-in defaults recorded from current PowerPoint output: auto shapes get a `p:style` with `lnRef` index 2, `fillRef` index 1, `effectRef` index 0 and `fontRef` minor, centre-anchored body and centred paragraphs; text boxes get no fill, no line, square wrap and shape autofit; lines and connectors get a `p:style` with `lnRef` index 1 and no fill.

### 6.17 Rotation support by kind

| Kind | Rotation and flips rendered |
|---|---|
| Auto shape, text box, group, connector, picture, audio, video, OLE object, ink, 3D model, zoom frames | Yes |
| Table, chart, SmartArt, legacy diagram, unknown graphic frame | No (preserved only) |

## 7. Rendering rules

| ID | Requirement | Pri | MS | Verify |
|---|---|---|---|---|
| RR-SHP-001 | Scene construction MUST convert each `EvaluatedPath` into one display-list path in shape-local points (EMU ÷ 12,700) and push the shape's rigid local-to-slide matrix (section 6.2) as a `PushTransform`. | P0 | M2 | V |
| RR-SHP-002 | Geometry MUST be evaluated at the shape's local box size after group scaling (section 6.2), never evaluated at the declared size and stretched. | P0 | M2 | V |
| RR-SHP-003 | Paths MUST render in definition order; for each path the fill (when the path fill mode is not `none` and the effective fill is not no-fill) MUST be drawn before the stroke (when `stroke` is true and the effective line is visible). | P0 | M2 | V |
| RR-SHP-004 | Geometry paths MUST be filled with the even-odd rule pending the decision in section 13. | P0 | M2 | V |
| RR-SHP-005 | Path fill modes MUST modify the effective fill paint ([10](10-fill-line-effects-3d.md)) per channel in sRGB: `darken` and `darkenLess` blend with black by 102/255 and 50/255, `lighten` and `lightenLess` with white by the same amounts ([24](24-scene-construction.md) §6.4), alpha unchanged; gradient stops and pattern colors are modified individually, and picture fills receive a black or white overlay of alpha 0.4 or 0.2 (team-calibrated values, section 13). | P0 | M2 | V |
| RR-SHP-006 | Hidden shapes and all descendants of hidden groups MUST NOT render unless the render options include hidden content ([24](24-scene-construction.md)). | P0 | M2 | V |
| RR-SHP-007 | Shapes with zero width or height MUST render their strokes and arrowheads but no fill. | P0 | M2 | V |
| RR-SHP-008 | Group children MUST render in collection order inside the group's transform; group-level effects ([10](10-fill-line-effects-3d.md)) MUST apply to the group's composite as one layer. | P0 | M2 | V |
| RR-SHP-009 | Unknown shapes, unknown graphic frames and unknown content parts MUST render their `mc:Fallback` content when present and otherwise nothing; a debug option MAY outline their frames. | P0 | M2 | V |
| RR-SHP-010 | The text transform handed to text layout MUST equal the shape transform except that `flipH` does not mirror text and `flipV` rotates text by 180°, as PowerPoint renders flipped shapes. | P0 | M2 | V |
| RR-SHP-011 | The evaluated text rectangle (shape-local) and, for warped text, the evaluated warp envelopes MUST be handed to text layout and glyph mapping ([12](12-fonts-text-layout.md), [24](24-scene-construction.md)). | P0 | M2 | V |
| RR-SHP-012 | Connectors MUST render their geometry like auto shapes, with arrowheads supplied by [10](10-fill-line-effects-3d.md). | P0 | M2 | V |
| RR-SHP-013 | Kinds without rotation support (section 6.17) MUST render with their unrotated, unflipped frame. | P1 | M2 | V |
| RR-SHP-014 | Evaluated geometry MUST be cached per (geometry, size) for a render session and identical paths MUST share one display-list path resource (FR-DLS-011). | P1 | M2 | B |
| RR-SHP-015 | Arc conversion MUST stay within the tolerance of [03](03-display-list.md) §4.2. | P0 | M2 | U |
| RR-SHP-016 | Shapes deeper than the nesting limit MUST NOT render and MUST be reported once per tree (`PS0911`). | P1 | M2 | U |
| RR-SHP-017 | Vision marks and thumbnails ([38](38-ai-agent-interface.md) §8, [24](24-scene-construction.md)) MUST use `BoundsKind.Visual` bounds. | P1 | M2 | V |
| RR-SHP-018 | Enhancement: vision renders MAY overlay connection sites, adjust handles and smart guides as debug marks when the vision options request them. | P2 | M6 | V |
| RR-SHP-019 | Each of the 187 presets, rendered filled and stroked at the sizes of TR-SHP-001, MUST reach SSIM ≥ 0.98 against PowerPoint reference renders. | P0 | M2 | V |

## 8. Errors, limits and security

Limits (members of `ResourceLimits`, configurable through the limits of [05](05-diagnostics-limits-resources.md); the defaults are those of the server preset, the other presets are in [05 section 8.1](05-diagnostics-limits-resources.md)):

| Limit | Default | On excess |
|---|---|---|
| `MaxShapesPerSlide` (the shapes of one tree) | 100,000 | `ResourceLimitExceededException` (`PS0511`) |
| `MaxGroupDepth` | 64 (32 for untrusted files) | Deeper content preserved, not modeled or rendered (`PS0911`) |
| `MaxGeometryGuides` | 10,000 | Geometry preserved, evaluated empty (`PS0907`) |
| `MaxGeometryPaths` | 10,000 | As above |
| `MaxGeometryPathCommands` | 1,000,000 | As above |
| `MaxGeometryConnectionSites` | 4,096 | As above |
| `MaxGeometryHandles` | 256 | As above |

The catalog knows only the actions `Fail` and `Clamp`, so `MaxGroupDepth` keeps the action `Fail` for the other users of the limit; the shape tree reader of PPTX keeps the deeper content and reports `PS0911` instead (FR-SHP-302).

Diagnostics:

| Code | Severity | Meaning |
|---|---|---|
| PS0901 | Info | Unknown shape-tree element preserved as `UnknownShape` |
| PS0902 | Warning | Duplicate shape ID repaired (part, old ID, new ID, name) |
| PS0903 | Warning | Missing or partial transform; components inherited or defaulted |
| PS0904 | Warning | Zero child extent in a group transform; scale 1 used |
| PS0905 | Warning | AlternateContent branch or fallback kept stale after an edit |
| PS0906 | Warning | Unknown preset geometry or text-warp token preserved; rectangle or no warp used |
| PS0907 | Warning | Invalid geometry (formula error, unknown guide, cycle, limit exceeded); affected values evaluate to 0 |
| PS0908 | Warning | Connector end references a missing shape or connection site |
| PS0909 | Warning | Coordinate outside its simple-type range clamped |
| PS0910 | Warning | Non-finite geometry result; path dropped |
| PS0911 | Warning | Group nesting deeper than `MaxGroupDepth` |

| ID | Requirement | Pri | MS | Verify |
|---|---|---|---|---|
| FR-SHP-300 | Readers and geometry code MUST enforce the limits above through the limit framework of [05](05-diagnostics-limits-resources.md) and honour cancellation in tree reading, geometry evaluation and routing. | P0 | M1 | U |
| FR-SHP-301 | A shape tree with more shapes than `MaxShapesPerSlide` MUST fail loading with `ResourceLimitExceededException` naming the part and the limit. | P0 | M1 | U |
| FR-SHP-302 | Groups nested deeper than `MaxGroupDepth` MUST keep their deeper content as an opaque payload of the deepest modeled group, report `PS0911`, and re-emit it unchanged. | P0 | M1 | R |
| FR-SHP-303 | Geometry exceeding a geometry limit MUST be preserved, evaluate to empty geometry and report `PS0907`. | P0 | M1 | U |
| FR-SHP-304 | Every diagnostic code above MUST be registered in the code registry (T05.01.01) with severity and remediation text. | P0 | M1 | C |
| FR-SHP-305 | Shape names, alternative text and titles MUST be treated as untrusted document text in every agent representation (FR-AIX-014). | P0 | M1 | U |
| FR-SHP-306 | SVG path import MUST reject inputs longer than 1 MiB or with more than 100,000 commands with `PSA0916`. | P1 | M2 | U |
| FR-SHP-307 | Smart routing MUST stop at 50,000 graph nodes or on cancellation and fall back as in FR-SHP-190. | P2 | M6 | U |
| FR-SHP-308 | Geometry evaluation MUST be non-recursive and run in time linear in the number of guides and path commands. | P0 | M1 | U |

## 9. Non-functional requirements

| ID | Requirement | Pri | MS | Verify |
|---|---|---|---|---|
| NFR-SHP-001 | Evaluating a preset geometry MUST take ≤ 10 µs median and ≤ 60 µs at p99 across all 187 presets on a Tier 1 x64 CI runner after warm-up. | P1 | M2 | B |
| NFR-SHP-002 | Evaluating geometry for a slide with 1,000 auto shapes MUST take ≤ 15 ms single-threaded. | P1 | M2 | B |
| NFR-SHP-003 | Geometry evaluation MUST allocate ≤ 1 KB per call beyond the result's segment storage, using pooled guide buffers. | P1 | M2 | B |
| NFR-SHP-004 | Building the model of a 1,000-shape tree (excluding text bodies and pictures) MUST take ≤ 8 ms and allocate ≤ 2 MB. | P1 | M1 | B |
| NFR-SHP-005 | Generated preset and text-warp tables MUST add ≤ 160 KB to the `PowerSharp` assembly. | P2 | M1 | B |
| NFR-SHP-006 | PowerPoint-compatible rerouting MUST take ≤ 50 µs per connector, and smart routing ≤ 5 ms per connector with 200 obstacles. | P2 | M6 | B |
| NFR-SHP-007 | Align and distribute of 500 shapes MUST take ≤ 2 ms, and a smart-guide query against 500 shapes ≤ 1 ms. | P2 | M2 | B |
| NFR-SHP-008 | Geometry evaluation, transform composition and bounds MUST be pure and safe for concurrent readers of an unmodified presentation (FR-ARC-070). | P0 | M2 | U |
| NFR-SHP-009 | Duplicate-ID repair MUST run in O(n) time and memory for n shapes in a tree. | P1 | M1 | B |

## 10. Test and acceptance

| ID | Requirement | Pri | MS | Verify |
|---|---|---|---|---|
| TR-SHP-001 | Golden tests MUST evaluate every preset at 914,400×914,400, 2,743,200×914,400, 914,400×2,743,200 and 0×914,400 EMU with default, minimum and maximum handle values, and compare paths, sites, handles and text rectangles with reviewed snapshots. | P0 | M2 | U |
| TR-SHP-002 | Each formula operator MUST have unit tests for typical values and every edge case of section 6.5. | P0 | M1 | U |
| TR-SHP-003 | Formula and `custGeom` parsing MUST have negative tests for unknown operators, wrong arity, unknown guides, forward references, cycles and out-of-range literals. | P0 | M1 | U |
| TR-SHP-004 | The round-trip corpus MUST cover every shape kind, lock attribute, partial and full transform, nested groups, AlternateContent shapes and shape-level extensions with no semantic XML diff (S36.03 harness). | P0 | M1 | R |
| TR-SHP-005 | Transform tests MUST compare slide-space corners of shapes in nested, rotated, flipped and non-uniformly scaled groups with positions measured from PowerPoint PDF exports of the same files (tolerance 0.5 pt). | P0 | M2 | V |
| TR-SHP-006 | Connector tests MUST compare site choice, preset and adjust values after rerouting with PowerPoint-authored expectations on at least 200 cases: ≥ 90% site agreement and 100% geometrically valid routes. | P1 | M1 | U |
| TR-SHP-007 | Duplicate-ID fixtures MUST cover duplicates at root level, inside groups, across AlternateContent branches, and with connectors and animations referencing them. | P0 | M1 | R |
| TR-SHP-008 | Visual tests MUST render each preset filled and stroked, plus the transform test slides, against PowerPoint reference renders (RR-SHP-019) in the S36.04 harness. | P0 | M2 | V |
| TR-SHP-009 | Text-warp tests MUST evaluate all 41 warps at three sizes and at adjust extremes against reviewed snapshots. | P0 | M2 | U |
| TR-SHP-010 | Alignment, distribution and z-order tests MUST compare results with files produced by PowerPoint for the same commands. | P1 | M1 | U |
| TR-SHP-011 | Fuzz targets MUST cover the formula parser, the `custGeom` reader, the shape-tree reader and the SVG path importer with no crash, hang or unbounded allocation (S36.06). | P0 | M2 | F |
| TR-SHP-012 | Every operation of section 12.3 MUST have tests for valid apply, each error code, dry run and rollback (TR-AIX-002). | P0 | M1 | U |
| TR-SHP-013 | `DeckView` snapshot tests MUST cover the shape fields of every detail level (TR-AIX-001). | P0 | M1 | U |
| TR-SHP-014 | Every lint rule of section 12.5 MUST have positive and negative fixtures, and its suggested operations MUST clear the finding (TR-AIX-004). | P0 | M2 | U |
| TR-SHP-015 | All shape XML written for the round-trip corpus MUST validate against the ECMA-376 transitional schemas plus the Office extension schemas (S36.05). | P0 | M1 | C |
| TR-SHP-016 | The performance suite MUST measure NFR-SHP-001..009 with trend storage. | P1 | M2 | B |

Exit criteria for E09:

1. All P0 requirements of sections 4, 5, 7, 8 and 12 implemented with their tests passing on Tier 1 RIDs.
2. All 187 presets and 41 text warps pass TR-SHP-001, TR-SHP-008 and TR-SHP-009.
3. The shape round-trip corpus shows no semantic diffs, and PowerPoint opens every written file without repair.
4. Every operation of section 12.3 has a published schema, and every lint rule of section 12.5 has fixtures.

## 11. Feature coverage matrix

| Aspose.Slides type | PowerSharp equivalent | Requirements | Pri | Notes |
|---|---|---|---|---|
| AdjustValue, IAdjustValue | `GeometryGuide` (declared adjust value) and `AdjustmentInfo` (name, value, default, limits, unit, role) | FR-SHP-083..086, SR-SHP-050..051 | P0 | Angle-valued adjustments carry `AdjustmentUnit.Angle` instead of a separate float property |
| AdjustValueCollection, IAdjustValueCollection | `PresetGeometry.Adjustments` (`IReadOnlyList<GeometryGuide>`), `WithAdjustment`, `DescribeAdjustments` | FR-SHP-083, FR-SHP-085 | P0 | Immutable list replaced through `With…` |
| AutoShape, IAutoShape | `AutoShape` (`IsTextBox`, `UseBackgroundFill`, `Geometry`, `TextBody`) | FR-SHP-002, FR-SHP-250..251, SR-SHP-003 | P0 | Text-frame members in [11](11-text-model.md) |
| AutoShapeLock, IAutoShapeLock | `ShapeLockFlags` on `AutoShape.Locks` (`spLocks` set) | FR-SHP-040..045, SR-SHP-030 | P0 | |
| BaseShapeLock, IBaseShapeLock | `ShapeLockFlags` (`None` means no locks) and `Shape.SupportedLocks` | IR-SHP-005 | P0 | One flags enum for every kind |
| Connector, IConnector | `Connector` (`Start`, `End`, `Reroute`) | FR-SHP-180..192, SR-SHP-005 | P0 | Smart routing is an Enhancement |
| ConnectorLock, IConnectorLock | `ShapeLockFlags` (`cxnSpLocks` set) | SR-SHP-033 | P0 | |
| GeometryPath, IGeometryPath | `GeometryPath`, path `With…` editing and `CustomGeometryBuilder` | FR-SHP-160..168, SR-SHP-058 | P0 | Arcs use the geometric angles of `a:arcTo` |
| GeometryShape, IGeometryShape | Geometry-bearing kinds (`AutoShape`, `Connector`, `PictureFrame`) with `Geometry`, `GetEffectiveGeometry` and `GeometryEvaluator` | FR-SHP-061, FR-SHP-080, IR-SHP-007 | P0 | The shape-style member is in [08](08-themes-styles.md) |
| GraphicalObject, IGraphicalObject | `GraphicFrame` (abstract) and `UnknownGraphicFrame` | FR-SHP-005, SR-SHP-006 | P0 | Concrete frames per owning chapter |
| GraphicalObjectLock, IGraphicalObjectLock | `ShapeLockFlags` (`graphicFrameLocks` set) | SR-SHP-032 | P0 | |
| GroupShape, IGroupShape | `GroupShape` (`Shapes`, `RecalculateBounds`), `ShapeTree.Group`, `ShapeTree.Ungroup` | FR-SHP-200..208, SR-SHP-004 | P0 | |
| GroupShapeLock, IGroupShapeLock | `ShapeLockFlags` (`grpSpLocks` set) | SR-SHP-031 | P0 | |
| IPathSegment, PathSegment, PathCommandType | `PathCommand` records (`MoveToCommand`, `LineToCommand`, `ArcToCommand`, `QuadraticBezierToCommand`, `CubicBezierToCommand`, `CloseCommand`) | SR-SHP-059 | P0 | Typed records instead of float arrays |
| PathFillModeType | `PathFillMode` | FR-SHP-134, RR-SHP-005 | P0 | |
| IShape, Shape | `Shape` | FR-SHP-001..030, FR-SHP-050..061 | P0 | Shape thumbnails and SVG output in [24](24-scene-construction.md) and [29](29-svg-emf-export.md); placeholder add and remove in [07](07-document-model.md); black-and-white rendering in [24](24-scene-construction.md) |
| IShapeCollection, ShapeCollection | `ShapeCollection` and `ShapeTree` | IR-SHP-002, FR-SHP-220..224, FR-SHP-250..259 | P0 | Picture, table, chart, SmartArt, media, OLE and zoom factories are defined by chapters 13–18 on the same type |
| IShapeElement, ShapeElement | `EvaluatedPath` inside `EvaluatedGeometry` | IR-SHP-007, FR-SHP-134 | P1 | |
| ShapeElementFillSource | `EvaluatedPath.Fill` (`PathFillMode`) | FR-SHP-134 | P1 | |
| ShapeElementStrokeSource | `EvaluatedPath.Stroke` | FR-SHP-134 | P1 | DrawingML has no per-path stroke other than the shape's line, so a separate "own stroke" source is not modeled |
| IShapeFrame, ShapeFrame | `ShapeFrame` record struct and `DeclaredTransform` | IR-SHP-006, FR-SHP-050..052 | P0 | |
| ShapeAdjustmentType | `AdjustmentRole` | FR-SHP-086 | P2 | Team-authored role table |
| ShapeType | `PresetShape` (187 members plus `Unknown`) and `CustomGeometry` | IR-SHP-004, FR-SHP-080, FR-SHP-087 | P0 | "Not defined" is represented by inherited geometry (`null`) |
| ShapesAlignmentType | `ShapeAlignment`, `DistributeDirection`, `ShapeTree.Align`, `ShapeTree.Distribute` | FR-SHP-230..238 | P0 | |

## 12. AI surface

### 12.1 `DeckView` fields

| Detail level | Fields contributed by this chapter |
|---|---|
| `Outline` | None (slide-level fields come from [07](07-document-model.md)) |
| `Content` | Per shape: `ref`, `kind` (section 3.3 vocabulary), `name`, `altText`, `altTitle`, `decorative`, `hidden` (only with `IncludeHidden`), `hyperlink` (shape click target summary), and `children` for groups in paint order |
| `Layout` | `bounds` {x, y, cx, cy} in EMU with {xPct, yPct, cxPct, cyPct} (percent of slide size), `rotation` (degrees), `flipH`, `flipV`, `zOrder` (index in parent), `paintOrder` (slide-wide), `geometry` (preset token, `unknown` for a preset that is not known, or `custom`), `adjustments` (non-default values only), `connector` {start: {ref, site}, end: {ref, site}, routing family}, `locks` (names of set flags) |
| `Style` | Formatting fields from [10](10-fill-line-effects-3d.md) |
| `Full` | `creationId`, `customGeometry` {paths, segments, sites}, `alternateContent` {requires, fallbackKind}, `unknownExtensions` (URIs), `userDrawn`, `isPhoto`, `blackWhiteMode` |

### 12.2 Element addressing

This chapter adds no ref steps. Shapes at any group depth are addressed directly by `shape:<cNvPr@id>` because IDs are unique per tree (FR-SHP-270); input aliases `shape#n` and `shape[name="…"]` resolve in paint order ([38](38-ai-agent-interface.md) §4.1).

### 12.3 Operations

Length values in operation JSON are either a number (EMU) or a string with a unit: `emu`, `pt`, `in`, `cm`, `mm`, `px` (96 per inch) or `%` (of the slide width for x and widths, of the slide height for y and heights). Angles are degrees. `Bounds` is {x, y, width, height}; `Point` is {x, y}.

| Operation | Parameters | Validation and errors |
|---|---|---|
| `addShape` | `parent`: slide, layout, master, notes or group ref; `kind`: `autoShape` \| `textBox` \| `line` \| `connector`; `preset`: `ST_ShapeType` token (auto shapes, default `rect`; connectors: `straightConnector1`, `bentConnector2`–`5`, `curvedConnector2`–`5`); `bounds` (auto shapes, text boxes); `from`, `to`: Point (lines); `start`, `end`: {`shape`: ref, `site`: integer or `"auto"`} or Point (connectors); `routing`: `straight` \| `elbow` \| `curved` \| `smart`; `adjustments`: name → integer; `rotation`; `flipH`, `flipV`; `name`; `altText`; `altTitle`; `decorative`; `text` (string or paragraph list as in `setText`, [11](11-text-model.md)); `zIndex` (default top); `snap` {`enabled`, `tolerance`} | `PSA0901` unknown preset (hint: up to five nearest tokens and display names); `PSA0902` unknown adjustment; `PSA0903` parent cannot hold shapes; `PSA0910` site out of range; `PSA0917` coordinate out of range; `PSA3806` negative size |
| `deleteElement` (shapes) | `targets`: refs | `PSA3803` unknown target; `PSA0905` when `select` is locked and `overrideLocks` is not set |
| `duplicateShape` | `target`; `toParent` (default the same parent); `offset` {dx, dy} (default 12 pt each on the same slide, 0 elsewhere); `zIndex` | `PSA0903`; `PSA0915` target in another presentation |
| `setBounds` | `target`; `x`, `y`, `width`, `height` (each optional); `anchor`: `topLeft` \| `center`; `keepAspect`; `snap`; `connectors`: `follow` \| `reroute` \| `none` (default `follow`); `overrideLocks` | `PSA0905` (`move`, `resize`); `PSA0917`; `PSA3806`; warning when `noChangeAspect` adjusted the extent |
| `setRotation` | `target`; `degrees` (−3,600 to 3,600, normalized); `relative` (add to current); `overrideLocks` | `PSA0908` kind without rotation; `PSA0905` (`rotate`) |
| `setFlip` | `target`; `horizontal`; `vertical`; `toggle` | `PSA0908` |
| `setZOrder` | `targets` (same parent); `action`: `bringToFront` \| `sendToBack` \| `bringForward` \| `sendBackward` \| `moveTo`; `index` (for `moveTo`); `step`: `nextOverlapping` \| `onePosition` | `PSA0915`; `PSA3806` index out of range |
| `group` | `targets` (two or more, same parent); `name` | `PSA0904`; `PSA0906`; `PSA0905` (`grouping`) |
| `ungroup` | `target` (group ref) | `PSA3804` not a group; `PSA0905` (`ungrouping`); warning `PSA0907` listing dropped group formatting |
| `setGeometry` | `target`; `preset`; `adjustments`; `resetAdjustments` | `PSA0901`; `PSA0902`; `PSA3804` kind without geometry; `PSA0905` (`changeShapeType`, `adjustHandles`) |
| `setCustomGeometry` | `target`; either `paths`: [{`width`, `height`, `fill` (`ST_PathFillMode` token), `stroke`, `commands`: arrays `["M", x, y]`, `["L", x, y]`, `["A", wR, hR, startDeg, swingDeg]`, `["Q", x1, y1, x, y]`, `["C", x1, y1, x2, y2, x, y]`, `["Z"]`}] or `svgPath` with `viewBox` [minX, minY, width, height]; `textRect` {l, t, r, b}; `connectionSites`: [{x, y, angle}] | `PSA0909` invalid geometry (path and command index); `PSA0916` SVG error (character offset); `PSA0905` (`editPoints`) |
| `connectShapes` | `connector` (existing ref, else a new connector in the start shape's parent); `start`, `end`: {`shape`, `site`}; `routing`; `line` (LineSpec, [10](10-fill-line-effects-3d.md)) | `PSA0905` (`move` of an existing connector; `overrideLocks`); `PSA0910`; `PSA0915`; `PSA3804` shape without sites |
| `rerouteConnector` | `targets` (connector refs); `mode`: `powerpoint` \| `smart` | `PSA0905` (`move`; `overrideLocks`); `PSA3804`; warning `PSA0918` smart routing fell back |
| `alignShapes` | `targets` (same parent); `alignment`: `left` \| `center` \| `right` \| `top` \| `middle` \| `bottom`; `relativeTo`: `selection` \| `slide` \| `keyShape`; `keyShape`; `bounds`: `rotatedFrame` \| `frame` \| `visual` | `PSA0915`; `PSA0914` (one shape with `selection` is a no-op, warning); `PSA0905` (`move`) |
| `distributeShapes` | `targets`; `direction`: `horizontal` \| `vertical`; `relativeTo`: `selection` \| `slide`; `spacing` (Length, Enhancement); `bounds` | `PSA0914` fewer than three shapes for `selection` without `spacing`; `PSA0915` |
| `setAltText` | `target`; `altText` (string or null, ≤ 4,000 characters); `title` (string or null, ≤ 255) | `PSA3806` too long; warning `PSA0911` on decorative shapes |
| `setDecorative` | `target`; `decorative`; `clearAltText` (default true) | — |
| `setHyperlink` (shapes) | `target` (shape ref); `event`: `click` \| `hover`; `link`: {`url`} \| {`slide`: ref} \| {`action`: `nextSlide` \| `previousSlide` \| `firstSlide` \| `lastSlide` \| `lastViewed` \| `endShow`} \| null; `tooltip`; `highlightClick` | Target validation and codes from [07](07-document-model.md); text-range targets follow [11](11-text-model.md) |
| `setShapeName` | `target`; `name` (1–255 characters, no control characters) | Warning `PSA0912` duplicate name on the slide |
| `setHidden` | `targets`; `hidden` | — |
| `setLocks` | `target`; `locks`: lock name (`grouping`, `ungrouping`, `select`, `rotate`, `aspectRatio`, `move`, `resize`, `editPoints`, `adjustHandles`, `changeArrowheads`, `changeShapeType`, `editText`, `drilldown`, `crop`) → boolean | `PSA0913` lock not supported by the kind |

### 12.4 Operation error codes

| Code | Meaning | Hint pattern |
|---|---|---|
| PSA0901 | Unknown preset geometry name | Lists the nearest tokens with display names |
| PSA0902 | Unknown adjustment name or value outside the preset's range | Lists the preset's adjustments with default, minimum and maximum |
| PSA0903 | The parent cannot contain shapes | Names valid parent kinds |
| PSA0904 | Grouping needs two or more shapes with the same parent | Lists each target's parent |
| PSA0905 | The shape is locked against this change | Names the lock; suggests `overrideLocks: true` |
| PSA0906 | Placeholders cannot be grouped | Names the placeholder targets |
| PSA0907 | Ungroup dropped group-level formatting or animations (warning) | Lists what was dropped |
| PSA0908 | The shape kind does not support rotation or flips | Names the kind |
| PSA0909 | Invalid custom geometry | Points at the path and command |
| PSA0910 | Connection site index out of range | Gives the target's site count |
| PSA0911 | Decorative shape given alternative text (warning) | Suggests `setDecorative false` |
| PSA0912 | Duplicate shape name on the slide (warning) | Suggests a unique name |
| PSA0913 | Lock not applicable to the shape kind | Lists supported locks |
| PSA0914 | Too few shapes for the arrangement | States the minimum |
| PSA0915 | Targets have different parents, trees or presentations | Lists the parents |
| PSA0916 | SVG path data error | Gives the character offset and expected token |
| PSA0917 | Coordinate out of range | Gives the allowed range |
| PSA0918 | Smart routing fell back to standard routing (warning) | Names the blocking reason |

### 12.5 Lint rules

| Rule | Severity | Package | Checks | Suggested fix |
|---|---|---|---|---|
| PSL0901 | info | core | Shapes on one slide share a name, or a shape has an empty name | `setShapeName` with unique names |
| PSL0902 | info | core | Group with a single child | `ungroup` |
| PSL0903 | info | core | Connector end unattached but within 6 pt of a connection site | `connectShapes` with that site |
| PSL0904 | warning | core | Connector end references a missing shape or site | `rerouteConnector`, or `connectShapes` |
| PSL0905 | info | core | Rotation within 1° of a multiple of 90° but not equal to it | `setRotation` to the multiple |
| PSL0906 | warning | core | Degenerate shape: zero width or height for a non-line kind, or geometry without a visible path; a shape with text is exempt, because the text still shows | `deleteElement` |
| PSL0907 | info | core | Exact duplicate shapes stacked (same kind, frame, geometry, formatting and text) | `deleteElement` on the upper duplicate |
| PSL0908 | info | core | Upside-down text: text shape with `flipV` or rotation between 91° and 269° and horizontal text | `setFlip` or `setRotation` |
| PSL0909 | info | core | Uneven spacing: three or more shapes in a row or column whose gaps differ by 0.5–4 pt | `distributeShapes` |
| PSL0910 | info | core | Groups nested deeper than 5 levels | `ungroup` on inner levels |

Thresholds are configurable through `LintOptions` ([38](38-ai-agent-interface.md) §7). Hidden-content findings belong to chapter 40.

### 12.6 Requirements

| ID | Requirement | Pri | MS | Verify |
|---|---|---|---|---|
| FR-SHP-400 | Every operation of section 12.3 MUST have a JSON schema, a validator and an applier in the shared engine (FR-AIX-030), and the typed APIs of this chapter MUST call the same appliers. | P0 | M1 | U |
| FR-SHP-401 | Operation length values MUST accept the number and unit-string forms of section 12.3; results and `DeckView` MUST report EMU numbers. | P0 | M1 | U |
| FR-SHP-402 | Operation errors MUST use the codes of section 12.4 with expected, found and hint fields ([38](38-ai-agent-interface.md) §6.3). | P0 | M1 | U |
| FR-SHP-410 | `addShape` MUST create auto shapes, text boxes, lines and connectors with all parameters of section 12.3 and return the created ref. | P0 | M1 | U |
| FR-SHP-411 | Enhancement: `PSA0901` MUST suggest up to five presets ranked by edit distance to the token and by match against the preset metadata keywords (FR-SHP-090). | P1 | M1 | U |
| FR-SHP-412 | `deleteElement` MUST delete shapes of every kind with the dependent cleanup of FR-SHP-255 and report deleted refs, including group descendants. | P0 | M1 | U |
| FR-SHP-413 | `duplicateShape` MUST follow FR-SHP-253 and return the new ref. | P0 | M1 | U |
| FR-SHP-414 | `setBounds` MUST apply partial bounds, anchors, aspect locking, snapping and connector updates as specified. | P0 | M1 | U |
| FR-SHP-415 | `setRotation` MUST set or add rotation in degrees and normalize it. | P0 | M1 | U |
| FR-SHP-416 | `setFlip` MUST set or toggle flips. | P0 | M1 | U |
| FR-SHP-417 | `setZOrder` MUST implement the five actions with both step modes. | P0 | M1 | U |
| FR-SHP-418 | `group` MUST follow FR-SHP-200..202 and return the group ref. | P0 | M1 | U |
| FR-SHP-419 | `ungroup` MUST follow FR-SHP-203..204 and list the children refs and dropped properties. | P0 | M1 | U |
| FR-SHP-420 | `setGeometry` MUST follow FR-SHP-088. | P0 | M1 | U |
| FR-SHP-421 | `setCustomGeometry` MUST accept command arrays and, as an Enhancement, SVG path data (FR-SHP-165). | P1 | M2 | U |
| FR-SHP-422 | `connectShapes` MUST create or update connectors with resolved sites (`"auto"` chooses by section 6.9). | P0 | M1 | U |
| FR-SHP-423 | `rerouteConnector` MUST reroute in PowerPoint mode, and in smart mode as an Enhancement (FR-SHP-189). | P1 | M1 | U |
| FR-SHP-424 | `alignShapes` MUST follow FR-SHP-230..232 and FR-SHP-236. | P0 | M1 | U |
| FR-SHP-425 | `distributeShapes` MUST follow FR-SHP-233..235. | P0 | M1 | U |
| FR-SHP-430 | `setAltText` and `setDecorative` MUST set alternative text, titles and the decorative flag; `setDecorative` with `decorative: true` MUST clear alternative text unless `clearAltText` is false. | P0 | M1 | U |
| FR-SHP-431 | `setHyperlink` on shapes MUST set or clear click and hover actions through the chapter 07 hyperlink model. | P0 | M1 | U |
| FR-SHP-432 | `setShapeName`, `setHidden` and `setLocks` MUST set their properties with the validation of section 12.3. | P0 | M1 | U |
| FR-SHP-433 | Lock enforcement in operations MUST follow FR-SHP-042, checking the lock that matches each change. | P1 | M1 | U |
| FR-SHP-440 | `Describe` MUST add the `Content` fields of section 12.1 for every shape kind. | P0 | M1 | U |
| FR-SHP-441 | `Describe` MUST add the `Layout` fields, with the percentages of `bounds` relative to the slide size of the shape's tree. | P0 | M1 | U |
| FR-SHP-442 | `Describe` MUST add the `Full` fields. | P1 | M1 | U |
| FR-SHP-443 | Budgeted truncation MUST drop group children before top-level shapes and mark truncated groups with `"truncated": true` (FR-AIX-012). | P1 | M1 | U |
| FR-SHP-450 | The lint rules of section 12.5 MUST be implemented in the core package with configurable thresholds and the listed suggested operations. | P1 | M2 | U |
| FR-SHP-451 | Enhancement: the preset catalog (FR-SHP-090) MUST be published with the operation schemas as a JSON resource so agents can choose shapes without trial and error. | P1 | M1 | C |

## 13. Open questions

1. Fill rule for DrawingML geometry: even-odd (current default, RR-SHP-004) or non-zero. Proposed: even-odd until reference renders of self-intersecting custom geometry decide. Decides: E09.
2. Path fill-mode factors for `lighten`, `lightenLess`, `darken`, `darkenLess` (RR-SHP-005). Proposed: the stated values, calibrated on reference renders. Decides: E09.
3. Connector stub length and site-choice cost (section 6.9). Proposed: 12 pt stub, length plus 1 pt per bend. Decides: E09 after the reroute corpus.
4. Largest shape ID PowerPoint accepts without repair (SR-SHP-081). Proposed: 2,147,483,647. Decides: E09 by test.
5. Which graphic-frame kinds PowerPoint rotates (section 6.17), in particular OLE, zoom and 3D-model frames. Proposed: the table as written. Decides: E09 with E15.
6. Redistribution of data generated from the ECMA-376 attachments in an MIT package (FR-SHP-091). Proposed: ship generated tables with the Ecma notice in third-party notices. Decides: owner with counsel. Tracked as D-029.
7. Localized default shape names. Proposed: English only in 1.0, overridable through `ShapeNamingOptions`. Decides: API review.
8. Whether `NextOverlapping` z-order stepping matches PowerPoint in every case (FR-SHP-221). Proposed: as written, verified by TR-SHP-010. Decides: E09.
9. Whether PowerPoint also avoids shear when a rotated group sits inside a non-uniformly scaled group (section 6.2). Proposed: no shear at any depth. Decides: E09 with TR-SHP-005.
10. Rendering of non-placeholder auto shapes without geometry: rectangle or nothing (FR-SHP-061). Proposed: rectangle. Decides: E09 by test.
11. Shape transforms and tree reader, found by T09.02.01 and T09.02.03. LengthPoint, LengthSize and LengthRect named in this chapter do not exist; Point2D, Size2D and Rect2D are used. A graphic frame without a:graphic is dropped. The Strict graphic data URIs are assumed to be the Transitional ones without the year segment. The non-visual, shape-property, style, text, picture, content-part and graphic-data readers come through ShapeTreeSeams until their tasks land, and the spTree row in PptxElementHandlers has no read delegate yet. SR-SHP-009 asks for byte-identical preserved payloads, but the recorder canonicalizes namespace declarations and empty-element spacing.
12. Transform composition, found by T09.02.02. ShapeTransform stores EMU doubles rather than Matrix3x2, whose floats lose whole EMU at large coordinates. Its LocalSize is rounded to whole EMU for the geometry evaluator, which takes Length, while the matrix keeps the exact box; the spec does not say how fractional scaled extents meet the evaluator. An absent chOff or chExt defaults to zero under §6.1 and so reports PS0904; the spec does not say whether that is intended. The public GetLocalToSlideTransform wrapper is added with the effective frames of T09.06.01.
13. Non-visual and transform readers, found by T09.02.04 and T09.02.05. Shape has no Transform slot, no lock-element-present flag, no hyperlink extension slot and no customer data slot, so transforms are returned to the caller and the rest kept in a side table keyed by shape. The creationId and decorative extension rows are local to the reader; the writer (T09.02.07) must reuse them or move them into the shared table. adec:decorative without val reads as false. A group transform reports PS0903 when off or ext is missing or only one of chOff and chExt is present. Connector end attributes beyond id and idx are dropped. The hyperlink host is a constructor argument, since the read services carry none.
14. AlternateContent shapes, found by T09.02.06. SR-SHP-070 lists p14, p15, a14, adec, asvg, ask, am3d, pslz, psez and psuz as supported at M1, but the understood set has p14, p15, a14, asvg and am3d pending and the rest absent, so a Requires=p14 choice still falls back. NamespaceNormalizingReader does not list its declarations, so a preserved block lacks prefixes declared on ancestors and used only in Requires; the writers (T09.02.08, T21.03.04) must add them. A branch with several shapes describes the first with PS0652; the spec is silent. A graphic frame fallback with the compatibility URI is UnknownGraphicFrame.
15. Shape-tree writer, found by T09.02.07. Shape has no transform slot and no spPr reader exists, so transforms live in a side table and the default page path writes spPr verbatim. SR-SHP-045 needs the effective frame (FR-SHP-051); until then missing offset or extent is written as 0, or omitted for placeholders. AutoShape has no text body or fill slot, so the committed text and fill writers are reachable only through seams. Page write options carry no hyperlink host, so a shape with a click or hover action throws unless a seam supplies one. A Requires prefix already bound to another namespace on the root is not handled, and regenerated AlternateContent blocks drop their fallback until T09.02.08. Unknown content before a group's header is written after it.
16. AlternateContent writer, found by T09.02.08. The page mappers' default content hash covers only type, id and name, so an edit that is neither an SR-SHP-072 property nor a rename is invisible and the block is written verbatim, and a block with both kinds of edit gets no PS0905; a canonical node writer is needed. PS0905 names no part, since the reporter de-duplicates per part. Nested blocks and branches with several shapes still drop their fallback with PS2112. Kept branches are re-serialized, so their text may change cosmetically. No fallback generator is registered for any kind yet.
17. Shape IDs, found by T09.07.01. Shape.Id 0 means no ID assigned, so a shape whose cNvPr id is 0 in the file is still renumbered on attach and FR-SHP-275 is unmet end to end; the chapter should say how an assigned ID is represented, and T09.07.02 should own the flag and the duplicate-0 repair. IDs above 2,147,483,647 read from a file are preserved under IR-ARC-011, pending open question 4. A rollback restores the allocator since T38.16.02. A restored detached shape with a file ID is renumbered on reinsertion.
18. Preset geometry, found by T09.05.01. A missing prst reads as rect with PS0410, which the chapter does not say. FR-SHP-303 wants over-limit geometry preserved and evaluated empty, but the model cannot hold that, so the first MaxGeometryGuides adjustments are declared and the rest preserved with PS0907. §8 gave MaxGuidesPerGeometry 4,096 while ResourceLimits.MaxGeometryGuides defaults to 10,000; §8 now uses the catalog names and values (T09.17.01). Unknown attributes on a:gd are dropped, since GeometryGuide has nowhere to keep them. GuideFormula reads val 1.5 as a guide name rather than a syntax error. The ECMA presetShapeDefinitions attachment defines upDownArrow twice and lacks upArrow.
19. Custom geometry validation, found by T09.04.01. Points are values and cannot be missing, so FR-SHP-162's commands without required points is read as a drawing command before any moveTo, which is stricter than PathEvaluator and will reject T09.04.05 removing a leading moveTo. Literals are integers, so non-finite is read as beyond the ±2^40 the format holds. CustomGeometry and GeometryPath use copying constructors rather than positional records, and GeometryPath has no Deconstruct.
20. Custom geometry builder, found by T09.04.04. The chapter is silent on builder misuse: drawing or ending without an open path throws InvalidOperationException, BeginPath ends the open path, and only one of width and height throws. Connection sites and the text rectangle are taken in shape EMU, not path units. The evaluator cannot evaluate CustomGeometry until T09.04.06, so the tests evaluate compiled literals.
21. Geometry editing, found by T09.04.05. WithInsertedPath is added because FR-SHP-164 asks for inserting paths, which WithPath does not do. WithGuide replaces the last guide of the name, the one in effect under FR-SHP-121, and adjust values are not touched. Removing a leading moveTo before a drawing command is refused, under the rule of question 19.
22. Preset geometry writer, found by T09.05.02. a:avLst is always written, as PowerPoint does, though the schema makes it optional and §3.5 does not say. Nothing fills the table from p:spPr or calls the writer from the production shape content yet; that belongs to the chapter 10 p:spPr reader and writer and T09.05.04.
23. Custom geometry reader, found by T09.04.02. FR-SHP-303's evaluate to empty has no model flag; the read result's LimitExceeded waits for the evaluator (T09.04.06). §8 listed MaxPathsPerGeometry, MaxConnectionSites and MaxHandles, which ResourceLimits lacked, so they were not enforced; the catalog now has MaxGeometryPaths, MaxGeometryConnectionSites and MaxGeometryHandles (T09.17.01) and the reader and the evaluator enforce them. ST_Coordinate allows about ±2.7e13 but the model ±2^40, so values between clamp with PS0907. Commands, handles and sites whose children are wrong are dropped, not preserved, and unknown content inside guides, handles, sites and points is dropped. The read details sit in a side table that ShapeGeometryTable.Transfer does not move. arcTo and pt attributes are taken as required, which SR-SHP-059 does not say.
24. Duplicate shape IDs, found by T09.07.02; this answers most of question 17. IDs are settled after the whole tree is read, not before shapes attach, since the maximum is not known while streaming. Unknown shapes get a fresh model ID, and duplicates among their raw cNvPr IDs are not detected. An AlternateContent block whose XML cannot be parsed adds no alias IDs, silently.
25. References after ID repair, found by T09.07.03. No p:timing reader exists, so animation targets are proved only at the lookup (a raw spid resolved against the repaired tree); the timing reader of chapter 20 must add its own test. FR-SHP-272 does not say what a reference to an ID declared only in another AlternateContent branch means; it is kept as it is.
26. Custom geometry writer, found by T09.04.03. Geometry set on a shape that was read keeps the lists and path attributes the file declared, since nothing marks it as replaced; declared path attributes match by path index, so after inserting a path an attribute may be written at its default. A text rectangle removed from read geometry is not replaced by the full one, taking SR-SHP-060 as covering API-built geometry only. A file without a:pathLst gains an empty one. Neither geometry writer is called from the production shape content yet (chapter 10).
27. Custom geometry evaluation, found by T09.04.06. The corpus has no freeform decks, so 20 were written by hand; none has been compared with PowerPoint. The public Evaluate uses the default limits, so geometry loaded under wider limits may come out empty. §8 gives 4,096 guides and ResourceLimits 10,000. An arc with one zero radius moves its end point under §6.7 but not in ArcConverter, which is unchanged. The chapter does not say what an unknown name outside guides gives (0, reported once per name) or what a handle bound to a name that is not an adjust value does (it stays unbound, reported).
28. Shape properties mapping, found by T09.05.04. One reader of p:spPr handles the transform, bwMode, geometry and kept content, and chapter 10 plugs in through hooks; no production page mapper registers it yet. A shape without p:spPr reports no PS0903, since only the walk of p:spPr reports it. A kept child that stood after a child chapter 10 reads is written after the chapter 10 content. Geometry held for a graphic frame is skipped without a diagnostic.
29. SVG path data, found by T09.22.01 and T09.22.03. The limit of 1 MiB counts UTF-16 units, and the limit of 100,000 commands counts each set of arguments and each Z. A negative radius is kept as written for T09.22.02 to make positive. Nothing before an error is kept, unlike in a renderer. After a Z the parsed path gets an explicit move when drawing goes on, and a repeated Z is written once. Export writes no fill mode or stroke flag, rounds ties away from zero and defaults to points with three decimals.
30. Converted presets, found by T09.22.06 and T09.22.07. FR-SHP-089 asks for literal sites and text rectangle, which stay where they were when the shape is resized, so connectors and text no longer fit. PowerPoint 16.0 build 20625 writes the sites of a freeform as guides that scale with w and h, and a text rectangle of l, t, r and b. Proposed: relax the requirement so that ToCustomGeometry writes such guides. The chapter lists the names of AdjustmentRole without defining them; the documentation of the enumeration is the first definition.
31. SVG import and shape fuzzing, found by T09.22.02, T09.17.04 and T09.17.05. SvgImportOptions is not defined; it has a viewBox, a size, a unit (points) and a dpi. An empty or negative viewBox is refused, while chapter 14 section 6.9.4 turns drawing off. Without a viewBox the size is that of the path. GuideFormula refuses the formulas with four operands that stand in the ECMA attachment. An unknown shape without an ID gets another ID on each read. Effective frames, found by T09.06.01 and T09.06.04: A frame whose parts come from several levels reports the strongest level that declares any part. Frame bounds inside rotated groups are an upright box about the mapped center, as in PowerPoint. FR-SHP-056 extends the rotated frame for visual bounds while section 6.3 starts from path bounds; the requirement is followed. Group bounds do not include children outside the frame of the group. The chapter names LengthRect where the code has Rect2D. A changed group without chOff and chExt is written with offset 0 and its own extent, so its children stay where PowerPoint shows them; scaling them with the group is left to GroupShape.Resize (T09.06.05).
32. Inheritance in PowerPoint, found by T09.28.01 and T09.06.03. PowerPoint 2019 inherits the transform of a placeholder as one unit and draws nothing for a shape without geometry; FR-SHP-051 and FR-SHP-061 say otherwise and are followed. Section 6.17 does not name ink actions, camera feeds, unknown content parts and unknown shapes, which are taken as able to rotate. Tracked as D-159.
33. Hit testing and visual extents, found by T09.19.08 and T10.09.04. By default the area that a fill would have is hit whether or not there is one; `HitTestOptions.RequiresVisibleFill` gives the behaviour of a click. Hidden shapes of a group are not hit, dashes count as solid and arrowheads do not count. The core library does not draw, so `BoundsKind.Visual` includes lines, arrowheads and effects after `RenderingExtensions.UseVisualExtents(presentation)` was called; until then it equals `RotatedFrame`.
33. Z-order, found by T09.10.02 and T09.10.03. The commands also take a list of shapes, which the sketch does not show but FR-SHP-223 needs. Section 6.12 does not say what happens when the next overlapping shape is one of the moved shapes: only other shapes are passed, so the order among the moved ones stays. Rectangles that only touch do not overlap; a line without height or width overlaps what it crosses. Preserved content anchored behind a shape does not travel with it.
34. Adding and removing shapes, found by T09.08.01 to T09.08.05. Picture fills, picture bullets and hyperlinks in object defaults are dropped, and the style reference is kept as raw content until T08.03. A slide without a layout uses the theme of the only master, and the built-in defaults when there are several. Section 6.16 does not name straightConnector1 or the presets that PowerPoint calls only Shape; descriptive names are used. The height of a text box is not fitted to its text until layout exists. Animation targets are cleaned up by T20.13.03 through IShapeRemovalListener. Placeholders on layouts and masters are not marked as drawn by the user, which was not measured in PowerPoint. Inside a turned or flipped group, alignment measures in the space of the group (FR-SHP-236), so left is not left on the slide. Changing the geometry of a layout or master placeholder does not detach connectors on slides that inherit it.
35. Operations that arrange shapes, found by T09.14.02, T09.14.03, T09.14.06 and T09.12.05. setFlip checks the rotation lock, and alignShapes and distributeShapes check the move lock, each with overrideLocks, which the table in section 12.3 does not list for them. PSA0914 is a warning when one shape is aligned to the selection and an error when fewer than three are distributed without a spacing. The index of moveTo is the final position of the backmost target, and the targets end up next to each other. A spacing may be negative but not a percentage, and inside a group it is in the units of the group.
36. Imported shapes follow the theme of the target. Zooms from another presentation are refused, links to slides and custom shows in kept XML are dropped (PS0717), and so are picture fills inside an imported custom table style. The ends of a connector survive only inside one imported group.
36. Copies of shapes, found by T10.26.04 and T09.08.06: copies of SmartArt, OLE objects, controls and media are not checked in PowerPoint, and a copied SmartArt keeps the drawing relationship of the original inside its data part. Edited ink parts are not saved.
36. Shapes and slides, found by T09.29.02. The chapter does not define ConnectorEndpoint; it is At(point) or To(shape, site). The title rules of lint should use SlideBase.FindTitleShape.
36. Shape operations, found by T09.13.05 to T09.14.05. connectShapes has no line option until LineSpec exists. The mode smart warns with PSA0918 and reroutes as PowerPoint does. deleteElement covers shapes only; other chapters extend the same operation. setBounds takes the frame without rotation in the coordinates of the parent, snaps as section 6.13 says and warns with PSA0905 when the aspect ratio is locked. setCustomGeometry also accepts svgPath. A dry run on a deck without a theme or comments can list them as differences, because they are created on first use.
36. Connectors, found by T09.11.01 to T09.11.07. Differences from PowerPoint that are kept: only the rotations 0 and 90 degrees are written (FR-SHP-187), where PowerPoint also writes 180 and 270 for the same picture; rerouting works with one free end, which PowerPoint refuses; an end follows a site that an adjust value moved; and a changed shape type keeps the glue (FR-SHP-088), which PowerPoint detaches. A route is exact to 1 EMU only when its adjust values are whole; otherwise the error is up to the extent divided by 200,000. Connector.Reroute changes the model directly; IR-SHP-010 asks for an operation, which T09.14.05 adds.
35. Cloning and grouping, found by T09.08.06 to T09.09.05. MoveTo refuses to put a placeholder into a group, and a placeholder that is cloned or moved to a layout or master stops being one. Ungrouping a hidden group hides its children, and it is refused when the content would then be nested beyond the limit. The formula for the center in section 6.11 is wrong when an outer group scales its axes differently, so the pose is computed through the space of the slide. The default depth limit is 64, not the 32 of section 8.

