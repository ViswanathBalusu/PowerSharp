// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using PowerSharp.Graphics.Building;
using PowerSharp.Graphics.Paths;
using PowerSharp.Graphics.Resources;

namespace PowerSharp.Rendering.Scene;

/// <summary>Draws lines that lie inside of closed paths (FR-SCN-103, RR-SCN-003, spec 24 section 6.5.4).</summary>
internal static class InsetStrokeEmitter
{
    /// <summary>Tells whether every subpath is closed, so that the path has an inside to clip to.</summary>
    internal static bool CanClip(Path path)
    {
        ReadOnlySpan<PathVerb> verbs = path.Verbs;
        for (int i = 0; i < verbs.Length; i++)
        {
            bool isLast = i + 1 == verbs.Length || verbs[i + 1] == PathVerb.MoveTo;
            if (isLast && verbs[i] != PathVerb.Close)
            {
                return false;
            }
        }

        return !verbs.IsEmpty;
    }

    /// <summary>Strokes a closed path at twice the width inside a clip to its interior.</summary>
    internal static void Emit(DisplayListBuilder builder, Path path, StrokeStyle style, PaintId paint, FillRule fillRule)
    {
        PathId id = builder.AddPath(path);
        using BuilderScope clip = builder.Clip(id, fillRule, antialias: true);
        builder.StrokePath(id, builder.AddStroke(StrokeStyleMapper.WithWidth(style, 2 * style.Width)), paint);
    }
}
