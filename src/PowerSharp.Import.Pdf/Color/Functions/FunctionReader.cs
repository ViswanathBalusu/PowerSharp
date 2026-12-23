// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Collections.Generic;
using PowerSharp.Formats;
using PowerSharp.Import.Pdf.Diagnostics;
using PowerSharp.Import.Pdf.Filters;
using PowerSharp.Import.Pdf.Syntax;

namespace PowerSharp.Import.Pdf.Color.Functions;

/// <summary>Reads functions (ISO 32000-2 section 7.10). A function that is an indirect object is read once.</summary>
internal sealed class FunctionReader
{
    // Stitching functions in stitching functions.
    private const int MaxNesting = 16;

    private readonly PdfObjectStore _store;
    private readonly PdfStreamDecoder _streams;
    private readonly Dictionary<PdfReference, PdfFunction?> _known = [];

    /// <summary>Initializes a reader.</summary>
    /// <param name="store">The store of the document.</param>
    /// <param name="streams">The decoder of its streams.</param>
    public FunctionReader(PdfObjectStore store, PdfStreamDecoder streams)
    {
        ArgumentNullException.ThrowIfNull(store);
        ArgumentNullException.ThrowIfNull(streams);
        _store = store;
        _streams = streams;
    }

    /// <summary>Reads a function.</summary>
    /// <param name="value">The function or a reference to it.</param>
    /// <returns>The function, or <see langword="null"/> when it is not valid. The caller reports that.</returns>
    public PdfFunction? Read(PdfObject? value)
    {
        return Read(value, 0);
    }

    private PdfFunction? Read(PdfObject? value, int depth)
    {
        _store.Guard.Tick();
        if (value is not PdfReference reference)
        {
            return Parse(_store.Resolve(value), depth);
        }

        if (!_known.TryGetValue(reference, out PdfFunction? function))
        {
            // A function that contains itself finds this entry.
            _known.Add(reference, null);
            function = Parse(_store.Resolve(reference), depth);
            _known[reference] = function;
        }

        return function;
    }

    private PdfFunction? Parse(PdfObject value, int depth)
    {
        PdfDictionary? dictionary = value switch
        {
            PdfStream stream => stream.Dictionary,
            PdfDictionary direct => direct,
            _ => null,
        };
        if (dictionary is null || depth >= MaxNesting || Numbers(dictionary, "Domain"u8) is not { } domain || !IsRange(domain))
        {
            return null;
        }

        double[]? range = Numbers(dictionary, "Range"u8);
        if (range is not null && !IsRange(range))
        {
            return null;
        }

        return _store.Resolve(dictionary.Get("FunctionType"u8)).AsInteger() switch
        {
            0 when range is not null && value is PdfStream stream => ReadSampled(stream, domain, range),
            2 when domain.Length == 2 => ReadExponential(dictionary, domain, range),
            3 when domain.Length == 2 => ReadStitching(dictionary, domain, range, depth),
            4 when range is not null && value is PdfStream stream =>
                PostScriptCalculator.Compile(_streams.Decode(stream).Data.Span, domain, range, _store.Guard, _store.Limits),
            _ => null,
        };
    }

    private PdfFunction? ReadSampled(PdfStream stream, double[] domain, double[] range)
    {
        PdfDictionary dictionary = stream.Dictionary;
        int inputs = domain.Length / 2;
        long? bits = _store.Resolve(dictionary.Get("BitsPerSample"u8)).AsInteger();
        PdfObject sizes = _store.Resolve(dictionary.Get("Size"u8));
        if (bits is null || !SampledFunction.IsValidDepth(bits.Value) || (sizes is PdfArray array ? array.Count : 1) != inputs)
        {
            return null;
        }

        ImportLimit limit = _store.Limits[PdfLimitKind.MaxFunctionSamples];
        int[] size = new int[inputs];
        double[] encode = new double[domain.Length];
        long total = range.Length / 2;
        for (int i = 0; i < inputs; i++)
        {
            long? count = (sizes is PdfArray list ? _store.Resolve(list[i]) : sizes).AsInteger();
            if (count is null or < 1)
            {
                return null;
            }

            if (count > limit.Value / total)
            {
                return Refuse(domain, range);
            }

            total *= count.Value;
            size[i] = (int)count.Value;
            encode[(2 * i) + 1] = size[i] - 1;
        }

        // The corners of a cell are the work of one evaluation.
        if (SampledFunction.CountCorners(size) > _store.Limits.MaxType4Operations)
        {
            return Refuse(domain, range);
        }

        encode = Optional(dictionary, "Encode"u8, encode);
        double[] decode = Optional(dictionary, "Decode"u8, range);
        ReadOnlyMemory<byte> samples = _streams.Decode(stream).Data;
        if (samples.Length < ((total * bits.Value) + 7) / 8)
        {
            Recovered();
        }

        return new SampledFunction(domain, range, size, (int)bits.Value, encode, decode, samples);
    }

