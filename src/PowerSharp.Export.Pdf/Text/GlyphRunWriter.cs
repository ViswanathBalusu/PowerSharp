// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Buffers;
using System.Globalization;
using System.Numerics;
using System.Text;
using PowerSharp.Export.Pdf.Content;
using PowerSharp.Export.Pdf.Writer;
using PowerSharp.Graphics.Text;

namespace PowerSharp.Export.Pdf.Text;

/// <summary>
/// Writes the glyphs of a run between <c>BT</c> and <c>ET</c> as <c>/Fn s Tf a b c d e f Tm [&lt;hex&gt; adj …] TJ</c> (spec 27 section 6.8, FR-PDF-059,
/// SR-PDF-027). Consecutive glyphs without an adjustment share a string; a change of the vertical offset, of the font or of the matrix starts a
/// new <c>Tm</c>. <c>Tc</c>, <c>Tw</c>, <c>Tz</c>, <c>TL</c> and <c>Ts</c> keep their defaults.
/// </summary>
internal static class GlyphRunWriter
{
    /// <summary>The most glyphs of one <c>TJ</c>: each takes at most two elements, within the 8,191 of PDF 1.4.</summary>
    public const int MaxGlyphsPerArray = 4000;

    // FR-PDF-204: a vertical distance above this part of an em needs a new matrix.
    private const double VerticalTolerance = 0.0005;

    /// <summary>Writes some glyphs of a run. The caller opens and closes the text object.</summary>
    /// <param name="content">The content stream, inside a text object.</param>
    /// <param name="shown">The run.</param>
    /// <param name="start">The index of the first glyph.</param>
    /// <param name="end">The index after the last glyph.</param>
    public static void Show(PdfContentWriter content, ShownRun shown, int start, int end)
    {
        GlyphRun run = shown.Run;
        Matrix3x2[]? matrices = TextMatrixBuilder.IsPerGlyph(run) ? TextMatrixBuilder.GetGlyphMatrices(run) : null;
        double skew = run.SyntheticStyle.ObliqueAngle == 0f || matrices is not null ? 0 : DeterministicSkew(run);
        ReadOnlySpan<float> advances = run.Positions.Advances;
        double size = run.EmSize;
        double sum = 0;
        for (int i = 0; i < start; i++)
        {
            sum += advances[i];
        }

        Span<byte> bytes = stackalloc byte[32];
        var array = new ArrayBufferWriter<byte>(256);
        TjPositioner positioner = new(size, 0);
        double baseline = 0;
        string? font = null;
        bool inString = false;
        int count = 0;
        for (int i = start; i < end; i++)
        {
            string name = shown.GetFontName(i);
            double x = sum + run.Positions.GetOffset(i).X;
            double y = run.Positions.GetOffset(i).Y;
            sum += advances[i];
            bool newFont = !string.Equals(name, font, StringComparison.Ordinal);
            double adjustment = 0;
            bool newMatrix = newFont || matrices is not null || Math.Abs(y - baseline) > VerticalTolerance * size;
            if (!newMatrix)
            {
                adjustment = positioner.GetAdjustment(x);
                newMatrix = Math.Abs(adjustment) > TjPositioner.MaxAdjustment;
            }

            if (newMatrix || count == MaxGlyphsPerArray)
            {
                Flush(content, array, ref inString, ref count);
            }

            if (newFont)
            {
                content.WriteNameOperand(bytes[..Encoding.ASCII.GetBytes(name, bytes)]);
                content.WriteOperand(size);
                content.WriteOperator("Tf"u8);
                font = name;
            }

            if (newMatrix)
            {
                adjustment = 0;
                if (matrices is not null)
                {
                    Matrix3x2 matrix = matrices[i];
                    WriteMatrix(content, matrix.M11, matrix.M12, matrix.M21, matrix.M22, matrix.M31, matrix.M32);
                }
                else
                {
                    WriteMatrix(content, 1, 0, skew, -1, run.Origin.X + x, run.Origin.Y + y);
                }

                positioner = new TjPositioner(size, x);
                baseline = y;
            }

            Append(array, adjustment, shown.Codes[i], shown.CodeBytes, ref inString);
            positioner.Show(adjustment, shown.Widths[i]);
            count++;
        }

        Flush(content, array, ref inString, ref count);
    }

    // x' = x + tan(angle) y in text space (FR-PDF-199), from the matrices that every backend uses.
    private static double DeterministicSkew(GlyphRun run)
    {
        Matrix3x2 matrix = GlyphRunGeometry.GetGlyphTransforms(run)[0];
        return matrix.M21 / (double)run.EmSize;
    }

    private static void WriteMatrix(PdfContentWriter content, double a, double b, double c, double d, double e, double f)
    {
        content.WriteOperand(a);
        content.WriteOperand(b);
        content.WriteOperand(c);
        content.WriteOperand(d);
        content.WriteOperand(e);
        content.WriteOperand(f);
        content.WriteOperator("Tm"u8);
    }

    private static void Append(ArrayBufferWriter<byte> array, double adjustment, ushort code, int codeBytes, ref bool inString)
    {
        if (array.WrittenCount == 0)
        {
            array.Write("["u8);
        }

        if (adjustment != 0)
        {
            if (inString)
            {
                array.Write(">"u8);
                inString = false;
            }

            Span<byte> number = array.GetSpan(PdfValueWriter.MaxRealLength);
            _ = PdfValueWriter.TryFormatReal(adjustment, PdfRealPrecision.Standard, number, out int length);
            array.Advance(length);
        }

        if (!inString)
        {
            array.Write("<"u8);
            inString = true;
        }

        Span<byte> hex = array.GetSpan(4);
        _ = code.TryFormat(hex, out int written, codeBytes == 1 ? "X2" : "X4", CultureInfo.InvariantCulture);
        array.Advance(written);
    }

    private static void Flush(PdfContentWriter content, ArrayBufferWriter<byte> array, ref bool inString, ref int count)
    {
        if (count == 0)
        {
            return;
        }

        array.Write(inString ? ">]"u8 : "]"u8);
        content.WriteSerializedOperand(array.WrittenSpan);
        content.WriteOperator("TJ"u8);
        array.ResetWrittenCount();
        inString = false;
        count = 0;
    }
}
