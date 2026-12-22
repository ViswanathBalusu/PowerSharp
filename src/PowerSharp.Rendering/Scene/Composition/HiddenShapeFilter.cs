// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using PowerSharp.Shapes;

namespace PowerSharp.Rendering.Scene;

/// <summary>Leaves out hidden shapes unless the options ask for them (FR-SCN-046); a hidden group takes its descendants with it.</summary>
/// <remarks>What is not hidden is passed on to the next filter.</remarks>
internal sealed class HiddenShapeFilter(IShapeFilter? next = null) : IShapeFilter
{
    public bool IsDrawn(Shape shape, PageBuildState page)
    {
        return (page.Options.RenderHiddenShapes || !shape.IsHidden) && next?.IsDrawn(shape, page) != false;
    }
}