    private ExponentialFunction? ReadExponential(PdfDictionary dictionary, double[] domain, double[]? range)
    {
        double[] start = Numbers(dictionary, "C0"u8) ?? [0];
        double[] end = Numbers(dictionary, "C1"u8) ?? [1];
        return _store.Resolve(dictionary.Get("N"u8)).AsNumber() is { } exponent && start.Length == end.Length && start.Length is > 0 and <= PdfFunction.MaxValues
            && (range is null || range.Length == 2 * start.Length)
            ? new ExponentialFunction(domain, range, start, end, exponent)
            : null;
    }

    private StitchingFunction? ReadStitching(PdfDictionary dictionary, double[] domain, double[]? range, int depth)
    {
        if (_store.Resolve(dictionary.Get("Functions"u8)) is not PdfArray { Count: > 0 } list || Numbers(dictionary, "Bounds"u8) is not { } bounds
            || Numbers(dictionary, "Encode"u8) is not { } encode || bounds.Length != list.Count - 1 || encode.Length != 2 * list.Count)
        {
            return null;
        }

        for (int i = 1; i < bounds.Length; i++)
        {
            if (bounds[i] < bounds[i - 1])
            {
                return null;
            }
        }

        var functions = new PdfFunction[list.Count];
        for (int i = 0; i < functions.Length; i++)
        {
            if (Read(list[i], depth + 1) is not { InputCount: 1 } function || (i > 0 && function.OutputCount != functions[0].OutputCount))
            {
                return null;
            }

            functions[i] = function;
        }

        return range is null || range.Length == 2 * functions[0].OutputCount ? new StitchingFunction(domain, range, functions, bounds, encode) : null;
    }

    // A function over the limit of its samples is one that always returns the minimum of its range (spec 31 section 8.2).
    private ExponentialFunction Refuse(double[] domain, double[] range)
    {
        Recovered();
        double[] minimum = new double[range.Length / 2];
        for (int i = 0; i < minimum.Length; i++)
        {
            minimum[i] = range[2 * i];
        }

        return new ExponentialFunction(domain, range, minimum, minimum, 1);
    }

    private double[]? Numbers(PdfDictionary dictionary, ReadOnlySpan<byte> key)
    {
        return PdfNumbers.Read(dictionary.Get(key), _store.Resolve);
    }

    private double[] Optional(PdfDictionary dictionary, ReadOnlySpan<byte> key, double[] fallback)
    {
        PdfObject? value = dictionary.Get(key);
        if (_store.Resolve(value).IsNull)
        {
            return fallback;
        }

        if (PdfNumbers.Read(value, _store.Resolve) is { } numbers && numbers.Length == fallback.Length)
        {
            return numbers;
        }

        Recovered();
        return fallback;
    }

    private static bool IsRange(double[] range)
    {
        for (int i = 0; i + 1 < range.Length; i += 2)
        {
            if (range[i] > range[i + 1])
            {
                return false;
            }
        }

        return range.Length is >= 2 and <= 2 * PdfFunction.MaxValues && range.Length % 2 == 0;
    }

    private void Recovered()
    {
        _store.Guard.Aggregator?.Report(DiagnosticDescriptors.PdfSyntaxRecovered);
    }
}
