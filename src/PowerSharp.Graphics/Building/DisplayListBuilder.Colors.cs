// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Collections.Generic;
using PowerSharp.Graphics.Commands;
using PowerSharp.Graphics.Effects;
using PowerSharp.Graphics.Images;
using PowerSharp.Graphics.Images.Effects;
using PowerSharp.Graphics.Layers;
using PowerSharp.Graphics.Paints;
using PowerSharp.Graphics.Resources;

namespace PowerSharp.Graphics.Building;

/// <content>Changes colors while commands are recorded.</content>
public sealed partial class DisplayListBuilder
{
    /// <summary>Gets or sets what changes the colors of the commands from here on. Sub-lists that are begun take it over.</summary>
    internal DisplayListColorFilter? ColorFilter { get; set; }

    private PaintId Filter(PaintId id, PaintRole role)
    {
        if (ColorFilter is not { } filter)
        {
            return id;
        }

        Paint paint = _resources.PaintAt(id);
        Paint changed = paint switch
        {
            SolidPaint solid => new SolidPaint(filter.Map(solid.Color, role)),
            LinearGradientPaint linear when Filter(linear.Stops, linear.Space, linear.AlphaInterpolation, role) is var colors
                => new LinearGradientPaint(linear.Start, linear.End, colors.Stops, linear.Extend, colors.Space, colors.Alpha, linear.Transform),
            RadialGradientPaint radial when Filter(radial.Stops, radial.Space, radial.AlphaInterpolation, role) is var colors
                => new RadialGradientPaint(radial.FocalCenter, radial.FocalRadius, radial.Center, radial.Radius, colors.Stops, radial.Extend, colors.Space, colors.Alpha, radial.Transform),
            RectGradientPaint rect when Filter(rect.Stops, rect.Space, rect.AlphaInterpolation, role) is var colors
                => new RectGradientPaint(rect.Focus, rect.Bounds, colors.Stops, colors.Space, colors.Alpha, rect.Transform),
            ShapeGradientPaint shape when Filter(shape.Stops, shape.Space, shape.AlphaInterpolation, role) is var colors
                => new ShapeGradientPaint(shape.Boundary, shape.Focus, colors.Stops, colors.Space, colors.Alpha, shape.Transform),
            SweepGradientPaint sweep when Filter(sweep.Stops, sweep.Space, sweep.AlphaInterpolation, role) is var colors
                => new SweepGradientPaint(sweep.Center, sweep.StartAngle, sweep.EndAngle, colors.Stops, sweep.Extend, colors.Space, colors.Alpha, sweep.Transform),
            ImagePaint image => new ImagePaint(Filter(image.Image, role), image.TileMode, image.Alignment, image.ScaleX, image.ScaleY, image.Transform),
            PatternPaint { TileImage: { } tile } pattern => PatternPaint.FromImage(Filter(tile, role), pattern.TileRect, pattern.Transform),

            // The commands of the tile are changed.
            _ => paint,
        };
        return changed.Equals(paint) ? id : AddPaint(changed);
    }

    private (GradientStops Stops, GradientSpace Space, AlphaInterpolation Alpha) Filter(GradientStops stops, GradientSpace space, AlphaInterpolation alpha, PaintRole role)
    {
        (stops, space, alpha) = ColorFilter!.PrepareGradient(stops, space, alpha);
        var changed = new GradientStop[stops.Count];
        for (int i = 0; i < changed.Length; i++)
        {
            changed[i] = new GradientStop(stops[i].Offset, ColorFilter!.Map(stops[i].Color, role));
        }

        return (GradientStops.Create(changed), space, alpha);
    }

    private ImageId Filter(ImageId id, PaintRole role)
    {
        // The content of a vector image is a sub-list.
        if (ColorFilter?.GetImageEffect(role) is not { } effect || _resources.ImageAt(id) is not ImageResource { IsVector: false } image)
        {
            return id;
        }

        return AddImage(ImageResource.CreateRaster(
            image.Source, image.Format, image.PixelSize, image.DpiX, image.DpiY, image.ColorSpace, image.IccProfile, image.Crop, image.Effects.Add(effect)));
    }

    private LayerParams Filter(LayerParams parameters)
    {
        if (ColorFilter is not { } filter || parameters.Effects is not { IsEmpty: false } effects)
        {
            return parameters;
        }

        var kept = new List<Effect>(effects.Count);
        foreach (Effect effect in effects)
        {
            Effect? changed = effect switch
            {
                GlowEffect glow => filter.DrawsEffects ? new GlowEffect(filter.Map(glow.Color, PaintRole.Effect), glow.Radius) : null,
                OuterShadowEffect outer => filter.DrawsEffects
                    ? new OuterShadowEffect(
                        filter.Map(outer.Color, PaintRole.Effect), outer.BlurRadius, outer.Distance, outer.Direction, outer.ScaleX, outer.ScaleY, outer.SkewX, outer.SkewY, outer.Alignment, outer.RotateWithShape)
                    : null,
                InnerShadowEffect inner => filter.DrawsEffects ? new InnerShadowEffect(filter.Map(inner.Color, PaintRole.Effect), inner.BlurRadius, inner.Distance, inner.Direction) : null,
                FillOverlayEffect overlay => filter.DrawsEffects ? new FillOverlayEffect(Filter(overlay.Paint, PaintRole.Effect), overlay.Blend) : null,
                _ => effect,
            };
            if (changed is not null)
            {
                kept.Add(changed);
            }
        }

        EffectStack? stack = kept.Count == 0 ? null : EffectStack.Create([.. kept]);
        return new LayerParams(parameters.Opacity, parameters.Blend, parameters.Isolated, parameters.ClipPathId, parameters.Mask, stack, parameters.Bounds, parameters.Composite);
    }
}
