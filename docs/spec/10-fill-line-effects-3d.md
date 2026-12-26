# 10. Fill, line, effects and 3D

Status: Draft 0.1 · Area code: FMT · Epic: [E10](../backlog/E10-fill-line-effects-3d.md) · Depends on: [01](01-architecture.md), [03](03-display-list.md), [04](04-core-primitives.md), [05](05-diagnostics-limits-resources.md), [07](07-document-model.md), [08](08-themes-styles.md), [09](09-shapes-geometry.md), [14](14-pictures-imaging.md), [21](21-pptx-io.md), [24](24-scene-construction.md), [38](38-ai-agent-interface.md)

## 1. Scope

In scope:

- The fill model and its PPTX mapping: no fill, solid, gradient (linear with angle and `scaled`; path gradients `circle`, `rect` and `shape` with focus rectangle; tile rectangle, tile flip, rotate-with-shape), pattern (54 presets with team-authored hatch definitions, foreground and background colors), picture (blip with embedded or linked image, compression state, image effects, SVG and Office image-layer extensions, source rectangle, stretch with fill rectangle, tile with offsets, scales, flip and alignment, DPI, rotate-with-shape), and group fill.
- Backgrounds of slides, layouts, masters, notes slides, notes masters and handout masters: `p:bg` with `p:bgPr` or `p:bgRef`, inheritance, and shapes that use the background fill (`useBgFill`).
- The line model and its PPTX mapping: width, cap, compound type, pen alignment, line fills, preset and custom dashes, joins and miter limit, head and tail ends, and Microsoft 365 sketched line styles.
- Effects: `a:effectLst` with all eight effects and the 20 preset shadows (team-authored definitions), preservation and approximate rendering of `a:effectDag`, all image (blip) effects of the inventoried Effects namespace with exact math, and preservation of Office picture corrections and artistic effects (`a14:imgProps`).
- 3D: `a:scene3d` (camera, light rig, backdrop) and `a:sp3d` (bevels, extrusion, contour, material, z offset), with documented rendering approximations.
- Hidden formatting extensions (`a14:hiddenFill`, `a14:hiddenLine`, `a14:hiddenEffects`, `a14:hiddenScene3d`, `a14:hiddenSp3d`).
- Effective formatting resolution: `spPr`, then the placeholder chain, then the shape style reference (`p:style`) into the theme format scheme with `phClr` substitution, then built-in defaults.
- Mapping of fills, lines and effects to display-list paints, strokes and effect stacks ([03](03-display-list.md)), including gradient angle and `scaled` math, arrowhead geometry, and the refinement of the effect composition order of [03](03-display-list.md) §4.5.
- The formatting AI surface: `setFill`, `setLine`, `setEffects`, `set3D`, `setBackground`, `setImageEffects`, `copyFormat`, `DeckView` style fields and lint rules.
- Shared formatting types reused by text ([11](11-text-model.md)), tables ([13](13-tables.md)), pictures ([14](14-pictures-imaging.md)), charts ([16](16-charts-model-data.md)) and SmartArt ([18](18-smartart.md)).

Out of scope:

- Colors and color transforms (`ColorSpec`, `lumMod`, `shade`, …): [04](04-core-primitives.md); theme format schemes, color maps and style-matrix references: [08](08-themes-styles.md).
- Image decoding, SVG interpretation, picture frames and image compression: [14](14-pictures-imaging.md), [34](34-convenience-apis.md).
- The formatting chains of text runs and table cells: [11](11-text-model.md), [13](13-tables.md).
- Rasterization of paints and effects: [25](25-raster-backend.md) under the contract of [03](03-display-list.md); scene construction: [24](24-scene-construction.md).
- Embedded 3D model objects (glTF): [15](15-media-ole-ink-zoom.md).
- PPT and ODP mappings: [22](22-ppt-binary-io.md), [23](23-odp-io.md).
- Brand-kit color snapping and document sanitization: chapter 40.

## 2. Normative references

Per [ADR-0008](adr/0008-latest-standards-policy.md) the newest edition or revision is normative; `docs/standards/README.md` records the revision used.

| Reference | Used for |
|---|---|
| ECMA-376-1:2016, DrawingML fills | `a:noFill`, `a:solidFill`, `a:gradFill`, `a:gsLst`, `a:gs`, `a:lin`, `a:path`, `a:fillToRect`, `a:tileRect`, `a:pattFill`, `a:fgClr`, `a:bgClr`, `a:blipFill`, `a:blip`, `a:srcRect`, `a:stretch`, `a:fillRect`, `a:tile`, `a:grpFill`; simple types `ST_TileFlipMode`, `ST_PathShadeType`, `ST_RelativeRect`, `ST_PresetPatternVal`, `ST_BlipCompression`, `ST_RectAlignment`, `ST_PositiveFixedPercentage`, `ST_PositivePercentage`, `ST_FixedPercentage`, `ST_PositiveFixedAngle`, `ST_FixedAngle` |
| ECMA-376-1:2016, DrawingML lines | `a:ln`, `a:prstDash`, `a:custDash`, `a:ds`, `a:round`, `a:bevel`, `a:miter`, `a:headEnd`, `a:tailEnd`; `ST_LineWidth`, `ST_LineCap`, `ST_CompoundLine`, `ST_PenAlignment`, `ST_PresetLineDashVal`, `ST_LineEndType`, `ST_LineEndWidth`, `ST_LineEndLength` |
| ECMA-376-1:2016, DrawingML effects | `a:effectLst`, `a:effectDag`, `a:cont`, `a:blur`, `a:fillOverlay`, `a:glow`, `a:innerShdw`, `a:outerShdw`, `a:prstShdw`, `a:reflection`, `a:softEdge`, `a:alphaBiLevel`, `a:alphaCeiling`, `a:alphaFloor`, `a:alphaInv`, `a:alphaMod`, `a:alphaModFix`, `a:alphaOutset`, `a:alphaRepl`, `a:biLevel`, `a:blend`, `a:clrChange`, `a:clrFrom`, `a:clrTo`, `a:clrRepl`, `a:duotone`, `a:effect`, `a:fill`, `a:grayscl`, `a:hsl`, `a:lum`, `a:relOff`, `a:tint`, `a:xfrm` (transform effect); `ST_BlendMode`, `ST_PresetShadowVal`, `ST_EffectContainerType` |
| ECMA-376-1:2016, DrawingML 3D | `a:scene3d`, `a:camera`, `a:rot`, `a:lightRig`, `a:backdrop`, `a:anchor`, `a:norm`, `a:up`, `a:sp3d`, `a:bevelT`, `a:bevelB`, `a:extrusionClr`, `a:contourClr`; `ST_PresetCameraType`, `ST_FOVAngle`, `ST_LightRigType`, `ST_LightRigDirection`, `ST_PresetMaterialType`, `ST_BevelPresetType` |
| ECMA-376-1:2016, PresentationML | `p:bg`, `p:bgPr`, `p:bgRef`, `p:sp@useBgFill`, `p:style` (references resolved by [08](08-themes-styles.md)) |
| [MS-OI29500], latest revision | PowerPoint behaviour where it deviates from or completes the standard (default line width, `rotWithShape` and `scaled` defaults, effect ordering), cited as "[MS-OI29500] notes on element …" |
| [MS-ODRAWXML], latest revision | `a14:hiddenFill`, `a14:hiddenLine`, `a14:hiddenEffects`, `a14:hiddenScene3d`, `a14:hiddenSp3d`, `a14:imgProps`, `a14:imgLayer`, `a14:imgEffect` and its picture-correction and artistic-effect children, `a14:useLocalDpi`, `asvg:svgBlip`, `ask:lineSketchStyleProps` |
| W3C Compositing and Blending Level 1 | Blend modes of `a:fillOverlay` and `a:blend` |
| ITU-R BT.601 | Luma coefficients of section 13 (compositing); the image effects of section 6.14 use those of BT.709, as PowerPoint does |
| ITU-R BT.709 | Luma coefficients for grayscale, bi-level and duotone (section 6.14) |
| ISO 32000-2:2020 §8.7.4.5 | Shading semantics referenced by the display-list paints ([03](03-display-list.md) §6.5) |

## 3. Concepts and model

### 3.1 Terms

| Term | Meaning |
|---|---|
| Declared formatting | Fill, line, effect and 3D values written on an element. `null` means "inherit". |
| Effective formatting | The values after resolving the chain of section 6.1. Never null. |
| Style reference | `p:style` (`a:lnRef`, `a:fillRef`, `a:effectRef`, `a:fontRef`) pointing into the theme format scheme with an override color for `phClr`. |
| Fill box | The rectangle in which a fill's geometry (gradient vector, tile origin, stretch rectangle) is computed (section 6.3). |
| Tile rectangle | `a:tileRect`: insets of the fill box (negative values are outsets) in which a gradient is computed and from which it tiles. |
| Focus rectangle | `a:fillToRect`: insets of the tile rectangle where a path gradient's first stop lies. |
| Line ends | Head (`a:headEnd`, at the path start) and tail (`a:tailEnd`, at the path end) decorations. |
| Effect list / effect DAG | The flat list of eight effects (`a:effectLst`) versus a general effect graph (`a:effectDag`). |
| Image effect chain | The ordered effects inside `a:blip` applied to the image before it is painted. |
| Baked image | The main blip of a picture whose Office corrections or artistic effects were already applied by the authoring application. |

### 3.2 Units and ranges

- Lengths are `Length` (EMU); angles are `Angle` (60,000ths of a degree, clockwise from the positive x-axis in the y-down slide space); percentages are `Ratio` (100,000 = 100%) ([04](04-core-primitives.md)).
- `ST_PositiveFixedPercentage` is 0–100,000; `ST_FixedPercentage` is −100,000–100,000; `ST_PositivePercentage` is ≥ 0; `ST_RelativeRect` members are `ST_Percentage` (any integer, 100,000 = 100%).
- `ST_PositiveFixedAngle` is 0–21,599,999; `ST_FixedAngle` is −5,400,000–5,400,000; `ST_FOVAngle` is 0–10,800,000.
- Line width (`ST_LineWidth`) is 0–20,116,800 EMU (0–1,584 pt).

### 3.3 Formatting model (C# sketch)

```csharp
namespace PowerSharp.Formatting;

// Fills ---------------------------------------------------------------------------------------
public abstract record Fill
{
    public static NoFill None { get; }
    public static GroupFill Group { get; }
    public static SolidFill Solid(ColorSpec color);
    public static GradientFill LinearGradient(Angle angle, params GradientStop[] stops);
    public static GradientFill PathGradient(PathShadeKind kind, GradientFocus focus, params GradientStop[] stops);
    public static PatternFill Pattern(PresetPattern pattern, ColorSpec foreground, ColorSpec background);
    public static PictureFill Picture(ImageReference image, PictureFillMode? mode = null);
}
public sealed record NoFill : Fill;
public sealed record GroupFill : Fill;
public sealed record SolidFill(ColorSpec Color) : Fill;
public sealed record GradientFill(IReadOnlyList<GradientStop> Stops, GradientShading? Shading,
    RelativeRect? TileRect, TileFlip Flip, bool? RotateWithShape) : Fill;
public readonly record struct GradientStop(Ratio Position, ColorSpec Color);
public abstract record GradientShading;
public sealed record LinearShading(Angle Angle, bool? Scaled) : GradientShading;
public sealed record PathShading(PathShadeKind Kind, RelativeRect? FocusRect) : GradientShading;
public enum PathShadeKind { Circle, Rectangle, Shape, Unknown }
public static class GradientFocus                       // PowerPoint "direction" presets (center and four corners)
{
    public static (RelativeRect Focus, RelativeRect Tile) Center { get; }
    public static (RelativeRect Focus, RelativeRect Tile) FromCorner(RectCorner corner);
}
public sealed record PatternFill(PresetPattern? Pattern, ColorSpec? Foreground, ColorSpec? Background, string? RawToken = null) : Fill;
public enum PresetPattern { Percent5, Percent10, Percent20, Percent25, Percent30, Percent40, Percent50, Percent60, Percent70,
    Percent75, Percent80, Percent90, Horizontal, Vertical, LightHorizontal, LightVertical, DarkHorizontal, DarkVertical,
    NarrowHorizontal, NarrowVertical, DashedHorizontal, DashedVertical, Cross, DownwardDiagonal, UpwardDiagonal,
    LightDownwardDiagonal, LightUpwardDiagonal, DarkDownwardDiagonal, DarkUpwardDiagonal, WideDownwardDiagonal,
    WideUpwardDiagonal, DashedDownwardDiagonal, DashedUpwardDiagonal, DiagonalCross, SmallCheckerBoard, LargeCheckerBoard,
    SmallGrid, LargeGrid, DottedGrid, SmallConfetti, LargeConfetti, HorizontalBrick, DiagonalBrick, SolidDiamond,
    OutlinedDiamond, DottedDiamond, Plaid, Sphere, Weave, Divot, Shingle, Wave, Trellis, ZigZag, Unknown }

public sealed record PictureFill(Blip Blip, RelativeRect? SourceRect, PictureFillMode? Mode, int? Dpi, bool? RotateWithShape) : Fill
{
    public PictureFill WithCrop(Ratio left, Ratio top, Ratio right, Ratio bottom);
    public static PictureFill Cover(ImageReference image, LengthSize box, Ratio focusX, Ratio focusY);   // Enhancement
    public static PictureFill Contain(ImageReference image, LengthSize box);                             // Enhancement
}
public abstract record PictureFillMode;
public sealed record StretchMode(RelativeRect? FillRect) : PictureFillMode;
public sealed record TileMode(Length OffsetX, Length OffsetY, Ratio ScaleX, Ratio ScaleY, TileFlip Flip, RectAlignment Alignment) : PictureFillMode;
public sealed record Blip(
    ImageReference? Image,                  // r:embed (image collection handle, chapter 14)
    Uri? Link,                              // r:link (external)
    BlipCompression? Compression,           // cstate
    IReadOnlyList<ImageEffect> Effects,     // ordered a:blip children
    ImageReference? SvgImage,               // asvg:svgBlip
    ImageLayerInfo? ImageLayer,             // a14:imgProps (preserved, read-only)
    bool? UseLocalDpi);                     // a14:useLocalDpi
// RelativeRect (CT_RelativeRect) is declared once, in PowerSharp.Primitives.Geometry (chapter 04, docs/api/namespaces.md C4); it is used here, not redeclared.
public enum TileFlip { None, X, Y, XY }
public enum RectAlignment { TopLeft, Top, TopRight, Left, Center, Right, BottomLeft, Bottom, BottomRight }
public enum BlipCompression { None, Email, Screen, Print, HighQualityPrint }

// Lines ---------------------------------------------------------------------------------------
public sealed record LineProperties(
    Length? Width, LineCap? Cap, CompoundLine? Compound, PenAlignment? Alignment,
    Fill? Fill,                                  // NoFill, SolidFill, GradientFill or PatternFill only
    LineDash? Dash, LineJoin? Join, LineEnd? Head, LineEnd? Tail, LineSketch? Sketch)
{
    public static LineProperties Solid(ColorSpec color, Length width);
    public LineProperties With(Length? width = null, ColorSpec? color = null /* … */);
}
public enum LineCap { Round, Square, Flat }
public enum CompoundLine { Single, Double, ThickThin, ThinThick, Triple }
public enum PenAlignment { Center, Inset }
public abstract record LineDash;
public sealed record PresetDash(PresetLineDash Value) : LineDash;
public sealed record CustomDash(IReadOnlyList<DashStop> Stops) : LineDash;   // ratios of line width
public readonly record struct DashStop(Ratio Dash, Ratio Space);
public enum PresetLineDash { Solid, Dot, Dash, LargeDash, DashDot, LargeDashDot, LargeDashDotDot, SystemDash, SystemDot,
    SystemDashDot, SystemDashDotDot, Unknown }
public abstract record LineJoin;
public sealed record RoundJoin : LineJoin;
public sealed record BevelJoin : LineJoin;
public sealed record MiterJoin(Ratio? Limit) : LineJoin;
public sealed record LineEnd(LineEndType Type, LineEndSize? Width, LineEndSize? Length);
public enum LineEndType { None, Triangle, Stealth, Diamond, Oval, Arrow }
public enum LineEndSize { Small, Medium, Large }
public sealed record LineSketch(LineSketchType Type, uint? Seed);
public enum LineSketchType { None, Curved, Freehand, Scribble }

// Effects -------------------------------------------------------------------------------------
public abstract record EffectProperties;
public sealed record EffectList(Blur? Blur, FillOverlay? FillOverlay, Glow? Glow, InnerShadow? InnerShadow,
    OuterShadow? OuterShadow, PresetShadow? PresetShadow, Reflection? Reflection, SoftEdge? SoftEdge) : EffectProperties
{
    public static EffectList Empty { get; }           // explicit "no effects"
}
public sealed record EffectDag(EffectContainer Root) : EffectProperties;     // preserved structure, approximate rendering
public sealed record EffectContainer(EffectContainerType Type, string? Name, IReadOnlyList<DagEffect> Children);
public sealed record Blur(Length Radius, bool Grow = true);
public sealed record FillOverlay(Fill Fill, BlendMode Blend);
public sealed record Glow(ColorSpec Color, Length Radius);
public sealed record InnerShadow(ColorSpec Color, Length BlurRadius, Length Distance, Angle Direction);
public sealed record OuterShadow(ColorSpec Color, Length BlurRadius, Length Distance, Angle Direction,
    Ratio ScaleX, Ratio ScaleY, Angle SkewX, Angle SkewY, RectAlignment Alignment, bool RotateWithShape);
public sealed record PresetShadow(PresetShadowKind Preset, ColorSpec Color, Length Distance, Angle Direction);
public sealed record Reflection(Length BlurRadius, Ratio StartOpacity, Ratio StartPosition, Ratio EndOpacity, Ratio EndPosition,
    Length Distance, Angle Direction, Angle FadeDirection, Ratio ScaleX, Ratio ScaleY, Angle SkewX, Angle SkewY,
    RectAlignment Alignment, bool RotateWithShape);
public sealed record SoftEdge(Length Radius);
public enum BlendMode { Over, Multiply, Screen, Darken, Lighten }
public enum PresetShadowKind { Shadow1, Shadow2, /* … */ Shadow20, Unknown }   // shdw1..shdw20

// Image effects (a:blip children) ------------------------------------------------------------
public abstract record ImageEffect;
public sealed record AlphaBiLevelEffect(Ratio Threshold) : ImageEffect;
public sealed record AlphaCeilingEffect : ImageEffect;
public sealed record AlphaFloorEffect : ImageEffect;
public sealed record AlphaInverseEffect(ColorSpec? Color) : ImageEffect;
public sealed record AlphaModulateEffect(EffectContainer Container) : ImageEffect;
public sealed record AlphaModulateFixedEffect(Ratio Amount) : ImageEffect;
public sealed record AlphaReplaceEffect(Ratio Alpha) : ImageEffect;
public sealed record BiLevelEffect(Ratio Threshold) : ImageEffect;
public sealed record BlurImageEffect(Length Radius, bool Grow) : ImageEffect;
public sealed record ColorChangeEffect(ColorSpec From, ColorSpec To, bool UseAlpha) : ImageEffect;
public sealed record ColorReplaceEffect(ColorSpec Color) : ImageEffect;
public sealed record DuotoneEffect(ColorSpec Color1, ColorSpec Color2) : ImageEffect;
public sealed record FillOverlayImageEffect(Fill Fill, BlendMode Blend) : ImageEffect;
public sealed record GrayscaleEffect : ImageEffect;
public sealed record HslEffect(Angle Hue, Ratio Saturation, Ratio Luminance) : ImageEffect;
public sealed record LuminanceEffect(Ratio Brightness, Ratio Contrast) : ImageEffect;
public sealed record TintEffect(Angle Hue, Ratio Amount) : ImageEffect;
public sealed record ImageLayerInfo(ImageReference? Original, IReadOnlyList<ImageLayerEffect> Effects); // a14, read-only
public abstract record ImageLayerEffect;   // ArtisticEffect(kind, parameters), BrightnessContrastCorrection, SaturationCorrection,
                                           // ColorTemperatureCorrection, SharpenSoftenCorrection, BackgroundRemoval

// 3D ------------------------------------------------------------------------------------------
public sealed record Scene3D(Camera3D Camera, LightRig3D LightRig, Backdrop3D? Backdrop);
public sealed record Camera3D(PresetCamera Preset, Angle? FieldOfView, Ratio? Zoom, Rotation3D? Rotation);
public readonly record struct Rotation3D(Angle Latitude, Angle Longitude, Angle Revolution);
public sealed record LightRig3D(LightRigType Rig, LightRigDirection Direction, Rotation3D? Rotation);
public sealed record Backdrop3D(Point3D Anchor, Vector3D Normal, Vector3D Up);    // EMU coordinates
public sealed record Shape3D(Length? Z, Length? ExtrusionHeight, Length? ContourWidth, PresetMaterial? Material,
    Bevel3D? Top, Bevel3D? Bottom, ColorSpec? ExtrusionColor, ColorSpec? ContourColor);
public sealed record Bevel3D(Length? Width, Length? Height, BevelPreset? Preset);

// Owners --------------------------------------------------------------------------------------
public sealed class ShapeFormat : ModelNode            // formatting part of p:spPr (geometry and xfrm: chapter 09)
{
    public Fill? Fill { get; set; }
    public LineProperties? Line { get; set; }
    public EffectProperties? Effects { get; set; }
    public Scene3D? Scene3D { get; set; }
    public Shape3D? Shape3D { get; set; }
    public HiddenFormatting? Hidden { get; }           // a14:hidden* (preserved, read-only)
    public void UpdateLine(Func<LineProperties, LineProperties> update);
    public EffectiveShapeFormat GetEffective();
    public void CopyTo(ShapeFormat target, FormatParts parts = FormatParts.All);   // Enhancement: format painter
    public void Materialize();                         // Enhancement: write effective values as declared values
}
public sealed class GroupFormat : ModelNode { public Fill? Fill { get; set; } public EffectProperties? Effects { get; set; } public Scene3D? Scene3D { get; set; } }
public sealed class SlideBackground : ModelNode          // p:bg of a slide-like part
{
    public BackgroundProperties? Properties { get; set; } // p:bgPr
    public BackgroundStyleReference? StyleReference { get; set; } // p:bgRef (mutually exclusive with Properties)
    public BlackWhiteMode? BlackWhiteMode { get; set; }   // p:bg@bwMode
    public EffectiveBackground GetEffective();
}
public sealed record BackgroundProperties(Fill Fill, EffectProperties? Effects, bool ShadeToTitle);
public sealed record BackgroundStyleReference(int Index, ColorSpec? Color);

public sealed record EffectiveShapeFormat(
    EffectiveValue<Fill> Fill, EffectiveLine Line, EffectiveValue<EffectProperties> Effects,
    EffectiveValue<Scene3D?> Scene3D, EffectiveValue<Shape3D?> Shape3D);
public sealed record EffectiveLine(bool IsVisible, EffectiveValue<Length> Width, EffectiveValue<LineCap> Cap,
    EffectiveValue<CompoundLine> Compound, EffectiveValue<PenAlignment> Alignment, EffectiveValue<Fill> Fill,
    EffectiveValue<LineDash> Dash, EffectiveValue<LineJoin> Join, EffectiveValue<LineEnd> Head, EffectiveValue<LineEnd> Tail,
    EffectiveValue<LineSketch> Sketch);
public sealed record EffectiveBackground(EffectiveValue<Fill> Fill, EffectiveValue<EffectProperties> Effects, SlideLikePart Source);
```

