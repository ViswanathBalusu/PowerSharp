// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System.Collections.Generic;

namespace PowerSharp.Objects;

/// <summary>What the scene description of a glTF 2.0 model says about it (spec 15 section 3.2, FR-MED-202).</summary>
/// <param name="Generator">The tool that made the model (<c>asset.generator</c>), or <see langword="null"/>.</param>
/// <param name="Meshes">The number of meshes.</param>
/// <param name="Nodes">The number of nodes.</param>
/// <param name="Materials">The number of materials.</param>
/// <param name="Animations">The number of animations.</param>
/// <param name="Images">The number of images.</param>
/// <param name="ExtensionsUsed">The glTF extensions that the model uses.</param>
/// <param name="ExtensionsRequired">The glTF extensions without which the model cannot be shown.</param>
/// <param name="Bounds">The box around the default scene, or <see langword="null"/> when the model does not state it.</param>
public sealed record Model3DInfo(
    string? Generator,
    int Meshes,
    int Nodes,
    int Materials,
    int Animations,
    int Images,
    IReadOnlyList<string> ExtensionsUsed,
    IReadOnlyList<string> ExtensionsRequired,
    Box3D? Bounds)
{
    /// <summary>Gets the information of a model that is not valid or over the limits.</summary>
    internal static Model3DInfo Empty { get; } = new(null, 0, 0, 0, 0, 0, [], [], null);
}

/// <summary>A box along the axes of a 3D scene, in the units of the scene (metres in glTF).</summary>
/// <param name="MinX">The smallest x.</param>
/// <param name="MinY">The smallest y.</param>
/// <param name="MinZ">The smallest z.</param>
/// <param name="MaxX">The largest x.</param>
/// <param name="MaxY">The largest y.</param>
/// <param name="MaxZ">The largest z.</param>
public readonly record struct Box3D(double MinX, double MinY, double MinZ, double MaxX, double MaxY, double MaxZ);
