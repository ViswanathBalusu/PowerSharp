// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Collections.Immutable;
using System.Globalization;
using System.Security.Cryptography;
using System.Xml;
using PowerSharp.Formats.Pptx;
using PowerSharp.Primitives.Operations;
using PowerSharp.Security.Encryption;

namespace PowerSharp.Security.Protection;

/// <summary>
/// Makes the ISO form of <c>p:modifyVerifier</c> for a new "password to modify", and writes the verifier of a presentation (spec 32 section 4.6, FR-SEC-093,
/// FR-SEC-094, SR-SEC-007).
/// </summary>
/// <remarks>
/// <para>
/// <see cref="Create"/> draws a 16-byte salt from the random source, hashes the password as <see cref="ModifyVerifier.ComputeIsoHash"/> does for verification (H0 =
/// H(salt ‖ UTF-16LE password), then Hn = H(Hn-1 ‖ iterator) for the spin count) and returns the verifier with the attributes in the order PowerPoint writes
/// them: <c>algorithmName</c>, <c>hashValue</c>, <c>saltValue</c>, <c>spinValue</c>, the hash and the salt in base64 (SR-SEC-007). Verification of the result is
/// by <see cref="ModifyVerifier.Verify"/>, so what this class writes is accepted by the code that checks files from PowerPoint.
/// </para>
/// <para>
/// Nothing here restricts editing: the verifier is data that consumers read (FR-SEC-094). The password is never kept; the hash buffer is cleared before
/// <see cref="Create"/> returns.
/// </para>
/// </remarks>
internal static class WriteProtectionWriter
{
    /// <summary>The size of the random salt, in bytes (FR-SEC-093).</summary>
    internal const int SaltBytes = 16;

    /// <summary>Makes the verifier of a new password to modify.</summary>
    /// <param name="password">The password: 1 to 255 UTF-16 code units, used without normalization (FR-SEC-005).</param>
    /// <param name="settings">The hash and the spin count; validated here.</param>
    /// <param name="random">The source of the salt.</param>
    /// <param name="scope">The operation scope: the spin-count limit and cancellation.</param>
    /// <param name="partName">The name of the part the verifier belongs to, for diagnostics; <see langword="null"/> when not known.</param>
    /// <returns>The verifier in the ISO form.</returns>
    /// <exception cref="ArgumentNullException">An argument other than <paramref name="partName"/> is <see langword="null"/>.</exception>
    /// <exception cref="ArgumentException">The password is empty or longer than 255 UTF-16 code units, or a value of <paramref name="settings"/> is invalid.</exception>
    /// <exception cref="ObjectDisposedException">The password is disposed.</exception>
    /// <exception cref="PowerSharp.Primitives.Diagnostics.ResourceLimitExceededException">The spin count is above the limit of the scope (PS0511).</exception>
    /// <exception cref="OperationCanceledException">The operation was cancelled.</exception>
    internal static ModifyVerifier Create(SecretValue password, WriteProtectionSettings settings, IRandomSource random, OperationScope scope, string? partName = null)
    {
        SecretValue.ValidatePassword(password);
        ArgumentNullException.ThrowIfNull(settings);
        ArgumentNullException.ThrowIfNull(random);
        ArgumentNullException.ThrowIfNull(scope);
        settings.Validate();

        EncryptionHashAlgorithm hash = ModifyVerifier.ParseHashName(NameOfSetting(settings.Hash));
        string algorithmName = ModifyVerifier.NameOf(hash);
        byte[] salt = RandomSource.GetBytes(random, SaltBytes);
        Span<byte> computed = stackalloc byte[AgileKeyDerivation.MaxHashBytes];
        try
        {
            int size = ModifyVerifier.ComputeIsoHash(hash, salt, password.AsSpan(), (uint)settings.SpinCount, scope, computed);
            ImmutableArray<ModifyVerifierAttribute> attributes =
            [
                new ModifyVerifierAttribute(string.Empty, "algorithmName", string.Empty, algorithmName),
                new ModifyVerifierAttribute(string.Empty, "hashValue", string.Empty, Convert.ToBase64String(computed[..size])),
                new ModifyVerifierAttribute(string.Empty, "saltValue", string.Empty, Convert.ToBase64String(salt)),
                new ModifyVerifierAttribute(string.Empty, "spinValue", string.Empty, settings.SpinCount.ToString(CultureInfo.InvariantCulture)),
            ];
            return ModifyVerifier.FromAttributes(attributes, scope, partName);
        }
        finally
        {
            CryptographicOperations.ZeroMemory(computed);
        }
    }

    // The name of the hash as ModifyVerifier.ParseHashName knows it: SHA-1, SHA-256, SHA-384 and SHA-512 (HashAlgorithmName spells them without the hyphen).
    private static string NameOfSetting(HashAlgorithmName hash)
    {
        if (hash == HashAlgorithmName.SHA1)
        {
            return "SHA-1";
        }

        if (hash == HashAlgorithmName.SHA256)
        {
            return "SHA-256";
        }

        if (hash == HashAlgorithmName.SHA384)
        {
            return "SHA-384";
        }

        return "SHA-512";
    }
}

/// <summary>
/// The hand-off handlers of <c>p:modifyVerifier</c> in the element table of the presentation part (spec 21 section 6.2, owner chapter 32): the read delegate
/// puts the verifier of the file into <see cref="SecuritySettings"/>, and the write delegate writes the one that the settings hold, which is none after
/// <see cref="SecuritySettings.RemoveWriteProtection"/>.
/// </summary>
internal static class ModifyVerifierHandlers
{
    /// <summary>Reads the element the reader is on into the security settings of the presentation. The reader stays on the start tag.</summary>
    /// <param name="context">The read context.</param>
    /// <param name="reader">The reader, on <c>p:modifyVerifier</c>.</param>
    /// <param name="owner">The <see cref="Presentation"/>.</param>
    internal static void Read(PptxReadContext context, PptxPartReader reader, object owner)
    {
        var presentation = (Presentation)owner;
        presentation.Security.LoadWriteProtection(ModifyVerifier.Read(reader, context.Scope));
    }

    /// <summary>Writes the verifier of the presentation, if it has one.</summary>
    /// <param name="writer">The writer, in the content of <c>p:presentation</c>.</param>
    /// <param name="owner">The <see cref="Presentation"/>.</param>
    internal static void Write(XmlWriter writer, object owner)
    {
        var presentation = (Presentation)owner;
        presentation.ExistingSecurity?.WriteProtectionVerifier?.Write(writer);
    }
}
