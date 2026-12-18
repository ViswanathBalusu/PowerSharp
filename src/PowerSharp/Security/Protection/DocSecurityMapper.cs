// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;

namespace PowerSharp.Security.Protection;

/// <summary>
/// Maps "read-only recommended", "password protected" and "mark as final" onto the document properties that carry them (spec 32 section 4.6, FR-SEC-096,
/// FR-SEC-097, FR-SEC-098, SR-SEC-008).
/// </summary>
/// <remarks>
/// <para>
/// <b>DocSecurity.</b> The extended property <c>DocSecurity</c> of <c>docProps/app.xml</c> and <c>PIDSI_DOC_SECURITY</c> of the PPT summary information
/// are one integer bit field in the model, <see cref="ExtendedProperties.DocSecurity"/> (the PPTX and PPT mappers write it as an integer and as
/// <c>VT_I4</c>, SR-SEC-008): bit 1 is "password protected", bit 2 "read-only recommended", bit 4 "read-only enforced" and bit 8 "locked for annotations".
/// Setting or clearing one bit leaves every other bit, including bits that no flag names, as the file had them; <see langword="null"/>, which means the
/// file has no such property, is left alone when a bit is cleared and becomes the bit when it is set (FR-SEC-096). Whether PowerPoint honours bit 2 is
/// open question 3 of chapter 32; the model flag exists either way.
/// </para>
/// <para>
/// <b>Password protection.</b> Bit 1 follows the package, not the model: <see cref="ForSave"/> gives the value that a writer stores for a package that is
/// encrypted or not (FR-SEC-098) and never changes the model, so that saving does not mutate the presentation.
/// </para>
/// <para>
/// <b>Mark as final.</b> A presentation is marked as final when its custom property <c>_MarkAsFinal</c> is a Boolean that is true (PowerPoint stores it as
/// <c>vt:bool</c> in <c>docProps/custom.xml</c> and as <c>VT_BOOL</c> in the PPT user-defined properties). Marking also sets the core property
/// <c>contentStatus</c> to <c>Final</c> and hands the status it replaced back to the caller, who keeps it to restore it when the mark is cleared
/// (FR-SEC-097). Clearing removes the property, and restores the previous status only while the status is still <c>Final</c>; a status that someone
/// changed after marking is left alone. When the previous status is not known, as for a file that was already final when it was loaded, clearing removes the
/// status <c>Final</c>.
/// </para>
/// <para>The members do not read or write files: they edit <see cref="DocumentProperties"/>, which the format mappers read and write. Each edit is one mutation.</para>
/// </remarks>
internal static class DocSecurityMapper
{
    /// <summary>Bit 1 of <c>DocSecurity</c>: the document is password protected.</summary>
    internal const int PasswordProtectedBit = 1;

    /// <summary>Bit 2 of <c>DocSecurity</c>: the document recommends being opened read-only.</summary>
    internal const int ReadOnlyRecommendedBit = 2;

    /// <summary>Bit 4 of <c>DocSecurity</c>: the document is to be opened read-only, enforced by the application.</summary>
    internal const int ReadOnlyEnforcedBit = 4;

    /// <summary>Bit 8 of <c>DocSecurity</c>: the document is locked for annotations.</summary>
    internal const int LockedForAnnotationsBit = 8;

    /// <summary>The name of the custom property that marks a presentation as final.</summary>
    internal const string MarkAsFinalName = "_MarkAsFinal";

    /// <summary>The content status that goes with the mark.</summary>
    internal const string FinalStatus = "Final";

    /// <summary>Gets whether bit 2 of <c>DocSecurity</c> is set (FR-SEC-096).</summary>
    /// <param name="properties">The document properties.</param>
    /// <returns><see langword="true"/> when the presentation recommends being opened read-only.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="properties"/> is <see langword="null"/>.</exception>
    internal static bool GetReadOnlyRecommended(DocumentProperties properties)
    {
        ArgumentNullException.ThrowIfNull(properties);
        return HasBit(properties.Extended.DocSecurity, ReadOnlyRecommendedBit);
    }

    /// <summary>Sets or clears bit 2 of <c>DocSecurity</c> and keeps every other bit (FR-SEC-096).</summary>
    /// <param name="properties">The document properties.</param>
    /// <param name="value"><see langword="true"/> to recommend read-only opening.</param>
    /// <returns><see langword="true"/> when the value of <c>DocSecurity</c> changed.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="properties"/> is <see langword="null"/>.</exception>
    internal static bool SetReadOnlyRecommended(DocumentProperties properties, bool value)
    {
        ArgumentNullException.ThrowIfNull(properties);
        return SetBit(properties.Extended, ReadOnlyRecommendedBit, value);
    }

