// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Collections.Generic;
using System.Linq;
using System.Numerics;
using PowerSharp.Formatting;
using PowerSharp.Graphics.Geometry;
using PowerSharp.Graphics.Images;
using PowerSharp.Graphics.Images.Effects;
using PowerSharp.Graphics.Paints;
using PowerSharp.Graphics.Resources;
using PowerSharp.Pictures;
using PowerSharp.Primitives;
using PowerSharp.Primitives.Blobs;
using PowerSharp.Primitives.Colors;
using PowerSharp.Primitives.Geometry;
using PowerSharp.Primitives.Imaging;
using PowerSharp.Primitives.Limits;
using PowerSharp.Shapes.Geometry;
using PowerSharp.Themes;
using CoreDiagnostics = PowerSharp.Diagnostics.DiagnosticDescriptors;
using DrawnEffect = PowerSharp.Graphics.Images.Effects.ImageEffect;
using DrawnFormat = PowerSharp.Graphics.Images.ImageFormat;
using ImageFormat = PowerSharp.Primitives.Imaging.ImageFormat;
using ModelEffect = PowerSharp.Formatting.ImageEffect;

namespace PowerSharp.Rendering.Scene;

/// <summary>Turns the picture of a blip into an image of the display list, with its crop and its effects in document order (FR-SCN-211).</summary>
/// <remarks>
/// The builder keeps equal images once, so a page has one image for each picture, crop and chain of effects (RR-SCN-020). An ICC profile stays in
/// the bytes of the picture, where the materializer finds it.
/// </remarks>
internal static class ImageResourceFactory
{
    /// <summary>Gets the image, or <see langword="null"/> when the picture is missing or damaged, or a metafile (T24.05.04).</summary>
    /// <param name="page">The page.</param>
    /// <param name="blip">The picture and its effects.</param>
    /// <param name="crop">The part of the picture that is seen, in fractions of its size.</param>
    /// <param name="colors">The theme that resolves the colors of the effects.</param>
    /// <param name="mode">The mode of the path that the picture fills.</param>
    /// <param name="elementRef">The element that a link which cannot be resolved is reported for.</param>
    internal static ImageResource? Create(PageBuildState page, Blip blip, RectangleF crop, EffectiveTheme colors, PathFillMode mode = PathFillMode.Normal, string? elementRef = null)
    {
        BlobId id;
        ImageInfo info;
        if (blip.Image is { } reference)
        {
            if (!reference.TryResolve(page.Snapshot.Presentation, out PresentationImage? image))
            {
                return null;
            }

            id = image.Id;
            info = image.Info;
        }
        else if (blip.Link is { } link && page.Request.Caches.LinkedImages.Resolve(page, link, elementRef ?? page.PageElement) is { } linked)
        {
            id = linked.Blob;
            info = linked.Info;
        }
        else
        {
            return null;
        }

        if (Map(info.Format) is not { } format || info.PixelWidth <= 0 || info.PixelHeight <= 0)
        {
            return null;
        }

        (Size2I size, double dpiX, double dpiY) = ImageOptionsBridge.Oriented(page, info);
        ImageColorSpace colorSpace = info.ColorType switch
        {
            ImageColorType.Gray or ImageColorType.GrayAlpha => ImageColorSpace.Gray,
            ImageColorType.Cmyk => ImageColorSpace.Cmyk,
            _ => ImageColorSpace.Srgb,
        };
        List<DrawnEffect> effects = MapEffects(page, blip, colors, size, elementRef ?? page.PageElement);
        if (PathFillModeColors.GetOverlay(mode) is { } overlay)
        {
            effects.Add(new Graphics.Images.Effects.FillOverlayImageEffect(page.Builder.AddPaint(new SolidPaint(overlay))));
        }

        return ImageResource.CreateRaster(id, format, size, (float)dpiX, (float)dpiY, colorSpace, crop: crop, effects: ImageEffectChain.Create(effects));
    }

