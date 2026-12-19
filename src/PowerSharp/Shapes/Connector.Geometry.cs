// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using PowerSharp.Shapes.Effective;
using PowerSharp.Shapes.Geometry;

namespace PowerSharp.Shapes;

// The geometry of a connector (spec 09 section 3.4, T09.28.01, T09.06.02).
public sealed partial class Connector
{
    /// <summary>
    /// Gets or sets the geometry of the connector: usually the preset <c>line</c>, <c>straightConnector1</c> or one of the bent or curved connectors
    /// (<c>a:prstGeom</c>, ECMA-376 Part 1 §20.1.9.18), or custom geometry (<c>a:custGeom</c>, §20.1.9.8). It is never <see langword="null"/>: a connector
    /// that declares none, such as a new one, is a <c>line</c>.
    /// </summary>
    /// <remarks>
    /// The geometry is an immutable value that is replaced as a whole and may be shared by any number of shapes. Assigning a geometry equal to the one
    /// that the connector declares changes nothing; any other assignment records one change. The frame and the ends stay as they are.
    /// </remarks>
    /// <exception cref="ArgumentNullException">The value is <see langword="null"/>. Nothing changes.</exception>
    public ShapeGeometry Geometry
    {
        get => DeclaredGeometry ?? EffectiveGeometryResolver.GetDefault(this);
        set
        {
            ArgumentNullException.ThrowIfNull(value);
            DeclaredGeometry = value;
        }
    }

    /// <summary>
    /// Returns the effective geometry of the connector (IR-SHP-009): the geometry that it declares (<c>a:prstGeom</c>, ECMA-376 Part 1 §20.1.9.18, or
    /// <c>a:custGeom</c>, §20.1.9.8); else, for a placeholder, that of its layout or master placeholder; else the preset <c>line</c>.
    /// </summary>
    /// <returns>The geometry, never <see langword="null"/>, with the level and the shape that declare it.</returns>
    /// <remarks>The result is cached per presentation version, as that of <see cref="Shape.GetEffectiveFrame"/>.</remarks>
    public EffectiveValue<ShapeGeometry> GetEffectiveGeometry()
    {
        return EffectiveGeometryResolver.Default.Get(this);
    }
}
