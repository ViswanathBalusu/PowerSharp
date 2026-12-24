// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;

namespace PowerSharp.Shapes;

/// <summary>
/// The base of the shapes that hold their content in a graphic object (ECMA-376 Part 1 §19.3.1.21, <c>p:graphicFrame</c>):
/// tables, charts, SmartArt diagrams, OLE objects, legacy diagrams, zooms, 3D models and graphic frames whose content is not
/// recognized (spec 09 section 3.3). The kind is chosen by <see cref="GraphicDataUri"/>.
/// </summary>
/// <remarks>
/// A graphic frame has no geometry (SR-SHP-061). Its non-visual properties, locks and frame are those of every shape; the
/// content of <c>a:graphic/a:graphicData</c> belongs to the subclass: the chapter that owns the kind models it, and
/// <see cref="UnknownGraphicFrame"/> keeps it verbatim.
/// </remarks>
[ModelHierarchy]
public abstract class GraphicFrame : Shape
{
    /// <summary>Initializes a detached graphic frame whose content has the URI <paramref name="graphicDataUri"/>.</summary>
    /// <param name="graphicDataUri">The <c>a:graphicData@uri</c> of the frame.</param>
    /// <exception cref="ArgumentNullException"><paramref name="graphicDataUri"/> is <see langword="null"/>.</exception>
    /// <exception cref="ArgumentException"><paramref name="graphicDataUri"/> is empty.</exception>
    private protected GraphicFrame(string graphicDataUri)
    {
        ArgumentException.ThrowIfNullOrEmpty(graphicDataUri);
        GraphicDataUri = graphicDataUri;
    }

    /// <summary>
    /// Gets the URI that identifies the content of the frame (<c>a:graphic/a:graphicData@uri</c>), for example
    /// <c>http://schemas.openxmlformats.org/drawingml/2006/table</c> for a table, exactly as read or as the owning chapter
    /// writes it.
    /// </summary>
    public string GraphicDataUri { get; private protected set; }
}

/// <summary>
/// A graphic frame whose <c>a:graphicData@uri</c> is not recognized (spec 09 section 3.3, FR-SHP-005). Its non-visual
/// properties, locks and frame stay editable; its graphic data is kept verbatim in <see cref="GraphicData"/> and written
/// back byte-identical (SR-SHP-009).
/// </summary>
/// <remarks>A <c>p:graphicFrame</c> whose <c>a:graphicData</c> the model does not read (ECMA-376 Part 1); it is kept and written back.</remarks>
public sealed class UnknownGraphicFrame : GraphicFrame
{
    /// <summary>Initializes a detached frame that keeps <paramref name="graphicData"/>.</summary>
    /// <param name="graphicDataUri">The <c>a:graphicData@uri</c> as read.</param>
    /// <param name="graphicData">The <c>a:graphicData</c> element as read, with the namespace declarations it needs.</param>
    /// <exception cref="ArgumentNullException">An argument is <see langword="null"/>.</exception>
    /// <exception cref="ArgumentException"><paramref name="graphicDataUri"/> is empty.</exception>
    internal UnknownGraphicFrame(string graphicDataUri, PreservedPayload graphicData)
        : base(graphicDataUri)
    {
        ArgumentNullException.ThrowIfNull(graphicData);
        GraphicData = graphicData;
    }

    /// <summary>Gets <see cref="ShapeKind.UnknownGraphicFrame"/>.</summary>
    public override ShapeKind Kind => ShapeKind.UnknownGraphicFrame;

    /// <summary>Gets the <c>a:graphicData</c> element of the frame exactly as read (FR-SHP-005, SR-SHP-009).</summary>
    public PreservedPayload GraphicData { get; private set; }

    /// <summary>Gets or sets the drawing of a SmartArt diagram whose data model cannot be read, in a diagram without nodes, or <see langword="null"/> (spec 18 RR-SMA-016). It is only for the renderer.</summary>
    internal SmartArt.SmartArtDiagram? ReadOnlyDiagram { get; set; }

    /// <summary>
    /// Replaces the content of the frame with what the file holds. The reader creates the frame before it reaches
    /// <c>a:graphicData</c>, because the frame's non-visual properties and transform come first in the element, and gives it its
    /// content when it has read the URI and the element (spec gap: SR-SHP-006 leaves the order open).
    /// </summary>
    /// <param name="graphicDataUri">The <c>a:graphicData@uri</c> as read; it may be empty when the file has none.</param>
    /// <param name="graphicData">The <c>a:graphicData</c> element as read.</param>
    /// <exception cref="ArgumentNullException">An argument is <see langword="null"/>.</exception>
    internal void SetContent(string graphicDataUri, PreservedPayload graphicData)
    {
        ArgumentNullException.ThrowIfNull(graphicDataUri);
        ArgumentNullException.ThrowIfNull(graphicData);
        GraphicDataUri = graphicDataUri;
        GraphicData = graphicData;
    }
}
