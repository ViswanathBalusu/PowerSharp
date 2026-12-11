// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

namespace PowerSharp.Shapes.Geometry;

/// <summary>
/// The geometry of a shape: a preset shape with its adjust values (<see cref="PresetGeometry"/>, <c>a:prstGeom</c>) or custom
/// geometry (<c>a:custGeom</c>) (spec 09 section 3.5, ECMA-376 Part 1 section 20.1.9).
/// </summary>
/// <remarks>
/// Geometry is an immutable value replaced as a whole (<c>shape.Geometry = geometry.WithAdjustment("adj", 25000)</c>), so it can
/// be shared between shapes and cached. <see cref="GeometryEvaluator.Evaluate"/> turns it into paths for a shape size. Only
/// PowerSharp defines the kinds of geometry.
/// </remarks>
[ModelHierarchy]
public abstract record ShapeGeometry
{
    private protected ShapeGeometry()
    {
    }
}
