// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

namespace PowerSharp.Shapes;

/// <summary>
/// The kind of a shape of a shape tree (spec 09 section 3.3, FR-SHP-010). <see cref="Shape.Kind"/> reports it; each kind
/// is modeled by one sealed subclass of <see cref="Shape"/>, except that an auto shape and a text box share one class.
/// </summary>
/// <remarks>
/// <para>
/// The kind is decided by the element name of the shape (ECMA-376 Part 1 §19.3.1, the children of <c>p:spTree</c>), the
/// <c>a:graphicData@uri</c> of a graphic frame, the target of a content part or the non-visual properties of a picture.
/// A shape wrapped in <c>mc:AlternateContent</c> has the kind of the shape of its selected branch.
/// </para>
/// <para>
/// The names and values are stable: they appear in diagnostics, in the JSON of agent views and in test expectations.
/// </para>
/// </remarks>
public enum ShapeKind
{
    /// <summary>An auto shape (<c>p:sp</c>) that is not a text box; model class <c>AutoShape</c>.</summary>
    AutoShape = 0,

    /// <summary>A text box: an auto shape (<c>p:sp</c>) whose <c>p:cNvSpPr@txBox</c> is true; model class <c>AutoShape</c>.</summary>
    TextBox = 1,

    /// <summary>A group (<c>p:grpSp</c>); model class <see cref="GroupShape"/>.</summary>
    Group = 2,

    /// <summary>A connector (<c>p:cxnSp</c>); model class <c>Connector</c>.</summary>
    Connector = 3,

    /// <summary>A picture (<c>p:pic</c> without a media element); model class <c>PictureFrame</c> (spec 14).</summary>
    Picture = 4,

    /// <summary>
    /// An audio frame (<c>p:pic</c> with <c>a:audioFile</c>, <c>a:wavAudioFile</c>, <c>a:audioCd</c> or audio
    /// <c>p14:media</c>); model class <c>AudioFrame</c> (spec 15).
    /// </summary>
    Audio = 5,

    /// <summary>
    /// A video frame (<c>p:pic</c> with <c>a:videoFile</c>, <c>a:quickTimeFile</c> or video <c>p14:media</c>); model class
    /// <c>VideoFrame</c> (spec 15).
    /// </summary>
    Video = 6,

    /// <summary>A table (<c>p:graphicFrame</c> with the DrawingML table URI); model class <c>Table</c> (spec 13).</summary>
    Table = 7,

    /// <summary>A chart (<c>p:graphicFrame</c> with the chart or chartex URI); model class <c>ChartFrame</c> (spec 16).</summary>
    Chart = 8,

    /// <summary>A SmartArt diagram (<c>p:graphicFrame</c> with the diagram URI); model class <c>SmartArtFrame</c> (spec 18).</summary>
    SmartArt = 9,

    /// <summary>An OLE object (<c>p:graphicFrame</c> with the OLE URI); model class <c>OleObjectFrame</c> (spec 15).</summary>
    OleObject = 10,

    /// <summary>
    /// A legacy diagram (<c>p:graphicFrame</c> with the compatibility URI whose legacy drawing is a VML diagram); model
    /// class <c>LegacyDiagramFrame</c> (spec 15).
    /// </summary>
    LegacyDiagram = 11,

    /// <summary>A slide zoom (<c>p:graphicFrame</c> with the slide zoom URI); model class <c>SlideZoomFrame</c> (spec 15).</summary>
    SlideZoom = 12,

    /// <summary>A section zoom (<c>p:graphicFrame</c> with the section zoom URI); model class <c>SectionZoomFrame</c> (spec 15).</summary>
    SectionZoom = 13,

    /// <summary>A summary zoom (<c>p:graphicFrame</c> with the summary zoom URI); model class <c>SummaryZoomFrame</c> (spec 15).</summary>
    SummaryZoom = 14,

    /// <summary>A 3D model (<c>p:graphicFrame</c> with the 3D model URI); model class <c>Model3DFrame</c> (spec 15).</summary>
    Model3D = 15,

    /// <summary>
    /// A camera feed (Cameo), recognized by its Office extension in the non-visual properties of a picture; model class
    /// <c>CameraFeedFrame</c> (spec 15).
    /// </summary>
    CameraFeed = 16,

    /// <summary>Ink (<c>p:contentPart</c> or <c>p14:contentPart</c> whose target is InkML); model class <c>InkShape</c> (spec 15).</summary>
    Ink = 17,

    /// <summary>
    /// Ink actions (<c>p:contentPart</c> or <c>p14:contentPart</c> whose InkML target holds ink actions); model class
    /// <c>InkActionsShape</c> (spec 15).
    /// </summary>
    InkActions = 18,

    /// <summary>
    /// A graphic frame (<c>p:graphicFrame</c>) whose <c>a:graphicData@uri</c> is not recognized; model class
    /// <c>UnknownGraphicFrame</c> (FR-SHP-005).
    /// </summary>
    UnknownGraphicFrame = 19,

    /// <summary>A content part whose target is not InkML; model class <c>UnknownContentPart</c> (FR-SHP-006).</summary>
    UnknownContentPart = 20,

    /// <summary>An unrecognized element of the shape tree; model class <c>UnknownShape</c> (FR-SHP-007).</summary>
    UnknownShape = 21,
}
