# Themes and formatting

A format that a shape does not set comes from its style, its placeholder, its layout, its master and the theme. `GetEffectiveFormat` gives the result. Colors of the theme (`SchemeColor`) follow the theme when it changes.

<!-- snippet-context
using PowerSharp;
using PowerSharp.Formatting;
using PowerSharp.Primitives;
using PowerSharp.Primitives.Colors;
using PowerSharp.Shapes;
using PowerSharp.Themes;
static Presentation presentation = null!;
static AutoShape shape = null!;
-->

## Fill and line

```csharp
shape.Format.Fill = Fill.LinearGradient(
    Angle.FromDegrees(45),
    new GradientStop(Ratio.Zero, ColorSpec.FromScheme(SchemeColor.Accent1)),
    new GradientStop(Ratio.One, ColorSpec.FromSrgb(255, 255, 255)));
shape.Format.Line = LineProperties.Solid(ColorSpec.FromScheme(SchemeColor.Dark2), Length.FromPoints(3));
EffectiveShapeFormat format = shape.GetEffectiveFormat();
Console.WriteLine(format.Fill.Value.GetType().Name);
```

## The theme

```csharp
Theme theme = presentation.Masters[0].Theme;
theme.Colors.Name = "Brand";
theme.Colors.Hyperlink = ColorSpec.FromSrgb(0, 90, 160);
Console.WriteLine(theme.Fonts.Name);
```

`presentation.ApplyTheme(theme)` gives the masters of another deck a theme.

See [StylingSample](../../samples/Formatting/StylingSample/Program.cs).
