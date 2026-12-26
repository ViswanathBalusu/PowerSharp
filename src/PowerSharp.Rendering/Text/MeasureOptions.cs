// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using PowerSharp.Text.Fonts;

namespace PowerSharp.Rendering.Text;

/// <summary>The options for measuring and fitting the text of a body (chapter 12 section 3.5).</summary>
public sealed record MeasureOptions
{
    /// <summary>Gets the default options.</summary>
    public static MeasureOptions Default { get; } = new();

    /// <summary>Gets the fonts, or <see langword="null"/> for those that the presentation was loaded with (<see cref="LoadOptions.Fonts"/>).</summary>
    public IFontProvider? Fonts { get; init; }
}
