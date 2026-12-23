// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Collections.Generic;
using PowerSharp.Import.Pdf.Color.Functions;
using PowerSharp.Import.Pdf.Diagnostics;
using PowerSharp.Import.Pdf.Document;
using PowerSharp.Import.Pdf.Syntax;

namespace PowerSharp.Import.Pdf.Color;

/// <summary>Reads the color spaces of a document (ISO 32000-2 section 8.6.3). A space that is an indirect object is read once.</summary>
internal sealed class ColorSpaceReader
{
    // Indexed over DeviceN over ICCBased with an alternate, all named by resources, stays below it.
    private const int MaxNesting = 8;

    private readonly PdfDocument _document;
    private readonly PdfObjectStore _store;
    private readonly FunctionReader _functions;
    private readonly Dictionary<PdfReference, PdfColorSpace?> _known = [];
    private DeviceCmykSpace? _cmyk;

    /// <summary>Initializes a reader.</summary>
    /// <param name="document">The document.</param>
    /// <param name="functions">The reader of the tint transforms.</param>
    public ColorSpaceReader(PdfDocument document, FunctionReader functions)
    {
        ArgumentNullException.ThrowIfNull(document);
        ArgumentNullException.ThrowIfNull(functions);
        _document = document;
        _store = document.Store;
        _functions = functions;
    }

    /// <summary>Gets DeviceCMYK, with the output intent of the document.</summary>
    public DeviceCmykSpace Cmyk => _cmyk ??= OutputIntent.FindCmyk(_document) is { } intent ? new DeviceCmykSpace(intent) : DeviceCmykSpace.Instance;

    /// <summary>Reads a color space.</summary>
    /// <param name="value">A name or an array, or a reference to one.</param>
    /// <param name="resources">The resources in which other names than those of the families are looked up.</param>
    /// <returns>The space, or <see langword="null"/> when the value is not a usable space.</returns>
    public PdfColorSpace? Read(PdfObject? value, PdfDictionary resources)
    {
        ArgumentNullException.ThrowIfNull(resources);
        return Read(value, resources, 0);
    }

    /// <summary>Gets the device space with a number of components.</summary>
    /// <param name="components">The number.</param>
    /// <returns>The space, or <see langword="null"/> when there is none.</returns>
    public PdfColorSpace? Device(int components)
    {
        return components switch
        {
            1 => DeviceGraySpace.Instance,
            3 => DeviceRgbSpace.Instance,
            4 => Cmyk,
            _ => null,
        };
    }

    private PdfColorSpace? Read(PdfObject? value, PdfDictionary resources, int depth)
    {
        if (depth >= MaxNesting)
        {
            return null;
        }

        // Only arrays are kept: a name can mean another space in other resources.
        if (value is PdfReference reference && _known.TryGetValue(reference, out PdfColorSpace? known))
        {
            return known;
        }

        PdfObject resolved = _store.Resolve(value);
        if (resolved is PdfName name)
        {
            return ReadName(name, resources, depth);
        }

        if (resolved is not PdfArray { Count: > 0 } array || _store.Resolve(array[0]) is not PdfName family)
        {
            return null;
        }

        PdfColorSpace? space = ReadArray(family, array, resources, depth);
        if (value is PdfReference key)
        {
            _known[key] = space;
        }

        return space;
    }

    private PdfColorSpace? ReadName(PdfName name, PdfDictionary resources, int depth)
    {
        switch (name.Text)
        {
            case "DeviceGray":
                return DeviceGraySpace.Instance;

            case "DeviceRGB":
                return DeviceRgbSpace.Instance;

            case "DeviceCMYK":
                return Cmyk;

            case "Pattern":
                return PatternSpace.Instance;

            default:
                PdfObject? named = _store.Resolve(resources.Get("ColorSpace"u8)).AsDictionary()?.Get(name);
                return named is null ? null : Read(named, resources, depth + 1);
        }
    }

    private PdfColorSpace? ReadArray(PdfName family, PdfArray array, PdfDictionary resources, int depth)
    {
        switch (family.Text)
        {
            case "CalGray":
                return ReadCie(PdfColorSpaceKind.CalGray, array) ?? DeviceGraySpace.Instance;

            case "CalRGB":
                return ReadCie(PdfColorSpaceKind.CalRgb, array) ?? DeviceRgbSpace.Instance;

            case "Lab":
                return ReadCie(PdfColorSpaceKind.Lab, array);

            case "ICCBased":
                return ReadIcc(array, resources, depth);

            case "Indexed" or "I":
                return ReadIndexed(array, resources, depth);

            case "Separation":
                return ReadTint(array, resources, depth, _store.Resolve(array[1]) is PdfName colorant ? [colorant] : null);

            case "DeviceN":
                return ReadTint(array, resources, depth, ReadNames(array[1]));

            case "Pattern":
                return array.Count == 1 ? PatternSpace.Instance
                    : Read(array[1], resources, depth + 1) is { Kind: not PdfColorSpaceKind.Pattern } underlying ? new PatternSpace(underlying)
                    : null;

            default:
                // [/DeviceRGB] and the like.
                return array.Count == 1 ? ReadName(family, resources, depth + 1) : null;
        }
    }

