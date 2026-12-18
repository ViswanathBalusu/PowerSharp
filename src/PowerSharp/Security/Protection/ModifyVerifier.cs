// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Buffers.Binary;
using System.Collections.Immutable;
using System.Globalization;
using System.Runtime.InteropServices;
using System.Security.Cryptography;
using System.Xml;
using PowerSharp.Diagnostics;
using PowerSharp.Formats.Pptx;
using PowerSharp.Primitives.Diagnostics;
using PowerSharp.Primitives.Limits;
using PowerSharp.Primitives.Operations;
using PowerSharp.Security.Encryption;

namespace PowerSharp.Security.Protection;

/// <summary>The outcome of checking a password against the write-protection verifier of a document.</summary>
internal enum WriteProtectionCheck
{
    /// <summary>The verifier accepts the password.</summary>
    Accepted = 0,

    /// <summary>The verifier does not accept the password, or its stored values are unusable, so that no password can match.</summary>
    Rejected,

    /// <summary>
    /// The password cannot be checked: the verifier uses a hash that is not supported (or, in the legacy form, an algorithm that is not supported, see
    /// <see cref="LegacyModifyVerifier"/>). The protection is preserved unverified and PS3211 was reported.
    /// </summary>
    NotVerifiable,
}

/// <summary>An attribute of <c>p:modifyVerifier</c> exactly as the file stored it, kept for the round trip (FR-SEC-090).</summary>
/// <param name="Prefix">The prefix, empty when the attribute has none.</param>
/// <param name="LocalName">The local name.</param>
/// <param name="NamespaceUri">The namespace name, empty for an attribute without a namespace, which is every attribute of both forms.</param>
/// <param name="Value">The value, unnormalized apart from what the XML reader did.</param>
internal readonly record struct ModifyVerifierAttribute(string Prefix, string LocalName, string NamespaceUri, string Value);

/// <summary>
/// The <c>p:modifyVerifier</c> element of a presentation: the "password to modify" verifier, read in both forms, preserved attribute by attribute, and
/// verified in the ISO form (spec 32 section 4.6, FR-SEC-090, FR-SEC-091, SR-SEC-007; ECMA-376 Part 1, <c>p:modifyVerifier</c>).
/// </summary>
/// <remarks>
/// <para>
/// <b>Forms.</b> The ISO form has <c>algorithmName</c>, <c>hashValue</c>, <c>saltValue</c> and <c>spinValue</c>; the legacy form of ECMA-376 1st edition
/// has <c>cryptProviderType</c>, <c>cryptAlgorithmClass</c>, <c>cryptAlgorithmType</c>, <c>cryptAlgorithmSid</c>, <c>spinCount</c>, <c>saltData</c>,
/// <c>hashData</c> and the extension attributes <c>cryptProvider</c>, <c>algIdExt</c>, <c>algIdExtSource</c>, <c>cryptProviderTypeExt</c> and
/// <c>cryptProviderTypeExtSource</c>. An element with an <c>algorithmName</c> is the ISO form, any other one is the legacy form, which includes an element
/// without attributes. The reader keeps every attribute in file order, so that <see cref="Write"/> re-emits both forms unchanged (SR-SEC-007) whatever
/// attributes the model does not know.
/// </para>
/// <para>
/// <b>Verification.</b> The ISO form is H0 = H(salt ‖ password as UTF-16LE) and Hn = H(Hn-1 ‖ iterator as 32-bit little-endian) for the iterator counting
/// from 0 to <c>spinValue</c> - 1; the last hash is compared with <c>hashValue</c> in constant time (FR-SEC-091). The hash names are <c>SHA-1</c>,
/// <c>SHA-256</c>, <c>SHA-384</c> and <c>SHA-512</c>, compared exactly; any other name makes the verifier <see cref="WriteProtectionCheck.NotVerifiable"/>
/// and is reported as PS3211. An absent <c>spinValue</c> counts as 0 iterations. A <c>spinValue</c> above the <c>MaxEncryptionSpinCount</c> limit is
/// refused before the first hash (FR-SEC-230), and cancellation is observed while the hash iterates. The password is never kept: the characters are
/// converted in small chunks and the buffers are cleared before the method returns (FR-SEC-232). The legacy form is verified by <see cref="LegacyModifyVerifier"/>
/// (FR-SEC-092).
/// </para>
/// <para>
/// A stored value that cannot be used (a <c>hashValue</c> or <c>saltValue</c> that is not base64 or is longer than its limit, a <c>spinValue</c> that is not an
/// unsigned integer) is reported once, as PS2308, when the element is read; the verifier then accepts no password. The attribute stays in the preserved
/// attributes. An instance is immutable and safe to share.
/// </para>
/// </remarks>
internal sealed class ModifyVerifier
{
    /// <summary>The local name of the element, in the PresentationML namespace.</summary>
    internal const string ElementName = "modifyVerifier";

