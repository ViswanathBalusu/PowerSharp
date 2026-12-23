// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Buffers.Binary;
using System.Security.Cryptography;

namespace PowerSharp.Agents;

/// <summary>The default source of IDs: 128 bits of the cryptographic random generator of the platform.</summary>
public sealed class RandomIdSource : IIdSource
{
    private RandomIdSource()
    {
    }

    /// <summary>Gets the source. It has no state.</summary>
    public static RandomIdSource Instance { get; } = new();

    /// <inheritdoc/>
    public UInt128 NextValue(EntityKind kind)
    {
        Span<byte> bytes = stackalloc byte[16];
        RandomNumberGenerator.Fill(bytes);
        return BinaryPrimitives.ReadUInt128BigEndian(bytes);
    }
}