`ShapeFormat` hangs off `AutoShape`, `Connector` and `PictureFrame` ([09](09-shapes-geometry.md), [14](14-pictures-imaging.md)); `GroupFormat` off `GroupShape`. Text runs, table cells, charts and SmartArt hold the same records in their own owners.

### 3.4 Invariants

1. A line's fill is never a picture or group fill; setting one throws `ArgumentException`.
2. `SlideBackground.Properties` and `StyleReference` are mutually exclusive; setting one clears the other.
3. Gradient stop positions are within 0–100,000 in the model; out-of-range values read from files are clamped with `PS1007`.
4. Formatting records are immutable and shared; owners replace them as a whole.
5. Preserved-only structures (`EffectDag`, `ImageLayerInfo`, `HiddenFormatting`) are never partially edited; they can only be kept, removed or replaced by an editable value.

## 4. Functional requirements

### 4.1 Public API shape

| ID | Requirement | Pri | MS | Verify |
|---|---|---|---|---|
| IR-FMT-001 | Fill, line, effect, image-effect and 3D values MUST be immutable sealed records with value equality that can be shared between shapes, text runs, table cells, chart elements and SmartArt. | P0 | M1 | A |
| IR-FMT-002 | Declared formatting members MUST be nullable (null = inherit) and effective formatting MUST be returned by `GetEffective()` as immutable snapshots of `EffectiveValue<T>` with source levels. | P0 | M1 | U |
| IR-FMT-003 | `ShapeFormat` MUST own declared fill, line, effects, scene 3D and shape 3D for auto shapes, connectors and picture frames; `GroupFormat` MUST own group fill, effects and scene 3D; `SlideBackground` MUST own backgrounds. | P0 | M1 | A |
| IR-FMT-004 | Enumerations MUST mirror their simple types with an `Unknown` member that keeps the raw token: `PresetPattern` (54), `PresetLineDash` (11), `PresetShadowKind` (20), `PresetCamera` (62), `LightRigType` (27), `LightRigDirection` (8), `PresetMaterial` (15), `BevelPreset` (12), `BlendMode` (5), `TileFlip` (4), `RectAlignment` (9), `LineCap` (3), `CompoundLine` (5), `PenAlignment` (2), `LineEndType` (6), `LineEndSize` (3), `PathShadeKind` (3), `BlipCompression` (5), `LineSketchType` (4). | P0 | M1 | U |
| IR-FMT-005 | Construction helpers MUST be static members of the records (`Fill.Solid`, `Fill.LinearGradient`, `LineProperties.Solid`, …); no factory interfaces or factory classes exist. | P0 | M1 | A |
| IR-FMT-006 | Declared colors MUST be `ColorSpec` values of [04](04-core-primitives.md) (scheme, system, preset, sRGB, scRGB or HSL plus transforms), never resolved RGB. | P0 | M1 | U |
| IR-FMT-007 | Effective colors MUST expose the resolved sRGB value with alpha and the source (theme slot name or literal) so agents can report "accent 1 (#4472C4)". | P0 | M1 | U |
| IR-FMT-008 | `PictureFill` and `Blip` MUST be the types [14](14-pictures-imaging.md) uses for picture-frame `p:blipFill`, so cropping, tiling and image effects behave identically for pictures and picture fills. | P0 | M1 | A |
| IR-FMT-009 | Effective formatting MUST be computable with the `PowerSharp` package alone (no rendering dependency). | P0 | M1 | U |
| IR-FMT-010 | Every public type and member MUST carry XML documentation whose remarks cite the ECMA-376 element it maps to. | P1 | M1 | A |

### 4.2 Fill model

| ID | Requirement | Pri | MS | Verify |
|---|---|---|---|---|
| FR-FMT-001 | The model MUST represent exactly the six fill kinds of `EG_FillProperties` (no fill, solid, gradient, pattern, picture, group) as `Fill` records; a `null` declared fill means inherit. | P0 | M1 | U |
| FR-FMT-002 | `SolidFill` MUST hold one `ColorSpec` with its ordered color transforms. | P0 | M1 | R |
| FR-FMT-003 | The same fill records MUST be used by shapes, groups, backgrounds, text runs ([11](11-text-model.md)), table cells ([13](13-tables.md)), chart elements ([16](16-charts-model-data.md)), SmartArt ([18](18-smartart.md)), line fills and fill overlays. | P0 | M1 | A |
| FR-FMT-004 | Hidden formatting (`a14:hiddenFill`, `a14:hiddenLine`, `a14:hiddenEffects`, `a14:hiddenScene3d`, `a14:hiddenSp3d`) MUST be preserved and exposed read-only through `ShapeFormat.Hidden`. | P1 | M1 | R |
| FR-FMT-005 | Enhancement: `ShapeFormat.Hidden.Restore()` MUST turn preserved hidden formatting back into declared formatting, which is how PowerPoint re-enables a fill or line the user switched off. It is the one mutator of the hidden formatting. | P2 | M4 | U |

### 4.3 Gradient fills

| ID | Requirement | Pri | MS | Verify |
|---|---|---|---|---|
| FR-FMT-020 | `GradientFill` MUST hold its stops, shading (linear or path), tile rectangle, tile flip and rotate-with-shape flag. | P0 | M1 | R |
| FR-FMT-021 | Stops MUST keep document order and declared positions; effective stops MUST be normalized by section 6.7. | P0 | M1 | U |
| FR-FMT-022 | `LinearShading` MUST hold the angle (0–21,599,999) and the nullable `scaled` flag. | P0 | M1 | R |
| FR-FMT-023 | `PathShading` MUST hold the kind (`circle`, `rect`, `shape`) and the focus rectangle. | P0 | M1 | R |
| FR-FMT-024 | `GradientFocus` MUST provide the PowerPoint direction presets (from center, from each of the four corners) as focus and tile rectangles identical to those PowerPoint writes, covering the inventoried `GradientDirection` values. | P1 | M1 | U |
| FR-FMT-025 | A declared `rotWithShape` absent from the file MUST stay null in the model and resolve to true. | P0 | M1 | U |
| FR-FMT-026 | A declared `scaled` absent from the file MUST stay null and resolve to false (section 13). | P1 | M1 | U |
| FR-FMT-027 | A gradient with no shading child MUST resolve to linear shading at 0° unscaled and be written back without a shading child. | P1 | M1 | R |
| FR-FMT-028 | Enhancement: `Fill.LinearGradient` and `Fill.PathGradient` helpers MUST build theme-aware gradients from two or more colors, an angle or a focus preset, matching PowerPoint's "light to dark" variations of a theme color (team-authored stop recipes). | P2 | M1 | U |

### 4.4 Pattern fills

| ID | Requirement | Pri | MS | Verify |
|---|---|---|---|---|
| FR-FMT-040 | `PatternFill` MUST support all 54 `ST_PresetPatternVal` presets with optional foreground and background colors. | P0 | M1 | R |
| FR-FMT-041 | Each preset MUST have a team-authored 8×8 cell mask stored as data and verified against PowerPoint renders (TR-FMT-004); the masks are PowerSharp content, not taken from any product. | P0 | M2 | V |
| FR-FMT-042 | Missing foreground and background colors MUST resolve to black and white (section 13). | P1 | M1 | U |
| FR-FMT-043 | `PatternMasks.Get(PresetPattern)` MUST expose the 8×8 mask in the core package, and the rendering package MUST offer `PatternTiles.Render(preset, foreground, background, pixelsPerCell)` returning a tile image. | P1 | M2 | U |
| FR-FMT-044 | A pattern without `prst` or with an unknown token MUST be preserved and render as its background color filled solid, reporting `PS1002` for unknown tokens. | P1 | M1 | R |

### 4.5 Picture fills

| ID | Requirement | Pri | MS | Verify |
|---|---|---|---|---|
| FR-FMT-050 | `PictureFill` MUST hold the blip, source rectangle, fill mode (stretch with fill rectangle, or tile with offsets, scales, flip and alignment), DPI and rotate-with-shape flag. | P0 | M1 | R |
| FR-FMT-051 | `Blip` MUST reference embedded images through the image collection of [14](14-pictures-imaging.md) and linked images by URI, and keep the compression state. | P0 | M1 | R |
| FR-FMT-052 | `Blip.Effects` MUST be the ordered image-effect chain of section 4.9. | P0 | M1 | R |
| FR-FMT-053 | `Blip.SvgImage` MUST hold the SVG image of an `asvg:svgBlip` extension; the raster blip remains the fallback. | P0 | M1 | R |
| FR-FMT-054 | `Blip.ImageLayer` MUST expose the preserved `a14:imgProps` content read-only: the original image (`a14:imgLayer@r:embed`) and the list of picture corrections and artistic effects with their parameters. | P1 | M1 | R |
| FR-FMT-055 | `PictureFill.WithCrop` MUST set the source rectangle from four ratios; negative values extend the image with transparency. | P0 | M1 | U |
| FR-FMT-056 | `PictureFill.ApplyCrop()` MUST produce a new image containing only the cropped pixels through the imaging services of [14](14-pictures-imaging.md) and return a fill with an empty source rectangle (deleting cropped areas). | P1 | M2 | U |
| FR-FMT-057 | Enhancement: `PictureFill.Cover` and `Contain` MUST compute the source or fill rectangle from the image aspect ratio, the box and an optional focal point, so pictures fill shapes without distortion. | P1 | M1 | U |
| FR-FMT-058 | Linked images MUST be resolved only through `IResourceResolver` ([05](05-diagnostics-limits-resources.md)); an unresolved link MUST report `PS1405` ([14](14-pictures-imaging.md), FR-IMG-073) and render no image. | P0 | M2 | U |
| FR-FMT-059 | A blip with both `r:embed` and `r:link` MUST render the embedded image and preserve the link. | P1 | M2 | R |
| FR-FMT-060 | Image compression and resampling requests on picture fills MUST be delegated to [14](14-pictures-imaging.md) and [34](34-convenience-apis.md). | P1 | M2 | A |

### 4.6 Group fill and backgrounds

| ID | Requirement | Pri | MS | Verify |
|---|---|---|---|---|
| FR-FMT-070 | A shape with `GroupFill` MUST resolve to its parent group's effective fill, computed over the group's fill box (section 6.3). | P0 | M1 | U |
| FR-FMT-071 | Nested group fills MUST resolve recursively to the nearest ancestor with a non-group fill; a group fill with no group ancestor MUST resolve to no fill. | P0 | M1 | U |
| FR-FMT-072 | `SlideBackground` MUST model `p:bg` with either background properties (fill, effects, `shadeToTitle`) or a style reference (index and color) on slides, layouts, masters, notes slides, notes masters and handout masters. | P0 | M1 | R |
| FR-FMT-073 | The effective background MUST resolve by section 6.16. | P0 | M1 | U |
| FR-FMT-074 | `p:bg@bwMode` MUST round-trip. | P2 | M1 | R |
| FR-FMT-075 | `AutoShape.UseBackgroundFill` MUST make the shape's effective fill the slide's effective background fill computed in slide coordinates (section 6.16). | P1 | M2 | V |
| FR-FMT-076 | Setting a slide's background MUST NOT change its layout or master; clearing it MUST restore inheritance. | P0 | M1 | U |
| FR-FMT-077 | Enhancement: background helpers MUST set a picture background with cover fitting and a focal point, and a theme background style by index. | P2 | M1 | U |

### 4.7 Lines

| ID | Requirement | Pri | MS | Verify |
|---|---|---|---|---|
| FR-FMT-090 | `LineProperties` MUST hold nullable width, cap, compound type, pen alignment, fill, dash, join, head end, tail end and sketch style. | P0 | M1 | R |
| FR-FMT-091 | Widths MUST be limited to 0–20,116,800 EMU. | P0 | M1 | U |
| FR-FMT-092 | Line fills MUST be no fill, solid, gradient or pattern; other fill kinds MUST be rejected. | P0 | M1 | U |
| FR-FMT-093 | The 11 preset dashes MUST map to the dash arrays of section 6.10, derived from the dash descriptions of `ST_PresetLineDashVal`. | P0 | M2 | U |
| FR-FMT-094 | Custom dashes MUST hold at least one dash/space pair whose values are ratios of the line width greater than zero. | P0 | M1 | U |
| FR-FMT-095 | Joins MUST be round, bevel or miter with an optional limit ratio (resolved default 8). | P0 | M1 | U |
| FR-FMT-096 | Head and tail ends MUST hold type, width and length. | P0 | M1 | R |
| FR-FMT-097 | Sketched line styles (`ask:lineSketchStyleProps`) MUST be modeled as `LineSketch` (type and seed) with their geometry child preserved. | P1 | M1 | R |
| FR-FMT-098 | Built-in line defaults when no level declares a value MUST be: width 9,525 EMU, cap flat, compound single, alignment center, dash solid, join round, ends none with medium width and length (section 13). | P0 | M1 | U |
| FR-FMT-099 | A line MUST be visible only when its effective fill is not no-fill. | P0 | M1 | U |
| FR-FMT-100 | Width 0 MUST render as a hairline of one device pixel ([03](03-display-list.md) §4.4). | P0 | M2 | V |
| FR-FMT-101 | Inset alignment MUST keep the line inside closed subpaths and on the right side of the direction of open ones. | P0 | M2 | V |
| FR-FMT-102 | Enhancement: `LineProperties.IsEquivalentTo(other, context)` MUST compare effective appearance after defaults, so agents can detect identical outlines declared differently. | P2 | M1 | U |

