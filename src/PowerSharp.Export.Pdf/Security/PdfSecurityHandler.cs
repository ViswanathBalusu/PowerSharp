// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Buffers;
using System.Collections.Generic;
using System.Security.Cryptography;
using PowerSharp.Export.Pdf.Diagnostics;
using PowerSharp.Export.Pdf.Writer;
using PowerSharp.Primitives.Diagnostics;

namespace PowerSharp.Export.Pdf.Security;

/// <summary>
/// The security handler of the writer core (spec 27 section 6.2 and 6.3, story S27.18): it turns <see cref="PdfEncryptionSettings"/> into the
/// file identifier, the file key and the encryption dictionary before the first object is written, and then encrypts the strings and streams
/// that the object layer hands it through <see cref="IPdfEncryptionHook"/> with the per-object keys of the chosen algorithm (FR-PDF-370,
/// FR-PDF-374).
/// </summary>
/// <remarks>
/// <para>
/// <b>Where it sits.</b> Page emitters never see it. <see cref="PdfStreamWriter"/> calls <see cref="EncryptStreamData"/> after the Flate
/// filter and before <c>/Length</c> is computed, so <c>/Length</c> is the size of the ciphertext including the initialization vector and the
/// padding (FR-PDF-023, FR-PDF-374). <see cref="PdfValueWriter"/> calls <see cref="EncryptString"/> for every string of an open object and
/// writes the result as a hexadecimal string (FR-PDF-033). What is never encrypted, and how: the <c>/ID</c> is written outside any object;
/// the encryption dictionary is an object whose strings are exempt (<see cref="ObjectStreamExclusion.EncryptionDictionary"/>); the
/// cross-reference stream is written with <c>encrypt: false</c>; the contents of a signature are written with
/// <see cref="PdfValueWriter.WriteHexString(ReadOnlySpan{byte}, bool)"/> without encryption; the objects inside an object stream are not
/// encrypted one by one because the packer's writer has no hook, and the object stream is encrypted as a whole (FR-PDF-371). The XMP stream
/// is left unencrypted, with the <c>/Identity</c> crypt filter, when the algorithm is an AES one and <c>EncryptMetadata</c> is false
/// (<see cref="MetadataUsesIdentityFilter"/>).
/// </para>
/// <para>
/// <b>Randomness and order.</b> Every random value comes from one <see cref="SecurityRandom"/>, in this order, so that a deterministic
/// callback gives byte-identical files (FR-PDF-379): the 16 bytes of the file identifier (unless <c>DocumentId</c> is set), the 32 bytes of a
/// generated owner password, for revision 6 the values of <see cref="StandardSecurityR6.Compute"/>, and then the 16 bytes of the
/// initialization vector of each AES string and stream in the order in which the writer encrypts them.
/// </para>
/// <para>
/// <b>Secrets.</b> The password bytes are cleared as soon as the entries are computed and the file key when the handler is disposed. No
/// diagnostic and no exception carries a password, a key or any part of one, and <see cref="ToString"/> shows neither (FR-PDF-377). An
/// instance is not thread-safe.
/// </para>
/// </remarks>
internal sealed class PdfSecurityHandler : IPdfEncryptionHook, IDisposable
{
    private readonly int _revision;
    private readonly SecurityRandom _random;
    private readonly AesCbc? _aes;
    private readonly SecurityMd5? _md5;
    private readonly Rc4? _rc4;
    private readonly StandardSecurityR2R4.Entries? _legacy;
    private readonly StandardSecurityR6.Entries? _modern;
    private readonly byte[] _fileKey;
    private readonly byte[] _fileId;
    private readonly bool _encryptMetadata;
    private byte[]? _objectKey;
    private int _objectKeyNumber = -1;

    private PdfSecurityHandler(
        int revision,
        SecurityRandom random,
        AesCbc? aes,
        byte[] fileId,
        PermissionPolicyResult policy,
        bool encryptMetadata,
        StandardSecurityR2R4.Entries? legacy,
        StandardSecurityR6.Entries? modern)
    {
        _revision = revision;
        _random = random;
        _aes = aes;
        _fileId = fileId;
        PermissionBits = policy.PermissionBits;
        Permissions = policy.Permissions;
        _encryptMetadata = encryptMetadata;
        _legacy = legacy;
        _modern = modern;
        _fileKey = legacy is not null ? legacy.FileKey : modern!.FileKey;
        if (revision <= 4)
        {
            _md5 = new SecurityMd5();
            _rc4 = revision <= 3 ? new Rc4(_fileKey) : null;
        }
    }

