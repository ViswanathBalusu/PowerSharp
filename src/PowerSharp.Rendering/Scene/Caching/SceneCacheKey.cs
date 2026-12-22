// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using PowerSharp.AgentInterface;
using PowerSharp.Primitives.Geometry;

namespace PowerSharp.Rendering.Scene;

/// <summary>
/// The key of a shared sub-list (FR-SCN-261): the source element, the hash of its content, the colors of the page it is drawn on, the page
/// size, the color mode, the structure mode and the options.
/// </summary>
/// <param name="Source">The canonical ref of the master or layout.</param>
/// <param name="Content">The hash of <see cref="ContentHasher"/> over the content.</param>
/// <param name="Colors">The hash of the effective colors of the drawn page.</param>
/// <param name="PageSize">The size of the page in points.</param>
/// <param name="ColorMode">The color mode.</param>
/// <param name="Structure">Whether structure tags are emitted.</param>
/// <param name="Options">
/// The options of the session without the diagnostics sink. All of them count, so that an option added later is never forgotten.
/// </param>
internal readonly record struct SceneCacheKey(
    string Source,
    UInt128 Content,
    UInt128 Colors,
    SizeF PageSize,
    OutputColorMode ColorMode,
    bool Structure,
    RenderOptions Options)
{
    /// <summary>Makes the key of the content of <paramref name="source"/> as drawn on <paramref name="page"/>.</summary>
    internal static SceneCacheKey Create(SessionSnapshot snapshot, SlideBase source, SlideBase page, PageColorContext colors, SizeF pageSize, bool structure)
    {
        return Create(snapshot, source, ContentHasher.Hash(source, page, colors.Theme, snapshot.Fonts), colors, pageSize, structure);
    }

    /// <summary>Makes the key from a content hash that is known.</summary>
    internal static SceneCacheKey Create(SessionSnapshot snapshot, SlideBase source, UInt128 content, PageColorContext colors, SizeF pageSize, bool structure)
    {
        return new SceneCacheKey(
            ElementRef.Of(source).ToString(),
            content,
            ContentHasher.HashColors(colors.Theme),
            pageSize,
            snapshot.Options.ColorMode,
            structure,
            snapshot.Options with { Diagnostics = null });
    }
}
