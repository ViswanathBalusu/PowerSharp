// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using PowerSharp.Graphics;

namespace PowerSharp.Rendering;

/// <summary>One page that a <see cref="RenderSession"/> built (spec 24 section 3.3).</summary>
/// <remarks>The page is immutable and safe to use from several threads. It stays valid after its session is disposed (FR-SCN-005).</remarks>
public sealed class ScenePage
{
    internal ScenePage(PageRef page, DisplayList displayList)
    {
        Page = page;
        DisplayList = displayList;
    }

    /// <summary>Gets the page that was asked for.</summary>
    public PageRef Page { get; }

    /// <summary>Gets the drawing commands of the page, in points.</summary>
    public DisplayList DisplayList { get; }
}