    /// <summary>The largest stored hash that is read, in bytes (the hash size limit of the agile descriptor).</summary>
    internal const int MaxStoredHashBytes = 1024;

    /// <summary>The largest salt that is read, in bytes (FR-SEC-022, FR-SEC-230).</summary>
    internal const int MaxSaltBytes = EncryptionInfoReader.MaxSaltSize;

    private const string XmlnsNamespace = "http://www.w3.org/2000/xmlns/";
    private const int CancellationMask = (1 << 14) - 1;
    private const int PasswordChunkChars = 256;
    private const string VerificationDeduplicationKey = "writeProtectionVerification";

    private readonly ImmutableArray<ModifyVerifierAttribute> _attributes;
    private readonly string? _partName;
    private readonly string? _algorithmName;
    private readonly uint? _spinCount;
    private readonly ImmutableArray<byte> _salt;
    private readonly ImmutableArray<byte> _hash;
    private readonly string _legacySid;
    private readonly bool _isWellFormed;

    private ModifyVerifier(
        ImmutableArray<ModifyVerifierAttribute> attributes,
        string? partName,
        string? algorithmName,
        uint? spinCount,
        ImmutableArray<byte> salt,
        ImmutableArray<byte> hash,
        string legacySid,
        bool isWellFormed)
    {
        _attributes = attributes;
        _partName = partName;
        _algorithmName = algorithmName;
        _spinCount = spinCount;
        _salt = salt;
        _hash = hash;
        _legacySid = legacySid;
        _isWellFormed = isWellFormed;
    }

    /// <summary>Gets the attributes of the element in file order, without namespace declarations.</summary>
    internal ImmutableArray<ModifyVerifierAttribute> Attributes => _attributes;

    /// <summary>Gets a value indicating whether the element is in the legacy form: it has no <c>algorithmName</c>.</summary>
    internal bool IsLegacyForm => _algorithmName is null;

    /// <summary>
    /// Gets the hash algorithm name that the verifier states: the <c>algorithmName</c> of the ISO form, or for the legacy form the name of the CryptoAPI
    /// hash that <c>cryptAlgorithmSid</c> numbers (1 MD2, 2 MD4, 3 MD5, 4 SHA-1, 12 SHA-256, 13 SHA-384, 14 SHA-512), or an empty string when it names none.
    /// </summary>
    internal string AlgorithmName => _algorithmName ?? LegacyAlgorithmName(_legacySid);

    /// <summary>Gets the number of hash iterations that the element states, or <see langword="null"/> when it states none or an unusable value.</summary>
    internal uint? SpinCount => _spinCount;

    /// <summary>Gets the salt: <c>saltValue</c> of the ISO form or <c>saltData</c> of the legacy form; empty when absent or unusable.</summary>
    internal ImmutableArray<byte> Salt => _salt;

    /// <summary>Gets the stored hash: <c>hashValue</c> of the ISO form or <c>hashData</c> of the legacy form; empty when absent or unusable.</summary>
    internal ImmutableArray<byte> Hash => _hash;

    /// <summary>Gets a value indicating whether every value that the active form needs was present and usable.</summary>
    internal bool IsWellFormed => _isWellFormed;

    /// <summary>Gets the part the element was read from, or <see langword="null"/> when the reader did not say; diagnostics carry it.</summary>
    internal string? PartName => _partName;

    /// <summary>Describes the protection for <c>Security.WriteProtection</c> and <c>Inspect</c> (spec 32 section 3.3).</summary>
    /// <returns>The algorithm name, the spin count (limited to <see cref="int.MaxValue"/>) and whether it is the legacy form.</returns>
    internal WriteProtection Describe()
    {
        int spin = _spinCount is { } count ? (int)Math.Min(count, int.MaxValue) : 0;
        return new WriteProtection(AlgorithmName, spin, IsLegacyForm);
    }

