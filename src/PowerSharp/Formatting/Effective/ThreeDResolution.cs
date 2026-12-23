// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

namespace PowerSharp.Formatting;

/// <summary>Scene and shape 3D, each as a unit of its own; the style level is the 3D of the effect style (FR-FMT-204).</summary>
internal static class ThreeDResolution
{
    private static readonly ResolutionChain<FormatQuery, Scene3D?> s_scene = FormatResolver.ReferenceChain<Scene3D?>(
        "Scene3D",
        static format => format switch
        {
            ShapeFormat shape => shape.Scene3D,
            GroupFormat group => group.Scene3D,
            _ => null,
        },
        static query => query.StyleEffect?.Scene,
        null);

    private static readonly ResolutionChain<FormatQuery, Shape3D?> s_shape = FormatResolver.ReferenceChain<Shape3D?>(
        "Shape3D",
        static format => (format as ShapeFormat)?.Shape3D,
        static query => query.StyleEffect?.Shape3D,
        null);

    internal static EffectiveValue<Scene3D?> ResolveScene(FormatQuery query)
    {
        return s_scene.Resolve(query);
    }

    internal static EffectiveValue<Shape3D?> ResolveShape(FormatQuery query)
    {
        return s_shape.Resolve(query);
    }

    internal static EffectiveExplanation ExplainScene(FormatQuery query)
    {
        return s_scene.Explain(query);
    }

    internal static EffectiveExplanation ExplainShape(FormatQuery query)
    {
        return s_shape.Explain(query);
    }
}