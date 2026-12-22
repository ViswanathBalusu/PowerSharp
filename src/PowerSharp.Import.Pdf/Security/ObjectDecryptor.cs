// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Collections.Generic;
using System.Security.Cryptography;
using PowerSharp.Formats;
using PowerSharp.Import.Pdf.Diagnostics;
using PowerSharp.Import.Pdf.Syntax;
using PowerSharp.Security.Ciphers;

namespace PowerSharp.Import.Pdf.Security;

/// <summary>
/// Decrypts the strings and streams of a document (ISO 32000-2 section 7.6.3, spec 31 FR-IMP-082 to FR-IMP-084) with the file key that
/// <see cref="SecurityHandlerFactory"/> found.
/// </summary>
/// <remarks>
/// <para>
/// These are not encrypted and stay as they are: cross-reference streams with the strings of their dictionary, the <c>/Contents</c> of a signature, and
/// the metadata stream when <c>/EncryptMetadata</c> is false. The encryption dictionary and the objects of object streams do not come here; the object store
/// knows which those are.
/// </para>
/// <para>
/// AES data that does not end in whole blocks or valid padding is kept as far as it decrypts, with PS3106. The decryptor owns the file key and clears it when
/// it is disposed; keys of objects are cleared after each use.
/// </para>
/// </remarks>
internal sealed class ObjectDecryptor : IDisposable
{
    private const int BlockLength = 16;

    private readonly byte[] _fileKey;
    private readonly bool _encryptMetadata;
    private readonly LimitGuard _guard;
    private readonly Func<PdfObject?, PdfObject> _resolve;
    private bool _disposed;

    /// <summary>Initializes a decryptor.</summary>
    /// <param name="fileKey">The file key; the decryptor takes ownership of the array.</param>
    /// <param name="filters">The crypt filters.</param>
    /// <param name="encryptMetadata">Whether the metadata stream is encrypted.</param>
    /// <param name="guard">The guard of the import.</param>
    /// <param name="resolve">Resolves an indirect value of a stream dictionary.</param>
    public ObjectDecryptor(byte[] fileKey, CryptFilterSet filters, bool encryptMetadata, LimitGuard guard, Func<PdfObject?, PdfObject> resolve)
    {
        ArgumentNullException.ThrowIfNull(fileKey);
        ArgumentNullException.ThrowIfNull(filters);
        ArgumentNullException.ThrowIfNull(guard);
        ArgumentNullException.ThrowIfNull(resolve);
        _fileKey = fileKey;
        Filters = filters;
        _encryptMetadata = encryptMetadata;
        _guard = guard;
        _resolve = resolve;
    }

    /// <summary>Gets the crypt filters.</summary>
    public CryptFilterSet Filters { get; }

    /// <summary>Decrypts the strings in an indirect object. The object is copied only where it holds strings.</summary>
    /// <param name="value">The value of the object.</param>
    /// <param name="reference">The number and generation of the object.</param>
    /// <returns>The value with its strings decrypted.</returns>
    public PdfObject DecryptStrings(PdfObject value, PdfReference reference)
    {
        if (Filters.Strings == PdfCryptMethod.Identity || (value is PdfStream stream && IsType(stream.Dictionary, "XRef"u8)))
        {
            return value;
        }

        return Visit(value, reference);
    }

    /// <summary>Decrypts the data of a stream.</summary>
    /// <param name="dictionary">The stream dictionary.</param>
    /// <param name="data">The data as the file has it.</param>
    /// <param name="reference">The number and generation of the stream object.</param>
    /// <returns>The data that the filters of the stream decode; the same memory when it is not encrypted.</returns>
    public ReadOnlyMemory<byte> DecryptStream(PdfDictionary dictionary, ReadOnlyMemory<byte> data, PdfReference reference)
    {
        PdfCryptMethod method = MethodOf(dictionary);
        return method == PdfCryptMethod.Identity || data.IsEmpty ? data : Decrypt(method, data.Span, reference);
    }

    /// <summary>Clears the file key.</summary>
    public void Dispose()
    {
        CryptographicOperations.ZeroMemory(_fileKey);
        _disposed = true;
    }

    private PdfCryptMethod MethodOf(PdfDictionary dictionary)
    {
        if (IsType(dictionary, "XRef"u8) || (!_encryptMetadata && IsType(dictionary, "Metadata"u8)))
        {
            return PdfCryptMethod.Identity;
        }

        // Section 7.4.10: a Crypt filter, which comes first, replaces the default of the document.
        PdfObject filter = _resolve(dictionary.Get("Filter"u8));
        PdfObject parameters = _resolve(dictionary.Get("DecodeParms"u8));
        PdfObject first = filter.AsArray() is { } names ? _resolve(names[0]) : filter;
        if (first.AsName() is { } name && name.Equals("Crypt"u8))
        {
            PdfDictionary? own = (parameters.AsArray() is { } list ? _resolve(list[0]) : parameters).AsDictionary();
            return Filters.Find(_resolve(own?.Get("Name"u8)).AsName());
        }

        return IsType(dictionary, "EmbeddedFile"u8) ? Filters.EmbeddedFiles : Filters.Streams;
    }

