// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Collections.Generic;
using PowerSharp.Formats;
using PowerSharp.Graphics.Text;
using PowerSharp.Import.Pdf.Diagnostics;
using PowerSharp.Import.Pdf.Filters;
using PowerSharp.Import.Pdf.Fonts.Cid;
using PowerSharp.Import.Pdf.Syntax;
using PowerSharp.Primitives.Limits;
using PowerSharp.Text.Fonts;

namespace PowerSharp.Import.Pdf.Fonts;

/// <summary>
/// Makes the fonts of a document from their dictionaries (ISO 32000-2 chapter 9, T31.11.01, FR-IMP-180): one object per dictionary. A font that cannot be read
/// is replaced by a substitute, so that the text of the page is not lost with it (FR-IMP-506).
/// </summary>
/// <remarks>Not thread-safe, like the object store.</remarks>
internal sealed class PdfFontFactory
{
    private readonly PdfObjectStore _store;
    private readonly PdfStreamDecoder _decoder;
    private readonly EmbeddedPrograms _programs;
    private readonly CMapLoader _cmaps;
    private readonly SubstituteFonts _substitutes;
    private readonly PdfFontFace.Cache _faces = new();
    private readonly Dictionary<PdfReference, PdfFont> _byReference = [];
    private readonly Dictionary<PdfDictionary, PdfFont> _byDictionary = new(ReferenceEqualityComparer.Instance);
    private PdfFont? _default;
    private bool _isFull;

    /// <summary>Initializes a new instance of the <see cref="PdfFontFactory"/> class.</summary>
    /// <param name="store">The objects of the file.</param>
    /// <param name="decoder">Decodes the streams.</param>
    /// <param name="provider">The fonts that stand for programs that are not embedded, or <see langword="null"/> for none.</param>
    public PdfFontFactory(PdfObjectStore store, PdfStreamDecoder decoder, IFontProvider? provider = null)
    {
        ArgumentNullException.ThrowIfNull(store);
        ArgumentNullException.ThrowIfNull(decoder);
        _store = store;
        _decoder = decoder;
        _programs = new EmbeddedPrograms(store, decoder);
        _cmaps = new CMapLoader(store, decoder);
        _substitutes = new SubstituteFonts(provider, store.Guard);
    }

    /// <summary>Gets the fonts that were replaced, for <see cref="ImportReport.FontSubstitutions"/>.</summary>
    public IReadOnlyList<FontSubstitution> Substitutions => _substitutes.Substitutions;

    /// <summary>Gets the font of a resource.</summary>
    /// <param name="value">The value of the font resource, best as the reference to it; anything but a dictionary gives a substitute.</param>
    /// <returns>The font, the same object for the same dictionary.</returns>
    public PdfFont Get(PdfObject? value)
    {
        var reference = value as PdfReference;
        if (reference is not null && _byReference.TryGetValue(reference, out PdfFont? font))
        {
            return font;
        }

        if (_store.Resolve(value).AsDictionary() is not { } dictionary)
        {
            return Default;
        }

        if (!_byDictionary.TryGetValue(dictionary, out font))
        {
            if (IsFull())
            {
                return Default;
            }

            font = Create(dictionary);
            _byDictionary.Add(dictionary, font);
        }

        if (reference is not null)
        {
            _byReference[reference] = font;
        }

        return font;
    }

    /// <summary>Finds the available font for text of a font that stays editable (FR-IMP-201), whether its program is embedded or not.</summary>
    /// <param name="font">The font.</param>
    /// <returns>The substitute; its family is that of the font when the machine has it.</returns>
    public SubstituteFont FindEditable(PdfFont font)
    {
        ArgumentNullException.ThrowIfNull(font);
        return font.Substitute ?? _substitutes.Find(font.Descriptor, StandardFonts.Find(font.Names), _programs.Load(font.Descriptor)?.Face, reason: "notAvailable");
    }

    /// <summary>Gets the font for text that has none in the file.</summary>
    public PdfFont Default => _default ??= CreateSimple(PdfDictionary.Empty);

    private bool IsFull()
    {
        _isFull = _isFull || _store.Guard.Check(_store.Limits[PdfLimitKind.MaxFonts], _byDictionary.Count + 1L) != LimitDecision.WithinLimit;
        return _isFull;
    }

    private PdfFont Create(PdfDictionary dictionary)
    {
        switch (_store.Resolve(dictionary.Get("Subtype"u8)).AsName()?.Text)
        {
            case "Type0":
                return CreateComposite(dictionary) ?? CreateUnknown(dictionary);
            case "Type3":
                FontDescriptor descriptor = ReadDescriptor(dictionary);
                return new Type3Font(_store, dictionary, descriptor, ReadEncoding(dictionary, out _) ?? Encodings.Empty, LoadToUnicode(dictionary));
            case "Type1" or "MMType1" or "TrueType":
                return CreateSimple(dictionary);

            // A CIDFont may only be the descendant of a Type 0 font, but names all that is needed.
            default:
                return CreateUnknown(dictionary);
        }
    }

    private PdfFont CreateUnknown(PdfDictionary dictionary)
    {
        PdfFont font = CreateSimple(dictionary);
        _substitutes.Report(font.Descriptor, font.Substitute?.Family ?? font.Names.Family, "unsupported");
        return font;
    }

