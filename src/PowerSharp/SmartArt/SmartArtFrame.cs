// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using PowerSharp.Formats.Pptx.Shapes;
using PowerSharp.Shapes;

namespace PowerSharp.SmartArt;

/// <summary>A graphic frame that holds a SmartArt diagram (FR-SMA-001, spec 18 section 3.4).</summary>
public sealed class SmartArtFrame : GraphicFrame
{
    internal SmartArtFrame()
        : this(new SmartArtDiagram())
    {
    }

    private SmartArtFrame(SmartArtDiagram diagram)
        : base(GraphicDataUriTable.SmartArtUri)
    {
        Diagram = Adopt(diagram);
    }

    /// <summary>Gets <see cref="ShapeKind.SmartArt"/>.</summary>
    public override ShapeKind Kind => ShapeKind.SmartArt;

    /// <summary>Gets the diagram, which the frame owns for its whole life.</summary>
    public SmartArtDiagram Diagram { get; }

    internal SmartArtFrame Copy()
    {
        return new SmartArtFrame(Diagram.Copy());
    }
}
