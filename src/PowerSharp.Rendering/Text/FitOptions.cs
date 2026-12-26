// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using PowerSharp.Primitives;
using PowerSharp.Text.Fonts;

namespace PowerSharp.Rendering.Text;

/// <summary>The options for the largest font size at which text fits (chapter 12 section 3.5, FR-LYT-267).</summary>
public sealed record FitOptions
{
    private static readonly Length s_smallest = Length.FromPoints(1);
    private static readonly Length s_largest = Length.FromPoints(4000);

    private readonly Length _minFontSize = s_smallest;
    private readonly Length _maxFontSize = Length.FromPoints(400);

    /// <summary>Gets the default options.</summary>
    public static FitOptions Default { get; } = new();

    /// <summary>Gets the fonts, or <see langword="null"/> for those that the presentation was loaded with (<see cref="LoadOptions.Fonts"/>).</summary>
    public IFontProvider? Fonts { get; init; }

    /// <summary>Gets the smallest size that is tried; 1 pt by default.</summary>
    /// <exception cref="ArgumentOutOfRangeException">The value is not between 1 pt and 4000 pt.</exception>
    public Length MinFontSize
    {
        get => _minFontSize;
        init => _minFontSize = Check(value, nameof(MinFontSize));
    }

    /// <summary>Gets the largest size that is tried; 400 pt by default.</summary>
    /// <exception cref="ArgumentOutOfRangeException">The value is not between 1 pt and 4000 pt.</exception>
    public Length MaxFontSize
    {
        get => _maxFontSize;
        init => _maxFontSize = Check(value, nameof(MaxFontSize));
    }

    private static Length Check(Length value, string name)
    {
        return value >= s_smallest && value <= s_largest ? value : throw new ArgumentOutOfRangeException(name, value, "A font size is between 1 pt and 4000 pt.");
    }
}