    /// <summary>
    /// Reads the element that <paramref name="reader"/> is on. Every attribute is kept; the values of the ISO form and of the legacy form are decoded. The reader
    /// stays on the start tag, with the cursor back on the element, and children are not read (the schema has none).
    /// </summary>
    /// <param name="reader">The reader, on the start tag of <c>p:modifyVerifier</c>.</param>
    /// <param name="scope">The operation scope, which takes PS2308 for an unusable value.</param>
    /// <param name="partName">The name of the part, for diagnostics; <see langword="null"/> when not known.</param>
    /// <returns>The verifier.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="reader"/> or <paramref name="scope"/> is <see langword="null"/>.</exception>
    /// <exception cref="ArgumentException">The reader is not on an element.</exception>
    internal static ModifyVerifier Read(XmlReader reader, OperationScope scope, string? partName = null)
    {
        ArgumentNullException.ThrowIfNull(reader);
        ArgumentNullException.ThrowIfNull(scope);
        if (reader.NodeType != XmlNodeType.Element)
        {
            throw new ArgumentException("The reader must be on the start tag of p:modifyVerifier.", nameof(reader));
        }

        ImmutableArray<ModifyVerifierAttribute>.Builder attributes = ImmutableArray.CreateBuilder<ModifyVerifierAttribute>(Math.Max(reader.AttributeCount, 0));
        if (reader.MoveToFirstAttribute())
        {
            do
            {
                if (string.Equals(reader.NamespaceURI, XmlnsNamespace, StringComparison.Ordinal))
                {
                    continue;
                }

                attributes.Add(new ModifyVerifierAttribute(reader.Prefix, reader.LocalName, reader.NamespaceURI, reader.Value));
            }
            while (reader.MoveToNextAttribute());
            _ = reader.MoveToElement();
        }

        return FromAttributes(attributes.ToImmutable(), scope, partName);
    }

    /// <summary>Makes a verifier from attributes that were read already; <see cref="Read"/> uses it, and so can a reader that works on a node tree.</summary>
    /// <param name="attributes">The attributes in file order, without namespace declarations.</param>
    /// <param name="scope">The operation scope, which takes PS2308 for an unusable value.</param>
    /// <param name="partName">The name of the part, for diagnostics; <see langword="null"/> when not known.</param>
    /// <returns>The verifier.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="scope"/> is <see langword="null"/>.</exception>
    /// <exception cref="ArgumentException"><paramref name="attributes"/> is the default array.</exception>
    internal static ModifyVerifier FromAttributes(ImmutableArray<ModifyVerifierAttribute> attributes, OperationScope scope, string? partName = null)
    {
        ArgumentNullException.ThrowIfNull(scope);
        if (attributes.IsDefault)
        {
            throw new ArgumentException("The attributes must not be the default array.", nameof(attributes));
        }

        string? algorithmName = null;
        string? hashValue = null;
        string? saltValue = null;
        string? spinValue = null;
        string? hashData = null;
        string? saltData = null;
        string? spinCount = null;
        string sid = string.Empty;
        foreach (ModifyVerifierAttribute attribute in attributes)
        {
            if (attribute.NamespaceUri.Length != 0)
            {
                continue;
            }

            switch (attribute.LocalName)
            {
                case "algorithmName":
                    algorithmName = attribute.Value;
                    break;
                case "hashValue":
                    hashValue = attribute.Value;
                    break;
                case "saltValue":
                    saltValue = attribute.Value;
                    break;
                case "spinValue":
                    spinValue = attribute.Value;
                    break;
                case "hashData":
                    hashData = attribute.Value;
                    break;
                case "saltData":
                    saltData = attribute.Value;
                    break;
                case "spinCount":
                    spinCount = attribute.Value;
                    break;
                case "cryptAlgorithmSid":
                    sid = attribute.Value;
                    break;
            }
        }

        bool isIso = algorithmName is not null;
        string? hashText = isIso ? hashValue : hashData;
        string? saltText = isIso ? saltValue : saltData;
        string? spinText = isIso ? spinValue : spinCount;
        bool ok = TryDecode(hashText, MaxStoredHashBytes, out ImmutableArray<byte> hash);
        ok &= TryDecode(saltText, MaxSaltBytes, out ImmutableArray<byte> salt);
        uint? spin = null;
        if (spinText is not null)
        {
            if (uint.TryParse(spinText, NumberStyles.None, CultureInfo.InvariantCulture, out uint parsed))
            {
                spin = parsed;
            }
            else
            {
                ok = false;
            }
        }

        if (isIso && !ok)
        {
            // The legacy form is judged when it is verified (LegacyModifyVerifier): an element without attributes is a legal legacy form, so reading says nothing.
            scope.Diagnostics.Report(
                DiagnosticDescriptors.InvalidAttributeValueIgnored,
                partName is null ? null : new DiagnosticLocation(PartName: partName),
                deduplicationKey: "modifyVerifierValue");
        }

        return new ModifyVerifier(attributes, partName, algorithmName, spin, salt, hash, sid, ok);
    }

