// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using PowerSharp.Shapes.Geometry;

namespace PowerSharp.Shapes.Effective;

/// <summary>
/// Resolves the effective geometry of a shape (spec 09 section 6.1, IR-SHP-009, FR-SHP-061, T09.06.02): the geometry that the shape declares, else that
/// of its layout placeholder, else that of its master placeholder, else the preset <c>rect</c>, or <c>line</c> for a connector.
/// </summary>
/// <remarks>
/// <para>
/// The geometry is one unit: the preset with its adjust values, or the whole custom geometry, comes from one level. A shape that declares a preset
/// without adjust values has the defaults of that preset, whatever the levels below it declare.
/// </para>
/// <para>
/// The levels are those of the effective frame (<see cref="ChainLevels.ShapeThen"/>), and the result is cached in the same way: any mutation of the
/// presentation makes it stale (FR-ARC-031), concurrent readers are safe (FR-ARC-070) and reading a current one allocates nothing. A level whose
/// shape has no geometry, a group or a graphic frame for example, declares nothing and is passed. The instance is immutable.
/// </para>
/// </remarks>
internal sealed class EffectiveGeometryResolver
{
    private static readonly PresetGeometry s_rectangle = PresetGeometry.Create(PresetShape.Rectangle);
    private static readonly PresetGeometry s_line = PresetGeometry.Create(PresetShape.Line);

    /// <summary>Initializes a resolver.</summary>
    /// <param name="placeholderLevels">The levels that follow the shape itself, strongest first.</param>
    internal EffectiveGeometryResolver(ReadOnlySpan<LevelProvider<Shape, Shape>> placeholderLevels)
    {
        LevelProvider<Shape, Shape>[] levels = ChainLevels.ShapeThen(placeholderLevels);
        DeclaredValueReader<Shape, ShapeGeometry> read = ResolutionChain.Reference(static (Shape shape) => shape.DeclaredGeometry);
        Geometry = new ResolutionChain<Shape, ShapeGeometry>(
            "geometry",
            GetDefault,
            Array.ConvertAll(levels, level => ResolutionStep<Shape, ShapeGeometry>.FromLevel(level, read)));
    }

    /// <summary>Gets the resolver over the placeholder chain of the model, which the public members of the shapes use.</summary>
    public static EffectiveGeometryResolver Default { get; } = new(ChainLevels.Placeholders);

    /// <summary>Gets the chain of the geometry (<c>a:prstGeom</c> or <c>a:custGeom</c>).</summary>
    public ResolutionChain<Shape, ShapeGeometry> Geometry { get; }

    /// <summary>
    /// Returns the geometry of a shape that neither it nor a placeholder it inherits from declares: <c>rect</c> (FR-SHP-061), and <c>line</c> for a connector,
    /// whose frame has the line as its diagonal.
    /// </summary>
    /// <param name="shape">The shape.</param>
    /// <returns>The geometry.</returns>
    public static PresetGeometry GetDefault(Shape shape)
    {
        return shape is Connector ? s_line : s_rectangle;
    }

    /// <summary>Returns the effective geometry of a shape, from the cache when it is current.</summary>
    /// <param name="shape">The shape.</param>
    /// <returns>The geometry, its level and the shape that declares it.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="shape"/> is <see langword="null"/>.</exception>
    public EffectiveValue<ShapeGeometry> Get(Shape shape)
    {
        return Geometry.ResolveCached(shape);
    }
}
