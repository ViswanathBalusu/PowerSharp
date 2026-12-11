// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using PowerSharp.Primitives;

namespace PowerSharp.Formats.Odf;

/// <summary>The cipher that an encrypted ODP package is written with (OASIS ODF 1.4 Part 3, encryption).</summary>
public enum OdfCipher
{
    /// <summary>AES-256 in cipher-block-chaining mode, the encryption of ODF 1.2 and 1.3. It is the default.</summary>
    Aes256Cbc = 0,

    /// <summary>AES-256 in Galois/counter mode, the authenticated encryption of ODF 1.4. It requires <see cref="OdfVersion.Odf14"/>.</summary>
    Aes256Gcm = 1,
}

/// <summary>
/// Settings of the encryption of an ODP, OTP or FODP package; they apply when the presentation has a password (spec 23 section 3.3,
/// IR-ODP-001). Flat documents are not encrypted, so the settings do not apply to <see cref="OdpSaveOptions.Flat"/> output.
/// </summary>
/// <remarks>
/// The record is immutable; change a copy with a <c>with</c> expression. <see cref="Validate"/> checks the members that this record owns;
/// the rule that <see cref="OdfCipher.Aes256Gcm"/> needs <see cref="OdfVersion.Odf14"/> spans <see cref="OdpSaveOptions"/> and is checked by
/// <see cref="OdpSaveOptions.Validate"/>.
/// </remarks>
public sealed record OdfEncryptionOptions : OptionsBase
{
    /// <summary>The smallest number of PBKDF2 iterations that <see cref="Pbkdf2Iterations"/> accepts.</summary>
    public const int MinPbkdf2Iterations = 10_000;

    /// <summary>The largest number of PBKDF2 iterations that <see cref="Pbkdf2Iterations"/> accepts.</summary>
    public const int MaxPbkdf2Iterations = 10_000_000;

    /// <summary>
    /// Gets the cipher of the encrypted entries. The default is <see cref="OdfCipher.Aes256Cbc"/>; <see cref="OdfCipher.Aes256Gcm"/> requires
    /// <see cref="OdpSaveOptions.Version"/> to be <see cref="OdfVersion.Odf14"/>.
    /// </summary>
    public OdfCipher Cipher { get; init; } = OdfCipher.Aes256Cbc;

    /// <summary>
    /// Gets the number of PBKDF2 iterations that derive the key from the password, from <see cref="MinPbkdf2Iterations"/> (10,000) to
    /// <see cref="MaxPbkdf2Iterations"/> (10,000,000). The default is 100,000.
    /// </summary>
    public int Pbkdf2Iterations { get; init; } = 100_000;

    /// <summary>
    /// Gets a value indicating whether the thumbnail is encrypted with the other entries. When <see langword="false"/> (the default), the
    /// thumbnail is left out of encrypted output.
    /// </summary>
    public bool EncryptThumbnail { get; init; }

    /// <inheritdoc/>
    /// <exception cref="ArgumentException">
    /// <see cref="Cipher"/> is not a member of <see cref="OdfCipher"/>, or <see cref="Pbkdf2Iterations"/> is outside
    /// <see cref="MinPbkdf2Iterations"/> to <see cref="MaxPbkdf2Iterations"/>.
    /// </exception>
    public override void Validate()
    {
        if (!Enum.IsDefined(Cipher))
        {
            ThrowInvalid(nameof(Cipher), FormattableString.Invariant($"The cipher must be Aes256Cbc or Aes256Gcm, but is {(int)Cipher}."));
        }

        if (Pbkdf2Iterations is < MinPbkdf2Iterations or > MaxPbkdf2Iterations)
        {
            ThrowInvalid(
                nameof(Pbkdf2Iterations),
                FormattableString.Invariant($"The number of PBKDF2 iterations must be from {MinPbkdf2Iterations} to {MaxPbkdf2Iterations}, but is {Pbkdf2Iterations}."));
        }
    }
}