    /// <summary>Gets the revision of the standard security handler: 2, 3, 4 or 6.</summary>
    public int Revision => _revision;

    /// <summary>Gets the signed 32-bit <c>/P</c> value.</summary>
    public int PermissionBits { get; }

    /// <summary>Gets the permissions after the policy, including a flag that an accessibility profile forced.</summary>
    public PdfPermissions Permissions { get; }

    /// <summary>Gets the 16 bytes of the file identifier, which both entries of the trailer's <c>/ID</c> carry (FR-PDF-375).</summary>
    public ReadOnlySpan<byte> FileId => _fileId;

    /// <summary>Gets a value that tells whether the XMP metadata stream is encrypted: false only for an AES algorithm with <c>EncryptMetadata</c> false (FR-PDF-372).</summary>
    public bool EncryptsMetadata => _encryptMetadata;

    /// <summary>Gets a value that tells whether the XMP stream must be written with the <c>/Identity</c> crypt filter and without encryption (FR-PDF-371).</summary>
    public bool MetadataUsesIdentityFilter => _revision >= 4 && !_encryptMetadata;

    /// <summary>
    /// Works out the version of a file that is encrypted with an algorithm (FR-PDF-361, FR-PDF-362): RC4 keeps the version, AES-128 needs
    /// PDF 1.6, AES-256 needs PDF 1.7 with the Adobe extension level 8 or PDF 2.0, and PDF 2.0 accepts AES-256 only.
    /// </summary>
    /// <param name="algorithm">The algorithm.</param>
    /// <param name="major">The major version that the options ask for: 1 or 2.</param>
    /// <param name="minor">The minor version that the options ask for.</param>
    /// <returns>The version to write and what changed.</returns>
    /// <exception cref="ArgumentOutOfRangeException"><paramref name="algorithm"/> is not a defined value.</exception>
    public static PdfEncryptionVersion ResolveVersion(PdfEncryptionAlgorithm algorithm, int major, int minor)
    {
        _ = PermissionPolicy.RevisionOf(algorithm);
        if (major >= 2)
        {
            return new PdfEncryptionVersion(major, minor, Raised: false, Conflict: algorithm != PdfEncryptionAlgorithm.Aes256, AdobeExtensionLevel: 0);
        }

        int needed = algorithm switch
        {
            PdfEncryptionAlgorithm.Aes128 => 6,
            PdfEncryptionAlgorithm.Aes256 => 7,
            _ => 0,
        };
        int extension = algorithm == PdfEncryptionAlgorithm.Aes256 ? AdobeExtensionLevelOfRevision6 : 0;
        return minor < needed
            ? new PdfEncryptionVersion(major, needed, Raised: true, Conflict: false, AdobeExtensionLevel: extension)
            : new PdfEncryptionVersion(major, minor, Raised: false, Conflict: false, AdobeExtensionLevel: extension);
    }

    /// <summary>The level of <c>/Extensions /ADBE</c> for AES-256 with the revision 6 algorithms in a PDF 1.7 file (FR-PDF-361).</summary>
    public const int AdobeExtensionLevelOfRevision6 = 8;

    /// <summary>Fails with <c>PS2701</c> when the algorithm cannot be used with the version, before any byte is written (FR-PDF-362).</summary>
    /// <param name="version">The result of <see cref="ResolveVersion"/>.</param>
    /// <param name="reporter">The reporter that receives <c>PS2701</c>, or <see langword="null"/> for none.</param>
    /// <exception cref="PdfExportException"><see cref="PdfEncryptionVersion.Conflict"/> is set, code <c>PS2701</c>.</exception>
    public static void RequireCompatible(PdfEncryptionVersion version, DiagnosticsReporter? reporter)
    {
        if (version.Conflict)
        {
            PdfExportException.Throw(
                reporter,
                DiagnosticDescriptors.OptionConflictsWithResolvedProfile,
                "RC4 and AES-128 encryption cannot be used with PDF 2.0; choose AES-256 or a PDF 1.x version.");
        }
    }

    /// <summary>Reports <c>PS2702</c> for a version that the algorithm raised (FR-PDF-361).</summary>
    /// <param name="version">The result of <see cref="ResolveVersion"/>.</param>
    /// <param name="reporter">The reporter, or <see langword="null"/> for none.</param>
    public static void ReportVersionRaised(PdfEncryptionVersion version, DiagnosticsReporter? reporter)
    {
        if (version.Raised)
        {
            ReportAdjustment(reporter, "Version", version.Major.ToString(System.Globalization.CultureInfo.InvariantCulture) + "." + version.Minor.ToString(System.Globalization.CultureInfo.InvariantCulture));
        }
    }