    private SimpleFont CreateSimple(PdfDictionary dictionary)
    {
        FontDescriptor descriptor = ReadDescriptor(dictionary);
        EmbeddedProgram? program = _programs.Load(descriptor);
        StandardFont? standard = program is null ? StandardFonts.Find(descriptor.Names) : null;
        SubstituteFont? substitute = program is null ? _substitutes.Find(descriptor, standard) : null;
        IFontFaceRef face = GetFace(program, substitute, descriptor);
        SimpleEncoding? given = ReadEncoding(dictionary, out bool hasBase);
        SimpleEncoding encoding;
        bool hasNames = true;
        if (program is null)
        {
            // The names of Symbol and ZapfDingbats are in no other encoding, whatever the file says.
            encoding = standard?.BuiltInEncoding is { } builtIn ? Overlay(given, builtIn) : given is null || !hasBase ? (given ?? Encodings.Empty).FillFrom(Encodings.Standard) : given;
        }
        else if (program.HasNamedOutlines)
        {
            encoding = given is not null && hasBase ? given : (given ?? Encodings.Empty).FillFrom(program.ReadBuiltInEncoding() ?? Encodings.Standard);
        }
        else
        {
            hasNames = hasBase || !descriptor.IsSymbolic && descriptor.IsNonsymbolic;
            encoding = given ?? Encodings.Empty;
            encoding = hasNames ? encoding.FillFrom(Encodings.Standard) : encoding;
        }

        return new SimpleFont(
            descriptor,
            face,
            substitute,
            program,
            encoding,
            hasNames || given is not null,
            FontMetrics.Read(_store, dictionary, descriptor, face),
            LoadToUnicode(dictionary),
            standard,
            _store.Guard);
    }

    private Type0Font? CreateComposite(PdfDictionary dictionary)
    {
        PdfObject descendants = _store.Resolve(dictionary.Get("DescendantFonts"u8));
        PdfDictionary? cidFont = (descendants.AsArray() is { } array ? _store.Resolve(array[0]) : descendants).AsDictionary();
        if (cidFont is null)
        {
            return null;
        }

        string? baseFont = _store.Resolve(cidFont.Get("BaseFont"u8)).AsName()?.Text ?? _store.Resolve(dictionary.Get("BaseFont"u8)).AsName()?.Text;
        var descriptor = FontDescriptor.Read(_store, cidFont.Get("FontDescriptor"u8), baseFont);
        CMap? encoding = _cmaps.Load(dictionary.Get("Encoding"u8));
        if (encoding is null)
        {
            // Codes of two bytes are by far the most likely.
            _store.Guard.Aggregator?.Report(DiagnosticDescriptors.PdfSyntaxRecovered);
            encoding = CMap.IdentityH;
        }

        PdfDictionary? system = _store.Resolve(cidFont.Get("CIDSystemInfo"u8)).AsDictionary();
        string? registry = ReadText(system, "Registry"u8);
        string? ordering = ReadText(system, "Ordering"u8);
        if ((registry is null || ordering is null) && PredefinedCMaps.TryGetOrdering(encoding.Name, out string? implied))
        {
            (registry, ordering) = ("Adobe", implied);
        }

        EmbeddedProgram? program = _programs.Load(descriptor);
        SubstituteFont? substitute = program is null ? _substitutes.Find(descriptor, ordering: ordering) : null;
        ReadOnlyMemory<byte> cidToGid = program is not null && _store.Resolve(cidFont.Get("CIDToGIDMap"u8)).AsStream() is { } map ? _decoder.Decode(map).Data : default;
        return new Type0Font(
            descriptor,
            GetFace(program, substitute, descriptor),
            substitute,
            program,
            encoding,
            CidFontMetrics.Read(_store, cidFont),
            cidToGid,
            LoadToUnicode(dictionary),
            PredefinedCMaps.FindUnicode(registry, ordering),
            _store.Guard);
    }

    private static SimpleEncoding Overlay(SimpleEncoding? given, SimpleEncoding builtIn)
    {
        string?[] names = builtIn.Names.ToArray();
        bool[] differences = new bool[256];
        for (int code = 0; code < names.Length; code++)
        {
            if (given is not null && given.IsDifference(code))
            {
                names[code] = given[code];
                differences[code] = true;
            }
        }

        return new SimpleEncoding(names, differences);
    }

    private IFontFaceRef GetFace(EmbeddedProgram? program, SubstituteFont? substitute, FontDescriptor descriptor)
    {
        return program is not null ? _faces.Get(program.Face, descriptor) : substitute?.Face ?? PdfFontFace.Blank;
    }

    private FontDescriptor ReadDescriptor(PdfDictionary dictionary)
    {
        return FontDescriptor.Read(_store, dictionary.Get("FontDescriptor"u8), _store.Resolve(dictionary.Get("BaseFont"u8)).AsName()?.Text);
    }

    // The encoding as the dictionary gives it, or null; hasBase tells whether it names one of the predefined encodings.
    private SimpleEncoding? ReadEncoding(PdfDictionary dictionary, out bool hasBase)
    {
        PdfObject value = _store.Resolve(dictionary.Get("Encoding"u8));
        PdfDictionary? details = value.AsDictionary();
        SimpleEncoding? named = Encodings.Find(value.AsName() ?? _store.Resolve(details?.Get("BaseEncoding"u8)).AsName());
        hasBase = named is not null;
        return details is not null && _store.Resolve(details.Get("Differences"u8)).AsArray() is { } differences
            ? (named ?? Encodings.Empty).Apply(differences, _store)
            : named;
    }

    private CMap? LoadToUnicode(PdfDictionary dictionary)
    {
        return dictionary.Get("ToUnicode"u8) is { } value ? _cmaps.Load(value) : null;
    }

    private string? ReadText(PdfDictionary? dictionary, ReadOnlySpan<byte> key)
    {
        return dictionary is not null && _store.Resolve(dictionary.Get(key)).AsString() is { } text ? PdfTextString.Decode(text).Text : null;
    }
}
