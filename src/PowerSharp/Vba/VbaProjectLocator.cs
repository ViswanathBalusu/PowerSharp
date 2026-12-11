// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Collections.Generic;
using PowerSharp.Primitives.Blobs;

namespace PowerSharp.Vba;

/// <summary>
/// A relationship of the main part of an OOXML package, as the VBA locator needs to see it (spec 33 FR-VBA-001).
/// </summary>
/// <param name="Type">The relationship type URI, compared ordinally.</param>
/// <param name="TargetPartName">The absolute part name that the relationship targets, already resolved against the main part.</param>
/// <param name="IsExternal">Whether the relationship has <c>TargetMode="External"</c>, in which case it names no part of the package.</param>
internal readonly record struct VbaPackageRelationship(string Type, string TargetPartName, bool IsExternal);

/// <summary>
/// The narrow view of an OOXML package that finds the VBA project part: the relationships of the main part, the content type of
/// a part and the bytes of a part. The package reader of spec 06 (the relationships and content-types readers of T06.02.04 and
/// T06.02.06) implements it when the PPTX reader attaches the project; until then tests implement it over constructed bytes.
/// </summary>
internal interface IVbaPackageView
{
    /// <summary>Gets the relationships of the main (presentation) part in document order.</summary>
    IReadOnlyList<VbaPackageRelationship> MainPartRelationships { get; }

    /// <summary>Returns the content type of a part.</summary>
    /// <param name="partName">The absolute part name.</param>
    /// <returns>The content type with any parameters, or <see langword="null"/> when the part has none or does not exist.</returns>
    string? GetContentType(string partName);

    /// <summary>Returns the bytes of a part.</summary>
    /// <param name="partName">The absolute part name.</param>
    /// <returns>The content of the part, or <see langword="null"/> when the package has no such part.</returns>
    IBlobSource? GetPart(string partName);
}

/// <summary>
/// Finds the bytes of a VBA project without reading them: the <c>vbaProject.bin</c> part of an OOXML package, or the
/// <c>VbaProjectStg</c> bytes that the PPT reader located (spec 33 section 4.1, FR-VBA-001, FR-VBA-002, FR-VBA-003).
/// </summary>
/// <remarks>
/// <para>
/// Locating reads no project content: it follows the relationships and the content types of the package and hands back the
/// blob source of the part. A package or presentation without a project, a project part that is empty and a relationship that does
/// not lead to a part of the macro-enabled content type all give <see langword="null"/>, which is the absence of a project
/// (FR-VBA-003). <see cref="VbaProjectReader"/> opens the bytes as a compound file when the project is first asked for (FR-VBA-004).
/// </para>
/// <para>
/// A relationship that is external, whose target is not a part of the package, or whose part has another content type than
/// <see cref="ContentType"/> is skipped (the media type is compared without parameters and ignoring case); the first
/// relationship in document order that satisfies all three wins. This follows FR-VBA-001 to the letter: the relationship type alone
/// does not make a part a VBA project.
/// </para>
/// </remarks>
internal static class VbaProjectLocator
{
    /// <summary>The relationship type from the main part to the VBA project (SR-VBA-008).</summary>
    internal const string RelationshipType = "http://schemas.microsoft.com/office/2006/relationships/vbaProject";

    /// <summary>The content type of the <c>vbaProject.bin</c> part (SR-VBA-007).</summary>
    internal const string ContentType = "application/vnd.ms-office.vbaProject";

    /// <summary>Finds the VBA project part of an OOXML package.</summary>
    /// <param name="package">The view of the package.</param>
    /// <returns>The bytes of the project part, or <see langword="null"/> when the presentation has no VBA project.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="package"/> is <see langword="null"/>.</exception>
    internal static IBlobSource? FindInPackage(IVbaPackageView package)
    {
        ArgumentNullException.ThrowIfNull(package);
        IReadOnlyList<VbaPackageRelationship> relationships = package.MainPartRelationships;
        for (int index = 0; index < relationships.Count; index++)
        {
            VbaPackageRelationship relationship = relationships[index];
            if (relationship.IsExternal || !string.Equals(relationship.Type, RelationshipType, StringComparison.Ordinal))
            {
                continue;
            }

            if (!IsProjectContentType(package.GetContentType(relationship.TargetPartName)))
            {
                continue;
            }

            IBlobSource? part = package.GetPart(relationship.TargetPartName);
            if (part is null)
            {
                continue;
            }

            return part.Length == 0 ? null : part;
        }

        return null;
    }

    /// <summary>Takes the <c>VbaProjectStg</c> bytes that the PPT reader located (FR-VBA-002).</summary>
    /// <param name="storage">The bytes of the VBA storage, or <see langword="null"/> when the file has none.</param>
    /// <returns>The same source, or <see langword="null"/> when there is no storage or it is empty.</returns>
    internal static IBlobSource? FromPptStorage(IBlobSource? storage)
    {
        return storage is null || storage.Length == 0 ? null : storage;
    }

    /// <summary>Returns whether a content type, with or without parameters, is the VBA project content type.</summary>
    /// <param name="contentType">The content type, or <see langword="null"/>.</param>
    /// <returns><see langword="true"/> when the media type is <see cref="ContentType"/>.</returns>
    internal static bool IsProjectContentType(string? contentType)
    {
        if (contentType is null)
        {
            return false;
        }

        ReadOnlySpan<char> mediaType = contentType.AsSpan();
        int parameters = mediaType.IndexOf(';');
        if (parameters >= 0)
        {
            mediaType = mediaType[..parameters];
        }

        return mediaType.Trim().Equals(ContentType, StringComparison.OrdinalIgnoreCase);
    }
}
