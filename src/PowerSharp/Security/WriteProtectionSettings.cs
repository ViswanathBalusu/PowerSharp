// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Globalization;
using System.Security.Cryptography;
using PowerSharp.Primitives;

namespace PowerSharp.Security;

/// <summary>
/// The parameters with which <see cref="SecuritySettings.SetWriteProtection"/> hashes the "password to modify" (spec 32 section 3.3, FR-SEC-093).
/// </summary>
/// <remarks>
/// <para>
/// The record is immutable; change a copy with a <c>with</c> expression. Every value is checked when it is set, so an invalid value never exists in a
/// record; <see cref="Validate"/> checks them again. The defaults are SHA-512 and 100,000 iterations. The record holds no salt: the salt is drawn anew at
/// every call of <see cref="SecuritySettings.SetWriteProtection"/>.
/// </para>
/// <para>
/// Write protection is information for consumers of the file, not an access control; it never restricts what PowerSharp itself edits (FR-SEC-094).
/// </para>
/// </remarks>
public sealed record WriteProtectionSettings : OptionsBase
{
    /// <summary>The smallest spin count that is accepted.</summary>
    internal const int MinSpinCount = 1;

    /// <summary>The largest spin count that is accepted; it is the largest value Office reads and the default of the spin-count limit (FR-SEC-230).</summary>
    internal const int MaxSpinCount = 10_000_000;

    private const int DefaultSpinCount = 100_000;

    private HashAlgorithmName _hash = HashAlgorithmName.SHA512;
    private int _spinCount = DefaultSpinCount;

    /// <summary>
    /// Gets the hash algorithm: SHA-1, SHA-256, SHA-384 or SHA-512 (names compared without regard to case). The default is SHA-512. SHA-1 is accepted for
    /// consumers that need it and is reported by lint rule PSL3206.
    /// </summary>
    /// <exception cref="ArgumentException">The algorithm is not one of the four. The <see cref="ArgumentException.ParamName"/> is <c>Hash</c>.</exception>
    public HashAlgorithmName Hash
    {
        get => _hash;
        init => _hash = Canonical(value);
    }

    /// <summary>Gets the number of hash iterations, from 1 to 10,000,000. The default is 100,000.</summary>
    /// <exception cref="ArgumentException">The value is outside the range. The <see cref="ArgumentException.ParamName"/> is <c>SpinCount</c>.</exception>
    public int SpinCount
    {
        get => _spinCount;
        init
        {
            CheckSpinCount(value);
            _spinCount = value;
        }
    }

    /// <summary>Checks every value again.</summary>
    /// <exception cref="ArgumentException">A value is invalid; the <see cref="ArgumentException.ParamName"/> is the name of the property.</exception>
    public override void Validate()
    {
        _ = Canonical(_hash);
        CheckSpinCount(_spinCount);
    }

    private static HashAlgorithmName Canonical(HashAlgorithmName hash)
    {
        HashAlgorithmName? found = EncryptionSettings.FindHash(hash.Name);
        if (found is null)
        {
            ThrowInvalid(nameof(Hash), "The hash algorithm must be SHA-1, SHA-256, SHA-384 or SHA-512.");
        }

        return found.Value;
    }

    private static void CheckSpinCount(int spinCount)
    {
        if (spinCount is < MinSpinCount or > MaxSpinCount)
        {
            ThrowInvalid(
                nameof(SpinCount),
                string.Create(CultureInfo.InvariantCulture, $"The spin count must be from {MinSpinCount} to {MaxSpinCount}, but is {spinCount}."));
        }
    }
}
