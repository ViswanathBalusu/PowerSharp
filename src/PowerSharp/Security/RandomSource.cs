// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Security.Cryptography;
using System.Threading;
using PowerSharp.Animation.Formulas;

namespace PowerSharp.Security;

/// <summary>
/// The sources of randomness of the security code (spec 32 IR-SEC-004, FR-SEC-057): the system source that a normal operation uses and
/// the deterministic source that tests use.
/// </summary>
/// <remarks>
/// <para>
/// <see cref="System"/> draws from <see cref="RandomNumberGenerator"/>. This class is the one place of the security code that calls it
/// (an architecture test scans the other files of the namespace), so a writer that takes an <see cref="IRandomSource"/> can be made
/// deterministic by handing it the deterministic source and nothing else changes.
/// </para>
/// <para>
/// <see cref="CreateDeterministic"/> returns a byte stream that depends only on its seed: the bytes of the 64-bit values of the
/// counter form of SplitMix64 (<see cref="SeededRandom"/>) at the indices 0, 1, 2 and so on, each value in little-endian order. It does
/// not depend on the .NET version, the platform or how the caller splits its requests: asking for 3 bytes and then 5 gives the same 8
/// bytes as asking for 8. It is not secure and must never encrypt real data; it exists to make test output reproducible. The public
/// API has no way to reach it except a test-only option that is hidden from editors.
/// </para>
/// </remarks>
internal static class RandomSource
{
    /// <summary>Gets the source that uses <see cref="RandomNumberGenerator"/>. It is stateless and thread-safe.</summary>
    internal static IRandomSource System { get; } = new SystemRandomSource();

    /// <summary>Creates the deterministic source of a seed: two sources with one seed give the same bytes.</summary>
    /// <param name="seed">The 64-bit seed.</param>
    /// <returns>A new source that starts at the first byte of the stream of the seed. It is thread-safe.</returns>
    internal static IRandomSource CreateDeterministic(ulong seed)
    {
        return new DeterministicRandomSource(seed);
    }

    /// <summary>Gets the source for an optional deterministic seed: the deterministic source when there is a seed, the system source otherwise.</summary>
    /// <param name="deterministicSeed">The seed of the test-only option, or <see langword="null"/> for the system source.</param>
    /// <returns>The source that the operation uses for all its randomness.</returns>
    internal static IRandomSource Resolve(ulong? deterministicSeed)
    {
        return deterministicSeed is { } seed ? CreateDeterministic(seed) : System;
    }

    /// <summary>Gets new random bytes from a source.</summary>
    /// <param name="source">The source.</param>
    /// <param name="count">The number of bytes; zero gives an empty array.</param>
    /// <returns>A new array of <paramref name="count"/> bytes.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="source"/> is <see langword="null"/>.</exception>
    /// <exception cref="ArgumentOutOfRangeException"><paramref name="count"/> is negative.</exception>
    internal static byte[] GetBytes(IRandomSource source, int count)
    {
        ArgumentNullException.ThrowIfNull(source);
        ArgumentOutOfRangeException.ThrowIfNegative(count);
        byte[] bytes = new byte[count];
        source.Fill(bytes);
        return bytes;
    }

    private sealed class SystemRandomSource : IRandomSource
    {
        public void Fill(Span<byte> destination)
        {
            RandomNumberGenerator.Fill(destination);
        }
    }

    private sealed class DeterministicRandomSource : IRandomSource
    {
        private readonly Lock _gate = new();
        private readonly SeededRandom _generator;
        private ulong _nextIndex;
        private ulong _pending;
        private int _pendingBytes;

        public DeterministicRandomSource(ulong seed)
        {
            _generator = new SeededRandom(seed);
        }

        public void Fill(Span<byte> destination)
        {
            lock (_gate)
            {
                int written = 0;
                while (written < destination.Length)
                {
                    if (_pendingBytes == 0)
                    {
                        _pending = _generator.UInt64At(_nextIndex++);
                        _pendingBytes = sizeof(ulong);
                    }

                    // Bytes leave the 64-bit value from the least significant end, which is the little-endian order.
                    destination[written++] = (byte)_pending;
                    _pending >>= 8;
                    _pendingBytes--;
                }
            }
        }
    }
}
