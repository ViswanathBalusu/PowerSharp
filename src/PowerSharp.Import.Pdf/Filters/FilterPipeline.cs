// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Collections.Generic;
using System.Globalization;
using PowerSharp.Formats;
using PowerSharp.Imaging;
using PowerSharp.Import.Pdf.Diagnostics;
using PowerSharp.Import.Pdf.Syntax;

namespace PowerSharp.Import.Pdf.Filters;

/// <summary>How much of a stream the filters could decode.</summary>
internal enum PdfDecodeStatus : byte
{
    /// <summary>All of it.</summary>
    Complete = 0,

    /// <summary>A part: the data is corrupt or ends early (PS3106), or a limit cut it (PS3119).</summary>
    Partial,

    /// <summary>Nothing: a filter is not supported (PS3105).</summary>
    Unavailable,
}

/// <summary>The decoded data of a stream.</summary>
/// <param name="Data">The data; empty when it is not available.</param>
/// <param name="Status">How much could be decoded.</param>
internal readonly record struct PdfDecodedData(ReadOnlyMemory<byte> Data, PdfDecodeStatus Status)
{
    /// <summary>Gets the image filter that is left to apply to <see cref="Data"/>, or <see cref="PdfFilterKind.Unknown"/> when all filters were applied.</summary>
    public PdfFilterKind ImageFilter { get; init; }

    /// <summary>Gets the decode parameters of <see cref="ImageFilter"/>.</summary>
    public PdfDictionary? ImageParameters { get; init; }
}

/// <summary>
/// Applies the filters of a stream (ISO 32000-2 section 7.4, spec 31 FR-IMP-060, FR-IMP-071, FR-IMP-073): <c>/Filter</c>, a name or an array of names,
/// in order, each with its <c>/DecodeParms</c>. The abbreviated keys <c>/F</c> and <c>/DP</c> of inline images are read when the caller says that the
/// dictionary is one, because <c>/F</c> is a file specification in other streams.
/// </summary>
/// <remarks>
/// <para>
/// Every filter writes to a <see cref="FilterOutput"/>, which enforces the decoded-size limits. A filter that the pipeline does not decode makes the stream
/// unavailable with PS3105 before any data is decoded; so does a chain of more than <see cref="MaxFilters"/> filters. Corrupt data is decoded as far as it
/// goes, and the filters that follow get what there is.
/// </para>
/// <para>
/// The pipeline gets decrypted data, so a <c>Crypt</c> filter at the start of a chain has nothing left to do. The pipeline is not thread-safe, like its guard.
/// </para>
/// </remarks>
internal sealed class FilterPipeline
{
    /// <summary>The most filters that one stream may have.</summary>
    public const int MaxFilters = 32;

    private readonly LimitGuard _guard;
    private readonly PdfImportLimits _limits;
    private readonly Func<PdfObject?, PdfObject> _resolve;
    private readonly Func<PdfStream, ReadOnlyMemory<byte>>? _decode;

    /// <summary>Initializes a pipeline.</summary>
    /// <param name="guard">The guard of the import; its aggregator receives the diagnostics.</param>
    /// <param name="limits">The limits of the import, or <see langword="null"/> for the defaults.</param>
    /// <param name="resolve">Resolves indirect filter names and parameters, or <see langword="null"/> when there are none, which reads a reference as null.</param>
    /// <param name="decode">Decodes the streams that filter parameters refer to (<c>/JBIG2Globals</c>), or <see langword="null"/> to leave them out.</param>
    public FilterPipeline(
        LimitGuard guard,
        PdfImportLimits? limits = null,
        Func<PdfObject?, PdfObject>? resolve = null,
        Func<PdfStream, ReadOnlyMemory<byte>>? decode = null)
    {
        ArgumentNullException.ThrowIfNull(guard);
        _guard = guard;
        _limits = limits ?? PdfImportLimits.Default;
        _resolve = resolve ?? (static value => value is null or PdfReference ? PdfNull.Instance : value);
        _decode = decode;
    }

    /// <summary>Applies all filters.</summary>
    /// <param name="dictionary">The stream dictionary.</param>
    /// <param name="encoded">The encoded data.</param>
    /// <param name="inline">Whether the dictionary is that of an inline image.</param>
    /// <returns>The decoded data; the samples when the last filter is an image filter.</returns>
    /// <exception cref="PowerSharp.Primitives.Diagnostics.ResourceLimitExceededException">The import decodes more than <see cref="PdfImportLimits.MaxTotalDecodedBytes"/>.</exception>
    public PdfDecodedData Decode(PdfDictionary dictionary, ReadOnlyMemory<byte> encoded, bool inline = false)
    {
        return Run(dictionary, encoded, inline, stopAtImage: false);
    }

