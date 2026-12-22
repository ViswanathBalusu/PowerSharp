// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

namespace PowerSharp.Rendering.Scene;

/// <summary>The link part of an element: the region of its click action (FR-PDF-230).</summary>
internal sealed class ShapeLinkPart : IElementPart
{
    public void Emit(ElementContext element)
    {
        SceneLinkRecorder.AddShape(element);
    }
}
