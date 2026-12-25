// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

namespace PowerSharp.Rendering;

/// <content>What elements look like instead of how they are declared (spec 24 section 3.3).</content>
public sealed partial record RenderOptions
{
    /// <summary>Gets what elements look like instead of how the presentation declares them (FR-SCN-430), or <see langword="null"/> (the default) for nothing.</summary>
    /// <remarks>
    /// Together with an <see cref="AnimationState"/>, an override of an animated shape applies on top of its state. The frames of a Morph transition show the shapes without overrides.
    /// </remarks>
    public SceneOverrides? Overrides { get; init; }
}