    /// <summary>Applies the filters up to a last image filter, whose name and parameters are returned with its input: a JPEG file for example.</summary>
    /// <param name="dictionary">The stream dictionary.</param>
    /// <param name="encoded">The encoded data.</param>
    /// <param name="inline">Whether the dictionary is that of an inline image.</param>
    /// <returns>The input of the image filter, or the decoded data when the last filter is not one.</returns>
    /// <exception cref="PowerSharp.Primitives.Diagnostics.ResourceLimitExceededException">The import decodes more than <see cref="PdfImportLimits.MaxTotalDecodedBytes"/>.</exception>
    public PdfDecodedData DecodeImageData(PdfDictionary dictionary, ReadOnlyMemory<byte> encoded, bool inline = false)
    {
        return Run(dictionary, encoded, inline, stopAtImage: true);
    }

    /// <summary>Applies the image filter that <see cref="DecodeImageData"/> left.</summary>
    /// <param name="image">The result of <see cref="DecodeImageData"/>.</param>
    /// <param name="imageDictionary">The dictionary of the image, whose <c>/SMaskInData</c>, <c>/ColorSpace</c>, <c>/Width</c> and <c>/Height</c> some filters need.</param>
    /// <returns>The samples, or <see langword="null"/> when the filter is not supported here (PS3105) or nothing could be decoded.</returns>
    /// <exception cref="PowerSharp.Primitives.Diagnostics.ResourceLimitExceededException">The import decodes more than <see cref="PdfImportLimits.MaxTotalDecodedBytes"/>.</exception>
    public PdfImageSamples? DecodeSamples(PdfDecodedData image, PdfDictionary imageDictionary)
    {
        ArgumentNullException.ThrowIfNull(imageDictionary);
        if (image.ImageFilter == PdfFilterKind.Jpx)
        {
            // An indexed color space of the dictionary takes the samples as they are (section 7.4.9).
            bool isIndexed = _resolve(imageDictionary.Get("ColorSpace"u8)).AsArray() is { Count: > 0 } space && _resolve(space[0]) is PdfName family && family.Equals("Indexed"u8);
            int opacity = Integer(imageDictionary, "SMaskInData"u8, 0) switch { 1 => 1, 2 => 2, _ => 0 };
            return JpxFilter.Decode(image.Data, opacity, isIndexed, ImageOutput(image.Data.Length), _guard, _limits);
        }

        if (image.ImageFilter == PdfFilterKind.Jbig2)
        {
            ReadOnlyMemory<byte> globals = _resolve(image.ImageParameters?.Get("JBIG2Globals"u8)) is PdfStream stream && _decode is not null ? _decode(stream) : default;
            return Jbig2Filter.Decode(image.Data, globals, ImageOutput(image.Data.Length), _guard, _limits);
        }

        if (image.ImageFilter is not (PdfFilterKind.CcittFax or PdfFilterKind.Dct))
        {
            ReportUnsupported(image.ImageFilter.ToString());
            return null;
        }

        return DecodeSamples(image.ImageFilter, image.ImageParameters, image.Data, ImageOutput(image.Data.Length));
    }

    private PdfDecodedData Run(PdfDictionary dictionary, ReadOnlyMemory<byte> encoded, bool inline, bool stopAtImage)
    {
        ArgumentNullException.ThrowIfNull(dictionary);
        if (!TryReadChain(dictionary, inline, stopAtImage, out List<Stage> stages))
        {
            return new PdfDecodedData(default, PdfDecodeStatus.Unavailable);
        }

        ReadOnlyMemory<byte> data = encoded;
        PdfDecodeStatus status = PdfDecodeStatus.Complete;
        for (int i = 0; i < stages.Count; i++)
        {
            Stage stage = stages[i];
            bool image = FilterNames.IsImageFilter(stage.Kind);
            if (image && stopAtImage && i == stages.Count - 1)
            {
                return new PdfDecodedData(data, status) { ImageFilter = stage.Kind, ImageParameters = stage.Parameters };
            }

            FilterOutput output = image ? ImageOutput(encoded.Length) : new FilterOutput(_guard, _limits, encoded.Length);
            Apply(stage, data, output);
            data = output.Complete();
            if (output.IsDamaged || output.IsCut)
            {
                status = PdfDecodeStatus.Partial;
            }
        }

        return new PdfDecodedData(data, status);
    }

    private FilterOutput ImageOutput(int encodedLength)
    {
        return new FilterOutput(_guard, _limits, encodedLength, checkRatio: false);
    }

