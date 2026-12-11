// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Globalization;
using System.IO;
using PowerSharp.Primitives.Diagnostics;
using PowerSharp.Primitives.Limits;
using PowerSharp.Primitives.Operations;

namespace PowerSharp.Packaging.Opc;

/// <summary>
/// The thumbnail part of a package: the small image that file managers show, which the package refers to with a package relationship of type
/// <see cref="RelationshipType"/> (ECMA-376-2:2021 clause 10.1.3, FR-PKG-206, SR-PKG-009).
/// </summary>
/// <remarks>
/// <para>
/// The thumbnail is an ordinary part to the rest of the package layer: its bytes are an opaque blob (<see cref="ReadBlob"/> reads them within
/// the limits, and the caller writes new bytes into the part the package holds), and its content type is the one the content-types stream
/// declares. This type finds the part through the package relationships (<see cref="Find"/>) and decides where a replacement goes
/// (<see cref="Replace"/>): the part that is referred to now, or a new part at <see cref="DefaultPartName"/> with a new package
/// relationship when the package has no thumbnail.
/// </para>
/// <para>
/// The relationship type is compared case-sensitively (FR-PKG-156). Of several thumbnail relationships the first internal one that resolves to
/// a part name is the thumbnail; the others are left alone.
/// </para>
/// </remarks>
/// <param name="Part">The name of the thumbnail part.</param>
/// <param name="RelationshipId">The identifier of the package relationship that refers to the part.</param>
/// <param name="ContentType">The declared content type of the part, or <see langword="null"/> when the content-types stream declares none for it.</param>
public sealed record PackageThumbnail(PartName Part, string RelationshipId, string? ContentType)
{
    /// <summary>The relationship type of the thumbnail (SR-PKG-009).</summary>
    public const string RelationshipType = "http://schemas.openxmlformats.org/package/2006/relationships/metadata/thumbnail";

    /// <summary>The content type of a thumbnail that is created without a content type of its own: JPEG, as PowerPoint writes it.</summary>
    public const string DefaultContentType = "image/jpeg";

    private const string DefaultPartNameText = "/docProps/thumbnail.jpeg";

    // Candidates after the default name; a package with this many unrelated thumbnails has no use for one more.
    private const int MaxNameCandidates = 10_000;

    private static readonly PartName s_defaultPartName = PartName.Parse(DefaultPartNameText);

    /// <summary>Gets the name of the part that is created when a writer adds a thumbnail to a package that has none: <c>/docProps/thumbnail.jpeg</c> (FR-PKG-206).</summary>
    public static PartName DefaultPartName => s_defaultPartName;

    /// <summary>
    /// Gets a value indicating whether <see cref="Replace"/> decided that the part does not exist yet, so that the caller has to add it (and its
    /// content-type declaration). It is <see langword="false"/> for a thumbnail that <see cref="Find"/> returns.
    /// </summary>
    public bool IsNew { get; init; }

    /// <summary>Finds the thumbnail of a package.</summary>
    /// <param name="packageRelationships">The package relationships.</param>
    /// <param name="contentTypes">The content types of the package, for the declared content type of the part.</param>
    /// <param name="partExists">
    /// The check that tells whether a part exists in the package, or <see langword="null"/> to treat every part as existing. A relationship
    /// whose part does not exist (a dangling relationship, FR-PKG-154) does not give a thumbnail. The function must not throw.
    /// </param>
    /// <returns>The thumbnail, or <see langword="null"/> when the package has none.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="packageRelationships"/> or <paramref name="contentTypes"/> is <see langword="null"/>.</exception>
    public static PackageThumbnail? Find(RelationshipCollection packageRelationships, ContentTypeMap contentTypes, Func<PartName, bool>? partExists = null)
    {
        ArgumentNullException.ThrowIfNull(packageRelationships);
        ArgumentNullException.ThrowIfNull(contentTypes);
        foreach (Relationship relationship in packageRelationships.GetByType(RelationshipType))
        {
            if (relationship is { TargetMode: TargetMode.Internal, ResolvedTarget: { } part } && (partExists is null || partExists(part)))
            {
                return new PackageThumbnail(part, relationship.Id, contentTypes.GetContentType(part));
            }
        }

        return null;
    }

