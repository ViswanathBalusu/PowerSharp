// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Collections.Generic;
using System.Globalization;
using PowerSharp.Formatting;
using PowerSharp.Pictures;
using PowerSharp.Primitives;
using PowerSharp.Primitives.Geometry;
using PowerSharp.RichText;
using PowerSharp.Shapes;
using PowerSharp.Shapes.Geometry;

namespace PowerSharp.AgentInterface.Views;

/// <summary>The picture fields of spec 14 section 12.1 (FR-IMG-651 to FR-IMG-653). No image bytes are ever written.</summary>
internal static class PictureViewContributor
{
    internal static IDeckViewContributor[] All { get; } =
        [new ShapePictureContributor(), new PagePictureContributor(), new BulletPictureContributor(), new ImageCatalogContributor()];

    private static double Fraction(Ratio value)
    {
        return (double)value.Units / Ratio.UnitsPerWhole;
    }

    // The insets that are not zero, as fractions.
    private static DeckViewValue? Insets(RelativeRect? rect)
    {
        if (rect is not { } r)
        {
            return null;
        }

        (string Name, Ratio Value)[] sides = [("left", r.Left), ("top", r.Top), ("right", r.Right), ("bottom", r.Bottom)];
        var members = new List<KeyValuePair<string, DeckViewValue>>(4);
        foreach ((string name, Ratio value) in sides)
        {
            if (value.Units != 0)
            {
                members.Add(new(name, DeckViewValue.FromNumber(Fraction(value))));
            }
        }

        return members.Count == 0 ? null : DeckViewValue.FromObject(new DeckViewObject(members));
    }

    private static DeckViewValue? ImageRef(Presentation? presentation, ImageReference? image)
    {
        return image is { IsDefault: false } used && presentation?.ImagesOrNull?.FindForUse(used) is { } found ? DeckViewValue.FromToken(found.Ref) : null;
    }

    private static string CamelCase(string name)
    {
        return char.ToLowerInvariant(name[0]) + name[1..];
    }

    private sealed class ShapePictureContributor : DeckViewContributor<Shape>
    {
        private static readonly DeckViewField s_image = new("image", DetailLevel.Content);
        private static readonly DeckViewField s_linked = new("linked", DetailLevel.Content);
        private static readonly DeckViewField s_svg = new("svg", DetailLevel.Content);
        private static readonly DeckViewField s_crop = new("crop", DetailLevel.Layout);
        private static readonly DeckViewField s_fillRect = new("fillRect", DetailLevel.Layout);
        private static readonly DeckViewField s_geometry = new("geometry", DetailLevel.Layout);
        private static readonly DeckViewField s_effects = new("imageEffects", DetailLevel.Style);
        private static readonly DeckViewField s_naturalSize = new("naturalSize", DetailLevel.Style);
        private static readonly DeckViewField s_ppi = new("effectivePpi", DetailLevel.Style);
        private static readonly DeckViewField s_distortion = new("distortion", DetailLevel.Style);
        private static readonly DeckViewField s_locks = new("locks", DetailLevel.Full);
        private static readonly DeckViewField s_preferRelativeResize = new("preferRelativeResize", DetailLevel.Full);
        private static readonly DeckViewField s_isPhoto = new("isPhoto", DetailLevel.Full);
        private static readonly DeckViewField s_compression = new("compressionState", DetailLevel.Full);
        private static readonly DeckViewField s_useLocalDpi = new("useLocalDpi", DetailLevel.Full);

        public override IReadOnlyList<DeckViewField> Fields { get; } =
        [
            s_image, s_linked, s_svg, s_crop, s_fillRect, s_geometry, s_effects, s_naturalSize, s_ppi, s_distortion,
            s_locks, s_preferRelativeResize, s_isPhoto, s_compression, s_useLocalDpi,
        ];

        protected override void ContributeCore(Shape node, DeckViewNodeBuilder builder)
        {
            var frame = node as PictureFrame;
            PictureFill? fill = frame?.Fill ?? ImageUsageTracker.GetFormatFill(node) as PictureFill;
            if (fill is null)
            {
                return;
            }

            Blip blip = fill.Blip;
            Presentation? presentation = node.Presentation;
            if (ImageRef(presentation, blip.Image ?? blip.SvgImage) is { } image)
            {
                _ = builder.Set(s_image, image);
            }

            if (frame is null)
            {
                return;
            }

            if (blip.Link is not null)
            {
                _ = builder.Set(s_linked, DeckViewValue.FromBoolean(true));
            }

            if (blip.SvgImage is { IsDefault: false })
            {
                _ = builder.Set(s_svg, DeckViewValue.FromBoolean(true));
            }

            if (Insets(fill.SourceRect) is { } crop)
            {
                _ = builder.Set(s_crop, crop);
            }

            if (Insets((fill.Mode as StretchMode)?.FillRect) is { } fillRect)
            {
                _ = builder.Set(s_fillRect, fillRect);
            }

            if (frame.DeclaredGeometry is PresetGeometry { Preset: not (PresetShape.Rectangle or PresetShape.Unknown) } geometry)
            {
                _ = builder.Set(s_geometry, DeckViewValue.FromToken(PresetShapeTokens.ToToken(geometry.Preset)));
            }

            Style(frame, blip, builder);
            Full(frame, blip, builder);
        }

