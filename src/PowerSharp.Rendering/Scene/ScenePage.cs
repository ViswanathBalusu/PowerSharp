// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System.Collections.Generic;
using PowerSharp.Graphics;
using PowerSharp.Rendering.Scene;

namespace PowerSharp.Rendering;

/// <summary>One page that a <see cref="RenderSession"/> built (spec 24 section 3.3).</summary>
/// <remarks>The page is immutable and safe to use from several threads. It stays valid after its session is disposed (FR-SCN-005).</remarks>
public sealed class ScenePage
{
    internal ScenePage(PageRef page, DisplayList displayList, SceneMetrics metrics)
    {
        Page = page;
        DisplayList = displayList;
        Metrics = metrics;
    }

    /// <summary>Gets the page that was asked for.</summary>
    public PageRef Page { get; }

    /// <summary>Gets the drawing commands of the page, in points.</summary>
    public DisplayList DisplayList { get; }

    // The hyperlinks that the display list has no link for, which an export reports in its own way.
    internal IReadOnlyList<DroppedLink> DroppedLinks { get; init; } = [];

    /// <summary>Gets where the elements of the page are.</summary>
    public SceneMetrics Metrics { get; }

    // How deep slides are drawn inside slides by zooms: 0 without one. The fuzz target compares it with the limit.
    internal int ZoomDepth { get; init; }

    // The text bodies as they were laid out, for the layout measurement of the lint rules.
    internal IReadOnlyList<SceneText> Texts { get; init; } = [];
}