    /// <summary>
    /// Decides where a replacement thumbnail goes, and adds the package relationship when there is none (FR-PKG-206). With a thumbnail
    /// relationship the replacement goes to the part it refers to, which keeps its name and its relationship; without one the part is
    /// <see cref="DefaultPartName"/> (or the first of <c>/docProps/thumbnail1.jpeg</c>, <c>/docProps/thumbnail2.jpeg</c> and so on that is free, when
    /// the package holds an unrelated part at the default name), and a relationship to it is added with an allocated identifier.
    /// </summary>
    /// <param name="packageRelationships">The package relationships; a relationship is added when there is no thumbnail relationship.</param>
    /// <param name="contentType">The content type of the new image, which the caller declares for the part. It is not checked against the bytes.</param>
    /// <param name="partExists">
    /// The check that tells whether a part exists in the package, or <see langword="null"/> when that is not known: then a part that a
    /// relationship names exists and the default name is free. The function must not throw.
    /// </param>
    /// <returns>The thumbnail to write: its part, the identifier of its relationship, the given content type and <see cref="IsNew"/>.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="packageRelationships"/> or <paramref name="contentType"/> is <see langword="null"/>.</exception>
    /// <exception cref="ArgumentException"><paramref name="contentType"/> is not a media type.</exception>
    /// <exception cref="InvalidOperationException">The package holds parts at every candidate name.</exception>
    public static PackageThumbnail Replace(RelationshipCollection packageRelationships, string contentType = DefaultContentType, Func<PartName, bool>? partExists = null)
    {
        ArgumentNullException.ThrowIfNull(packageRelationships);
        ArgumentNullException.ThrowIfNull(contentType);
        if (!Opc.ContentType.TryParse(contentType, out _))
        {
            throw new ArgumentException("The content type is not a media type.", nameof(contentType));
        }

        foreach (Relationship relationship in packageRelationships.GetByType(RelationshipType))
        {
            if (relationship is { TargetMode: TargetMode.Internal, ResolvedTarget: { } part })
            {
                return new PackageThumbnail(part, relationship.Id, contentType) { IsNew = partExists is not null && !partExists(part) };
            }
        }

        PartName name = s_defaultPartName;
        if (partExists is not null)
        {
            for (int n = 1; partExists(name); n++)
            {
                if (n > MaxNameCandidates)
                {
                    throw new InvalidOperationException("The package has no free thumbnail part name.");
                }

                name = PartName.Parse(string.Create(CultureInfo.InvariantCulture, $"/docProps/thumbnail{n}.jpeg"));
            }
        }

        Relationship added = packageRelationships.AddInternal(RelationshipType, name);
        return new PackageThumbnail(name, added.Id, contentType) { IsNew = true };
    }

    /// <summary>Reads the bytes of a thumbnail part, within the limits of the operation.</summary>
    /// <param name="input">The content of the part. The method does not close it.</param>
    /// <param name="scope">The operation; <c>MaxEntryUncompressedBytes</c> limits the size of the blob.</param>
    /// <param name="part">The name of the part, for the diagnostic of a failure, or <see langword="null"/>.</param>
    /// <returns>The bytes.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="input"/> or <paramref name="scope"/> is <see langword="null"/>.</exception>
    /// <exception cref="ResourceLimitExceededException">The blob is longer than <c>MaxEntryUncompressedBytes</c> (or than an array can be).</exception>
    public static byte[] ReadBlob(Stream input, OperationScope scope, PartName? part = null)
    {
        ArgumentNullException.ThrowIfNull(input);
        ArgumentNullException.ThrowIfNull(scope);
        long limit = Math.Min(scope.Limits.MaxEntryUncompressedBytes, Array.MaxLength);
        DiagnosticLocation? location = part is { } name ? new DiagnosticLocation(PartName: name.Value) : null;

        // The length of a seekable stream is checked before anything is allocated.
        long capacity = 0;
        if (input.CanSeek)
        {
            long remaining = input.Length - input.Position;
            if (remaining > limit)
            {
                scope.Diagnostics.ThrowLimitExceeded(LimitIds.MaxEntryUncompressedBytes, limit, remaining, location);
            }

            capacity = Math.Max(remaining, 0);
        }

        using var limited = new LimitedReadStream(input, limit, LimitIds.MaxEntryUncompressedBytes, scope.Diagnostics, location, leaveOpen: true);
        using var buffer = new MemoryStream((int)capacity);
        limited.CopyTo(buffer);
        return buffer.ToArray();
    }
}