    /// <summary>Maps the effects that the limits allow, and reports the ones that are left out or were applied by the authoring application.</summary>
    private static List<DrawnEffect> MapEffects(PageBuildState page, Blip blip, EffectiveTheme colors, Size2I size, string elementRef)
    {
        if (blip.ImageLayer is not null)
        {
            // The corrections and artistic effects of the layer are already in the pixels of the picture (FR-FMT-169).
            page.ReportOnce(CoreDiagnostics.OfficeImageLayerPresent, elementRef, elementRef);
        }

        var effects = new List<DrawnEffect>();
        if (blip.Effects.Count == 0)
        {
            return effects;
        }

        ResourceLimits limits = page.Snapshot.Presentation.Slides.Limits;
        bool isComplete = (long)size.Width * size.Height <= limits.MaxImagePixels;
        if (isComplete)
        {
            int count = (int)Math.Min(blip.Effects.Count, limits.MaxImageEffectsPerBlip);
            isComplete = count == blip.Effects.Count;
            for (int i = 0; i < count; i++)
            {
                isComplete &= HasOnlyImageEffects(blip.Effects[i]);
            }

            Map(blip.Effects.Take(count), effects, new EffectContext(page, colors, size));
        }

        if (!isComplete)
        {
            page.ReportOnce(CoreDiagnostics.ImageEffectCombinationApproximatedOrSkipped, elementRef, elementRef);
        }

        return effects;
    }

    private static DrawnFormat? Map(ImageFormat format)
    {
        return format switch
        {
            ImageFormat.Png => DrawnFormat.Png,
            ImageFormat.Jpeg => DrawnFormat.Jpeg,
            ImageFormat.Gif => DrawnFormat.Gif,
            ImageFormat.Bmp => DrawnFormat.Bmp,
            ImageFormat.Tiff => DrawnFormat.Tiff,
            ImageFormat.WebP => DrawnFormat.WebP,
            ImageFormat.Unknown or ImageFormat.Emf or ImageFormat.Wmf or ImageFormat.Svg or ImageFormat.Pict => null,
            _ => DrawnFormat.Other,
        };
    }

    private static void Map(IEnumerable<ModelEffect> declared, List<DrawnEffect> effects, in EffectContext context)
    {
        foreach (ModelEffect effect in declared)
        {
            if (Map(effect, context) is { } mapped)
            {
                effects.Add(mapped);
            }
        }
    }

    private static DrawnEffect? Map(ModelEffect effect, in EffectContext context)
    {
        return effect switch
        {
            Formatting.AlphaBiLevelEffect bilevel => new Graphics.Images.Effects.AlphaBiLevelEffect(Unit(bilevel.Threshold)),
            Formatting.AlphaCeilingEffect => new Graphics.Images.Effects.AlphaCeilingEffect(),
            Formatting.AlphaFloorEffect => new Graphics.Images.Effects.AlphaFloorEffect(),
            Formatting.AlphaInverseEffect inverse => new Graphics.Images.Effects.AlphaInverseEffect(inverse.Color is { } color ? context.Colors.Resolve(color) : null),
            Formatting.AlphaModulateEffect modulate => MapModulate(modulate, context),
            Formatting.AlphaModulateFixedEffect modulate => new Graphics.Images.Effects.AlphaModulateFixedEffect(Math.Max((float)modulate.Amount.ToFraction(), 0)),
            Formatting.AlphaReplaceEffect replace => new Graphics.Images.Effects.AlphaReplaceEffect(Unit(replace.Alpha)),
            Formatting.BiLevelEffect bilevel => new Graphics.Images.Effects.BiLevelEffect(Unit(bilevel.Threshold)),
            Formatting.BlurImageEffect blur => new Graphics.Images.Effects.BlurImageEffect(Math.Max(blur.Radius.ToPagePoints(), 0), blur.Grow),
            Formatting.ColorChangeEffect change => new Graphics.Images.Effects.ColorChangeEffect(context.Colors.Resolve(change.From), context.Colors.Resolve(change.To), change.UseAlpha),
            Formatting.ColorReplaceEffect replace => new Graphics.Images.Effects.ColorReplaceEffect(context.Colors.Resolve(replace.Color)),
            Formatting.DuotoneEffect duotone => new Graphics.Images.Effects.DuotoneEffect(context.Colors.Resolve(duotone.Color1), context.Colors.Resolve(duotone.Color2)),
            Formatting.FillOverlayImageEffect overlay => context.AddPaint(overlay.Fill) is { } paint
                ? new Graphics.Images.Effects.FillOverlayImageEffect(paint, EffectStackMapper.MapOverlay(overlay.Blend))
                : null,
            Formatting.GrayscaleEffect => new Graphics.Images.Effects.GrayscaleEffect(),
            Formatting.HslEffect hsl => new Graphics.Images.Effects.HslEffect(Hue(hsl.Hue), SignedUnit(hsl.Saturation), SignedUnit(hsl.Luminance)),
            Formatting.LuminanceEffect luminance => new Graphics.Images.Effects.LuminanceEffect(SignedUnit(luminance.Brightness), SignedUnit(luminance.Contrast)),
            Formatting.TintEffect tint => new Graphics.Images.Effects.TintEffect(Hue(tint.Hue), SignedUnit(tint.Amount)),
            _ => null,
        };
    }

