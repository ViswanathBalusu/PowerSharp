// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System.Linq;
using PowerSharp.Animation;
using PowerSharp.Formatting;
using PowerSharp.Primitives;
using PowerSharp.Primitives.Colors;
using PowerSharp.Shapes;

namespace PowerSharp.Rendering.Scene;

/// <content>The colors of a target (RR-ANI-005, RR-ANI-011).</content>
internal sealed partial class AnimatedSceneBuilder
{
    // The width of a line that a shape does not have. It is an estimate: about a pixel in a video of 360 lines.
    private static readonly Length s_thinLine = Length.FromPoints(0.75);

    /// <summary>Gets the color of the text of a target, or <see langword="null"/> for its own. A dimmed target has one color for everything.</summary>
    internal static Rgba32? GetText(AnimatedColors? colors)
    {
        return colors?.Dim ?? colors?.Text;
    }

    /// <summary>Gets the formatting of a shape with the colors of its state in place of the resolved ones.</summary>
    /// <remarks>
    /// As measured in PowerPoint, an animated fill color fills also a shape without a fill, and a dimmed shape gets the color for its fill, line and text, each only when it has it.
    /// </remarks>
    /// <param name="element">The shape.</param>
    /// <param name="format">Its formatting.</param>
    internal EffectiveShapeFormat Recolor(ElementContext element, EffectiveShapeFormat format)
    {
        EffectiveShapeFormat animated = Recolor(element.Shape, format);
        return FindOverride(element.Shape) is { } change ? OverrideApplier.Recolor(change, element, animated) : animated;
    }

    private EffectiveShapeFormat Recolor(Shape shape, EffectiveShapeFormat format)
    {
        if (Find(shape) is not { } state || (state.Colors is null && state.Background?.Colors is null))
        {
            return format;
        }

        AnimatedColors? whole = state.Colors;
        AnimatedColors? own = state.Background?.Colors;
        Rgba32? dim = own?.Dim ?? whole?.Dim;
        if (((format.Fill.Value is not NoFill ? dim : null) ?? own?.Fill ?? whole?.Fill) is { } fill)
        {
            format = format with { Fill = Replace(format.Fill, fill) };
        }

        if (((format.Line.IsVisible ? dim : null) ?? own?.Line ?? whole?.Line) is { } line)
        {
            // PowerPoint draws a line that only the animation shows as a thin one, whatever width is declared.
            EffectiveValue<Length> width = format.Line.IsVisible ? format.Line.Width : new EffectiveValue<Length>(s_thinLine, SourceLevel.Declared, null);
            format = format with { Line = format.Line with { IsVisible = true, Width = width, Fill = Replace(format.Line.Fill, line) } };
        }

        return format;
    }

    // The declared alpha of a color stays unless the animation has one.
    private static EffectiveValue<Fill> Replace(in EffectiveValue<Fill> declared, Rgba32 color)
    {
        var spec = ColorSpec.FromSrgb(color.R, color.G, color.B);
        if (color.A < byte.MaxValue)
        {
            spec = spec.WithAlpha(Ratio.FromFraction(color.A / 255.0));
        }
        else if (declared.Value is SolidFill { Color: { } own })
        {
            spec = spec.WithTransforms(own.Transforms.Where(static transform => transform.Kind is ColorTransformKind.Alpha or ColorTransformKind.AlphaModulation or ColorTransformKind.AlphaOffset));
        }

        return new EffectiveValue<Fill>(new SolidFill(spec), SourceLevel.Declared, null);
    }
}