        private static void Style(PictureFrame frame, Blip blip, DeckViewNodeBuilder builder)
        {
            if (!builder.Includes(s_effects))
            {
                return;
            }

            if (blip.Effects.Count > 0)
            {
                var effects = new List<DeckViewValue>(blip.Effects.Count);
                foreach (ImageEffect effect in blip.Effects)
                {
                    effects.Add(DeckViewValue.FromToken(CamelCase(effect.GetType().Name)));
                }

                _ = builder.Set(s_effects, DeckViewValue.FromArray(effects));
            }

            if (frame.NaturalSize is { } natural)
            {
                _ = builder.Set(s_naturalSize, DeckViewValue.FromObject(new DeckViewObject(
                    [new("cx", DeckViewValue.FromInteger(natural.Width.Emu)), new("cy", DeckViewValue.FromInteger(natural.Height.Emu))])));
            }

            var measured = EffectiveResolution.Of(frame);
            if (measured.Ppi is { } ppi && double.IsFinite(ppi))
            {
                _ = builder.Set(s_ppi, DeckViewValue.FromNumber(Math.Round(ppi, 1, MidpointRounding.ToEven)));
            }

            if (measured.Distortion is { } distortion && double.IsFinite(distortion) && Math.Abs(distortion) > 0.005)
            {
                _ = builder.Set(s_distortion, DeckViewValue.FromNumber(Math.Round(distortion, 4, MidpointRounding.ToEven)));
            }
        }

        private static void Full(PictureFrame frame, Blip blip, DeckViewNodeBuilder builder)
        {
            if (!builder.Includes(s_locks))
            {
                return;
            }

            PictureLocks locks = frame.Locks;
            (string Name, bool Set)[] all =
            [
                ("noGrouping", locks.NoGrouping), ("noSelect", locks.NoSelect), ("noRotation", locks.NoRotation), ("noChangeAspect", locks.NoChangeAspect),
                ("noMove", locks.NoMove), ("noResize", locks.NoResize), ("noEditPoints", locks.NoEditPoints), ("noAdjustHandles", locks.NoAdjustHandles),
                ("noChangeArrowheads", locks.NoChangeArrowheads), ("noChangeShapeType", locks.NoChangeShapeType), ("noCrop", locks.NoCrop),
            ];
            var set = new List<DeckViewValue>();
            foreach ((string name, bool value) in all)
            {
                if (value)
                {
                    set.Add(DeckViewValue.FromToken(name));
                }
            }

            if (set.Count > 0)
            {
                _ = builder.Set(s_locks, DeckViewValue.FromArray(set));
            }

            _ = builder.Set(s_preferRelativeResize, DeckViewValue.FromBoolean(frame.PreferRelativeResize));
            if (frame.IsPhoto)
            {
                _ = builder.Set(s_isPhoto, DeckViewValue.FromBoolean(true));
            }

            if (blip.Compression is { } compression)
            {
                _ = builder.Set(s_compression, DeckViewValue.FromToken(CamelCase(compression.ToString())));
            }

            if (blip.UseLocalDpi is { } useLocalDpi)
            {
                _ = builder.Set(s_useLocalDpi, DeckViewValue.FromBoolean(useLocalDpi));
            }
        }
    }

    private sealed class PagePictureContributor : DeckViewContributor<SlideBase>
    {
        private static readonly DeckViewField s_backgroundImage = new("backgroundImage", DetailLevel.Content);

        public override IReadOnlyList<DeckViewField> Fields { get; } = [s_backgroundImage];

        protected override void ContributeCore(SlideBase node, DeckViewNodeBuilder builder)
        {
            if (node.BackgroundOrNull?.Properties?.Fill is PictureFill fill && ImageRef(node.HomePresentation, fill.Blip.Image ?? fill.Blip.SvgImage) is { } image)
            {
                _ = builder.Set(s_backgroundImage, image);
            }
        }
    }

    private sealed class BulletPictureContributor : DeckViewContributor<Paragraph>
    {
        private static readonly DeckViewField s_bulletImage = new("bulletImage", DetailLevel.Content);

