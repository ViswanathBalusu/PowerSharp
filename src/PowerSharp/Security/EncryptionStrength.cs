// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;

namespace PowerSharp.Security;

/// <summary>Says what counts as weak protection, for the view, the operations and the lint rules (spec 32 sections 12.1 to 12.3).</summary>
internal static class EncryptionStrength
{
    /// <summary>The fewest iterations of the key derivation that are not weak.</summary>
    internal const int MinSpinCount = 100_000;

    /// <summary>Gets whether the encryption is weak: RC4, the standard encryption, SHA-1, or fewer than <see cref="MinSpinCount"/> iterations.</summary>
    /// <param name="encryption">The encryption.</param>
    /// <param name="minSpinCount">The fewest iterations that are not weak.</param>
    /// <returns>Whether it is weak.</returns>
    internal static bool IsWeak(EncryptionInfo encryption, double minSpinCount = MinSpinCount)
    {
        ArgumentNullException.ThrowIfNull(encryption);
        return encryption.Kind != EncryptionKind.Agile || IsSha1(encryption.Hash) || encryption.SpinCount < minSpinCount;
    }

    /// <summary>Gets whether a write protection is weak: the short form of older versions, or SHA-1.</summary>
    /// <param name="protection">The write protection.</param>
    /// <returns>Whether it is weak.</returns>
    internal static bool IsWeak(WriteProtection protection)
    {
        ArgumentNullException.ThrowIfNull(protection);
        return protection.IsLegacyForm || IsSha1(protection.AlgorithmName);
    }

    private static bool IsSha1(string hash)
    {
        return hash.Equals("SHA1", StringComparison.OrdinalIgnoreCase) || hash.Equals("SHA-1", StringComparison.OrdinalIgnoreCase);
    }
}
