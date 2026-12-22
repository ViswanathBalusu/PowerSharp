// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Collections.Generic;
using System.Numerics;
using PowerSharp.Export.Svg.Writer;
using PowerSharp.Graphics.Geometry;
using PowerSharp.Graphics.Paths;
using PowerSharp.Graphics.Text;
using PowerSharp.Primitives.Colors;

namespace PowerSharp.Export.Svg.Text;

/// <summary>
/// Writes glyph runs as outlines (T29.09.01, FR-SVG-067): each glyph is one definition <c>{prefix}gl{n}</c> of 1,000 units per em with y down, drawn with
/// <c>use</c> elements whose matrix holds the size, the skew and the position.
/// </summary>
internal sealed class SvgGlyphOutlines
{
    /// <summary>The units per em of a glyph definition.</summary>
    public const float UnitsPerEm = 1000f;

    // A tenth of a unit is 1/10,000 em, finer than a font design grid of 2,048 or 4,096 units.
    private const int Decimals = 1;

    private readonly SvgDefinitions _definitions;
    private readonly string _href;
    private readonly Dictionary<(FontFaceIdentity Face, uint Glyph), string?> _glyphs = [];

    /// <summary>Creates a writer for a document.</summary>
    /// <param name="definitions">The definitions of the document.</param>
    /// <param name="profile">The SVG profile.</param>
    public SvgGlyphOutlines(SvgDefinitions definitions, SvgProfile profile)
    {
        ArgumentNullException.ThrowIfNull(definitions);
        _definitions = definitions;
        _href = profile == SvgProfile.Svg11 ? "xlink:href" : "href";
    }

    /// <summary>Writes a run in a solid color.</summary>
    /// <param name="body">The buffer.</param>
    /// <param name="run">The run; its synthetic bold is not applied here.</param>
    /// <param name="color">The fill color.</param>
    public void Write(SvgPageBuffer body, GlyphRun run, ColorF color)
    {
        ArgumentNullException.ThrowIfNull(body);
        ArgumentNullException.ThrowIfNull(run);
        Matrix3x2[] places = GlyphRunGeometry.GetGlyphTransforms(run);
        bool open = false;
        for (int i = 0; i < places.Length; i++)
        {
            if (Define(run.Face, run.GetGlyphId(i)) is not { } id)
            {
                continue;
            }

            if (!open)
            {
                _ = body.StartElement("g");
                SvgPaintWriter.WriteFill(body, color);
                open = true;
            }

            Matrix3x2 m = UseMatrix(places[i]);
            _ = body.StartElement("use")
                .Attribute(_href, "#" + id)
                .AttributeMatrix("transform", m.M11, m.M12, m.M21, m.M22, m.M31, m.M32)
                .EndElement();
        }

        if (open)
        {
            _ = body.EndElement();
        }
    }

    /// <summary>Converts the matrix of a glyph in em units with y up to that of its definition, 1,000 units per em with y down.</summary>
    /// <param name="glyph">The matrix of <see cref="GlyphRunGeometry"/>.</param>
    /// <returns>The matrix of the <c>use</c> element.</returns>
    public static Matrix3x2 UseMatrix(Matrix3x2 glyph)
    {
        return new Matrix3x2(
            glyph.M11 / UnitsPerEm,
            glyph.M12 / UnitsPerEm,
            -glyph.M21 / UnitsPerEm,
            -glyph.M22 / UnitsPerEm,
            glyph.M31,
            glyph.M32);
    }

    // The ID of the definition of a glyph; null for a glyph that draws nothing.
    private string? Define(IFontFaceRef face, uint glyph)
    {
        (FontFaceIdentity, uint) key = (face.Identity, glyph);
        if (_glyphs.TryGetValue(key, out string? known))
        {
            return known;
        }

        string? id = null;
        Path outline = face.GetOutline(glyph);
        if (!outline.IsEmpty)
        {
            var buffer = new SvgPageBuffer(Decimals);
            Path scaled = PathTransform.Transform(outline, Matrix3x2.CreateScale(UnitsPerEm, -UnitsPerEm));
            if (SvgPathData.StartShape(buffer, scaled, FillRule.NonZero))
            {
                id = _definitions.GetOrAdd(SvgDefinitionKind.Glyph, buffer.EndElement());
            }
        }

        _glyphs.Add(key, id);
        return id;
    }
}