    /// <summary>
    /// Creates the file identifier of an encrypted file (FR-PDF-375, section 6.3): the MD5 of the UTF-8 text of <c>DocumentId</c> in the form
    /// <c>xxxxxxxx-xxxx-xxxx-xxxx-xxxxxxxxxxxx</c> with lower-case digits when one is set, otherwise 16 bytes of the random source.
    /// </summary>
    /// <param name="random">The random source.</param>
    /// <param name="documentId">The document identifier of the options, or <see langword="null"/>.</param>
    /// <returns>The 16 bytes.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="random"/> is <see langword="null"/>.</exception>
    public static byte[] CreateFileIdentifier(SecurityRandom random, Guid? documentId)
    {
        ArgumentNullException.ThrowIfNull(random);
        byte[] identifier = new byte[PdfFileStructure.FileIdentifierLength];
        if (documentId is { } id)
        {
            Span<byte> text = stackalloc byte[36];
            _ = id.TryFormat(text, out _, "D");
            using SecurityMd5 md5 = new();
            md5.Append(text);
            md5.GetHashAndReset(identifier);
        }
        else
        {
            random.Fill(identifier);
        }

        return identifier;
    }

    /// <summary>
    /// Creates the handler: the file identifier, the permissions, the owner password, the file key and the entries of the encryption
    /// dictionary. Call it before the first object is written (FR-PDF-375); every failure here leaves the output untouched.
    /// </summary>
    /// <param name="settings">The encryption settings.</param>
    /// <param name="documentId">The <c>DocumentId</c> of the options from which the file identifier is derived, or <see langword="null"/> for a random one.</param>
    /// <param name="reporter">The reporter of the export, or <see langword="null"/> to report nothing.</param>
    /// <param name="aesFactory">Replaces <c>Aes.Create</c>; tests use it to simulate a platform without AES, <see langword="null"/> for the platform's AES.</param>
    /// <returns>The handler; the caller disposes it.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="settings"/> is <see langword="null"/>.</exception>
    /// <exception cref="ArgumentOutOfRangeException">The algorithm or the permissions are not defined values.</exception>
    /// <exception cref="PowerSharpException">A password has a character that the algorithm cannot encode (<c>PS2731</c>), or the platform has no AES (<c>PS2735</c>); neither message contains a password.</exception>
    public static PdfSecurityHandler Create(PdfEncryptionSettings settings, Guid? documentId, DiagnosticsReporter? reporter, Func<System.Security.Cryptography.Aes>? aesFactory = null)
    {
        ArgumentNullException.ThrowIfNull(settings);
        int revision = PermissionPolicy.RevisionOf(settings.Algorithm);

        // FR-PDF-373: the AES primitive is checked first, so that a platform without it fails before anything else is computed.
        AesCbc? aes = revision >= 4 ? (aesFactory is null ? new AesCbc(reporter) : new AesCbc(reporter, aesFactory)) : null;
        try
        {
            SecurityRandom random = new(settings.Random);
            byte[] fileId = CreateFileIdentifier(random, documentId);
            PermissionPolicyResult policy = PermissionPolicy.Resolve(
                settings.Algorithm,
                settings.Permissions,
                settings.UserPassword,
                settings.OwnerPassword,
                settings.AccessibilityProfile,
                random,
                reporter);

            bool encryptMetadata = settings.EncryptMetadata;
            if (!encryptMetadata && revision <= 3)
            {
                // FR-PDF-372: the revisions 2 and 3 always encrypt the metadata.
                ReportAdjustment(reporter, "EncryptMetadata", "true");
                encryptMetadata = true;
            }

            StandardSecurityR2R4.Entries? legacy = null;
            StandardSecurityR6.Entries? modern = null;
            if (revision == 6)
            {
                byte[] user = SaslPrep.PrepareToUtf8(settings.UserPassword, reporter);
                byte[] owner = SaslPrep.PrepareToUtf8(policy.OwnerPassword, reporter);
                try
                {
                    modern = StandardSecurityR6.Compute(user, owner, policy.PermissionBits, encryptMetadata, random);
                }
                finally
                {
                    CryptographicOperations.ZeroMemory(user);
                    CryptographicOperations.ZeroMemory(owner);
                }
            }
            else
            {
                byte[] user = StandardSecurityR2R4.EncodePassword(settings.UserPassword, reporter);
                byte[] owner = StandardSecurityR2R4.EncodePassword(policy.OwnerPassword, reporter);
                try
                {
                    legacy = StandardSecurityR2R4.Compute(revision, StandardSecurityR2R4.KeyLengthOf(revision), user, owner, policy.PermissionBits, fileId, encryptMetadata);
                }
                finally
                {
                    CryptographicOperations.ZeroMemory(user);
                    CryptographicOperations.ZeroMemory(owner);
                }
            }

            reporter?.ThrowIfAborted();
            return new PdfSecurityHandler(revision, random, aes, fileId, policy, encryptMetadata, legacy, modern);
        }
        catch
        {
            aes?.Dispose();
            throw;
        }
    }

