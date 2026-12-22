// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System.Numerics;
using PowerSharp.Graphics.Building;
using PowerSharp.Graphics.Commands;
using PowerSharp.Graphics.Paths;
using PowerSharp.Primitives.Geometry;
using PowerSharp.Text.Layout;

namespace PowerSharp.Rendering.Scene;

/// <summary>Clips text that overflows its shape (FR-SCN-134, spec 24 section 6.6.1).</summary>
internal static class TextClipEmitter
{
    /// <summary>
    /// Pushes the antialiased clip of the layout, which is the text rectangle before the insets on the sides that <c>vertOverflow</c> and
    /// <c>horzOverflow</c> cut. The scope does nothing for text that may overflow.
    /// </summary>
    /// <remarks>The transform of the text frame is current.</remarks>
    internal static BuilderScope Push(DisplayListBuilder builder, TextLayout layout)
    {
        if (layout.Overflow.ClipRectangle is not { } clip)
        {
            return default;
        }

        PathBuilder path = new PathBuilder()
            .MoveTo(new Vector2(clip.Left, clip.Top))
            .LineTo(new Vector2(clip.Right, clip.Top))
            .LineTo(new Vector2(clip.Right, clip.Bottom))
            .LineTo(new Vector2(clip.Left, clip.Bottom))
            .Close();
        return builder.Clip(builder.AddPath(path.ToPath()), FillRule.NonZero);
    }
}
