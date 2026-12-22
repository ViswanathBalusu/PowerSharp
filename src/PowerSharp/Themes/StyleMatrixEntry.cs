// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

namespace PowerSharp.Themes;

/// <summary>An entry of the style matrix that a style reference selects (spec 08 section 6.4).</summary>
/// <param name="Style">The entry as the format scheme holds it, with <c>phClr</c> unresolved, or <see langword="null"/> for no fill, line or effect.</param>
/// <param name="Colors">The context in which the colors of the entry resolve: <c>phClr</c> is the color of the reference.</param>
public readonly record struct StyleMatrixEntry(PreservedPayload? Style, EffectiveTheme Colors);
