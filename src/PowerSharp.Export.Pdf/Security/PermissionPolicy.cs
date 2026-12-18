// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Buffers.Text;
using System.Security.Cryptography;
using PowerSharp.Export.Pdf.Diagnostics;
using PowerSharp.Primitives.Diagnostics;

namespace PowerSharp.Export.Pdf.Security;

/// <summary>
/// The policy that turns the encryption options into the values the security handler needs (spec 27 FR-PDF-366 to FR-PDF-369,
/// FR-PDF-378, SR-PDF-110): the revision of the algorithm, the signed 32-bit <c>/P</c> entry, the owner password (a random one when the
/// caller gave none), and the diagnostics that tell the caller what the policy changed or could not honour.
/// </summary>
/// <remarks>
/// <para>
/// <c>/P</c> (ISO 32000-2 table 22) is the value 0xFFFFF0C0 or'ed with the permission flags for revisions 3 to 6, which sets the reserved
/// bits 7, 8 and 13 to 32 and leaves bits 1 and 2 at zero, and the value 0xFFFFFFC0 or'ed with the flags of bits 3 to 6 for revision 2,
/// which has no bits 9 to 12 (it writes them as 1, as the reserved bits of the older handler were). Only the eight flags of
/// <see cref="PdfPermissions"/> take part.
/// </para>
/// <para>
/// A null owner password is replaced by 32 random bytes written as base64url (43 ASCII characters), so that the permissions cannot be
/// lifted with an empty owner password (FR-PDF-366). The text is ASCII, which is also valid PDFDocEncoding and survives SASLprep
/// unchanged, so every revision accepts it. An owner password equal to the user password is allowed but reported with <c>PS2732</c>,
/// because anyone who can open the file can then act as the owner. Revisions 2 to 4 use the first 32 characters of a password and treat
/// an empty owner password as "same as the user password" (Algorithm 3), and the comparison follows that.
/// </para>
/// <para>
/// No diagnostic carries a password or any part of it; the messages of these codes have no placeholders.
/// </para>
/// </remarks>
internal static class PermissionPolicy
{
    /// <summary>The bits of <c>/P</c> that <see cref="PdfPermissions"/> can set.</summary>
    public const int DefinedFlags = (int)PdfPermissions.All;

    /// <summary>The flags that revision 2 has bits for (bits 3 to 6).</summary>
    public const int Revision2Flags = (int)(PdfPermissions.Print | PdfPermissions.Modify | PdfPermissions.Copy | PdfPermissions.Annotate);

    /// <summary>The number of random bytes of a generated owner password (FR-PDF-366).</summary>
    public const int GeneratedOwnerPasswordBytes = 32;

    // 0xFFFFF0C0 and 0xFFFFFFC0 as signed values.
    private const int Revision3Base = unchecked((int)0xFFFFF0C0);
    private const int Revision2Base = unchecked((int)0xFFFFFFC0);

    /// <summary>Gets the revision of the standard security handler for an algorithm (FR-PDF-360): 2, 3, 4 or 6.</summary>
    /// <param name="algorithm">The algorithm.</param>
    /// <returns>The revision.</returns>
    /// <exception cref="ArgumentOutOfRangeException"><paramref name="algorithm"/> is not a defined value.</exception>
    public static int RevisionOf(PdfEncryptionAlgorithm algorithm)
    {
        return algorithm switch
        {
            PdfEncryptionAlgorithm.Rc4With40BitKey => 2,
            PdfEncryptionAlgorithm.Rc4With128BitKey => 3,
            PdfEncryptionAlgorithm.Aes128 => 4,
            PdfEncryptionAlgorithm.Aes256 => 6,
            _ => throw new ArgumentOutOfRangeException(nameof(algorithm), algorithm, "The encryption algorithm is not defined."),
        };
    }