    /// <summary>
    /// Writes the element with its attributes in the order and with the values that were read, in the PresentationML namespace with the prefix <c>p</c>
    /// (SR-SEC-007). An attribute that had a namespace keeps its prefix.
    /// </summary>
    /// <param name="writer">The writer, in the content of <c>p:presentation</c> where the element belongs.</param>
    /// <exception cref="ArgumentNullException"><paramref name="writer"/> is <see langword="null"/>.</exception>
    internal void Write(XmlWriter writer)
    {
        ArgumentNullException.ThrowIfNull(writer);
        writer.WriteStartElement("p", ElementName, PptxNames.PresentationMl);
        foreach (ModifyVerifierAttribute attribute in _attributes)
        {
            if (attribute.NamespaceUri.Length == 0)
            {
                writer.WriteAttributeString(attribute.LocalName, attribute.Value);
            }
            else
            {
                writer.WriteAttributeString(attribute.Prefix, attribute.LocalName, attribute.NamespaceUri, attribute.Value);
            }
        }

        writer.WriteEndElement();
    }

    /// <summary>Checks a password against the verifier (FR-SEC-091). The password is not kept.</summary>
    /// <param name="password">The password; any length is checked, and a value that SetPassword would refuse simply does not match.</param>
    /// <param name="scope">The operation scope: the spin-count limit, diagnostics and cancellation.</param>
    /// <returns>
    /// <see cref="WriteProtectionCheck.Accepted"/> when the hash of the password equals the stored hash; <see cref="WriteProtectionCheck.Rejected"/> when it does
    /// not or the stored values are unusable; <see cref="WriteProtectionCheck.NotVerifiable"/> for a hash or a legacy algorithm that is not supported, after PS3211.
    /// </returns>
    /// <exception cref="ArgumentNullException"><paramref name="password"/> or <paramref name="scope"/> is <see langword="null"/>.</exception>
    /// <exception cref="ObjectDisposedException">The password is disposed.</exception>
    /// <exception cref="ResourceLimitExceededException">The spin count is above <see cref="ResourceLimits.MaxEncryptionSpinCount"/> (PS0511).</exception>
    /// <exception cref="OperationCanceledException">The operation was cancelled.</exception>
    internal WriteProtectionCheck Verify(SecretValue password, OperationScope scope)
    {
        ArgumentNullException.ThrowIfNull(password);
        ArgumentNullException.ThrowIfNull(scope);
        ReadOnlySpan<char> characters = password.AsSpan();
        scope.Cancellation.ThrowIfCancellationRequested();

        if (_algorithmName is null)
        {
            return LegacyModifyVerifier.Verify(this, characters, scope);
        }

        EncryptionHashAlgorithm hash = ParseHashName(_algorithmName);
        if (hash == EncryptionHashAlgorithm.Unknown)
        {
            scope.Diagnostics.Report(
                DiagnosticDescriptors.WriteProtectionHashAlgorithmNotSupported,
                _partName is null ? null : new DiagnosticLocation(PartName: _partName),
                deduplicationKey: VerificationDeduplicationKey);
            return WriteProtectionCheck.NotVerifiable;
        }

        if (!_isWellFormed || _hash.IsDefaultOrEmpty || _salt.IsDefaultOrEmpty)
        {
            return WriteProtectionCheck.Rejected;
        }

        Span<byte> computed = stackalloc byte[AgileKeyDerivation.MaxHashBytes];
        try
        {
            int size = ComputeIsoHash(hash, _salt.AsSpan(), characters, _spinCount ?? 0, scope, computed);
            return CryptographicOperations.FixedTimeEquals(computed[..size], _hash.AsSpan())
                ? WriteProtectionCheck.Accepted
                : WriteProtectionCheck.Rejected;
        }
        finally
        {
            CryptographicOperations.ZeroMemory(computed);
        }
    }

