// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

namespace PowerSharp.Primitives.Colors;

/// <summary>
/// What <see cref="ColorResolver"/> needs from the place a color is used in: the color a scheme slot stands for and the policy
/// for system colors (FR-CORE-191, FR-CORE-194). The theme resolver of chapter 08 implements it, as do the fakes of tests.
/// </summary>
/// <remarks>
/// The resolver treats a context as a pure function: the same slot must give an equal spec for as long as a resolution runs,
/// which is what makes the cycle detection of FR-CORE-192 sound and the result bit-identical (FR-CORE-197). An implementation
/// must not query the operating system.
/// </remarks>
public interface IColorContext
{
    /// <summary>Gets the policy that decides how system colors resolve (FR-CORE-194).</summary>
    SystemColorPolicy SystemColors { get; }

    /// <summary>Gets the spec a scheme slot stands for, after the color map of the element has been applied.</summary>
    /// <param name="slot">The slot. <see cref="SchemeColor.PlaceholderColor"/> asks for the style color in scope (<c>phClr</c>).</param>
    /// <returns>
    /// The spec of the slot, which the resolver resolves recursively with its own transforms (FR-CORE-191), or
    /// <see langword="null"/> when the context has no color for the slot.
    /// </returns>
    ColorSpec? GetSchemeColor(SchemeColor slot);
}
