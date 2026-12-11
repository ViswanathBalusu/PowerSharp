// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System.Collections.Generic;
using PowerSharp.Graphics.Images;
using PowerSharp.Graphics.Paints;
using PowerSharp.Primitives.Geometry;
using Path = PowerSharp.Graphics.Paths.Path;

namespace PowerSharp.Graphics.Testing;

/// <summary>
/// One case of an analytic paint fixture file: a paint and the colors that it has at sample points (T03.04.06, TR-DLS-005). The files
/// are under <c>tests/fixtures/paints</c> and are read by the tests of the display list library, of the managed rasterizer (E25) and of
/// the native core (E26) alike; <c>tests/fixtures/paints/README.md</c> documents the format.
/// </summary>
/// <remarks>
/// The paint refers to resources by index as a builder issues them when the case's resources are added first:
/// <see cref="Boundary"/> is path 0 of a shape gradient and <see cref="Image"/> is image 0 of an image or pattern paint.
/// </remarks>
public sealed class PaintFixtureCase
{
    internal PaintFixtureCase(
        string file,
        string name,
        string description,
        Paint paint,
        Path? boundary,
        PaintFixtureImage? image,
        RectangleF fillBox,
        ImageInterpolation interpolation,
        IReadOnlyList<PaintFixtureSample> samples)
    {
        File = file;
        Name = name;
        Description = description;
        Paint = paint;
        Boundary = boundary;
        Image = image;
        FillBox = fillBox;
        Interpolation = interpolation;
        Samples = samples;
    }

    /// <summary>Gets the name of the fixture file without its directory, for example <c>linear-gradient.json</c>.</summary>
    public string File { get; }

    /// <summary>Gets the name of the case, unique within its file.</summary>
    public string Name { get; }

    /// <summary>Gets what the case shows.</summary>
    public string Description { get; }

    /// <summary>Gets the paint; for a shape gradient it refers to path 0 (<see cref="Boundary"/>), for an image or pattern paint to image 0 (<see cref="Image"/>).</summary>
    public Paint Paint { get; }

    /// <summary>Gets the kind of <see cref="Paint"/>.</summary>
    public PaintKind Kind => Paint.Kind;

    /// <summary>Gets the boundary path of a shape gradient in paint space, or <see langword="null"/> for any other paint.</summary>
    public Path? Boundary { get; }

    /// <summary>Gets the image of an image or pattern paint, or <see langword="null"/> for any other paint.</summary>
    public PaintFixtureImage? Image { get; }

    /// <summary>Gets the bounds of the painted area in tiling space, which the alignment of an image paint refers to; the empty rectangle for other paints.</summary>
    public RectangleF FillBox { get; }

    /// <summary>Gets the filter for sampling the image of an image or pattern paint; <see cref="ImageInterpolation.Bilinear"/> when the case does not say.</summary>
    public ImageInterpolation Interpolation { get; }

    /// <summary>Gets the samples, in file order.</summary>
    public IReadOnlyList<PaintFixtureSample> Samples { get; }

    /// <summary>Gets <c>file/case</c>, which names the case in test output.</summary>
    public string DisplayName => File + "/" + Name;

    /// <inheritdoc />
    public override string ToString()
    {
        return DisplayName;
    }
}
