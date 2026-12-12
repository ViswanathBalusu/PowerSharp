// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Security.Cryptography;
using PowerSharp.Export.Pdf.Writer;

namespace PowerSharp.Export.Pdf.Security;

/// <summary>
/// The MD5 digest of the revision 2 to 4 encryption algorithms (ISO 32000-2 section 7.6.4.3, spec 27 FR-PDF-363, FR-PDF-370): the
/// platform's MD5 where there is one, <see cref="ManagedMd5"/> where the platform throws <see cref="PlatformNotSupportedException"/>
/// (browser-wasm) or <see cref="CryptographicException"/> (a FIPS-enforcing host), so that these revisions work on every platform
/// without the <c>PS2735</c> failure that FR-PDF-373 reserves for a missing primitive.
/// </summary>
/// <remarks>
/// MD5 is broken as a security primitive; the standard security handler of revisions 2 to 4 is defined in terms of it, which is why the
/// revisions are legacy. One instance is reused for every digest of a document: <see cref="GetHashAndReset"/> leaves it empty. An
/// instance is not thread-safe.
/// </remarks>
internal sealed class SecurityMd5 : IDisposable
{
    /// <summary>The length of an MD5 digest in bytes.</summary>
    public const int HashSize = ManagedMd5.HashSize;

    private readonly IncrementalHash? _platform;
    private readonly ManagedMd5? _managed;

    /// <summary>Creates a digest over zero bytes, with the platform MD5 where there is one.</summary>
    public SecurityMd5()
        : this(forceManaged: false)
    {
    }

    /// <summary>Creates a digest over zero bytes.</summary>
    /// <param name="forceManaged"><see langword="true"/> to use <see cref="ManagedMd5"/> even where the platform has MD5; tests use it to exercise the fallback.</param>
    internal SecurityMd5(bool forceManaged)
    {
        if (!forceManaged)
        {
            try
            {
                _platform = IncrementalHash.CreateHash(HashAlgorithmName.MD5);
            }
            catch (PlatformNotSupportedException)
            {
                // browser-wasm and similar hosts have no MD5; the managed digest gives the same bytes.
            }
            catch (CryptographicException)
            {
                // A host that enforces FIPS refuses MD5; these revisions are defined in terms of it, so the managed digest stands in.
            }
        }

        if (_platform is null)
        {
            _managed = new ManagedMd5();
        }
    }

    /// <summary>Gets a value that tells whether the managed digest is in use because the platform has no MD5 (or because it was forced).</summary>
    public bool UsesManagedMd5 => _managed is not null;

    /// <summary>Appends bytes to the message.</summary>
    /// <param name="data">The bytes.</param>
    public void Append(ReadOnlySpan<byte> data)
    {
        if (_platform is not null)
        {
            _platform.AppendData(data);
        }
        else
        {
            _managed!.Append(data);
        }
    }

    /// <summary>Gets the digest of the message and starts a new one.</summary>
    /// <param name="destination">Receives <see cref="HashSize"/> bytes.</param>
    /// <exception cref="ArgumentException"><paramref name="destination"/> is shorter than <see cref="HashSize"/>.</exception>
    public void GetHashAndReset(Span<byte> destination)
    {
        if (destination.Length < HashSize)
        {
            throw new ArgumentException("An MD5 digest needs 16 bytes.", nameof(destination));
        }

        if (_platform is not null)
        {
            _ = _platform.GetHashAndReset(destination);
        }
        else
        {
            ManagedMd5 managed = _managed!;
            managed.GetCurrentHash(destination);
            managed.Reset();
        }
    }

    /// <summary>Releases the platform hash.</summary>
    public void Dispose()
    {
        _platform?.Dispose();
    }
}
