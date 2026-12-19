// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Diagnostics.CodeAnalysis;
using PowerSharp.Diagnostics;
using PowerSharp.Formatting;
using PowerSharp.Primitives.Diagnostics;
using PowerSharp.Primitives.Geometry;
using PowerSharp.Shapes;
using PowerSharp.Shapes.Effective;

namespace PowerSharp.Pictures;

/// <summary>
/// Resolves <see cref="EffectivePicture"/> (spec 14 section 6.3, FR-IMG-150 to FR-IMG-153, T14.08.01): the frame and the geometry through the resolvers of
/// chapter 09, which walk the placeholder chain, and the image, the link, the crop, the fill mode, the outline and the effects from the picture alone.
/// </summary>
/// <remarks>
/// The snapshot is a property group of <see cref="EffectiveCache"/>: any mutation of the presentation makes it stale (FR-ARC-031), and concurrent readers of
/// an unmodified presentation are safe (FR-ARC-070). The instance is immutable.
/// </remarks>
internal sealed class EffectivePictureResolver
{
    // The picture-specific groups have one level: the picture itself (FR-IMG-152).
    private static readonly LevelProvider<PictureFrame, PictureFrame>[] s_pictureOnly = [new(SourceLevel.Declared, static frame => frame)];

    private static readonly ResolutionChain<PictureFrame, ImageReference?> s_image = ResolutionChain.Create<PictureFrame, PictureFrame, ImageReference?>(
        "image",
        s_pictureOnly,
        static (PictureFrame frame, out ImageReference? value) =>
        {
            value = frame.Image;
            return value is not null;
        },
        null);

    private static readonly ResolutionChain<PictureFrame, Uri?> s_link = ResolutionChain.Create<PictureFrame, PictureFrame, Uri?>(
        "link",
        s_pictureOnly,
        static (PictureFrame frame, [MaybeNullWhen(false)] out Uri? value) =>
        {
            value = frame.Fill.Blip.Link;
            return value is not null;
        },
        null);

    private static readonly ResolutionChain<PictureFrame, RelativeRect> s_crop = ResolutionChain.Create(
        "crop",
        s_pictureOnly,
        ResolutionChain.Nullable(static (PictureFrame frame) => frame.Fill.SourceRect),
        RelativeRect.None);

    private static readonly ResolutionChain<PictureFrame, PictureFillMode> s_fillMode = ResolutionChain.Create(
        "fillMode",
        s_pictureOnly,
        ResolutionChain.Reference(static (PictureFrame frame) => frame.Fill.Mode),
        new StretchMode(RelativeRect.None));

    // The outline and the effects have the level of the picture only until the chains of chapter 10 exist (S10.05), which add the placeholders, p:style and the theme.
    private static readonly ResolutionChain<PictureFrame, LineProperties?> s_outline = ResolutionChain.Create<PictureFrame, PictureFrame, LineProperties?>(
        "outline",
        s_pictureOnly,
        static (PictureFrame frame, [MaybeNullWhen(false)] out LineProperties? value) =>
        {
            value = frame.FormatOrNull?.Line;
            return value is not null;
        },
        null);

    private static readonly ResolutionChain<PictureFrame, EffectProperties?> s_effects = ResolutionChain.Create<PictureFrame, PictureFrame, EffectProperties?>(
        "effects",
        s_pictureOnly,
        static (PictureFrame frame, [MaybeNullWhen(false)] out EffectProperties? value) =>
        {
            value = frame.FormatOrNull?.Effects;
            return value is not null;
        },
        null);

    private readonly EffectiveFrameResolver _frames;
    private readonly EffectiveGeometryResolver _geometries;
    private readonly EffectiveGroup<PictureFrame, EffectivePicture> _picture;

    /// <summary>Initializes a resolver.</summary>
    /// <param name="frames">The resolver of the frame.</param>
    /// <param name="geometries">The resolver of the geometry.</param>
    internal EffectivePictureResolver(EffectiveFrameResolver frames, EffectiveGeometryResolver geometries)
    {
        _frames = frames;
        _geometries = geometries;
        _picture = new EffectiveGroup<PictureFrame, EffectivePicture>("picture", Resolve);
    }

    /// <summary>Gets the resolver over the placeholder chain of the model, which <see cref="PictureFrame.GetEffective"/> uses.</summary>
    public static EffectivePictureResolver Default { get; } = new(EffectiveFrameResolver.Default, EffectiveGeometryResolver.Default);

    /// <summary>Returns the effective values of a picture, from the cache when they are current; resolving them may report PS1415.</summary>
    /// <param name="frame">The picture.</param>
    /// <returns>The snapshot.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="frame"/> is <see langword="null"/>.</exception>
    public EffectivePicture Get(PictureFrame frame)
    {
        return _picture.Get(frame);
    }

    private static void ReportNoSize(PictureFrame frame)
    {
        if (frame.Presentation?.EditDiagnostics is not { } reporter || !reporter.IsEnabled(DiagnosticDescriptors.PictureValueClamped))
        {
            return;
        }

        string? elementRef = HyperlinkQuery.FormatRef(frame);
        reporter.Report(
            DiagnosticDescriptors.PictureValueClamped,
            deduplicationKey: "PS1415:transform:" + (elementRef ?? frame.DiagnosticName),
            elementRef: elementRef);
    }

    private EffectivePicture Resolve(PictureFrame frame)
    {
        // The last level of the transform is "none": a frame without size, which shows nothing (spec 14 section 6.3).
        if (_frames.Extent.Resolve(frame).Source == SourceLevel.BuiltInDefault)
        {
            ReportNoSize(frame);
        }

        return new EffectivePicture
        {
            Image = s_image.Resolve(frame),
            Link = s_link.Resolve(frame),
            Crop = s_crop.Resolve(frame),
            FillMode = s_fillMode.Resolve(frame),
            Geometry = _geometries.Get(frame),
            Transform = _frames.Get(frame),
            Outline = s_outline.Resolve(frame),
            Effects = s_effects.Resolve(frame),
        };
    }
}
