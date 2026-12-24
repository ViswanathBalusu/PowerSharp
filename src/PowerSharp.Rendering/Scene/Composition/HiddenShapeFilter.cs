// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using PowerSharp.Objects;
using PowerSharp.Shapes;

namespace PowerSharp.Rendering.Scene;

/// <summary>Leaves out hidden shapes unless the options ask for them (FR-SCN-046); a hidden group takes its descendants with it.</summary>
/// <remarks>Ink is left out as a whole when the options hide it (FR-SCN-362). Pages without colors leave out the shapes whose black-and-white mode says so (FR-SCN-342), too. What is not hidden is passed on to the next filter.</remarks>
internal sealed class HiddenShapeFilter(IShapeFilter? next = null) : IShapeFilter
{
    public bool IsDrawn(Shape shape, PageBuildState page)
    {
        return (page.Options.RenderHiddenShapes || !shape.IsHidden || page.Animation?.FindOverride(shape)?.Visible == true) && !BlackWhiteModeResolver.IsHidden(shape, page.Options.ColorMode) && !(page.Options.Ink.HideInk && IsInk(shape)) && next?.IsDrawn(shape, page) != false;
    }

    // Ink that could not be read is an unknown content part whose picture shows it.
    private static bool IsInk(Shape shape)
    {
        return shape is InkShape or InkActionsShape or UnknownContentPart { Target.ContentType: "application/inkml+xml" };
    }
}
