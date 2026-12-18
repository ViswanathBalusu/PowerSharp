// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Security.Cryptography;

namespace PowerSharp.Export.Pdf.Security;

/// <summary>
/// The source of random bytes of the security handler (spec 27 FR-PDF-379): the callback of <see cref="PdfRandomFill"/> when the caller
/// supplied one, <see cref="RandomNumberGenerator.Fill(Span{byte})"/> otherwise. Every random value of an encrypted export (AES
/// initialization vectors, generated owner passwords, and later the file key, salts and identifier) comes through one instance, so a
/// deterministic callback makes the whole output reproducible.
/// </summary>
internal sealed class SecurityRandom
{
    private readonly PdfRandomFill? _fill;

    /// <summary>Creates a source.</summary>
    /// <param name="fill">The callback, or <see langword="null"/> for the platform's cryptographic generator.</param>
    public SecurityRandom(PdfRandomFill? fill)
    {
        _fill = fill;
    }

    /// <summary>Gets a source that uses the platform's cryptographic generator.</summary>
    public static SecurityRandom Default { get; } = new(null);

    /// <summary>Gets a value that tells whether the bytes come from a caller-supplied callback.</summary>
    public bool IsCallerSupplied => _fill is not null;

    /// <summary>Fills a buffer with random bytes.</summary>
    /// <param name="destination">The buffer.</param>
    public void Fill(Span<byte> destination)
    {
        if (_fill is null)
        {
            RandomNumberGenerator.Fill(destination);
        }
        else
        {
            _fill(destination);
        }
    }
}
