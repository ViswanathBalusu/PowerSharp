// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Security.Cryptography;
using System.Threading;
using System.Threading.Tasks;

namespace PowerSharp.Security;

/// <summary>Obtains RFC 3161 time-stamp tokens for new signatures (FR-SEC-145); the caller implements it, the library makes no network calls.</summary>
public interface ITimestampClient
{
    /// <summary>Gets a time-stamp token over a digest.</summary>
    /// <param name="digest">The digest.</param>
    /// <param name="hash">The hash that made the digest.</param>
    /// <param name="cancellationToken">A token that cancels the request.</param>
    /// <returns>The DER token.</returns>
    ValueTask<ReadOnlyMemory<byte>> GetTimestampTokenAsync(ReadOnlyMemory<byte> digest, HashAlgorithmName hash, CancellationToken cancellationToken);
}