    /// <summary>Computes the signed 32-bit <c>/P</c> entry (FR-PDF-367, SR-PDF-110).</summary>
    /// <param name="revision">The revision: 2, 3, 4 or 6.</param>
    /// <param name="permissions">The permissions; only the flags of <see cref="PdfPermissions"/> may be set.</param>
    /// <returns>0xFFFFF0C0 or'ed with the flags for revisions 3 to 6; 0xFFFFFFC0 or'ed with the flags of bits 3 to 6 for revision 2.</returns>
    /// <exception cref="ArgumentOutOfRangeException"><paramref name="revision"/> is not 2, 3, 4 or 6, or <paramref name="permissions"/> has an undefined bit.</exception>
    public static int ComputePermissionBits(int revision, PdfPermissions permissions)
    {
        RequireRevision(revision);
        RequireDefined(permissions);
        int flags = (int)permissions;
        return revision == 2 ? Revision2Base | (flags & Revision2Flags) : Revision3Base | flags;
    }

    /// <summary>
    /// Applies the policy: validates the algorithm and permissions, forces extraction for accessibility where an accessibility profile
    /// asks for it, computes <c>/P</c>, replaces a null owner password and reports what applies.
    /// </summary>
    /// <param name="algorithm">The algorithm.</param>
    /// <param name="requested">The permissions the caller asked for.</param>
    /// <param name="userPassword">The user password; <see langword="null"/> is the empty password.</param>
    /// <param name="ownerPassword">The owner password; <see langword="null"/> asks for a random one (FR-PDF-366).</param>
    /// <param name="accessibilityProfile"><see langword="true"/> for PDF/UA and WTPDF output, which must stay readable by assistive technology (FR-PDF-369).</param>
    /// <param name="random">The source of the generated owner password.</param>
    /// <param name="reporter">The reporter of the diagnostics, or <see langword="null"/> to report none.</param>
    /// <returns>The resolved values.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="random"/> is <see langword="null"/>.</exception>
    /// <exception cref="ArgumentOutOfRangeException"><paramref name="algorithm"/> is not defined or <paramref name="requested"/> has an undefined bit.</exception>
    public static PermissionPolicyResult Resolve(
        PdfEncryptionAlgorithm algorithm,
        PdfPermissions requested,
        string? userPassword,
        string? ownerPassword,
        bool accessibilityProfile,
        SecurityRandom random,
        DiagnosticsReporter? reporter = null)
    {
        ArgumentNullException.ThrowIfNull(random);
        int revision = RevisionOf(algorithm);
        RequireDefined(requested);
        userPassword ??= string.Empty;

        if (revision <= 3)
        {
            reporter?.Report(DiagnosticDescriptors.Weak);
        }

        PdfPermissions effective = requested;
        if (accessibilityProfile && (effective & PdfPermissions.ExtractForAccessibility) == 0)
        {
            effective |= PdfPermissions.ExtractForAccessibility;
            reporter?.Report(DiagnosticDescriptors.AutomaticAdjustmentApplied);
        }

        if (revision == 2 && (effective & (PdfPermissions.FillForms | PdfPermissions.ExtractForAccessibility | PdfPermissions.Assemble | PdfPermissions.PrintHighQuality)) != 0)
        {
            reporter?.Report(DiagnosticDescriptors.PermissionFlagsIgnoredByRevision2);
        }

        if ((effective & PdfPermissions.PrintHighQuality) != 0 && (effective & PdfPermissions.Print) == 0)
        {
            reporter?.Report(DiagnosticDescriptors.HighQualityPrintPermissionWithoutPrint);
        }

        string owner;
        bool generated = ownerPassword is null;
        if (ownerPassword is null)
        {
            owner = GenerateOwnerPassword(random);
        }
        else
        {
            owner = ownerPassword;
            if (SamePassword(revision, userPassword, owner))
            {
                reporter?.Report(DiagnosticDescriptors.OwnerPasswordEqualsUserPassword);
            }
        }

        return new PermissionPolicyResult(revision, effective, ComputePermissionBits(revision, effective), owner, generated);
    }