    /// <summary>Maps the effects of a container, of which only those of images count (FR-FMT-155).</summary>
    private static Graphics.Images.Effects.AlphaModulateEffect? MapModulate(Formatting.AlphaModulateEffect modulate, in EffectContext context)
    {
        if (context.Depth >= Graphics.Images.Effects.AlphaModulateEffect.MaxNestingDepth)
        {
            return null;
        }

        var effects = new List<DrawnEffect>();
        Map(GetImageEffects(modulate.Container), effects, context with { Depth = context.Depth + 1 });
        return new Graphics.Images.Effects.AlphaModulateEffect(ImageEffectChain.Create(effects));
    }

    /// <summary>Tells whether all effects in the containers of an effect are effects of images.</summary>
    private static bool HasOnlyImageEffects(ModelEffect effect)
    {
        return effect is not Formatting.AlphaModulateEffect modulate || HasOnlyImageEffects(modulate.Container);
    }

    private static bool HasOnlyImageEffects(EffectContainer container)
    {
        return container.Children.All(static child => child switch
        {
            DagImageEffect image => HasOnlyImageEffects(image.Effect),
            DagContainer nested => HasOnlyImageEffects(nested.Container),
            _ => false,
        });
    }

    private static List<ModelEffect> GetImageEffects(EffectContainer container)
    {
        var effects = new List<ModelEffect>();
        foreach (DagEffect child in container.Children)
        {
            if (child is DagImageEffect image)
            {
                effects.Add(image.Effect);
            }
            else if (child is DagContainer nested)
            {
                // A container limits how deep others nest in it.
                effects.AddRange(GetImageEffects(nested.Container));
            }
        }

        return effects;
    }

    private static float Unit(Ratio ratio)
    {
        return Math.Clamp((float)ratio.ToFraction(), 0, 1);
    }

    private static float SignedUnit(Ratio ratio)
    {
        return Math.Clamp((float)ratio.ToFraction(), -1, 1);
    }

    private static Angle Hue(Angle hue)
    {
        int units = hue.Units % Angle.FullCircleUnits;
        return new Angle(units < 0 ? units + Angle.FullCircleUnits : units);
    }

    /// <summary>What the effects of one picture share.</summary>
    private readonly record struct EffectContext(PageBuildState Page, EffectiveTheme Colors, Size2I Size, int Depth = 0)
    {
        /// <summary>Adds the paint of an overlay, which is laid out over the pixels of the whole picture (spec 03 section 4.6).</summary>
        internal PaintId? AddPaint(Fill fill)
        {
            Paint? paint = fill switch
            {
                SolidFill solid => SolidPaintMapper.Map(solid.Color, Colors),
                GradientFill gradient => MapGradient(gradient),
                PatternFill pattern => PatternPaintMapper.Map(pattern, Page, Colors, Matrix3x2.Identity),
                _ => null,
            };
            return paint is null ? null : Page.Builder.AddPaint(paint);
        }

        private Paint? MapGradient(GradientFill gradient)
        {
            if (GradientStopMapper.Map(gradient, Colors) is not { } stops)
            {
                return null;
            }

            if (stops.IsSolid)
            {
                return new SolidPaint(stops[0].Color);
            }

            var size = new SizeF(Size.Width, Size.Height);
            PageBuildState page = Page;
            var rotation = new FillRotation(size, Matrix3x2.Identity, Matrix3x2.Identity);
            return gradient.Shading is PathShading shading
                ? PathGradientMapper.Map(gradient, shading, stops, rotation, ShapeGradientForm.Outline, page.Builder.AddPath)
                : LinearGradientMapper.Map(gradient, stops, rotation);
        }
    }
}
