// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

namespace PowerSharp.Rendering;

/// <summary>How ink is drawn (FR-SCN-234, FR-SCN-362).</summary>
/// <param name="HideInk">Whether every page leaves ink out. The default is <see langword="false"/>.</param>
/// <param name="InterpretMaskAsOpacity">
/// Whether the strokes of a highlighter are drawn over what is below them with their transparency. By default they are multiplied with it, as in PowerPoint, so that
/// dark text stays dark.
/// </param>
/// <remarks>A renderer in <see cref="SceneContributors.Ink"/> finds the second value in <see cref="SceneContext.Options"/>; it is not called while ink is hidden.</remarks>
public sealed record InkRenderOptions(bool HideInk = false, bool InterpretMaskAsOpacity = false)
{
    /// <summary>Gets the options that draw ink as PowerPoint does.</summary>
    public static InkRenderOptions Default { get; } = new();
}
