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
    private Fill? _fill;
    private LineProperties? _outline;
    private EffectProperties? _effects;
    private UnderlineLine? _underlineLine;
    private UnderlineFill? _underlineFill;

    // What the file had beyond the records; the details of a member go when the member is removed or changes its kind.
    private RunFormattingDetails? _formattingDetails;

    /// <summary>Gets or sets the fill of the text (<c>a:solidFill</c>, <c>a:gradFill</c>, <c>a:blipFill</c>, <c>a:pattFill</c>, <c>a:grpFill</c> or <c>a:noFill</c>), or <see langword="null"/> to inherit it.</summary>
    public Fill? Fill
    {
        get => _fill;
        set
        {
            if (_formattingDetails is { Fill: not null } details && value?.GetType() != _fill?.GetType())
            {
                SetFormattingDetails(details with { Fill = null });
            }

            RemoveKept("noFill", "solidFill", "gradFill", "blipFill", "pattFill", "grpFill");
            _ = ModelProperty.Set(this, ref _fill, value);
        }
    }

    /// <summary>Gets or sets the outline of the text (<c>a:ln</c>), or <see langword="null"/> to inherit it.</summary>
    public LineProperties? Outline
    {
        get => _outline;
        set
        {
            if (value is null && _formattingDetails is { Outline: not null } details)
            {
                SetFormattingDetails(details with { Outline = null });
            }

            RemoveKept("ln");
            _ = ModelProperty.Set(this, ref _outline, value);
        }
    }

    /// <summary>Gets or sets the effects of the text (<c>a:effectLst</c> or <c>a:effectDag</c>), or <see langword="null"/> to inherit them. An empty list declares that there are none.</summary>
    public EffectProperties? Effects
    {
        get => _effects;
        set
        {
            if (value is not EffectList && _formattingDetails is { Effects: not null } details)
            {
                SetFormattingDetails(details with { Effects = null });
            }

            RemoveKept("effectLst", "effectDag");
            _ = ModelProperty.Set(this, ref _effects, value);
        }
    }

    /// <summary>Gets or sets the line of the underline (<c>a:uLnTx</c> or <c>a:uLn</c>), or <see langword="null"/> to inherit it. It has an effect only with an <see cref="Underline"/>.</summary>
    public UnderlineLine? UnderlineLine
    {
        get => _underlineLine;
        set
        {
            if (value is not UnderlineLine.Explicit && _formattingDetails is { UnderlineLine: not null } details)
            {
                SetFormattingDetails(details with { UnderlineLine = null });
            }

            RemoveKept("uLn", "uLnTx");
            _ = ModelProperty.Set(this, ref _underlineLine, value);
        }
    }

    /// <summary>Gets or sets the fill of the underline (<c>a:uFillTx</c> or <c>a:uFill</c>), or <see langword="null"/> to inherit it. It has an effect only with an <see cref="Underline"/>.</summary>
    public UnderlineFill? UnderlineFill
    {
        get => _underlineFill;
        set
        {
            if (_formattingDetails is { UnderlineFill: not null } details
                && (value as UnderlineFill.Explicit)?.Fill.GetType() != (_underlineFill as UnderlineFill.Explicit)?.Fill.GetType())
            {
                SetFormattingDetails(details with { UnderlineFill = null });
            }

            RemoveKept("uFill", "uFillTx");
            _ = ModelProperty.Set(this, ref _underlineFill, value);
        }
    }

    /// <summary>Gets what the file had beyond the records of the five members, or <see langword="null"/>.</summary>
    internal RunFormattingDetails? FormattingDetails => _formattingDetails;

    internal void SetFormattingDetails(RunFormattingDetails? details)
    {
        _ = ModelProperty.Set(this, ref _formattingDetails, details);
    }

    /// <summary>Copies the five members of other properties, with what the file had beyond them.</summary>
    /// <param name="source">The properties to copy from.</param>
    /// <param name="image">Gives the images of another presentation, or <see langword="null"/> to keep the images.</param>
    internal void CopyFormattingFrom(RunProperties source, Func<ImageReference, ImageReference?>? image)
    {
        Fill = MapFill(source._fill, image);
        Outline = source._outline;
        Effects = MapEffects(source._effects, image);
        UnderlineLine = source._underlineLine;
        UnderlineFill = MapUnderline(source._underlineFill, image);
        SetFormattingDetails(source._formattingDetails);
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
        _fill = MapFill(_fill, image);
        _effects = MapEffects(_effects, image);
        _underlineFill = MapUnderline(_underlineFill, image);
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