    /// <summary>Gets whether bit 1 of <c>DocSecurity</c> is set, which is what a file that was loaded says about its own package.</summary>
    /// <param name="properties">The document properties.</param>
    /// <returns><see langword="true"/> when the stored value has the password-protected bit.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="properties"/> is <see langword="null"/>.</exception>
    internal static bool GetPasswordProtected(DocumentProperties properties)
    {
        ArgumentNullException.ThrowIfNull(properties);
        return HasBit(properties.Extended.DocSecurity, PasswordProtectedBit);
    }

    /// <summary>
    /// Gives the value of <c>DocSecurity</c> that a writer stores: bit 1 is set when the saved package is encrypted and cleared otherwise, and every other
    /// bit is kept (FR-SEC-098). A presentation without the property that is saved unencrypted keeps having none.
    /// </summary>
    /// <param name="stored">The value in the model, or <see langword="null"/> when the presentation has none.</param>
    /// <param name="isEncrypted">Whether the package that is written is encrypted.</param>
    /// <returns>The value to write, or <see langword="null"/> to write no <c>DocSecurity</c>.</returns>
    internal static int? ForSave(int? stored, bool isEncrypted)
    {
        if (isEncrypted)
        {
            return (stored ?? 0) | PasswordProtectedBit;
        }

        return stored is { } value ? value & ~PasswordProtectedBit : null;
    }

    /// <summary>Gets whether the presentation is marked as final: <c>_MarkAsFinal</c> is a Boolean custom property that is true (FR-SEC-097).</summary>
    /// <param name="properties">The document properties.</param>
    /// <returns><see langword="true"/> when it is marked; a property of another type or with the value false does not mark it.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="properties"/> is <see langword="null"/>.</exception>
    internal static bool GetMarkedAsFinal(DocumentProperties properties)
    {
        ArgumentNullException.ThrowIfNull(properties);
        return properties.Custom.TryGet(MarkAsFinalName, out CustomProperty? property) && property.Value.TryGet(out bool marked) && marked;
    }

    /// <summary>
    /// Marks the presentation as final: <c>_MarkAsFinal</c> becomes the Boolean true and the content status becomes <c>Final</c> (FR-SEC-097). Marking a
    /// presentation that is marked and has the status changes nothing.
    /// </summary>
    /// <param name="properties">The document properties.</param>
    /// <returns>
    /// The content status that was replaced, for <see cref="ClearMarkedAsFinal"/>; <see langword="null"/> when there was none, when it already was
    /// <c>Final</c>, or when nothing was replaced.
    /// </returns>
    /// <exception cref="ArgumentNullException"><paramref name="properties"/> is <see langword="null"/>.</exception>
    internal static string? SetMarkedAsFinal(DocumentProperties properties)
    {
        ArgumentNullException.ThrowIfNull(properties);
        string? previous = null;
        string? status = properties.Core.ContentStatus;
        if (!IsFinalStatus(status))
        {
            previous = status;
            properties.Core.ContentStatus = FinalStatus;
        }

        if (!GetMarkedAsFinal(properties))
        {
            _ = properties.Custom.Set(MarkAsFinalName, PropertyValue.From(true));
        }

        return previous;
    }

    /// <summary>
    /// Clears the mark: <c>_MarkAsFinal</c> is removed, and a content status that still is <c>Final</c> goes back to <paramref name="previousContentStatus"/>,
    /// which is no status at all when that is <see langword="null"/> (FR-SEC-097). A status that someone changed after marking is left alone.
    /// </summary>
    /// <param name="properties">The document properties.</param>
    /// <param name="previousContentStatus">What <see cref="SetMarkedAsFinal"/> returned, or <see langword="null"/> when it is not known.</param>
    /// <returns><see langword="true"/> when the properties changed.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="properties"/> is <see langword="null"/>.</exception>
    internal static bool ClearMarkedAsFinal(DocumentProperties properties, string? previousContentStatus)
    {
        ArgumentNullException.ThrowIfNull(properties);
        bool changed = properties.Custom.Remove(MarkAsFinalName);
        if (IsFinalStatus(properties.Core.ContentStatus))
        {
            properties.Core.ContentStatus = IsFinalStatus(previousContentStatus) ? null : previousContentStatus;
            changed = true;
        }

        return changed;
    }

    // The status is compared ignoring case, as PowerPoint reads it.
    private static bool IsFinalStatus(string? status)
    {
        return string.Equals(status, FinalStatus, StringComparison.OrdinalIgnoreCase);
    }

    private static bool HasBit(int? stored, int bit)
    {
        return stored is { } value && (value & bit) != 0;
    }

    private static bool SetBit(ExtendedProperties extended, int bit, bool value)
    {
        int? stored = extended.DocSecurity;
        int? updated;
        if (value)
        {
            updated = (stored ?? 0) | bit;
        }
        else
        {
            updated = stored is { } current ? current & ~bit : null;
        }

        if (updated == stored)
        {
            return false;
        }

        extended.DocSecurity = updated;
        return true;
    }
}
