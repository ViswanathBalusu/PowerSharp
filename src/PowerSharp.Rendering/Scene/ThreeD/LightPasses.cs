// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Collections.Generic;
using System.Numerics;
using PowerSharp.Graphics.Building;
using PowerSharp.Graphics.Layers;
using PowerSharp.Primitives.Colors;

namespace PowerSharp.Rendering.Scene;

/// <summary>
/// The light on a front that is not drawn in lit colors, as a gradient or a picture: three layers with blend modes above what is drawn as usual into an isolated layer (spec 10 section 6.15).
/// </summary>
internal static class LightPasses
{
    /// <summary>Tells whether what is lit has to be in a layer of its own, because its material is not opaque.</summary>
    internal static bool IsTranslucent(MaterialShading shading)
    {
        return shading.Facing.Opacity < 1 || shading.HasOpacityOfSides;
    }

    /// <summary>Gets the layer that what is lit is drawn into, with the opacity of the material.</summary>
    /// <param name="builder">The builder.</param>
    /// <param name="shading">The light and the material.</param>
    /// <param name="shaders">The front, or its separate parts.</param>
    /// <param name="transform">The matrix from the space of the front to the current space.</param>
    internal static LayerParams GetLayer(DisplayListBuilder builder, MaterialShading shading, IReadOnlyList<BevelShader> shaders, Matrix3x2 transform)
    {
        if (!shading.HasOpacityOfSides)
        {
            return new LayerParams(shading.Facing.Opacity, isolated: true);
        }

        DisplayListBuilder mask = builder.BeginSubList();
        using (mask.Transform(transform))
        {
            foreach (BevelShader shader in shaders)
            {
                shader.Draw(mask, static light => light.Mask, null);
            }
        }

        return new LayerParams(1, isolated: true, mask: SoftMask.CreateLuminosity(mask.EndSubList()));
    }

    /// <summary>Draws the light. The space of the front is current.</summary>
    internal static void Draw(DisplayListBuilder builder, BevelShader shader)
    {
        DrawPass(builder, shader, BlendMode.Multiply, static light => light.Multiply, new ColorF(1, 1, 1, 1));
        DrawPass(builder, shader, BlendMode.ColorDodge, static light => light.Dodge, new ColorF(0, 0, 0, 1));
        DrawPass(builder, shader, BlendMode.Screen, static light => light.Screen, new ColorF(0, 0, 0, 1));
    }

    private static void DrawPass(DisplayListBuilder builder, BevelShader shader, BlendMode blend, Func<SurfaceLight, ColorF> colorOf, ColorF neutral)
    {
        if (!shader.IsVisible(colorOf, neutral))
        {
            return;
        }

        // The light falls on what is drawn, not on the holes and the transparent parts of a picture.
        using BuilderScope layer = builder.Layer(new LayerParams(1, blend, isolated: true, composite: CompositeOperator.SourceAtop));
        shader.Draw(builder, colorOf, null);
    }
}
