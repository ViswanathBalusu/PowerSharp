// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Numerics;
using System.Text;
using PowerSharp.Export.Pdf.Content;
using PowerSharp.Export.Pdf.Transparency;
using PowerSharp.Export.Pdf.Writer;
using PowerSharp.Graphics.Geometry;
using PowerSharp.Graphics.Paths;
using PowerSharp.Primitives.Geometry;
using Path = PowerSharp.Graphics.Paths.Path;

namespace PowerSharp.Export.Pdf.Images;

/// <summary>Draws an image XObject into its place (spec 27 FR-PDF-060, SR-PDF-026, section 6.4).</summary>
internal static class ImagePlacementWriter
{
    /// <summary>The matrix from the image space of PDF, first row at the top with y up, to the unit square of a display list, y down.</summary>
    private static readonly Matrix3x2 s_imageFlip = new(1f, 0f, 0f, -1f, 0f, 1f);

    /// <summary>Gets the matrix of <c>cm</c>: the image space to the current space, with a part of the picture filling the unit square.</summary>
    /// <param name="transform">The matrix from the unit square to the current space.</param>
    /// <param name="source">The part of the picture that fills the unit square.</param>
    /// <returns>The matrix.</returns>
    public static Matrix3x2 Matrix(Matrix3x2 transform, RectangleF source)
    {
        var sourceToUnit = new Matrix3x2(1f / source.Width, 0f, 0f, 1f / source.Height, -source.X / source.Width, -source.Y / source.Height);
        return s_imageFlip * sourceToUnit * transform;
    }

    /// <summary>Writes <c>q</c>, the clip of a source rectangle, the opacity, the matrix, <c>Do</c> and <c>Q</c>.</summary>
    /// <param name="content">The content stream.</param>
    /// <param name="number">The object number of the image.</param>
    /// <param name="transform">The matrix from the unit square to the current space.</param>
    /// <param name="source">The part of the picture that fills the unit square.</param>
    /// <param name="opacity">The opacity, above 0.</param>
    /// <param name="resources">The resources of the content stream.</param>
    /// <param name="states">The opacity states of the document.</param>
    /// <returns><see langword="false"/> when the graphics states nest too deeply for the profile.</returns>
    public static bool TryDraw(PdfContentWriter content, int number, Matrix3x2 transform, RectangleF source, float opacity, PdfResourceScope resources, ExtGStateRegistry states)
    {
        bool translucent = opacity < 1f;
        if (translucent)
        {
            if (!content.TrySaveState())
            {
                return false;
            }

            SetOpacity(content, opacity, resources, states);
        }

        bool cropped = source != new RectangleF(0f, 0f, 1f, 1f);
        if (cropped && !content.TryPushClip(UnitSquare(transform), FillRule.NonZero))
        {
            return false;
        }

        if (!content.TryPushTransform(Matrix(transform, source)))
        {
            return false;
        }

        WriteDo(content, resources.Use(PdfResourceKind.Image, number));
        content.PopTransform();
        if (cropped)
        {
            content.PopClip();
        }

        if (translucent)
        {
            content.RestoreState();
        }

        return true;
    }

    /// <summary>Selects the <c>ExtGState</c> of a constant opacity.</summary>
    public static void SetOpacity(PdfContentWriter content, float opacity, PdfResourceScope resources, ExtGStateRegistry states)
    {
        long units = Math.Max(1L, (long)Math.Round(opacity * (double)GraphicsStateTracker.OpaqueAlphaUnits));
        content.SetExtGState(resources.Use(PdfResourceKind.ExtGState, states.GetOpacityState(units, units)));
    }

    /// <summary>Writes <c>/Name Do</c>.</summary>
    public static void WriteDo(PdfContentWriter content, string name)
    {
        // Resource names are a few ASCII letters and digits (FR-PDF-031).
        Span<byte> bytes = stackalloc byte[32];
        content.WriteNameOperand(bytes[..Encoding.ASCII.GetBytes(name, bytes)]);
        content.WriteOperator("Do"u8);
    }

    /// <summary>Returns the outline of the unit square under a matrix.</summary>
    /// <param name="transform">The matrix.</param>
    /// <returns>The closed path.</returns>
    public static Path UnitSquare(Matrix3x2 transform)
    {
        return new PathBuilder()
            .MoveTo(Vector2.Transform(Vector2.Zero, transform))
            .LineTo(Vector2.Transform(Vector2.UnitX, transform))
            .LineTo(Vector2.Transform(Vector2.One, transform))
            .LineTo(Vector2.Transform(Vector2.UnitY, transform))
            .Close()
            .ToPath();
    }
}
