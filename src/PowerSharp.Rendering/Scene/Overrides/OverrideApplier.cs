// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Linq;
using System.Numerics;
using PowerSharp.Formatting;
using PowerSharp.Graphics.Building;
using PowerSharp.Graphics.Layers;
using PowerSharp.Primitives;
using PowerSharp.Primitives.Colors;
using PowerSharp.Shapes;
using PowerSharp.Shapes.Geometry;

namespace PowerSharp.Rendering.Scene;

/// <summary>Applies what an <see cref="ElementOverride"/> says about the transform, the opacity and the colors of an element (FR-SCN-430).</summary>
internal static class OverrideApplier
{
    /// <summary>Gets the matrix in the space of the slide, or <see langword="null"/> for none.</summary>
    internal static Matrix3x2? GetMotion(ElementOverride change, Vector2 center)
    {
        return change.Transform is { IsIdentity: false } transform ? Matrix3x2.CreateTranslation(-center) * transform * Matrix3x2.CreateTranslation(center) : null;
    }

    /// <summary>Opens the layer of an opacity that no single paint has (RR-SCN-014).</summary>
    internal static void OpenOpacity(ElementOverride change, ElementContext element)
    {
        if (change.Opacity is { } opacity and < 1 && !IsSinglePaint(element.Shape, element.Format, element))
        {
            element.Builder.PushLayer(new LayerParams(opacity, isolated: true));
        }
    }

    /// <summary>Gets the formatting with the colors of an override, and with its opacity where one paint draws the whole element.</summary>
    internal static EffectiveShapeFormat Recolor(ElementOverride change, ElementContext element, EffectiveShapeFormat format)
    {
        if (change.FillColor is { } fill)
        {
            format = format with { Fill = Solid(fill) };
        }

        if (change.LineColor is { } line && format.Line.IsVisible)
        {
            format = format with { Line = format.Line with { Fill = Solid(line) } };
        }

        if (change.Opacity is { } opacity and < 1 && IsSinglePaint(element.Shape, format, element))
        {
            return format.Fill.Value is SolidFill own
                ? format with { Fill = Fade(own, opacity) }
                : format with { Line = format.Line with { Fill = Fade((SolidFill)format.Line.Fill.Value, opacity) } };
        }

        return format;
    }

    // Only one solid paint that draws one path covers no pixel twice. The answer does not depend on the alpha of the paint, so that it is the same before and after the opacity went into it.
    private static bool IsSinglePaint(Shape shape, EffectiveShapeFormat format, ElementContext element)
    {
        if (shape.Kind is not (ShapeKind.AutoShape or ShapeKind.TextBox or ShapeKind.Connector)
            || format.Effects.Value is not EffectList { IsEmpty: true }
            || format.Scene3D.Value is not null
            || format.Shape3D.Value is not null
            || (element.TextBody is { } body && PlaceholderFilter.HasContent(body))
            || SlideImageEmitter.IsSlideImage(element))
        {
            return false;
        }

        ShapePath[] paths = [.. element.Outline.Paths.Where(static path => !path.Path.IsEmpty)];
        if (paths.Length != 1)
        {
            return false;
        }

        return format.Line.IsVisible
            ? (format.Fill.Value is NoFill || shape.Kind == ShapeKind.Connector)
                && format.Line is { Fill.Value: SolidFill, Compound.Value: CompoundLine.Single, Sketch.Value: null }
                && IsPlain(format.Line.Head.Value) && IsPlain(format.Line.Tail.Value)
            : format.Fill.Value is SolidFill && shape.Kind != ShapeKind.Connector && paths[0].Fill != PathFillMode.None;
    }

    private static bool IsPlain(LineEnd? end)
    {
        return end is null or { Type: LineEndType.None };
    }

    private static EffectiveValue<Fill> Solid(ColorF color)
    {
        var spec = ColorSpec.FromSrgb(Channel(color.R), Channel(color.G), Channel(color.B));
        return Declared(color.A < 1 ? spec.WithAlpha(Ratio.FromFraction(Math.Clamp(color.A, 0f, 1f))) : spec);
    }

    private static EffectiveValue<Fill> Fade(SolidFill fill, float opacity)
    {
        return Declared(fill.Color.WithTransforms([.. fill.Color.Transforms, ColorTransform.AlphaModulation(Ratio.FromFraction(opacity))]));
    }

    private static EffectiveValue<Fill> Declared(ColorSpec color)
    {
        return new EffectiveValue<Fill>(new SolidFill(color), SourceLevel.Declared, null);
    }

    private static byte Channel(float value)
    {
        return (byte)Math.Round(Math.Clamp(value, 0f, 1f) * 255.0, MidpointRounding.AwayFromZero);
    }
}
