# Fill, line, effects and 3D

The formatting of an auto shape, text box, connector or picture is `Format` (a `ShapeFormat`): `Fill`, `Line`, `Effects`, `Scene3D` and `Shape3D`. A group has a `GroupFormat`. A member that is `null` declares nothing, and the value comes from further down the chain (see [Inheritance](#inheritance)). The types are in `PowerSharp.Formatting`, colors in `PowerSharp.Primitives.Colors`. The code on this page runs in a test; `shape` and `other` are auto shapes on a slide of `presentation`.

## Fills

```csharp
// Solid, with a theme color or an RGB color.
shape.Format.Fill = Fill.Solid(ColorSpec.FromScheme(SchemeColor.Accent1));

// Gradient: an angle and two or more stops.
shape.Format.Fill = Fill.LinearGradient(
    Angle.FromDegrees(90),
    new GradientStop(Ratio.Zero, ColorSpec.FromScheme(SchemeColor.Accent1)),
    new GradientStop(Ratio.One, ColorSpec.FromScheme(SchemeColor.Light1)));

// Pattern: a preset, a foreground and a background.
shape.Format.Fill = Fill.Pattern(PresetPattern.DiagonalCross, ColorSpec.FromScheme(SchemeColor.Accent2), ColorSpec.FromScheme(SchemeColor.Light1));

// Picture: an image of the presentation.
PresentationImage image = presentation.Images.Add(TestPng.Write(new RgbaImage(8, 8)));
shape.Format.Fill = Fill.Picture(image.Reference);

// No fill, and no declared fill.
shape.Format.Fill = Fill.None;
shape.Format.Fill = null;
```

`Fill.None` is a declared absence of a fill. `Fill.Group` takes the fill of the group that holds the shape. `Fill.PathGradient` makes radial, rectangular and path gradients.

## Lines

```csharp
shape.Format.Line = LineProperties.Solid(ColorSpec.FromScheme(SchemeColor.Accent2), Length.FromPoints(2)) with
{
    Dash = LineDash.Preset(PresetLineDash.Dash),
    Head = new LineEnd(LineEndType.Triangle),
    Tail = new LineEnd(LineEndType.Arrow, LineEndSize.Large, LineEndSize.Large),
};

// Change single members and keep the rest.
shape.Format.UpdateLine(line => line with { Width = Length.FromPoints(4) });
```

A line whose `Fill` is `Fill.None` is not drawn. A member of a line that is `null` is inherited, so a line can declare only its width.

## Effects

```csharp
var shadow = new OuterShadow(ColorSpec.FromScheme(SchemeColor.Dark1), Length.FromPoints(4), Length.FromPoints(3), Angle.FromDegrees(45), Ratio.One, Ratio.One, default, default, RectAlignment.BottomLeft, true);
shape.Format.Effects = new EffectList(OuterShadow: shadow, Glow: new Glow(ColorSpec.FromScheme(SchemeColor.Accent1), Length.FromPoints(5)));

// An empty list switches inherited effects off; null declares nothing.
shape.Format.Effects = EffectList.Empty;
```

The effects are `OuterShadow`, `InnerShadow`, `PresetShadow`, `Glow`, `SoftEdge`, `Reflection`, `Blur` and `FillOverlay`. An effect graph (`EffectDag`) that comes from a file can be replaced or removed, not edited.

## 3D

`Scene3D` is the camera and the light; `Shape3D` is the bevels, the extrusion, the contour and the material.

```csharp
shape.Format.Scene3D = new Scene3D(
    new Camera3D(PresetCamera.PerspectiveFront, null, null, null),
    new LightRig3D(LightRigType.ThreePoint, LightRigDirection.Top, null),
    null);
var bevel = new Bevel3D(Length.FromPoints(6), Length.FromPoints(6), BevelPreset.Circle);
shape.Format.Shape3D = new Shape3D(null, Length.FromPoints(10), null, PresetMaterial.Plastic, bevel, null, null, null);
```

PowerSharp draws 3D approximately; the lint rule `PSL1007` reports it.

## Backgrounds

A slide, a layout and a master have a `Background`.

```csharp
slide.Background.SetFill(Fill.Solid(ColorSpec.FromScheme(SchemeColor.Light2)));

// Or a background style of the theme, by its index.
slide.Background.SetThemeStyle(2);
EffectiveBackground background = slide.Background.GetEffective();

// Declare nothing again: the background of the layout or the master shows.
slide.Background.Clear();
```

## Inheritance

`GetEffectiveFormat` gives what is drawn, with the level that supplied each value. The levels are, from the strongest:

1. `Declared`: the shape.
2. `LayoutPlaceholder`: the matching placeholder of the layout.
3. `MasterPlaceholder`: the matching placeholder of the master.
4. `StyleReference`: the style of the shape (`p:style`), which points into the theme.
5. `BuiltInDefault`: no level declares it.

`Group` and `Background` are reported when a group fill or the page background supplies the value. A shape in a group inherits nothing else from the group. A fill, the effects, the scene and the shape 3D each come whole from one level; a line is resolved member by member.

```csharp
shape.Format.Fill = null;
EffectiveShapeFormat effective = shape.GetEffectiveFormat();
Fill fill = effective.Fill.Value;
var from = effective.Fill.Source.ToFormatSourceLevel();

// The value of every level, for each property.
IReadOnlyList<EffectiveExplanation> explained = shape.GetEffectiveFormatExplained();

// Copy formatting to another shape, all of it or some parts.
shape.Format.CopyTo(other.Format, FormatParts.Fill | FormatParts.Line);

// Declare on the shape what it inherits.
shape.Format.Materialize();
```

## Agents

Agents change the same things with [formatting operations](../agents/operations/formatting.md).

## Sample

[samples/Formatting/StylingSample](../../samples/Formatting/StylingSample/Program.cs) styles shapes with a gradient, a pattern, a picture, an arrow and shadows on a slide with a background, and writes the slide as PPTX and PNG.
