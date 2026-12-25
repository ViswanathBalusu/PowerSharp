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
static Presentation template = null!;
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

Every slide master has a theme. A theme has three parts: a color scheme of twelve colors, a font scheme with a heading (major) and a body (minor) collection, and a format scheme with the fill, line and effect styles. `Theme.Save` and `Theme.Load` write and read `.thmx` files, and `BuiltInThemes` has themes to start from.

```csharp
Theme theme = presentation.Masters[0].Theme;
theme.Colors.Name = "Brand";
theme.Colors.Hyperlink = ColorSpec.FromSrgb(0, 90, 160);
theme.Fonts.Major.Latin = theme.Fonts.Major.Latin with { Typeface = "Georgia" };
Console.WriteLine(theme.Fonts.Name);
```

Text that uses a theme font follows the font scheme: headings take the major collection, other text the minor one.

## Color maps

Slides do not name the theme colors `Dark1` or `Light1` directly. They name `Background1`, `Text1`, `Background2` and `Text2`, and the color map of the master says which theme color each of these is. A dark master is a light theme with an inverted map. A layout or slide can override the map with `ColorMapOverride`.

```csharp
presentation.Masters[0].ColorMap = ColorMap.Inverted;
presentation.Slides[0].ColorMapOverride = ColorMap.Default;
```

## Style references and `phClr`

A shape can take its fill, line, effects and font from the theme by number (`ShapeStyleReference`), each with a color. The styles of the format scheme are written with the placeholder color `phClr` (`SchemeColor.PlaceholderColor`), which stands for the color of the reference. Changing the theme's style then changes every shape that refers to it, and each shape keeps its own color. A property that the shape sets itself wins over the style.

```csharp
ShapeStyleReference? style = shape.Style;
Console.WriteLine(style?.Fill);
```

`EffectiveTheme.WithPlaceholderColor` resolves a theme style for a given color; an effective format does this for you.

## Overrides

A layout, slide or notes slide can replace parts of the inherited theme for itself with a `ThemeOverride`: colors, fonts or format scheme. A new override is empty; copy the inherited part first and change it.

```csharp
var themeOverride = new ThemeOverride();
presentation.Slides[0].ThemeOverride = themeOverride;
themeOverride.InitializeFromInherited(ThemeComponents.Colors);
themeOverride.Colors!.Accent1 = ColorSpec.FromSrgb(200, 0, 0);
```

## Apply a theme or a design

`ApplyTheme` replaces the theme of the masters (all by default) with a copy. Layouts, shapes and color maps stay, and colors that are declared as fixed values stay. `ApplyThemeOptions.Variant` picks a color variant that the theme carries, and `ClearOverrides` removes the theme overrides.

```csharp
presentation.ApplyTheme(BuiltInThemes.Default, options: new ApplyThemeOptions { ClearOverrides = true });
```

`ApplyDesign` takes the masters and layouts of another presentation instead, so the look of the slides changes to that of the template.

```csharp
presentation.ApplyDesign(template);
```

`theme.CheckAccessibility()` reports color pairs of the theme with low contrast.

## Samples

[Rebrand](../../samples/Themes/Rebrand/Program.cs) gives a deck the theme and color variant of a team. [StylingSample](../../samples/Formatting/StylingSample/Program.cs) styles shapes with fills, lines and effects.
