// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Collections.Generic;
using System.Collections.Immutable;
using PowerSharp.Import.Pdf.Color;
using PowerSharp.Import.Pdf.Color.Functions;
using PowerSharp.Import.Pdf.Document;
using PowerSharp.Import.Pdf.Syntax;

namespace PowerSharp.Import.Pdf.Paint;

/// <summary>The colors of a shading: its color space and its functions (ISO 32000-2 section 8.7.4.5.1).</summary>
internal sealed class ShadingColor
{
    private readonly PdfColorSpace _space;
    private readonly PdfFunction[] _functions;

    /// <summary>Initializes the colors.</summary>
    /// <param name="space">The color space.</param>
    /// <param name="functions">None, one with a result for each component, or one for each component.</param>
    public ShadingColor(PdfColorSpace space, params PdfFunction[] functions)
    {
        ArgumentNullException.ThrowIfNull(space);
        ArgumentNullException.ThrowIfNull(functions);
        _space = space;
        _functions = functions;
        ValueCount = functions.Length == 0 ? space.Components : functions[0].InputCount;
    }

    /// <summary>Gets the number of values that a color is computed from: the components of the color space, or the inputs of the functions.</summary>
    public int ValueCount { get; }

    /// <summary>Gets a value that tells whether a function lies between the values and the color.</summary>
    public bool HasFunction => _functions.Length != 0;

    /// <summary>Computes a color.</summary>
    /// <param name="values">As many values as <see cref="ValueCount"/> says.</param>
    /// <returns>The color.</returns>
    public PdfRgb Evaluate(ReadOnlySpan<double> values)
    {
        Span<double> components = stackalloc double[PdfColorSpace.MaxComponents];
        components = components[.._space.Components];
        if (_functions.Length == 0)
        {
            values.CopyTo(components);
        }
        else if (_functions.Length == 1)
        {
            _functions[0].Evaluate(values, components);
        }
        else
        {
            for (int i = 0; i < _functions.Length; i++)
            {
                _functions[i].Evaluate(values, components.Slice(i, 1));
            }
        }

        _space.Clamp(components);
        return _space.ToRgb(components);
    }
}

/// <summary>A shading (ISO 32000-2 section 8.7.4.5), which does not change after it was read.</summary>
/// <param name="Color">Its colors.</param>
/// <param name="Background">The color outside of its geometry when it is used as a pattern, or <see langword="null"/>. <c>sh</c> ignores it.</param>
/// <param name="Box">The box that clips it, in its own space, or <see langword="null"/>.</param>
internal abstract record PdfShading(ShadingColor Color, PdfRgb? Background, PdfRectangle? Box);

/// <summary>Type 1: a function of the place.</summary>
/// <param name="Color">Its colors.</param>
/// <param name="Background">The color outside of its geometry, or <see langword="null"/>.</param>
/// <param name="Box">The box that clips it, or <see langword="null"/>.</param>
/// <param name="Domain">The rectangle of inputs.</param>
/// <param name="Matrix">The matrix from the inputs to the space of the shading.</param>
internal sealed record FunctionShading(ShadingColor Color, PdfRgb? Background, PdfRectangle? Box, PdfRectangle Domain, PdfMatrix Matrix) : PdfShading(Color, Background, Box);

/// <summary>Type 2: colors along a line.</summary>
/// <param name="Color">Its colors.</param>
/// <param name="Background">The color outside of its geometry, or <see langword="null"/>.</param>
/// <param name="Box">The box that clips it, or <see langword="null"/>.</param>
/// <param name="Start">The start of the axis.</param>
/// <param name="End">The end of the axis.</param>
/// <param name="First">The input of the functions at the start.</param>
/// <param name="Last">The input of the functions at the end.</param>
/// <param name="ExtendStart">Whether the first color continues in front of the start.</param>
/// <param name="ExtendEnd">Whether the last color continues behind the end.</param>
internal sealed record AxialShading(
    ShadingColor Color, PdfRgb? Background, PdfRectangle? Box, PdfPoint Start, PdfPoint End, double First, double Last, bool ExtendStart, bool ExtendEnd)
    : PdfShading(Color, Background, Box);

/// <summary>Type 3: colors between two circles.</summary>
/// <param name="Color">Its colors.</param>
/// <param name="Background">The color outside of its geometry, or <see langword="null"/>.</param>
/// <param name="Box">The box that clips it, or <see langword="null"/>.</param>
/// <param name="Start">The center of the first circle.</param>
/// <param name="StartRadius">Its radius.</param>
/// <param name="End">The center of the last circle.</param>
/// <param name="EndRadius">Its radius.</param>
/// <param name="First">The input of the functions at the first circle.</param>
/// <param name="Last">The input of the functions at the last circle.</param>
/// <param name="ExtendStart">Whether the shading continues beyond the first circle.</param>
/// <param name="ExtendEnd">Whether the shading continues beyond the last circle.</param>
internal sealed record RadialShading(
    ShadingColor Color, PdfRgb? Background, PdfRectangle? Box, PdfPoint Start, double StartRadius, PdfPoint End, double EndRadius, double First, double Last,
    bool ExtendStart, bool ExtendEnd) : PdfShading(Color, Background, Box);

