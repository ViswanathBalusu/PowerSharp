// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using PowerSharp.Shapes.Effective;
using PowerSharp.Shapes.Geometry;

namespace PowerSharp.Shapes;

// The geometry of an auto shape or text box (spec 09 section 3.4, T09.28.01, T09.06.02).
public sealed partial class AutoShape
{
    /// <summary>
    /// Gets or sets the geometry that the shape declares: a preset with its adjust values (<c>a:prstGeom</c>, ECMA-376 Part 1 §20.1.9.18) or custom
    /// geometry (<c>a:custGeom</c>, §20.1.9.8). <see langword="null"/> means that it declares none: a placeholder then inherits the geometry of its
    /// layout or master placeholder, and any other shape is a rectangle (FR-SHP-061). <see cref="GetEffectiveGeometry"/> gives the geometry that
    /// applies.
    /// </summary>
    /// <remarks>
    /// The geometry is an immutable value that is replaced as a whole, for example <c>shape.Geometry = geometry.WithAdjustment("adj", 25000)</c>, and
    /// may be shared by any number of shapes. Assigning a geometry equal to the current one changes nothing; any other assignment records one change. The frame stays as it is.
    /// </remarks>
    public ShapeGeometry? Geometry
    {
        get => DeclaredGeometry;
        set => DeclaredGeometry = value;
    }

    /// <summary>
    /// Returns the effective geometry of the shape, after placeholder inheritance (FR-SHP-061, IR-SHP-009): the geometry that the shape declares
    /// (<c>a:prstGeom</c>, ECMA-376 Part 1 §20.1.9.18, or <c>a:custGeom</c>, §20.1.9.8); else, for a placeholder, that of its layout placeholder, then
    /// of its master placeholder (<see cref="Shape.GetPlaceholderChain"/>); else the preset <c>rect</c>. The geometry comes from one level as a whole,
    /// with its adjust values.
    /// </summary>
    /// <returns>The geometry, never <see langword="null"/>, with the level and the shape that declare it.</returns>
    /// <remarks>
    /// The result is cached per presentation version (FR-ARC-031): until the model changes a call returns the same value without allocating, from any
    /// number of threads. Placeholders of slides inherit once slides are bound to a layout, as for <see cref="Shape.GetEffectiveFrame"/>.
    /// </remarks>
    public EffectiveValue<ShapeGeometry> GetEffectiveGeometry()
    {
        return EffectiveGeometryResolver.Default.Get(this);
    }
}
