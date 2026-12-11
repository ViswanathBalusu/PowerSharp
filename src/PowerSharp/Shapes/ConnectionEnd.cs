// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;

namespace PowerSharp.Shapes;

/// <summary>
/// One attached end of a <see cref="Connector"/>: the ID of the shape it is glued to and the index of the connection site of
/// that shape's geometry (ECMA-376 Part 1, DrawingML <c>a:stCxn</c> and <c>a:endCxn</c> inside <c>p:cNvCxnSpPr</c>, both of
/// type <c>CT_Connection</c> with attributes <c>id</c> and <c>idx</c>; spec 09 sections 3.4 and 3.7, FR-SHP-180).
/// </summary>
/// <remarks>
/// <para>
/// The site index counts the <c>a:cxn</c> entries of the target's geometry from 0, in document order. The value does not
/// check that the shape or the site exists: resolving an end against the target's evaluated geometry is the work of the
/// connector engine, which reports an end that names a missing shape or site (<c>PS0908</c>, FR-SHP-182) and treats it as
/// unattached. The default value names shape 0, site 0.
/// </para>
/// </remarks>
public readonly record struct ConnectionEnd
{
    /// <summary>Initializes an end glued to site <paramref name="siteIndex"/> of the shape with ID <paramref name="shapeId"/>.</summary>
    /// <param name="shapeId">The <see cref="Shape.Id"/> of the target shape (<c>id</c>, <c>ST_DrawingElementId</c>).</param>
    /// <param name="siteIndex">The zero-based index of the connection site of the target's geometry (<c>idx</c>).</param>
    /// <exception cref="ArgumentOutOfRangeException"><paramref name="siteIndex"/> is negative.</exception>
    public ConnectionEnd(uint shapeId, int siteIndex)
    {
        ArgumentOutOfRangeException.ThrowIfNegative(siteIndex);
        ShapeId = shapeId;
        SiteIndex = siteIndex;
    }

    /// <summary>Gets the ID of the shape the end is glued to (<c>CT_Connection@id</c>).</summary>
    public uint ShapeId { get; }

    /// <summary>Gets the zero-based index of the connection site on that shape (<c>CT_Connection@idx</c>); never negative.</summary>
    public int SiteIndex { get; }
}