### 4.8 Effects

| ID | Requirement | Pri | MS | Verify |
|---|---|---|---|---|
| FR-FMT-120 | `EffectList` MUST hold the eight optional effects of `a:effectLst`; an empty list MUST mean "explicitly no effects" and differ from `null` (inherit). | P0 | M1 | R |
| FR-FMT-121 | `OuterShadow` MUST hold color, blur radius, distance, direction, scales, skews, alignment and rotate-with-shape with the schema defaults of SR-FMT-066. | P0 | M1 | R |
| FR-FMT-122 | `InnerShadow` MUST hold color, blur radius, distance and direction. | P0 | M1 | R |
| FR-FMT-123 | `PresetShadow` MUST hold one of the 20 presets with color, distance and direction, and render through the team-authored expansion table of section 6.13. | P0 | M2 | V |
| FR-FMT-124 | `Glow` MUST hold color and radius. | P0 | M1 | R |
| FR-FMT-125 | `SoftEdge` MUST hold the radius. | P0 | M1 | R |
| FR-FMT-126 | `Reflection` MUST hold the 14 members of SR-FMT-068 with their defaults. | P0 | M1 | R |
| FR-FMT-127 | `Blur` MUST hold radius and the grow flag. | P0 | M1 | R |
| FR-FMT-128 | `FillOverlay` MUST hold a fill and one of the five blend modes. | P0 | M1 | R |
| FR-FMT-129 | `EffectDag` MUST preserve the full container tree with every `EG_Effect` element; it MUST be editable only by replacing it with an `EffectList` or removing it (`PSA1009`). | P1 | M1 | R |
| FR-FMT-130 | An effect DAG whose root is a sibling container with one shadow, glow or reflection of the shape and, after it, a reference to the shape (`fillLine`) MUST render exactly like the equivalent list; other DAGs MUST render the first shadow, glow, reflection, soft edge, inner shadow, blur, preset shadow and fill overlay found in the root container and the containers nested in it, in document order, and report `PS1004`; when the list leaves out a part of the graph, `PS2404` is reported as well (FR-SCN-183). | P2 | M2 | V |
| FR-FMT-131 | Effect parameters MUST map to display-list effects by section 6.12. | P0 | M2 | V |
| FR-FMT-132 | Effects MUST apply to the shape's fill and line; when the shape has neither fill nor visible line they MUST apply to its text, as PowerPoint does. | P0 | M2 | V |
| FR-FMT-133 | The effect composition order MUST follow [03](03-display-list.md) §4.5 with the refinements of section 6.12, which this chapter owns (FR-DLS-041). | P0 | M2 | V |
| FR-FMT-134 | Effect extents (shadow offset plus blur, glow radius, reflection extent) MUST be reported to the visual-bounds provider of [09](09-shapes-geometry.md) FR-SHP-056, with stroke half-widths (times the miter factor) and arrowheads; `RenderingExtensions.UseVisualExtents` registers the provider for a presentation. | P1 | M2 | U |
| FR-FMT-135 | Enhancement: team-authored quick effect presets (for example subtle, medium and strong shadows; tight, half and full reflections; glows by accent color and size) MUST be available by name to the API and operations. | P1 | M1 | U |

### 4.9 Image effects

All formulas operate on straight (non-premultiplied) RGBA in [0, 1] in gamma-encoded sRGB; Y denotes luma (section 6.14).

| ID | Requirement | Pri | MS | Verify |
|---|---|---|---|---|
| FR-FMT-150 | Image-effect records MUST exist for the 17 `a:blip` effects with their schema defaults; DAG-only effects (`alphaOutset`, `relOff`, transform, `blend`, `fill`, effect reference, container) MUST be preserved inside `EffectDag` and `AlphaModulateEffect` containers. | P0 | M1 | R |
| FR-FMT-151 | `alphaBiLevel` MUST set A to 1 where A ≥ threshold and to 0 elsewhere. | P0 | M2 | U |
| FR-FMT-152 | `alphaCeiling` MUST set A to 1 wherever A > 0. | P0 | M2 | U |
| FR-FMT-153 | `alphaFloor` MUST set A to 0 wherever A < 1. | P0 | M2 | U |
| FR-FMT-154 | `alphaInv` MUST set A to 1 − A and replace RGB with its colour, or with black when it carries none (section 6.14). | P0 | M2 | U |
| FR-FMT-155 | `alphaMod` MUST multiply A by the alpha produced by evaluating its container on the same input; containers holding effects other than image effects MUST be approximated by their image effects and report `PS1011`. | P2 | M2 | U |
| FR-FMT-156 | `alphaModFix` MUST multiply A by the amount; an amount above 1 changes nothing (section 6.14). | P0 | M2 | U |
| FR-FMT-157 | `alphaRepl` MUST set A to the given alpha. | P0 | M2 | U |
| FR-FMT-158 | `biLevel` MUST set RGB to white where the gray of section 6.14 is at or above the threshold and to black elsewhere, keeping A. | P0 | M2 | U |
| FR-FMT-159 | `blur` on images MUST apply a Gaussian with σ = radius ÷ 2 measured at the image's displayed size; `grow` MUST expand the canvas by the radius, otherwise samples clamp to the edge. | P0 | M2 | U |
| FR-FMT-160 | `clrChange` MUST replace the pixels that match `clrFrom` by `clrTo` as P4 of section 6.14 states; a further tolerance is configurable (default 0). | P0 | M2 | U |
| FR-FMT-161 | `clrRepl` MUST replace RGB by the colour and keep A. | P0 | M2 | U |
| FR-FMT-162 | `duotone` MUST set RGB to the linear interpolation from the first to the second colour by the gray of section 6.14, keeping A. | P0 | M2 | U |
| FR-FMT-163 | `fillOverlay` on images MUST blend the fill, laid out over the image box, with the blend mode and composite it over the image (P5 of section 6.14). | P1 | M2 | U |
| FR-FMT-164 | `grayscl` MUST set R, G and B to the gray of section 6.14. | P0 | M2 | U |
| FR-FMT-165 | `hsl` MUST turn the hue and scale lightness and saturation as section 6.14 states. | P0 | M2 | U |
| FR-FMT-166 | `lum` MUST apply brightness and contrast per channel by section 6.14. | P0 | M2 | U |
| FR-FMT-167 | `tint` MUST shift colors toward the given hue by the amount (away for negative amounts) by section 6.14. | P0 | M2 | U |
| FR-FMT-168 | Image effects MUST apply in document order at the image's native resolution before resampling, inside the image materializer of [03](03-display-list.md) §4.6. | P0 | M2 | U |
| FR-FMT-169 | Picture corrections and artistic effects in `a14:imgProps` MUST render from the baked main blip (the authoring application already applied them) and report `PS1009` at info level. | P0 | M2 | V |
| FR-FMT-170 | Enhancement: editing picture corrections (brightness and contrast, saturation, color temperature, sharpen and soften) MUST re-bake the main blip from the original image with team-authored algorithms and update `a14:imgProps` consistently. | P2 | M4 | V |
| FR-FMT-171 | Enhancement: named recolor presets matching PowerPoint's recolor gallery (grayscale, sepia, washout, black-and-white at 25/50/75%, and dark and light variants of each accent color) MUST be provided as team-authored effect recipes, plus a "set transparent color" helper with tolerance. The file format has no tolerance and PowerPoint matches within 1 level per channel, so the helper writes one `clrChange` for tolerances up to 1, 8 for 2 and 27 for 3 and 4 (the largest). | P1 | M2 | U |
| FR-FMT-172 | Image-effect results MUST be bit-identical across platforms and between SIMD and scalar paths (fixed rounding rules). | P0 | M2 | U |

### 4.10 3D

| ID | Requirement | Pri | MS | Verify |
|---|---|---|---|---|
| FR-FMT-180 | `Scene3D` MUST hold the camera, light rig and optional backdrop of `a:scene3d`. | P0 | M1 | R |
| FR-FMT-181 | `Camera3D` MUST hold the preset (62), optional field of view, zoom and rotation (latitude, longitude, revolution). | P0 | M1 | R |
| FR-FMT-182 | `LightRig3D` MUST hold the rig type (27), direction (8) and optional rotation. | P0 | M1 | R |
| FR-FMT-183 | `Backdrop3D` MUST hold the anchor point and the normal and up vectors. | P1 | M1 | R |
| FR-FMT-184 | `Shape3D` MUST hold z offset, extrusion height, contour width, material (15), top and bottom bevels (width, height, preset of 12) and extrusion and contour colors. | P0 | M1 | R |
| FR-FMT-185 | Each camera preset MUST have a team-authored definition (rotation, projection kind, default field of view) used for rendering approximations. | P1 | M2 | U |
| FR-FMT-186 | Each light rig and material MUST have a team-authored shading definition (light directions and intensities; diffuse, specular and edge response). | P1 | M2 | U |
| FR-FMT-187 | 3D formatting MUST render with the approximations of section 6.15 and report `PS1005` once per document. | P1 | M2 | V |
| FR-FMT-188 | Text 3D (`a:bodyPr` scene and shape 3D) MUST use these types in the text model of [11](11-text-model.md). | P0 | M1 | A |
| FR-FMT-189 | Enhancement: team-authored quick 3D presets (for example soft bevel, isometric left, perspective tilt) MUST be available by name to the API and operations. | P2 | M4 | U |

### 4.11 Effective formatting

| ID | Requirement | Pri | MS | Verify |
|---|---|---|---|---|
| FR-FMT-200 | One resolver MUST compute effective fill, line, effects, scene 3D and shape 3D for every owner kind (FR-ARC-030) by section 6.1. | P0 | M1 | U |
| FR-FMT-201 | Fill MUST resolve as one unit: declared, layout placeholder, master placeholder, style reference, no fill. | P0 | M1 | U |
| FR-FMT-202 | Line MUST resolve per sub-property through the same levels (section 6.2). | P0 | M1 | U |
| FR-FMT-203 | Effects MUST resolve as one unit, where an empty declared list stops the chain. | P0 | M1 | U |
| FR-FMT-204 | Scene 3D and shape 3D MUST resolve as separate units, using the effect style's 3D at the style-reference level. | P0 | M1 | U |
| FR-FMT-205 | Style references MUST resolve through [08](08-themes-styles.md): index 0 means no style, 1–999 the fill, line or effect style list, 1001 and above the background fill style list, with the reference color replacing `phClr`; a reference without a color makes `phClr` black, as PowerPoint draws it. | P0 | M1 | U |
| FR-FMT-206 | A style index past the end of a theme list MUST resolve to the last entry of that list and report `PS1006`, as PowerPoint draws it (FR-THM-143). | P0 | M1 | U |
| FR-FMT-207 | Each effective value MUST report its source level: `Declared`, `LayoutPlaceholder`, `MasterPlaceholder`, `StyleReference`, `Group`, `Background` or `BuiltInDefault`. | P0 | M1 | U |
| FR-FMT-208 | Effective formatting MUST be cached with the presentation version and invalidated by any mutation (FR-ARC-031). | P0 | M1 | U |
| FR-FMT-209 | Shapes inside groups MUST NOT inherit formatting from the group except through an explicit group fill; group effects apply to the group as a whole. | P0 | M1 | U |
| FR-FMT-210 | For placeholders without their own `p:style`, the nearest `p:style` in the placeholder chain MUST be used (section 13). | P1 | M1 | U |
| FR-FMT-211 | `GetEffectiveExplained` MUST list every level of the chain with its value for each property (T01.06.03), for agents and diagnostics. | P1 | M1 | U |

### 4.12 Editing

| ID | Requirement | Pri | MS | Verify |
|---|---|---|---|---|
| FR-FMT-220 | Setting a declared formatting member MUST increment the presentation version once. | P0 | M1 | U |
| FR-FMT-221 | Setting a member to `null` MUST remove the declared element so the chain resolves. | P0 | M1 | U |
| FR-FMT-222 | `ShapeFormat.UpdateLine` MUST apply a function to the declared line (or an empty one) and store the result, so callers change one sub-property without restating the others. | P0 | M1 | U |
| FR-FMT-223 | Assigning a picture fill from an image MUST register the image in the image collection of [14](14-pictures-imaging.md) with content-hash deduplication. | P0 | M1 | U |
| FR-FMT-224 | Enhancement: `ShapeFormat.CopyTo` MUST copy selected declared parts (fill, line, effects, 3D, style reference) to another owner, like PowerPoint's format painter. | P1 | M1 | U |
| FR-FMT-225 | Enhancement: `ShapeFormat.Materialize` MUST write the effective values as declared values, so content keeps its look when moved to a deck with another theme ("keep source formatting"). | P1 | M1 | U |
| FR-FMT-226 | Declared theme colors MUST stay references after theme changes and resolve against the new theme. | P0 | M1 | U |

## 5. Serialization mapping

PPTX mapping only; PPT and ODP mappings are in [22](22-ppt-binary-io.md) and [23](23-odp-io.md). One reader and one writer per element group serve every container (`p:spPr`, `p:grpSpPr`, `p:bgPr`, `a:tcPr`, `a:rPr`, `a:ln`, theme style lists, chart `c:spPr`). Writers emit children in schema order, omit attributes equal to their schema default unless present on read, and preserve unknown extensions at their anchors.

### 5.1 Fill choice

| ID | Requirement | Pri | MS | Verify |
|---|---|---|---|---|
| SR-FMT-001 | `EG_FillProperties` MUST map `a:noFill` → `NoFill`, `a:solidFill` → `SolidFill`, `a:gradFill` → `GradientFill`, `a:blipFill` → `PictureFill`, `a:pattFill` → `PatternFill`, `a:grpFill` → `GroupFill`, and absence → `null`. | P0 | M1 | R |
| SR-FMT-002 | Colors (`EG_ColorChoice`: `a:scrgbClr`, `a:srgbClr`, `a:hslClr`, `a:sysClr`, `a:schemeClr`, `a:prstClr` with transforms) MUST be read and written by the color mapping of [04](04-core-primitives.md). | P0 | M1 | R |
| SR-FMT-003 | The fill reader and writer MUST be shared by every container listed above, each writing the fill at its schema position. | P0 | M1 | R |

### 5.2 Gradient fill

| ID | Requirement | Pri | MS | Verify |
|---|---|---|---|---|
| SR-FMT-010 | `a:gradFill` MUST map attributes `flip` (`none`, `x`, `y`, `xy`; default `none`) and `rotWithShape` (boolean, absent kept as null). | P0 | M1 | R |
| SR-FMT-011 | `a:gsLst/a:gs` MUST map `pos` (`ST_PositiveFixedPercentage`) and the color child of each stop, in document order. | P0 | M1 | R |
| SR-FMT-012 | `a:lin` MUST map `ang` (`ST_PositiveFixedAngle`) and `scaled` (boolean, absent kept as null). | P0 | M1 | R |
| SR-FMT-013 | `a:path` MUST map `path` (`circle`, `rect`, `shape`) and child `a:fillToRect` (`l`, `t`, `r`, `b`, default 0). | P0 | M1 | R |
| SR-FMT-014 | `a:tileRect` (`l`, `t`, `r`, `b`, default 0, negative allowed) MUST map to `TileRect`. | P0 | M1 | R |
| SR-FMT-015 | The writer MUST emit `a:gsLst`, then `a:lin` or `a:path`, then `a:tileRect`. | P0 | M1 | C |

### 5.3 Pattern fill

| ID | Requirement | Pri | MS | Verify |
|---|---|---|---|---|
| SR-FMT-020 | `a:pattFill@prst` MUST map the 54 `ST_PresetPatternVal` tokens (`pct5` … `pct90`, `horz`, `vert`, `ltHorz`, `ltVert`, `dkHorz`, `dkVert`, `narHorz`, `narVert`, `dashHorz`, `dashVert`, `cross`, `dnDiag`, `upDiag`, `ltDnDiag`, `ltUpDiag`, `dkDnDiag`, `dkUpDiag`, `wdDnDiag`, `wdUpDiag`, `dashDnDiag`, `dashUpDiag`, `diagCross`, `smCheck`, `lgCheck`, `smGrid`, `lgGrid`, `dotGrid`, `smConfetti`, `lgConfetti`, `horzBrick`, `diagBrick`, `solidDmnd`, `openDmnd`, `dotDmnd`, `plaid`, `sphere`, `weave`, `divot`, `shingle`, `wave`, `trellis`, `zigZag`) to `PresetPattern`, keeping unknown or absent tokens. | P0 | M1 | R |
| SR-FMT-021 | `a:fgClr` and `a:bgClr` MUST map to `Foreground` and `Background`. | P0 | M1 | R |

### 5.4 Picture fill

| ID | Requirement | Pri | MS | Verify |
|---|---|---|---|---|
| SR-FMT-030 | `a:blipFill` MUST map attributes `dpi` and `rotWithShape` and children `a:blip`, `a:srcRect`, then `a:tile` or `a:stretch`. | P0 | M1 | R |
| SR-FMT-031 | `a:blip` MUST map `r:embed` (image part relationship), `r:link` (external relationship) and `cstate` (`email`, `screen`, `print`, `hqprint`, `none`; default `none`). | P0 | M1 | R |
| SR-FMT-032 | The effect children of `a:blip` MUST map to `Blip.Effects` in document order (section 5.8). | P0 | M1 | R |
| SR-FMT-033 | `a:blip/a:extLst` MUST map `asvg:svgBlip@r:embed` (extension URI `{96DAC541-7B7A-43D3-8B79-37D633B846F1}`, namespace `http://schemas.microsoft.com/office/drawing/2016/SVG/main`) → `SvgImage`, `a14:imgProps` (URI `{BEBA8EAE-BF5A-486C-A8C5-ECC9F3942E4B}`) → `ImageLayer` with the `a14:imgLayer@r:embed` part preserved, and `a14:useLocalDpi@val` (URI `{28A0092B-C50C-407E-A947-70E740481C1C}`) → `UseLocalDpi`; other extensions MUST be preserved. | P0 | M1 | R |
| SR-FMT-034 | `a:srcRect` (`l`, `t`, `r`, `b`; default 0) MUST map to `SourceRect`. | P0 | M1 | R |
| SR-FMT-035 | `a:stretch` with optional `a:fillRect` (`l`, `t`, `r`, `b`; default 0) MUST map to `StretchMode`. | P0 | M1 | R |
| SR-FMT-036 | `a:tile` MUST map `tx`, `ty` (default 0), `sx`, `sy` (default 100,000), `flip` (default `none`) and `algn` (`tl`, `t`, `tr`, `l`, `ctr`, `r`, `bl`, `b`, `br`; default `tl`) to `TileMode`. | P0 | M1 | R |
| SR-FMT-037 | A `a:blipFill` with neither `a:tile` nor `a:stretch` MUST keep `Mode = null` and render as tiles with the default values of `a:tile`, as PowerPoint does (section 13). | P1 | M1 | R |
| SR-FMT-038 | Image relationships MUST be remapped on clone and import, and images deduplicated by content hash. | P0 | M1 | R |

