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

    /// <summary>Gets the presentation point that the model already has for the instance, or <see langword="null"/>.</summary>
    internal SmartArtPoint? Existing { get; init; }

    /// <summary>Gets the data points that supply the text and picture, the sources of the <c>presOf</c> links (FR-SMA-139).</summary>
    internal IReadOnlyList<SmartArtPoint> PresentationOf { get; set; } = [];

    /// <summary>Gets or sets the points that the <c>presOf</c> of the root selects. PowerPoint shows the document point instead, but numbers its links as if these were there.</summary>
    internal IReadOnlyList<SmartArtPoint> Superseded { get; set; } = [];

    /// <summary>Gets or sets the last <c>presOf</c> element with the point it stands at; <see langword="null"/> without one.</summary>
    internal (Iteration Iteration, SmartArtPoint Context)? Selection { get; set; }

    internal AlgorithmElement? Algorithm { get; set; }

    internal ShapeElement? Shape { get; set; }

    /// <summary>Gets a value indicating whether the instance has an output shape, hidden or not.</summary>
    internal bool HasShape => Shape is { Type: not "none" };

    internal List<Constraint> Constraints { get; } = [];

    internal List<Rule> Rules { get; } = [];

    /// <summary>Gets or sets the variables of the layout node.</summary>
    internal LayoutVariables? Variables { get; set; }

    /// <summary>Gets the variables that the presentation point has in the file; they replace those of the layout node.</summary>
    internal PointLayoutVariables? StoredVariables => Existing?.PropertySet?.LayoutVariables;

    /// <summary>Gets or sets the style label, or <see langword="null"/> without an output shape.</summary>
    internal string? StyleLabel { get; set; }

    /// <summary>Gets or sets the position among the instances with the style label.</summary>
    internal int StyleIndex { get; set; }

    /// <summary>Gets or sets the number of instances with the style label whose geometry is visible.</summary>
    internal int StyleCount { get; set; }
}
