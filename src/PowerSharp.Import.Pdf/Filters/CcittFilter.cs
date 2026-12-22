// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using PowerSharp.Formats;
using PowerSharp.Imaging;
using PowerSharp.Import.Pdf.Syntax;
using PowerSharp.Primitives.Diagnostics;

namespace PowerSharp.Import.Pdf.Filters;

/// <summary>
/// The <c>CCITTFaxDecode</c> filter (ISO 32000-2 section 7.4.6, spec 31 FR-IMP-066): the parameters of table 11 for <see cref="CcittFax"/>, the decoder
/// that the TIFF codec uses.
/// </summary>
/// <remarks>
/// Parameters outside their range take their default value, with PS3106. The rows are bounded by <see cref="PdfImportLimits.MaxImagePixels"/>, and rows
/// beyond it are dropped with PS3119. The decompression ratio is not checked: a blank page of any size is a few hundred bytes.
/// </remarks>
internal static class CcittFilter
{
    /// <summary>Reads the parameters.</summary>
    /// <param name="parameters">The <c>/DecodeParms</c> dictionary, or <see langword="null"/>.</param>
    /// <param name="resolve">Resolves an indirect value.</param>
    /// <param name="valid"><see langword="false"/> when a value was outside its range.</param>
    /// <returns>The parameters of the decoder.</returns>
    public static CcittFaxParameters ReadParameters(PdfDictionary? parameters, Func<PdfObject?, PdfObject> resolve, out bool valid)
    {
        var defaults = new CcittFaxParameters();
        bool inRange = true;
        var result = new CcittFaxParameters(
            K: Math.Sign(Integer("K"u8, 0, int.MinValue)),
            Columns: Integer("Columns"u8, defaults.Columns, 1),
            Rows: Integer("Rows"u8, 0, 0),
            EncodedByteAlign: Boolean("EncodedByteAlign"u8, false),
            BlackIs1: Boolean("BlackIs1"u8, false),
            EndOfBlock: Boolean("EndOfBlock"u8, true),
            EndOfLine: Boolean("EndOfLine"u8, false),
            DamagedRowsBeforeError: Integer("DamagedRowsBeforeError"u8, 0, 0));
        valid = inRange;
        return result;

        int Integer(ReadOnlySpan<byte> key, int fallback, int minimum)
        {
            PdfObject value = resolve(parameters?.Get(key));
            if (value.IsNull)
            {
                return fallback;
            }

            if (value.AsNumber() is { } number && number >= minimum && number <= int.MaxValue)
            {
                return (int)number;
            }

            inRange = false;
            return fallback;
        }

        bool Boolean(ReadOnlySpan<byte> key, bool fallback)
        {
            return resolve(parameters?.Get(key)).AsBoolean() ?? fallback;
        }
    }

    /// <summary>Decodes a stream.</summary>
    /// <param name="input">The encoded bytes.</param>
    /// <param name="parameters">The parameters.</param>
    /// <param name="output">Receives the rows, with 0 for black unless <see cref="CcittFaxParameters.BlackIs1"/> is set.</param>
    /// <param name="guard">The guard of the import.</param>
    /// <param name="limits">The limits of the import.</param>
    /// <returns>The image, or <see langword="null"/> when no row could be decoded (PS3106).</returns>
    public static PdfImageSamples? Decode(ReadOnlySpan<byte> input, CcittFaxParameters parameters, FilterOutput output, LimitGuard guard, PdfImportLimits limits)
    {
        var diagnostics = new CodecDiagnostics(output, guard, limits);
        if (parameters.Columns > limits.MaxImagePixels)
        {
            diagnostics.ReportLimit();
            return null;
        }

        Bitonal rows;
        try
        {
            rows = CcittFax.Decode(input, parameters, guard.CancellationToken, new DecodeOptions { Limits = CodecDiagnostics.LimitsOf(limits), Diagnostics = diagnostics });
        }
        catch (ImageDecodeException)
        {
            output.MarkDamaged();
            return null;
        }

        byte[] data = new byte[rows.Stride * rows.Height];
        rows.CopyRows(data, parameters.BlackIs1);
        int height = output.Write(data) ? rows.Height : output.Length / rows.Stride;
        return new PdfImageSamples(output.Complete(), rows.Width, height, 1, 1);
    }
}
