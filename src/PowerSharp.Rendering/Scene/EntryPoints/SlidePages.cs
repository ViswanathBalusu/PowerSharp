// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using PowerSharp.AgentInterface;
using PowerSharp.Shapes;

namespace PowerSharp.Rendering.Scene;

/// <summary>Finds the page of a slide and the ref of a shape for the entry points that take one.</summary>
internal static class SlidePages
{
    /// <summary>Gets the presentation of a slide and the page that shows it, hidden or not.</summary>
    internal static (Presentation Presentation, PageRef Page) Find(Slide slide)
    {
        ArgumentNullException.ThrowIfNull(slide);
        return slide.Presentation is { } presentation
            ? (presentation, new PageRef(ScenePageKind.Slide, slide.Index, ElementRef.Of(slide)))
            : throw new ArgumentException("The slide is not in a presentation.", nameof(slide));
    }

    /// <summary>Gets the presentation of a shape and its ref.</summary>
    internal static (Presentation Presentation, ElementRef Reference) Find(Shape shape)
    {
        ArgumentNullException.ThrowIfNull(shape);
        return shape.Presentation is { } presentation && ElementRef.TryOf(shape, out ElementRef? reference)
            ? (presentation, reference)
            : throw new ArgumentException("The shape is not on a slide, layout or master of a presentation.", nameof(shape));
    }
}
