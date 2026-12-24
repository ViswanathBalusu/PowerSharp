// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Collections.Generic;
using PowerSharp.Formatting;
using PowerSharp.Pictures;
using PowerSharp.Primitives.Colors;
using PowerSharp.Shapes;
using PowerSharp.Shapes.Geometry;
using PowerSharp.Tables;
using PowerSharp.Themes;

namespace PowerSharp.Formats.Ppt.Writer.Losses;

/// <summary>Finds in the model what the loss rules of formats and effects ask for (FR-PPT-354 to FR-PPT-357).</summary>
/// <remarks>The values are the effective ones, because the binary shape gets them, wherever they are declared.</remarks>
internal sealed class ModelFeatureSource : IPptFormattingSource, IPptEffectSource
{
    private ModelFeatureSource()
    {
    }

    /// <summary>Gets the source, which has no state.</summary>
    internal static ModelFeatureSource Instance { get; } = new();

    /// <inheritdoc />
    public PptGradientFacts? GetFillGradient(object element)
    {
        if (element is SlideBase owner)
        {
            return owner.BackgroundOrNull is { HasContent: true } && owner.GetEffectiveBackground().Fill.Value is GradientFill { Stops.Count: > 0 } background ? ToFacts(background, owner) : null;
        }

        return HasFormat(element) && ((Shape)element).GetEffectiveFormat().Fill.Value is GradientFill { Stops.Count: > 0 } gradient
            ? ToFacts(gradient, ((Shape)element).Tree?.Parent as SlideBase)
            : null;
    }

    /// <inheritdoc />
    public PptLineFacts? GetLine(Shape shape)
    {
        if (!HasFormat(shape))
        {
            return null;
        }

        EffectiveLine line = shape.GetEffectiveFormat().Line;
        if (!line.IsVisible)
        {
            return null;
        }

        PptGradientFacts? gradient = line.Fill.Value is GradientFill { Stops.Count: > 0 } fill ? ToFacts(fill, shape.Tree?.Parent as SlideBase) : null;
        List<PptDashStopFacts>? dash = null;
        if (line.Dash.Value is CustomDash custom)
        {
            dash = [];
            foreach (DashStop stop in custom.Stops)
            {
                dash.Add(new PptDashStopFacts(ToDouble(stop.Dash), ToDouble(stop.Space)));
            }
        }

        return gradient is null && dash is null ? null : new PptLineFacts(gradient, dash);
    }

    /// <inheritdoc />
    public ShapeGeometry? GetGeometry(Shape shape)
    {
        return shape switch
        {
            AutoShape auto => auto.GetEffectiveGeometry().Value,
            Connector connector => connector.GetEffectiveGeometry().Value,
            PictureFrame picture => picture.GetEffectiveGeometry().Value,
            _ => null,
        };
    }

    /// <inheritdoc />
    public IReadOnlyList<PptShapeEffect> GetEffects(Shape shape)
    {
        if (!HasFormat(shape))
        {
            return [];
        }

        EffectiveShapeFormat format = shape.GetEffectiveFormat();
        var result = new List<PptShapeEffect>();
        Add(result, PptShapeEffect.Other, format.Effects.Value is not (null or EffectList) or EffectList { Blur: not null } or EffectList { FillOverlay: not null });
        Add(result, PptShapeEffect.Recoloring, HasLostRecoloring(shape, format.Fill.Value));
        if (format.Effects.Value is EffectList effects)
        {
            Add(result, PptShapeEffect.Glow, effects.Glow is not null);
            Add(result, PptShapeEffect.SoftEdge, effects.SoftEdge is not null);
            Add(result, PptShapeEffect.Reflection, effects.Reflection is not null);
            Add(result, PptShapeEffect.InnerShadow, effects.InnerShadow is not null);
            Add(result, PptShapeEffect.PresetShadow, effects.PresetShadow is not null);
            Add(
                result,
                PptShapeEffect.PerspectiveShadow,
                effects.OuterShadow is { } shadow && (shadow.SkewX != default || shadow.SkewY != default || shadow.ScaleX != Primitives.Ratio.FromPercent(100) || shadow.ScaleY != Primitives.Ratio.FromPercent(100)));
        }

        if (format.Shape3D.Value is { } solid)
        {
            Add(result, PptShapeEffect.Bevel, solid.Top is not null || solid.Bottom is not null || solid.ExtrusionHeight is { Emu: > 0 } || solid.ContourWidth is { Emu: > 0 });
            Add(result, PptShapeEffect.Material, solid.Material is not null);
        }

        Add(result, PptShapeEffect.Lighting, format.Scene3D.Value is not null);
        Add(result, PptShapeEffect.ArtisticEffect, shape is PictureFrame { Fill.Blip.ImageLayer.Effects.Count: > 0 });
        return result;
    }

    // The effects that FormatPropertyWriter has a property for: brightness, contrast, gray, black and white and one transparent color of a picture, and the opacity of a fill.
    private static bool HasLostRecoloring(Shape shape, Fill? fill)
    {
        if (shape is PictureFrame picture)
        {
            foreach (ImageEffect effect in picture.Fill.Blip.Effects)
            {
                if (effect is not (LuminanceEffect or GrayscaleEffect or BiLevelEffect or ColorChangeEffect))
                {
                    return true;
                }
            }
        }

        if (fill is PictureFill { Blip.Effects: { } effects })
        {
            foreach (ImageEffect effect in effects)
            {
                if (effect is not AlphaModulateFixedEffect)
                {
                    return true;
                }
            }
        }

        return false;
    }

    private static bool HasFormat(object element)
    {
        return element is AutoShape or Connector or PictureFrame;
    }

    private static void Add(List<PptShapeEffect> effects, PptShapeEffect effect, bool isThere)
    {
        if (isThere)
        {
            effects.Add(effect);
        }
    }

    internal static PptGradientFacts ToFacts(GradientFill gradient, SlideBase? page)
    {
        EffectiveTheme? theme = page?.GetEffectiveTheme();
        var stops = new List<PptGradientStopFacts>(gradient.Stops.Count);
        foreach (GradientStop stop in gradient.Stops)
        {
            int alpha = theme is null ? byte.MaxValue : (int)Math.Round(Math.Clamp((double)theme.Resolve(stop.Color).A, 0, 1) * byte.MaxValue);
            stops.Add(new PptGradientStopFacts(ToDouble(stop.Position), alpha));
        }

        return new PptGradientFacts(stops, gradient.Shading is PathShading path
            ? path.Kind switch
            {
                PathShadeKind.Circle => PptPathShade.Circle,
                PathShadeKind.Rectangle => PptPathShade.Rectangle,
                PathShadeKind.Shape => PptPathShade.Shape,
                _ => PptPathShade.Unknown,
            }
            : null);
    }

    private static double ToDouble(Primitives.Ratio value)
    {
        return value.Units / (double)Primitives.Ratio.UnitsPerWhole;
    }
}