    private void Apply(Stage stage, ReadOnlyMemory<byte> data, FilterOutput output)
    {
        switch (stage.Kind)
        {
            case PdfFilterKind.AsciiHex:
                AsciiHexFilter.Decode(data.Span, output, _guard);
                break;

            case PdfFilterKind.Ascii85:
                Ascii85Filter.Decode(data.Span, output, _guard);
                break;

            case PdfFilterKind.RunLength:
                RunLengthFilter.Decode(data.Span, output, _guard);
                break;

            case PdfFilterKind.Flate:
                FlateFilter.Decode(data, output, _guard);
                Predictors.Undo(output, ReadPredictor(stage.Parameters), _guard);
                break;

            case PdfFilterKind.Lzw:
                LzwFilter.Decode(data.Span, Integer(stage.Parameters, "EarlyChange"u8, 1) != 0, output, _guard);
                Predictors.Undo(output, ReadPredictor(stage.Parameters), _guard);
                break;

            default:
                _ = DecodeSamples(stage.Kind, stage.Parameters, data, output);
                break;
        }
    }

    private PdfImageSamples? DecodeSamples(PdfFilterKind kind, PdfDictionary? parameters, ReadOnlyMemory<byte> data, FilterOutput output)
    {
        if (kind == PdfFilterKind.Dct)
        {
            return DctFilter.Decode(data.Span, DctFilter.ReadColorTransform(parameters, _resolve), output, _guard, _limits);
        }

        CcittFaxParameters fax = CcittFilter.ReadParameters(parameters, _resolve, out bool valid);
        if (!valid)
        {
            output.MarkDamaged();
        }

        return CcittFilter.Decode(data.Span, fax, output, _guard, _limits);
    }

    private PredictorParameters ReadPredictor(PdfDictionary? parameters)
    {
        PredictorParameters defaults = PredictorParameters.Default;
        return parameters is null
            ? defaults
            : new PredictorParameters(
                Integer(parameters, "Predictor"u8, defaults.Predictor),
                Integer(parameters, "Colors"u8, defaults.Colors),
                Integer(parameters, "BitsPerComponent"u8, defaults.BitsPerComponent),
                Integer(parameters, "Columns"u8, defaults.Columns));
    }

    private long Integer(PdfDictionary? parameters, ReadOnlySpan<byte> key, long fallback)
    {
        PdfObject value = _resolve(parameters?.Get(key));
        return value.AsInteger() ?? (value.AsNumber() is { } number ? (long)number : fallback);
    }

    // Reads the names and parameters, and refuses the chain when one of its filters cannot be applied.
    private bool TryReadChain(PdfDictionary dictionary, bool inline, bool stopAtImage, out List<Stage> stages)
    {
        stages = [];
        PdfObject filter = Entry(dictionary, "Filter"u8, "F"u8, inline);
        PdfObject parameters = Entry(dictionary, "DecodeParms"u8, "DP"u8, inline);
        if (filter.IsNull)
        {
            return true;
        }

        if (filter.AsArray() is not { } names)
        {
            // A single filter; its parameters may still come in an array of one.
            return TryAdd(filter, parameters.AsArray() is { } only ? _resolve(only[0]) : parameters, stages, last: true, stopAtImage);
        }

        if (names.Count > MaxFilters)
        {
            ReportUnsupported(names.Count.ToString(CultureInfo.InvariantCulture) + " filters");
            return false;
        }

        // A dictionary instead of an array can only be meant for a single filter.
        PdfArray? list = parameters.AsArray();
        for (int i = 0; i < names.Count; i++)
        {
            PdfObject own = list is not null ? _resolve(list[i]) : names.Count == 1 ? parameters : PdfNull.Instance;
            if (!TryAdd(_resolve(names[i]), own, stages, i == names.Count - 1, stopAtImage))
            {
                return false;
            }
        }

        return true;
    }

    private bool TryAdd(PdfObject filter, PdfObject parameters, List<Stage> stages, bool last, bool stopAtImage)
    {
        PdfFilterKind kind = filter is PdfName name ? FilterNames.Resolve(name) : PdfFilterKind.Unknown;
        if (kind == PdfFilterKind.Crypt && stages.Count == 0)
        {
            // Section 7.4.10: it is the first filter, and the object store applied it when it decrypted the data.
            return true;
        }

        bool supported = kind switch
        {
            PdfFilterKind.Unknown or PdfFilterKind.Crypt => false,
            PdfFilterKind.Jpx or PdfFilterKind.Jbig2 => last && stopAtImage,
            _ => true,
        };

        if (!supported)
        {
            ReportUnsupported(FilterNames.Display(filter));
            return false;
        }

        stages.Add(new Stage(kind, parameters.AsDictionary()));
        return true;
    }

    private PdfObject Entry(PdfDictionary dictionary, ReadOnlySpan<byte> key, ReadOnlySpan<byte> abbreviation, bool inline)
    {
        PdfObject value = _resolve(dictionary.Get(key));
        return value.IsNull && inline ? _resolve(dictionary.Get(abbreviation)) : value;
    }

    private void ReportUnsupported(string filter)
    {
        _guard.Aggregator?.Report(DiagnosticDescriptors.PdfFilterUnsupported, [new KeyValuePair<string, string>("filter", filter)]);
    }

    private readonly record struct Stage(PdfFilterKind Kind, PdfDictionary? Parameters);
}
