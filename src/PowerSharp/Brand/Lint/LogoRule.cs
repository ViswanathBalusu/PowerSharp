// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Collections.Generic;
using System.Runtime.CompilerServices;
using System.Security.Cryptography;
using PowerSharp.Pictures;
using PowerSharp.Primitives.Geometry;
using PowerSharp.Shapes;

namespace PowerSharp.AgentInterface.Lint.Rules;

/// <summary>
/// PSL4003 (spec 40 FR-ENH-102, FR-ENH-910): a slide of a layout that a required logo of the brand kit has a placement for does not show
/// the logo, or shows it only outside the area or the sizes of the placement. The logo is told by the SHA-256 of its image data; pictures
/// that the slide inherits from its layout and master count. No operation is suggested: the kit holds no image data to add.
/// </summary>
internal sealed class LogoLintRule : ILintRule
{
    private const int ShownHashLength = 12;

    // Hashing is the expensive part and an image never changes its bytes.
    private static readonly ConditionalWeakTable<PresentationImage, string> s_hashes = [];

    public LintRuleDescriptor Descriptor { get; } = new("PSL4003", LintRuleTarget.Slide);

    public void Check(LintContext context)
    {
        if (context.Options.BrandKit is not { Logos.Count: > 0 } kit || !ElementRef.TryOf(context.Slide, out ElementRef? slide))
        {
            return;
        }

        string? layoutName = context.Slide.Layout?.Name;
        List<(string Hash, PictureFrame Picture, bool Own)>? pictures = null;
        foreach (PowerSharp.LogoRule logo in kit.Logos)
        {
            context.CancellationToken.ThrowIfCancellationRequested();
            if (!logo.IsRequired || PlacementFor(logo, layoutName) is not { } placement)
            {
                continue;
            }

            pictures ??= Pictures(context.Presentation, context.Slide);
            PictureFrame? outside = null;
            bool outsideIsOwn = false;
            bool fits = false;
            foreach ((string hash, PictureFrame picture, bool own) in pictures)
            {
                if (!string.Equals(hash, logo.ImageSha256, StringComparison.Ordinal))
                {
                    continue;
                }

                if (Fits(picture, placement))
                {
                    fits = true;
                    break;
                }

                if (outside is null)
                {
                    (outside, outsideIsOwn) = (picture, own);
                }
            }

            if (fits)
            {
                continue;
            }

            var values = new LintValue[] { new("image", logo.ImageSha256[..ShownHashLength]) };
            if (outside is null)
            {
                context.Report(slide, "The logo with the image hash {image} is missing.", values);
            }
            else
            {
                ElementRef target = outsideIsOwn && outside.Id != 0 ? slide.Append(RefStep.Shape(outside.Id)) : slide;
                context.Report(target, "The logo with the image hash {image} is outside the allowed area or size.", values);
            }
        }
    }

    private static LogoPlacement? PlacementFor(PowerSharp.LogoRule logo, string? layoutName)
    {
        LogoPlacement? any = null;
        foreach (LogoPlacement placement in logo.Placements)
        {
            if (placement.LayoutName is null)
            {
                any = placement;
            }
            else if (string.Equals(placement.LayoutName, layoutName, StringComparison.OrdinalIgnoreCase))
            {
                return placement;
            }
        }

        return any;
    }

    private static bool Fits(PictureFrame picture, LogoPlacement placement)
    {
        Rect2D bounds = picture.GetSlideBounds();
        Rect2D frame = picture.GetSlideBounds(BoundsKind.Frame);
        Rect2D area = placement.Area;
        return bounds.X.Emu >= area.X.Emu
            && bounds.Y.Emu >= area.Y.Emu
            && bounds.X.Emu + bounds.Width.Emu <= area.X.Emu + area.Width.Emu
            && bounds.Y.Emu + bounds.Height.Emu <= area.Y.Emu + area.Height.Emu
            && frame.Width.Emu >= placement.MinSize.Width.Emu
            && frame.Height.Emu >= placement.MinSize.Height.Emu
            && frame.Width.Emu <= placement.MaxSize.Width.Emu
            && frame.Height.Emu <= placement.MaxSize.Height.Emu;
    }

    // The pictures that the slide shows: its own, then those of its layout and master unless they are hidden.
    private static List<(string Hash, PictureFrame Picture, bool Own)> Pictures(Presentation presentation, Slide slide)
    {
        var pictures = new List<(string, PictureFrame, bool)>();
        foreach (Shape shape in BrandContent.Shapes(slide))
        {
            Add(shape, true);
        }

        if (slide.ShowMasterShapes && slide.Layout is { } layout)
        {
            AddInherited(layout.Shapes.Shapes);
            if (layout.ShowMasterShapes && layout.Master is { } master)
            {
                AddInherited(master.Shapes.Shapes);
            }
        }

        return pictures;

        void AddInherited(IEnumerable<Shape> shapes)
        {
            foreach (Shape shape in shapes)
            {
                if (shape.IsHidden || shape.Placeholder is not null)
                {
                    continue;
                }

                if (shape is GroupShape group)
                {
                    AddInherited(group.Shapes);
                }
                else
                {
                    Add(shape, false);
                }
            }
        }

        void Add(Shape shape, bool own)
        {
            if (shape is PictureFrame { Image: { IsDefault: false } reference } picture
                && picture.Kind == ShapeKind.Picture
                && reference.TryResolve(presentation, out PresentationImage? image))
            {
                string hash = s_hashes.GetValue(image, static data => Convert.ToHexStringLower(SHA256.HashData(data.ReadAllBytes().Span)));
                pictures.Add((hash, picture, own));
            }
        }
    }
}
