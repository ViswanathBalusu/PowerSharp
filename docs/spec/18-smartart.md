# 18. SmartArt

Status: Draft 0.1 · Area code: SMA · Epic: [E18](../backlog/E18-smartart.md) · Depends on: [01](01-architecture.md), [07](07-document-model.md), [08](08-themes-styles.md), [09](09-shapes-geometry.md), [10](10-fill-line-effects-3d.md), [11](11-text-model.md), [12](12-fonts-text-layout.md), [21](21-pptx-io.md), [24](24-scene-construction.md), [38](38-ai-agent-interface.md)

## 1. Scope

In scope:

- SmartArt graphic frames (`p:graphicFrame` whose `a:graphicData@uri` is `http://schemas.openxmlformats.org/drawingml/2006/diagram`) on slides, layouts, masters and notes slides, and the five parts each frame references: data model, layout definition, colors definition, quick-style definition and the cached drawing.
- The data model: the document point, node and assistant points, transition points, presentation points, connections, point property sets, node text, node pictures and per-node formatting.
- Definition models: layout definitions (layout nodes, algorithms and parameters, shapes, presentation-of mappings, constraints, rules, variables, `forEach`, `choose`/`if`/`else`), colors definitions and quick-style definitions.
- The built-in definition library authored by the PowerSharp team from scratch: 135 layouts (the inventory's 136 layout members less `Custom`) with a prioritized 1.0 subset, 38 color styles and 14 quick styles, plus the identity table that maps each entry to the identifier PowerPoint uses for it.
- The typed editing API: add, insert, remove, move, promote, demote, assistant flag, text, per-node formatting and pictures, layout, colors, quick style, right-to-left reversal and org-chart branch styles.
- Style resolution (effective formatting) for diagram shapes and node text.
- The presentation tree builder (document core, no geometry) and the layout engine (`PowerSharp.Rendering`) that turn data plus definitions into drawing shapes; drawing regeneration on save through `ISmartArtLayoutService` ([01](01-architecture.md) §3.2); convert-to-shapes.
- The SmartArt contribution to scene construction.
- The AI surface: `DeckView` fields, node refs, operations and lint rules.
- Enhancements beyond the inventoried surface, which is the parity floor rather than the target: layout recommendation from the node tree, outline and bullet conversions, accessible summaries and an explainable layout trace (section 4.17). Their requirements start with "Enhancement:".

Out of scope:

- The shape tree, graphic-frame transform, name, alt text, decorative flag and locks: [09](09-shapes-geometry.md). Chapter 09 registers the `SmartArtFrame` kind; this chapter specifies its contents.
- Fill, line, effect and 3D types used by node overrides and quick styles: [10](10-fill-line-effects-3d.md). Text bodies, paragraphs, runs and their properties: [11](11-text-model.md). Font measurement and paragraph layout used by text fitting: [12](12-fonts-text-layout.md). Themes, color maps and the style matrix: [08](08-themes-styles.md).
- Legacy Office 2003 diagrams and VML organization charts (`LegacyDiagramFrame`): [15](15-media-ole-ink-zoom.md). SmartArt in PPT binary files and ODP documents: [22](22-ppt-binary-io.md) and [23](23-odp-io.md).
- SmartArt build animations (`p:bldGraphic`, build by level, one by one): [20](20-animation-transitions.md). This chapter supplies the `animLvl`/`animOne` variables and the node order those builds use.
- Drawing individual shapes (geometry, paints, text): [24](24-scene-construction.md) and the backends in [25](25-raster-backend.md) to [30](30-web-exports.md).
- Until E18 delivers (M4), PPTX round-trip of SmartArt relies on opaque preservation of the frame and its parts by [21](21-pptx-io.md).
- Cross-cutting enhancements owned by chapter 40 that touch SmartArt and use this chapter's model: RTL mirroring (uses `SetReversed` and right-to-left node text), slide-size reflow (resized frames mark drawings stale, section 6.9), template data binding (fills node trees), Markdown-to-deck import (uses the outline conversion of section 6.14), XLIFF export (node text in pre-order), document inspection and sanitization (cached drawings hold copies of node text), deck diff and merge (node keys give stable identities) and brand kits (color and quick styles).

## 2. Normative references

| Reference | Used for |
|---|---|
| ECMA-376-1:2016 §21.4 (DrawingML – Diagrams) | Elements `dgm:relIds`, `dgm:dataModel`, `dgm:ptLst`, `dgm:pt`, `dgm:prSet`, `dgm:presLayoutVars`, `dgm:spPr`, `dgm:t`, `dgm:cxnLst`, `dgm:cxn`, `dgm:bg`, `dgm:whole`, `dgm:extLst`; `dgm:layoutDef`, `dgm:title`, `dgm:desc`, `dgm:catLst`, `dgm:cat`, `dgm:sampData`, `dgm:styleData`, `dgm:clrData`, `dgm:layoutNode`, `dgm:alg`, `dgm:param`, `dgm:shape`, `dgm:adjLst`, `dgm:adj`, `dgm:presOf`, `dgm:constrLst`, `dgm:constr`, `dgm:ruleLst`, `dgm:rule`, `dgm:varLst` with `dgm:orgChart`, `dgm:chMax`, `dgm:chPref`, `dgm:bulletEnabled`, `dgm:dir`, `dgm:hierBranch`, `dgm:animOne`, `dgm:animLvl`, `dgm:resizeHandles`; `dgm:forEach`, `dgm:choose`, `dgm:if`, `dgm:else`; `dgm:colorsDef`, `dgm:styleLbl`, `dgm:fillClrLst`, `dgm:linClrLst`, `dgm:effectClrLst`, `dgm:txLinClrLst`, `dgm:txFillClrLst`, `dgm:txEffectClrLst`; `dgm:styleDef`, `dgm:scene3d`, `dgm:sp3d`, `dgm:txPr`, `dgm:style` |
| ECMA-376-1:2016 §21.4 simple types | `ST_ModelId`, `ST_PtType`, `ST_CxnType`, `ST_AlgorithmType`, `ST_ParameterId`, `ST_LayoutShapeType`, `ST_OutputShapeType`, `ST_AxisType`/`ST_AxisTypes`, `ST_ElementType`/`ST_ElementTypes`, `ST_FunctionType`, `ST_FunctionOperator`, `ST_FunctionArgument`, `ST_VariableType`, `ST_ConstraintType`, `ST_ConstraintRelationship`, `ST_BoolOperator`, `ST_ChildOrderType`, `ST_Direction`, `ST_HierBranchStyle`, `ST_AnimOneStr`, `ST_AnimLvlStr`, `ST_ResizeHandlesStr`, `ST_ClrAppMethod`, `ST_HueDir`, and the parameter value types (`ST_HorizontalAlignment`, `ST_VerticalAlignment`, `ST_ChildDirection`, `ST_ChildAlignment`, `ST_SecondaryChildAlignment`, `ST_LinearDirection`, `ST_SecondaryLinearDirection`, `ST_StartingElement`, `ST_BendPoint`, `ST_ConnectorRouting`, `ST_ArrowheadStyle`, `ST_ConnectorDimension`, `ST_ConnectorPoint`, `ST_RotationPath`, `ST_CenterShapeMapping`, `ST_NodeHorizontalAlignment`, `ST_NodeVerticalAlignment`, `ST_FallbackDimension`, `ST_TextDirection`, `ST_PyramidAccentPosition`, `ST_PyramidAccentTextMargin`, `ST_TextBlockDirection`, `ST_TextAnchorHorizontal`, `ST_TextAnchorVertical`, `ST_AutoTextRotation`, `ST_GrowDirection`, `ST_FlowDirection`, `ST_ContinueDirection`, `ST_Breakpoint`, `ST_Offset`, `ST_HierarchyAlignment`) |
| ECMA-376-1:2016 §20.1 (DrawingML – Main) | `a:graphic`, `a:graphicData`, shape properties content (`a:xfrm`, `a:prstGeom`, `a:custGeom`, fills, `a:ln`, effects), `a:style` (`CT_ShapeStyle`), `a:scene3d`, `a:sp3d`, `a:flatTx`, color choice elements |
| ECMA-376-1:2016 §21.1 (DrawingML – Text) | `a:bodyPr`, `a:lstStyle`, `a:p` inside `dgm:t` and `dsp:txBody` |
| ECMA-376-2:2021 (OPC) | Relationships, content types, part naming |
| [MS-ODRAWXML] revision 35.0 (2026-10-06) | Diagram drawing part: `dsp:drawing`, `dsp:spTree`, `dsp:nvGrpSpPr`, `dsp:grpSpPr`, `dsp:grpSp`, `dsp:sp` (`@modelId`), `dsp:nvSpPr`, `dsp:cNvPr`, `dsp:cNvSpPr`, `dsp:spPr`, `dsp:style`, `dsp:txBody`, `dsp:txXfrm`, `dsp:extLst`; data model extension `dsp:dataModelExt` (`@relId`, `@minVer`) |
| [MS-OI29500] revision 25.0 (2026-08-18) | Office implementation notes for the §21.4 elements. Requirements cite it where PowerPoint differs from the standard; E18 records every observed deviation in `docs/smartart/engine-notes.md` with the test file that shows it |

Editions follow ADR-0008 (latest-standards policy): the newest published edition or revision is normative, and older editions are supported for reading. For SmartArt that is ECMA-376-1:2016 with the latest revisions of [MS-ODRAWXML] (drawing part and diagram extensions) and [MS-OI29500]; files written against ECMA-376 1st edition (2006) or older [MS-ODRAWXML] revisions are read (SR-SMA-008), and the revisions in use are recorded in `docs/standards/README.md` (SR-SMA-009).

No standard publishes the content of PowerPoint's built-in layout, colors or quick-style definitions. The PowerSharp library entries are authored from scratch by the team (clean-room rule 5 of the [research README](../research/aspose-slides-inspection/README.md#clean-room-rules)) and ship under PowerSharp's MIT license (ADR-0009); only their identifiers and observable results are taken from files the team creates in PowerPoint.

## 3. Concepts and model

### 3.1 Terms

| Term | Meaning |
|---|---|
| Data model | The `dgm:dataModel` part: points, connections, background and whole-diagram formatting. It is the source of truth for content. |
| Point | A `dgm:pt` with a model ID and a type: `doc`, `node`, `asst`, `parTrans`, `sibTrans` or `pres`. |
| Document point | The single `doc` point; the root of the node tree. Its property set names the layout, colors and quick style in use. |
| Node | A `node` or `asst` point: one item of user content with its text. Assistants are nodes that hierarchy layouts place in a secondary position. |
| Transition point | A `parTrans` or `sibTrans` point owned by a `parOf` connection; it can carry connector text and formatting. |
| Presentation point | A `pres` point: one instance of a layout node created for a data point. It carries the presentation name, style label, style index and count, layout variables and per-shape formatting overrides. |
| Connection | A `dgm:cxn`: `parOf` (node tree), `presOf` (data point to presentation point), `presParOf` (presentation tree) or `unknownRelationship`. |
| Layout definition | A `dgm:layoutDef`: a tree of layout nodes that says, for any data model, which shapes exist and how they are placed. |
| Layout node | A `dgm:layoutNode`: a named template that, instantiated for a context point, yields a presentation point, an algorithm, an optional output shape, constraints and rules. |
| Algorithm | The placement method of a layout node (`composite`, `lin`, `snake`, `cycle`, `pyra`, `hierRoot`, `hierChild`, `conn`, `sp`, `tx`) with its parameters. |
| Constraint | A `dgm:constr`: a size, position, margin, spacing or font-size value for a layout node, absolute or relative to another node's value. |
| Rule | A `dgm:rule`: how far a constrained value may shrink when content does not fit. |
| Style label | A name (`node0`, `parChTrans1D2`, …) that links a layout node to entries in the colors and quick-style definitions. |
| Colors definition | A `dgm:colorsDef`: per style label, the fill, line, effect and text color lists and how they spread across shapes. |
| Quick-style definition | A `dgm:styleDef`: per style label, the shape style references, 3D scene, 3D shape and text 3D settings. |
| Drawing | The cached `dsp:drawing` part: the shapes PowerPoint (or PowerSharp) last computed. Consumers without a layout engine render it directly. |
| Presentation tree | Presentation points linked by `presParOf`; built from the data model and layout definition by the presentation tree builder. |
| Layout engine | Evaluates constraints, rules, algorithms and text fitting over the presentation tree and outputs drawing shapes. |
| Node key | The stable numeric address of a node used by element refs (section 3.6). |
| Fresh, stale, absent | State of the cached drawing relative to the current data, definitions and frame size (section 6.9). |

### 3.2 Package structure

```
slide, layout, master or notes part
 └─ p:graphicFrame / a:graphic / a:graphicData uri=".../drawingml/2006/diagram"
     └─ dgm:relIds r:dm r:lo r:qs r:cs          (relationship IDs of the hosting part)
         ├─ r:dm → diagramData        /ppt/diagrams/dataN.xml        dgm:dataModel  (rels: images, hyperlinks)
         ├─ r:lo → diagramLayout      /ppt/diagrams/layoutN.xml      dgm:layoutDef  (rels: images of dgm:shape@r:blip)
         ├─ r:qs → diagramQuickStyle  /ppt/diagrams/quickStyleN.xml  dgm:styleDef
         ├─ r:cs → diagramColors      /ppt/diagrams/colorsN.xml      dgm:colorsDef
         └─ (no attribute) diagramDrawing /ppt/diagrams/drawingN.xml dsp:drawing    (rels: images)
              found through dgm:dataModel/dgm:extLst/a:ext/dsp:dataModelExt@relId,
              which is a relationship ID of the hosting part
```

### 3.3 Invariants

The model enforces these after load (repairing as in section 8) and after every edit. I6 is the exception: a load leaves presentation points as they are, and the next build restores it. When a repair removed a `presOf` or `presParOf` connection, the save makes that build.

| ID | Invariant |
|---|---|
| I1 | A data model has exactly one document point. |
| I2 | Every node and assistant point is the destination of exactly one `parOf` connection; following `parOf` from any node reaches the document point without revisiting a point (the node graph is a tree). |
| I3 | Sibling order is the order of `parOf@srcOrd` among connections with the same source; `srcOrd` values of siblings are 0…n−1 after any edit. |
| I4 | Every `parOf` connection references one `parTrans` and one `sibTrans` point whose `cxnId` is the connection's model ID. |
| I5 | Model IDs are unique within a data model (points and connections share one ID space). |
| I6 | Every `presOf` connection goes from a data point to a presentation point; every `presParOf` connection goes between presentation points, and they form a tree rooted at the presentation point of the document point. |
| I7 | Node text lives only on data points (`doc`, `node`, `asst`, `parTrans`, `sibTrans`); presentation points never carry `dgm:t` content other than preserved payload. |
| I8 | A diagram always has a layout, colors and quick-style definition object, either read from the package or taken from the library when created. |
| I9 | Each node has a unique node key within its diagram (section 3.6). |

### 3.4 Diagram and node model

```csharp
namespace PowerSharp.SmartArt;

public sealed class SmartArtFrame : GraphicFrame              // registered by [09] for the diagram graphicData URI
{
    public SmartArtDiagram Diagram { get; }
    public GroupShape ConvertToShapes(ISmartArtLayoutService? service = null, CancellationToken ct = default);
}

public static class SmartArtShapeCollectionExtensions        // factory listed by [09]
{
    public static SmartArtFrame AddSmartArt(this ShapeCollection shapes, Rect2D bounds,
        SmartArtLayout layout = SmartArtLayout.BasicBlockList, SmartArtCreateOptions? options = null);
    public static SmartArtFrame AddSmartArt(this ShapeCollection shapes, Rect2D bounds,
        LayoutDefinition layout, SmartArtCreateOptions? options = null);
}

public sealed record SmartArtCreateOptions
{
    public SmartArtColorStyle ColorStyle { get; init; } = SmartArtColorStyle.ColoredFillAccent1;   // colors/accent1_2
    public SmartArtQuickStyle QuickStyle { get; init; } = SmartArtQuickStyle.SimpleFill;           // quickstyle/simple1
    public IReadOnlyList<SmartArtNodeSpec>? Nodes { get; init; }   // null: the layout's default node count, empty text
    public bool Reversed { get; init; }
    public SmartArtLibrary? Library { get; init; }                 // null: SmartArtLibrary.BuiltIn
}

public sealed record SmartArtNodeSpec(string? Text, IReadOnlyList<SmartArtNodeSpec>? Children = null,
    bool IsAssistant = false, SmartArtNodeKey? Key = null);       // Key matches an existing node in SetNodes

public sealed class SmartArtDiagram
{
    public SmartArtNode Document { get; }                          // the doc point, Level 0, never removed
    public IReadOnlyList<SmartArtNode> Nodes { get; }              // top-level nodes in sibling order
    public IReadOnlyList<SmartArtNode> GetAllNodes();              // pre-order, excluding Document
    public SmartArtNode? FindNode(SmartArtNodeKey key);
    public SmartArtNode? FindNodeByModelId(string modelId);

    public SmartArtLayout Layout { get; }                          // built-in identity, or Custom
    public SmartArtColorStyle? ColorStyle { get; }                 // null when the colors definition is not built-in
    public SmartArtQuickStyle? QuickStyle { get; }                 // null when the quick style is not built-in
    public LayoutDefinition LayoutDefinition { get; }
    public ColorsDefinition ColorsDefinition { get; }
    public QuickStyleDefinition QuickStyleDefinition { get; }
    public bool IsReversed { get; }                                // dir = rev on the root presentation point
    public SmartArtBackground Background { get; }                  // dgm:bg fill and effects, dgm:whole line and effects
    public SmartArtDrawing? Drawing { get; }                       // cached dsp drawing, null when absent
    public SmartArtDrawingState DrawingState { get; }              // Fresh, Stale, Absent
    public SmartArtDataModel Data { get; }                         // advanced: raw points and connections

    public SmartArtNode AddNode(string? text = null);
    public SmartArtNode InsertNode(int position, string? text = null);
    public void RemoveNode(SmartArtNode node, NodeRemoval removal = NodeRemoval.DeleteSubtree);
    public void SetNodes(IReadOnlyList<SmartArtNodeSpec> nodes);   // replace the tree, keeping matched nodes' formatting
    public void SetLayout(SmartArtLayout layout, LayoutChangeOptions? options = null);
    public void SetLayout(LayoutDefinition definition, LayoutChangeOptions? options = null);
    public void SetColorStyle(SmartArtColorStyle style);
    public void SetColors(ColorsDefinition definition);
    public void SetQuickStyle(SmartArtQuickStyle style);
    public void SetQuickStyle(QuickStyleDefinition definition);
    public void SetReversed(bool reversed);
    public void RefreshDrawing(ISmartArtLayoutService service, CancellationToken ct = default);
}

public enum SmartArtDrawingState { Fresh, Stale, Absent }
public enum NodeRemoval { DeleteSubtree, PromoteChildren }
public sealed record LayoutChangeOptions(bool KeepNodeFormatting = true, SmartArtLibrary? Library = null);

public enum SmartArtNodeKind { Document, Node, Assistant }

public readonly record struct SmartArtNodeKey(long Value);       // non-negative; formatted as digits in refs

public sealed class SmartArtNode
{
    public SmartArtNodeKey Key { get; }
    public string ModelId { get; }                                 // dgm:pt@modelId as written (integer or GUID)
    public SmartArtNodeKind Kind { get; }
    public SmartArtDiagram Diagram { get; }
    public SmartArtNode? ParentNode { get; }                       // null for Document
    public IReadOnlyList<SmartArtNode> Children { get; }
    public int Level { get; }                                      // 0 Document, 1 top level, …
    public int Position { get; }                                   // zero-based among siblings
    public bool IsAssistant { get; }
    public TextBody Text { get; }                                  // [11]; an empty body when dgm:t is absent
    public bool IsHidden { get; }                                  // the current layout shows no shape for it (6.4)
    public SmartArtNodeFormat Format { get; }                      // overrides on the node's presentation points
    public SmartArtNodePicture? Picture { get; }                   // picture layouts: image of the node's picture shape
    public OrgChartBranchStyle? BranchStyle { get; }               // declared hierBranch; null inherits
    public OrgChartBranchStyle GetEffectiveBranchStyle();
    public SmartArtTransition ParentTransition { get; }            // parTrans point (advanced)
    public SmartArtTransition SiblingTransition { get; }           // sibTrans point (advanced)
    public IReadOnlyList<SmartArtDrawingShape> GetDrawingShapes(); // shapes showing this node in the cached drawing

    public SmartArtNode AddChild(string? text = null);
    public SmartArtNode InsertChild(int position, string? text = null);
    public void MoveTo(SmartArtNode? newParent, int position);     // null newParent: top level
    public bool MoveUp();                                          // false when already first
    public bool MoveDown();                                        // false when already last
    public void Promote();
    public void Demote();
    public void SetAssistant(bool isAssistant);
    public void SetText(string text);                              // '\n' separates paragraphs
    public void SetPicture(PresentationImage image);               // from Presentation.Images ([14]); picture layouts only
    public void SetBranchStyle(OrgChartBranchStyle? style);
    public void Remove(NodeRemoval removal = NodeRemoval.DeleteSubtree);
}

public sealed class SmartArtNodeFormat
{
    public SmartArtShapeFormat Primary { get; }                    // the node's main shape (section 6.6)
    public IReadOnlyList<SmartArtShapeFormat> Shapes { get; }      // one per presentation point of the node
    public SmartArtShapeFormat? GetShape(string presentationName); // prSet@presName, for bullets, accents, pictures
    public bool HasOverrides { get; }
    public void Reset();                                           // remove every override of this node
}

public sealed class SmartArtShapeFormat
{
    public string PresentationName { get; }                        // prSet@presName
    public string? StyleLabel { get; }                             // prSet@presStyleLbl
    public Fill? Fill { get; set; }                                // [10] types; null inherits (6.5)
    public LineProperties? Line { get; set; }
    public EffectProperties? Effects { get; set; }
    public Scene3D? Scene3D { get; set; }
    public Shape3D? Shape3D { get; set; }
    public ShapeGeometry? Geometry { get; }                        // a:prstGeom or a:custGeom override
    public void SetGeometry(PresetShape preset);
    public void ClearGeometry();
    public CustomPlacement Placement { get; set; }                 // prSet cust* attributes (6.6)
    public SmartArtEffectiveFormat GetEffective();                 // shape and text, with source levels (6.5)
}

public sealed record CustomPlacement(
    Length? SizeX, Length? SizeY, Ratio? ScaleX, Ratio? ScaleY,     // custSzX/Y, custScaleX/Y
    Ratio? LinearFactorX, Ratio? LinearFactorY,                     // custLinFactX/Y
    Ratio? NeighborFactorX, Ratio? NeighborFactorY,                 // custLinFactNeighborX/Y
    Ratio? RadialScale, Ratio? RadialIncrement,                     // custRadScaleRad/Inc
    Angle? Angle, bool? FlipHorizontal, bool? FlipVertical,         // custAng, custFlipHor, custFlipVert
    bool? CustomText);                                              // custT: text size fixed by the user

public enum OrgChartBranchStyle { Standard, BothHanging, LeftHanging, RightHanging, Initial }
```

`Fill`, `Line`, `Effects`, `Scene3D` and `Shape3D` are the [10] values; null means "inherit from the style chain" (section 6.5). `SetPicture` and `Picture` use the image types of [14](14-pictures-imaging.md).

### 3.5 Definition models

Definitions are immutable after load. Callers build new ones with `LayoutDefinitionBuilder` (advanced) or take them from the library.

```csharp
public sealed class LayoutDefinition
{
    public string UniqueId { get; }                     // dgm:layoutDef@uniqueId
    public string? MinVersion { get; }                  // @minVer
    public string? DefaultStyle { get; }                // @defStyle
    public IReadOnlyList<LocalizedText> Titles { get; } // dgm:title (@lang, @val)
    public IReadOnlyList<LocalizedText> Descriptions { get; }
    public IReadOnlyList<DefinitionCategory> Categories { get; }   // dgm:cat (@type, @pri)
    public SampleDataModel? SampleData { get; }         // dgm:sampData; StyleData and ColorData alike
    public SampleDataModel? StyleData { get; }
    public SampleDataModel? ColorData { get; }
    public LayoutNode Root { get; }
    public bool IsBuiltIn { get; }                      // UniqueId is in the identity table
    public DefinitionValidationResult Validate();
}

[ModelHierarchy] public abstract class LayoutElement { }  // children of layoutNode, forEach, if, else
public sealed class LayoutNode : LayoutElement
{
    public string Name { get; }                          // @name ("" when absent)
    public string? StyleLabel { get; }                   // @styleLbl
    public ChildOrder ChildOrder { get; }                // @chOrder: Bottom (default), Top
    public string? MoveWith { get; }                     // @moveWith
    public IReadOnlyList<LayoutElement> Children { get; }// document order
}
public sealed class AlgorithmElement : LayoutElement
{
    public AlgorithmType Type { get; }                   // composite, conn, cycle, hierChild, hierRoot, pyra, lin, sp, tx, snake
    public uint Revision { get; }                        // @rev, revision number of the algorithm
    public IReadOnlyList<AlgorithmParameter> Parameters { get; }
}
public readonly record struct AlgorithmParameter(ParameterId Id, string Value);   // typed accessors per §6.8
public sealed class ShapeElement : LayoutElement
{
    public string Type { get; }                          // preset name, "none" or "conn"
    public Angle Rotation { get; }                       // @rot (degrees in the file)
    public int ZOrderOffset { get; }                     // @zOrderOff
    public bool HideGeometry { get; }                    // @hideGeom
    public bool LockTextEntry { get; }                   // @lkTxEntry
    public bool PicturePlaceholder { get; }              // @blipPhldr
    public string? BlipRelationshipId { get; }           // @r:blip
    public IReadOnlyList<ShapeAdjustment> Adjustments { get; }   // dgm:adj (@idx 1-based, @val)
}
public sealed class PresentationOfElement : LayoutElement { public Iteration Iteration { get; } }
public sealed class ForEachElement : LayoutElement
{
    public string? Name { get; }                         // @name
    public string? Ref { get; }                          // @ref: reuse a named forEach
    public Iteration Iteration { get; }
    public IReadOnlyList<LayoutElement> Children { get; }
}
public sealed class ChooseElement : LayoutElement
{
    public string? Name { get; }
    public IReadOnlyList<IfElement> Branches { get; }    // dgm:if in order
    public ElseElement? Else { get; }
}
public sealed class IfElement
{
    public string? Name { get; }
    public Iteration Iteration { get; }                  // selects the points the function looks at
    public FunctionType Function { get; }                // cnt, pos, revPos, posEven, posOdd, var, depth, maxDepth
    public LayoutVariableKind? Argument { get; }         // @arg, for var
    public FunctionOperator Operator { get; }            // equ, neq, gt, lt, gte, lte
    public string Value { get; }                         // @val (integer, boolean or token)
    public IReadOnlyList<LayoutElement> Children { get; }
}
public sealed class ElseElement { public string? Name { get; } public IReadOnlyList<LayoutElement> Children { get; } }
public sealed class ConstraintListElement : LayoutElement { public IReadOnlyList<Constraint> Constraints { get; } }
public sealed class RuleListElement : LayoutElement { public IReadOnlyList<Rule> Rules { get; } }
public sealed class VariableListElement : LayoutElement { public LayoutVariables Variables { get; } }

public readonly record struct Iteration(                 // list-valued attributes, one entry per step (6.3)
    IReadOnlyList<AxisType> Axis, IReadOnlyList<ElementTypeFilter> PointType,
    IReadOnlyList<bool> HideLastTransition, IReadOnlyList<int> Start,
    IReadOnlyList<int> Count, IReadOnlyList<int> Step);

public sealed record Constraint(
    ConstraintType Type, ConstraintRelationship For, string? ForName, ElementTypeFilter PointType,
    ConstraintType ReferenceType, ConstraintRelationship ReferenceFor, string? ReferenceForName,
    ElementTypeFilter ReferencePointType, BoolOperator Operator, double Value, double Factor);

public sealed record Rule(
    ConstraintType Type, ConstraintRelationship For, string? ForName, ElementTypeFilter PointType,
    double Value, double Factor, double Max);            // NaN when absent

public sealed record LayoutVariables(
    bool? OrgChart, int? ChildMax, int? ChildPreferred, bool? BulletEnabled,
    LayoutDirection? Direction, OrgChartBranchStyle? HierarchyBranch,
    AnimateOne? AnimateOne, AnimateLevel? AnimateLevel, ResizeHandles? ResizeHandles);

public sealed class ColorsDefinition
{
    public string UniqueId { get; }
    public string? MinVersion { get; }
    public IReadOnlyList<LocalizedText> Titles { get; }
    public IReadOnlyList<LocalizedText> Descriptions { get; }
    public IReadOnlyList<DefinitionCategory> Categories { get; }
    public IReadOnlyList<ColorStyleLabel> Labels { get; }
    public ColorStyleLabel? GetLabel(string name);
}
public sealed class ColorStyleLabel
{
    public string Name { get; }
    public ColorList Fill { get; }        // fillClrLst
    public ColorList Line { get; }        // linClrLst
    public ColorList Effect { get; }      // effectClrLst
    public ColorList TextLine { get; }    // txLinClrLst
    public ColorList TextFill { get; }    // txFillClrLst
    public ColorList TextEffect { get; }  // txEffectClrLst
}
public sealed record ColorList(ColorApplicationMethod Method, HueDirection HueDirection, IReadOnlyList<ColorSpec> Colors)
{
    public bool IsDeclared { get; init; }   // false for a list that the label does not have; true by default
}
public enum ColorApplicationMethod { Span, Cycle, Repeat, Unknown }
public enum HueDirection { Clockwise, CounterClockwise, Unknown }

public sealed class QuickStyleDefinition
{
    public string UniqueId { get; }
    public string? MinVersion { get; }
    public IReadOnlyList<LocalizedText> Titles { get; }
    public IReadOnlyList<LocalizedText> Descriptions { get; }
    public IReadOnlyList<DefinitionCategory> Categories { get; }
    public Scene3D? Scene { get; }                        // definition-level dgm:scene3d
    public IReadOnlyList<QuickStyleLabel> Labels { get; }
    public QuickStyleLabel? GetLabel(string name);
}
public sealed record QuickStyleLabel(string Name, Scene3D? Scene, Shape3D? Shape3D,
    Text3DSpec? TextProperties, ShapeStyleReference? Style);   // dgm:scene3d, dgm:sp3d, dgm:txPr, dgm:style
```

`ColorSpec`, `Scene3D`, `Shape3D`, `Text3DSpec` and `ShapeStyleReference` are the [08] and [10] types for `EG_ColorChoice`, `a:scene3d`, `a:sp3d`, `a:sp3d`/`a:flatTx` and `a:style`. Every enumeration has an `Unknown` member that keeps the raw token for round-trip (01 §6.2).

### 3.6 Node keys

Element refs ([38](38-ai-agent-interface.md) §4.1) address nodes with `node:` followed by digits, but `ST_ModelId` values are either integers or GUIDs (`{8A3C…}`). PowerSharp derives a node key per diagram:

1. If the model ID is a decimal integer in 0…2,147,483,647, the key is that integer.
2. Otherwise the key is `1,000,000,000 + (XxHash32(UTF-8 of the model ID as written, upper-cased) mod 1,000,000,000)`.
3. Collisions are resolved in `ptLst` order: a later node whose key is taken uses the next free value upward.

Keys do not depend on node order, so they survive edits, saves and reloads as long as the model ID is unchanged. PowerSharp assigns new nodes GUID model IDs derived deterministically from the presentation's ID seed (constraint C8), as PowerPoint does for new points, so their keys follow rule 2. The document point has no key and is addressed by the frame ref itself.

### 3.7 Cached drawing model

```csharp
public sealed class SmartArtDrawing
{
    public IReadOnlyList<SmartArtDrawingShape> Shapes { get; }   // dsp:sp in z-order; dsp:grpSp children flattened
    public PreservedContent? GroupProperties { get; }            // dsp:grpSpPr, dsp:nvGrpSpPr payloads
}

public sealed class SmartArtDrawingShape
{
    public string ModelId { get; }                // dsp:sp@modelId = model ID of a presentation point
    public SmartArtNode? Node { get; }            // data node reached through presOf, or null (decoration)
    public string Name { get; }                   // dsp:cNvPr@name
    public Transform2D Transform { get; }         // frame-relative EMU, rotation and flips
    public ShapeGeometry Geometry { get; }        // [09]
    public ShapeProperties Properties { get; }    // spPr content ([10])
    public ShapeStyleReference? Style { get; }    // dsp:style
    public TextBody? Text { get; }                // dsp:txBody, a copy of the node text with fitted sizes
    public Transform2D? TextTransform { get; }    // dsp:txXfrm
}
```

The drawing is a cache. Editing goes through the data model; `SmartArtDrawingShape` has no setters; its text and style are nodes that can be changed, which section 6.9 writes while the drawing is fresh. Setting a drawing shape's preset type in the typed API is done with `SmartArtShapeFormat.SetGeometry` on the presentation point it shows.

### 3.8 Built-in identity tables

Colors definitions (`urn:microsoft.com/office/officeart/2005/8/colors/<name>`):

| `SmartArtColorStyle` members | Identifier names |
|---|---|
| `Dark1Outline`, `Dark2Outline`, `DarkFill` | `accent0_1`, `accent0_2`, `accent0_3` |
| `ColorfulAccentColors`, `ColorfulAccentColors2To3`, `ColorfulAccentColors3To4`, `ColorfulAccentColors4To5`, `ColorfulAccentColors5To6` | `colorful1`, `colorful2`, `colorful3`, `colorful4`, `colorful5` |
| `ColoredOutlineAccentN`, `ColoredFillAccentN`, `GradientRangeAccentN`, `GradientLoopAccentN`, `TransparentGradientRangeAccentN` for N = 1…6 | `accentN_1`, `accentN_2`, `accentN_3`, `accentN_4`, `accentN_5` |

Quick-style definitions (`urn:microsoft.com/office/officeart/2005/8/quickstyle/<name>`):

| `SmartArtQuickStyle` members | Identifier names |
|---|---|
| `SimpleFill`, `WhiteOutline`, `SubtleEffect`, `ModerateEffect`, `IntenseEffect` | `simple1`, `simple2`, `simple3`, `simple4`, `simple5` |
| `Polished`, `Inset`, `Cartoon`, `Powder`, `BrickScene`, `FlatScene`, `MetallicScene`, `SunsetScene`, `BirdsEyeScene` | `3d1`, `3d2`, `3d3`, `3d4`, `3d5`, `3d6`, `3d7`, `3d8`, `3d9` |

Layout definitions use `urn:microsoft.com/office/officeart/2005/8/layout/<name>`. The spec fixes only the entries below; E18 compiles the full 135-row table (`src/PowerSharp/SmartArt/Library/layouts.json`) by asking PowerPoint: for a candidate identifier it reports the title, the category and the identifier of the layout it uses (`tools/SmartArtIdentity`, `corpus/smartart/identity/observations.json`). PowerPoint 16.0 build 20625 has eleven more layouts than the 135 of the inventory; they have no member and are identified as `Custom`. That build does not know the quick style `3d8` (`SunsetScene`) and draws `simple1` for it, so the member has an identifier and no definition.

PowerPoint adds `#` and a number to the identifier of a definition that differs from its own text, so a deck with a library definition comes back from PowerPoint with, for example, `default#1`. Identification ignores such a suffix.

| `SmartArtLayout` member | Identifier name | Priority |
|---|---|---|
| `BasicBlockList` | `default` | P0 |
| `VerticalBulletList` | `vList2` | P0 |
| `BasicProcess` | `process1` | P0 |
| `BasicCycle` | `cycle2` | P0 |
| `OrganizationChart` | `orgChart1` | P0 |
| `Hierarchy` | `hierarchy1` | P0 |
| `BasicRadial` | `radial1` | P1 |
| `BasicVenn` | `venn1` | P0 |
| `BasicPyramid` | `pyramid1` | P0 |

Identity table schema (one JSON object per layout): `member` (the `SmartArtLayout` name), `uniqueId`, `title` (English gallery title), `categories` (list of `dgm:cat@type` with `pri`; `pri` is null, because PowerPoint reports only the first category and no order), `priority` (P0–P3), `defaultNodeCount`, `recommendedMaxNodes`, `displayedDepth` (levels the layout shows; 0 = unlimited), `supportsAssistants`, `pictureShapes` (number of picture placeholders per node), `textCapacity`, `primaryClass` and `supportedClasses` (recommendation inputs, section 6.13), `definition` (resource path or null while unauthored), `source` (the observation file it was compiled from) and `status` (`identified`, `authored`, `verified`; a definition is `authored` when PowerPoint lays the oracle cases out with it as with its own, and `verified` when our engine does). `styles.json` lists the color and quick styles with `member`, `uniqueId`, `title`, `category`, `definition`, `source` and `status`; the status `unconfirmed` means that no PowerPoint at hand knows the identifier.

1.0 subset. P0 (10 layouts): `BasicBlockList`, `VerticalBulletList`, `BasicProcess`, `BasicChevronProcess`, `BasicCycle`, `OrganizationChart`, `Hierarchy`, `BasicVenn`, `BasicPyramid`, `BasicMatrix`. P1 (22 layouts): `HorizontalBulletList`, `StackedList`, `VerticalBoxList`, `LinedList`, `TableList`, `AccentProcess`, `ContinuousBlockProcess`, `StepUpProcess`, `BasicBendingProcess`, `VerticalProcess`, `BasicTimeline`, `TextCycle`, `BasicRadial`, `NameAndTitleOrganizationChart`, `HorizontalHierarchy`, `HierarchyList`, `LinearVenn`, `BasicTarget`, `TitledMatrix`, `InvertedPyramid`, `PictureCaptionList`, `CaptionedPictures`. All other layouts are P2 unless the identity table raises them. All 38 color styles and 14 quick styles are P1.

### 3.9 Enumerations

- `SmartArtLayout`: 136 members, the 135 built-in layouts plus `Custom` (any definition whose unique ID is not in the identity table). Member names follow the gallery titles in PascalCase with spelling corrected where the research inventory differs (`NameAndTitleOrganizationChart`, `PlusAndMinus`).
- `SmartArtColorStyle` (38 members) and `SmartArtQuickStyle` (14 members) as in section 3.8 (`IntenseEffect`, not `IntenceEffect`).
- `OrgChartBranchStyle`: `Standard` (`std`), `BothHanging` (`hang`), `LeftHanging` (`l`), `RightHanging` (`r`), `Initial` (`init`).
- Definition enums mirror the §21.4 simple types listed in section 2, each with `Unknown`.

### 3.10 Library and layout service

```csharp
public sealed class SmartArtLibrary                                   // immutable; no global mutable state (01 §7)
{
    public static SmartArtLibrary BuiltIn { get; }
    public IReadOnlyList<SmartArtLayoutInfo> Layouts { get; }
    public IReadOnlyList<SmartArtStyleInfo> ColorStyles { get; }
    public IReadOnlyList<SmartArtStyleInfo> QuickStyles { get; }
    public bool TryGetLayout(SmartArtLayout layout, [NotNullWhen(true)] out LayoutDefinition? definition);
    public bool TryGetLayout(string uniqueId, [NotNullWhen(true)] out LayoutDefinition? definition);   // also finds what With added
    public bool TryGetColors(SmartArtColorStyle style, [NotNullWhen(true)] out ColorsDefinition? definition);
    public bool TryGetQuickStyle(SmartArtQuickStyle style, [NotNullWhen(true)] out QuickStyleDefinition? definition);
    public SmartArtLayout IdentifyLayout(string uniqueId);            // Custom when unknown
    public SmartArtColorStyle? IdentifyColors(string uniqueId);
    public SmartArtQuickStyle? IdentifyQuickStyle(string uniqueId);
    public SmartArtLibrary With(LayoutDefinition custom);              // caller additions, returns a new library
}

public sealed record SmartArtLayoutInfo(SmartArtLayout Layout, string UniqueId, string Title,
    SmartArtCategory Category, string Priority, int DefaultNodeCount, int RecommendedMaxNodes,
    int DisplayedDepth, bool SupportsAssistants, int PictureShapes, bool IsAvailable);
public sealed record SmartArtStyleInfo(string Name, string UniqueId, string Title, string Category, bool IsAvailable);
public enum SmartArtCategory { List, Process, Cycle, Hierarchy, Relationship, Matrix, Pyramid, Picture, Other }   // Other: custom layouts only

// ISmartArtLayoutService is declared by the document core (01 §3.2, T01.09.03); this chapter fixes its members.
public interface ISmartArtLayoutService
{
    SmartArtLayoutResult Layout(SmartArtFrame frame, SmartArtLayoutRequest request, CancellationToken ct);
}
public sealed record SmartArtLayoutRequest(bool ProduceDrawing = true, bool ReportFit = true);   // S18.32 adds Trace (4.17)
public sealed record SmartArtLayoutResult(SmartArtDrawing Drawing, IReadOnlyList<SmartArtFitReport> Fit,
    IReadOnlyList<Diagnostic> Diagnostics);                               // S18.32 adds Trace
public sealed record SmartArtFitReport(SmartArtNodeKey? Node, string PresentationName, float FontSizePt,
    bool Overflows, float OverflowPt);
```

### 3.11 Enhancement APIs

```csharp
// Layout recommendation (section 6.13)
public sealed record LayoutRecommendationOptions(SmartArtCategory? Category = null, int MaxResults = 3,
    bool AllowHiddenNodes = false);
public sealed record LayoutRecommendation(SmartArtLayout Layout, double Score, int HiddenNodes,
    IReadOnlyList<string> Reasons);
//   SmartArtLibrary.RecommendLayouts(IReadOnlyList<SmartArtNodeSpec> nodes, LayoutRecommendationOptions? options)
//   ShapeCollection.AddSmartArt(LengthRect bounds, IReadOnlyList<SmartArtNodeSpec> nodes, LayoutRecommendationOptions auto)
//   SmartArtDiagram.SetLayoutAutomatically(LayoutRecommendationOptions? options) -> LayoutRecommendation

// Outline and bullet conversions (section 6.14)
//   SmartArtNodeSpec.ParseOutline(string text) -> IReadOnlyList<SmartArtNodeSpec>
//   AutoShape.ConvertTextToSmartArt(SmartArtLayout? layout, SmartArtCreateOptions? options) -> SmartArtFrame  (null layout: recommend)
//   SmartArtFrame.ConvertToText(ConvertToTextOptions? options) -> AutoShape
public sealed record ConvertToTextOptions(bool IncludeHiddenNodes = false, bool Bullets = true);

// Accessible summaries (section 6.15)
public sealed record AccessibleSummaryOptions(int MaxAltTextLength = 250, SummaryTemplates? Templates = null);
public sealed record SmartArtAccessibleSummary(string AltTextCandidate, string ReadingOrderText,
    SmartArtCategory Category, int VisibleNodeCount);
//   SmartArtDiagram.GetAccessibleSummary(AccessibleSummaryOptions? options)
public enum SmartArtTagging { Figure, StructuredList }               // tagged-output mode, RenderOptions

// Explainable layout trace (section 6.16)
public sealed record SmartArtLayoutTrace(IReadOnlyList<SmartArtTraceEntry> Entries,
    IReadOnlyList<HiddenNodeExplanation> HiddenNodes);
public sealed record SmartArtTraceEntry(string PresentationName, SmartArtNodeKey? Node, TraceStep Step,
    string ElementPath, string Detail);                              // Step: Constraint, Rule, FontFit, FrameFit, Fallback
public sealed record HiddenNodeExplanation(SmartArtNodeKey Node, HiddenReason Reason, string ElementPath);
public enum HiddenReason { DepthNotShown, TypeFiltered, CountLimited, ConditionExcluded }
```

## 4. Functional requirements

### 4.1 Frame and diagram

| ID | Requirement | Pri | MS | Verify |
|---|---|---|---|---|
| FR-SMA-001 | A `p:graphicFrame` whose `a:graphicData@uri` is `http://schemas.openxmlformats.org/drawingml/2006/diagram` MUST load as a `SmartArtFrame` holding exactly one `SmartArtDiagram`; frame name, alt text, decorative flag, locks and transform MUST follow [09]. | P0 | M4 | U |
| FR-SMA-002 | `SmartArtDiagram.Layout`, `ColorStyle` and `QuickStyle` MUST report the built-in identity when the definition's `uniqueId` is in the identity table, and `SmartArtLayout.Custom` or `null` otherwise. | P0 | M4 | U |
| FR-SMA-003 | The diagram MUST keep the layout, colors and quick-style definitions read from the package and MUST NOT replace them with library copies unless a `Set…` method is called. | P0 | M4 | R |
| FR-SMA-004 | `IsReversed` MUST read and `SetReversed` MUST write the `dir` layout variable on the root presentation point's `dgm:presLayoutVars`, or read that of the root layout node when the point has none; setting `false` MUST leave the variable without a value (`<dgm:dir/>`, as PowerPoint writes the default) instead of writing `norm`. The first write MUST copy the other variables of the root layout node to the point. | P1 | M4 | U |
| FR-SMA-005 | `Background` MUST expose `dgm:bg` (fill and effects) and `dgm:whole` (line and effects) with the [10] format types, and edits to them MUST mark the drawing stale. | P1 | M4 | R |
| FR-SMA-006 | `DrawingState` MUST be `Fresh` after load when a drawing part is present, `Absent` when none is, and MUST become `Stale` on any change listed in section 6.9. | P0 | M4 | U |
| FR-SMA-007 | `AddSmartArt` MUST create the frame, library copies of the layout, colors (`accent1_2` unless options say otherwise) and quick style (`simple1` unless options say otherwise), a document point whose property set names them, and either the given nodes or `defaultNodeCount` empty nodes from the identity table. | P0 | M4 | U |
| FR-SMA-008 | A SmartArt frame loaded and saved without edits MUST round-trip with no semantic XML difference in the graphic frame and the five parts, and unchanged parts MUST stay eligible for verbatim copy (FR-ARC-050 in [01]). | P0 | M4 | R |
| FR-SMA-009 | SmartArt frames MUST be supported in the shape trees of slides, slide layouts, slide masters and notes slides, and inside group shapes. | P1 | M4 | R |
| FR-SMA-010 | Model IDs of every point and connection read from the file MUST be preserved on save in their textual form (integer, or braced GUID with its letter case). | P0 | M4 | R |

### 4.2 Nodes and data model

| ID | Requirement | Pri | MS | Verify |
|---|---|---|---|---|
| FR-SMA-020 | `SmartArtDiagram.Data` MUST expose every point (`doc`, `node`, `asst`, `parTrans`, `sibTrans`, `pres`) and connection (`parOf`, `presOf`, `presParOf`, `unknownRelationship`) with all attributes as a read-only advanced API. | P1 | M4 | U |
| FR-SMA-021 | The node tree MUST be built from `parOf` connections rooted at the document point, with children ordered by `srcOrd` and ties broken by `cxnLst` order. | P0 | M4 | U |
| FR-SMA-022 | Each node MUST expose `ModelId`, `Key`, `Kind`, `ParentNode`, `Children`, `Level` (document 0, top level 1) and `Position` (zero-based sibling index). | P0 | M4 | U |
| FR-SMA-023 | `GetAllNodes` MUST return all nodes and assistants in pre-order (parent before children, siblings in order), excluding the document point. | P0 | M4 | U |
| FR-SMA-024 | `SmartArtNode.Text` MUST be a [11] `TextBody` backed by the data point's `dgm:t`; a node without `dgm:t` MUST expose an empty body and MUST NOT gain a `dgm:t` element on save unless text was set. | P0 | M4 | R |
| FR-SMA-025 | Node keys MUST follow section 3.6 and MUST be identical after save and reload for every node whose model ID is unchanged. | P0 | M4 | U |
| FR-SMA-026 | New points and connections MUST receive braced upper-case GUID model IDs generated deterministically from the presentation ID seed and a per-diagram counter, never from randomness or the clock. | P0 | M4 | R |
| FR-SMA-027 | `FindNode(key)` and `FindNodeByModelId(modelId)` MUST return the node or `null`, in constant time after the first call per diagram version. | P1 | M4 | U |
| FR-SMA-028 | Transition points MUST be exposed through `ParentTransition` and `SiblingTransition` with their text and formatting, and their content MUST round-trip. | P2 | M4 | R |
| FR-SMA-029 | `GetDrawingShapes` MUST return the cached drawing shapes whose `modelId` is a presentation point reached from the node by `presOf`, in z-order, even when the drawing is stale (callers check `DrawingState`), and an empty list when it is absent. | P1 | M4 | U |
| FR-SMA-030 | `Picture` and `SetPicture` MUST read and write the blip fill of the node's picture presentation point (one whose layout node shape has `blipPhldr` true), storing the image through [14] and the data part's relationships. | P1 | M4 | U |
| FR-SMA-031 | Hyperlinks, fields and language tags in node text MUST behave as in [11], with hyperlink relationships owned by the data part. | P1 | M4 | R |
| FR-SMA-032 | The data model, points, connections, the three definitions and drawing shapes MUST expose their extension-list entries as `ExtensionPayload` items (URI, namespace declarations, raw XML), including Microsoft 365 diagram extensions newer than the revisions recorded under ADR-0008 that PowerSharp does not interpret, and MUST re-emit them unchanged at their anchors. The model lists them as `Extensions` of the data model, points, connections, the three definitions, layout elements and drawing shapes. The link to the drawing (`dsp:dataModelExt`) is not listed, because each save makes it anew. An extension that is written from the model declares the prefixes of its own names; a part that was not changed is copied byte for byte. | P0 | M4 | R |

### 4.3 Node and diagram editing

| ID | Requirement | Pri | MS | Verify |
|---|---|---|---|---|
| FR-SMA-040 | `AddNode`, `InsertNode`, `AddChild` and `InsertChild` MUST create a node point, a `parOf` connection with the right `srcOrd`, one `parTrans` and one `sibTrans` point, and renumber the siblings' `srcOrd` to 0…n−1. | P0 | M4 | U |
| FR-SMA-041 | Insert positions MUST be in 0…`Children.Count`; other values MUST throw `ArgumentOutOfRangeException` stating the valid range. | P0 | M4 | U |
| FR-SMA-042 | `Remove(DeleteSubtree)` MUST remove the node, its descendants, their `parOf` connections and transition points, and every presentation point and `presOf` or `presParOf` connection that refers only to removed points. | P0 | M4 | U |
| FR-SMA-043 | `Remove(PromoteChildren)` MUST remove only the node and attach its children, in order, to the node's parent at the node's former position. | P1 | M4 | U |
| FR-SMA-044 | `MoveTo(newParent, position)` MUST move the node with its subtree and MUST throw `InvalidOperationException` when `newParent` is the node itself or one of its descendants. | P1 | M4 | U |
| FR-SMA-045 | `MoveUp` and `MoveDown` MUST swap the node with its previous or next sibling and MUST return `false` without changing anything at the first or last position. | P1 | M4 | U |
| FR-SMA-046 | `Promote` MUST move a node of level 2 or deeper to its grandparent directly after its former parent and MUST make its following siblings its last children in order (outline semantics, section 6.2); promoting a top-level node MUST throw `InvalidOperationException`. | P1 | M4 | U |
| FR-SMA-047 | `Demote` MUST make the node the last child of its previous sibling, keeping its own subtree; demoting a node without a previous sibling MUST throw `InvalidOperationException`. | P1 | M4 | U |
| FR-SMA-048 | `SetAssistant` MUST change the point type between `node` and `asst` and keep the model ID, key, text and overrides. | P1 | M4 | U |
| FR-SMA-049 | `SetText` MUST replace the node's paragraphs with one paragraph per `\n`-separated line, each holding one run with the first existing run's properties, and MUST NOT change `custT`. | P0 | M4 | U |
| FR-SMA-050 | Every edit MUST mark the presentation tree and the drawing stale, and MUST leave the points, presentation points and overrides of untouched nodes unchanged on save. | P0 | M4 | R |
| FR-SMA-051 | Removing every node MUST be allowed and MUST leave a valid diagram holding only the document point. | P2 | M4 | U |
| FR-SMA-052 | `SetNodes` MUST replace the node tree with the given specs, reusing existing nodes whose `Key` is given (keeping model IDs and overrides) and creating the rest. A node that is used again with the same text MUST keep the formatting of each of its runs. A key that is given twice or names no node MUST throw `ArgumentException` before anything changes. | P1 | M4 | U |
| FR-SMA-053 | Each typed edit MUST be one model mutation for versioning and history ([01] §6) and MUST behave exactly like the matching operation of section 12 (FR-ARC-090 in [01]). | P0 | M4 | U |
| FR-SMA-054 | `SetLayout` MUST replace the layout definition with the library copy or the given definition, update `loTypeId` and `loCatId` on the document point, rebuild the presentation tree, and keep each override whose presentation name exists in the new layout when `KeepNodeFormatting` is true. | P1 | M4 | U |
| FR-SMA-055 | `SetLayout` MUST keep every node, including nodes the new layout cannot show; those become hidden (FR-SMA-137), not deleted. | P1 | M4 | U |
| FR-SMA-056 | `SetColorStyle` and `SetColors` MUST replace the colors definition and update `csTypeId` and `csCatId`; `SetQuickStyle` MUST replace the quick-style definition and update `qsTypeId` and `qsCatId`. | P1 | M4 | U |
| FR-SMA-057 | Requesting a built-in entry whose definition the library does not ship MUST throw `FeatureNotSupportedException` naming the entry and MUST leave the diagram unchanged. | P1 | M4 | U |

### 4.4 Per-node formatting

| ID | Requirement | Pri | MS | Verify |
|---|---|---|---|---|
| FR-SMA-060 | `SmartArtNodeFormat.Shapes` MUST list one `SmartArtShapeFormat` per presentation point associated with the node by `presOf`, and `Primary` MUST be the one chosen by section 6.6. | P1 | M4 | U |
| FR-SMA-061 | Fill, line, effect and 3D overrides MUST be stored in the presentation point's `dgm:spPr` with the [10] mappings and MUST take precedence over colors-definition and quick-style values. | P1 | M4 | R |
| FR-SMA-062 | `SetGeometry` MUST write an `a:prstGeom` override into the presentation point's `dgm:spPr`, and the layout engine MUST use it instead of the layout node's `dgm:shape@type`. | P1 | M4 | R |
| FR-SMA-063 | `CustomPlacement` MUST read and write the `prSet` attributes `custAng`, `custFlipVert`, `custFlipHor`, `custSzX`, `custSzY`, `custScaleX`, `custScaleY`, `custT`, `custLinFactX`, `custLinFactY`, `custLinFactNeighborX`, `custLinFactNeighborY`, `custRadScaleRad` and `custRadScaleInc`. | P2 | M4 | R |
| FR-SMA-064 | Declaring a font size on node text through [11] MUST set `custT` on the node's presentation points whose algorithm is `tx` (building them first when the node has none) so the layout engine keeps that size (section 6.7). | P1 | M4 | U |
| FR-SMA-065 | `Reset` MUST remove all `dgm:spPr` overrides and `cust*` attributes of the node's presentation points and mark the drawing stale. | P1 | M4 | U |
| FR-SMA-066 | `GetEffective` MUST return the resolved fill, line, effects, 3D and text properties of a node shape with the source level of each (section 6.5). | P1 | M4 | U |

### 4.5 Definition models

| ID | Requirement | Pri | MS | Verify |
|---|---|---|---|---|
| FR-SMA-070 | `LayoutDefinition` MUST represent every child of `dgm:layoutDef` and every layout element (`layoutNode`, `alg`, `shape`, `presOf`, `constrLst`, `ruleLst`, `varLst`, `forEach`, `choose`, `if`, `else`, `extLst`) in document order. | P0 | M4 | U |
| FR-SMA-071 | Iteration attributes (`axis`, `ptType`, `hideLastTrans`, `st`, `cnt`, `step`) MUST be parsed as space-separated lists with one entry per navigation step. | P0 | M4 | U |
| FR-SMA-072 | `AlgorithmElement` MUST expose every `ST_ParameterId` value with a typed accessor per parameter value type, keeping the raw string for unknown values. | P0 | M4 | U |
| FR-SMA-073 | Constraints and rules MUST expose every attribute with the defaults of section 5.3 (constraint `for` = `self`, `op` = `none`, `val` = 0, `fact` = 1; rule `val`, `fact` and `max` = NaN when absent). | P0 | M4 | U |
| FR-SMA-074 | `LayoutVariables` MUST expose all nine variables and distinguish "not declared" from every value. | P0 | M4 | U |
| FR-SMA-075 | Unknown elements, attributes and enumeration tokens in any definition MUST be preserved and re-emitted at their position. | P0 | M4 | R |
| FR-SMA-076 | `ColorsDefinition` and `QuickStyleDefinition` MUST represent every style label with all color lists including `meth` and `hueDir`, and all scene, shape 3D, text 3D and style-reference children. | P0 | M4 | U |
| FR-SMA-077 | Titles and descriptions MUST keep every language variant, and categories MUST keep `type` and `pri`. | P1 | M4 | R |
| FR-SMA-078 | `sampData`, `styleData` and `clrData` MUST be parsed as data models with `useDef` and preserved; the layout engine MUST NOT use them for document content. | P2 | M4 | R |
| FR-SMA-079 | `Validate()` MUST report unresolved `forEach@ref` names, duplicate layout-node names, unknown algorithm types, parameters invalid for their algorithm and constraint references to names that do not exist. | P1 | M4 | U |
| FR-SMA-080 | `LayoutDefinitionBuilder` SHOULD let callers author a custom layout definition in code with the full element vocabulary. The data of the galleries (`sampData`, `styleData`, `clrData`) is built as `useDef="1"` only, and a picture of the definition (`shape/@r:blip`) cannot be given, because it names a relationship of a part. | P2 | M6 | A |

### 4.6 Built-in library

| ID | Requirement | Pri | MS | Verify |
|---|---|---|---|---|
| FR-SMA-090 | The library MUST provide definitions for the 135 built-in layouts, 38 color styles and 14 quick styles, each authored from scratch by the PowerSharp team and checked against PowerPoint by observing files the team creates. | P1 | M4–M7 | M |
| FR-SMA-091 | Library resources MUST NOT contain definition XML copied from Microsoft files; each resource MUST carry a provenance comment (author, date, observation file) and pass the review checklist in `docs/smartart/authoring.md`. | P0 | M4 | M |
| FR-SMA-092 | The identity table MUST follow the schema of section 3.8 and list all 135 built-in layouts with the `uniqueId` observed in team-created PowerPoint files. | P1 | M4 | M |
| FR-SMA-093 | Enum-to-identifier and identifier-to-enum mappings MUST be exact, case-sensitive and bidirectional for every layout, color style and quick style. | P0 | M4 | U |
| FR-SMA-094 | The ten P0 layouts of section 3.8 MUST be authored and verified by M4. | P0 | M4 | V |
| FR-SMA-095 | The 22 P1 layouts of section 3.8 MUST be authored and verified by M4. | P1 | M4 | V |
| FR-SMA-096 | The remaining layouts SHOULD be authored by 1.0 in identity-table priority order. | P2 | M7 | V |
| FR-SMA-097 | Every library definition MUST validate against the ECMA-376 schema, pass `Validate()`, and lay out 1, 3, 7 and 12 sample nodes (and 3 levels where the layout shows them) without warnings. | P1 | M4 | C |
| FR-SMA-098 | Each color style MUST reproduce, per style label, the theme-relative colors (scheme slot, transforms, alpha) observed in PowerPoint for that style, within the color tolerance of TR-SMA-006. | P1 | M4 | V |
| FR-SMA-099 | Each quick style MUST reference the theme style matrix (`lnRef`, `fillRef`, `effectRef`, `fontRef`) and carry the scene and shape 3D settings observed for that style. | P1 | M4 | V |
| FR-SMA-100 | Library definitions MUST be embedded resources parsed lazily on first use and cached as immutable objects that are safe to share across presentations and threads. | P1 | M4 | B |
| FR-SMA-101 | `SmartArtLibrary.Layouts` MUST list every layout with its metadata and `IsAvailable`, so callers and agents can discover what can be created. | P1 | M4 | U |
| FR-SMA-102 | `SmartArtLibrary.With` MUST return a new library that also offers caller-supplied definitions and MUST NOT change `BuiltIn`. | P2 | M6 | U |

### 4.7 Style resolution

| ID | Requirement | Pri | MS | Verify |
|---|---|---|---|---|
| FR-SMA-110 | The effective formatting of an output shape MUST resolve in the order of section 6.5: presentation-point overrides, colors-definition label, quick-style label, theme style matrix, built-in defaults. | P0 | M4 | U |
| FR-SMA-111 | Color lists MUST be applied with the shape's `presStyleIdx` and `presStyleCnt` and the list's `meth` (`span`, `cycle`, `repeat`) as defined in section 6.5. | P0 | M4 | U |
| FR-SMA-112 | `span` and `cycle` interpolation MUST move hue, saturation, luminance and alpha linearly by their signed differences, as section 6.5 defines, and MUST NOT depend on `hueDir`. | P1 | M4 | U |
| FR-SMA-113 | Quick-style `dgm:style` references MUST resolve through the theme style matrix and font scheme ([08]), with the reference color replaced by the colors-definition color where one applies. | P0 | M4 | U |
| FR-SMA-114 | Quick-style `dgm:scene3d`, `dgm:sp3d` and `dgm:txPr` MUST apply to the label's shapes, sharing one scene across the diagram unless the shape's presentation point sets `coherent3DOff`. | P1 | M4 | U |
| FR-SMA-115 | Node text formatting MUST resolve in the order of section 6.5: declared run and paragraph properties, the label's text colors, the quick style's `fontRef`, the fitted size from the layout engine, the theme fonts. | P0 | M4 | U |
| FR-SMA-116 | Scheme colors MUST resolve through the theme and color map of the part that hosts the frame ([08]). | P0 | M4 | U |
| FR-SMA-117 | A style label missing from a colors or quick-style definition MUST fall back to the same family's index-0 label (for example `node0`) and otherwise contribute nothing, reporting PS1810 once per label. A shape whose label, and its family's index-0 label, neither definition has MUST be painted as PowerPoint paints it: fill and line solid black, with the references `lnRef` 2, `fillRef` 1 and the minor font in `lt1` (measured in the drawings that PowerPoint saved: 70 of 127 shapes of 9 team decks, all with the label absent from both definitions, none with a label that is present but empty). | P1 | M4 | U |
| FR-SMA-118 | Effective values MUST come from the shared resolver (FR-ARC-030 in [01]) with source levels `Declared`, `PresentationPoint`, `ColorsDefinition`, `QuickStyle`, `Theme` and `BuiltInDefault`. | P1 | M4 | U |

### 4.8 Presentation tree builder

| ID | Requirement | Pri | MS | Verify |
|---|---|---|---|---|
| FR-SMA-130 | The presentation tree builder MUST live in the document core, MUST NOT need fonts, geometry or `PowerSharp.Rendering`, and MUST be deterministic. | P1 | M4 | U |
| FR-SMA-131 | Starting from the root layout node with the document point as context, each layout-node instance MUST create one presentation point associated with the context point (`presAssocID`) and named by the layout node (`presName`), processing children in document order (section 6.3). | P1 | M4 | U |
| FR-SMA-132 | `forEach` MUST instantiate its children once per point its iteration selects, with that point as context; `forEach@ref` MUST reuse the named `forEach`, and reference cycles MUST stop with PS1811. | P1 | M4 | U |
| FR-SMA-133 | Navigation MUST implement every `ST_AxisType` value (`self`, `ch`, `des`, `desOrSelf`, `par`, `ancst`, `ancstOrSelf`, `followSib`, `precedSib`, `follow`, `preced`, `root`, `none`) over the data model as defined in section 6.3. | P1 | M4 | U |
| FR-SMA-134 | Point filters MUST implement every `ST_ElementType` value (`all`, `doc`, `node`, `norm`, `nonNorm`, `asst`, `nonAsst`, `parTrans`, `pres`, `sibTrans`). | P1 | M4 | U |
| FR-SMA-135 | `st`, `cnt`, `step` and `hideLastTrans` MUST select points as defined in section 6.3, including negative start values counted from the end. | P1 | M4 | U |
| FR-SMA-136 | `choose` MUST evaluate its `if` branches in order with every `ST_FunctionType` (`cnt`, `pos`, `revPos`, `posEven`, `posOdd`, `var`, `depth`, `maxDepth`) and `ST_FunctionOperator` (`equ`, `neq`, `gt`, `lt`, `gte`, `lte`) and instantiate the first true branch, or `else` when none is true. | P1 | M4 | U |
| FR-SMA-137 | A node MUST be hidden when the build shows it in no text shape (section 6.4); `IsHidden` MUST reflect the latest build and trigger a build lazily after edits. | P1 | M4 | U |
| FR-SMA-138 | The effective value of a layout variable for a presentation point MUST be the nearest declaration among it and its ancestors, where at each of them the `presLayoutVars` of the stored presentation point, if there is one, take the place of the whole `varLst` of the layout node. A variable that is declared without `val` has the ECMA-376 default; one that nothing declares is 0. New presentation points MUST get a copy of the `varLst` of their layout node, in schema order, with defaults written without `val`. | P1 | M4 | U |
| FR-SMA-139 | `presOf` MUST associate the points its iteration selects with the current presentation point as section 6.3 defines; those points supply the shape's text and picture. | P1 | M4 | U |
| FR-SMA-140 | The build MUST output presentation points with `presAssocID`, `presName`, `presStyleLbl`, `presStyleIdx` and `presStyleCnt` set, plus `presOf` and `presParOf` connections with `srcOrd` and `destOrd`. | P1 | M4 | R |
| FR-SMA-141 | Existing presentation points matched by (`presAssocID`, `presName`), which one build has once, MUST keep their model IDs, layout variables and overrides; unmatched old presentation points MUST be dropped. | P1 | M4 | R |
| FR-SMA-142 | The build MUST stop at the limits of section 8 with PS1808 and leave the previous presentation tree in place. | P0 | M4 | U |

### 4.9 Layout engine: constraints and rules

| ID | Requirement | Pri | MS | Verify |
|---|---|---|---|---|
| FR-SMA-150 | The layout engine MUST live in `PowerSharp.Rendering`, implement `ISmartArtLayoutService` and be part of `RenderingLayoutServices.Default` ([01] §3.2). | P1 | M4 | A |
| FR-SMA-151 | The engine MUST take the frame extents, the presentation tree, effective styles and the [12] font provider, and MUST return a drawing, fit reports and diagnostics without mutating the model. | P1 | M4 | U |
| FR-SMA-152 | Each constraint MUST apply to the presentation nodes selected by `for` (`self`, `ch`, `des`), `forName` and `ptType` relative to the node whose layout node declares it. | P1 | M4 | U |
| FR-SMA-153 | A constraint with `refType` = `none` MUST set the value `val`; otherwise it MUST set `fact` × the referenced value (selected by `refFor`, `refForName`, `refPtType`), falling back to `val` when the reference does not resolve (section 6.8). | P1 | M4 | U |
| FR-SMA-154 | Operators MUST behave as follows: `none` assigns, `equ` makes all selected values equal (the minimum for font sizes), `gte` and `lte` bound the value from below and above. | P1 | M4 | U |
| FR-SMA-155 | Constraints MUST be evaluated in the order of section 6.8 with lazy resolution of referenced values; a dependency cycle MUST be broken by using the algorithm default for the value that closes the cycle, reporting PS1812. | P1 | M4 | U |
| FR-SMA-156 | Every `ST_ConstraintType` value MUST be supported, including `userA` to `userZ` as named variables for references. | P1 | M4 | U |
| FR-SMA-157 | Lengths, angles, font sizes and ratios in constraints and parameters MUST be converted with the units of section 6.8 before use. | P1 | M4 | U |
| FR-SMA-158 | When content does not fit, rules MUST be applied in document order, shrinking each target value step by step toward its `val` floor and relaying out after each step, as specified in section 6.8; the loop MUST stop when content fits or the rules are exhausted. | P1 | M4 | U |
| FR-SMA-159 | Values no constraint sets MUST take the defaults each algorithm defines in section 6.8. | P1 | M4 | U |

### 4.10 Layout engine: algorithms and output shapes

| ID | Requirement | Pri | MS | Verify |
|---|---|---|---|---|
| FR-SMA-170 | `composite` MUST place children by their `l`, `t`, `r`, `b`, `w`, `h`, `ctrX`, `ctrY` and offset constraints within its box and honour `ar`. | P1 | M4 | V |
| FR-SMA-171 | `lin` MUST lay children out along `linDir` with the spacing constraints, align them with `chAlign`, `nodeHorzAlign` and `nodeVertAlign`, honour `horzAlign`, `vertAlign` and `fallback`, and scale them down uniformly when they exceed the box. | P1 | M4 | V |
| FR-SMA-172 | `snake` MUST flow children in rows or columns per `grDir`, `flowDir`, `contDir`, `bkpt` and `bkPtFixedVal`, and align the last line per `off`, choosing the line count that maximizes child size within the box. | P1 | M4 | V |
| FR-SMA-173 | `cycle` MUST place children on a circle with `stAng`, `spanAng`, `ctrShpMap` and `rotPath`, sized by the `diam` constraint or the box. | P1 | M4 | V |
| FR-SMA-174 | `pyra` MUST stack levels per `linDir` and `txDir` and place accent shapes per `pyraAcctPos`, `pyraAcctTxMar`, `pyraAcctRatio`, `pyraLvlNode`, `pyraAcctBkgdNode` and `pyraAcctTxNode`. | P1 | M4 | V |
| FR-SMA-175 | `hierRoot` MUST place a root relative to its child block per `hierAlign`. | P1 | M4 | V |
| FR-SMA-176 | `hierChild` MUST arrange child subtrees per `linDir` and `chAlign`, and assistants or secondary children per `secLinDir` and `secChAlign`. | P1 | M4 | V |
| FR-SMA-177 | `conn` MUST create connector shapes between `srcNode` and `dstNode` with `connRout`, `begSty`, `endSty`, `dim`, `bendPt`, `begPts` and `endPts`, and the `connDist`, `begPad`, `endPad` and `stemThick` constraints. | P1 | M4 | V |
| FR-SMA-178 | `sp` MUST reserve space and produce no shape. | P1 | M4 | U |
| FR-SMA-179 | `tx` MUST lay out the node's text in its shape with `parTxLTRAlign`, `parTxRTLAlign`, `shpTxLTRAlignCh`, `shpTxRTLAlignCh`, `txAnchorHorz`, `txAnchorVert`, `txAnchorHorzCh`, `txAnchorVertCh`, `txBlDir`, `autoTxRot`, `stBulletLvl`, `lnSpPar`, `lnSpAfParP`, `lnSpCh` and `lnSpAfChP`. | P1 | M4 | V |
| FR-SMA-180 | A diagram whose definition reads an effective `dir` of `rev` MUST mirror the horizontal flow of the algorithm's children through the parameters that the definition chooses (`linDir`, `grDir`, `spanAng`, `hierAlign`), without mirroring text; `dir` alone and the revision number `alg@rev` MUST NOT mirror anything (section 6.8). | P1 | M4 | V |
| FR-SMA-181 | Output shapes MUST follow `dgm:shape`: a preset `type` with `adjLst`, `none` (no shape), `conn` (connector geometry chosen by `conn`), `rot`, `zOrderOff`, `hideGeom`, `lkTxEntry`, `blipPhldr` and `r:blip`. | P1 | M4 | U |
| FR-SMA-182 | The diagram MUST be scaled to fit the frame extents while keeping the root layout node's aspect constraints. | P1 | M4 | V |
| FR-SMA-183 | The engine SHOULD apply custom placement (`custSzX`, `custSzY`, `custScaleX`, `custScaleY`, `custLinFact*`, `custRadScale*`, `custAng`, `custFlip*`) as in section 6.6. | P2 | M4 | V |
| FR-SMA-184 | An unknown algorithm MUST be treated as `composite` and an unknown parameter value as the parameter's default, each with PS1810. | P1 | M4 | U |
| FR-SMA-185 | Engine output MUST be deterministic: coordinates computed in `double` and rounded once to whole EMU, sizes in points rounded to 1/100 pt. | P0 | M4 | U |
| FR-SMA-186 | For the layout conformance set, engine output MUST match the drawing PowerPoint wrote within the tolerances of TR-SMA-005. | P1 | M4 | V |

### 4.11 Text fitting

| ID | Requirement | Pri | MS | Verify |
|---|---|---|---|---|
| FR-SMA-190 | Node text MUST be laid out with the [12] paragraph layout engine inside the text rectangle given by the shape geometry, margins and `tx` parameters. | P1 | M4 | U |
| FR-SMA-191 | Text MUST count as fitting when all lines fit the text rectangle's height and no word is broken except a word longer than a line. | P1 | M4 | U |
| FR-SMA-192 | `primFontSz` and `secFontSz` MUST shrink under their rules down to the rule floor until the text fits (section 6.7). | P1 | M4 | U |
| FR-SMA-193 | Shapes linked by an `equ` font-size constraint MUST share one size: the smallest size at which every one of them fits. | P1 | M4 | U |
| FR-SMA-194 | Shapes whose presentation point has `custT` MUST keep their declared size and MUST be excluded from shared-size groups. | P1 | M4 | U |
| FR-SMA-195 | Child text MUST get bullets and `secFontSz` from the second level on, and from the first when `stBulletLvl` is 1. `bulletEnabled` only says what a user may do and MUST NOT take the bullets away. | P1 | M4 | V |
| FR-SMA-196 | Vertical text (`txBlDir` = `vert`) and automatic text rotation (`autoTxRot` = `upr` or `grav`) SHOULD follow section 6.7. | P2 | M4 | V |
| FR-SMA-197 | The engine MUST report per text shape the fitted size and any overflow left after all rules (`SmartArtFitReport`). | P1 | M4 | U |

### 4.12 Drawing generation and save

| ID | Requirement | Pri | MS | Verify |
|---|---|---|---|---|
| FR-SMA-200 | A generated drawing MUST contain one `dsp:sp` per output shape in z-order, with `modelId` set to the presentation point's model ID and `dsp:cNvPr` written as SR-SMA-107 specifies. | P1 | M4 | R |
| FR-SMA-201 | Each generated `dsp:sp` MUST carry resolved geometry and transform, fills, lines and effects from the colors definition and overrides in `dsp:spPr`, and the quick style's references in `dsp:style`. | P1 | M4 | R |
| FR-SMA-202 | Generated `dsp:txBody` MUST copy the node text and write the fitted size as `sz` on runs that do not declare one, with body insets from the margin constraints. | P1 | M4 | R |
| FR-SMA-203 | A generated shape whose text rectangle differs from its shape rectangle MUST carry `dsp:txXfrm`. | P1 | M4 | R |
| FR-SMA-204 | Save MUST follow section 6.9: a fresh drawing is written unchanged; a stale or absent drawing is regenerated when `SaveOptions.Layout` provides `ISmartArtLayoutService`; otherwise the drawing part and `dsp:dataModelExt` are omitted and PS1806 is reported once per save with the number of diagrams affected. | P0 | M4 | U |
| FR-SMA-206 | A fresh drawing from the source package MUST be eligible for verbatim part copy. | P0 | M4 | R |
| FR-SMA-207 | When the presentation tree is stale at save, the writer MUST rebuild the presentation points with the core builder (FR-SMA-130) whether or not a layout service is present. | P1 | M4 | R |
| FR-SMA-208 | `PptxSaveOptions.SmartArtDrawing` SHOULD offer `Regenerate` (default), `KeepStale` (write the stale drawing as is) and `Omit`. | P2 | M4 | U |
| FR-SMA-209 | `RefreshDrawing(service)` MUST regenerate the drawing immediately and set `DrawingState` to `Fresh`. | P1 | M4 | U |
| FR-SMA-210 | Images used by drawing shapes MUST get relationships from the drawing part, and `dsp:dataModelExt@relId` MUST name the hosting part's relationship to the drawing part. | P0 | M4 | R |

### 4.13 Convert to shapes

| ID | Requirement | Pri | MS | Verify |
|---|---|---|---|---|
| FR-SMA-220 | `SmartArtFrame.ConvertToShapes` MUST replace the frame with a `GroupShape` at the same z-position with the frame's `cNvPr` ID, name, alt text, title and decorative flag, and the frame's position and size. | P1 | M4 | U |
| FR-SMA-221 | Each drawing shape MUST become an `AutoShape` with its geometry, shape properties, style reference and a copy of its text. | P1 | M4 | U |
| FR-SMA-222 | When a shape has `dsp:txXfrm`, the converted shape MUST place its text with body insets equal to the text rectangle when the rectangle lies inside the unrotated shape, and otherwise MUST emit a separate text box shape. | P1 | M4 | U |
| FR-SMA-223 | Conversion MUST use the drawing when it is fresh, the layout service when it is not, and MUST throw `InvalidOperationException` (operation error PSA1811) when neither is available. | P1 | M4 | U |
| FR-SMA-224 | Conversion MUST recreate image and hyperlink relationships in the hosting part and delete the diagram parts when nothing else references them. | P1 | M4 | R |
| FR-SMA-225 | Animation steps that target diagram elements of the converted frame (`a:dgm` targets) MUST be removed with PS1814, keeping animations of the whole frame on the group. | P2 | M4 | U |

### 4.14 Organization charts

| ID | Requirement | Pri | MS | Verify |
|---|---|---|---|---|
| FR-SMA-230 | `OrgChartBranchStyle` MUST map to the `hierBranch` tokens `std`, `hang`, `l`, `r` and `init`, keeping unknown tokens for round-trip. | P1 | M4 | U |
| FR-SMA-231 | `SetBranchStyle` MUST write `dgm:hierBranch` in the `presLayoutVars` of the node's hierarchy-root presentation point (section 6.10), and `null` MUST remove the declaration. | P1 | M4 | R |
| FR-SMA-232 | `GetEffectiveBranchStyle` MUST resolve through the node, its ancestors and the layout's variables per FR-SMA-138, defaulting to `Standard`. | P1 | M4 | U |
| FR-SMA-233 | A branch style on a node in a layout that never reads `hierBranch` MUST be stored and round-tripped but MUST have no layout effect. | P1 | M4 | U |
| FR-SMA-234 | Assistants MUST be shown or hidden by the layout's point filters (`asst`, `nonAsst`), and hierarchy layouts MUST place them per `secLinDir` and `secChAlign`. | P1 | M4 | V |

### 4.15 Text and interoperation

| ID | Requirement | Pri | MS | Verify |
|---|---|---|---|---|
| FR-SMA-240 | Node text MUST take part in the [11] text search, replace and extraction scopes in pre-order of the node tree, and plain-text extraction MUST emit one line per node indented by level, skipping hidden nodes unless asked. | P0 | M4 | U |
| FR-SMA-242 | Language tags, right-to-left paragraphs and East Asian text in nodes MUST follow [11] and [12]. | P1 | M4 | U |
| FR-SMA-243 | Cloning a frame within or between presentations MUST copy all five parts and their images, remap relationships, keep model IDs and keys, and mark the drawing stale only when the target theme fonts differ. | P0 | M4 | R |
| FR-SMA-244 | Deleting a frame MUST remove its parts and images from the package when nothing else references them. | P0 | M4 | R |
| FR-SMA-245 | Deleting nodes MUST remove animation targets that reference their data or presentation point model IDs (`a:dgm@id`), reporting PS1814 ([20] owns the timing model). | P1 | M4 | U |
| FR-SMA-246 | The frame's alt text, title and decorative flag ([09]) MUST be the accessibility description of the whole diagram; node texts MUST form the reading order for tagged output (RR-SMA-013). | P0 | M4 | U |

### 4.16 Public API shape

| ID | Requirement | Pri | MS | Verify |
|---|---|---|---|---|
| IR-SMA-001 | SmartArt model types MUST be sealed classes in `PowerSharp.SmartArt` with `IReadOnlyList<T>` collections and explicit mutation methods; only `LayoutElement` MAY be an abstract hierarchy, marked `[ModelHierarchy]` (API3, API4 of [01]). | P0 | M4 | A |
| IR-SMA-002 | Lengths, angles and ratios in the SmartArt API MUST use `Length`, `LengthRect`, `Angle` and `Ratio`, and no member MAY expose `System.Drawing` types or bare float points (API5, API12 of [01]). | P0 | M4 | A |
| IR-SMA-003 | `ISmartArtLayoutService` MUST be declared in the document core with the members of section 3.10 and implemented only in `PowerSharp.Rendering`; the core MUST NOT reference the rendering assembly. | P0 | M4 | A |
| IR-SMA-004 | `SmartArtCreateOptions`, `LayoutChangeOptions` and `SmartArtLayoutRequest` MUST be immutable records validated on construction (API8 of [01]). | P1 | M4 | A |
| IR-SMA-005 | The raw data-model API, transition points and `LayoutDefinitionBuilder` MUST carry `[EditorBrowsable(EditorBrowsableState.Advanced)]`. | P2 | M4 | A |

### 4.17 Enhancements beyond the inventory

| ID | Requirement | Pri | MS | Verify |
|---|---|---|---|---|
| FR-SMA-260 | Enhancement: `SmartArtLibrary.RecommendLayouts` MUST rank available layouts for a node tree from its shape (node count, depth, sibling counts, text lengths, assistants, pictures) as defined in section 6.13, deterministically, returning for each candidate a score, the number of nodes it would hide and plain-language reasons. | P1 | M6 | U |
| FR-SMA-261 | Enhancement: Recommendations MUST exclude layouts that would hide nodes unless `AllowHiddenNodes` is set or no layout qualifies, in which case the layouts hiding the fewest nodes MUST be returned with the hidden count as a reason. | P1 | M6 | U |
| FR-SMA-262 | Enhancement: `addSmartArt` and `setSmartArtLayout` MUST accept `layout` = `auto`, apply the top recommendation, and return the chosen layout, its reasons and the next two alternatives in the operation result. | P1 | M6 | U |
| FR-SMA-265 | Enhancement: `SmartArtNodeSpec.ParseOutline` MUST build a node tree from nested list text (indentation by spaces or tabs, optional markers `-`, `*`, `•`, `1.` or `a)`), one node per non-empty line, and MUST reject inconsistent indentation with the line number. | P1 | M6 | U |
| FR-SMA-266 | Enhancement: `ConvertTextToSmartArt` MUST replace a text shape with a SmartArt frame of the same bounds, z-position, name and alt text whose node tree follows the paragraph levels, keeping run text, run formatting and hyperlinks, and choosing the layout by recommendation when none is given. | P1 | M6 | U |
| FR-SMA-267 | Enhancement: `ConvertToText` MUST replace a SmartArt frame with a text box of the same bounds holding one bulleted paragraph per visible node in pre-order at paragraph level = node level − 1, keeping node text formatting, and including hidden nodes only when asked. | P1 | M6 | U |
| FR-SMA-268 | Enhancement: The operations `convertTextToSmartArt` and `convertSmartArtToText`, and an `outline` string parameter on `addSmartArt` and `setSmartArtNodes` as an alternative to `nodes`, MUST expose these conversions to agents. | P1 | M6 | U |
| FR-SMA-270 | Enhancement: `GetAccessibleSummary` MUST return deterministically an alt-text candidate (layout category, visible node count and top-level node texts within `MaxAltTextLength`, default 250 characters, cut at a word boundary) and a reading-order text (one line per visible node in pre-order, indented by level). | P1 | M6 | U |
| FR-SMA-271 | Enhancement: Summary wording MUST come from per-category templates (list, process, cycle, hierarchy, relationship, matrix, pyramid, picture) that callers can replace for other languages, and summaries MUST NOT include hidden nodes. | P2 | M6 | U |
| FR-SMA-272 | Enhancement: Tagged output MUST offer `SmartArtTagging.StructuredList` besides the default `Figure`: the diagram is tagged as nested `L`, `LI` and `LBody` elements in reading order with the alt text as the list caption, so assistive technology reads node text directly in PDF/UA and HTML output. | P2 | M6 | U |
| FR-SMA-273 | Enhancement: `DeckView` MUST include the alt-text candidate as `smartArt.summary` at `Content` level, and PSL3810 findings on SmartArt frames without alt text MUST suggest `setAltText` with that candidate. | P1 | M6 | U |
| FR-SMA-280 | Enhancement: With `SmartArtLayoutRequest.Trace` set, the engine MUST return a `SmartArtLayoutTrace` recording per presentation node the constraints applied (type, value, element path), rule steps (from, to, why), font sizes tried and chosen, the scale used to fit the frame, and fallbacks with their diagnostic codes. | P1 | M6 | U |
| FR-SMA-281 | Enhancement: The presentation tree builder MUST record for every hidden node a reason (`DepthNotShown`, `TypeFiltered`, `CountLimited`, `ConditionExcluded`) and the path of the layout element that excluded it, without the rendering package. | P1 | M6 | U |
| FR-SMA-282 | Enhancement: When `Describe` is scoped to one SmartArt frame at `Full` detail, `DeckView` MUST include the trace as `smartArt.trace` within the token budget (builder reasons always; engine entries when a layout service is available), and PSL1802, PSL1804 and PSL1805 findings MUST quote the relevant trace entries as reasons. | P1 | M6 | U |
| FR-SMA-283 | Enhancement: Traces MUST be deterministic and MUST NOT be collected unless requested, so untraced layout keeps the NFR-SMA-003 budget. | P1 | M6 | B |

## 5. Serialization mapping

PPTX only. PPT and ODP mappings of SmartArt are in [22](22-ppt-binary-io.md) and [23](23-odp-io.md). Defaults below are those of the ECMA-376 schema; a value equal to its default is not written unless the source file wrote it (preserved attribute presence, [21]).

| Part | Relationship type (from the hosting part) | Content type | Root |
|---|---|---|---|
| Data model | `http://schemas.openxmlformats.org/officeDocument/2006/relationships/diagramData` | `application/vnd.openxmlformats-officedocument.drawingml.diagramData+xml` | `dgm:dataModel` |
| Layout definition | `…/officeDocument/2006/relationships/diagramLayout` | `application/vnd.openxmlformats-officedocument.drawingml.diagramLayout+xml` | `dgm:layoutDef` |
| Quick style | `…/officeDocument/2006/relationships/diagramQuickStyle` | `application/vnd.openxmlformats-officedocument.drawingml.diagramStyle+xml` | `dgm:styleDef` |
| Colors | `…/officeDocument/2006/relationships/diagramColors` | `application/vnd.openxmlformats-officedocument.drawingml.diagramColors+xml` | `dgm:colorsDef` |
| Drawing | `http://schemas.microsoft.com/office/2007/relationships/diagramDrawing` | `application/vnd.ms-office.drawingml.diagramDrawing+xml` | `dsp:drawing` |

Namespaces: `dgm` = `http://schemas.openxmlformats.org/drawingml/2006/diagram`, `dsp` = `http://schemas.microsoft.com/office/drawing/2008/diagram`, `a` = DrawingML main, `r` = officeDocument relationships.

### 5.1 Graphic frame and parts

| ID | Requirement | Pri | MS | Verify |
|---|---|---|---|---|
| SR-SMA-001 | `a:graphicData` with the diagram URI MUST contain `dgm:relIds` whose required attributes `r:dm`, `r:lo`, `r:qs` and `r:cs` name relationships of the hosting part; a missing attribute or unresolved relationship MUST report PS1801 and keep the frame as an `UnknownGraphicFrame` with its parts preserved. Before that, `r:lo`, `r:qs` and `r:cs` follow FR-SMA-405: an attribute that is missing or empty, or names no relationship or a part that is not in the package, is a missing definition part. An attribute that names a part of another kind is not (SR-SMA-002). | P0 | M4 | R |
| SR-SMA-002 | Each `dgm:relIds` relationship MUST resolve to a part of the relationship type and content type in the table above; a mismatch MUST report PS1801 and fall back as in SR-SMA-001. | P0 | M4 | U |
| SR-SMA-003 | The writer MUST register an `Override` content type for each diagram part it writes. | P0 | M4 | C |
| SR-SMA-004 | New diagram parts MUST be named `/ppt/diagrams/dataN.xml`, `layoutN.xml`, `quickStyleN.xml`, `colorsN.xml` and `drawingN.xml` with one N per diagram, allocated deterministically in save order as the lowest unused number; loaded part names MUST be kept. | P1 | M4 | R |
| SR-SMA-005 | The drawing part MUST be found through `dsp:dataModelExt@relId`; when that is absent, the reader MUST accept a single `diagramDrawing` relationship of the hosting part not claimed by another diagram, and otherwise treat the drawing as absent. | P1 | M4 | U |
| SR-SMA-006 | When two frames reference the same diagram part, the reader MUST give the second frame its own copy, report PS1815, and the writer MUST write separate parts per diagram. | P2 | M4 | U |
| SR-SMA-007 | Strict-conformance namespaces and relationship types for diagrams MUST be read through the [21] namespace mapping and written when the save options request Strict. | P2 | M4 | R |
| SR-SMA-008 | Following ADR-0008 (latest-standards policy), readers MUST accept diagram parts written against ECMA-376 1st edition (2006) and older [MS-ODRAWXML] revisions, and writers MUST follow ECMA-376-1:2016 and the latest [MS-ODRAWXML] revision. | P1 | M4 | R |
| SR-SMA-009 | The [MS-ODRAWXML] and [MS-OI29500] revisions this chapter implements MUST be recorded with revision number and date in `docs/standards/README.md` (the index FR-GEN-005 owns), updated in the same change that adopts a newer revision. | P1 | M4 | M |

### 5.2 Data model (`dgm:dataModel`)

| ID | Requirement | Pri | MS | Verify |
|---|---|---|---|---|
| SR-SMA-020 | `dgm:dataModel` children `dgm:ptLst` (required), `dgm:cxnLst`, `dgm:bg`, `dgm:whole` and `dgm:extLst` MUST map to `SmartArtDataModel` in this order; a missing `ptLst` MUST be repaired as an empty list plus a document point (PS1802). | P0 | M4 | R |
| SR-SMA-021 | `dgm:pt@modelId` (required, `ST_ModelId`: integer or GUID), `@type` (`ST_PtType`, default `node`) and `@cxnId` (default `0`, the owning connection of a transition point) MUST map to the point's identity, kind and owner. | P0 | M4 | R |
| SR-SMA-022 | `dgm:pt` children `dgm:prSet`, `dgm:spPr`, `dgm:t` and `dgm:extLst` MUST be read in schema order and written in that order. | P0 | M4 | R |
| SR-SMA-023 | `dgm:prSet` attributes `presAssocID`, `presName`, `presStyleLbl`, `presStyleIdx` (default −1), `presStyleCnt` (default −1), `loTypeId`, `loCatId`, `qsTypeId`, `qsCatId`, `csTypeId`, `csCatId`, `coherent3DOff`, `phldrT` and `phldr` MUST map to the point property set. | P0 | M4 | R |
| SR-SMA-024 | `dgm:prSet` attributes `custAng`, `custFlipVert`, `custFlipHor`, `custSzX`, `custSzY`, `custScaleX`, `custScaleY`, `custT`, `custLinFactX`, `custLinFactY`, `custLinFactNeighborX`, `custLinFactNeighborY`, `custRadScaleRad` and `custRadScaleInc` MUST map to `CustomPlacement`, keeping their raw integer values. | P2 | M4 | R |
| SR-SMA-025 | `dgm:prSet/dgm:presLayoutVars` (the nine variable elements, each with `@val`) and `dgm:prSet/dgm:style` (`a:CT_ShapeStyle`) MUST map to per-point layout variables and a per-point style reference. | P1 | M4 | R |
| SR-SMA-026 | `dgm:spPr` on presentation points MUST map to `SmartArtShapeFormat` overrides through the [10] shape-property mapping; `dgm:spPr` on data points MUST be preserved and applied to the node's primary shape. | P1 | M4 | R |
| SR-SMA-027 | `dgm:t` (`a:CT_TextBody`) MUST map to `SmartArtNode.Text` through the [11] text mapping; a body with one empty paragraph MUST read as empty text and round-trip unchanged. | P0 | M4 | R |
| SR-SMA-028 | `dgm:cxn` attributes `modelId` (required), `type` (`ST_CxnType`, default `parOf`), `srcId` and `destId` (required), `srcOrd` and `destOrd` (required), `parTransId` and `sibTransId` (schema default `0`) and `presId` (default empty) MUST map, an absent one staying absent, to `SmartArtConnection`. | P0 | M4 | R |
| SR-SMA-029 | `dgm:bg` (`a:CT_BackgroundFormatting`: fill and effects) and `dgm:whole` (`a:CT_WholeE2oFormatting`: line and effects) MUST map to `SmartArtBackground`. | P1 | M4 | R |
| SR-SMA-030 | `dgm:dataModel/dgm:extLst/a:ext` with `uri="http://schemas.microsoft.com/office/drawing/2008/diagram"` containing `dsp:dataModelExt` (`@relId`, `@minVer`) MUST map to the drawing link; all other extensions MUST be preserved in place. | P0 | M4 | R |
| SR-SMA-031 | Extension lists on points, connections, property sets and the data model MUST be preserved with their anchors. | P0 | M4 | R |
| SR-SMA-032 | Picture fills (`a:blipFill` with `r:embed` or `r:link`) in presentation-point `dgm:spPr` MUST resolve through the data part's relationships to the [14] image collection. | P1 | M4 | R |
| SR-SMA-033 | Loaded points and connections MUST be written in their original order; points and connections created later MUST be appended in creation order. | P1 | M4 | R |
| SR-SMA-034 | For a diagram created by PowerSharp, the writer MUST emit the document point, then for each node in pre-order the node, its `parTrans` and its `sibTrans` points, then presentation points in build order; connections MUST follow as `parOf` in pre-order, then `presOf` and `presParOf` in build order. | P1 | M4 | R |

### 5.3 Layout definition (`dgm:layoutDef`)

| ID | Requirement | Pri | MS | Verify |
|---|---|---|---|---|
| SR-SMA-050 | `dgm:layoutDef@uniqueId` (default empty), `@minVer` (default `http://schemas.openxmlformats.org/drawingml/2006/diagram`) and `@defStyle` (default empty), with children `dgm:title`, `dgm:desc`, `dgm:catLst`, `dgm:sampData`, `dgm:styleData`, `dgm:clrData`, `dgm:layoutNode` and `dgm:extLst` in schema order, MUST map to `LayoutDefinition`. | P0 | M4 | R |
| SR-SMA-051 | `dgm:title` and `dgm:desc` (`@lang`, default empty; `@val`, required) MUST map to `LocalizedText`; `dgm:cat` (`@type` URI, `@pri` unsigned) MUST map to `DefinitionCategory`. | P1 | M4 | R |
| SR-SMA-052 | `dgm:sampData`, `dgm:styleData` and `dgm:clrData` (`@useDef`, default false, and an optional `dgm:dataModel`) MUST map to `SampleDataModel`. | P2 | M4 | R |
| SR-SMA-053 | `dgm:layoutNode@name` (default empty), `@styleLbl` (default empty), `@chOrder` (`b` or `t`, default `b`) and `@moveWith` (default empty) MUST map to `LayoutNode`; its children (`alg`, `shape`, `presOf`, `constrLst`, `ruleLst`, `varLst`, `forEach`, `layoutNode`, `choose`, `extLst`) MUST keep document order. | P0 | M4 | R |
| SR-SMA-054 | `dgm:alg@type` (required) and `@rev` (unsigned revision number, default 0), and each `dgm:param@type` (required `ST_ParameterId`) and `@val` (required) MUST map to `AlgorithmElement` and `AlgorithmParameter`. | P0 | M4 | R |
| SR-SMA-055 | `dgm:shape@rot` (degrees, default 0), `@type` (preset name, `none` or `conn`; default `none`), `@r:blip` (default empty), `@zOrderOff` (default 0), `@hideGeom`, `@lkTxEntry` and `@blipPhldr` (default false), and `dgm:adjLst/dgm:adj` (`@idx` 1-based, `@val`) MUST map to `ShapeElement`. | P0 | M4 | R |
| SR-SMA-056 | Iteration attributes on `dgm:presOf`, `dgm:forEach` and `dgm:if` MUST map as lists with defaults `axis` = `none`, `ptType` = `all`, `hideLastTrans` = `true`, `st` = `1`, `cnt` = `0` (all) and `step` = `1`. | P0 | M4 | R |
| SR-SMA-057 | `dgm:forEach@name` and `@ref` (default empty) and its children (`alg`, `shape`, `presOf`, `constrLst`, `ruleLst`, `forEach`, `layoutNode`, `choose`, `extLst`) MUST map to `ForEachElement`. | P0 | M4 | R |
| SR-SMA-058 | `dgm:choose@name`, `dgm:if` (`@name`, iteration attributes, `@func` required, `@arg` default `none`, `@op` required, `@val` required) and `dgm:else@name` MUST map to `ChooseElement`, `IfElement` and `ElseElement`. | P0 | M4 | R |
| SR-SMA-059 | `dgm:constr` attributes `type` (required), `for` (`self`), `forName` (empty), `refType` (`none`), `refFor` (`self`), `refForName` (empty), `ptType` (`all`), `refPtType` (`all`), `op` (`none`), `val` (0) and `fact` (1) MUST map to `Constraint`. | P0 | M4 | R |
| SR-SMA-060 | `dgm:rule` attributes `type` (required), `for` (`self`), `forName` (empty), `ptType` (`all`), `val`, `fact` and `max` (NaN when absent) MUST map to `Rule`. | P0 | M4 | R |
| SR-SMA-061 | `dgm:varLst` children MUST map to `LayoutVariables` with schema defaults `orgChart` false, `chMax` −1 (unlimited), `chPref` −1, `bulletEnabled` false, `dir` `norm`, `hierBranch` `std`, `animOne` `one`, `animLvl` `none` and `resizeHandles` `rel`. | P0 | M4 | R |
| SR-SMA-062 | Images referenced by `dgm:shape@r:blip` MUST resolve through the layout part's relationships and be preserved. | P1 | M4 | R |
| SR-SMA-063 | Extension lists anywhere in a layout definition MUST be preserved at their anchors. | P0 | M4 | R |

### 5.4 Colors definition (`dgm:colorsDef`)

| ID | Requirement | Pri | MS | Verify |
|---|---|---|---|---|
| SR-SMA-080 | `dgm:colorsDef@uniqueId` (default empty) and `@minVer`, with children `dgm:title`, `dgm:desc`, `dgm:catLst`, `dgm:styleLbl` and `dgm:extLst`, MUST map to `ColorsDefinition`. | P0 | M4 | R |
| SR-SMA-081 | `dgm:styleLbl@name` (required) with optional children `fillClrLst`, `linClrLst`, `effectClrLst`, `txLinClrLst`, `txFillClrLst`, `txEffectClrLst` and `extLst` in that order MUST map to `ColorStyleLabel`. | P0 | M4 | R |
| SR-SMA-082 | Each color list's `@meth` (`span`, `cycle`, `repeat`; default `span`) and `@hueDir` (`cw`, `ccw`; default `cw`) and its `EG_ColorChoice` children with transforms MUST map to `ColorList` through the [08] color model. | P0 | M4 | R |
| SR-SMA-083 | An absent color list and an empty one MUST both contribute no color, and each MUST round-trip as read. | P1 | M4 | R |

### 5.5 Quick-style definition (`dgm:styleDef`)

| ID | Requirement | Pri | MS | Verify |
|---|---|---|---|---|
| SR-SMA-090 | `dgm:styleDef@uniqueId` (default empty) and `@minVer`, with children `dgm:title`, `dgm:desc`, `dgm:catLst`, `dgm:scene3d`, `dgm:styleLbl` (one or more) and `dgm:extLst`, MUST map to `QuickStyleDefinition`. | P0 | M4 | R |
| SR-SMA-091 | `dgm:scene3d` (`a:camera`, `a:lightRig`, optional `a:backdrop`) at definition and label level MUST map through the [10] 3D scene mapping. | P1 | M4 | R |
| SR-SMA-092 | Each `dgm:styleLbl@name` with optional `dgm:scene3d`, `dgm:sp3d`, `dgm:txPr` (`a:sp3d` or `a:flatTx`), `dgm:style` (`a:lnRef`, `a:fillRef`, `a:effectRef`, `a:fontRef`) and `dgm:extLst` MUST map to `QuickStyleLabel`. | P0 | M4 | R |

### 5.6 Drawing part (`dsp:drawing`, [MS-ODRAWXML])

| ID | Requirement | Pri | MS | Verify |
|---|---|---|---|---|
| SR-SMA-100 | `dsp:drawing/dsp:spTree` with `dsp:nvGrpSpPr`, `dsp:grpSpPr`, then any number of `dsp:sp` and `dsp:grpSp`, then `dsp:extLst`, MUST map to `SmartArtDrawing`. | P0 | M4 | R |
| SR-SMA-101 | `dsp:sp@modelId` (required) and children `dsp:nvSpPr` (`dsp:cNvPr`, `dsp:cNvSpPr`), `dsp:spPr`, `dsp:style`, `dsp:txBody`, `dsp:txXfrm` and `dsp:extLst` MUST map to `SmartArtDrawingShape`. | P0 | M4 | R |
| SR-SMA-102 | Transforms in the drawing MUST be read as EMU in the frame's coordinate space, whose origin is the frame's top-left corner; the corpus test TR-SMA-002 MUST confirm this for frames placed anywhere on the slide. | P0 | M4 | R |
| SR-SMA-103 | `dsp:txXfrm` (`@rot`, `a:off`, `a:ext`) MUST map to `TextTransform`. | P1 | M4 | R |
| SR-SMA-104 | `dsp:spPr`, `dsp:style` and `dsp:txBody` MUST use the [10] and [11] mappings for `a:CT_ShapeProperties`, `a:CT_ShapeStyle` and `a:CT_TextBody`. | P0 | M4 | R |
| SR-SMA-105 | `dsp:grpSp` content MUST be flattened in the model with composed transforms and preserved as written for re-emission while the drawing is fresh. | P2 | M4 | R |
| SR-SMA-106 | Images in drawing shapes MUST resolve through the drawing part's relationships. | P1 | M4 | R |
| SR-SMA-107 | A generated drawing MUST write `dsp:nvGrpSpPr` and `dsp:grpSpPr` as empty-content elements and each `dsp:cNvPr` with the `id` and `name` form PowerPoint writes in drawing parts (recorded in `docs/smartart/engine-notes.md` from the corpus). | P1 | M4 | R |

### 5.7 Writer rules

| ID | Requirement | Pri | MS | Verify |
|---|---|---|---|---|
| SR-SMA-120 | The writer MUST emit `a:graphicData uri=".../drawingml/2006/diagram"` with a `dgm:relIds` element carrying `r:dm`, `r:lo`, `r:qs` and `r:cs` and the namespace declarations [21] prescribes. | P0 | M4 | C |
| SR-SMA-121 | The writer MUST write the data, layout, quick-style and colors parts for every diagram, plus the drawing part unless SR-SMA-122 omits it, with relationships from the hosting part. | P0 | M4 | C |
| SR-SMA-122 | `dsp:dataModelExt` MUST be written exactly when a drawing part is written, with `relId` naming that relationship and `minVer` = `http://schemas.openxmlformats.org/drawingml/2006/diagram`. | P0 | M4 | R |
| SR-SMA-123 | Regenerated presentation points MUST write `prSet` attributes only when they differ from the schema default. | P1 | M4 | R |
| SR-SMA-124 | Part numbers, relationship IDs and generated model IDs MUST be deterministic (constraint C8 of [00]). | P0 | M4 | R |
| SR-SMA-125 | Unknown parts related from diagram parts MUST be preserved with their relationships. | P0 | M4 | R |
| SR-SMA-126 | Where PowerPoint reads or writes these elements differently from ECMA-376 ([MS-OI29500] notes on §21.4), the reader MUST accept both forms and the writer MUST follow PowerPoint; each case MUST be listed in `docs/smartart/engine-notes.md`. | P1 | M4 | R |
| SR-SMA-127 | Every written diagram part MUST validate against the ECMA-376 transitional schema for `dgm` and the [MS-ODRAWXML] schema for `dsp`. | P0 | M4 | C |

## 6. Behaviour and algorithms

Where ECMA-376 leaves a behaviour open, the rule below is PowerSharp's, chosen to match PowerPoint on team-created files. Each such rule names its check in TR-SMA-005 and is recorded with evidence in `docs/smartart/engine-notes.md`; when evidence contradicts a rule, E18 updates this section in the same change.

### 6.1 Reading a diagram

1. Resolve `dgm:relIds` to the four required parts (SR-SMA-001, SR-SMA-002) and the drawing (SR-SMA-005).
2. Parse the data model into point and connection tables keyed by model ID; derive node keys (section 3.6).
3. Check invariants I1–I9 and repair violations (section 8.2).
4. Parse the three definitions and identify them through the library (FR-SMA-002).
5. Parse the drawing and link each `dsp:sp` to its presentation point by `modelId`; unmatched shapes stay in the drawing as decoration (`Node` = null).
6. Set `DrawingState` to `Fresh` if a drawing was read, else `Absent`. The presentation tree is taken as read; it is rebuilt only after an edit.

### 6.2 Editing semantics

- **New node.** Allocate four model IDs (node, `parOf` connection, `parTrans`, `sibTrans`). Transition points get `cxnId` = the connection's model ID, an empty `dgm:prSet`, an empty `dgm:spPr` and a `dgm:t` with one empty paragraph whose end-paragraph run carries the presentation's default language ([11]). The node gets the given text, or an empty body plus `prSet@phldrT` = `[Text]` when created empty by `AddSmartArt`.
- **Remove.** `DeleteSubtree` removes the node set S (node plus descendants) and then every connection with an endpoint in S, every transition point owned by a removed connection, and every presentation point whose `presAssocID` is in S or is a removed transition point, cascading through `presParOf`. A presentation point below a removed one that shows a surviving point is kept, with its overrides, and moves below the nearest surviving presentation point (I6). `PromoteChildren` re-targets the children's `parOf` sources to the removed node's parent and renumbers `srcOrd` so the children occupy the removed node's slot in order.
- **Promote (outline semantics).** For node N with parent P and grandparent G: the siblings that follow N under P (F1…Fk) are detached from P and appended to N's children in order; N is detached from P and inserted into G directly after P. Example: `A{B, C, D}` promoting `C` gives `A{B}, C{D}`.
- **Demote.** For node N with previous sibling S: N (with its subtree) becomes the last child of S. Example: `A, B{x}, C` demoting `C` gives `A, B{x, C}`.
- **Move.** `MoveTo` detaches the subtree, renumbers the old siblings, inserts at the new position and renumbers the new siblings. Keys and model IDs never change.
- **SetNodes.** Walk the new spec tree in pre-order. A spec with `Key` reuses that node (text replaced only when `Text` is not null); a spec without `Key` creates a node. Existing nodes not reused are removed with `DeleteSubtree`. The final structure is rebuilt with `parOf` connections whose model IDs are kept for reused parent-child pairs.
- **Layout change.** (1) Replace the definition. (2) Update the document point's `loTypeId` and `loCatId` (first category of the new definition). (3) Rebuild the presentation tree; presentation points whose (`presAssocID`, `presName`) pair still exists keep their overrides when `KeepNodeFormatting` is true. (4) Mark the drawing stale. Nodes are never deleted.

### 6.3 Presentation tree builder

The rules of this section are those that PowerPoint shows ([engine notes](../smartart/engine-notes.md)). Navigation model. For a point P, its ordered child sequence is, for each child node c in sibling order: `parTrans(c)`, `c`, `sibTrans(c)`. Transition points have no children; their parent is the source of their connection. Axes over this model:

| Axis | Result for context point P, in document order |
|---|---|
| `self` | P |
| `ch` | P's child sequence |
| `des` | All points below P, depth first, each child sequence in order |
| `desOrSelf` | P, then `des` |
| `par` | P's parent |
| `ancst` | P's ancestors, the document point first |
| `ancstOrSelf` | `ancst`, then P |
| `followSib` | Entries after P in its parent's child sequence |
| `precedSib` | Entries before P in its parent's child sequence, the first one first |
| `follow` | Entries after P in its parent's child sequence, each with the points below it; nothing outside the parent |
| `preced` | Entries before P in its parent's child sequence, each with the points below it; nothing outside the parent |
| `root` | The document point |
| `none` | Nothing; an iteration without `axis` selects nothing |

Point filters: `all` (no filter), `doc`, `node` (node or assistant), `norm` (node, not assistant), `nonNorm` (assistants), `asst`, `nonAsst` (node, not assistant), `parTrans`, `sibTrans`, `pres`.

Selection. An iteration has as many steps as its `axis` list; longer other lists are cut, and an entry that a list does not have is the schema default (not the last entry). It starts from the list {context point}. Step i takes each point of the current list in turn: it maps the point to the axis result in document order, filters that with `ptType[i]`, drops the last `sibTrans` of each sibling sequence when `hideLastTrans[i]` is true (not for the axis `self`), and picks places from this list X of length n. The start index is `st − 1` for `st` ≥ 1 and `n + st` for `st` ≤ −1 (`st` = 0 is treated as 1; a start outside X picks nothing), and the walk moves by `step` (0 is treated as 1; negative steps walk backwards). `cnt` is not a number of picks: a `cnt` above 0 ends a forward walk before the index start + `cnt`, so that `cnt` = 2 with `step` = 2 picks one point; it does not end a backward walk. The step's result is the picks of all points one after the other, with repetitions.

Instantiation (pseudocode; R is the current presentation point):

```
Build(layoutNode L, context P, parent R0):
    R = new presentation point { presAssocID = P.modelId, presName = L.name, presStyleLbl = L.styleLbl }
    if R0 != null: add presParOf(R0 -> R, order = next child index of R0)
    Process(L.children, P, R)

Process(elements, P, R):
    for e in elements (document order):
        alg, shape, constrLst, ruleLst, varLst  -> attach to R
        presOf                                  -> selection(R) = (P, e.iteration); a later presOf replaces an earlier one
        layoutNode                              -> if an instance of (e, P) exists: abandon the loops around it (below)
                                                   else Build(e, P, R)
        forEach                                 -> t = e.ref ? named(e.ref) : e          (an unresolved ref: t = e)
                                                   for s in Select(P, t.iteration): Process(t.children, s, R)
        choose                                  -> first if with Evaluate(if, P, R) true, else the else branch:
                                                   Process(branch.children, P, R)
```

A layout node has at most one instance per data point in a build. A second one is not made, and what led to it is given up: the pass of the innermost `forEach` with all its later passes, and every `forEach` directly around it, up to the children of a layout node, or of a `choose` branch when a loop inside that branch was given up; these go on with their next element. This is why a named `forEach` that a `ref` already expanded for the same points gives nothing where it is defined.

`presOf` links are made after the instantiation. The root instance is linked to the document point and nothing else; when it has a shape type other than `none`, the points that its `presOf` selects come before the document point in the numbering of `srcOrd` and `destOrd`, although they get no link. Another instance is linked only when its layout node has a shape with a type other than `none`: to the points that its last `presOf` selects, without repetitions, which can be none; without any `presOf`, to its own context point. `shape`, `varLst` and `presOf` count wherever they stand among the children.

A `forEach@ref` stands for the named `forEach` with its iteration attributes and children; attributes on the referring element are not used. A cycle is a `forEach` expanded for a point for which it is already being expanded; it is skipped and reported once with PS1811. A build also stops with PS1808 when it has processed ten times `SmartArtMaxPresentationPoints` layout elements, loop passes and `presOf` links, or attached as many constraints and rules.

Style labels are assigned after the build, to instances with an output shape (a shape type other than `none`). Any other instance has no `presStyleLbl` and no `presStyleIdx`, and `presStyleCnt` 0. The label is the `styleLbl` of the layout node; without one it follows the first linked point, or the context point when none is linked: `node1` for the document point, `node{L}` for a node of level L, `asst{L}` for an assistant whose nearest ancestor that is no assistant has the level L, `parChTrans2D{L}` for a `parTrans` and `sibTrans2D{L}` for a `sibTrans` of a node of level L, with L from 1 to 4. Instances that share a label are numbered from 0 in presentation-tree pre-order, and the count is their number. An instance with `hideGeom` does not count: it has the index of the last counted one before it, or 0, and the count of the others.

Functions in `dgm:if`, evaluated on Select(P, if.iteration):

| Function | Value |
|---|---|
| `cnt` | Number of selected points, repetitions included |
| `pos` | 1-based position of the first selected point in its parent's child sequence, filtered by `ptType` and `hideLastTrans` of the last step; 0 when nothing is selected, for the document point and for a hidden transition |
| `revPos` | n − `pos` + 1 for the same n; 0 when `pos` is 0 |
| `posEven`, `posOdd` | 1 when `pos` is even (odd), else 0; both 0 when `pos` is 0 |
| `depth` | Level of the first selected point (document point 0, a transition that of its node); 0 when nothing is selected |
| `maxDepth` | Largest level among the selected points minus the level of the first one, plus 1; 1 when nothing is selected |
| `var` | Effective value of the variable named by `arg` at R (FR-SMA-138) |

`val` is compared as an integer for every function, and a boolean or a token of a variable is an integer in either place: `false`, `none`, `norm`, `exact` and `l` are 0; `true`, `one`, `lvl`, `rev`, `rel` and `r` are 1; `branch`, `ctr` and `hang` are 2; `std` is 3; `init` is 4 (`ctr` and `init` follow from the others and are not measured). An unparsable `val`, or an unknown function or operator, makes the branch false and reports PS1810.

### 6.4 Hidden nodes

After a build, a node is hidden when no `presOf` connection leads from it to an instance whose algorithm is `tx`; one that only a shape without text shows is hidden, as PowerPoint's own object model reports it. `IsHidden` builds in memory and changes nothing; without a readable definition, or beyond a limit, a node is hidden when the stored presentation points have no `presOf` connection from it. Hidden nodes keep their text, children and overrides, are excluded from rendering and drawing generation, are listed by `DeckView` only at `Full` detail (or with `IncludeHidden`) and are reported by lint rule PSL1802. A layout's `chMax` variable is the number of children per node the layout is designed to show; the builder does not enforce it (the definition's own `cnt` attributes do), but operations validate against it (section 12.3).

### 6.5 Style resolution

Shape properties of an output shape for presentation point R with style label L, index i = `presStyleIdx` and count N = `presStyleCnt` (i = 0 and N = 1 when either is −1):

1. Declared overrides in R's `dgm:spPr`; for the node's primary shape also the data point's `dgm:spPr`.
2. Colors definition label L: fill color = Pick(`fillClrLst`, i, N), line color = Pick(`linClrLst`, i, N), effect color = Pick(`effectClrLst`, i, N).
3. Quick-style label L: `dgm:style` references resolved through the theme style matrix ([08]); a color from step 2 replaces the reference color of the matching reference (fill, line, effect); `dgm:sp3d` and the scene apply as in FR-SMA-114.
4. Built-in defaults: no fill, no line, no effects.

Text of a shape: declared node text properties (including the `a:lstStyle` inside `dgm:t`), then text colors Pick(`txFillClrLst`, i, N), Pick(`txLinClrLst`, i, N), Pick(`txEffectClrLst`, i, N), then the quick style's `fontRef` (font and color) and `dgm:txPr`, then the fitted size from section 6.7 (unless `custT`), then the theme minor font and the presentation's default text style level 1.

Pick(list C with K colors, i, N):

- `repeat`: C[i mod K].
- `cycle`: from the first color to the last and back: u = (K − 1) × min(2i, 2(N − i)) / N.
- `span`: from the first color to the last: u = (K − 1) × i / (N − 1).

`cycle` and `span` give C[0] when K = 1 or N = 1. Otherwise j = min(floor(u), K − 2) and f = u − j, and the result lies between C[j] and C[j+1] at f in HSL of the sRGB values: hue, saturation, luminance and alpha change linearly by their signed differences. Hue does not take the shorter way around the circle, and `hueDir` has no effect. Measured with PowerPoint 16.0 build 20625 for the 38 color styles with N = 1, 2, 3, 4 and 7 (`corpus/smartart/observations/colors.json`).

Colors are resolved through the hosting part's theme and color map before interpolation. When writing a drawing, `span` and `cycle` results are expressed as C[j] plus `a:hueOff`, `a:satOff`, `a:lumOff` and `a:alphaOff` transforms, so a later theme change recolors the drawing as PowerPoint does. The last color of a `span`, and the turning point of a `cycle`, is also written as the color before it with offsets. That gives the last color itself unless the color before it is a gray, which has no hue to offset (spec 04 §6.8): *Colorful Range – Accent Colors 3 to 4* of the Office theme ends in `B43500`, not in the gold `FFC000` (measured in PowerPoint 16.0 build 20625, in the diagram and in its saved drawing).

### 6.6 Per-node formatting and custom placement

The primary shape of a node is the first presentation point, in presentation-tree order, whose `presOf` takes the node's text; failing that, the first one associated with the node that has an output shape. `SmartArtNodeFormat.Primary` and `setSmartArtNodeFormat` without a `shape` parameter use it.

Custom placement has two parts, as measured with PowerPoint 16.0 build 20625 ([engine notes](../smartart/engine-notes.md#custom-placement)). Before the algorithm places the children, a fixed size (`custSzX`, `custSzY`, EMU) replaces the size of a shape and the scale (`custScaleX`, `custScaleY`) multiplies it, and in a `cycle` the radial scale (`custRadScaleRad`) multiplies the distance from the center and the increment (`custRadScaleInc`) moves the shape along the circle by a part of the angle between two children. After the layout, the offsets `custLinFactX` and `custLinFactNeighborX` (and those for y) add up, count in sizes of the shape without its own scale and move the shape with its content, at most to the edge of the frame; the neighbor offsets have no effect in a `cycle`. Then come rotation (`custAng`, 1/60,000 degree, added) and flips. 100,000 is 100 % in every factor.

### 6.7 Text fitting

For each text-bearing presentation node T, in presentation-tree order:

1. Start from the constrained size: `primFontSz` for the node's own paragraphs, `secFontSz` for child text shown in the same shape (the levels with bullets, FR-SMA-195).
2. If T's presentation point has `custT`, use the declared run sizes and skip to step 6.
3. Lay out the text with [12] at the candidate size inside the text rectangle (shape text rectangle, margins `lMarg`, `rMarg`, `tMarg`, `bMarg`, and the `tx` parameters).
4. While the text does not fit (FR-SMA-191), apply the rules of the node in document order. A rule for `primFontSz` or `secFontSz` takes the greatest whole number of points at which the text fits, or its floor when none does. Text without such a rule keeps its size.
5. For each `equ` font-size group, set every member's size to the group minimum and lay out again.
6. Record a `SmartArtFitReport`; when text still overflows, report PS1813 (information) and keep the floor size.

Vertical text (`txBlDir` = `vert`) lays lines top to bottom with the text rectangle's width and height swapped. The margins stay at their sides of the shape. `autoTxRot` is `upr` by default. It cancels the rotation of the shape in quarter turns; from 0° to 45°, 135° to 225° and 315° to 360°, both ends included, the text runs along the width of the shape, else along its height. `grav` turns the text around when the rotation of the shape is between 90° and 270°, without these two. `none` leaves the text as it is in the shape. In a shape with bullets, the parameters for children (`shpTxLTRAlignCh`, `shpTxRTLAlignCh`, `txAnchorVertCh`, `txAnchorHorzCh`) hold for all of its paragraphs, by default at the top and at the side where lines begin; in other shapes those for parents hold (`parTxLTRAlign`, `parTxRTLAlign`, `txAnchorVert`, `txAnchorHorz`), by default in the middle.

### 6.8 Layout engine

Phases for one diagram:

1. Take the presentation tree (rebuilding it if stale) and the effective variables.
2. Collect, for every presentation node, the constraints and rules of its layout node and those of ancestors that target it through `for` = `ch` or `des` with matching `forName` and `ptType` (the filter tests the data point the target node is associated with).
3. Evaluate constraints top-down (parent before children), each node's constraints in document order. A reference reads the referenced node's value of `refType`, evaluating it first if needed (memoized). `refFor` = `self` refers to the declaring node, `ch` and `des` to its children or descendants with matching `refForName` and `refPtType`; when several match, the first in presentation-tree order is used. With `refType` = `none` the value is `val`; otherwise it is `fact` × the reference, or `val` when the reference does not resolve. A cycle uses the algorithm default for the value that closes it (PS1812).
4. Apply relational constraints: `gte` and `lte` record lower and upper bounds that clamp the value; `equ` links values into a group resolved after evaluation (font sizes take the minimum, other types the first member's value).
5. Run each node's algorithm bottom-up for sizes and top-down for positions: children get sizes from their constraints or the algorithm default, then the parent's algorithm positions and, when needed, uniformly scales them inside its box.
6. The frame is the box of the root, whose algorithm scales the content to it. An aspect ratio (`ar`) shrinks the box and centers it on the axis that has slack; a root with a width or height of its own gets that size, at most the frame, in the corner of the frame.
7. Fit text (section 6.7). If content still does not fit, apply the rules in document order: each rule moves its target value toward `val` (or toward `fact` × the current value when `val` is NaN), never past `max` when `max` is not NaN, in the font-size steps of section 6.7 or, for lengths, by doubling the value until the content fits and halving back until at most 2 % is left; `INF` is a valid `val` meaning unbounded growth. After each rule, relayout from phase 3. Stop at the rule-iteration limit (section 8.3).
8. Emit output shapes in z-order: presentation-tree order where `chOrder` = `b` places a node's children below it and `t` above it, then the shapes with a `zOrderOff` moved one after the other. Each shape has two places in this order, one for itself and one for its text, and `zOrderOff` counts places.

Units. Font-size constraints and rules (`primFontSz`, `secFontSz`) are in points. Angles (`stAng`, `spanAng`, `dgm:shape@rot`) are in degrees. Ratios (`pyraAcctRatio`, `ar`, factors) are unitless. Margins (`lMarg`, `tMarg`, `rMarg`, `bMarg`) are in points, and all other absolute lengths of `dgm:constr@val` and `dgm:rule@val` are in millimeters (open question 2). A reference copies the number, without a conversion between the two. The engine computes in millimeters and rounds to EMU once (FR-SMA-185).

Values that no constraint sets (FR-SMA-159): `w` and `h` are 100 mm in a flow and the size of the box in a `composite`; `primFontSz` is 36 and `secFontSz` 0.78 × `primFontSz`; margins are 0.56 × the font size; `begPad` is 0.22 and `endPad` 0.25 × `connDist`; `pyraAcctRatio` is 0.33. A constraint of the nearest ancestor wins over one of a farther ancestor and over one of the item itself; the item's own bounds and its own `equ` with a reference work on the result. SmartArt text has the line height of the font (ascender, descender and line gap of `hhea`). Where PowerPoint measures otherwise than this section says, the [engine notes](../smartart/engine-notes.md#layout-of-the-diagram) have the case.

Algorithm defaults and specifics (parameters named in FR-SMA-170 to FR-SMA-179; default parameter values are the ECMA-376 schema defaults):

| Algorithm | Behaviour |
|---|---|
| `composite` | Child boxes come from their constraints relative to the composite's box (`l`, `t`, `w`, `h`; `r`, `b`, `ctrX`, `ctrY` derive the missing ones). An unconstrained child fills the box. `ar` > 0 fixes the box's width-to-height ratio, shrinking the box inside its parent. |
| `lin` | Children follow `linDir` (default `fromL`). Total length = sum of child lengths along the flow + spacing (`sp`, `sibSp`, or space children). When the total exceeds the box, all children and spaces scale uniformly. `chAlign` aligns the row across the flow; `nodeHorzAlign` and `nodeVertAlign` align each child in its slot; `fallback` `1D` lets scaling shrink only the flow dimension, `2D` both. |
| `snake` | Lines start at `grDir` (default `tL`) and run along `flowDir` (`row` or `col`); `contDir` = `revDir` reverses every other line. With `bkpt` = `endCnv`, the engine evaluates every line count from 1 to n and keeps the one giving the largest uniform child scale (ties: fewer lines); `bal` balances counts across lines; `fixed` uses `bkPtFixedVal` children per line. `off` = `ctr` centers an incomplete last line. |
| `cycle` | Child k (0-based) sits at angle `stAng` + k × `spanAng` / n when `spanAng` is 360, else k × `spanAng` / (n − 1); 0° is at the top and angles grow clockwise. The circle diameter is `diam` or the largest that fits the box after subtracting the child size. `ctrShpMap` = `fNode` puts the first child at the center; `rotPath` = `alongPath` rotates each child by its angle. |
| `pyra` | Levels stack along `linDir` (`fromT` or `fromB`) with equal heights; level shapes widen linearly toward the base. Accent shapes for a level sit before or after it (`pyraAcctPos`) and take `pyraAcctRatio` of the width; `pyraAcctTxMar` = `stack` aligns accent text to the level, `step` offsets it. |
| `hierRoot` | Places the root shape relative to its child block per `hierAlign` (default `tCtrCh`: on top, centered over the children). `CtrCh` is the middle between the first and the last child root, `CtrDes` that of all descendants; at an edge the root moves outward by `alignOff` × its size. Assistants stand between the root and the reports, in the order root, assistants, reports, `sp` apart. |
| `hierChild` | Lays out child subtrees along `linDir` (default `fromL`) with `sibSp` spacing, aligned by `chAlign`; assistants and other secondary children follow `secLinDir` and `secChAlign` between the parent and the main children. Subtrees move together across the flow until their outlines are `sibSp` apart, and along it by their bounding boxes. With `secLinDir` the children go in pairs, `secSibSp` apart in the pair and `sibSp` between the pairs. A hierarchy that is too large shrinks as a whole, distances included. Branch styles are not hard-coded: definitions read `hierBranch` with `dgm:if func="var"` and choose parameters. |
| `conn` | Connects `srcNode` and `dstNode` in the items before and after it in its parent. Without names, or with names that nothing has, it connects the items before and after it that show data and have a shape, or the parent and the child of its transition; in hierarchies, the boxes of the two roots. `connRout` `stra` (default) draws a straight line, `bend` an elbow whose bend is `bendDist` (default half of the way) from the end that `bendPt` names, `curve` and `longCurve` a half circle over the line between the points, clockwise and counterclockwise. `dim` `2D` (default) makes an arrow shape of the height `h`, with `stemThick` (0.6 × `h`), `wArH` (0.5 × `h`) and `hArH` (`h`); a `bend` is always a line; `1D` makes a line with arrowheads; `cust` puts the shape of the layout node in the box of the line. An end has an arrowhead by default, a begin has none. Without `begPts` and `endPts` the points are the sides that face each other: left and right for shapes beside each other, else top and bottom, or a side and the top or bottom when a middle is beyond the edge of the other shape. `auto` in a list takes the point where the line between the centers leaves the shape, and `radial` one on the circle of a `cycle`. `begPad` and `endPad` shorten the way. |
| `sp` | Occupies its constrained size; no output shape. |
| `tx` | Text placement inside the shape as in section 6.7; anchors and alignment come from the `tx` parameters, with parent and child text aligned separately for left-to-right and right-to-left. |

Reversal. A definition reads `dir` with `dgm:if func="var"` and chooses the mirrored parameters: `fromR` for `fromL`, the other side of `hierAlign`, a negative `spanAng` for a cycle that runs counter-clockwise. The engine does not mirror by itself, because PowerPoint does not. Text direction is not mirrored.

### 6.9 Drawing freshness and save

The drawing becomes `Stale` when any of these change: the node tree (add, remove, move, promote, demote, assistant flag), text of a node or transition point, per-node formatting or custom placement, a definition, reversal, background or whole-diagram formatting, the frame's width or height, or the theme fonts of the hosting part's theme. Moving the frame, renaming it, changing its alt text or z-order does not.

Save, per diagram:

```
if presentationTreeStale:  rebuild presentation points with the core builder (FR-SMA-207)
switch (DrawingState, policy):
    (Fresh, _)                     -> write the drawing as is (verbatim when unchanged)
    (Stale or Absent, Regenerate)  -> if SaveOptions.Layout has ISmartArtLayoutService:
                                          drawing = service.Layout(frame); write it; DrawingState = Fresh
                                      else: omit drawing part and dsp:dataModelExt; count for PS1806
    (Stale, KeepStale)             -> write the stale drawing
    (_, Omit)                      -> omit drawing part and dsp:dataModelExt
report PS1806 once with the count of omitted drawings
```

The policy is `PptxSaveOptions.SmartArtDrawing` (`SmartArtSavePolicy`: `Regenerate`, `KeepStale`, `Omit`). `KeepStale` with an absent drawing omits it and counts it. `Omit` applies to every diagram, also to one without edits, and counts each drawing that is left out. When the service cannot lay the diagram out (PS1805), the drawing is omitted and counted like one without a service.

PowerPoint lays out a diagram from its data and layout parts when it opens a file, whether or not the file has a drawing (observed with two layouts, see the [engine notes](../smartart/engine-notes.md); to be confirmed per layout family by TR-SMA-017); consumers without a layout engine then show nothing for that frame, which is why `Regenerate` is the default and the rendering package registers the service by default.

Save compares the content of each loaded diagram with its parts and writes only the parts that differ; the comparison is one of content, so an edit that was taken back changes nothing. Every other part is copied byte for byte: a diagram without edits keeps all of its parts, also a drawing that is damaged or over a limit, and is not counted in PS1806. The data part of an edited or repaired diagram is written from the model. A repair (section 8.2) does not make the drawing stale. When an edit made the drawing stale, or the drawing of an edited diagram cannot be read, the drawing counts as stale or absent in the rules above. Edited shapes of a fresh drawing are written into the drawing part; when that drawing is omitted, PS1816 reports them, once per frame. Such edits reach only programs that draw the cache, because PowerPoint lays the diagram out from the data part ([engine notes](../smartart/engine-notes.md)).

### 6.10 Organization-chart branch styles

The hierarchy-root presentation point of a node is the presentation point associated with it whose layout node runs the `hierRoot` algorithm. `SetBranchStyle` writes `dgm:presLayoutVars/dgm:hierBranch@val` there; when the layout has no such point for the node, it writes to the node's primary presentation point, where the value is stored but unused (FR-SMA-233). The variable applies to the node's descendants through FR-SMA-138, so setting a branch on a manager changes how that manager's subordinates hang.

### 6.11 Creating a diagram

`AddSmartArt` takes the three definitions from the library (throwing `FeatureNotSupportedException` when one is not available), creates the frame with the given bounds, creates the document point with `loTypeId`, `loCatId`, `qsTypeId`, `qsCatId`, `csTypeId` and `csCatId`, adds the nodes (section 6.2), builds the presentation tree and leaves the drawing `Absent`. The drawing is generated at save (section 6.9) or by `RefreshDrawing`.

### 6.12 Convert to shapes

1. Obtain a fresh drawing (cached, or from the layout service; otherwise fail per FR-SMA-223).
2. Create a `GroupShape` with the frame's `cNvPr` and transform; its child extents equal the frame extents, so drawing coordinates map one to one. The background and outline of the diagram become a rectangle behind the shapes, and the scene of the quick style becomes that of the shapes.
3. For each drawing shape in z-order, create an `AutoShape` with the shape's transform, geometry, `spPr`, style reference and text. Resolve `dsp:txXfrm` per FR-SMA-222: insets count from the text rectangle of the geometry, and a shape that is turned or flipped, or whose text is, gets a separate text box. The text gets the color of the colors definition, which the drawing part does not have. Preserved XML that names relationships of the drawing part is left out.
4. Copy image and hyperlink relationships into the hosting part; replace the frame in the shape tree; delete unreferenced diagram parts.
5. Remove animation steps targeting diagram elements (FR-SMA-225).

### 6.13 Layout recommendation (enhancement)

Features of a node tree: C top-level nodes, N visible nodes, D maximum depth, maximum and mean text length in characters, whether any node is an assistant, and whether any node has a picture.

1. Candidates are the available layouts (filtered by `Category` when given). A layout whose `displayedDepth` is below D, that lacks assistant support when the tree has assistants, or that has picture shapes when the tree has none (or none when it has pictures) is excluded, unless FR-SMA-261 readmits it.
2. Score = 50 × capacity fit + 30 × text fit + 20 × structure fit, each in [0, 1]. Capacity fit is 1 when C ≤ `recommendedMaxNodes`, else max(0, 1 − (C − max) / max). Text fit is min(1, `textCapacity` / longest text), where `textCapacity` is an identity-table field E18 measures per layout with the engine at the layout's default frame size. Structure fit is 1 when the tree's class (flat for D = 1, two-level for D = 2, deep for D ≥ 3, organization when assistants exist) is the layout's primary class in the identity table, 0.5 when it is a supported class, 0 otherwise.
3. Ties break by identity-table priority (P0 first), then ordinal member name.
4. Each component contributes one reason in plain English with its numbers, for example "shows 3 levels; tree depth is 3" or "12 top-level nodes exceed the recommended 8".

### 6.14 Outline and bullet conversions (enhancement)

Outline text: blank lines are ignored; the first indented line fixes the indentation unit (a tab counts as one unit); a leading marker (`-`, `*`, `•`, digits or a letter followed by `.` or `)`) and the following space are removed; a line indented more than one unit deeper than the previous line is rejected (operation error PSA1816 with the line number).

Text to SmartArt: each non-empty paragraph becomes a node at level `lvl` + 1; a paragraph more than one level deeper than its predecessor attaches to the nearest shallower predecessor. Runs, run formatting and hyperlinks move into node text; the frame takes the shape's bounds, z-position, name and alt text; the shape is removed.

SmartArt to text: a text box with the frame's bounds and identity receives one paragraph per visible node in pre-order (hidden nodes only with `IncludeHiddenNodes`), level = node level − 1, bullets on, runs copied with their formatting and, when known, the fitted size as the declared size.

### 6.15 Accessible summaries (enhancement)

The alt-text candidate is the category template applied to the layout title, the visible node count and the top-level node texts, for example "Basic Process diagram with 3 steps: Plan, Build, Test." Texts are joined until `MaxAltTextLength` would be exceeded, then cut at a word boundary with "…". The reading-order text has one line per visible node in pre-order, prefixed by two spaces per level below 1 and "- ". Both use document text only as data ([38] §5.4). With `SmartArtTagging.StructuredList`, scene construction tags the node tree as nested lists instead of a figure (FR-SMA-272).

### 6.16 Explainable layout trace (enhancement)

A trace entry names the presentation node, its node key when it shows a node, the step kind (`Constraint`, `Rule`, `FontFit`, `FrameFit`, `Fallback`), the definition element path (for example `layoutNode[@name='diagram']/constrLst/constr[3]`) and a detail string with the values involved. Hidden-node reasons come from the builder: `DepthNotShown` when no iteration navigates to the node's depth, `TypeFiltered` when a point filter removed it, `CountLimited` when `cnt`, `st` or `step` skipped it, and `ConditionExcluded` when the branch that would show it was not taken. Traces are collected only on request and are budgeted like other `DeckView` content.

## 7. Rendering rules

Scene construction ([24](24-scene-construction.md)) asks this chapter for the output shapes of a frame and renders them like auto shapes.

| ID | Requirement | Pri | MS | Verify |
|---|---|---|---|---|
| RR-SMA-001 | A SmartArt frame MUST render as its output shapes in z-order, mapped from frame-relative drawing coordinates (SR-SMA-102) to the page by the frame transform. | P0 | M4 | V |
| RR-SMA-002 | With a `Fresh` drawing, rendering MUST use the cached drawing shapes and MUST NOT run the layout engine. | P0 | M4 | U |
| RR-SMA-003 | With a `Stale` or `Absent` drawing, rendering MUST run the layout engine and render its output; if the engine fails, rendering MUST fall back to the stale cached drawing when one exists (PS1805) and otherwise draw nothing for the frame. | P1 | M4 | V |
| RR-SMA-004 | Each output shape MUST be rendered through the [24] shape pipeline (geometry, fill, line, effects, 3D, text) exactly as an auto shape with the same properties. | P0 | M4 | V |
| RR-SMA-005 | A shape with a text transform (`dsp:txXfrm` or its engine equivalent) MUST lay out and draw its text in that rectangle and rotation instead of the shape's own text rectangle. | P0 | M4 | V |
| RR-SMA-006 | Style references MUST resolve against the theme of the hosting part, and scheme colors through the hosting slide's color map. | P0 | M4 | V |
| RR-SMA-007 | `dgm:bg` MUST fill the frame rectangle behind all diagram shapes, and `dgm:whole` MUST stroke the frame rectangle above the background and below the shapes (order confirmed by TR-SMA-006). | P1 | M4 | V |
| RR-SMA-008 | Placeholder prompt text (`phldrT`) of empty nodes MUST NOT be rendered unless `RenderOptions.ShowPlaceholderPrompts` is set. | P1 | M4 | V |
| RR-SMA-009 | An empty picture placeholder (`blipPhldr` without an image) MUST render its fill and line only, with no placeholder icon. | P1 | M4 | V |
| RR-SMA-010 | Shapes whose layout node sets `hideGeom` MUST render their text only. | P1 | M4 | V |
| RR-SMA-011 | Diagram shapes MUST NOT be clipped to the frame bounds. | P1 | M4 | V |
| RR-SMA-012 | Hidden nodes MUST NOT produce visual output. | P1 | M4 | V |
| RR-SMA-013 | By default (`SmartArtTagging.Figure`), a non-decorative frame MUST be emitted as a `Figure` structure tag with the frame's alt text, containing node text in node pre-order; a decorative frame MUST be emitted as an artifact (FR-SMA-272 adds a structured-list mode). | P1 | M4 | U |
| RR-SMA-014 | Quick-style 3D (scene, shape 3D, text 3D) MUST render through the [10] and [24] 3D path with one coherent scene per diagram (FR-SMA-114). | P2 | M4 | V |
| RR-SMA-015 | Vision renders ([38] §8) MUST be able to mark individual nodes with refs `…/node:<key>`, using the union of the node's shape bounds. | P1 | M4 | V |
| RR-SMA-016 | A frame whose data model failed to load but whose drawing loaded MUST render the drawing as a read-only diagram. The frame is an `UnknownGraphicFrame` (FR-SMA-411), so that it is not edited and its parts are saved as they are. | P1 | M4 | V |
| RR-SMA-017 | Each frame's shapes MUST be emitted inside one display-list group (the element of the frame and its structure tag) so backends can keep the diagram as a unit; the transforms of the shapes are those to the page. | P2 | M4 | U |

## 8. Errors, limits and security

### 8.1 Diagnostics

| Code | Severity | When |
|---|---|---|
| PS1801 | Warning | A diagram part is missing, unreadable or of the wrong type ({reason}). Without its data model or a required part, the frame is kept as an `UnknownGraphicFrame`; an unreadable drawing or definition is missing from the diagram. The parts are preserved |
| PS1802 | Warning | Data model structure repaired: no or several document points, a `parOf` cycle, an orphan node, a missing `ptLst` |
| PS1803 | Warning | Duplicate model ID renumbered |
| PS1804 | Warning | Dangling connection or transition reference removed, or a missing transition point created |
| PS1805 | Warning | The layout definition could not be evaluated; the cached drawing (or nothing) is rendered |
| PS1806 | Warning | {count} SmartArt diagrams were saved without a drawing, because theirs was stale or absent and no layout service was available |
| PS1807 | Info | No drawing part at load; the engine lays the diagram out when it is rendered |
| PS1808 | Warning | A SmartArt limit was exceeded (limit name and value) |
| PS1809 | Warning | A definition part is missing ({definitions}); the library definition named by the document point was substituted |
| PS1810 | Info | An unknown or unsupported definition feature was approximated (algorithm, parameter value, style label, function value) |
| PS1811 | Warning | A `forEach@ref` cycle was stopped |
| PS1812 | Warning | A constraint dependency cycle was broken |
| PS1813 | Info | Node text does not fit after all rules (node key, overflow in points) |
| PS1814 | Warning | Animation targets of deleted or converted diagram elements were removed |
| PS1815 | Info | A diagram part shared by several frames was split into per-frame copies |
| PS1816 | Warning | Edits to the SmartArt diagram {frame} could not be written: {reason} |
| PS1817 | Error | The SmartArt library entry {entry} has no definition in this build |

### 8.2 Repair

| ID | Requirement | Pri | MS | Verify |
|---|---|---|---|---|
| FR-SMA-400 | A data model without a document point MUST get one, with all parentless nodes attached in `ptLst` order; with several, the first MUST be kept and the others turned into its top-level nodes; both cases report PS1802. | P0 | M4 | U |
| FR-SMA-401 | A `parOf` cycle MUST be broken by removing the connection that closes it (the later in `cxnLst` order) and attaching the cut subtree to the document point, reporting PS1802. | P0 | M4 | U |
| FR-SMA-402 | A node without an incoming `parOf` MUST be attached to the document point after its existing children; a node with several MUST keep the first in `cxnLst` order; a `parOf` connection to a point that is no node MUST be removed; all three report PS1802. Model IDs that repairs at load create are seeded by the data part name, so that the same file is repaired the same way; a created document point takes the lowest unused integer. | P0 | M4 | U |
| FR-SMA-403 | Later duplicates of a model ID MUST get new deterministic IDs, with ambiguous references resolved to the first holder, reporting PS1803. | P0 | M4 | U |
| FR-SMA-404 | Connections to missing points MUST be removed, missing transition points created, orphan transition points removed and `srcOrd` gaps renumbered, reporting PS1804. | P0 | M4 | U |
| FR-SMA-405 | A missing layout, colors or quick-style part MUST be replaced by the library definition named in the document point's property set when available (PS1809), and otherwise the frame MUST fall back as in SR-SMA-001. | P1 | M4 | U |
| FR-SMA-406 | Repairs MUST change only the model; a repaired diagram MUST no longer be eligible for verbatim part copy. With `RepairPolicy.Strict` ([07] FR-DOM-304), a data model that needs a repair reported with PS1802, PS1803 or PS1804 MUST make the load throw `CorruptDocumentException` instead. | P1 | M4 | R |

### 8.3 Limits

The limits are members of `ResourceLimits` ([05]); the default is that of the `Server` preset.

| Limit | Default | Effect when exceeded |
|---|---|---|
| `SmartArtMaxPoints` | 20,000 points and connections per data model | Load: frame kept as `UnknownGraphicFrame`, PS1808 |
| `SmartArtMaxDefinitionDepth` | 64 nested layout elements, the root layout node being the first | The definition, which is read on first use, counts as unreadable; the frame keeps its diagram and parts, PS1808 |
| `SmartArtMaxPresentationPoints` | 100,000 per build | Build stops, previous tree kept, PS1808 |
| `SmartArtMaxIterationResults` | 10,000 points per iteration step | Build stops, PS1808; so does one whose iterations walk over 1,000 times as many points |
| `SmartArtMaxConstraintEvaluations` | 1,000,000 per layout | Layout fails, RR-SMA-003 fallback |
| `SmartArtMaxRelayouts` | 1,000 per layout | Layout keeps the last result, PS1808 |

| ID | Requirement | Pri | MS | Verify |
|---|---|---|---|---|
| FR-SMA-410 | The limits above MUST be enforced with the defaults shown and MUST be configurable through the [05] limits options; counts, not wall-clock time, bound the engine (constraint C8 of [00]). | P0 | M4 | U |
| FR-SMA-411 | Exceeding a load-time limit MUST keep the frame as an `UnknownGraphicFrame` with its parts preserved; exceeding a layout-time limit MUST apply the RR-SMA-003 fallback; neither MAY throw from `Load` or rendering. The drawing part is a cache that is read on first access (NFR-SMA-001), so a limit or a fault found in it MUST leave the diagram editable without a drawing (`DrawingState` is `Absent`) with PS1808 or PS1801, instead of making the frame opaque. | P0 | M4 | U |
| FR-SMA-412 | The builder and engine MUST honour cancellation between phases and inside the relayout loop. | P1 | M4 | U |
| FR-SMA-413 | Diagram parts MUST be parsed with the [06] safe XML settings (no DTD processing, entity and depth limits), and `r:link` images MUST be resolved only through the caller's `IResourceResolver`. | P0 | M4 | F |
| FR-SMA-414 | Hostile definitions MUST NOT crash the engine: non-finite values MUST be clamped, negative sizes treated as 0, divisions guarded, and the only exceptions MAY be `ResourceLimitExceededException` and `OperationCanceledException`. | P0 | M4 | F |

## 9. Non-functional requirements

| ID | Requirement | Pri | MS | Verify |
|---|---|---|---|---|
| NFR-SMA-001 | Loading one diagram of 50 nodes (all five parts, no images) MUST take under 3 ms and allocate under 1 MB after warm-up. | P1 | M4 | B |
| NFR-SMA-002 | Building the presentation tree of a 100-node diagram with a built-in layout MUST take under 2 ms. | P1 | M4 | B |
| NFR-SMA-003 | Laying out a 50-node diagram with a P0 layout including text fitting MUST take under 25 ms, and a 500-node organization chart under 150 ms, on one thread after warm-up. | P1 | M7 | B |
| NFR-SMA-004 | Rendering a slide whose diagrams have fresh drawings MUST NOT invoke the engine and MUST cost at most 10% more than rendering the same shapes as auto shapes. | P1 | M4 | B |
| NFR-SMA-005 | Parsing one library definition on first use MUST take under 1 ms; all library definitions together MUST stay under 8 MB of managed memory and under 1.5 MB compressed in the assembly. | P2 | M7 | B |
| NFR-SMA-006 | Layout of different diagrams of an unmodified presentation MUST be safe to run in parallel, and library objects MUST be immutable. | P0 | M4 | U |
| NFR-SMA-007 | Engine memory MUST grow linearly with presentation points, and the relayout loop MUST NOT allocate beyond pooled buffers after the first iteration. | P2 | M7 | B |
| NFR-SMA-008 | Library resources MUST be read through manifest resource streams with no reflection, and the SmartArt code MUST produce no trim or AOT warnings. | P0 | M4 | C |

## 10. Test and acceptance

Corpus (`corpus/smartart/`, licensed per S36.02): team-created PowerPoint files for every built-in layout with 1, 3, 7 and 12 nodes and up to three levels; every color style and quick style on Basic Block List and Organization Chart; edit scenarios (each typed edit saved by PowerPoint after the same edit by hand); licensed third-party decks; generated stress files. PowerPoint reference renders come from the S36.04 pipeline. Files created in PowerPoint embed Microsoft's definitions; they are test inputs only and never copied into the library (FR-SMA-091).

| ID | Requirement | Pri | MS | Verify |
|---|---|---|---|---|
| TR-SMA-001 | Unit tests MUST cover invariants I1–I9 after every edit kind, including edge positions and empty diagrams. | P0 | M4 | U |
| TR-SMA-002 | Every corpus diagram (at least 300 diagrams over at least 60 layouts) MUST round-trip with no semantic XML difference in its five parts, including frames placed at varied slide positions to confirm SR-SMA-102. | P0 | M4 | R |
| TR-SMA-003 | Files created and edited through every typed edit and operation MUST open in PowerPoint without repair (Windows runner with PowerPoint, nightly). | P0 | M4 | M |
| TR-SMA-004 | Every written diagram part MUST validate against the ECMA-376 `dgm` and [MS-ODRAWXML] `dsp` schemas. | P0 | M4 | C |
| TR-SMA-005 | For each P0 and P1 layout, engine output for the corpus files MUST match the drawing PowerPoint wrote: same shape count and preset types, each shape's bounds within 1.5% of the frame's larger dimension, rotation within 0.5°, fitted font size within 1 pt and colors within ΔE2000 1. | P1 | M4 | V |
| TR-SMA-006 | Visual regression of the SmartArt visual set against PowerPoint renders MUST reach median SSIM ≥ 0.97 and p05 ≥ 0.93, with fill colors within ΔE2000 2. | P1 | M4 | V |
| TR-SMA-007 | Editing scenario tests MUST compare data-model XML snapshots for add, insert, remove (both modes), move, promote, demote, assistant, text, formatting, layout, colors, quick style and reversal. | P0 | M4 | U |
| TR-SMA-008 | Builder tests MUST use synthetic definitions that exercise every axis, point filter, function, operator, list-valued iteration, `forEach@ref` and `choose`/`else` path. | P1 | M4 | U |
| TR-SMA-009 | Constraint and rule tests MUST use synthetic definitions covering assignment, references, `equ`, `gte`, `lte`, dependency cycles, growth to `INF` and rule exhaustion. | P1 | M4 | U |
| TR-SMA-010 | Color application tests MUST cover `span`, `cycle` and `repeat` with K = 1…5 colors, N = 1…12 shapes, both hue directions and missing style indexes. | P1 | M4 | U |
| TR-SMA-011 | Library tests MUST check for every definition: schema validity, `Validate()`, layout of the sample counts without warnings, identity-table agreement and the provenance header. | P1 | M4 | C |
| TR-SMA-012 | Fuzzing ([36] harness) MUST run on the data, definition and drawing parsers and on the builder and engine with mutated definitions, with no crash, hang or unbounded allocation. | P0 | M4 | F |
| TR-SMA-013 | Every SmartArt operation MUST have tests for valid apply, each error code, dry run and rollback (TR-AIX-002 of [38]). | P0 | M4 | U |
| TR-SMA-014 | Every SmartArt lint rule MUST have positive and negative fixtures, and its suggested operations MUST clear or reduce the finding (TR-AIX-004 of [38]). | P0 | M4 | U |
| TR-SMA-015 | `DeckView` snapshot tests MUST cover SmartArt at all five detail levels, budget truncation and hidden nodes. | P0 | M4 | U |
| TR-SMA-016 | Applying the same edits twice to the same input MUST produce byte-identical packages. | P0 | M4 | R |
| TR-SMA-017 | For each P0 layout, a file saved with a stale drawing and no layout service MUST report PS1806 and open in PowerPoint with the diagram laid out. | P0 | M4 | M |
| TR-SMA-018 | `ConvertToShapes` output MUST render with SSIM ≥ 0.99 against the SmartArt it replaced. | P1 | M4 | V |
| TR-SMA-019 | Benchmarks MUST measure NFR-SMA-001 to NFR-SMA-005 and NFR-SMA-007 in the [35] suite. | P1 | M7 | B |
| TR-SMA-020 | E18 MUST close when all P0 requirements are done, TR-SMA-002, TR-SMA-004, TR-SMA-005 and TR-SMA-006 pass for the P0 and P1 layouts, and every SmartArt operation and lint rule is in the agent catalog. | P0 | M4 | M |
| TR-SMA-021 | A reviewed set of at least 40 node trees with expected top-three layouts MUST guard the recommender (FR-SMA-260) against regressions, and outline fixtures MUST cover every marker and indentation error case. | P1 | M6 | U |
| TR-SMA-022 | A tagged PDF containing SmartArt in both tagging modes MUST pass PDF/UA validation (veraPDF), and summary and trace outputs MUST have snapshot tests. | P2 | M6 | C |

## 11. Feature coverage matrix

| Aspose.Slides type | PowerSharp equivalent | Requirements | Pri | Notes |
|---|---|---|---|---|
| `SmartArt.ISmartArt`, `SmartArt.SmartArt` | `SmartArtFrame` with `SmartArtDiagram` (`Nodes`, `GetAllNodes`, `Layout`/`SetLayout`, `QuickStyle`/`SetQuickStyle`, `ColorStyle`/`SetColorStyle`, `IsReversed`/`SetReversed`); `ShapeCollection.AddSmartArt` | FR-SMA-001..010, FR-SMA-054..057, FR-SMA-311 | P0 | Graphic-frame members (bounds, name, alt text, hyperlinks) come from [09] |
| `SmartArt.ISmartArtNode`, `SmartArt.SmartArtNode` | `SmartArtNode` (`Children`, `GetDrawingShapes`, `Text`, `IsAssistant`/`SetAssistant`, `Level`, `Position`/`MoveTo`, `IsHidden`, `BranchStyle`/`SetBranchStyle`, `Format`, `Remove`) | FR-SMA-020..031, FR-SMA-040..049, FR-SMA-060..066, FR-SMA-230..234 | P0 | Bullet fill: secondary presentation points through `Format.GetShape(presName)` |
| `SmartArt.ISmartArtNodeCollection`, `SmartArt.SmartArtNodeCollection` | `IReadOnlyList<SmartArtNode>` (`SmartArtDiagram.Nodes`, `SmartArtNode.Children`) with `AddNode`, `InsertNode`, `RemoveNode`, `AddChild`, `InsertChild` | FR-SMA-040..043 | P0 | Add-by-position maps to `InsertNode`/`InsertChild` |
| `SmartArt.ISmartArtShape`, `SmartArt.SmartArtShape` | `SmartArtDrawingShape` (cache; edits belong to the data model); shape type through `SmartArtShapeFormat.SetGeometry`; text through the node's `Text` | FR-SMA-029, FR-SMA-062, SR-SMA-100..107 | P1 | Drawing shapes are derived; edits go to the data model |
| `SmartArt.ISmartArtShapeCollection`, `SmartArt.SmartArtShapeCollection` | `IReadOnlyList<SmartArtDrawingShape>` from `SmartArtNode.GetDrawingShapes()` and `SmartArtDrawing.Shapes` | FR-SMA-029 | P1 | |
| `SmartArt.OrganizationChartLayoutType` | `OrgChartBranchStyle` (`Standard`, `BothHanging`, `LeftHanging`, `RightHanging`, `Initial`) | FR-SMA-230..234, FR-SMA-318 | P1 | Spelling corrected (`Standard`) |
| `SmartArt.SmartArtColorType` | `SmartArtColorStyle` (38 members) and `ColorsDefinition` | FR-SMA-090, FR-SMA-093, FR-SMA-098, FR-SMA-110..118 | P1 | Identifier table in section 3.8 |
| `SmartArt.SmartArtLayoutType` | `SmartArtLayout` (135 built-in members plus `Custom`) and `LayoutDefinition` | FR-SMA-090..097, FR-SMA-130..197 | P1 | 1.0 subset in section 3.8; the rest P2 |
| `SmartArt.SmartArtQuickStyleType` | `SmartArtQuickStyle` (14 members) and `QuickStyleDefinition` | FR-SMA-090, FR-SMA-093, FR-SMA-099, FR-SMA-113..114 | P1 | `IntenseEffect` spelling corrected |

## 12. AI surface

### 12.1 DeckView fields

A SmartArt frame appears in `DeckView` as a shape with `kind: "smartArt"`, a `smartArt` object with the diagram-wide fields and, beside it, the node tree `nodes` (child nodes of a `DeckView` are fields of a node, never members of a value).

| Detail level | Fields |
|---|---|
| `Outline` | None beyond the generic shape entry of [38] |
| `Content` | `layout` (`member`, and for a custom layout `name` holding the document's layout title as data), `nodes`: tree of `{ref, id, text, level, isAssistant, children}` in pre-order; hidden nodes omitted unless `IncludeHidden`; `summary` (alt-text candidate, FR-SMA-273) |
| `Layout` | `category`, `reversed`, `recommendedMaxNodes`, `displayedDepth`; per node `bounds` (EMU and percent of slide) when the drawing is fresh or rendering is available |
| `Style` | `colorStyle`, `quickStyle` (member names, or `custom`); per node `overrides` (declared fill, line, geometry) and `fontSizePt` (fitted size when known) |
| `Full` | per node `hidden`, `hiddenReason` and `modelId`; `drawing` (`fresh`, `stale`, `absent`), `customDefinitions` (`layout`, `colors`, `quickStyle` booleans), `layoutUniqueId`, transition texts; `trace` when the scope is this one frame (FR-SMA-282) |

```json
{ "ref": "slide:257/shape:6", "kind": "smartArt",
  "smartArt": { "layout": { "member": "BasicProcess" } },
    "nodes": [
      { "ref": "slide:257/shape:6/node:4", "id": 4, "text": "Plan", "level": 1, "isAssistant": false, "children": [] },
      { "ref": "slide:257/shape:6/node:1203994717", "id": 1203994717, "text": "Build", "level": 1, "isAssistant": false,
        "children": [ { "ref": "slide:257/shape:6/node:1871002316", "id": 1871002316, "text": "Tests", "level": 2,
                        "isAssistant": false, "children": [] } ] } ] }
```

Budgeting ([38] §5.3) truncates node trees in pre-order at node boundaries; a truncated subtree keeps its root with `"truncated": true`. Node text appears only in `text` fields, and layout titles only in `name` (custom layouts) or from the library (built-ins), never as field names ([38] §5.4). Retrieval chunks ([38] §10) include diagram text as one indented line per visible node.

### 12.2 Element refs

- The frame ref (`slide:<id>/shape:<id>`) addresses the diagram.
- `…/node:<key>` addresses a node by the key of section 3.6; `…/node:<key>/text`, `/para:<i>`, `/run:<i>` and `@a..b` ranges address its text body, so the generic text operations of [38] (`setText`, `replaceText`, `formatText`, `insertParagraph`, `deleteParagraph`) work on node text.
- Proposed input alias (needs [38] grammar change): `…/node#<n>` for the n-th node (1-based) in pre-order.

### 12.3 Operations

All operations follow the [38] envelope, validation pipeline and results. Common rules: a frame target must be a `SmartArtFrame` (PSA1801); a node target must resolve to a node of that diagram (PSA1802); positions are zero-based and must be within 0…count (PSA1809). `NodeSpec` = `{ text: string (≤ 4,000 characters), isAssistant?: bool, id?: integer (existing key, setSmartArtNodes only), children?: NodeSpec[] }`; a whole tree may hold at most 500 nodes and 10 levels, and assistants must have a parent node (PSA1805); an `id` may appear once (PSA1813).

| Operation | Parameters | Validation and effect | Errors |
|---|---|---|---|
| `addSmartArt` | `target` slide, layout or master ref; `layout` (layout member, identifier name or `auto`; default `BasicBlockList`); `bounds` {x, y, width, height} as in `addShape`; `nodes` NodeSpec[] or `outline` (nested list text, FR-SMA-265; absent: default node count, empty); `colorStyle` (default `ColoredFillAccent1`); `quickStyle` (default `SimpleFill`); `reversed` (false); `name`; `altText` (≤ 2,000 characters) | Layout and styles must be available in the library; width and height > 0; `nodes` and `outline` are exclusive. Returns the frame ref, node refs in pre-order and, for `auto`, the chosen layout with reasons and two alternatives | PSA1803, PSA1804, PSA1805, PSA1813, PSA1816, PSA3806 |
| `setSmartArtNodes` | `target` frame; `nodes` NodeSpec[] or `outline` | Replaces the tree per `SetNodes`; specs with `id` keep that node's formatting | PSA1801, PSA1802, PSA1805, PSA1813, PSA1816 |
| `setSmartArtStyle` | `target` frame; `colorStyle`; `quickStyle` | At least one parameter (PSA3805) | PSA1801, PSA1804 |
| `setSmartArtLayout` | `target` frame; `layout` (member, identifier name or `auto`); `keepNodeFormatting` (true) | Result warnings list nodes that become hidden; `auto` returns the chosen layout with reasons and two alternatives | PSA1801, PSA1803 |
| `setSmartArtReversed` | `target` frame; `reversed` bool | | PSA1801 |
| `setSmartArtBackground` | `target` frame; `fill`, `line`, `effects` payloads as in [38] `setFill`, `setLine`, `setEffects` | Payloads validated by the [10] rules | PSA1801 |
| `addSmartArtNode` | `target` frame (top level) or node (child); `position` (default end); `text`; `isAssistant` (false); `children` NodeSpec[] | Adding beyond the layout's `chMax` succeeds with a result warning and lint PSL1802 | PSA1801, PSA1802, PSA1805, PSA1809 |
| `deleteSmartArtNode` | `target` node; `mode` `subtree` (default) or `promoteChildren` | | PSA1802 |
| `moveSmartArtNode` | `target` node; `parent` node or frame ref; `position` | | PSA1802, PSA1808, PSA1809 |
| `promoteSmartArtNode` | `target` node | Outline semantics (section 6.2) | PSA1802, PSA1806 |
| `demoteSmartArtNode` | `target` node | | PSA1802, PSA1807 |
| `setSmartArtNodeAssistant` | `target` node; `isAssistant` bool | | PSA1802, PSA1805 |
| `setSmartArtNodeText` | `target` node; `text` (`\n` separates paragraphs) or `paragraphs` as in [38] `setText`; `expectText` guard | | PSA1802, PSA3802 |
| `setSmartArtNodeFormat` | `target` node; `shape` (`primary` default, `all`, or a presentation name); `fill`, `line`, `effects`; `geometry` (preset name); `placement` (CustomPlacement fields); `reset` (false, applied first) | At least one change (PSA3805) | PSA1802, PSA1812, PSA1814 |
| `setSmartArtNodePicture` | `target` node; `image` as in [38] `addPicture` | The node must have a picture shape in the current layout | PSA1802, PSA1815 |
| `setOrgChartBranch` | `target` node; `branch` `standard`, `bothHanging`, `leftHanging`, `rightHanging`, `initial` or null | The layout must read `hierBranch` | PSA1802, PSA1810 |
| `convertSmartArtToShapes` | `target` frame | Result lists the group ref as changed and the node refs as deleted | PSA1801, PSA1811 |
| `refreshSmartArtDrawing` | `target` frame or `deck` | Needs the rendering package's layout service | PSA1801, PSA1811 |
| `convertTextToSmartArt` | `target` text shape; `layout` (member, identifier name or `auto`, default `auto`); `colorStyle`; `quickStyle` | The shape must hold at least one non-empty paragraph; result lists the frame ref as changed (same shape ID) and the node refs as created | PSA1803, PSA1804, PSA1817, PSA3804 |
| `convertSmartArtToText` | `target` frame; `includeHiddenNodes` (false) | Result lists the text box ref as changed (same shape ID) and the node refs as deleted | PSA1801 |

| Code | Meaning | Hint given to the agent |
|---|---|---|
| PSA1801 | Target is not a SmartArt frame | Use `describe` to find a shape with `kind: "smartArt"` |
| PSA1802 | Node key not found in this diagram | Re-read the diagram; keys are listed in `smartArt.nodes` |
| PSA1803 | Unknown or unavailable layout | `found` lists the closest available layout members |
| PSA1804 | Unknown color style or quick style | `expected` lists the members |
| PSA1805 | Node tree invalid (size, depth, text length, top-level assistant) | Split content across diagrams or slides |
| PSA1806 | A top-level node cannot be promoted | Use `moveSmartArtNode` to reorder |
| PSA1807 | The node has no previous sibling to demote under | Move it after another node first |
| PSA1808 | A node cannot move under itself or its descendants | Choose a parent outside the subtree |
| PSA1809 | Position out of range | `expected` gives 0…count |
| PSA1810 | The operation does not apply to this layout | `found` names the layout; suggests an organization-chart layout |
| PSA1811 | A layout service is required | Load `PowerSharp.Rendering` or save once to refresh |
| PSA1812 | Unknown presentation shape name for this node | `expected` lists the node's shape names |
| PSA1813 | Duplicate node `id` in a node tree | Use each `id` once |
| PSA1814 | Unknown geometry preset | `expected` lists preset names ([09]) |
| PSA1815 | The node has no picture shape in this layout | Choose a picture layout with `setSmartArtLayout` |
| PSA1816 | Outline text has inconsistent indentation | `found` gives the line number; indent each level by one unit |
| PSA1817 | The shape has no non-empty paragraphs to convert | Add text first with `setText` |
| PSA1818 | The layout does not show every node (warning) | The result names it when an operation hides nodes; choose a layout that shows them with `setSmartArtLayout` |

### 12.4 Lint rules

| Rule | Severity | Package | Checks (threshold) | Suggested operations |
|---|---|---|---|---|
| PSL1801 | warning | core | More top-level nodes than the layout's `recommendedMaxNodes` (identity table; 8 when unknown) | `setSmartArtLayout` to a same-category layout with higher capacity; `duplicateSlide` plus `setSmartArtNodes` to split |
| PSL1802 | warning | core | Hidden nodes (count and keys) | `setSmartArtLayout` to a layout whose `displayedDepth` shows them; `promoteSmartArtNode` per hidden node |
| PSL1803 | info | core | Node with empty text | `setSmartArtNodeText`, or `deleteSmartArtNode` |
| PSL1804 | warning | rendering | Fitted font size below the minimum (default 10 pt) | `setBounds` with a larger frame; `setSmartArtLayout` to a roomier layout |
| PSL1805 | error | rendering | Node text overflows its shape at the rule floor (overflow in points) | `setBounds` with a larger frame; `setSmartArtLayout` |
| PSL1806 | info | core | Assistant in a layout that does not support assistants | `setSmartArtNodeAssistant` false; `setSmartArtLayout` to `OrganizationChart` |
| PSL1807 | info | core | Node text longer than the word limit (default 15 words) | None (content decision) |
| PSL1808 | info | core | Drawing stale in a deck saved without the rendering package (viewers without a layout engine show an empty frame) | `refreshSmartArtDrawing` |
| PSL1809 | info | core | Per-node overrides on more than half of the nodes | `setSmartArtNodeFormat` with `reset` per node; `setSmartArtStyle` |
| PSL1810 | info | core | Branch style declared in a layout that ignores it | `setOrgChartBranch` null |

How the suggestions are made:

- PSL1801: a layout is suggested when one of the category holds the nodes; otherwise the split. The nodes keep their IDs, so they keep their formatting.
- PSL1803: `deleteSmartArtNode`, with `mode` `promoteChildren` for a node with children; no suggestion for a top-level node with an assistant below it, which cannot stand on the top level.

Accessibility of the frame is covered by the generic rules: PSL3810 (missing alt text) and PSL3823 (contrast, computed on the engine's output shapes). SmartArt text is reported by PSL1804 instead of PSL3824 so a small diagram font yields one finding with diagram-specific fixes.

### 12.5 Requirements

| ID | Requirement | Pri | MS | Verify |
|---|---|---|---|---|
| FR-SMA-300 | `Describe` MUST emit the SmartArt fields of section 12.1 at each detail level, with a ref on every node. | P0 | M4 | U |
| FR-SMA-301 | Node trees in `DeckView` MUST be in pre-order, omit hidden nodes unless `IncludeHidden` or `Full`, mark hidden nodes at `Full`, and under a token budget MUST be truncated at node boundaries with truncated subtrees marked. | P0 | M4 | U |
| FR-SMA-303 | Document-derived strings (node text, custom layout titles) MUST appear only in `text` and `name` fields and MUST follow the escaping of [38] §5.4. | P0 | M4 | U |
| FR-SMA-304 | Retrieval chunks MUST include diagram text as one indented line per visible node. | P1 | M4 | U |
| FR-SMA-305 | `ElementRef` MUST parse, format and resolve `node:<key>` steps under SmartArt frames, including text steps and ranges after them. | P0 | M4 | U |
| FR-SMA-306 | Node refs MUST stay valid across every edit that does not delete the node, including moves, promotions, layout changes and save and reload. | P0 | M4 | U |
| FR-SMA-310 | Every operation in section 12.3 MUST have a JSON schema, a validator and an applier in the [38] operations engine. | P0 | M4 | U |
| FR-SMA-311 | `addSmartArt` MUST create the diagram as `AddSmartArt` does and return the frame ref and node refs in pre-order. | P0 | M4 | U |
| FR-SMA-312 | `setSmartArtNodes` MUST behave as `SetNodes`, keeping formatting of nodes named by `id`. | P1 | M4 | U |
| FR-SMA-313 | `setSmartArtStyle`, `setSmartArtLayout`, `setSmartArtReversed` and `setSmartArtBackground` MUST behave as the typed methods they wrap. | P1 | M4 | U |
| FR-SMA-314 | `addSmartArtNode`, `deleteSmartArtNode`, `moveSmartArtNode`, `promoteSmartArtNode`, `demoteSmartArtNode` and `setSmartArtNodeAssistant` MUST behave as the typed node methods. | P1 | M4 | U |
| FR-SMA-315 | `setSmartArtNodeText` and the generic text operations on node text refs MUST change only the node's text and honour `expectText`. | P0 | M4 | U |
| FR-SMA-316 | `setSmartArtNodeFormat` MUST apply `reset` first, then the given changes to the selected shapes. | P1 | M4 | U |
| FR-SMA-317 | `setSmartArtNodePicture` MUST accept the image sources of [38] `addPicture` and reject nodes without a picture shape (PSA1815). | P1 | M4 | U |
| FR-SMA-318 | `setOrgChartBranch` MUST write or remove the branch style and reject layouts that do not read `hierBranch` (PSA1810). | P1 | M4 | U |
| FR-SMA-319 | `convertSmartArtToShapes` and `refreshSmartArtDrawing` MUST use the layout service when present and fail with PSA1811 when it is needed and absent. | P1 | M4 | U |
| FR-SMA-320 | Operation errors MUST use codes PSA1801 to PSA1817 with JSON Pointer, target, expected and found values and the hints of section 12.3. | P0 | M4 | U |
| FR-SMA-321 | `ApplyResult` MUST list created, changed and deleted node refs, and warnings for nodes made hidden. | P0 | M4 | U |
| FR-SMA-322 | Dry run MUST leave the diagram untouched, and rollback MUST restore model IDs, keys and part contents exactly. | P0 | M4 | U |
| FR-SMA-330 | Lint rules PSL1801 to PSL1810 MUST be implemented with the severities, packages and configurable thresholds of section 12.4. | P1 | M4 | U |
| FR-SMA-331 | Findings MUST carry `suggestedOps` where section 12.4 lists them, and applying them MUST clear or reduce the finding. | P1 | M4 | U |
| FR-SMA-332 | Rendering-package rules MUST use the engine's fit reports, the same ones rendering uses. | P1 | M4 | V |
| FR-SMA-333 | PSL3810 and PSL3823 MUST evaluate SmartArt frames and output shapes, and PSL3824 MUST skip SmartArt text that PSL1804 covers. | P1 | M4 | U |
| FR-SMA-334 | Every PS18xx, PSA18xx and PSL18xx code MUST have an agent catalog entry with remediation text (FR-AIX-091). | P0 | M4 | C |

## 13. Open questions

1. Identifiers of team-authored definitions. Should library definitions carry PowerPoint's built-in `uniqueId` URNs (interoperability identifiers only, so PowerPoint treats them as the built-in entries) or PowerSharp URNs? Proposed default: PowerPoint's identifiers, with no Microsoft definition text copied. Measured: PowerPoint uses such a definition as it is, and reports and saves its identifier with the suffix `#1`. Decides: owner with counsel (FR-GEN-006). Tracked as D-043.
2. Unit of absolute lengths in `dgm:constr@val`. Settled by T18.18.01: millimeters, and points for font sizes and margins ([engine notes](../smartart/engine-notes.md#units)).
3. Units of the `prSet` `cust*` attributes. Settled by T18.18.01 with team-created files whose attributes were set in the data part: 100,000 is 100 %, sizes are EMU and angles 1/60,000 degree ([engine notes](../smartart/engine-notes.md#units)).
4. Does PowerPoint regenerate the drawing for every layout family when the drawing part is omitted (TR-SMA-017)? Proposed default: yes; if a family fails, the default save policy for it becomes `KeepStale` with PS1806. Decides: E18, then owner if the default changes.
5. Can PowerSharp write data models without presentation points and let PowerPoint rebuild them? Proposed default: no; always rebuild them (FR-SMA-207). Decides: E18.
6. Node addressing in [38]. Proposed: `node:` takes the node key of section 3.6, and `node#<n>` is added as an input alias. Decides: API review with the E38 owner. Resolved (lead, 2026-11-07): adopted in [38](38-ai-agent-interface.md) §4.1 (`node:` key, `node#n` alias, FR-AIX-210).
7. Promote semantics. Proposed default: outline semantics (following siblings become children), matching the PowerPoint text pane; to be confirmed by TR-SMA-007 against PowerPoint. Decides: E18 with API review.
8. Composition of the 1.0 layout subset (section 3.8). Proposed default: the 32 layouts listed. Decides: owner. Tracked as D-044.
9. Exact `dsp:cNvPr` and extension content PowerPoint writes in drawing parts (SR-SMA-107). Settled by T18.06.05: `id="0"` and an empty name everywhere, and no extension list ([engine notes](../smartart/engine-notes.md)).
10. Whether `ConvertToShapes` lives on the core frame type with an optional service (as specified) or only in `PowerSharp.Rendering`. Proposed default: core with optional service. Decides: API review.
11. Default tagging mode for PDF/UA-2 output. Proposed default: `Figure` with alt text (the alt-text candidate when the author gave none), `StructuredList` opt-in until veraPDF and screen-reader tests (TR-SMA-022) show it reads better. Decides: owner with the E27 owner. Tracked as D-045.
12. The state of a SmartArt drawing can be marked stale, but nothing does so until the editing tasks, also not on resize (section 6.9).
13. The data part of a diagram is loaded with the page, because PS1801 keeps the frame opaque. The layout definition and the drawing are read on first access (NFR-SMA-001); a drawing part with relationships is read with the page, because its images and hyperlinks belong to the presentation. `ParentTransition` and `SiblingTransition` can be null, and `Picture` is null for an empty picture placeholder until definitions are attached. No task raises PS1807 yet.
