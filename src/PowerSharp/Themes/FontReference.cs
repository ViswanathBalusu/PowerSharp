// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using PowerSharp.Primitives.Colors;

namespace PowerSharp.Themes;

/// <summary>The font reference of a shape style (<c>a:fontRef</c>; spec 08 section 3.3, FR-THM-140, FR-THM-144).</summary>
/// <param name="Collection">The theme font collection that text of the shape takes by default.</param>
/// <param name="Color">The default text color, or <see langword="null"/> when the reference has none.</param>
public readonly record struct FontReference(ThemeFontCollectionIndex Collection, ColorSpec? Color);