### 5.5 Backgrounds

| ID | Requirement | Pri | MS | Verify |
|---|---|---|---|---|
| SR-FMT-040 | `p:bg` (first child of `p:cSld`) MUST map attribute `bwMode` (default `white`) and the choice `p:bgPr` or `p:bgRef`. | P0 | M1 | R |
| SR-FMT-041 | `p:bgPr` MUST map `shadeToTitle` (default false), the fill and the effect properties; the writer MUST emit `<a:effectLst/>` when no effects are declared, as PowerPoint does. | P0 | M1 | R |
| SR-FMT-042 | `p:bgRef` MUST map `idx` and its color child to `BackgroundStyleReference`. | P0 | M1 | R |

### 5.6 Lines

| ID | Requirement | Pri | MS | Verify |
|---|---|---|---|---|
| SR-FMT-050 | `a:ln` MUST map attributes `w` (`ST_LineWidth`), `cap` (`rnd`, `sq`, `flat`), `cmpd` (`sng`, `dbl`, `thickThin`, `thinThick`, `tri`) and `algn` (`ctr`, `in`), each absent → null. | P0 | M1 | R |
| SR-FMT-051 | The line fill choice (`a:noFill`, `a:solidFill`, `a:gradFill`, `a:pattFill`) MUST map to `LineProperties.Fill`. | P0 | M1 | R |
| SR-FMT-052 | `a:prstDash@val` (`solid`, `dot`, `dash`, `lgDash`, `dashDot`, `lgDashDot`, `lgDashDotDot`, `sysDash`, `sysDot`, `sysDashDot`, `sysDashDotDot`) MUST map to `PresetDash` and `a:custDash/a:ds` (`d`, `sp`: `ST_PositivePercentage`) to `CustomDash`. | P0 | M1 | R |
| SR-FMT-053 | `a:round`, `a:bevel` and `a:miter@lim` (`ST_PositivePercentage`) MUST map to `LineJoin`. | P0 | M1 | R |
| SR-FMT-054 | `a:headEnd` and `a:tailEnd` MUST map `type` (`none`, `triangle`, `stealth`, `diamond`, `oval`, `arrow`), `w` and `len` (`sm`, `med`, `lg`). | P0 | M1 | R |
| SR-FMT-055 | `ask:lineSketchStyleProps` in `a:ln/a:extLst` ([MS-ODRAWXML]) MUST map attribute `sd` to the seed and the `ask:type` choice (`ask:lineSketchNone`, `ask:lineSketchCurved`, `ask:lineSketchFreehand`, `ask:lineSketchScribble`) to the type, preserving the geometry child verbatim. | P1 | M1 | R |
| SR-FMT-056 | The writer MUST emit the line fill, dash, join, `a:headEnd`, `a:tailEnd` and `a:extLst` in that order. | P0 | M1 | C |

### 5.7 Effects

| ID | Requirement | Pri | MS | Verify |
|---|---|---|---|---|
| SR-FMT-060 | `EG_EffectProperties` MUST map `a:effectLst` → `EffectList` and `a:effectDag` → `EffectDag`. | P0 | M1 | R |
| SR-FMT-061 | `a:effectLst` children MUST be read in any order and written in schema order: `a:blur`, `a:fillOverlay`, `a:glow`, `a:innerShdw`, `a:outerShdw`, `a:prstShdw`, `a:reflection`, `a:softEdge`; an empty list MUST be written as `<a:effectLst/>`. | P0 | M1 | R |
| SR-FMT-062 | `a:blur` MUST map `rad` (default 0) and `grow` (default true). | P0 | M1 | R |
| SR-FMT-063 | `a:fillOverlay` MUST map `blend` (`over`, `mult`, `screen`, `darken`, `lighten`; required) and its fill child. | P0 | M1 | R |
| SR-FMT-064 | `a:glow` MUST map `rad` (default 0) and its color child. | P0 | M1 | R |
| SR-FMT-065 | `a:innerShdw` MUST map `blurRad`, `dist` and `dir` (default 0) and its color child. | P0 | M1 | R |
| SR-FMT-066 | `a:outerShdw` MUST map `blurRad`, `dist`, `dir` (default 0), `sx`, `sy` (default 100,000), `kx`, `ky` (`ST_FixedAngle`, default 0), `algn` (default `b`), `rotWithShape` (default true) and its color child. | P0 | M1 | R |
| SR-FMT-067 | `a:prstShdw` MUST map `prst` (`shdw1`–`shdw20`, required), `dist`, `dir` (default 0) and its color child. | P0 | M1 | R |
| SR-FMT-068 | `a:reflection` MUST map `blurRad` (0), `stA` (100,000), `stPos` (0), `endA` (0), `endPos` (100,000), `dist` (0), `dir` (0), `fadeDir` (5,400,000), `sx` (100,000), `sy` (100,000), `kx` (0), `ky` (0), `algn` (`b`) and `rotWithShape` (true), defaults in parentheses. | P0 | M1 | R |
| SR-FMT-069 | `a:softEdge` MUST map `rad` (required). | P0 | M1 | R |
| SR-FMT-070 | `a:effectDag` and nested `a:cont` MUST map `type` (`sib`, `tree`; default `sib`) and `name`, and every `EG_Effect` child (including `a:alphaOutset@rad`, `a:relOff@tx/@ty`, `a:xfrm@sx/@sy/@kx/@ky/@tx/@ty`, `a:blend@blend` with `a:cont`, `a:effect@ref`, `a:fill`) in order; unchanged DAGs MUST be written verbatim. | P1 | M1 | R |

### 5.8 Image effects

| ID | Requirement | Pri | MS | Verify |
|---|---|---|---|---|
| SR-FMT-080 | `a:alphaBiLevel@thresh` and `a:biLevel@thresh` (`ST_PositiveFixedPercentage`, required) MUST map to their records. | P0 | M1 | R |
| SR-FMT-081 | `a:alphaCeiling`, `a:alphaFloor` and `a:grayscl` (no attributes) MUST map to their records. | P0 | M1 | R |
| SR-FMT-082 | `a:alphaInv` with an optional color child MUST map to `AlphaInverseEffect`. | P0 | M1 | R |
| SR-FMT-083 | `a:alphaMod` with its `a:cont` child MUST map to `AlphaModulateEffect`. | P1 | M1 | R |
| SR-FMT-084 | `a:alphaModFix@amt` (`ST_PositivePercentage`, default 100,000) and `a:alphaRepl@a` (`ST_PositiveFixedPercentage`, required) MUST map to their records. | P0 | M1 | R |
| SR-FMT-085 | `a:blur` inside `a:blip` MUST map to `BlurImageEffect` (`rad`, `grow`). | P0 | M1 | R |
| SR-FMT-086 | `a:clrChange@useA` (default true) with `a:clrFrom` and `a:clrTo` MUST map to `ColorChangeEffect`; `a:clrRepl` and `a:duotone` (two colors) to their records. | P0 | M1 | R |
| SR-FMT-087 | `a:fillOverlay` inside `a:blip` MUST map to `FillOverlayImageEffect`. | P1 | M1 | R |
| SR-FMT-088 | `a:hsl` MUST map `hue` (`ST_PositiveFixedAngle`), `sat` and `lum` (`ST_FixedPercentage`), all default 0; `a:lum` MUST map `bright` and `contrast` (`ST_FixedPercentage`, default 0); `a:tint` MUST map `hue` and `amt` (`ST_FixedPercentage`), default 0. | P0 | M1 | R |
| SR-FMT-089 | Image effects MUST be written in model order. | P0 | M1 | R |

### 5.9 3D

| ID | Requirement | Pri | MS | Verify |
|---|---|---|---|---|
| SR-FMT-100 | `a:scene3d` MUST map `a:camera` (required), `a:lightRig` (required), `a:backdrop` and `a:extLst`. | P0 | M1 | R |
| SR-FMT-101 | `a:camera` MUST map `prst` (62 `ST_PresetCameraType` tokens), `fov` (`ST_FOVAngle`), `zoom` (default 100,000) and child `a:rot` (`lat`, `lon`, `rev`). | P0 | M1 | R |
| SR-FMT-102 | `a:lightRig` MUST map `rig` (27 `ST_LightRigType` tokens), `dir` (`tl`, `t`, `tr`, `l`, `r`, `bl`, `b`, `br`) and child `a:rot`. | P0 | M1 | R |
| SR-FMT-103 | `a:backdrop` MUST map `a:anchor` (`x`, `y`, `z`), `a:norm` and `a:up` (`dx`, `dy`, `dz`) and `a:extLst`. | P1 | M1 | R |
| SR-FMT-104 | `a:sp3d` MUST map `z` (default 0), `extrusionH` (default 0), `contourW` (default 0), `prstMaterial` (15 tokens, default `warmMatte`), children `a:bevelT` and `a:bevelB` (`w`, `h` default 76,200; `prst` 12 tokens, default `circle`), `a:extrusionClr`, `a:contourClr` and `a:extLst`. | P0 | M1 | R |
| SR-FMT-105 | `a:scene3d` and `a:sp3d` MUST be read and written in `p:spPr`, `p:grpSpPr` (scene only), `a:bodyPr` ([11](11-text-model.md)) and theme effect styles ([08](08-themes-styles.md)). | P0 | M1 | R |

### 5.10 Extensions and PowerPoint notes

| ID | Requirement | Pri | MS | Verify |
|---|---|---|---|---|
| SR-FMT-110 | `a14:hiddenFill`, `a14:hiddenLine`, `a14:hiddenEffects`, `a14:hiddenScene3d` and `a14:hiddenSp3d` in `p:spPr/a:extLst` ([MS-ODRAWXML]) MUST be preserved with their extension URIs and exposed read-only. | P1 | M1 | R |
| SR-FMT-111 | Unknown extensions in `p:spPr`, `a:ln`, `a:blip` and effect elements MUST be preserved in order. | P0 | M1 | R |
| SR-FMT-112 | A line whose `w` is absent at every level MUST use the PowerPoint default width of FR-FMT-098 ([MS-OI29500] notes on attribute `ln@w`, to be confirmed in section 13). | P0 | M1 | U |
| SR-FMT-113 | The writer MUST never emit effect-list children out of schema order, because PowerPoint rejects such files. | P0 | M1 | C |
| SR-FMT-114 | Writing a new image fill MUST use `r:embed`; images that were linked-only on read MUST keep `r:link`. | P0 | M1 | R |

## 6. Behaviour and algorithms

### 6.1 Effective formatting chain

| Level | Source | Applies to |
|---|---|---|
| 1 `Declared` | The owner's `p:spPr` (or `p:grpSpPr`) | All properties |
| 2 `LayoutPlaceholder` | The matching layout placeholder's `p:spPr` ([07](07-document-model.md) matching) | Placeholders only |
| 3 `MasterPlaceholder` | The matching master placeholder's `p:spPr` | Placeholders only |
| 4 `StyleReference` | The owner's `p:style` (else the nearest `p:style` in its placeholder chain): `fillRef` → fill style, `lnRef` → line style, `effectRef` → effect style (with its scene and shape 3D), each with the reference color for `phClr` | All properties |
| 5 `BuiltInDefault` | No fill; no line (defaults of FR-FMT-098 for sub-properties); no effects; no 3D | All properties |

Group fills resolve at the point where `GroupFill` is found (FR-FMT-070); the background fill of `useBgFill` replaces the fill at level 1.

### 6.2 Line resolution

Each line sub-property (width, cap, compound, alignment, fill, dash, join, head, tail, sketch) takes the first value declared at levels 1–4; missing ones take the level-5 default. The line is drawn only when the resolved fill is not `NoFill` (FR-FMT-099). Example: `<a:ln w="38100"/>` on the shape with `lnRef idx="2"` yields width 3 pt from level 1 and color, dash and join from the theme's second line style.

### 6.3 Fill box, rotation and flips

- Shapes: the fill box is the shape's local box after group scaling ([09](09-shapes-geometry.md) §6.2).
- Group-fill children: the parent group's local box mapped into the child's local coordinates, so one gradient spans the whole group.
- Backgrounds and `useBgFill`: the slide rectangle.
- Text and table cells use the boxes defined by [11](11-text-model.md) and [13](13-tables.md).
- `rotWithShape` true (resolved default): the paint lives in shape-local coordinates and rotates and flips with the shape.
- `rotWithShape` false: direction-dependent parameters (the linear angle and tile orientation) are counter-rotated by the shape's slide-space rotation, so the fill keeps its page orientation; flips do not mirror the fill, and its box is the upright rectangle around the rotated box (measured; 24 §6.4). `shape` path gradients always turn with the shape.

### 6.4 Linear gradients

Let the box be (0..w, 0..h), c = (w/2, h/2), θ the angle and u = (cos θ, sin θ).

- Unscaled: L = w·\|cos θ\| + h·\|sin θ\|; start = c − u·L/2; end = c + u·L/2; the display list gets `LinearGradientPaint(start, end)` with pad extension in local coordinates. Isolines are perpendicular to u in shape space.
- Scaled: compute the same in the unit square (w = h = 1, L = \|cos θ\| + \|sin θ\|) and set the paint transform to scale(w, h); 45° then runs corner to corner on any aspect ratio.
- With a tile rectangle the box above is the tile rectangle (section 6.6).

### 6.5 Path gradients

Work in unit-square tile coordinates q ∈ [0, 1]² mapped onto the tile rectangle. The focus is F = [l, 1 − r] × [t, 1 − b] from `fillToRect`. Position 0 lies at the focus and position 1 at the far boundary.

- `circle`: circles in page units, not ellipses (measured). They run from the focus point, which divides each axis of the tile rectangle as l : r and t : b, to the circle around the tile rectangle, whose radius is half its diagonal; the centres move with them. This is a two-circle `RadialGradientPaint` ([24](24-scene-construction.md) §6.4). A focus with an area counts as its point.
- `rect`: `RectGradientPaint(focus F, bounds = unit square)` with the tile transform ([03](03-display-list.md) §6.5 max-norm rule).
- `shape`: `ShapeGradientPaint(boundary = the shape's path, focus F)` in shape space. Measured in PowerPoint with the default adjustments: lines, custom geometries and 61 presets (block arrows, callouts, ribbons, scrolls, waves and others) show the kind `circle` instead, and 36 presets (the rounded and snipped rectangles, `rtTriangle`, `cube` and others) the kind `rect`; the lists are in `ShapeGradientForms`.
- The fill box of every gradient is the bounds of the filled paths, not the box of the shape; with `rotWithShape` false it is the upright bounds of the turned paths (measured). `fillToRect` counts from the fill box also when there is a tile rectangle, and where its insets cross, the left and the top one decide.

### 6.6 Tile rectangle and flip

