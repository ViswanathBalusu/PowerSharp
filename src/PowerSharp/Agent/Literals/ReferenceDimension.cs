// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using PowerSharp.Primitives;

namespace PowerSharp.AgentInterface.Operations;

/// <summary>
/// The dimension that an operation declares for a percent length (spec 04 section 6.13, FR-CORE-322), such as the slide width for
/// <c>x</c> and widths. A member that declares none takes no percent.
/// </summary>
/// <param name="Value">The dimension, or <see langword="null"/> when the member takes no percent.</param>
internal readonly record struct ReferenceDimension(Length? Value)
{
    /// <summary>Gets the declaration of a member that takes no percent.</summary>
    internal static ReferenceDimension None => default;

    /// <summary>Declares the dimension of a percent.</summary>
    /// <param name="length">The dimension.</param>
    /// <returns>The declaration.</returns>
    internal static ReferenceDimension Of(Length length)
    {
        return new ReferenceDimension(length);
    }
}
