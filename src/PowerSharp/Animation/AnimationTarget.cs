// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

namespace PowerSharp.Animation;

/// <summary>
/// What a behavior or a media node animates (<c>p:tgtEl</c>, spec 20 section 3.5, FR-ANI-090, FR-ANI-091, SR-ANI-080): the slide, a
/// shape, an ink shape or a sound. The kinds are the choices of the schema, so only the model of this library derives from this type.
/// </summary>
/// <remarks>The kinds and the sub-targets of a shape are added by T20.06.01; until then no value of this type can be created.</remarks>
[ModelHierarchy]
public abstract record AnimationTarget
{
    private protected AnimationTarget()
    {
    }
}