/// <summary>Types 4 and 5: triangles with a color at each corner.</summary>
/// <param name="Color">Its colors.</param>
/// <param name="Background">The color outside of its geometry, or <see langword="null"/>.</param>
/// <param name="Box">The box that clips it, or <see langword="null"/>.</param>
/// <param name="Points">The vertices.</param>
/// <param name="Values">The values of the vertices, <see cref="ShadingColor.ValueCount"/> for each.</param>
/// <param name="Triangles">Three indices of vertices for each triangle.</param>
internal sealed record TriangleShading(
    ShadingColor Color, PdfRgb? Background, PdfRectangle? Box, ImmutableArray<PdfPoint> Points, ImmutableArray<float> Values, ImmutableArray<int> Triangles)
    : PdfShading(Color, Background, Box);

/// <summary>
/// Types 6 and 7: Bézier patches with a color at each corner. A Coons patch is held as the tensor-product patch that is the same surface (section 8.7.4.5.8).
/// </summary>
/// <param name="Color">Its colors.</param>
/// <param name="Background">The color outside of its geometry, or <see langword="null"/>.</param>
/// <param name="Box">The box that clips it, or <see langword="null"/>.</param>
/// <param name="Points">The 16 control points of each patch, p00, p01, ... p33.</param>
/// <param name="Values">The values at p00, p03, p33 and p30 of each patch, <see cref="ShadingColor.ValueCount"/> for each corner.</param>
internal sealed record PatchShading(ShadingColor Color, PdfRgb? Background, PdfRectangle? Box, ImmutableArray<PdfPoint> Points, ImmutableArray<float> Values)
    : PdfShading(Color, Background, Box)
{
    /// <summary>The number of control points of a patch.</summary>
    public const int PointsPerPatch = 16;

    /// <summary>Gets the number of patches.</summary>
    public int Count => Points.Length / PointsPerPatch;
}

/// <summary>Reads shadings (spec 31 FR-IMP-240).</summary>
internal sealed class ShadingReader
{
    private const double MaxCoordinate = 1e9;

    private readonly PdfDocument _document;
    private readonly PdfObjectStore _store;
    private readonly ColorSpaceReader _spaces;
    private readonly FunctionReader _functions;
    private readonly Dictionary<PdfReference, PdfShading?> _known = [];

    /// <summary>Initializes a reader.</summary>
    /// <param name="document">The document.</param>
    /// <param name="spaces">The reader of the color spaces.</param>
    /// <param name="functions">The reader of the functions.</param>
    public ShadingReader(PdfDocument document, ColorSpaceReader spaces, FunctionReader functions)
    {
        ArgumentNullException.ThrowIfNull(document);
        ArgumentNullException.ThrowIfNull(spaces);
        ArgumentNullException.ThrowIfNull(functions);
        _document = document;
        _store = document.Store;
        _spaces = spaces;
        _functions = functions;
    }

    /// <summary>Forgets the shadings that were read, whose meshes can be large.</summary>
    public void Clear()
    {
        _known.Clear();
    }

    /// <summary>Reads a shading.</summary>
    /// <param name="value">The shading: a dictionary, or a stream with mesh data.</param>
    /// <param name="resources">The resources in which its color space is looked up.</param>
    /// <returns>The shading, or <see langword="null"/> when it cannot be used.</returns>
    /// <exception cref="PowerSharp.Primitives.Diagnostics.ResourceLimitExceededException">A limit that throws is exceeded.</exception>
    public PdfShading? Read(PdfObject? value, PdfDictionary resources)
    {
        ArgumentNullException.ThrowIfNull(resources);
        if (value is not PdfReference reference)
        {
            return Parse(_store.Resolve(value), resources);
        }

        if (!_known.TryGetValue(reference, out PdfShading? shading))
        {
            shading = Parse(_store.Resolve(reference), resources);
            _known.Add(reference, shading);
        }

        return shading;
    }

    private PdfShading? Parse(PdfObject value, PdfDictionary resources)
    {
        PdfDictionary? dictionary = value.AsStream()?.Dictionary ?? value.AsDictionary();
        if (dictionary is null || _store.Resolve(dictionary.Get("ShadingType"u8)).AsInteger() is not { } type
            || _spaces.Read(dictionary.Get("ColorSpace"u8), resources) is not { Kind: not PdfColorSpaceKind.Pattern } space
            || ReadFunctions(dictionary.Get("Function"u8)) is not { } functions)
        {
            return null;
        }

        int inputs = type == 1 ? 2 : 1;
        if (!IsUsable(functions, space, inputs) || (functions.Length == 0 && type <= 3))
        {
            return null;
        }

        var color = new ShadingColor(space, functions);
        PdfRgb? background = ReadBackground(dictionary, space);
        PdfRectangle? box = PdfRectangle.Read(dictionary.Get("BBox"u8), _store.Resolve);
        return type switch
        {
            1 => ReadFunctionShading(dictionary, color, background, box),
            2 => ReadAxial(dictionary, color, background, box),
            3 => ReadRadial(dictionary, color, background, box),
            >= 4 and <= 7 when value is PdfStream stream => MeshReader.Read(_document, stream, (int)type, color, background, box),
            _ => null,
        };
    }