    /// <summary>Writes the encryption dictionary as one value (SR-PDF-009): the caller opens the object around it with <see cref="ObjectStreamExclusion.EncryptionDictionary"/>.</summary>
    /// <param name="values">The writer; it must be positioned where a value is due.</param>
    /// <exception cref="ArgumentNullException"><paramref name="values"/> is <see langword="null"/>.</exception>
    public void WriteEncryptionDictionary(PdfValueWriter values)
    {
        ArgumentNullException.ThrowIfNull(values);
        if (_modern is not null)
        {
            StandardSecurityR6.WriteEncryptionDictionary(values, _modern, PermissionBits, _encryptMetadata);
        }
        else
        {
            StandardSecurityR2R4.Entries legacy = _legacy!;
            StandardSecurityR2R4.WriteEncryptionDictionary(values, _revision, StandardSecurityR2R4.KeyLengthOf(_revision), legacy.OwnerEntry, legacy.UserEntry, PermissionBits, _encryptMetadata);
        }
    }

    /// <inheritdoc />
    public void EncryptStreamData(int objectNumber, ReadOnlySpan<byte> plain, IBufferWriter<byte> destination)
    {
        ArgumentNullException.ThrowIfNull(destination);
        switch (_revision)
        {
            case 6:
                _aes!.Encrypt(_fileKey, plain, _random, destination);
                break;
            case 4:
                _aes!.Encrypt(ObjectKey(objectNumber, aes: true), plain, _random, destination);
                break;
            default:
                if (!plain.IsEmpty)
                {
                    _rc4!.Initialize(ObjectKey(objectNumber, aes: false));
                    _rc4.Process(plain, destination.GetSpan(plain.Length));
                    destination.Advance(plain.Length);
                }

                break;
        }
    }

    /// <inheritdoc />
    public void EncryptString(int objectNumber, ReadOnlySpan<byte> plain, IBufferWriter<byte> destination)
    {
        EncryptStreamData(objectNumber, plain, destination);
    }

    /// <summary>Clears the file key and releases the ciphers.</summary>
    public void Dispose()
    {
        CryptographicOperations.ZeroMemory(_fileKey);
        if (_objectKey is not null)
        {
            CryptographicOperations.ZeroMemory(_objectKey);
        }

        _aes?.Dispose();
        _md5?.Dispose();
    }

    /// <summary>Returns a name that shows no key and no password (FR-PDF-377).</summary>
    /// <returns>The text <c>PdfSecurityHandler</c> and the revision.</returns>
    public override string ToString()
    {
        return "PdfSecurityHandler (revision " + _revision.ToString(System.Globalization.CultureInfo.InvariantCulture) + ")";
    }

    // The key of one object (Algorithm 1), kept for the next call because the strings of one object follow each other.
    private byte[] ObjectKey(int objectNumber, bool aes)
    {
        if (_objectKey is null || _objectKeyNumber != objectNumber)
        {
            if (_objectKey is not null)
            {
                CryptographicOperations.ZeroMemory(_objectKey);
            }

            _objectKey = StandardSecurityR2R4.DeriveObjectKey(_md5!, _fileKey, objectNumber, 0, aes);
            _objectKeyNumber = objectNumber;
        }

        return _objectKey;
    }

    // PS2702 names the setting and its new value in the arguments; the registry text has no placeholders, so the arguments are for consumers of the diagnostic.
    internal static void ReportAdjustment(DiagnosticsReporter? reporter, string setting, string value)
    {
        if (reporter is null)
        {
            return;
        }

        DiagnosticDescriptor descriptor = DiagnosticDescriptors.AutomaticAdjustmentApplied;
        if (reporter.IsEnabled(descriptor))
        {
            ReadOnlySpan<KeyValuePair<string, string>> arguments =
            [
                new KeyValuePair<string, string>("setting", setting),
                new KeyValuePair<string, string>("value", value),
            ];
            reporter.Report(descriptor, null, arguments, "PS2702|" + setting);
        }
    }
}
