// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Security.Cryptography;

namespace PowerSharp.Export.Pdf;

/// <summary>A PAdES baseline signature of the file (spec 27 section 6.16, FR-PDF-460): an invisible signature by a key of the caller.</summary>
public sealed record PdfSignatureOptions
{
    /// <summary>The smallest value of <see cref="ReservedContentsBytes"/>.</summary>
    internal const int MinReservedBytes = 4096;

    /// <summary>The largest value of <see cref="ReservedContentsBytes"/>.</summary>
    internal const int MaxReservedBytes = 262_144;

    /// <summary>Gets the certificate and the key that sign.</summary>
    public required PdfSigner Signer { get; init; }

    /// <summary>Gets the level. The default is <see cref="PadesLevel.BB"/>.</summary>
    public PadesLevel Level { get; init; } = PadesLevel.BB;

    /// <summary>Gets the hash: SHA-256, SHA-384 or SHA-512. The default is SHA-256.</summary>
    public HashAlgorithmName Digest { get; init; } = HashAlgorithmName.SHA256;

    /// <summary>Gets what obtains time-stamps; needed from <see cref="PadesLevel.BT"/> on.</summary>
    public PdfTimestampCallback? Timestamp { get; init; }

    /// <summary>Gets what obtains the validation data; needed from <see cref="PadesLevel.BLT"/> on.</summary>
    public PdfValidationDataCallback? ValidationData { get; init; }

    /// <summary>Gets why the document is signed, or <see langword="null"/>.</summary>
    public string? Reason { get; init; }

    /// <summary>Gets where the document is signed, or <see langword="null"/>.</summary>
    public string? Location { get; init; }

    /// <summary>Gets how the signer can be reached, or <see langword="null"/>.</summary>
    public string? ContactInfo { get; init; }

    /// <summary>Gets the signing time that the file states, or <see langword="null"/> for the time of <see cref="PdfExportOptions.Runtime"/>.</summary>
    public DateTimeOffset? SigningTime { get; init; }

    /// <summary>Gets the room for the signature in bytes, from 4,096 to 262,144. A larger signature fails the export with <c>PS2738</c>, which names the size that it needs.</summary>
    public int ReservedContentsBytes { get; init; } = 16_384;

    internal void Validate()
    {
        PdfOptionChecks.NotNull(Signer, nameof(Signer));
        PdfOptionChecks.Defined(Level, nameof(Level));
        PdfOptionChecks.Range(ReservedContentsBytes, MinReservedBytes, MaxReservedBytes, nameof(ReservedContentsBytes));
        Signer.RequireDigest(Digest);
        if (Level >= PadesLevel.BT && Timestamp is null)
        {
            throw new ArgumentException("A signature with a time-stamp (levels B-T, B-LT and B-LTA) needs the callback that obtains it.", nameof(Timestamp));
        }

        if (Level >= PadesLevel.BLT && ValidationData is null)
        {
            throw new ArgumentException("A signature with validation data (levels B-LT and B-LTA) needs the callback that obtains it.", nameof(ValidationData));
        }
    }
}