    /// <summary>Generates an owner password: 32 random bytes as base64url without padding (FR-PDF-366).</summary>
    /// <param name="random">The source of the bytes.</param>
    /// <returns>43 ASCII characters.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="random"/> is <see langword="null"/>.</exception>
    public static string GenerateOwnerPassword(SecurityRandom random)
    {
        ArgumentNullException.ThrowIfNull(random);
        Span<byte> bytes = stackalloc byte[GeneratedOwnerPasswordBytes];
        random.Fill(bytes);
        string text = Base64Url.EncodeToString(bytes);
        CryptographicOperations.ZeroMemory(bytes);
        return text;
    }

    private static bool SamePassword(int revision, string user, string owner)
    {
        if (revision >= 6)
        {
            return string.Equals(user, owner, StringComparison.Ordinal);
        }

        // Revisions 2 to 4: only the first 32 characters count (PDFDocEncoding is one byte per character), and Algorithm 3 uses the
        // user password when the owner password is empty.
        const int Limit = StandardSecurityR2R4.MaxPasswordLength;
        ReadOnlySpan<char> userPart = user.AsSpan(0, Math.Min(user.Length, Limit));
        ReadOnlySpan<char> ownerPart = owner.AsSpan(0, Math.Min(owner.Length, Limit));
        return ownerPart.IsEmpty || userPart.SequenceEqual(ownerPart);
    }

    private static void RequireRevision(int revision)
    {
        if (revision is not (2 or 3 or 4 or 6))
        {
            throw new ArgumentOutOfRangeException(nameof(revision), revision, "The revision must be 2, 3, 4 or 6.");
        }
    }

    private static void RequireDefined(PdfPermissions permissions)
    {
        if (((int)permissions & ~DefinedFlags) != 0)
        {
            throw new ArgumentOutOfRangeException(nameof(permissions), permissions, "The permissions contain a bit that PdfPermissions does not define.");
        }
    }
}

/// <summary>The values that <see cref="PermissionPolicy.Resolve"/> produces for the security handler.</summary>
/// <remarks>The owner password is secret: <see cref="ToString"/> does not show it (FR-PDF-377).</remarks>
internal sealed class PermissionPolicyResult
{
    /// <summary>Initializes the result.</summary>
    /// <param name="revision">The revision of the handler.</param>
    /// <param name="permissions">The permissions after the policy, including any forced flag.</param>
    /// <param name="permissionBits">The signed 32-bit <c>/P</c> value.</param>
    /// <param name="ownerPassword">The owner password, given or generated.</param>
    /// <param name="ownerPasswordGenerated">Whether the owner password was generated.</param>
    public PermissionPolicyResult(int revision, PdfPermissions permissions, int permissionBits, string ownerPassword, bool ownerPasswordGenerated)
    {
        Revision = revision;
        Permissions = permissions;
        PermissionBits = permissionBits;
        OwnerPassword = ownerPassword;
        OwnerPasswordGenerated = ownerPasswordGenerated;
    }

    /// <summary>Gets the revision of the handler: 2, 3, 4 or 6.</summary>
    public int Revision { get; }

    /// <summary>Gets the permissions after the policy, including a flag that an accessibility profile forced.</summary>
    public PdfPermissions Permissions { get; }

    /// <summary>Gets the signed 32-bit <c>/P</c> value.</summary>
    public int PermissionBits { get; }

    /// <summary>Gets the owner password, given or generated; revisions 2 to 4 encode it as PDFDocEncoding and revision 6 prepares it with SASLprep.</summary>
    public string OwnerPassword { get; }

    /// <summary>Gets a value that tells whether <see cref="OwnerPassword"/> was generated because the caller gave none.</summary>
    public bool OwnerPasswordGenerated { get; }

    /// <inheritdoc />
    public override string ToString()
    {
        return "PermissionPolicyResult";
    }
}