The tile rectangle T is the fill box inset by `tileRect` (ratios of the box size; negative values extend it). When T covers the box (the usual case, including PowerPoint's corner presets, which use outsets such as `l="-100000"`), the gradient is computed in T and clipped to the shape, with no tiling. Otherwise the gradient repeats as its mirror image along both axes whatever `flip` says (measured). A linear gradient does it with reflect extension; a path gradient is drawn tile by tile, clipped to the shape. The tile of `circle` is the square around its outer circle, and nothing is drawn between the circles. A fill of more than 1,024 tiles shows one tile and the last color around it.

### 6.7 Gradient stops

1. Clamp positions to 0–100,000 (`PS1007` when changed).
2. Stable-sort by position; equal positions keep document order and produce a hard edge.
3. No stops → no fill and `PS1001`; one stop → solid fill of that color.
4. Resolve colors ([08](08-themes-styles.md)) to `ColorF` with alpha; interpolation happens in the display list in sRGB space, with alpha interpolated linearly ([03](03-display-list.md) §4.3).
5. Outside the first and last positions the end colors extend.

### 6.8 Pattern tiles

Each preset is an 8×8 bit mask (1 = foreground). The tile is 8 × 8 cells of 1/96 inch (0.75 pt), anchored at the slide origin and aligned to the page (not rotated or scaled with the shape, section 13). The display list receives a `PatternPaint` whose tile sub-list fills the foreground cells (merged into horizontal runs) over a background rectangle; raster backends cache the 8×8 tile and sample it nearest-neighbour. PowerPoint smooths `dnDiag`, `upDiag` and `diagCross`: the cells of the line have a coverage of 234/255 and the cells beside it 64/255.

### 6.9 Picture fills

1. Source: the decoded raster or SVG image ([14](14-pictures-imaging.md)); the source rectangle selects u ∈ [l, 1 − r], v ∈ [t, 1 − b]; regions outside [0, 1] are transparent.
2. Image effects (section 6.14) apply to the cropped source.
3. Stretch: the destination D is the fill box inset by `fillRect`; the display list draws the image with the matrix mapping the unit square to D inside a clip of the shape path.
4. Tile: the natural tile size is the cropped pixel size × 72 ÷ DPI (the `dpi` attribute when greater than 0, else the image's DPI metadata, else 96), scaled by `sx` and `sy`; the first tile is placed at the alignment point of the fill box plus (`tx`, `ty`); the display list receives an `ImagePaint` with the flip mode as tile mode.
5. `rotWithShape` follows section 6.3.

### 6.10 Strokes

| Preset | ECMA description | Dash array (multiples of the width) |
|---|---|---|
| `solid` | 1 | — |
| `dot` | 1000 | 1, 3 |
| `dash` | 1111000 | 4, 3 |
| `lgDash` | 11111111000 | 8, 3 |
| `dashDot` | 11110001000 | 4, 3, 1, 3 |
| `lgDashDot` | 111111110001000 | 8, 3, 1, 3 |
| `lgDashDotDot` | 1111111100010001000 | 8, 3, 1, 3, 1, 3 |
| `sysDash` | 1110 | 3, 1 |
| `sysDot` | 10 | 1, 1 |
| `sysDashDot` | 111010 | 3, 1, 1, 1 |
| `sysDashDotDot` | 11101010 | 3, 1, 1, 1, 1, 1 |

- Width w is in points; w = 0 is a hairline. Dash multiples use w. A hairline is always solid, as in PowerPoint.
- Caps on dashes: with `rnd` caps every dash length d·w becomes max(d·w − w, 0) and every gap s·w becomes s·w + w, so the cap extensions keep the period (a zero-length round dash is a dot of diameter w). `StrokeStyle.CapsOnDashes` is true. With `sq` caps the dashes keep their lengths and only the ends of the line get caps (`CapsOnDashes` false).
- Start of the dashes (measured): on a closed figure they are counted from its last corner, so that the side which closes it comes first; a figure whose last segment ends at its first point starts there. With `rnd` caps the first dash of a closed figure starts w before that point, on an open path at its end. Dashes of an inset line are multiples of the drawn width 2·w.
- Compound lines split the width into bands from the outer side (left of the path direction) inward:

| Compound | Bands (line, gap, line, …) as fractions of w |
|---|---|
| `sng` | 1 |
| `dbl` | 1/3, 1/3, 1/3 |
| `thickThin` | 3/5, 1/5, 1/5 |
| `thinThick` | 1/5, 1/5, 3/5 |
| `tri` | 1/6, 1/6, 2/6, 1/6, 1/6 |

  Each line band becomes the fill of an offset-outline region ([03](03-display-list.md) §4.4); dashes apply to every band identically.
- Inset alignment on closed subpaths: stroke 2·w centred and clip to the fill area. An open subpath moves by w/2 to the right of its direction.
- Joins map to `Round`, `Bevel` or `Miter` with limit = `lim` ÷ 100,000 (default 8). PowerPoint draws the round joins of 30 presets (most stars, some block arrows and arrow callouts, `cube`, `plus`, the ellipse ribbons and math signs) as miter joins (measured; the list is `PresetJoins`); a bevel is kept, and a custom geometry obeys its line.
- Line fills: solid → `SolidPaint`; gradient → the paint computed over the outside bounds of the stroke; pattern → the page-aligned pattern paint.

### 6.11 Arrowheads

The measured sizes, trimming and axis of [24](24-scene-construction.md) §6.5.3 are normative and replace the values below where they differ (the base is max(w, 2 pt), for example). In a local frame with the end point at the origin and +x pointing back along the line:

| Type | Outline | Line trimmed by |
|---|---|---|
| `triangle` | Filled polygon (0, 0), (L, −W/2), (L, W/2) | 0.5·L |
| `stealth` | Filled polygon (0, 0), (L, −W/2), (0.6·L, 0), (L, W/2) | 0.5·L |
| `diamond` | Filled polygon (L/2, 0), (0, −W/2), (−L/2, 0), (0, W/2) | 0 |
| `oval` | Filled ellipse centred at the origin with radii L/2 and W/2 | 0 |
| `arrow` | Open polyline (L, −W/2), (0, 0), (L, W/2) stroked with the line's width, join and cap | w/2 |

The direction is the tangent of the path at the end (the derivative of the last segment, falling back to earlier points when it is zero). The head applies to the start of the first open subpath and the tail to the end of the last one; closed subpaths and zero-length paths get none. Arrowheads use the line's paint, are never dashed or compound, and are drawn after the stroke (section 13 records the calibration of the size factors).

### 6.12 Effects mapping and composition

| Effect | Display-list effect | Mapping |
|---|---|---|
| `outerShdw` | `OuterShadow` | Color with alpha; blur radius, distance in points; direction in radians, rotated by the shape's rotation when `rotWithShape`; scales; skews in radians; alignment |
| `innerShdw` | `InnerShadow` | Color, blur radius, distance, page-relative direction |
| `prstShdw` | One or two `OuterShadow`/`InnerShadow` entries | Expansion table of section 6.13 |
| `glow` | `Glow` | Color, radius |
| `softEdge` | `SoftEdge` | Radius |
| `reflection` | `Reflection` | All parameters; `sy = −100,000` performs the vertical flip, alignment selects the mirror edge |
| `blur` | `Blur` | Radius, grow |
| `fillOverlay` | `FillOverlay` | Paint from the fill over the shape's fill box; blend mode |

Effects with zero radius and distance are not emitted, except an outer shadow that is scaled, skewed or mirrored, which stays visible (several preset shadows of section 6.13).

The following was measured in PowerPoint 16.0 build 20625 (`Slide.Export` to PNG at 1920 × 1080, 45 shapes; the renders of PowerSharp reach SSIM 0.988 to 1.000 per shape); T10.10.06 confirms it over all pairs.

- **Blur.** The Gaussian of `outerShdw`, `innerShdw`, `reflection` and `blur` has σ = radius ÷ 3. The display list has σ = radius ÷ 2, so it gets two thirds of these radii.
- **What the effects work on.** `innerShdw` and `fillOverlay` work on the fill alone: the line above keeps its color, and a shape without a fill has none. `softEdge`, `blur` and `glow` work on the fill and the line and leave the text alone. The outer shadow and the reflection hold the text too. A shape with neither fill nor line shows the outer shadow, unless it is scaled or skewed, and the reflection of its text, and none of the other effects.
- **Order.** The inner shadow and the overlay come first, then soft edge and blur, then the glow. The outer shadow is cast by the result with the glow. The reflection holds everything, the glow and the outer shadow included. The scene nests layers where one display-list stack, which computes all effects from the same content, would give another result.
- **Anchor and fade.** A shadow or reflection is anchored to the box of the shape with its line, also when the content of the layer reaches further. The reflection fades over the area with the glow and the outer shadow. On a shape with much text it starts to fade up to 9 points earlier; that is not explained and not copied.
- **Graphs.** Every effect of an `effectDag` draws only its own output: a graph with a shadow and nothing else shows the shadow and not the shape, a tree gives the output of one child to the next, and `blend` draws its container over the shape. The shape is seen where `fillLine` refers to it. The approximation of FR-FMT-130 always shows the shape.

### 6.13 Preset shadows

The 20 presets expand into one or two outer shadows through a table measured from PowerPoint 16.0 build 20625 (T10.03.07, `PresetShadowTable`). The element gives the distance and direction, both 0 when absent, and the color. Every shadow has zero blur, does not rotate with the shape and has the alignment `b` unless the table says otherwise; the skew is atan(cos 30°). The lightened color adds 102 to each 8-bit sRGB component of the resolved color, clamped, and keeps its alpha.

The names come from the standard and often do not describe what PowerPoint draws; PowerPoint is followed. An earlier version of this table, written from the names, gave `shdw2` a large blur, `shdw5` two shadows, `shdw10` an inner shadow and `shdw13`, `shdw17` and `shdw18` one, which the renders contradict.

| Preset | Name in the standard | Outer shadows |
|---|---|---|
| `shdw1` | Top-left drop shadow | One, plain offset |
| `shdw2` | Top-left large drop shadow | One, plain offset |
| `shdw3` | Back-left long perspective shadow | One, sy 50%, kx +40.89° |
| `shdw4` | Back-right long perspective shadow | One, sy 50%, kx −40.89° |
| `shdw5` | Top-left double drop shadow | One, plain offset |
| `shdw6` | Bottom-right small drop shadow | One, plain offset |
| `shdw7` | Front-left long perspective shadow | One, sy −50%, kx +40.89° |
| `shdw8` | Front-right long perspective shadow | One, sy −50%, kx −40.89° |
| `shdw9` | 3D outer box shadow | One, sx and sy 75%, alignment `tl` |
| `shdw10` | 3D inner box shadow | One, sx and sy 125%, alignment `br` |
| `shdw11` | Back-center perspective shadow | One, sy 50%, kx +40.89° |
| `shdw12` | Top-right drop shadow | One, sy 50%, kx −40.89° |
| `shdw13` | Front-bottom shadow | Two: a lightened one at twice the distance, behind one at the distance |
| `shdw14` | Back-left perspective shadow | One, plain offset |
| `shdw15` | Back-right perspective shadow | One, sy −50%, kx +40.89° |
| `shdw16` | Bottom-left drop shadow | One, sy −50%, kx −40.89° |
| `shdw17` | Bottom-right drop shadow | Two: a lightened one at the distance in the opposite direction, behind one at the distance |
| `shdw18` | Front-left perspective shadow | Two: a lightened one at the distance in the opposite direction, behind one at the distance |
| `shdw19` | Front-right perspective shadow | One, sy 50% |
| `shdw20` | Top-left small drop shadow | One, sy −100% |

### 6.14 Image-effect math

These formulas are the single normative definition for every consumer: the image kernels of [14](14-pictures-imaging.md) §6.13.3 (FR-IMG-633), scene construction ([24](24-scene-construction.md)) and both rasterizers ([25](25-raster-backend.md), [26](26-native-core.md)).

Notation: channels R, G, B, A in [0, 1], straight alpha, gamma-encoded sRGB; Y = 0.299·R + 0.587·G + 0.114·B (section 13); results are clamped to [0, 1]; percentages are fractions (100,000 = 1). Where PowerPoint draws something else, the "PowerPoint" column below applies; the implementation keeps that choice in one switch (`EffectContext.FollowPowerPoint`, on by default) and the "Formula" column is what it draws when the switch is off.

| Effect | Formula | PowerPoint (measured, applies by default) |
|---|---|---|
| `alphaBiLevel(t)` | A′ = A ≥ t ? 1 : 0 | same |
| `alphaCeiling` | A′ = A > 0 ? 1 : 0 | same |
| `alphaFloor` | A′ = A < 1 ? 0 : 1 | same |
| `alphaInv(c?)` | A′ = 1 − A; RGB′ = c.RGB when c is present | without c, RGB′ = black |
| `alphaMod(container)` | A′ = A · A_container | not measured |
| `alphaModFix(amt)` | A′ = min(1, A · amt) | an amt above 1 changes nothing |
| `alphaRepl(a)` | A′ = a | same |
| `biLevel(t)` | RGB′ = Y ≥ t ? (1, 1, 1) : (0, 0, 0) | Y is G of P1 |
| `blur(rad, grow)` | Gaussian with σ = rad/2 at display scale | draws nothing (P6), so the formula applies |
| `clrChange(from, to, useA)` | Matching pixels (8-bit distance ≤ tolerance per channel): RGB′ = to.RGB; A′ = useA ? to.A : A | P4 |
| `clrRepl(c)` | RGB′ = c.RGB; A′ = A · c.A | A′ = A: the alpha of c is ignored |
| `duotone(c₁, c₂)` | RGB′ = c₁.RGB + (c₂.RGB − c₁.RGB) · Y | in bytes, (c₁·(255 − G) + c₂·G + 127) div 255, G of P1; the alpha of the colours is ignored |
| `fillOverlay(fill, mode)` | Blend(fill, image) within A | P5 |
| `grayscl` | RGB′ = (Y, Y, Y) | RGB′ = (G, G, G), G of P1 |
| `hsl(h, s, l)` | Convert to HSL; H′ = (H + h) mod 360°; S′ = S + s·(s ≥ 0 ? 1 − S : S); L′ = L + l·(l ≥ 0 ? 1 − L : L); convert back | P3: H′ = (H + ⌊h·240/360°⌋) mod 240, L′ = clamp(⌊L·s⌋, 0, 240), S′ = clamp(⌊S·l⌋, 0, 240) |
| `lum(b, c)` | k = c ≥ 0 ? 1 / max(1 − c, 0.001) : 1 + c; each channel v′ = (v − 0.5)·k + 0.5 + b | in bytes, with h = 127.5·b and k in single precision: v′ = clamp(⌊(v + h − 127.5)·k + 127.5 + h⌋, 0, 255) |
| `tint(h, amt)` | Target T = HSL(h, 1, L(pixel)) for amt ≥ 0, HSL(h + 180°, 1, L) for amt < 0; RGB′ = RGB + (T.RGB − RGB)·\|amt\| | P3: only the hue moves. In single precision, in turns: s = H/240, d = h/360° − s brought into [−0.5, 0.5] by one turn, r = s + d·amt brought into [0, 1], H′ = ⌊r·240⌋ mod 240; L and S stay |

- **P1, gray.** G = (2125·R + 7154·G + 721·B) div 10000 over the bytes.
- **P2, translucent pixels.** PowerPoint holds the image premultiplied with 8 bits. Every colour effect therefore reads, for alpha a < 255, c′ = min(255, ((c·a + 127) div 255)·255 div a), and black for a = 0.
- **P3, hue, lightness and saturation.** The integer conversion of Windows colours: L = ((max + min)·240 + 255) div 510; a gray has S = 0 and H = 160; otherwise, with r = max − min, S = (r·240 + (max + min) div 2) div (max + min) for L ≤ 120 and (r·240 + (510 − max − min) div 2) div (510 − max − min) above; Rd = ((max − R)·40 + r div 2) div r and likewise Gd and Bd; H = Bd − Gd where R = max, else 80 + Rd − Bd where G = max, else 160 + Gd − Rd, taken mod 240. Back: for S = 0 every channel is L·255 div 240; otherwise m₂ = (L·(240 + S) + 120) div 240 for L ≤ 120 and L + S − (L·S + 120) div 240 above, m₁ = 2L − m₂, and each channel is (f·255 + 120) div 240 where f reads hue H + 80 (red), H (green) or H − 80 (blue), mod 240: m₁ + ((m₂ − m₁)·hue + 20) div 40 below 40, m₂ below 120, m₁ + ((m₂ − m₁)·(160 − hue) + 20) div 40 below 160, else m₁.
- **P4, clrChange.** With useA: R, G, B and A each within 1 level of `from`; the pixel takes `to` with its alpha. Without useA: exactly the RGB of `from`, any alpha, which stays. A configured tolerance applies on top (the larger of the two counts).
- **P5, fillOverlay of a blip.** The file's `over` is the blend mode overlay; `mult`, `screen`, `darken`, `lighten` are the modes of those names. The fill composites over the image (αo = αs + αb·(1 − αs); premultiplied colour αs·(1 − αb)·Cs + αs·αb·B + (1 − αs)·αb·Cb), so it shows where the image is transparent. The shading of a path (`lighten`, `darken` of a preset path) stays within the alpha.
- **P6, blur of a blip.** PowerPoint 2019 draws a picture whose blip holds `a:blur` with a radius above 0 as nothing at all, on screen export; that is not copied. (The blur of a shape's `a:effectLst` is another effect; on a picture it measured as a Gaussian with σ = rad/3, without edge clamping, clipped to the frame for `grow="0"`.)

Method and error (PowerPoint 16.0 build 20625, `Slide.Export` to PNG, swatches over white and over black, identity control exact): gray, duotone, biLevel, hsl (37 parameter sets), `clrRepl`, `alphaInv` and the alpha effects show no difference beyond compositing rounding (at most 4 levels on translucent pixels); `lum` differs by 1 level in about 2 percent of the channels; `tint` differs in 0.8 percent of the channels by up to 7 levels (one step of hue) and in 0.15 percent by up to 6 on parameters held out; `fillOverlay` with an opaque paint is exact at alpha 1 and within 2 levels at 50 percent. Not settled, and left to the formula: how a translucent paint mixes in `over`.

Every effect is computed in double precision from the bytes that the effect before it left, with IEEE 754 basic operations and `DeterministicMath` only, and rounded half to even; there is one scalar path, so results do not depend on the processor (FR-FMT-172).

### 6.15 3D approximations

Level A (P1, M2): flat front view, for shapes, connectors and pictures that have both `a:scene3d` and `a:sp3d`; a bevel without a scene is not drawn. A shape with a scene and no \:sp3d\ is drawn unlit, which was not measured. The rest was measured in PowerPoint 16.0 build 20625 (`Slide.Export` at 2 pixels per point).

- **Light.** The color c of the fill and of the line becomes c · F + H, where the factor F and the highlight H follow from the normal of the surface by the formula and the tables of FR-FMT-186, with all lights of the rig. The face, whose normal points at the viewer, is lit too. Text is drawn above and is not lit. The lights turn with the shape when it is rotated, and stay when it is flipped.
- **Bevel.** The top bevel is a band of width `w` inside the outer edge of the shape and its line (default `w` and `h` 76,200 EMU, preset `circle`, material `warmMatte`). At the distance t · `w` from the edge the surface is tilted outward by the angle of the profile of the preset at t, whose tangent is multiplied by `h` ÷ `w`. The 12 profiles are team-authored tables of 60 angles, fitted to the colors of the four sides of a square under two light directions; the root mean square residual is at most 1.2 of 255. Corners are mitered, reentrant ones too. Bands of opposite sides end where they meet; the profile is cut off there, not compressed. With a bevel the line has mitered joins whatever its declared join, the line of a picture is centered on the edge instead of outside of it, and a line without a fill is beveled along both edges.
- **Shapes of several parts.** A preset with lightened or darkened paths (`can`, `foldedCorner`, `bevel`) has the light of its face and no bevel. PowerPoint does bevel the outline of `smileyFace`; that exception is not copied.
- **Contour.** A line of `contourW` with round corners, centered on the outer edge of the shape and its line, in the contour color without any light. A bevel covers its inner half. A shape without a fill has it too.
- **Materials.** Where the opacity of a material depends on the direction (`clear`, `translucentPowder`, `softEdge`) it is the mask of the layer. `legacyWireframe` draws the edges as thin black lines and no faces. Highlights keep their strength on translucent colors.
- **Drawing.** Plain colors are painted lit, as linear gradients across the band of each side. Other fills and pictures are drawn as usual into an isolated layer, on which Multiply (F ÷ (1 − H), up to 1), ColorDodge (the part above 1) and Screen (H) have the same result; they composite source-atop. On pixels that are translucent themselves this is only approximate.
- **Not drawn.** The backdrop and the bevel of a shape of several parts are ignored, and the light on the front of a turned shape is that of an unturned one, which `PS1005` reports once per document. More than 2,048 sides of the flattened outline are drawn without a bevel and without the sides of an extrusion.

Level B (P2, M4): the camera rotation (preset table or explicit `rot`) and projection (orthographic for front, isometric and oblique presets, perspective with field of view and zoom for perspective presets) transform the front face — affine for orthographic and oblique, a mesh-warped raster island for perspective. Extrusion sides are swept along the projected depth vector, shaded by the light rig, drawn back to front behind the front face; bottom bevels render on the back face. The camera and the extrusion are drawn as [24](24-scene-graph.md) §6.8 defines; the mesh-warped island of perspective cameras is not drawn yet (T24.06.06), the affine fit stands for it. Materials modulate diffuse and specular response.

True 3D rendering of meshes is not planned (P3).

### 6.16 Backgrounds

- Resolution: the slide's `p:bg`, else its layout's, else its master's; notes slides use the notes master, handout pages the handout master. When no level declares a background the effective background is a solid fill of scheme color `bg1` through the color map.
- `p:bgRef`: index 0 means no background; 1–999 select fill styles; 1001 and above select background fill styles; the reference color replaces `phClr`.
- The fill box is the slide rectangle. Background effects and `shadeToTitle` are preserved but not rendered (section 13).
- `useBgFill`: the shape is filled with the background paint computed in slide coordinates and clipped to the shape's path, so it shows the background and hides shapes behind it.

## 7. Rendering rules

| ID | Requirement | Pri | MS | Verify |
|---|---|---|---|---|
| RR-FMT-001 | Solid fills MUST map to `SolidPaint` with the color resolved through [08](08-themes-styles.md), alpha included. | P0 | M2 | V |
| RR-FMT-002 | Paints MUST be computed in the fill box of section 6.3 and transformed with their owner according to `rotWithShape`. | P0 | M2 | V |
| RR-FMT-003 | Linear gradients MUST map to `LinearGradientPaint` by section 6.4. | P0 | M2 | V |
| RR-FMT-004 | Circle path gradients MUST map to `RadialGradientPaint` by section 6.5, exactly for point foci. | P0 | M2 | V |
| RR-FMT-005 | Rectangle path gradients MUST map to `RectGradientPaint`. | P0 | M2 | V |
| RR-FMT-006 | Shape path gradients MUST map to `ShapeGradientPaint` with the shape's path as boundary. | P0 | M2 | V |
| RR-FMT-007 | Gradients whose tile rectangle does not cover the fill box MUST repeat as their mirror image (section 6.6). | P1 | M2 | V |
| RR-FMT-008 | Gradient stops MUST be normalized by section 6.7 before emission. | P0 | M2 | U |
| RR-FMT-009 | Fills MUST mirror with shape flips, and with `rotWithShape` false MUST keep their page orientation when the shape rotates. | P0 | M2 | V |
| RR-FMT-010 | Pattern fills MUST map to `PatternPaint` with 8×8 tiles of 0.75 pt cells anchored at the slide origin (section 6.8) and MUST be sampled without smoothing by raster backends. | P0 | M2 | V |
| RR-FMT-011 | Stretched picture fills MUST draw the cropped, effect-processed image into the stretch rectangle, clipped to the shape's path. | P0 | M2 | V |
| RR-FMT-012 | Tiled picture fills MUST map to `ImagePaint` with tile size, alignment, offsets, scales and flip mode by section 6.9. | P0 | M2 | V |
| RR-FMT-013 | Negative source-rectangle insets MUST add transparent margins around the image. | P0 | M2 | V |
| RR-FMT-014 | When `Blip.SvgImage` is present and the SVG interpreter of [14](14-pictures-imaging.md) is available, the SVG MUST render instead of the raster fallback unless render options disable it. | P0 | M2 | V |
| RR-FMT-015 | The blip's image-effect chain MUST be attached to the `ImageResource` ([03](03-display-list.md) §4.6) so that every backend applies identical effects. | P0 | M2 | U |
| RR-FMT-016 | Group fills MUST paint with the parent group's paint mapped into the child's coordinates. | P0 | M2 | V |
| RR-FMT-017 | The effective background MUST be the first drawing of each slide page, inside a background artifact scope, covering the whole page. | P0 | M2 | V |
| RR-FMT-018 | Shapes with `useBgFill` MUST be filled with the background paint in slide coordinates, clipped to their path. | P1 | M2 | V |
| RR-FMT-019 | Lines MUST map to `StrokeStyle` (width, cap, join, miter limit, dash array, `CapsOnDashes`; the dash offset is that of section 6.10) painted with the line fill. | P0 | M2 | V |
| RR-FMT-020 | Dash arrays MUST follow the table and the cap compensation of section 6.10. | P0 | M2 | V |
| RR-FMT-021 | Compound lines MUST render as filled offset-outline bands with the ratios of section 6.10. | P0 | M2 | V |
| RR-FMT-022 | Inset lines on closed subpaths MUST render as a double-width stroke clipped to the fill area. | P0 | M2 | V |
| RR-FMT-023 | Gradient and pattern line fills MUST paint the stroke region; a gradient spans the outside bounds of the stroke. | P1 | M2 | V |
| RR-FMT-024 | Arrowheads MUST follow section 6.11 for geometry, trimming, tangent, placement and paint, and MUST be drawn after the stroke. | P0 | M2 | V |
| RR-FMT-025 | Sketched lines MUST render by perturbing the flattened outline with deterministic noise seeded by `sd` (amplitude and frequency per sketch type from a team-authored table, two passes for `scribble`); until implemented they MUST render as plain lines with `PS1010`. | P2 | M4 | V |
| RR-FMT-026 | Effects MUST map to the effect stack of the owner's layer by section 6.12. | P0 | M2 | V |
| RR-FMT-027 | Outer shadows MUST scale and skew about the alignment point of the content bounds before offsetting, and rotate the offset with the shape when `rotWithShape` is true. | P0 | M2 | V |
| RR-FMT-028 | Inner shadows MUST use page-relative directions. | P1 | M2 | V |
| RR-FMT-029 | Reflections MUST mirror through their scale factors about the alignment edge and apply the opacity ramp from (`stPos`, `stA`) to (`endPos`, `endA`) along `fadeDir`. | P0 | M2 | V |
| RR-FMT-030 | Preset shadows MUST render through the expansion table of section 6.13. | P0 | M2 | V |
| RR-FMT-031 | Shapes with neither fill nor visible line MUST apply their effects to their text glyphs. | P0 | M2 | V |
| RR-FMT-032 | Effects MUST compose in the order of section 6.12, and [03](03-display-list.md) §4.5 MUST be updated whenever the calibration study changes it. | P0 | M2 | V |
| RR-FMT-033 | Group effects MUST apply to the composited group layer. | P0 | M2 | V |
| RR-FMT-034 | Effects whose radius, distance and scale changes are all zero MUST NOT be emitted. | P1 | M2 | U |
| RR-FMT-035 | Backends without effect support MUST receive raster islands per [03](03-display-list.md) §5.2; formatting code MUST NOT special-case backends. | P0 | M3 | V |
| RR-FMT-036 | Level A 3D approximations (bevel shading bands and contours) MUST render by section 6.15. | P1 | M2 | V |
| RR-FMT-037 | Level B 3D approximations (camera projection and extrusion) MUST render by section 6.15. | P2 | M4 | V |
| RR-FMT-038 | All 3D shading MUST be driven by the team-authored material and light-rig tables. | P1 | M2 | V |
| RR-FMT-039 | Fills and lines MUST reach SSIM ≥ 0.98, effects ≥ 0.95 and level A 3D ≥ 0.90 against PowerPoint references on the visual corpus. | P0 | M2 | V |
| RR-FMT-040 | Effect DAGs MUST render by FR-FMT-130. | P2 | M2 | V |

## 8. Errors, limits and security

Limits (configurable through [05](05-diagnostics-limits-resources.md)):

| Limit | Default | On excess |
|---|---|---|
| `MaxGradientStops` | 1,024 | Extra stops preserved, not rendered (`PS1007`) |
| `MaxCustomDashStops` | 256 | Extra stops preserved, not rendered |
| `MaxImageEffectsPerBlip` | 64 | Extra effects preserved, not applied (`PS1011`) |
| `MaxEffectDagDepth` | 32 | DAG preserved, rendered without effects (`PS1004`) |
| Image-effect pixel budget | Pixel budget of [05](05-diagnostics-limits-resources.md) | Effects skipped for that image (`PS1011`) |

Diagnostics:

| Code | Severity | Meaning |
|---|---|---|
| PS1001 | Warning | Gradient with no stops; rendered as no fill |
| PS1002 | Warning | Unknown preset token (pattern, dash, shadow, camera, light rig, material, bevel, blend mode) preserved; default used |
| PS1003 | Warning | Missing or broken image relationship in a blip |
| PS1004 | Info | Effect DAG rendered approximately |
| PS1005 | Info | 3D formatting rendered approximately (once per document) |
| PS1006 | Warning | Style reference index outside the theme's style lists |
| PS1007 | Warning | Value out of range clamped |
| PS1008 | Warning | Linked image not resolved |
| PS1009 | Info | Office image layer present; baked image used |
| PS1010 | Info | Sketched line rendered as a plain line |
| PS1011 | Warning | Image-effect combination approximated or skipped |

| ID | Requirement | Pri | MS | Verify |
|---|---|---|---|---|
| FR-FMT-300 | Readers and renderers MUST enforce the limits above with the stated outcomes. | P0 | M1 | U |
| FR-FMT-301 | Every diagnostic code above MUST be registered (T05.01.01) with severity and remediation text. | P0 | M1 | C |
| FR-FMT-302 | Linked images MUST NOT be fetched except through the caller's `IResourceResolver`; the default resolver performs no network I/O (constraint C3). | P0 | M1 | U |
| FR-FMT-303 | Out-of-range effect and 3D parameters MUST be clamped for rendering with `PS1007` while the model keeps the declared values. | P0 | M2 | U |
| FR-FMT-304 | Image effects and 3D rendering MUST honour cancellation and the pixel budget. | P0 | M2 | U |
| FR-FMT-305 | Color values in formatting MUST be finite and in range; NaN or infinite scRGB components read from files MUST be clamped to 0 with `PS1007`. | P0 | M1 | U |

## 9. Non-functional requirements

| ID | Requirement | Pri | MS | Verify |
|---|---|---|---|---|
| NFR-FMT-001 | Effective formatting of one shape MUST resolve in ≤ 2 µs when cached and ≤ 25 µs uncached on a Tier 1 x64 runner. | P1 | M1 | B |
| NFR-FMT-002 | Building paints, strokes and effect stacks for a 1,000-shape slide MUST take ≤ 5 ms. | P1 | M2 | B |
| NFR-FMT-003 | One color image effect on a 4-megapixel image MUST take ≤ 30 ms single-threaded with SIMD, and a blur with σ ≤ 20 px ≤ 120 ms. | P1 | M2 | B |
| NFR-FMT-004 | Pattern tiles, dash arrays and arrowhead outlines MUST be computed once per distinct input per render session. | P1 | M2 | B |
| NFR-FMT-005 | Dash and arrowhead generation for a 10,000-segment path MUST take ≤ 5 ms. | P2 | M2 | B |
| NFR-FMT-006 | Shapes with identical formatting MUST share record instances after load (deduplicated per part), adding ≤ 64 bytes of references per shape. | P2 | M1 | B |
| NFR-FMT-007 | Resolution and its caches MUST be safe for concurrent readers of an unmodified presentation (FR-ARC-070). | P0 | M1 | U |
| NFR-FMT-008 | Level A 3D approximation of one shape MUST take ≤ 3 ms at 300 DPI. | P2 | M2 | B |

## 10. Test and acceptance

| ID | Requirement | Pri | MS | Verify |
|---|---|---|---|---|
| TR-FMT-001 | The round-trip corpus MUST cover every element and attribute of section 5, including extensions and hidden formatting, with no semantic XML diff (S36.03). | P0 | M1 | R |
| TR-FMT-002 | Effective-chain tests MUST cover each level as source for fill, every line sub-property, effects, scene 3D and shape 3D, `phClr` substitution, empty effect lists and out-of-range style indexes. | P0 | M1 | U |
| TR-FMT-003 | Gradient tests MUST cover angles 0°–345° in 15° steps, scaled and unscaled, aspect ratios 1:1, 3:1 and 1:3, `rotWithShape` on and off at 30° rotation, both flips, and the five direction presets, against PowerPoint renders (SSIM ≥ 0.98). | P0 | M2 | V |
| TR-FMT-004 | All 54 patterns MUST match PowerPoint renders on ≥ 99% of pixels at 96 DPI and reach SSIM ≥ 0.98 at 300 DPI. | P0 | M2 | V |
| TR-FMT-005 | Picture-fill tests MUST cover stretch with and without fill rectangles, positive and negative source rectangles, and tiling with every alignment, flip mode and scale. | P0 | M2 | V |
| TR-FMT-006 | Line tests MUST cover the 11 dashes with each cap, the five compound types, inset alignment, the three joins, miter limits and gradient line fills. | P0 | M2 | V |
| TR-FMT-007 | Arrowhead tests MUST cover the six types at the nine size combinations on three widths and on curved ends. | P0 | M2 | V |
| TR-FMT-008 | Effect tests MUST sweep each effect's parameters against PowerPoint renders (SSIM ≥ 0.95) and include a combination matrix that confirms or corrects the composition order of section 6.12. | P0 | M2 | V |
| TR-FMT-009 | Image-effect tests MUST check exact values on synthetic images for every formula of section 6.14, golden images for each effect, and bit-identity between SIMD and scalar paths on all Tier 1 RIDs. | P0 | M2 | U |
| TR-FMT-010 | 3D tests MUST round-trip every 3D element and compare level A and level B renders with PowerPoint (SSIM ≥ 0.90 and ≥ 0.85). | P1 | M2 | V |
| TR-FMT-011 | Background tests MUST cover inheritance across slides, layouts, masters, notes and handouts, `bgRef` index ranges and `useBgFill`. | P0 | M1 | U |
| TR-FMT-012 | Every operation of section 12.4 MUST have tests for valid apply, each error code, dry run and rollback (TR-AIX-002). | P0 | M1 | U |
| TR-FMT-013 | `DeckView` snapshot tests MUST cover the formatting fields at `Style` and `Full` levels (TR-AIX-001). | P0 | M1 | U |
| TR-FMT-014 | Every lint rule of section 12.6 MUST have positive and negative fixtures whose suggested operations clear the finding (TR-AIX-004). | P0 | M2 | U |
| TR-FMT-015 | Fuzz targets MUST cover the fill, line, effect and 3D readers and image-effect parameter ranges (S36.06). | P0 | M2 | F |
| TR-FMT-016 | Formatting XML written for the corpus MUST validate against the ECMA-376 and Office extension schemas (S36.05). | P0 | M1 | C |
| TR-FMT-017 | The performance suite MUST measure NFR-FMT-001..008 with trend storage. | P1 | M2 | B |

Exit criteria for E10:

1. All P0 requirements of sections 4, 5, 7, 8 and 12 implemented with tests passing on Tier 1 RIDs.
2. TR-FMT-003 to TR-FMT-009 meet their thresholds, and the composition order of section 6.12 is confirmed and reflected in [03](03-display-list.md) §4.5.
3. The formatting round-trip corpus has no semantic diffs and validates against the schemas.
4. Every formatting operation has a published schema and tests; every lint rule has fixtures.

## 11. Feature coverage matrix

| Aspose.Slides type | PowerSharp equivalent | Requirements | Pri | Notes |
|---|---|---|---|---|
| Backdrop3DScene, IBackdrop3DScene | `Backdrop3D` (anchor, normal, up as typed points and vectors) | FR-FMT-183, SR-FMT-103 | P1 | |
| Background, IBackground, IBackgroundEffectiveData | `SlideBackground`, `BackgroundProperties`, `BackgroundStyleReference`, `EffectiveBackground` | FR-FMT-072..077, SR-FMT-040..042 | P0 | |
| BackgroundType | Presence of `SlideBackground.Properties` or `StyleReference` versus inheritance (`EffectiveBackground.Source`) | FR-FMT-072, FR-FMT-073 | P0 | "Themed" is a style reference; "own" is declared properties |
| BevelPresetType | `BevelPreset` (12 + `Unknown`) | FR-FMT-184, SR-FMT-104 | P0 | |
| Camera, ICamera, ICameraEffectiveData | `Camera3D` with `Rotation3D` | FR-FMT-181, SR-FMT-101 | P0 | Rotation is a typed record instead of a float array |
| CameraPresetType | `PresetCamera` (62 + `Unknown`) | FR-FMT-181, FR-FMT-185 | P0 | Team-authored preset definitions |
| EffectFormat, IEffectFormat, IEffectFormatEffectiveData, IEffectParamSource | `EffectList` / `EffectDag` on `ShapeFormat.Effects`, effective via `EffectiveShapeFormat.Effects` | FR-FMT-120..135, SR-FMT-060..070 | P0 | Enable/disable is setting or clearing a member of the record |
| Effects.AlphaBiLevel, Effects.IAlphaBiLevel, Effects.IAlphaBiLevelEffectiveData | `AlphaBiLevelEffect` | FR-FMT-151, SR-FMT-080 | P0 | |
| Effects.AlphaCeiling, Effects.IAlphaCeiling, Effects.IAlphaCeilingEffectiveData | `AlphaCeilingEffect` | FR-FMT-152, SR-FMT-081 | P0 | |
| Effects.AlphaFloor, Effects.IAlphaFloor, Effects.IAlphaFloorEffectiveData | `AlphaFloorEffect` | FR-FMT-153, SR-FMT-081 | P0 | |
| Effects.AlphaInverse, Effects.IAlphaInverse, Effects.IAlphaInverseEffectiveData | `AlphaInverseEffect` | FR-FMT-154, SR-FMT-082 | P0 | |
| Effects.AlphaModulate, Effects.IAlphaModulate, Effects.IAlphaModulateEffectiveData | `AlphaModulateEffect` with `EffectContainer` | FR-FMT-155, SR-FMT-083 | P2 | |
| Effects.AlphaModulateFixed, Effects.IAlphaModulateFixed, Effects.IAlphaModulateFixedEffectiveData | `AlphaModulateFixedEffect` | FR-FMT-156, SR-FMT-084 | P0 | |
| Effects.AlphaReplace, Effects.IAlphaReplace, Effects.IAlphaReplaceEffectiveData | `AlphaReplaceEffect` | FR-FMT-157, SR-FMT-084 | P0 | |
| Effects.BiLevel, Effects.IBiLevel, Effects.IBiLevelEffectiveData | `BiLevelEffect` | FR-FMT-158, SR-FMT-080 | P0 | |
| Effects.Blur, Effects.IBlur, Effects.IBlurEffectiveData | `Blur` (shape effect) and `BlurImageEffect` (blip effect) | FR-FMT-127, FR-FMT-159, SR-FMT-062, SR-FMT-085 | P0 | |
| Effects.BrightnessContrast, Effects.IBrightnessContrast, Effects.IBrightnessContrastEffectiveData | Brightness/contrast picture correction in `ImageLayerInfo` | FR-FMT-054, FR-FMT-169, FR-FMT-170 | P1 | Office picture correction (`a14`); editing re-bakes the image (Enhancement) |
| Effects.ColorChange, Effects.IColorChange, Effects.IColorChangeEffectiveData | `ColorChangeEffect` | FR-FMT-160, SR-FMT-086 | P0 | Tolerance option added |
| Effects.ColorReplace, Effects.IColorReplace, Effects.IColorReplaceEffectiveData | `ColorReplaceEffect` | FR-FMT-161, SR-FMT-086 | P0 | |
| Effects.Duotone, Effects.IDuotone, Effects.IDuotoneEffectiveData | `DuotoneEffect` | FR-FMT-162, SR-FMT-086 | P0 | |
| Effects.EffectFactory, Effects.IEffectFactory | Record constructors and static helpers (`Effects.Shadow…`, quick presets) | IR-FMT-005, FR-FMT-135 | P0 | No factory types |
| Effects.FillOverlay, Effects.IFillOverlay, Effects.IFillOverlayEffectiveData | `FillOverlay` (shape effect) and `FillOverlayImageEffect` | FR-FMT-128, FR-FMT-163, SR-FMT-063, SR-FMT-087 | P0 | |
| Effects.Glow, Effects.IGlow, Effects.IGlowEffectiveData | `Glow` | FR-FMT-124, SR-FMT-064 | P0 | |
| Effects.GrayScale, Effects.IGrayScale, Effects.IGrayScaleEffectiveData | `GrayscaleEffect` | FR-FMT-164, SR-FMT-081 | P0 | |
| Effects.HSL, Effects.IHSL, Effects.IHSLEffectiveData | `HslEffect` | FR-FMT-165, SR-FMT-088 | P0 | |
| Effects.IEffectEffectiveData | Resolved effect records inside `EffectiveValue<EffectProperties>` | FR-FMT-200, FR-FMT-207 | P0 | Effective values are the same record types with resolved colors |
| Effects.IImageTransformOCollectionEffectiveData, Effects.ImageTransformOCollectionEffectiveData | Effective `Blip.Effects` (`IReadOnlyList<ImageEffect>` with resolved colors) | FR-FMT-052, FR-FMT-168 | P0 | |
| Effects.IImageTransformOperation, Effects.ImageTransformOperation | `ImageEffect` (abstract record) | FR-FMT-150 | P0 | |
| Effects.IImageTransformOperationCollection, Effects.ImageTransformOperationCollection | `Blip.Effects` with `Blip.WithEffects`, `WithEffect`, `WithoutEffect` | FR-FMT-052, FR-FMT-168 | P0 | Immutable list on the blip record |
| Effects.IImageTransformOperationFactory, Effects.ImageTransformOperationFactory | Record constructors of the image effects | IR-FMT-005 | P0 | |
| Effects.IInnerShadow, Effects.IInnerShadowEffectiveData, Effects.InnerShadow | `InnerShadow` | FR-FMT-122, SR-FMT-065 | P0 | |
| Effects.ILuminance, Effects.ILuminanceEffectiveData, Effects.Luminance | `LuminanceEffect` | FR-FMT-166, SR-FMT-088 | P0 | |
| Effects.IOuterShadow, Effects.IOuterShadowEffectiveData, Effects.OuterShadow | `OuterShadow` | FR-FMT-121, SR-FMT-066 | P0 | |
| Effects.IPresetShadow, Effects.IPresetShadowEffectiveData, Effects.PresetShadow | `PresetShadow` | FR-FMT-123, SR-FMT-067 | P0 | |
| Effects.IReflection, Effects.IReflectionEffectiveData, Effects.Reflection | `Reflection` | FR-FMT-126, SR-FMT-068 | P0 | |
| Effects.ISoftEdge, Effects.ISoftEdgeEffectiveData, Effects.SoftEdge | `SoftEdge` | FR-FMT-125, SR-FMT-069 | P0 | |
| Effects.ITint, Effects.ITintEffectiveData, Effects.Tint | `TintEffect` | FR-FMT-167, SR-FMT-088 | P0 | |
| FillBlendMode | `BlendMode` | FR-FMT-128, SR-FMT-063 | P0 | |
| FillFormat, IFillFormat, IFillFormatEffectiveData, IFillParamSource | `Fill` records on `ShapeFormat.Fill`; `EffectiveShapeFormat.Fill` | FR-FMT-001..005, SR-FMT-001..003 | P0 | |
| FillType | The `Fill` record kind (`NoFill`, `SolidFill`, `GradientFill`, `PatternFill`, `PictureFill`, `GroupFill`), `null` for inherit | FR-FMT-001 | P0 | |
| FormatFactory, IFormatFactory | Out of scope here: text-format records are created with constructors in [11](11-text-model.md) | IR-FMT-005 | P0 | No factory types in PowerSharp |
| GradientDirection | `GradientFocus.Center` and `GradientFocus.FromCorner` | FR-FMT-024 | P1 | |
| GradientFormat, IGradientFormat, IGradientFormatEffectiveData | `GradientFill` with `LinearShading` or `PathShading` | FR-FMT-020..028, SR-FMT-010..015 | P0 | |
| GradientShape | `LinearShading`, `PathShading` (`Circle`, `Rectangle`, `Shape`) | FR-FMT-022, FR-FMT-023 | P0 | |
| GradientStop, IGradientStop, GradientStopEffectiveData, IGradientStopEffectiveData | `GradientStop` record struct | FR-FMT-021, SR-FMT-011 | P0 | |
| GradientStopCollection, IGradientStopCollection, GradientStopCollectionEffectiveData, IGradientStopCollectionEffectiveData | `GradientFill.Stops` (`IReadOnlyList<GradientStop>`) with `With…` helpers | FR-FMT-021 | P0 | |
| GradientStyle | Out of scope: PowerSharp always renders gradients the PowerPoint way (section 6.4) | FR-FMT-026, RR-FMT-003 | P3 | No alternative gradient interpretation is offered |
| ILightRig, ILightRigEffectiveData, LightRig | `LightRig3D` | FR-FMT-182, SR-FMT-102 | P0 | |
| LightRigPresetType | `LightRigType` (27 + `Unknown`) | FR-FMT-182, FR-FMT-186 | P0 | |
| LightingDirection | `LightRigDirection` (8) | FR-FMT-182 | P0 | |
| ILineFillFormat, ILineFillFormatEffectiveData, LineFillFormat | `LineProperties.Fill` (no fill, solid, gradient, pattern) | FR-FMT-092, SR-FMT-051 | P0 | |
| ILineFormat, ILineFormatEffectiveData, LineFormat, ILineParamSource | `LineProperties` on `ShapeFormat.Line`; `EffectiveLine` | FR-FMT-090..102, SR-FMT-050..056 | P0 | Semantic comparison via `IsEquivalentTo` |
| IPatternFormat, IPatternFormatEffectiveData, PatternFormat | `PatternFill`; tiles via `PatternMasks` and `PatternTiles.Render` | FR-FMT-040..044, SR-FMT-020..021 | P0 | |
| PatternStyle | `PresetPattern` (54 + `Unknown`) | FR-FMT-040, FR-FMT-041 | P0 | Team-authored hatch masks |
| IPictureFillFormat, IPictureFillFormatEffectiveData, PictureFillFormat | `PictureFill`, `Blip`, `StretchMode`, `TileMode`; cropping helpers | FR-FMT-050..060, SR-FMT-030..038 | P0 | Compression in [14](14-pictures-imaging.md) and [34](34-convenience-apis.md) |
| PictureFillMode | `StretchMode`, `TileMode` | FR-FMT-050 | P0 | |
| IShapeBevel, IShapeBevelEffectiveData, ShapeBevel | `Bevel3D` | FR-FMT-184, SR-FMT-104 | P0 | |
| ISketchFormat, ISketchFormatEffectiveData, SketchFormat | `LineSketch` | FR-FMT-097, SR-FMT-055, RR-FMT-025 | P1 | |
| LineSketchType | `LineSketchType` | FR-FMT-097 | P1 | |
| IThreeDFormat, IThreeDFormatEffectiveData, ThreeDFormat, IThreeDParamSource | `Shape3D` and `Scene3D` on `ShapeFormat`; effective via `EffectiveShapeFormat` | FR-FMT-180..189, SR-FMT-100..105 | P0 | |
| LineAlignment | `PenAlignment` | FR-FMT-101, SR-FMT-050 | P0 | |
| LineArrowheadLength, LineArrowheadStyle, LineArrowheadWidth | `LineEnd` (`LineEndType`, `LineEndSize` width and length) | FR-FMT-096, SR-FMT-054, RR-FMT-024 | P0 | |
| LineCapStyle | `LineCap` | FR-FMT-090, SR-FMT-050 | P0 | |
| LineDashStyle | `PresetDash` (`PresetLineDash`) and `CustomDash` | FR-FMT-093, FR-FMT-094, SR-FMT-052 | P0 | |
| LineJoinStyle | `LineJoin` (`RoundJoin`, `BevelJoin`, `MiterJoin`) | FR-FMT-095, SR-FMT-053 | P0 | |
| LineStyle | `CompoundLine` | FR-FMT-090, RR-FMT-021 | P0 | |
| MaterialPresetType | `PresetMaterial` (15 + `Unknown`) | FR-FMT-184, FR-FMT-186 | P0 | |
| PresetShadowType | `PresetShadowKind` (20 + `Unknown`) | FR-FMT-123, SR-FMT-067 | P0 | |
| RectangleAlignment | `RectAlignment` | SR-FMT-036, SR-FMT-066 | P0 | |
| TileFlip | `TileFlip` | SR-FMT-010, SR-FMT-036 | P0 | |

## 12. AI surface

### 12.1 `DeckView` fields

| Detail level | Fields contributed by this chapter |
|---|---|
| `Outline`, `Content`, `Layout` | None |
| `Style` | Per shape: `fill` {type, color {theme, spec, hex, alpha, nearest, explain}, gradient {kind, angle, stops [{position, color}]}, pattern {preset, foreground, background}, picture {image (`image:` ref), mode, crop}}; `line` {visible (only when false), type, width (pt), color, dash, cap, compound, head, tail, sketch; values that are the usual ones (solid dash, flat cap, single compound, no ends) are left out}; `effects` [{type and key parameters}]; `threeD` summary {camera, bevelTop, extrusion (pt), material}. Per slide: `background` {source (own, layout, master, style), fill summary} |
| `Full` | `formatSources` (source level of each property, left out when only the shape style gives values), `effectDag` flag, `hiddenFormatting` kinds, `imageLayer` (correction and artistic effect names), `svgImage` flag, image-effect list |

Colors always appear as the theme slot name (when any) plus the resolved hex value and alpha, as [38](38-ai-agent-interface.md) §5.1 requires for `Style`.

### 12.2 Element addressing

This chapter adds no ref steps. Backgrounds are addressed by their slide-like scope (`slide:257`, `layout:2147483649`, `master:2147483648`).

### 12.3 Shared JSON value types

These types are used by every operation that takes colors, fills, lines or effects, including text and table operations of [11](11-text-model.md) and [13](13-tables.md).

| Type | Forms |
|---|---|
| `ColorValue` | A string in the `color` literal grammar of [04](04-core-primitives.md) §6.13 (FR-CORE-325: `#RRGGBB`, `#RRGGBBAA` and the other CSS hex forms, `rgb()`, `hsl()`, theme slot names such as `accent1`–`accent6`, `dk1`, `lt1`, `tx1`, `bg1`, `hlink`, `folHlink` and their aliases, `ST_PresetColorVal` names, `sys:` names and transform calls), which this chapter does not extend; or an object {`theme`: slot, `lumMod`, `lumOff`, `tint`, `shade`, `satMod`, `alpha`} \| {`rgb`, `alpha`} \| {`system`: name} \| {`hsl`: [h, s, l], `alpha`} with fractions in 0–1 |
| `FillSpec` | `"none"`, `"inherit"`, `"group"`, `"background"` (sets `useBgFill`), a `ColorValue` (solid), or {`type`: `solid`, `color`} \| {`type`: `gradient`, `kind`: `linear` \| `radial` \| `rectangle` \| `path`, `angle`, `scaled`, `stops` [{`position` 0–1, `color`}], `focus`: `center` \| `topLeft` \| `topRight` \| `bottomLeft` \| `bottomRight` \| {l, t, r, b}, `rotateWithShape`, `tileRect`, `flip`} \| {`type`: `pattern`, `preset`, `foreground`, `background`} \| {`type`: `picture`, `image` (`image:` ref, data URI or caller-resolved path, as `addPicture`), `mode`: `stretch` \| `tile` \| `cover` \| `contain`, `crop` {l, t, r, b}, `focus` {x, y}, `tile` {offsetX, offsetY, scaleX, scaleY, flip, alignment}, `transparency` 0–1, `rotateWithShape`} |
| `LineSpec` | `"none"`, `"inherit"`, or an object with any of `width` (Length, 0–1,584 pt), `color`, `fill` (solid, gradient or pattern `FillSpec`), `dash` (preset token or array of dash/space multiples), `cap` (`flat`, `round`, `square`), `join` (`round`, `bevel`, `miter`), `miterLimit` (≥ 1), `compound` (`single`, `double`, `thickThin`, `thinThick`, `triple`), `alignment` (`center`, `inset`), `head`/`tail` {`type`, `width`, `length`}, `sketch` (`none`, `curved`, `freehand`, `scribble`); members not given keep their declared values |
| `EffectsSpec` | `"none"`, `"inherit"`, or an object with any of `outerShadow`, `innerShadow`, `presetShadow`, `glow`, `softEdge`, `reflection`, `blur`, `fillOverlay` — each an object of the record's parameters (lengths as Length, angles in degrees, ratios in 0–1), a quick-preset name, or `null` to remove it |
| `ImageEffectSpec` | {`type`: `alphaBiLevel` \| `alphaCeiling` \| `alphaFloor` \| `alphaInverse` \| `alphaModulateFixed` \| `alphaReplace` \| `biLevel` \| `blur` \| `colorChange` \| `colorReplace` \| `duotone` \| `fillOverlay` \| `grayscale` \| `hsl` \| `luminance` \| `tint`, plus that effect's parameters} |

### 12.4 Operations

| Operation | Parameters | Validation and errors |
|---|---|---|
| `setFill` | `targets` (auto shapes, connectors, pictures, groups); `fill`: `FillSpec` | `PSA1001`, `PSA1002`, `PSA1003`, `PSA1004`, `PSA1008` kind without fill, `PSA1013` group fill outside a group |
| `setLine` | `targets` (shapes, pictures); `line`: `LineSpec` | `PSA1001`, `PSA1005`, `PSA1006`, `PSA1008` (groups and graphic frames have no line) |
| `setEffects` | `targets` (shapes, pictures, groups); `effects`: `EffectsSpec`; `merge` (default true: unlisted effects keep their declared values) | `PSA1001`, `PSA1007`, `PSA1008`, `PSA1009` when the target has an effect DAG and `merge` is true |
| `set3D` | `targets`; `scene` {`camera` {`preset`, `fieldOfView`, `zoom`, `rotation` {lat, lon, rev}}, `lightRig` {`rig`, `direction`, `rotation`}} or null; `shape` {`z`, `extrusionHeight`, `extrusionColor`, `contourWidth`, `contourColor`, `material`, `bevelTop`, `bevelBottom` {`preset`, `width`, `height`} or null} or null; `preset` (quick 3D preset name; one with only a scene keeps the shape 3D) | `PSA1010` unknown preset; `PSA1007`; `PSA1008`, also for a preset with shape 3D on a group |
| `setBackground` | `target` (slide, layout, master, notes slide, notes master or handout master ref); `fill`: `FillSpec` or `"inherit"`; `themeStyle` {`index` ≥ 1, `color`}; `effects`; `shadeToTitle` | `PSA1011` wrong target kind; `PSA1012` style index out of range; fill errors |
| `setImageEffects` | `targets` (pictures or shapes with picture fills); `effects`: list of `ImageEffectSpec` or `"none"`; `preset` (recolor preset name); `append` (default false) | `PSA1014` unknown effect or parameter; `PSA1009` when artistic effects or corrections would need editing |
| `copyFormat` (Enhancement) | `source`; `targets`; `parts` (subset of `fill`, `line`, `effects`, `threeD`, `style`; default all). With a text range as `source` the targets are text ranges and `includeParagraph` applies instead of `parts` ([11] section 12.2) | `PSA1015` incompatible kinds; `PSA1008` |

### 12.5 Operation error codes

| Code | Meaning | Hint pattern |
|---|---|---|
| PSA1001 | Invalid color value | Color objects only: names the one base member and the adjustments it takes; color strings use PSA0401–PSA0410 (FR-FMT-401) |
| PSA1002 | Invalid gradient (fewer than two stops, more than 1,024, or a position outside 0–1) | States the valid ranges |
| PSA1003 | Unknown pattern preset | Lists the nearest pattern names |
| PSA1004 | Picture-fill image not found or not decodable | Names the source and the supported formats |
| PSA1005 | Line width out of range | Gives 0–1,584 pt |
| PSA1006 | Unknown dash preset or invalid custom dash | Lists presets; custom values must be positive |
| PSA1007 | Effect or 3D parameter out of range | Gives the range of the parameter |
| PSA1008 | Target kind does not support this formatting | Names the kind and the operation that applies |
| PSA1009 | Preserved-only content cannot be edited this way | Suggests replacing it (`merge: false`) or removing it |
| PSA1010 | Unknown 3D preset (camera, light rig, material, bevel) | Lists the nearest names |
| PSA1011 | Background target must be a slide, layout, master, notes slide, notes master or handout master | |
| PSA1012 | Theme style index out of range | Gives the theme's style count |
| PSA1013 | Group fill used on a shape outside a group | |
| PSA1014 | Unknown image effect or parameter | Lists effect types and parameters |
| PSA1015 | `copyFormat` parts incompatible with the target kind | Lists applicable parts |

### 12.6 Lint rules

| Rule | Severity | Package | Checks | Suggested fix |
|---|---|---|---|---|
| PSL1001 | info | core | Gradient whose stops all resolve to the same color | `setFill` solid with that color |
| PSL1002 | warning | core | Invisible shape: no fill, no visible line, no text, no effects (not a placeholder, picture or graphic frame) | `deleteElement`, or `setLine` |
| PSL1003 | info | core | Fill alpha below 5% on a shape without line and text | `setFill` `"none"` |
| PSL1004 | info | core | Line thinner than 0.25 pt that is not a hairline (width > 0) | `setLine` width 0.75 pt |
| PSL1005 | warning | core | Stretched picture fill of an auto shape whose aspect ratio deviates more than 2% from the image | `setFill` picture `mode: "cover"` |
| PSL1006 | info | core | Blur, glow or soft-edge radius above 25% of the shape's short side | `setEffects` with a smaller radius |
| PSL1007 | info | core | Formatting that renders approximately (3D, effect DAG, sketched lines) | `set3D` null, `setEffects`, or `setLine` sketch `none` |
| PSL1008 | warning | core | Linked picture fill or background that cannot be resolved | No mechanical fix (embed an image) |
| PSL1009 | info | core | Picture fill or background image below 150 DPI at its displayed size | Replace the image (no mechanical fix) |
| PSL1010 | info | core | More than three effects on one shape | `setEffects` removing the extra effects |

Thresholds are configurable through `LintOptions`. Text contrast (PSL3823) and off-theme colors (PSL3829) are generic rules of [38](38-ai-agent-interface.md).

### 12.7 Requirements

| ID | Requirement | Pri | MS | Verify |
|---|---|---|---|---|
| FR-FMT-400 | Every operation of section 12.4 MUST have a JSON schema, a validator and an applier in the shared engine (FR-AIX-030), used by the typed APIs as well (FR-ARC-090). | P0 | M1 | U |
| FR-FMT-401 | `ColorValue` MUST parse its string forms with the shared `color` literal parser of [04](04-core-primitives.md) (FR-CORE-321, FR-CORE-325, errors PSA0401–PSA0410) and accept the object forms of section 12.3, rejecting other objects with `PSA1001`. | P0 | M1 | U |
| FR-FMT-402 | `FillSpec` MUST accept every form of section 12.3 and map each to the fill records. | P0 | M1 | U |
| FR-FMT-403 | `LineSpec` MUST change only the members it names and keep other declared line values. | P0 | M1 | U |
| FR-FMT-404 | `EffectsSpec` MUST support merge and replace semantics and `null` removal per effect. | P0 | M1 | U |
| FR-FMT-405 | Operation errors MUST use the codes of section 12.5 with expected, found and hint fields. | P0 | M1 | U |
| FR-FMT-410 | `setFill` MUST apply fills to the listed target kinds. | P0 | M1 | U |
| FR-FMT-411 | `setLine` MUST apply line changes to the listed target kinds. | P0 | M1 | U |
| FR-FMT-412 | `setEffects` MUST apply effect changes to the listed target kinds. | P0 | M1 | U |
| FR-FMT-413 | `set3D` MUST set or clear scene and shape 3D. | P1 | M1 | U |
| FR-FMT-414 | `setBackground` MUST set or clear backgrounds of every slide-like scope. | P0 | M1 | U |
| FR-FMT-415 | `setImageEffects` MUST replace or append image-effect chains and apply recolor presets. | P1 | M2 | U |
| FR-FMT-416 | Enhancement: `copyFormat` MUST copy the selected declared parts like a format painter. | P1 | M1 | U |
| FR-FMT-417 | Enhancement: quick presets (FR-FMT-135, FR-FMT-171, FR-FMT-189) MUST be usable by name in `setEffects`, `setImageEffects` and `set3D`, and MUST be listed with the published schemas. | P1 | M2 | C |
| FR-FMT-420 | `Describe` MUST add the `Style` fields of section 12.1. | P0 | M1 | U |
| FR-FMT-421 | `Describe` MUST add the `Full` fields of section 12.1. | P1 | M1 | U |
| FR-FMT-422 | Every color in `DeckView` MUST appear as slot name (when any), hex value and alpha. | P0 | M1 | U |
| FR-FMT-430 | The lint rules of section 12.6 MUST run in the core package with configurable thresholds and the listed suggested operations. | P1 | M2 | U |
| FR-FMT-431 | Enhancement: when the generic contrast rule PSL3823 fires for text on a filled shape, the formatting engine MUST propose a `setFill` with the nearest theme color variant that reaches the WCAG 2.2 AA ratio, so agents can fix contrast in one step. | P2 | M2 | U |

## 13. Open questions

1. Default line width when `w` is absent at every level (FR-FMT-098, SR-FMT-112). Proposed: 9,525 EMU. Decides: E10 by measuring PowerPoint output and checking [MS-OI29500].
2. Defaults of `rotWithShape` (true) and `scaled` (false) when absent (FR-FMT-025, FR-FMT-026). Proposed: as written. Decides: E10 by test.
3. Whether shape flips mirror fills when `rotWithShape` is false (section 6.3). Proposed: yes. Decides: E10 by reference renders.
4. Pattern cell size and alignment (page-aligned 0.75 pt cells) and default pattern colors (black on white) (section 6.8, FR-FMT-042). Proposed: as written. Decides: E10.
5. Arrowhead size factors and base width (section 6.11). Proposed: 2, 3 and 5 times max(width, 1 pt). Decides: E10 calibration.
6. Compound-line band ratios (section 6.10). Proposed: as tabulated. Decides: E10 calibration.
7. Effect composition order refinements (section 6.12). Proposed: as written; E10 updates [03](03-display-list.md) §4.5 with the measured order. Decides: E10 (lead approves the chapter 03 edit).
8. Settled by measurement for grayscale, bi-level, duotone, `hsl`, `lum` and `tint` (section 6.14, T14.15.04). Open: PowerPoint 2019 draws nothing for a blurred blip (the renderer draws the Gaussian of the formula), the blur of an effect list measures σ = rad/3 on a picture, and a translucent paint in an `over` overlay is irregular. Decides: E10.
9. Whether PowerPoint renders background effects and `shadeToTitle` (section 6.16). Proposed: preserved, not rendered. Decides: E10 by test.
10. Inheritance of `p:style` through the placeholder chain (FR-FMT-210). Proposed: nearest declared style. Decides: E10 with E07.
11. Rendering of a `blipFill` without a fill mode (SR-FMT-037). Resolved by T24.05.03: PowerPoint 16.0 draws tiles of the natural size, for shapes and pictures.
12. Default tolerance of `clrChange` (FR-FMT-160). Decided by E10: 0 on top of the 1 level that PowerPoint has (P4), with an option; the "set transparent color" helper defaults to 2 per channel.
13. [03](03-display-list.md) §4.3 mentions 56 pattern presets; ECMA-376 defines 54 (`ST_PresetPatternVal`). Proposed: correct chapter 03 to 54. Decides: lead. Tracked as D-115.
14. Gradient and pattern models, found by T10.01.02 and T10.01.03. RectCorner is used by the §3.3 sketch but never declared; it is TopLeft, TopRight, BottomLeft, BottomRight. GradientFocus is a static class and cannot be the PathGradient parameter type, so the helper takes the (Focus, Tile) pair the presets return. The corner preset values are from recollection of producer output, not checked against a file. PatternFill.Pattern hides Fill.Pattern, so it is declared new. The token table is named PresetPatternTokens. The helpers require two or more stops per FR-FMT-028, while the record accepts any count as declared.
15. Picture fill, found by T10.01.04. ImageReference lives in PowerSharp.Pictures, as docs/api/namespaces.md and T14.01.02 fix, and carries optional content type and part name hints beyond spec 14's sketch; Resolve and TryResolve come with T14.01.02. Blip effects are empty until T10.03.04 adds the effect records, and ImageLayerInfo is a stub for T10.03.06. Fill.Picture and WithCrop are also listed by T10.06.03 and T10.06.04; PictureFill is partial so those add the rest. IR-FMT-004 asks for an Unknown member on every simple-type enum, but BlipCompression, TileFlip and RectAlignment follow the sketch without one; T10.01.05 must decide how to keep an unknown cstate.
16. Fill reader, found by T10.01.05. Fills are immutable records, not model nodes, so leftovers are returned beside the fill for the writer rather than recorded as preserved content. Unknown flip, alignment, path and cstate tokens read as the default with PS1002 and keep the token, which answers question 15 for cstate. An empty solidFill reads as no fill and a stop without colour is dropped, both with PS0410. Image effects on a:blip are kept raw until the effect records of T10.03.04 and T10.03.05 exist. Ignorable-namespace content inside fills is anchored to the owning node. Nothing yet creates the blip host that maps parts to image handles (T14.01.05).
17. Formatting owners, found by T10.01.07. ShapeFormat has only Fill and Hidden and GroupFormat only Fill; Line, Effects, Scene3D, Shape3D, UpdateLine, GetEffective, CopyTo and Materialize come with S10.02 and later, and Restore with T10.13.04. Format is created lazily but never null. Spec 21 §5.6 gives no extension URIs for hiddenScene3d and hiddenSp3d, so hidden formatting is recognised by element name and namespace. PictureFrame does not exist yet; E14 should attach a ShapeFormat the same way. Shape cloning (S09.08) must copy Format and its preserved content.
18. Fill writer, found by T10.01.06. A dangling relationship id is kept only when the written part still has that relationship or is empty, since a verbatim id could be taken by a new relationship. The spec does not give a14:imgLayer's relationship type; HD Photo is used for image/vnd.ms-photo, the image type otherwise. Relationship ids inside preserved unknown extensions or kept children are not remapped on clone or import, so SR-FMT-038 holds only for mapped members. lin@ang is always written for fills that were not read. Image effects are written from the raw read children until T10.03.04 and T10.03.05, and image deduplication relies on ImageReference equality until T14.01.05.
19. Slide backgrounds, found by T10.01.08. Spec 07 declares a settable Background? on SlideBase while spec 10 names an owned SlideBackground; Background is a read-only, lazily created SlideBackground. BackgroundProperties lacks Effects until EffectProperties exists (T10.03.01), so effect XML is kept internally. A p:bg with neither bgPr nor bgRef writes nothing, losing a lone bwMode. A p:bg inside mc:AlternateContent is mapped but not bound to its block, so it may be written twice. The model refers to the PPTX FillReadDetails, a layering smell.
20. Line properties, found by T10.02.01. Dash and Sketch are left out until T10.02.02 and T10.02.05 define their types, so those tasks must extend the constructor, Deconstruct and With. Spec 10 does not say what a reader does with an unknown cap, cmpd, algn or line-end token; the default proposed is to drop it with PS1002. The resolved miter limit of 8 is left to T10.02.06, and an a:headEnd without type should read as None.
21. Scene 3D records, found by T10.04.01. LightRigDirection gains Unknown and a raw token, which the spec's eight members omit, so damaged input round-trips. The records carry optional raw-token parameters the spec's signatures lack. Point3D and Vector3D are used but undefined in spec 10; they are Length-based here, while spec 15's Model3DView seems to use them in double model units, so the spec should say whether the types are shared. The records do not range-check field of view, zoom or rotation; the reader clamps with PS1007. The scene and backdrop a:extLst of SR-FMT-100 and SR-FMT-103 has no field yet.
22. Shape effects, found by T10.03.01. BlendMode has no Unknown member or token rule in the spec, so a reader meeting an unknown blend token must drop or report the overlay. The spec makes shadow and glow colours non-null where the schema's colour child is optional, so T10.03.02 must decide what an absent colour reads as. BackgroundProperties can take Effects once the effect list reader and writer exist, still writing an empty a:effectLst when none.
23. Image effects, found by T10.03.04. alphaMod needs EffectContainer, which spec 10 places in T10.03.03 after this task, and fillOverlay needs BlendMode from T10.03.01, yet T10.03.04 depends only on T10.01.04; a minimal container skeleton was added here. PowerSharp.Formatting.BlendMode has five modes and should map onto the sixteen of PowerSharp.Graphics.Layers.BlendMode for rendering. The spec names WithoutEffect without semantics; it removes the first equal effect. BlipReader still keeps effect children as XML until the mapping task parses them and applies MaxImageEffectsPerBlip with PS1011.
24. Shape 3D records, found by T10.04.02. The §3.3 code block omits the RawMaterialToken and RawPresetToken members that keep unknown tokens for writing back, as Camera3D and LightRig3D do, and names no material or bevel token tables. A null top or bottom bevel means no bevel on that side, which the block does not say.
25. Dashes, found by T10.02.02. Section 6.10 does not say whether the dash arrays apply the 0.75 pt hairline rule or cap compensation; both are left to the stroke code under RR-FMT-020. CustomDash keeps more than 256 stops, since §8 only stops rendering them.
26. Line defaults, found by T10.02.06. The 9,525 EMU width is still unconfirmed against PowerPoint output (open question 1), and a null fill is read as invisible from §6.1's built-in default of no line.
27. Blip effects, found by T10.03.05. MaxImageEffectsPerBlip (64) is an internal constant because ResourceLimits and the chapter 05 limit table lack it. An a:cont type outside the schema reads as Sibling and an unknown fillOverlay blend as Over, each with PS1002 and its raw text kept. Attributes written at their default value are not reproduced byte for byte, and effects after a:extLst are written before it.
28. Effect lists, found by T10.03.02. A shadow or glow without a colour reads as black without a diagnostic, since the chapter gives no implied colour. BlendMode has no Unknown member, so an unknown blend reads as Over with its token kept. A repeated effect keeps the first mapped and the second preserved after it; prstShdw without prst writes nothing; a fillOverlay without a fill writes noFill. Out-of-range values clamp with PS0411 at read, leaving PS1007 to rendering. Blip and effect-list mapping have separate blend-token tables.
29. Lines, found by T10.02.03. Section 6.10 makes a zero-length round dash a dot, but FR-FMT-094 and CustomDash need lengths above zero, so a zero or missing dash or space reads as 1 unit with PS1007 and its original kept; a decision is needed. An empty custDash reads as solid with a flag, prstDash without val reads as solid, and a:blipFill or a:grpFill in a line reports PS0410 for want of a code (FR-FMT-092).
30. Line comparison, found by T10.02.07. FR-FMT-102 names a context without a type; IColorContext is used, since only colours need one, and the method is an extension in LineEquivalence rather than a member of LineProperties.
31. 3D mapping, found by T10.04.03. The chapter gives no values for a missing camera, light rig or backdrop member; an orthographic front camera, a threePt rig from the top and a backdrop at the origin facing +z are implied. Shape, group, body and theme-style containers have no 3D slots yet, so they still keep the elements as XML; body text waits for T11.28.04.
32. Image layers, found by T10.03.06. The chapter shows ArtisticEffect(kind, parameters) and no members for the correction records; the code has Kind, Transparency and Level, and BackgroundRemoval for the mark record. The schema defaults for trans and sat carry no unit and are read as percent, to be confirmed against Office output. The fixtures are written by hand from [MS-ODRAWXML], since no Microsoft 365 file was available. Foreign content inside imgProps is dropped when a layer is edited.
33. Line writer, found by T10.02.04. The chapter does not say what happens to a kept repeat once the element it follows is removed; it is dropped, except picture and group fills. prstDash@val and the end type are left out at their defaults only for lines that were read; new lines always write them, as Office does. A stale unknown end size returns when the whole end is replaced by one without a size. Kept elements repeat the xmlns declaration of the a prefix.
34. Sketched lines, found by T10.02.05. The fixtures are written by hand from [MS-ODRAWXML] §2.38, so nothing is confirmed against an Office file: not the extension uri {C807C97D-BFC1-408E-A445-0C87EB9F89A2}, which the specification does not list, nor whether Office writes the sd attribute, the ask:seed element or both. sd is read first and always written. A new sketch is written without a geometry child. FR-SCN-107 and spec 24 §6.5.6 seed the noise by the shape ID but RR-FMT-025 by sd; that is undecided.
35. Effect DAGs, found by T10.03.03. The chapter sketches a positional record but also requires a read-only DAG, so EffectDag has no public constructor; it does not name the DagEffect records. MaxEffectDagDepth is not in ResourceLimits and no element limit is given; 32 and 10,000 are constants. Missing values report PS0410 and unknown type or blend tokens PS1002, read as sib and over. PSA1009 is raised nowhere, since no operation edits effects. A DAG in run properties stays XML until T11.28.01, and preserved DAG text is not converted for Strict output.
36. Preset shadows, found by T10.03.07. The renders cannot settle the alignment of shadows that are not scaled, nor the horizontal half of the alignment at full width; the schema default is kept. Text-only shapes, pictures and groups were not measured. The skew is confirmed to 0.002°. The display list must accept two outer shadows on one shape.
37. Camera presets, found by T10.04.04. Rotations and fields of view were read from the object model of PowerPoint and confirmed by renders to 0.14° and 0.7°. The eye distance (16 cm) and the legacy eye margin (1,250,000 EMU) are round values inside the measurement error, not proven ones. The isometric presets are orthographic cameras with a rotation, legacyObliqueFront shows no depth shift, and an unknown preset resolves to orthographicFront.
38. Light rigs and materials, found by T10.04.05. Measured behaviour the chapter does not describe: dir turns the rig in steps of 45°, a:rot replaces dir, lights are fixed to the scene and not to the camera, some lights have negative intensity or make highlights only, and materials have emission, whitening, tinted highlights and opacity. Estimates: the highlights of flat, the split between the two front lights of legacyFlat1, legacyNormal1 and legacyHarsh1, and legacyWireframe, for which PowerPoint draws no faces. Unknown resolves to threePt and warmMatte.
39. Effect round trips, found by T10.03.08. A second a14:imgLayer in one a14:imgProps keeps its r:embed as read, because only the first layer is remapped; when the saved part gives that relationship another ID, the second layer points at nothing. This is a case of question 18. Hidden effects, Strict packages and effects in theme styles, runs, tables and backgrounds have no fixtures yet.
40. Formatting of shapes, found by T10.26.02. The chapter does not say how long unmodelled details of a file stay after an edit: those of a fill stay while the kind of fill is the same, those of line, scene and 3D until the member is cleared, and those of effects while the value is an effect list. Alternate content inside a fill, line or effect is read as its selected branch, and the block is not kept yet. The canonical writer of T21.23.01 must include the formatting. Cross-deck import must map image handles in fills and effects.
41. Values of operations, found by T10.16.01. Fractions of color adjustments are 0 to 1 by the text, but lumMod and satMod exceed 1 in real decks: they take 0 to 1000, lumOff takes -1 to 1, the others 0 to 1. Function forms such as rgb() and lighter() are rejected with PSA0404 until T04.10.02 brings the full literal grammar; ColorLiteral is the one place to change. The definitions are named lengthValue, pointValue, boundsValue and colorValue, because T04.10.05 will define length and color for the primitive types.
42. Answered for style references (T08.12.02, PowerPoint 16.0 build 20625): an index past the end of a fill, line, effect or background list takes its last entry, as FR-THM-143 says. `phClr` is not replaced inside effect graphs, and a group that declares no fill is skipped when a group fill is resolved.

