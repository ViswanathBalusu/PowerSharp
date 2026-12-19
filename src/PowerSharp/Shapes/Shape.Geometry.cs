// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using PowerSharp.Shapes.Geometry;

namespace PowerSharp.Shapes;

// The declared geometry of a shape (spec 09 sections 3.4 and 3.5, T09.28.01).
public abstract partial class Shape
{
    private ShapeGeometry? _geometry;

    /// <summary>
    /// Gets or sets the geometry that the shape declares (<c>a:prstGeom</c> or <c>a:custGeom</c> of <c>p:spPr</c>), or <see langword="null"/> when it
    /// declares none. It is the one place where the geometry is kept; the table of the readers and writers (<c>ShapeGeometryTable</c>) stores and
    /// takes it here. Auto shapes, connectors and pictures make it public; the other kinds have no geometry, and what is stored on one of them is
    /// not written.
    /// </summary>
    internal ShapeGeometry? DeclaredGeometry
    {
        get => _geometry;
        set => ModelProperty.Set(this, ref _geometry, value);
    }

    /// <summary>
    /// Gets or sets whether the shape came from a <c>p:sp</c> or <c>p:cxnSp</c> of a file. Such a shape without geometry is written without it, as it was
    /// read, whereas a new one gets its default (<c>GeometryMapping.WriteGeometry</c>). The reader sets it when it makes the shape; it is no state of the
    /// model, so it is neither journaled nor versioned.
    /// </summary>
    internal bool IsFromFile { get; set; }
}
