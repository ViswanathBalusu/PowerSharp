// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using PowerSharp.Formatting;
using PowerSharp.RichText;

namespace PowerSharp.SmartArt;

/// <summary>The 3D of a shape of a diagram (spec 18 section 6.5, FR-SMA-114).</summary>
/// <param name="Scene">The scene: that of the whole diagram, or that of the label for a shape with <c>coherent3DOff</c>.</param>
/// <param name="Shape">The shape 3D of the label.</param>
/// <param name="Text">The text 3D of the label.</param>
internal readonly record struct SmartArtScene(Scene3D? Scene, Shape3D? Shape, Text3DSpec? Text);

/// <summary>Applies the 3D of a quick style to the shapes of its labels, with one scene for the whole diagram.</summary>
internal static class SmartArtSceneResolver
{
    private static readonly Shape3D s_flat = new(null, null, null, null, null, null, null, null);

    /// <summary>Gets the 3D of a shape.</summary>
    /// <param name="definition">The quick style, or <see langword="null"/>.</param>
    /// <param name="label">The label of the shape in it, or <see langword="null"/>.</param>
    /// <param name="point">The presentation point of the shape.</param>
    /// <returns>What the quick style gives; every member can be <see langword="null"/>.</returns>
    internal static SmartArtScene Resolve(QuickStyleDefinition? definition, QuickStyleLabel? label, SmartArtPoint point)
    {
        // The shared scene is that of the definition; a definition without one shares the scene of its first node label.
        Scene3D? scene = point.PropertySet?.Coherent3DOff == true ? label?.Scene : definition?.Scene ?? definition?.GetLabel("node0")?.Scene ?? label?.Scene;
        // An sp3d without content, as most labels have it, is no 3D; PowerPoint writes none into the drawing.
        return new SmartArtScene(scene, label?.Shape3D == s_flat ? null : label?.Shape3D, label?.TextProperties);
    }
}
