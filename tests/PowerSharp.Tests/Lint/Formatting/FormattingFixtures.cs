// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using PowerSharp.Formatting;
using PowerSharp.Primitives;
using PowerSharp.Primitives.Colors;
using PowerSharp.Shapes;
using PowerSharp.Tests.Lint.Shapes;

namespace PowerSharp.Tests.Lint.Formatting;

/// <summary>The shapes that trigger the formatting rules.</summary>
internal static class FormattingFixtures
{
    public static SolidFill Solid(byte r, byte g, byte b, double alpha = 1)
    {
        var color = ColorSpec.FromSrgb(r, g, b);
        return new SolidFill(alpha < 1 ? color.WithAlpha(Ratio.FromFraction(alpha)) : color);
    }

    public static AutoShape Gradient(ShapeLintDeck deck, byte second)
    {
        AutoShape shape = deck.Rectangle(100, 100);
        shape.Format.Fill = new GradientFill(
            [new GradientStop(Ratio.Zero, ColorSpec.FromSrgb(10, 20, 30)), new GradientStop(Ratio.One, ColorSpec.FromSrgb(10, 20, second))],
            new LinearShading(Angle.FromDegrees(0), null), null, TileFlip.None, null);
        return shape;
    }

    public static AutoShape Bare(ShapeLintDeck deck, double x = 100)
    {
        AutoShape shape = deck.Rectangle(x, 100);
        shape.Format.Fill = new NoFill();
        shape.Format.Line = new LineProperties { Fill = new NoFill() };
        shape.Format.Effects = EffectList.Empty;
        return shape;
    }
}
