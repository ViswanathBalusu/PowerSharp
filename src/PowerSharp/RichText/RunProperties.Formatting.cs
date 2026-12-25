// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using PowerSharp.Formats.Pptx;
using PowerSharp.Formats.Pptx.Text;
using PowerSharp.Formatting;
using PowerSharp.Pictures;

namespace PowerSharp.RichText;

/// <content>The fill, outline, effects and underline formatting (spec 11 FR-TXT-086, FR-TXT-088, SR-TXT-097).</content>
public sealed partial class RunProperties
{

    /// <summary>Gets or sets the fill of the text (<c>a:solidFill</c>, <c>a:gradFill</c>, <c>a:blipFill</c>, <c>a:pattFill</c>, <c>a:grpFill</c> or <c>a:noFill</c>), or <see langword="null"/> to inherit it.</summary>
    public Fill? Fill
    {
        get => _bag.Fill;
        set
        {
            if (_bag.FormattingDetails is { Fill: not null } details && value?.GetType() != _bag.Fill?.GetType())
            {
                SetFormattingDetails(details with { Fill = null });
            }

            RemoveKept("noFill", "solidFill", "gradFill", "blipFill", "pattFill", "grpFill");
            Store(_bag.WithFill(value));
        }
    }

    /// <summary>Gets or sets the outline of the text (<c>a:ln</c>), or <see langword="null"/> to inherit it.</summary>
    public LineProperties? Outline
    {
        get => _bag.Outline;
        set
        {
            if (value is null && _bag.FormattingDetails is { Outline: not null } details)
            {
                SetFormattingDetails(details with { Outline = null });
            }

            RemoveKept("ln");
            Store(_bag.WithOutline(value));
        }
    }

    /// <summary>Gets or sets the effects of the text (<c>a:effectLst</c> or <c>a:effectDag</c>), or <see langword="null"/> to inherit them. An empty list declares that there are none.</summary>
    public EffectProperties? Effects
    {
        get => _bag.Effects;
        set
        {
            if (value is not EffectList && _bag.FormattingDetails is { Effects: not null } details)
            {
                SetFormattingDetails(details with { Effects = null });
            }

            RemoveKept("effectLst", "effectDag");
            Store(_bag.WithEffects(value));
        }
    }

    /// <summary>Gets or sets the line of the underline (<c>a:uLnTx</c> or <c>a:uLn</c>), or <see langword="null"/> to inherit it. It has an effect only with an <see cref="Underline"/>.</summary>
    public UnderlineLine? UnderlineLine
    {
        get => _bag.UnderlineLine;
        set
        {
            if (value is not UnderlineLine.Explicit && _bag.FormattingDetails is { UnderlineLine: not null } details)
            {
                SetFormattingDetails(details with { UnderlineLine = null });
            }

            RemoveKept("uLn", "uLnTx");
            Store(_bag.WithUnderlineLine(value));
        }
    }

    /// <summary>Gets or sets the fill of the underline (<c>a:uFillTx</c> or <c>a:uFill</c>), or <see langword="null"/> to inherit it. It has an effect only with an <see cref="Underline"/>.</summary>
    public UnderlineFill? UnderlineFill
    {
        get => _bag.UnderlineFill;
        set
        {
            if (_bag.FormattingDetails is { UnderlineFill: not null } details
                && (value as UnderlineFill.Explicit)?.Fill.GetType() != (_bag.UnderlineFill as UnderlineFill.Explicit)?.Fill.GetType())
            {
                SetFormattingDetails(details with { UnderlineFill = null });
            }

            RemoveKept("uFill", "uFillTx");
            Store(_bag.WithUnderlineFill(value));
        }
    }

    /// <summary>Gets what the file had beyond the records of the five members, or <see langword="null"/>.</summary>
    internal RunFormattingDetails? FormattingDetails => _bag.FormattingDetails;

    internal void SetFormattingDetails(RunFormattingDetails? details)
    {
        Store(_bag.WithFormattingDetails(details));
    }

    /// <summary>Copies the five members of other properties, with what the file had beyond them.</summary>
    /// <param name="source">The properties to copy from.</param>
    /// <param name="image">Gives the images of another presentation, or <see langword="null"/> to keep the images.</param>
    internal void CopyFormattingFrom(RunProperties source, Func<ImageReference, ImageReference?>? image)
    {
        Fill = MapFill(source._bag.Fill, image);
        Outline = source._bag.Outline;
        Effects = MapEffects(source._bag.Effects, image);
        UnderlineLine = source._bag.UnderlineLine;
        UnderlineFill = MapUnderline(source._bag.UnderlineFill, image);
        SetFormattingDetails(source._bag.FormattingDetails);
    }

    // An image without a counterpart takes the fill, or the effects, with it.
    internal static Fill? MapFill(Fill? fill, Func<ImageReference, ImageReference?>? image)
    {
        return fill is null || image is null ? fill : ImageHandles.Map(fill, image);
    }

    internal static EffectProperties? MapEffects(EffectProperties? effects, Func<ImageReference, ImageReference?>? image)
    {
        return effects is null || image is null ? effects : ImageHandles.Map(effects, image);
    }

    private static UnderlineFill? MapUnderline(UnderlineFill? fill, Func<ImageReference, ImageReference?>? image)
    {
        return fill is UnderlineFill.Explicit { Fill: PictureFill own } ? MapFill(own, image) is { } mapped ? new UnderlineFill.Explicit(mapped) : null : fill;
    }

    private void MapFormattingImages(Func<ImageReference, ImageReference?> image)
    {
        _bag = _bag.WithFill(MapFill(_bag.Fill, image)).WithEffects(MapEffects(_bag.Effects, image)).WithUnderlineFill(MapUnderline(_bag.UnderlineFill, image));
    }

    // A reader without a part for the images keeps an element that names one as raw XML; it goes when the member it stands for is set.
    private void RemoveKept(params ReadOnlySpan<string> localNames)
    {
        if (PreservedOrNull is not { Count: > 0 } preserved)
        {
            return;
        }

        for (int i = preserved.Count - 1; i >= 0; i--)
        {
            PreservedPayload payload = preserved[i];
            if (payload.Kind == PreservedKind.Element
                && string.Equals(payload.NamespaceUri, PptxNames.DrawingMl, StringComparison.Ordinal)
                && localNames.Contains(payload.LocalName))
            {
                preserved.RemoveAt(i);
            }
        }
    }
}
