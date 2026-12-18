// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Globalization;
using System.Security.Cryptography;
using PowerSharp.Primitives;

namespace PowerSharp.Security;

/// <summary>
/// The parameters with which <see cref="SecuritySettings.SetPassword"/> encrypts a presentation (spec 32 section 3.3, IR-SEC-001,
/// FR-SEC-051, FR-SEC-077).
/// </summary>
/// <remarks>
/// <para>
/// The record is immutable; change a copy with a <c>with</c> expression. Every value is checked when it is set, so an invalid value
/// never exists in a record; <see cref="Validate"/> checks them again. The defaults are the strong ones: agile encryption with
/// SHA-512, AES-256 and a spin count of 100,000.
/// </para>
/// <para>
/// Each <see cref="EncryptionKind"/> uses the values that apply to it and ignores the others: agile encryption uses
/// <see cref="Hash"/>, <see cref="KeyBits"/> and <see cref="SpinCount"/>; standard encryption is fixed by [MS-OFFCRYPTO] to AES-128, SHA-1 and
/// 50,000 iterations; RC4 CryptoAPI is fixed to SHA-1 and 50,000 iterations and uses <see cref="Rc4KeyBits"/>. A PPT file is always
/// RC4 CryptoAPI whatever <see cref="Kind"/> says (a PPT has no other scheme), and an OOXML package is never RC4.
/// </para>
/// <para>
/// The record holds no salt, key or other random value: the writers draw those afresh at every encrypted save (spec 32 section 3.2),
/// so the settings of a loaded document can be reused on save without reusing anything of the source.
/// </para>
/// </remarks>
public sealed record EncryptionSettings : OptionsBase
{
    /// <summary>The smallest spin count that is accepted (IR-SEC-001).</summary>
    internal const int MinSpinCount = 10_000;

    /// <summary>The largest spin count that is accepted (IR-SEC-001, FR-SEC-230).</summary>
    internal const int MaxSpinCount = 10_000_000;

    /// <summary>The number of hash iterations that standard and RC4 CryptoAPI encryption fix ([MS-OFFCRYPTO] 2.3.4.7 and 2.3.5.2).</summary>
    internal const int LegacySpinCount = 50_000;

    private const int DefaultSpinCount = 100_000;

    private static readonly HashAlgorithmName[] s_supportedHashes =
    [
        HashAlgorithmName.SHA1,
        HashAlgorithmName.SHA256,
        HashAlgorithmName.SHA384,
        HashAlgorithmName.SHA512,
    ];

    private EncryptionKind _kind = EncryptionKind.Agile;
    private HashAlgorithmName _hash = HashAlgorithmName.SHA512;
    private int _keyBits = 256;
    private int _spinCount = DefaultSpinCount;
    private int _rc4KeyBits = 128;

    /// <summary>
    /// Gets the scheme. The default is <see cref="EncryptionKind.Agile"/>.
    /// </summary>
    /// <exception cref="ArgumentException">The value is not a member of <see cref="EncryptionKind"/>. The <see cref="ArgumentException.ParamName"/> is <c>Kind</c>.</exception>
    public EncryptionKind Kind
    {
        get => _kind;
        init
        {
            CheckKind(value);
            _kind = value;
        }
    }

    /// <summary>
    /// Gets the hash algorithm of the key derivation of agile encryption: SHA-1, SHA-256, SHA-384 or SHA-512 (names compared without
    /// regard to case). The default is SHA-512. Ignored by the other kinds.
    /// </summary>
    /// <exception cref="ArgumentException">The algorithm is not one of the four. The <see cref="ArgumentException.ParamName"/> is <c>Hash</c>.</exception>
    public HashAlgorithmName Hash
    {
        get => _hash;
        init => _hash = Canonical(value);
    }

    /// <summary>
    /// Gets the AES key size in bits of agile encryption: 128, 192 or 256. The default is 256. Ignored by the other kinds (standard
    /// encryption always writes 128).
    /// </summary>
    /// <exception cref="ArgumentException">The value is not 128, 192 or 256. The <see cref="ArgumentException.ParamName"/> is <c>KeyBits</c>.</exception>
    public int KeyBits
    {
        get => _keyBits;
        init
        {
            CheckKeyBits(value);
            _keyBits = value;
        }
    }

    /// <summary>
    /// Gets the number of hash iterations of the key derivation of agile encryption, from 10,000 to 10,000,000. The default is
    /// 100,000. Ignored by the other kinds, which fix it at 50,000.
    /// </summary>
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

    /// <summary>
    /// Gets the RC4 key size in bits of a PPT file: 40 to 128 in steps of 8. The default is 128. Ignored by the OOXML kinds.
    /// </summary>
    /// <exception cref="ArgumentException">The value is outside the range or not a multiple of 8. The <see cref="ArgumentException.ParamName"/> is <c>Rc4KeyBits</c>.</exception>
    public int Rc4KeyBits
    {
        get => _rc4KeyBits;
        init
        {
            CheckRc4KeyBits(value);
            _rc4KeyBits = value;
        }
    }

