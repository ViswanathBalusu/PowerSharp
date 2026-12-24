// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Collections.Frozen;
using System.Collections.Generic;
using PowerSharp.Primitives;

namespace PowerSharp.Agents;

/// <summary>Which changes of a run a person has to approve, from the least strict mode to the strictest (FR-AGT-134).</summary>
public enum ApprovalMode
{
    /// <summary>No change needs an approval.</summary>
    None = 0,

    /// <summary>A change needs an approval when its dry run shows a large or far-reaching effect, or an effect outside the deck.</summary>
    Impact = 1,

    /// <summary>Every change needs an approval.</summary>
    Always = 2,
}

/// <summary>
/// When a run has to ask a person before it changes the deck (spec 41 sections 4.6 and 6.4). The host decides by it from a dry run; a model can neither read
/// nor change it.
/// </summary>
public sealed record ApprovalPolicy : OptionsBase
{
    /// <summary>The default of <see cref="MaxDeletedElements"/>.</summary>
    public const int DefaultMaxDeletedElements = 10;

    /// <summary>The default of <see cref="MaxChangedSlides"/>.</summary>
    public const int DefaultMaxChangedSlides = 5;

    /// <summary>The default of <see cref="MaxPreviewSlides"/>.</summary>
    public const int DefaultMaxPreviewSlides = 6;

    /// <summary>The largest value of <see cref="MaxPreviewSlides"/>. The pictures stay in memory while the question is open.</summary>
    public const int LargestMaxPreviewSlides = 50;

    /// <summary>Gets the defaults: <see cref="ApprovalMode.Impact"/> on every channel.</summary>
    public static ApprovalPolicy Default { get; } = new();

    /// <summary>Gets the mode of the channels that <see cref="ChannelModes"/> does not name.</summary>
    public ApprovalMode Mode { get; init; } = ApprovalMode.Impact;

    /// <summary>
    /// Gets the channels with a stricter mode than <see cref="Mode"/>. A channel cannot have a less strict one. The value is a copy that no caller can change.
    /// </summary>
    public IReadOnlyDictionary<ChangeChannel, ApprovalMode> ChannelModes
    {
        get;
        init => field = value?.ToFrozenDictionary()!;
    } = FrozenDictionary<ChangeChannel, ApprovalMode>.Empty;

    /// <summary>Gets how many elements a call may delete without an approval under <see cref="ApprovalMode.Impact"/>. Deleting a slide always needs one.</summary>
    public int MaxDeletedElements { get; init; } = DefaultMaxDeletedElements;

    /// <summary>Gets how many slides a call may change without an approval under <see cref="ApprovalMode.Impact"/>.</summary>
    public int MaxChangedSlides { get; init; } = DefaultMaxChangedSlides;

    /// <summary>
    /// Gets of how many slides an approval shows pictures before and after the change (RR-AGT-005). <see cref="ApprovalPayload.MoreSlidesWithoutPreview"/> counts the others.
    /// With 0 there are none.
    /// </summary>
    public int MaxPreviewSlides { get; init; } = DefaultMaxPreviewSlides;

    /// <summary>Gets whether a person reviews the outline before a deck is built from it (FR-AGT-138). The default is <see langword="true"/>.</summary>
    public bool ReviewOutline { get; init; } = true;

    /// <summary>Gets the mode that holds for a channel.</summary>
    /// <param name="channel">The channel of the run.</param>
    /// <returns>The stricter one of <see cref="Mode"/> and the mode of the channel.</returns>
    public ApprovalMode ModeFor(ChangeChannel channel)
    {
        return ChannelModes.TryGetValue(channel, out ApprovalMode mode) && mode > Mode ? mode : Mode;
    }

    /// <inheritdoc/>
    public override void Validate()
    {
        if (!Enum.IsDefined(Mode))
        {
            ThrowInvalid(nameof(Mode), "Mode is not a defined value.");
        }

        RequireNotNull(ChannelModes, nameof(ChannelModes));
        foreach ((ChangeChannel channel, ApprovalMode mode) in ChannelModes)
        {
            if (!Enum.IsDefined(channel) || !Enum.IsDefined(mode))
            {
                ThrowInvalid(nameof(ChannelModes), "ChannelModes has a channel or a mode that is not a defined value.");
            }

            if (mode < Mode)
            {
                ThrowInvalid(nameof(ChannelModes), "The mode of a channel can only be stricter than Mode.");
            }
        }

        RequireAtLeast(MaxDeletedElements, 0, nameof(MaxDeletedElements));
        RequireAtLeast(MaxChangedSlides, 0, nameof(MaxChangedSlides));
        RequireAtLeast(MaxPreviewSlides, 0, nameof(MaxPreviewSlides));
        if (MaxPreviewSlides > LargestMaxPreviewSlides)
        {
            ThrowInvalid(nameof(MaxPreviewSlides), "MaxPreviewSlides is larger than LargestMaxPreviewSlides.");
        }
    }
}