        public override IReadOnlyList<DeckViewField> Fields { get; } = [s_bulletImage];

        protected override void ContributeCore(Paragraph node, DeckViewNodeBuilder builder)
        {
            if (node.GetEffective().Bullet.Picture is { IsDefault: false } picture
                && LayoutContributor.PageOf(node) is { } page
                && ImageRef(page.HomePresentation, picture) is { } image)
            {
                _ = builder.Set(s_bulletImage, image);
            }
        }
    }

    /// <summary>The image catalog of the deck, in the order of <see cref="ImageCollection"/> (FR-IMG-652).</summary>
    private sealed class ImageCatalogContributor : DeckViewContributor<Presentation>
    {
        private static readonly DeckViewField s_images = new("images", DetailLevel.Full, DeckViewFieldKind.DocumentText);

        public override IReadOnlyList<DeckViewField> Fields { get; } = [s_images];

        protected override void ContributeCore(Presentation node, DeckViewNodeBuilder builder)
        {
            if (!builder.Includes(s_images) || node.ImagesOrNull is not { } images)
            {
                return;
            }

            var entries = new List<DeckViewValue>();
            foreach (PresentationImage image in images)
            {
                entries.Add(Entry(node, image, builder.Options.Images));
            }

            if (entries.Count > 0)
            {
                _ = builder.Set(s_images, DeckViewValue.FromArray(entries));
            }
        }

        private static DeckViewValue Entry(Presentation presentation, PresentationImage image, IImageProcessingService? service)
        {
            var usedBy = new List<DeckViewValue>();
            var seen = new HashSet<string>(StringComparer.Ordinal);
            foreach (ImageUsage use in image.Usages)
            {
                for (ModelNode? current = use.Node; current is not null; current = current.Parent)
                {
                    if (ElementRef.TryOf(current, out ElementRef? reference))
                    {
                        if (seen.Add(reference.ToString()))
                        {
                            usedBy.Add(DeckViewValue.FromRef(reference));
                        }

                        break;
                    }
                }
            }

            PowerSharp.Primitives.Imaging.ImageInfo info = image.Info;
            var members = new List<KeyValuePair<string, DeckViewValue>>(12)
            {
                new("ref", DeckViewValue.FromToken(image.Ref)),
                new("format", DeckViewValue.FromToken(CamelCase(image.Format.ToString()))),
                new("contentType", DeckViewValue.FromText(image.ContentType)),
                new("pixelWidth", DeckViewValue.FromInteger(info.PixelWidth)),
                new("pixelHeight", DeckViewValue.FromInteger(info.PixelHeight)),
                new("dpi", DeckViewValue.FromNumber(double.IsFinite(info.DpiX) ? Math.Round(info.DpiX, 1, MidpointRounding.ToEven) : 0)),
                new("byteLength", DeckViewValue.FromInteger(image.ByteLength)),
                new("usedBy", DeckViewValue.FromArray(usedBy)),
            };
            if (image.Format == PowerSharp.Primitives.Imaging.ImageFormat.Svg && ImageRef(presentation, presentation.Images.CreateBlip(image).Image) is { } fallback)
            {
                members.Add(new("svgFallback", fallback));
            }

            if (info.IsAnimated)
            {
                members.Add(new("animated", DeckViewValue.FromBoolean(true)));
                members.Add(new("frameCount", DeckViewValue.FromInteger(info.FrameCount)));
            }

            if (service is not null && DominantColors(service, image) is { } colors)
            {
                members.Add(new("dominantColors", colors));
            }

            return DeckViewValue.FromObject(new DeckViewObject(members));
        }

        private static DeckViewValue? DominantColors(IImageProcessingService service, PresentationImage image)
        {
            IReadOnlyList<(PowerSharp.Primitives.Colors.Rgba32 Color, double Fraction)> colors;
            try
            {
                colors = service.GetDominantColors(image, 5, default);
            }
            catch (PowerSharp.Primitives.Diagnostics.PowerSharpException)
            {
                // A damaged image has no colors; PSL1406 reports it.
                return null;
            }

            var values = new List<DeckViewValue>(colors.Count);
            foreach ((PowerSharp.Primitives.Colors.Rgba32 color, double fraction) in colors)
            {
                values.Add(DeckViewValue.FromObject(new DeckViewObject(
                [
                    new("color", DeckViewValue.FromText(string.Create(CultureInfo.InvariantCulture, $"#{color.R:X2}{color.G:X2}{color.B:X2}"))),
                    new("fraction", DeckViewValue.FromNumber(Math.Round(fraction, 3, MidpointRounding.ToEven))),
                ])));
            }

            return values.Count == 0 ? null : DeckViewValue.FromArray(values);
        }
    }
}