    /// <summary>Gets the cipher and chaining name that <see cref="EncryptionInfo.Cipher"/> reports for <see cref="Kind"/>.</summary>
    internal string EffectiveCipher => _kind switch
    {
        EncryptionKind.Agile => "AES-CBC",
        EncryptionKind.Standard => "AES-ECB",
        _ => "RC4",
    };

    /// <summary>Gets the key size in bits that the writer uses for <see cref="Kind"/>.</summary>
    internal int EffectiveKeyBits => _kind switch
    {
        EncryptionKind.Agile => _keyBits,
        EncryptionKind.Standard => 128,
        _ => _rc4KeyBits,
    };

    /// <summary>Gets the name of the hash algorithm that the writer uses for <see cref="Kind"/>.</summary>
    internal string EffectiveHash => _kind == EncryptionKind.Agile ? _hash.Name! : HashAlgorithmName.SHA1.Name!;

    /// <summary>Gets the number of hash iterations that the writer uses for <see cref="Kind"/>.</summary>
    internal int EffectiveSpinCount => _kind == EncryptionKind.Agile ? _spinCount : LegacySpinCount;

    /// <summary>
    /// Checks every value again.
    /// </summary>
    /// <exception cref="ArgumentException">A value is invalid; the <see cref="ArgumentException.ParamName"/> is the name of the property.</exception>
    public override void Validate()
    {
        CheckKind(_kind);
        _ = Canonical(_hash);
        CheckKeyBits(_keyBits);
        CheckSpinCount(_spinCount);
        CheckRc4KeyBits(_rc4KeyBits);
    }

    /// <summary>Describes the encryption that these settings write, as <see cref="SecuritySettings.Encryption"/> reports it.</summary>
    /// <returns>The parameters of the encryption with the values that apply to <see cref="Kind"/>.</returns>
    internal EncryptionInfo ToInfo()
    {
        return new EncryptionInfo(_kind, EffectiveCipher, EffectiveKeyBits, EffectiveHash, EffectiveSpinCount, HasIntegrity: _kind == EncryptionKind.Agile);
    }

    /// <summary>
    /// Derives the settings that re-encrypt a document with the parameters it was loaded with (FR-SEC-008). A value that the source
    /// declares and that is outside what the settings accept (a spin count below 10,000, a hash or key size that is not offered) is replaced by the
    /// default or the nearest accepted value, so that the document is re-encrypted at least as strongly as the settings allow.
    /// </summary>
    /// <param name="info">The encryption that the loader read.</param>
    /// <returns>Valid settings.</returns>
    internal static EncryptionSettings FromInfo(EncryptionInfo info)
    {
        ArgumentNullException.ThrowIfNull(info);
        EncryptionKind kind = Enum.IsDefined(info.Kind) ? info.Kind : EncryptionKind.Agile;
        var settings = new EncryptionSettings { Kind = kind };
        switch (kind)
        {
            case EncryptionKind.Agile:
                return settings with
                {
                    Hash = FindHash(info.Hash) ?? HashAlgorithmName.SHA512,
                    KeyBits = info.KeyBits is 128 or 192 or 256 ? info.KeyBits : 256,
                    SpinCount = info.SpinCount is { } spin ? Math.Clamp(spin, MinSpinCount, MaxSpinCount) : DefaultSpinCount,
                };
            case EncryptionKind.Standard:
                return settings;
            default:
                return settings with { Rc4KeyBits = IsRc4KeyBits(info.KeyBits) ? info.KeyBits : 128 };
        }
    }

    internal static HashAlgorithmName? FindHash(string? name)
    {
        if (name is null)
        {
            return null;
        }

        foreach (HashAlgorithmName candidate in s_supportedHashes)
        {
            if (string.Equals(candidate.Name, name, StringComparison.OrdinalIgnoreCase))
            {
                return candidate;
            }
        }

        return null;
    }

    private static bool IsRc4KeyBits(int bits)
    {
        return bits is >= 40 and <= 128 && bits % 8 == 0;
    }

    private static HashAlgorithmName Canonical(HashAlgorithmName hash)
    {
        HashAlgorithmName? found = FindHash(hash.Name);
        if (found is null)
        {
            ThrowInvalid(nameof(Hash), "The hash algorithm must be SHA-1, SHA-256, SHA-384 or SHA-512.");
        }

        return found.Value;
    }

    private static void CheckKind(EncryptionKind kind)
    {
        if (!Enum.IsDefined(kind))
        {
            ThrowInvalid(nameof(Kind), "The value is not a member of EncryptionKind.");
        }
    }

    private static void CheckKeyBits(int bits)
    {
        if (bits is not (128 or 192 or 256))
        {
            ThrowInvalid(nameof(KeyBits), FormattableString.Invariant($"The AES key size must be 128, 192 or 256 bits, but is {bits}."));
        }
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

    private static void CheckRc4KeyBits(int bits)
    {
        if (!IsRc4KeyBits(bits))
        {
            ThrowInvalid(nameof(Rc4KeyBits), FormattableString.Invariant($"The RC4 key size must be from 40 to 128 bits in steps of 8, but is {bits}."));
        }
    }
}
