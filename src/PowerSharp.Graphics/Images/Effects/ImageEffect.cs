// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

namespace PowerSharp.Graphics.Images.Effects;

/// <summary>
/// One image effect of the chain of an <see cref="ImageResource"/> (spec 03 section 4.6, FR-DLS-052): the base of the sealed records
/// that story T03.06.02 adds, one per DrawingML blip effect.
/// </summary>
/// <remarks>
/// The constructor of the base record is not accessible outside this assembly, so the set of effects is fixed. An effect is immutable
/// and compares by value.
/// </remarks>
[ModelHierarchy]
public abstract record ImageEffect
{
    private protected ImageEffect()
    {
    }
}
