// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Linq;
using PowerSharp.Formatting;
using PowerSharp.Primitives;

namespace PowerSharp.Disclosure;

/// <summary>What the visible text that discloses AI-generated content says and where it stands (spec 40 FR-ENH-163, T40.24.04).</summary>
public sealed record DisclosureOptions : OptionsBase
{
    /// <summary>The text unless another one is set.</summary>
    public const string DefaultText = "Contains AI-generated content";

    /// <summary>The most characters of <see cref="Text"/>.</summary>
    public const int MaxTextLength = 500;

    /// <summary>Gets the options with their default values.</summary>
    public static DisclosureOptions Default { get; } = new();

    /// <summary>Gets the text, one line in the language of the audience. The default is <see cref="DefaultText"/>.</summary>
    public string Text { get; init; } = DefaultText;

    /// <summary>Gets the corner, edge or middle of the slide where the text stands. The default is the bottom right corner.</summary>
    public RectAlignment Position { get; init; } = RectAlignment.BottomRight;

    /// <summary>Gets the distance from the edges of the slide, a tenth of an inch unless it is set.</summary>
    public Length Margin { get; init; } = Length.FromInches(0.1);

    /// <summary>Gets the size of the text, 8 points unless it is set.</summary>
    public Length FontSize { get; init; } = Length.FromPoints(8);

    /// <summary>Gets the opacity of the text, 70 percent unless it is set.</summary>
    public Ratio Opacity { get; init; } = Ratio.FromPercent(70);

    /// <inheritdoc/>
    public override void Validate()
    {
        RequireNotNull(Text, nameof(Text));
        if (string.IsNullOrWhiteSpace(Text) || Text.Length > MaxTextLength || Text.Any(char.IsControl))
        {
            ThrowInvalid(nameof(Text), "The text must be one line of 1 to 500 characters.");
        }

        if (!Enum.IsDefined(Position))
        {
            ThrowInvalid(nameof(Position), "The position is not defined.");
        }

        if (Margin < Length.Zero)
        {
            ThrowInvalid(nameof(Margin), "The margin must not be negative.");
        }

        if (FontSize < Length.FromPoints(1) || FontSize > Length.FromPoints(400))
        {
            ThrowInvalid(nameof(FontSize), "The size must be 1 to 400 points.");
        }

        if (Opacity <= Ratio.Zero || Opacity > Ratio.One)
        {
            ThrowInvalid(nameof(Opacity), "The opacity must be more than 0 and at most 100 percent.");
        }
    }
}
