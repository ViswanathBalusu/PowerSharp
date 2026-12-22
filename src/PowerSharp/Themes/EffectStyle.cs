// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using PowerSharp.Formatting;

namespace PowerSharp.Themes;

/// <summary>One effect style of a theme (<c>a:effectStyle</c>, spec 08 section 3.3, FR-THM-062).</summary>
/// <param name="Effects">The effect list or effect graph, or <see langword="null"/> when the style declares none.</param>
/// <param name="Scene">The scene (<c>a:scene3d</c>), or <see langword="null"/>.</param>
/// <param name="Shape3D">The 3D properties of the shape (<c>a:sp3d</c>), or <see langword="null"/>.</param>
public sealed record EffectStyle(EffectProperties? Effects, Scene3D? Scene, Shape3D? Shape3D);