    /// <summary>
    /// Derives the ISO password hash: H0 = H(salt ‖ UTF-16LE password), then Hn = H(Hn-1 ‖ iterator) for the iterator counting from 0 to
    /// <paramref name="spinCount"/> - 1 as a 32-bit little-endian value (FR-SEC-091).
    /// </summary>
    /// <param name="hash">The hash; one of SHA-1, SHA-256, SHA-384 and SHA-512.</param>
    /// <param name="salt">The salt.</param>
    /// <param name="password">The password as UTF-16 code units, without normalization (FR-SEC-005).</param>
    /// <param name="spinCount">The number of iterations; it is checked against the limit before the first hash.</param>
    /// <param name="scope">The operation scope: the spin-count limit, diagnostics and cancellation.</param>
    /// <param name="destination">Receives the hash; at least 64 bytes. The caller clears it.</param>
    /// <returns>The size of the hash in bytes.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="scope"/> is <see langword="null"/>.</exception>
    /// <exception cref="ArgumentException">The hash is not supported, or <paramref name="destination"/> is shorter than 64 bytes.</exception>
    /// <exception cref="ResourceLimitExceededException">The spin count is above <see cref="ResourceLimits.MaxEncryptionSpinCount"/> (PS0511).</exception>
    /// <exception cref="OperationCanceledException">The operation was cancelled.</exception>
    internal static int ComputeIsoHash(
        EncryptionHashAlgorithm hash,
        ReadOnlySpan<byte> salt,
        ReadOnlySpan<char> password,
        uint spinCount,
        OperationScope scope,
        Span<byte> destination)
    {
        _ = NameOf(hash);
        return ComputeSaltedHash(hash, salt, password, spinCount, scope, destination);
    }

    /// <summary>
    /// Derives the salted, iterated password hash of the ISO form for any hash of a verifier, MD5 of the legacy form included: H0 = H(salt ‖ UTF-16LE password),
    /// then Hn = H(Hn-1 ‖ iterator) for the iterator counting from 0 to <paramref name="spinCount"/> - 1 as a 32-bit little-endian value. The parameters are those of
    /// <see cref="ComputeIsoHash"/>.
    /// </summary>
    /// <param name="hash">One of SHA-1, SHA-256, SHA-384, SHA-512 and MD5.</param>
    /// <param name="salt">The salt.</param>
    /// <param name="password">The password as UTF-16 code units, without normalization.</param>
    /// <param name="spinCount">The number of iterations; it is checked against the limit before the first hash.</param>
    /// <param name="scope">The operation scope: the spin-count limit, diagnostics and cancellation.</param>
    /// <param name="destination">Receives the hash; at least 64 bytes. The caller clears it.</param>
    /// <returns>The size of the hash in bytes.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="scope"/> is <see langword="null"/>.</exception>
    /// <exception cref="ArgumentException">The hash is not supported, or <paramref name="destination"/> is shorter than 64 bytes.</exception>
    /// <exception cref="ResourceLimitExceededException">The spin count is above <see cref="ResourceLimits.MaxEncryptionSpinCount"/> (PS0511).</exception>
    /// <exception cref="OperationCanceledException">The operation was cancelled.</exception>
    internal static int ComputeSaltedHash(
        EncryptionHashAlgorithm hash,
        ReadOnlySpan<byte> salt,
        ReadOnlySpan<char> password,
        uint spinCount,
        OperationScope scope,
        Span<byte> destination)
    {
        ArgumentNullException.ThrowIfNull(scope);
        if (destination.Length < AgileKeyDerivation.MaxHashBytes)
        {
            throw new ArgumentException("The destination must hold 64 bytes.", nameof(destination));
        }

        HashAlgorithmName name = hash == EncryptionHashAlgorithm.Md5 ? HashAlgorithmName.MD5 : AgileCipherFactory.NameOf(hash);
        long limit = scope.Limits.MaxEncryptionSpinCount;
        if (spinCount > limit)
        {
            scope.Diagnostics.ThrowLimitExceeded(LimitIds.MaxEncryptionSpinCount, limit, spinCount);
        }

        Span<byte> buffer = stackalloc byte[AgileKeyDerivation.MaxHashBytes + sizeof(uint)];
        Span<byte> chunk = stackalloc byte[PasswordChunkChars * sizeof(char)];
        try
        {
            using (var incremental = IncrementalHash.CreateHash(name))
            {
                incremental.AppendData(salt);
                for (int offset = 0; offset < password.Length; offset += PasswordChunkChars)
                {
                    ReadOnlySpan<char> part = password.Slice(offset, Math.Min(PasswordChunkChars, password.Length - offset));
                    for (int i = 0; i < part.Length; i++)
                    {
                        BinaryPrimitives.WriteUInt16LittleEndian(chunk[(i * sizeof(char))..], part[i]);
                    }

                    incremental.AppendData(chunk[..(part.Length * sizeof(char))]);
                }

                incremental.GetHashAndReset(destination);
            }

            int size = SizeOf(hash);
            for (uint i = 0; i < spinCount; i++)
            {
                if ((i & CancellationMask) == 0)
                {
                    scope.Cancellation.ThrowIfCancellationRequested();
                }

                destination[..size].CopyTo(buffer);
                BinaryPrimitives.WriteUInt32LittleEndian(buffer[size..], i);
                _ = hash == EncryptionHashAlgorithm.Md5
                    ? HashMd5(buffer[..(size + sizeof(uint))], destination)
                    : AgileKeyDerivation.HashData(hash, buffer[..(size + sizeof(uint))], destination);
            }

            return size;
        }
        finally
        {
            CryptographicOperations.ZeroMemory(buffer);
            CryptographicOperations.ZeroMemory(chunk);
        }
    }

