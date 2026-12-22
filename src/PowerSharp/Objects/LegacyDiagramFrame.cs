// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Collections.Generic;
using PowerSharp.Formats.Pptx.Preservation;
using PowerSharp.Formats.Pptx.Shapes;
using PowerSharp.Objects.Vml;
using PowerSharp.Shapes;

namespace PowerSharp.Objects;

/// <summary>The kind of a legacy diagram, from <c>v:group@editas</c> (ECMA-376 Part 4, <c>ST_EditAs</c>).</summary>
public enum LegacyDiagramKind
{
    /// <summary>Not named by the file.</summary>
    Unknown = 0,

    /// <summary><c>orgchart</c>.</summary>
    OrganizationChart = 1,

    /// <summary><c>cycle</c>.</summary>
    Cycle = 2,

    /// <summary><c>radial</c>.</summary>
    Radial = 3,

    /// <summary><c>stacked</c>.</summary>
    Pyramid = 4,

    /// <summary><c>venn</c>.</summary>
    Venn = 5,

    /// <summary><c>bullseye</c>.</summary>
    Target = 6,
}

/// <summary>
/// A diagram of Office 2003 and earlier: a graphic frame that refers to a VML group (spec 15 section 4.10, FR-MED-150). The frame, the VML shapes and the diagram text part are kept byte for byte
/// (FR-MED-151); <see cref="ConvertToGroup"/> turns the diagram into shapes.
/// </summary>
public sealed partial class LegacyDiagramFrame : GraphicFrame, IDetachedCopy
{
    private readonly VmlElement _diagram;
    private readonly Dictionary<string, string> _shapeTypes;

    internal LegacyDiagramFrame(VmlElement diagram, Dictionary<string, string> shapeTypes, LegacyDiagramKind kind)
        : base(GraphicDataUriTable.LegacyDiagramUri)
    {
        _diagram = diagram;
        _shapeTypes = shapeTypes;
        DiagramKind = kind;
    }

    /// <summary>Gets <see cref="ShapeKind.LegacyDiagram"/>.</summary>
    public override ShapeKind Kind => ShapeKind.LegacyDiagram;

    /// <summary>Gets the kind of the diagram.</summary>
    public LegacyDiagramKind DiagramKind { get; }

    Shape IDetachedCopy.CopyContent()
    {
        return new LegacyDiagramFrame(_diagram, _shapeTypes, DiagramKind);
    }
}
