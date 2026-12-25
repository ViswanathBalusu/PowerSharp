// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Collections.Generic;
using System.Threading;
using PowerSharp.Primitives.Diagnostics;
using PowerSharp.Shapes;

namespace PowerSharp.SmartArt;

/// <content>Conversion to shapes (spec 18 section 6.12).</content>
public sealed partial class SmartArtFrame
{
    /// <summary>
    /// Replaces the frame with a group of ordinary shapes that look like the diagram (FR-SMA-220 to FR-SMA-225). The group takes the place, the ID, the name, the alternative text, the position and the size of the frame, and with
    /// the ID the comments and the animations of the whole frame; animations of single elements of the diagram are removed, which PS1814 tells. The shapes are those of the drawing when it is fresh, and those that
    /// <paramref name="service"/> lays out otherwise.
    /// </summary>
    /// <param name="service">The layout service, for example that of <c>PowerSharp.Rendering</c>. It is needed only for a diagram whose drawing is not <see cref="SmartArtDrawingState.Fresh"/>.</param>
    /// <param name="ct">Cancels the layout; nothing changes then.</param>
    /// <returns>The group. The frame is on no page afterwards.</returns>
    /// <exception cref="InvalidOperationException">
    /// The frame is on no page, or there is neither a fresh drawing nor a layout of the diagram. Nothing changes then.
    /// </exception>
    public GroupShape ConvertToShapes(ISmartArtLayoutService? service = null, CancellationToken ct = default)
    {
        if (ParentCollection is not { } shapes || Tree is null || Presentation is not { } presentation)
        {
            throw new InvalidOperationException("Only a diagram on a page can be converted to shapes.");
        }

        ct.ThrowIfCancellationRequested();

        // Reading the drawing can tell that there is none.
        SmartArtDrawing? drawing = Diagram.Drawing;
        if (drawing is null || Diagram.DrawingState != SmartArtDrawingState.Fresh)
        {
            if (service is null)
            {
                throw new InvalidOperationException("The diagram has no drawing that is up to date. Pass a layout service, or call RefreshDrawing first.");
            }

            SmartArtLayoutResult result = service.Layout(this, new SmartArtLayoutRequest(ProduceDrawing: true, ReportFit: false), ct);
            foreach (Diagnostic diagnostic in result.Diagnostics)
            {
                presentation.EditDiagnostics?.Report(diagnostic);
            }

            if (SmartArtDiagram.IsFailure(result))
            {
                throw new InvalidOperationException("The layout definition of the diagram could not be evaluated (PS1805), so there are no shapes to convert it to.");
            }

            drawing = result.Drawing;
        }

        GroupShape group = SmartArtConverter.CreateGroup(this, drawing);
        using (ChangeBatch.Begin(Tree))
        {
            SmartArtAnimationTargets.OnConverted(this);
            shapes.ReplaceWithGroup(this, group);
        }

        return group;
    }
}
