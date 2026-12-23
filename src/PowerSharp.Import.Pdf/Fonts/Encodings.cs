// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Text;
using System.Threading;
using PowerSharp.Import.Pdf.Syntax;

namespace PowerSharp.Import.Pdf.Fonts;

/// <summary>The encoding of a simple font: a character name, or nothing, for each of the 256 codes (ISO 32000-2 section 9.6.5, T31.11.02, FR-IMP-184).</summary>
internal sealed class SimpleEncoding
{
    private readonly string?[] _names;
    private readonly bool[]? _differences;

    /// <summary>Initializes a new instance of the <see cref="SimpleEncoding"/> class.</summary>
    /// <param name="names">The names of the 256 codes; the instance keeps the array.</param>
    /// <param name="differences">The codes that a <c>/Differences</c> array sets, if any.</param>
    public SimpleEncoding(string?[] names, bool[]? differences = null)
    {
        ArgumentNullException.ThrowIfNull(names);
        ArgumentOutOfRangeException.ThrowIfNotEqual(names.Length, 256);
        _names = names;
        _differences = differences;
    }

    /// <summary>Gets the names of the codes 0 to 255.</summary>
    public ReadOnlySpan<string?> Names => _names;

    /// <summary>Gets the name of a code.</summary>
    /// <param name="code">The code.</param>
    /// <returns>The name, or <see langword="null"/>.</returns>
    public string? this[int code] => (uint)code < 256 ? _names[code] : null;

    /// <summary>Gets a value that tells whether <c>/Differences</c> gives the name of a code.</summary>
    /// <param name="code">The code.</param>
    /// <returns>Whether it does.</returns>
    public bool IsDifference(int code)
    {
        return _differences is not null && (uint)code < 256 && _differences[code];
    }

    /// <summary>Finds the first code of a name.</summary>
    /// <param name="name">The name.</param>
    /// <returns>The code, or -1.</returns>
    public int IndexOf(string name)
    {
        return Array.IndexOf(_names, name);
    }

    /// <summary>Makes the encoding with the names of another one for the codes that have none here.</summary>
    /// <param name="other">The other encoding.</param>
    /// <returns>The combined encoding.</returns>
    public SimpleEncoding FillFrom(SimpleEncoding other)
    {
        ArgumentNullException.ThrowIfNull(other);
        string?[] names = (string?[])_names.Clone();
        for (int code = 0; code < names.Length; code++)
        {
            names[code] ??= other._names[code];
        }

        return new SimpleEncoding(names, _differences);
    }

    /// <summary>Applies a <c>/Differences</c> array (section 9.6.5.1): a number sets the code, and each name goes to the next code.</summary>
    /// <param name="differences">The array.</param>
    /// <param name="store">Resolves references.</param>
    /// <returns>The changed encoding.</returns>
    public SimpleEncoding Apply(PdfArray differences, PdfObjectStore store)
    {
        ArgumentNullException.ThrowIfNull(differences);
        ArgumentNullException.ThrowIfNull(store);
        string?[] names = (string?[])_names.Clone();
        bool[] changed = _differences is null ? new bool[256] : (bool[])_differences.Clone();
        long code = 0;
        foreach (PdfObject item in differences.Items)
        {
            store.Guard.Tick();
            PdfObject value = store.Resolve(item);
            if (value.AsNumber() is { } number)
            {
                code = (long)Math.Clamp(number, -1, 256);
            }
            else if (value.AsName() is { } name)
            {
                if (code is >= 0 and < 256)
                {
                    names[code] = name.Text;
                    changed[code] = true;
                }

                code = Math.Min(code + 1, 256);
            }
        }

        return new SimpleEncoding(names, changed);
    }
}

/// <summary>The predefined encodings of ISO 32000-2 Annex D (T31.11.02, FR-IMP-184).</summary>
internal static class Encodings
{
    private const int FirstUnusedWinAnsi = 0x21;

    private static readonly Lazy<SimpleEncoding> s_standard = Make(static () => Read(EncodingTables.Standard));
    private static readonly Lazy<SimpleEncoding> s_macRoman = Make(static () => Read(EncodingTables.MacRoman));
    private static readonly Lazy<SimpleEncoding> s_winAnsi = Make(ReadWinAnsi);
    private static readonly Lazy<SimpleEncoding> s_macExpert = Make(static () => Read(EncodingTables.MacExpert));
    private static readonly Lazy<SimpleEncoding> s_pdfDoc = Make(static () => Read(EncodingTables.PdfDoc));
    private static readonly Lazy<SimpleEncoding> s_symbol = Make(static () => Read(EncodingTables.Symbol));
    private static readonly Lazy<SimpleEncoding> s_zapfDingbats = Make(static () => Read(EncodingTables.ZapfDingbats));

    /// <summary>Gets an encoding without names.</summary>
    public static SimpleEncoding Empty { get; } = new(new string?[256]);

    /// <summary>Gets <c>StandardEncoding</c>.</summary>
    public static SimpleEncoding Standard => s_standard.Value;

    /// <summary>Gets <c>MacRomanEncoding</c>.</summary>
    public static SimpleEncoding MacRoman => s_macRoman.Value;

    /// <summary>Gets <c>WinAnsiEncoding</c>; its unused codes above 32 stand for the bullet (Table D.1, note 3).</summary>
    public static SimpleEncoding WinAnsi => s_winAnsi.Value;

    /// <summary>Gets <c>MacExpertEncoding</c>.</summary>
    public static SimpleEncoding MacExpert => s_macExpert.Value;

    /// <summary>Gets <c>PDFDocEncoding</c>.</summary>
    public static SimpleEncoding PdfDoc => s_pdfDoc.Value;

    /// <summary>Gets the built-in encoding of the Symbol font.</summary>
    public static SimpleEncoding Symbol => s_symbol.Value;

    /// <summary>Gets the built-in encoding of the ZapfDingbats font.</summary>
    public static SimpleEncoding ZapfDingbats => s_zapfDingbats.Value;

    /// <summary>Finds a base encoding by the name that a font dictionary gives.</summary>
    /// <param name="name">The name.</param>
    /// <returns>The encoding, or <see langword="null"/> for any other name.</returns>
    public static SimpleEncoding? Find(PdfName? name)
    {
        return name?.Text switch
        {
            "StandardEncoding" => Standard,
            "MacRomanEncoding" => MacRoman,
            "WinAnsiEncoding" => WinAnsi,
            "MacExpertEncoding" => MacExpert,
            "PDFDocEncoding" => PdfDoc,
            _ => null,
        };
    }

    private static Lazy<SimpleEncoding> Make(Func<SimpleEncoding> read)
    {
        return new Lazy<SimpleEncoding>(read, LazyThreadSafetyMode.ExecutionAndPublication);
    }

    private static SimpleEncoding ReadWinAnsi()
    {
        string?[] names = Read(EncodingTables.WinAnsi).Names.ToArray();
        for (int code = FirstUnusedWinAnsi; code < names.Length; code++)
        {
            names[code] ??= "bullet";
        }

        return new SimpleEncoding(names);
    }

    private static SimpleEncoding Read(ReadOnlySpan<byte> table)
    {
        string?[] names = new string?[256];
        int code = 0;
        foreach (Range field in table.Split((byte)' '))
        {
            ReadOnlySpan<byte> name = table[field];
            if (code < names.Length && !name.IsEmpty)
            {
                names[code] = Encoding.ASCII.GetString(name);
            }

            code++;
        }

        return new SimpleEncoding(names);
    }
}
