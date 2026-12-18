// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using PowerSharp.Primitives;

namespace PowerSharp.Formatting;

/// <summary>
/// One image effect of the ordered chain inside <c>a:blip</c> (spec 10 section 3.3, FR-FMT-052). The 17 sealed effect records
/// (<c>a:alphaBiLevel</c> to <c>a:tint</c>) derive from this closed base in T10.03.04; until then a <see cref="Blip"/> carries an
/// empty chain.
/// </summary>
[ModelHierarchy]
public abstract record ImageEffect
{
    private protected ImageEffect()
    {
    }
}
