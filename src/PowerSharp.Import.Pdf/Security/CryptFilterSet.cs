// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using PowerSharp.Import.Pdf.Syntax;

namespace PowerSharp.Import.Pdf.Security;

/// <summary>How a crypt filter encrypts (ISO 32000-2 table 25).</summary>
internal enum PdfCryptMethod : byte
{
    /// <summary>The data is not encrypted: the <c>Identity</c> filter, and the method <c>None</c>.</summary>
    Identity = 0,

    /// <summary><c>V2</c>, and every file before crypt filters: RC4 with a key for each object.</summary>
    Rc4,

    /// <summary><c>AESV2</c>: AES-128 in CBC mode with a key for each object.</summary>
    AesV2,

    /// <summary><c>AESV3</c>: AES-256 in CBC mode with the file key.</summary>
    AesV3,

    /// <summary>A method that the standard does not define, or a filter that <c>/CF</c> does not have.</summary>
    Unsupported,
}

/// <summary>
/// The crypt filters of a document (ISO 32000-2 section 7.6.6, spec 31 FR-IMP-083): the methods that <c>/StmF</c>, <c>/StrF</c> and <c>/EFF</c> name through
/// <c>/CF</c>.
/// </summary>
internal sealed class CryptFilterSet
{
    private readonly PdfDictionary? _filters;
    private readonly Func<PdfObject?, PdfObject> _resolve;

    private CryptFilterSet(PdfDictionary? filters, Func<PdfObject?, PdfObject> resolve)
    {
        _filters = filters;
        _resolve = resolve;
    }

    /// <summary>Gets the method of the streams.</summary>
    public PdfCryptMethod Streams { get; private init; }

    /// <summary>Gets the method of the strings.</summary>
    public PdfCryptMethod Strings { get; private init; }

    /// <summary>Gets the method of embedded files; that of the streams when <c>/EFF</c> is absent.</summary>
    public PdfCryptMethod EmbeddedFiles { get; private init; }

    /// <summary>Gets a value that tells whether every method that the document uses by default is supported.</summary>
    public bool IsSupported => Streams != PdfCryptMethod.Unsupported && Strings != PdfCryptMethod.Unsupported && EmbeddedFiles != PdfCryptMethod.Unsupported;

    /// <summary>Reads the crypt filters of an encryption dictionary.</summary>
    /// <param name="encryption">The encryption dictionary.</param>
    /// <param name="version">Its <c>/V</c> entry: crypt filters exist from version 4.</param>
    /// <param name="resolve">Resolves an indirect value.</param>
    /// <returns>The filters.</returns>
    public static CryptFilterSet Read(PdfDictionary encryption, long version, Func<PdfObject?, PdfObject> resolve)
    {
        if (version < 4)
        {
            return new CryptFilterSet(null, resolve) { Streams = PdfCryptMethod.Rc4, Strings = PdfCryptMethod.Rc4, EmbeddedFiles = PdfCryptMethod.Rc4 };
        }

        var set = new CryptFilterSet(resolve(encryption.Get("CF"u8)).AsDictionary(), resolve);
        PdfCryptMethod streams = set.Find(resolve(encryption.Get("StmF"u8)).AsName());
        PdfName? embedded = resolve(encryption.Get("EFF"u8)).AsName();
        return new CryptFilterSet(set._filters, resolve)
        {
            Streams = streams,
            Strings = set.Find(resolve(encryption.Get("StrF"u8)).AsName()),
            EmbeddedFiles = embedded is null ? streams : set.Find(embedded),
        };
    }

    /// <summary>Finds the method of a crypt filter by its name, as the <c>Crypt</c> filter of a stream gives it.</summary>
    /// <param name="name">The name; <see langword="null"/> is <c>Identity</c>, the default of every entry that names a crypt filter.</param>
    /// <returns>The method.</returns>
    public PdfCryptMethod Find(PdfName? name)
    {
        if (name is null || name.Equals("Identity"u8))
        {
            return PdfCryptMethod.Identity;
        }

        PdfDictionary? filter = _resolve(_filters?.Get(name)).AsDictionary();
        if (filter is null)
        {
            return PdfCryptMethod.Unsupported;
        }

        return _resolve(filter.Get("CFM"u8)).AsName()?.Text switch
        {
            null or "None" => PdfCryptMethod.Identity,
            "V2" => PdfCryptMethod.Rc4,
            "AESV2" => PdfCryptMethod.AesV2,
            "AESV3" => PdfCryptMethod.AesV3,
            _ => PdfCryptMethod.Unsupported,
        };
    }
}
