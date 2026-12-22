// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using PowerSharp.Rendering.Equations;
using PowerSharp.Rendering.Text;

namespace PowerSharp.Rendering.Scene;

/// <summary>
/// What the pages of one session share to save work (spec 24 section 4.10). Every member is thread-safe and bounded, and never changes a result.
/// </summary>
internal sealed class SessionCaches
{
    /// <summary>Gets the layouts of equations.</summary>
    internal MathLayoutCache MathLayouts { get; } = new();

    /// <summary>Gets the layouts of text bodies (FR-LYT-413).</summary>
    internal TextLayoutCache TextLayouts { get; } = new();

    /// <summary>Gets the linked pictures that were asked for.</summary>
    internal LinkedImages LinkedImages { get; } = new();

    /// <summary>Gets the interpreted SVG pictures.</summary>
    internal VectorImageCache VectorImages { get; } = new();

    /// <summary>Gets the most bytes of pixels of pictures that a session keeps.</summary>
    internal const long ImageBytes = 256L * 1024 * 1024;

    /// <summary>Drops everything that is cached. Builds that still run stay correct.</summary>
    internal void Clear()
    {
        MathLayouts.Clear();
        TextLayouts.Clear();
        LinkedImages.Clear();
        VectorImages.Clear();
    }
}
