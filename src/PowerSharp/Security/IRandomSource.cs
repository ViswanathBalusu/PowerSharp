// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;

namespace PowerSharp.Security;

/// <summary>
/// The only source of randomness of the security code (spec 32 IR-SEC-004): salts, initialization vectors, file keys and every other
/// value that must be unpredictable come from here, never from <see cref="Random"/>, <c>Guid.NewGuid</c> or a direct call of
/// <see cref="System.Security.Cryptography.RandomNumberGenerator"/>. <see cref="RandomSource.System"/> is the source of a normal save;
/// tests replace it with the deterministic source of <see cref="RandomSource.CreateDeterministic"/> so that encrypted output is
/// byte-identical across runs (FR-SEC-057).
/// </summary>
/// <remarks>The interface is internal on purpose: the public API reaches the deterministic source only through a test-only option.</remarks>
internal interface IRandomSource
{
    /// <summary>Fills a span with random bytes. An empty span is allowed and consumes nothing. Implementations are thread-safe.</summary>
    /// <param name="destination">The span to fill.</param>
    void Fill(Span<byte> destination);
}
