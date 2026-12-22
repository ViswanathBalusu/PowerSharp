// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using PowerSharp.Primitives.Colors;

namespace PowerSharp.Themes;

/// <summary>A reference into one list of the style matrix of the theme (<c>a:lnRef</c>, <c>a:fillRef</c>, <c>a:effectRef</c>; spec 08 section 3.3, FR-THM-140).</summary>
/// <param name="Index">The index of the style: 0 for none, 1 for the first; 1001 and above select a background fill (section 6.4).</param>
/// <param name="Color">The color that <c>phClr</c> in the style takes, or <see langword="null"/> when the reference has none.</param>
public readonly record struct StyleMatrixReference(int Index, ColorSpec? Color);
