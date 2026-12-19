// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using PowerSharp.Shapes;
using PowerSharp.Shapes.Effective;
using PowerSharp.Shapes.Geometry;

namespace PowerSharp.Pictures;

// The geometry of a picture and its effective values (spec 14 sections 3.3 and 6.3, T09.06.02, T14.08.01).
public partial class PictureFrame
{
    /// <summary>
    /// Gets or sets the geometry that the picture declares, the outline that masks the image: a preset with its adjust values (<c>a:prstGeom</c>,
    /// ECMA-376 Part 1 §20.1.9.18) or custom geometry (<c>a:custGeom</c>, §20.1.9.8). <see langword="null"/> means that it declares none: a placeholder
    /// then inherits the geometry of its layout or master placeholder, and any other picture is a rectangle.
    /// </summary>
    /// <remarks>
    /// The geometry is an immutable value that is replaced as a whole. Assigning a geometry equal to the current one changes nothing; any other assignment
    /// records one change. The frame and the crop stay as they are.
    /// </remarks>
    public ShapeGeometry? Geometry
    {
        get => DeclaredGeometry;
        set => DeclaredGeometry = value;
    }

    /// <summary>
    /// Returns the effective geometry of the picture, after placeholder inheritance (FR-IMG-151, IR-SHP-009): the geometry that the picture declares
    /// (<c>a:prstGeom</c>, ECMA-376 Part 1 §20.1.9.18, or <c>a:custGeom</c>, §20.1.9.8); else, for a placeholder, that of its layout placeholder, then of its
    /// master placeholder; else the preset <c>rect</c>. The geometry comes from one level as a whole, with its adjust values.
    /// </summary>
    /// <returns>The geometry, never <see langword="null"/>, with the level and the shape that declare it.</returns>
    /// <remarks>The result is cached per presentation version, as that of <see cref="Shape.GetEffectiveFrame"/>.</remarks>
    public EffectiveValue<ShapeGeometry> GetEffectiveGeometry()
    {
        return EffectiveGeometryResolver.Default.Get(this);
    }

    /// <summary>
    /// Returns what the picture shows and where, after inheritance (<c>p:pic</c>, ECMA-376 Part 1 §19.3.1.37; spec 14 section 6.3, FR-IMG-150): the image,
    /// the crop, the fill mode, the outline and the effects from the picture alone, the geometry and the frame through the placeholder chain, each with its
    /// source level. The outline and the effects are the declared ones for now; see <see cref="EffectivePicture"/>.
    /// </summary>
    /// <returns>The snapshot. The same instance is returned until the presentation changes.</returns>
    /// <remarks>
    /// A picture whose size neither it nor a placeholder that it inherits from declares has an empty frame, which is reported as PS1415 to the editing
    /// diagnostics of the presentation.
    /// </remarks>
    public EffectivePicture GetEffective()
    {
        return EffectivePictureResolver.Default.Get(this);
    }
}
