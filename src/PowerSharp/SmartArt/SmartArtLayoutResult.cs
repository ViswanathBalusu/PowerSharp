// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System.Collections.Generic;
using System.ComponentModel;
using PowerSharp.Primitives.Diagnostics;

namespace PowerSharp.SmartArt;

#pragma warning disable PSR003 // Float points, the unit that layout computes in (spec 12 section 3.4).

/// <summary>What a layout of a SmartArt diagram returns.</summary>
/// <param name="ProduceDrawing">Whether to build the shapes; without it the drawing of the result is empty.</param>
/// <param name="ReportFit">Whether to report the font sizes.</param>
[EditorBrowsable(EditorBrowsableState.Advanced)]
public sealed record SmartArtLayoutRequest(bool ProduceDrawing = true, bool ReportFit = true)
{
    /// <summary>Gets a value indicating whether to tell what the engine did (spec 18 section 6.16). Without it nothing is recorded.</summary>
    public bool Trace { get; init; }
}

/// <summary>The outcome of a layout of a SmartArt diagram.</summary>
/// <param name="Drawing">The shapes in z-order, relative to the frame. It belongs to no diagram and has no shapes when the layout failed.</param>
/// <param name="Fit">The font size of every shape with text, in the order of the layout.</param>
/// <param name="Diagnostics">What was wrong with the definition, or did not fit.</param>
[EditorBrowsable(EditorBrowsableState.Advanced)]
public sealed record SmartArtLayoutResult(SmartArtDrawing Drawing, IReadOnlyList<SmartArtFitReport> Fit, IReadOnlyList<Diagnostic> Diagnostics)
{
    /// <summary>Gets what the engine did; <see langword="null"/> when the request did not ask for it.</summary>
    public SmartArtLayoutTrace? Trace { get; init; }
}

/// <summary>How the text of one shape fits (FR-SMA-197).</summary>
/// <param name="Node">The key of the first node that the shape shows, or <see langword="null"/> for the text of a transition.</param>
/// <param name="PresentationName">The name of the layout node.</param>
/// <param name="FontSizePt">The size of the text of the first level, in points.</param>
/// <param name="Overflows">Whether the text is higher than its place, or a word is broken.</param>
/// <param name="OverflowPt">How much too high the text is, in points.</param>
[EditorBrowsable(EditorBrowsableState.Advanced)]
public sealed record SmartArtFitReport(SmartArtNodeKey? Node, string PresentationName, float FontSizePt, bool Overflows, float OverflowPt);
