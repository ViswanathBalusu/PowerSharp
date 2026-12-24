// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using PowerSharp.Primitives;

namespace PowerSharp.Agents;

/// <summary>
/// How much of the thread and of the deck goes to the model with each call (spec 41 section 6.5, FR-AGT-506). The tokens are estimates of
/// <see cref="PowerSharp.Ai.ToolsetOptions.Tokens"/>.
/// </summary>
public sealed record ContextBudget : OptionsBase
{
    /// <summary>The default of <see cref="MaxContextTokens"/>.</summary>
    public const int DefaultMaxContextTokens = 128_000;

    /// <summary>The default of <see cref="HistoryShare"/>.</summary>
    public const double DefaultHistoryShare = 0.6;

    /// <summary>The default of <see cref="OutlineTokens"/>.</summary>
    public const int DefaultOutlineTokens = 2_000;

    /// <summary>The default of <see cref="CurrentSlideTokens"/>.</summary>
    public const int DefaultCurrentSlideTokens = 1_500;

    /// <summary>The default of <see cref="ClientContextTokens"/>.</summary>
    public const int DefaultClientContextTokens = 2_000;

    /// <summary>The default of <see cref="AttachmentTokens"/>.</summary>
    public const int DefaultAttachmentTokens = 16_000;

    /// <summary>The default of <see cref="MaxAttachedImages"/>.</summary>
    public const int DefaultMaxAttachedImages = 8;

    /// <summary>Gets the defaults.</summary>
    public static ContextBudget Default { get; } = new();

    /// <summary>Gets how many tokens the model can read at once.</summary>
    public int MaxContextTokens { get; init; } = DefaultMaxContextTokens;

    /// <summary>Gets the share of <see cref="MaxContextTokens"/> that the messages of the thread may take, above 0 and at most 1. When they take more, the host leaves out the oldest.</summary>
    public double HistoryShare { get; init; } = DefaultHistoryShare;

    /// <summary>Gets the most tokens of the outline of the deck.</summary>
    public int OutlineTokens { get; init; } = DefaultOutlineTokens;

    /// <summary>Gets the most tokens of the slide that the person looks at.</summary>
    public int CurrentSlideTokens { get; init; } = DefaultCurrentSlideTokens;

    /// <summary>
    /// Gets the most tokens of <see cref="RunRequest.Context"/> (FR-AGT-220). An entry that does not fit is left out whole, and the model is told how many were.
    /// </summary>
    public int ClientContextTokens { get; init; } = DefaultClientContextTokens;

    /// <summary>
    /// Gets the most tokens of all texts together that a person sends as files with a message (FR-AGT-165). They never take more than half of what the messages of the thread leave
    /// of <see cref="MaxContextTokens"/>. The model gets the beginning of a text that is longer.
    /// </summary>
    public int AttachmentTokens { get; init; } = DefaultAttachmentTokens;

    /// <summary>Gets how many of the pictures that a person sends with a message the model sees, each within the budget of <see cref="PowerSharp.Rendering.Vision.VisionRenderOptions"/>.</summary>
    public int MaxAttachedImages { get; init; } = DefaultMaxAttachedImages;

    internal long AttachmentBudget => Math.Min(AttachmentTokens, (MaxContextTokens - HistoryTokens) / 2);

    internal long HistoryTokens => (long)(MaxContextTokens * HistoryShare);

    /// <inheritdoc/>
    public override void Validate()
    {
        RequireAtLeast(MaxContextTokens, 1_024, nameof(MaxContextTokens));
        if (!(HistoryShare > 0 && HistoryShare <= 1))
        {
            ThrowInvalid(nameof(HistoryShare), "The share is above 0 and at most 1.");
        }

        RequireAtLeast(OutlineTokens, 256, nameof(OutlineTokens));
        RequireAtLeast(CurrentSlideTokens, 256, nameof(CurrentSlideTokens));
        RequireAtLeast(ClientContextTokens, 0, nameof(ClientContextTokens));
        RequireAtLeast(AttachmentTokens, 0, nameof(AttachmentTokens));
        RequireAtLeast(MaxAttachedImages, 0, nameof(MaxAttachedImages));
    }
}
