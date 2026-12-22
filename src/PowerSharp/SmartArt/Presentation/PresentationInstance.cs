// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System.Collections.Generic;

namespace PowerSharp.SmartArt;

/// <summary>
/// One layout node instantiated for one data point: what the build makes into a presentation point (FR-SMA-131, spec 18 section 6.3). The
/// children, in order, are its <c>presParOf</c> links.
/// </summary>
internal sealed class PresentationInstance(LayoutNode layoutNode, SmartArtPoint context, PresentationInstance? parent)
{
    internal LayoutNode LayoutNode { get; } = layoutNode;

    /// <summary>Gets the data point that the node was instantiated for (<c>presAssocID</c>).</summary>
    internal SmartArtPoint Context { get; } = context;

    internal PresentationInstance? Parent { get; } = parent;

    internal List<PresentationInstance> Children { get; } = [];

    /// <summary>Gets the data points that supply the text and picture, the sources of the <c>presOf</c> links (FR-SMA-139).</summary>
    internal List<SmartArtPoint> PresentationOf { get; } = [];

    internal AlgorithmElement? Algorithm { get; set; }

    internal ShapeElement? Shape { get; set; }

    internal List<Constraint> Constraints { get; } = [];

    internal List<Rule> Rules { get; } = [];

    internal LayoutVariables? Variables { get; set; }
}