    // A damaged calibrated space is read as the device space of its family.
    private PdfColorSpace? ReadCie(PdfColorSpaceKind kind, PdfArray array)
    {
        PdfColorSpace? space = _store.Resolve(array[1]) is PdfDictionary dictionary ? CieSpaces.Read(kind, dictionary, _store.Resolve) : null;
        if (space is null)
        {
            Recovered();
        }

        return space;
    }

    private IccBasedSpace? ReadIcc(PdfArray array, PdfDictionary resources, int depth)
    {
        if (_store.Resolve(array[1]) is not PdfStream stream)
        {
            return null;
        }

        int components = _store.Resolve(stream.Dictionary.Get("N"u8)).AsInteger() is { } stated and (1 or 3 or 4) ? (int)stated : 0;
        double[]? range = PdfNumbers.Read(stream.Dictionary.Get("Range"u8), _store.Resolve);
        if (range is not null && !IsRange(range, components))
        {
            range = null;
            Recovered();
        }

        if (components != 0 && IccBasedSpace.FromProfile(_document.Streams.Decode(stream).Data.Span, components, range) is { } space)
        {
            return space;
        }

        PdfColorSpace? alternate = Read(stream.Dictionary.Get("Alternate"u8), resources, depth + 1);
        bool usable = alternate is { Kind: not PdfColorSpaceKind.Pattern } && (components == 0 || alternate.Components == components);
        alternate = usable ? alternate : Device(components);
        return alternate is null ? null : IccBasedSpace.FromAlternate(alternate, range);
    }

    private IndexedSpace? ReadIndexed(PdfArray array, PdfDictionary resources, int depth)
    {
        if (Read(array[1], resources, depth + 1) is not { Kind: not (PdfColorSpaceKind.Pattern or PdfColorSpaceKind.Indexed) } baseSpace
            || _store.Resolve(array[2]).AsInteger() is not { } stated)
        {
            return null;
        }

        int maxIndex = (int)Math.Clamp(stated, 0, IndexedSpace.MaxIndex);
        ReadOnlyMemory<byte> table = _store.Resolve(array[3]) switch
        {
            PdfString text => text.Memory,
            PdfStream stream => _document.Streams.Decode(stream).Data,
            _ => default,
        };
        if (maxIndex != stated || table.Length < (maxIndex + 1) * baseSpace.Components)
        {
            Recovered();
        }

        return new IndexedSpace(baseSpace, maxIndex, table.Span);
    }

    private TintSpace? ReadTint(PdfArray array, PdfDictionary resources, int depth, PdfName[]? names)
    {
        if (names is not { Length: > 0 and <= PdfColorSpace.MaxComponents })
        {
            return null;
        }

        if (Array.TrueForAll(names, static name => name.Equals("None"u8)))
        {
            return new TintSpace(names.Length, TintColorants.None, DeviceGraySpace.Instance, null);
        }

        if (names.Length == 1 && names[0].Equals("All"u8))
        {
            return new TintSpace(1, TintColorants.All, DeviceGraySpace.Instance, null);
        }

        PdfColorSpace? alternate = Read(array[2], resources, depth + 1);
        PdfFunction? transform = _functions.Read(array[3]);
        if (alternate is not { Kind: not (PdfColorSpaceKind.Pattern or PdfColorSpaceKind.Indexed or PdfColorSpaceKind.Tint) } || transform is null
            || transform.InputCount != names.Length || transform.OutputCount != alternate.Components)
        {
            Recovered();
            return new TintSpace(names.Length, TintColorants.Named, DeviceGraySpace.Instance, null);
        }

        return new TintSpace(names.Length, TintColorants.Named, alternate, new FunctionCache(transform));
    }

    private PdfName[]? ReadNames(PdfObject? value)
    {
        if (_store.Resolve(value) is not PdfArray { Count: <= PdfColorSpace.MaxComponents } array)
        {
            return null;
        }

        var names = new PdfName[array.Count];
        for (int i = 0; i < names.Length; i++)
        {
            if (_store.Resolve(array[i]) is not PdfName name)
            {
                return null;
            }

            names[i] = name;
        }

        return names;
    }

    private static bool IsRange(double[] range, int components)
    {
        for (int i = 0; i + 1 < range.Length; i += 2)
        {
            if (range[i] > range[i + 1])
            {
                return false;
            }
        }

        return range.Length == 2 * components;
    }

    private void Recovered()
    {
        _store.Guard.Aggregator?.Report(DiagnosticDescriptors.PdfSyntaxRecovered);
    }
}
