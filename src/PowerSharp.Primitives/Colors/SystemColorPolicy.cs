// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System.Collections.Generic;

namespace PowerSharp.Primitives.Colors;

/// <summary>
/// How a system color (<c>a:sysClr</c>) becomes an RGB value when it is resolved (FR-CORE-194): the <c>lastClr</c> a producer
/// recorded, a caller's override, or the built-in table of spec 04 section 6.11. The library never asks the operating system.
/// </summary>
/// <param name="PreferLastColor">
/// <see langword="true"/> (the default) to use the <c>lastClr</c> of the spec when it has one; <see langword="false"/> to ignore it
/// and use the override or the built-in table.
/// </param>
/// <param name="Overrides">
/// The RGB value to use for individual system colors in place of the built-in table, or <see langword="null"/> for none. A system
/// color with an override resolves to it whenever <c>lastClr</c> is not used.
/// </param>
public sealed record SystemColorPolicy(bool PreferLastColor = true, IReadOnlyDictionary<SystemColor, Rgb24>? Overrides = null)
{
    /// <summary>Gets the default policy: prefer <c>lastClr</c>, no overrides.</summary>
    public static SystemColorPolicy Default { get; } = new SystemColorPolicy();
}