    private bool IsType(PdfDictionary dictionary, ReadOnlySpan<byte> type)
    {
        return _resolve(dictionary.Get("Type"u8)).AsName() is { } name && name.Equals(type);
    }

    // The parser bounds the nesting of the object, so the recursion is bounded too.
    private PdfObject Visit(PdfObject value, PdfReference reference)
    {
        switch (value)
        {
            case PdfString text:
                return text.Length == 0 ? text : PdfString.FromOwnedArray(Decrypt(Filters.Strings, text.Bytes, reference), text.IsHex);

            case PdfArray array:
                PdfObject[]? items = null;
                for (int i = 0; i < array.Count; i++)
                {
                    PdfObject item = array.Items[i];
                    PdfObject decrypted = Visit(item, reference);
                    if (!ReferenceEquals(item, decrypted))
                    {
                        items ??= array.Items.ToArray();
                        items[i] = decrypted;
                    }
                }

                return items is null ? array : PdfArray.FromOwnedArray(items);

            case PdfDictionary dictionary:
                return VisitDictionary(dictionary, reference);

            case PdfStream stream:
                PdfDictionary own = VisitDictionary(stream.Dictionary, reference);
                return ReferenceEquals(own, stream.Dictionary) ? stream : new PdfStream(own, stream.DataOffset, stream.DataLength);

            default:
                return value;
        }
    }

    private PdfDictionary VisitDictionary(PdfDictionary dictionary, PdfReference reference)
    {
        // Section 7.6.2: the contents of a signature. Its /Type is optional, but /ByteRange says what was signed.
        bool signature = dictionary.ContainsKey("Contents"u8)
            && (dictionary.ContainsKey("ByteRange"u8) || IsType(dictionary, "Sig"u8) || IsType(dictionary, "DocTimeStamp"u8));
        KeyValuePair<PdfName, PdfObject>[]? entries = null;
        for (int i = 0; i < dictionary.Count; i++)
        {
            PdfObject item = dictionary.Values[i];
            if (signature && dictionary.Keys[i].Equals("Contents"u8))
            {
                continue;
            }

            PdfObject decrypted = Visit(item, reference);
            if (ReferenceEquals(item, decrypted))
            {
                continue;
            }

            if (entries is null)
            {
                entries = new KeyValuePair<PdfName, PdfObject>[dictionary.Count];
                for (int j = 0; j < entries.Length; j++)
                {
                    entries[j] = new KeyValuePair<PdfName, PdfObject>(dictionary.Keys[j], dictionary.Values[j]);
                }
            }

            entries[i] = new KeyValuePair<PdfName, PdfObject>(dictionary.Keys[i], decrypted);
        }

        return entries is null ? dictionary : new PdfDictionary(entries);
    }

    private byte[] Decrypt(PdfCryptMethod method, ReadOnlySpan<byte> data, PdfReference reference)
    {
        ObjectDisposedException.ThrowIf(_disposed, this);
        _guard.Tick();
        switch (method)
        {
            case PdfCryptMethod.Identity:
                return data.ToArray();

            case PdfCryptMethod.Rc4:
            case PdfCryptMethod.AesV2:
                bool aes = method == PdfCryptMethod.AesV2;
                byte[] objectKey = LegacyKeyDerivation.DeriveObjectKey(_fileKey, reference.ObjectNumber, reference.Generation, aes);
                try
                {
                    if (aes)
                    {
                        return DecryptAes(objectKey, data);
                    }

                    byte[] plain = new byte[data.Length];
                    Rc4.Transform(objectKey, data, plain);
                    return plain;
                }
                finally
                {
                    CryptographicOperations.ZeroMemory(objectKey);
                }

            case PdfCryptMethod.AesV3:
                return DecryptAes(_fileKey, data);

            default:
                // A Crypt filter that names a filter the document does not have: nothing can be read.
                ReportDamage();
                return [];
        }
    }

    // FR-IMP-084: the initialization vector, whole blocks, and 1 to 16 bytes of padding that each hold their number.
    private byte[] DecryptAes(ReadOnlySpan<byte> key, ReadOnlySpan<byte> data)
    {
        int length = Math.Max(0, data.Length - BlockLength) / BlockLength * BlockLength;
        if (length == 0)
        {
            ReportDamage();
            return [];
        }

        using var aes = Aes.Create();
        aes.SetKey(key);
        byte[] plain = new byte[length];
        _ = aes.DecryptCbc(data.Slice(BlockLength, length), data[..BlockLength], plain, PaddingMode.None);
        int padding = plain[^1];
        if (length != data.Length - BlockLength || padding is 0 or > BlockLength || plain.AsSpan(length - padding).ContainsAnyExcept((byte)padding))
        {
            ReportDamage();
            return plain;
        }

        return plain.AsSpan(0, length - padding).ToArray();
    }

    private void ReportDamage()
    {
        _guard.Aggregator?.Report(DiagnosticDescriptors.PdfDecodeError);
    }
}