    /// <summary>Maps an <c>algorithmName</c> to a hash; the four names of FR-SEC-091 are compared exactly, anything else is <see cref="EncryptionHashAlgorithm.Unknown"/>.</summary>
    /// <param name="name">The name.</param>
    /// <returns>The hash, or <see cref="EncryptionHashAlgorithm.Unknown"/> for a name that is not supported.</returns>
    internal static EncryptionHashAlgorithm ParseHashName(string name)
    {
        return name switch
        {
            "SHA-1" => EncryptionHashAlgorithm.Sha1,
            "SHA-256" => EncryptionHashAlgorithm.Sha256,
            "SHA-384" => EncryptionHashAlgorithm.Sha384,
            "SHA-512" => EncryptionHashAlgorithm.Sha512,
            _ => EncryptionHashAlgorithm.Unknown,
        };
    }

    /// <summary>Gets the <c>algorithmName</c> that the ISO form writes for a hash.</summary>
    /// <param name="hash">One of SHA-1, SHA-256, SHA-384 and SHA-512.</param>
    /// <returns>The name.</returns>
    /// <exception cref="ArgumentException">The hash is not supported.</exception>
    internal static string NameOf(EncryptionHashAlgorithm hash)
    {
        return hash switch
        {
            EncryptionHashAlgorithm.Sha1 => "SHA-1",
            EncryptionHashAlgorithm.Sha256 => "SHA-256",
            EncryptionHashAlgorithm.Sha384 => "SHA-384",
            EncryptionHashAlgorithm.Sha512 => "SHA-512",
            _ => throw new ArgumentException("The hash is not supported.", nameof(hash)),
        };
    }

#pragma warning disable CA5351 // The legacy form of ECMA-376 1st edition allows MD5 (cryptAlgorithmSid 3); it is read-only support for files that PowerPoint 2007 wrote.
    private static int HashMd5(ReadOnlySpan<byte> data, Span<byte> destination)
    {
        return MD5.HashData(data, destination);
    }
#pragma warning restore CA5351

    private static int SizeOf(EncryptionHashAlgorithm hash)
    {
        return hash switch
        {
            EncryptionHashAlgorithm.Md5 => 16,
            EncryptionHashAlgorithm.Sha1 => 20,
            EncryptionHashAlgorithm.Sha256 => 32,
            EncryptionHashAlgorithm.Sha384 => 48,
            _ => 64,
        };
    }

    // The names of the CryptoAPI hash identifiers that cryptAlgorithmSid numbers (ALG_SID_*); anything else has no name.
    private static string LegacyAlgorithmName(string sid)
    {
        return sid switch
        {
            "1" => "MD2",
            "2" => "MD4",
            "3" => "MD5",
            "4" => "SHA-1",
            "12" => "SHA-256",
            "13" => "SHA-384",
            "14" => "SHA-512",
            _ => string.Empty,
        };
    }

    // Base64 is decoded only when its text could not decode to more than the limit, so that no value allocates beyond it. An absent or empty value does not decode.
    private static bool TryDecode(string? text, int maxBytes, out ImmutableArray<byte> bytes)
    {
        bytes = [];
        if (string.IsNullOrEmpty(text) || text.Length > ((maxBytes + 2) / 3 * 4))
        {
            return false;
        }

        byte[] decoded;
        try
        {
            decoded = Convert.FromBase64String(text);
        }
        catch (FormatException)
        {
            return false;
        }

        if (decoded.Length == 0 || decoded.Length > maxBytes)
        {
            return false;
        }

        bytes = ImmutableCollectionsMarshal.AsImmutableArray(decoded);
        return true;
    }
}
