// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using PowerSharp.Primitives;

namespace PowerSharp;

/// <summary>
/// Options of <c>Presentation.Inspect</c> (spec 01 section 5, spec 07 section 3.4).
/// </summary>
/// <remarks>
/// The record is immutable; change a copy with a <c>with</c> expression. It has no members yet: the password and the
/// limits of an inspection (FR-DOM-308) are added with the per-format inspectors of T07.15.04.
/// </remarks>
public sealed record InspectOptions : OptionsBase
{
    /// <inheritdoc/>
    public override void Validate()
    {
    }
}