    // An empty array for a shading without functions; null when there is a function that cannot be used.
    private PdfFunction[]? ReadFunctions(PdfObject? value)
    {
        PdfObject resolved = _store.Resolve(value);
        if (resolved.IsNull)
        {
            return [];
        }

        if (resolved is not PdfArray array)
        {
            return _functions.Read(value) is { } single ? [single] : null;
        }

        if (array.Count is 0 or > PdfColorSpace.MaxComponents)
        {
            return null;
        }

        var functions = new PdfFunction[array.Count];
        for (int i = 0; i < functions.Length; i++)
        {
            if (_functions.Read(array[i]) is not { } function)
            {
                return null;
            }

            functions[i] = function;
        }

        return functions;
    }

    private static bool IsUsable(PdfFunction[] functions, PdfColorSpace space, int inputs)
    {
        foreach (PdfFunction function in functions)
        {
            if (function.InputCount != inputs || function.OutputCount != (functions.Length == 1 ? space.Components : 1))
            {
                return false;
            }
        }

        // Table 77: the result of a function is not an index.
        return functions.Length == 0 || (space.Kind != PdfColorSpaceKind.Indexed && (functions.Length == 1 || functions.Length == space.Components));
    }

    private PdfRgb? ReadBackground(PdfDictionary dictionary, PdfColorSpace space)
    {
        PdfObject? value = dictionary.Get("Background"u8);
        if (_store.Resolve(value).IsNull)
        {
            return null;
        }

        if (PdfNumbers.Read(value, _store.Resolve) is not { } components || components.Length != space.Components)
        {
            Recovered();
            return null;
        }

        space.Clamp(components);
        return space.ToRgb(components);
    }

    private FunctionShading? ReadFunctionShading(PdfDictionary dictionary, ShadingColor color, PdfRgb? background, PdfRectangle? box)
    {
        double[] domain = Optional(dictionary, "Domain"u8, [0, 1, 0, 1]);
        PdfMatrix matrix = PdfMatrix.Read(dictionary.Get("Matrix"u8), _store.Resolve) ?? PdfMatrix.Identity;
        var rectangle = new PdfRectangle(domain[0], domain[2], domain[1], domain[3]);
        return rectangle.IsEmpty || !matrix.IsInvertible ? null : new FunctionShading(color, background, box, rectangle, matrix);
    }

    private AxialShading? ReadAxial(PdfDictionary dictionary, ShadingColor color, PdfRgb? background, PdfRectangle? box)
    {
        if (ReadCoordinates(dictionary, 4) is not { } at)
        {
            return null;
        }

        double[] domain = Optional(dictionary, "Domain"u8, [0, 1]);
        (bool start, bool end) = ReadExtend(dictionary);
        return new AxialShading(color, background, box, new PdfPoint(at[0], at[1]), new PdfPoint(at[2], at[3]), domain[0], domain[1], start, end);
    }

    private RadialShading? ReadRadial(PdfDictionary dictionary, ShadingColor color, PdfRgb? background, PdfRectangle? box)
    {
        if (ReadCoordinates(dictionary, 6) is not { } at || at[2] < 0 || at[5] < 0)
        {
            return null;
        }

        double[] domain = Optional(dictionary, "Domain"u8, [0, 1]);
        (bool start, bool end) = ReadExtend(dictionary);
        return new RadialShading(color, background, box, new PdfPoint(at[0], at[1]), at[2], new PdfPoint(at[3], at[4]), at[5], domain[0], domain[1], start, end);
    }

    private double[]? ReadCoordinates(PdfDictionary dictionary, int count)
    {
        double[]? numbers = PdfNumbers.Read(dictionary.Get("Coords"u8), _store.Resolve);
        return numbers?.Length == count && Array.TrueForAll(numbers, static number => Math.Abs(number) <= MaxCoordinate) ? numbers : null;
    }

    private (bool Start, bool End) ReadExtend(PdfDictionary dictionary)
    {
        return _store.Resolve(dictionary.Get("Extend"u8)) is PdfArray { Count: 2 } array
            ? (_store.Resolve(array[0]).AsBoolean() == true, _store.Resolve(array[1]).AsBoolean() == true)
            : (false, false);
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

    private void Recovered()
    {
        _store.Guard.Aggregator?.Report(Diagnostics.DiagnosticDescriptors.PdfSyntaxRecovered);
    }
}
