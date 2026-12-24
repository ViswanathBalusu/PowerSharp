// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

namespace PowerSharp.Shapes;

/// <summary>The kind of route that a connector takes between its ends (spec 09 section 6.9, FR-SHP-183).</summary>
/// <remarks>The families of the connector presets of <c>a:prstGeom</c> (<c>line</c>, <c>bentConnectorN</c>, <c>curvedConnectorN</c>; ECMA-376 Part 1, <c>ST_ShapeType</c>).</remarks>
public enum ConnectorRouting
{
    /// <summary>A straight line: the preset <c>straightConnector1</c>, or <c>line</c> for a connector that is one already.</summary>
    Straight = 0,

    /// <summary>Horizontal and vertical segments: the presets <c>bentConnector2</c> to <c>bentConnector5</c>.</summary>
    Elbow = 1,

    /// <summary>A curve along the route of an elbow connector: the presets <c>curvedConnector2</c> to <c>curvedConnector5</c> (FR-SHP-191).</summary>
    Curved = 2,

    /// <summary>Elbow lines around the other shapes of the slide (Enhancement, spec 09 section 6.10); PowerPoint routing when there is no way around them.</summary>
    Smart = 3,
}
