// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using PowerSharp.Formats.Pptx.Shapes;
using PowerSharp.RichText;
using PowerSharp.Shapes;

namespace PowerSharp.SmartArt;

/// <summary>A graphic frame that holds a SmartArt diagram (FR-SMA-001, spec 18 section 3.4).</summary>
public sealed partial class SmartArtFrame : GraphicFrame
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

    // The layout fills the frame, so another size gives another drawing (spec 18 section 6.9).
    private protected override void OnResized()
    {
        Diagram.MarkStale(SmartArtStaleReason.FrameSize);
    }

    /// <summary>Copies the frame with its diagram, detached.</summary>
    /// <param name="map">What the copy translates in its text, or <see langword="null"/> for a copy in the same presentation.</param>
    /// <returns>The copy.</returns>
    internal SmartArtFrame Copy(TextCloneMap? map = null)
    {
        return new SmartArtFrame(Diagram.Copy(map));
    }
}
