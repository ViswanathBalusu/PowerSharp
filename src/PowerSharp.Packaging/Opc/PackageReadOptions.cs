// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Collections.Generic;
using PowerSharp.Packaging.Zip;
using PowerSharp.Primitives.Blobs;

namespace PowerSharp.Packaging.Opc;

/// <summary>
/// The options for opening an OPC package with <see cref="OpcPackage.Open(Primitives.Blobs.PackageSource, PackageReadOptions, Primitives.Operations.OperationScope)"/>
/// (spec 06 section 3.3).
/// </summary>
/// <remarks>
/// The record is immutable; change a copy with a <c>with</c> expression. The limits, the diagnostics and the cancellation of a read come from the
/// operation scope, not from these options.
/// </remarks>
public sealed record PackageReadOptions
{
    /// <summary>Gets the options with every member at its default.</summary>
    public static PackageReadOptions Default { get; } = new();

    /// <summary>
    /// Gets when a damaged archive is rebuilt from its local file headers (FR-PKG-080 to FR-PKG-082). The default is
    /// <see cref="ZipRecoveryMode.OnFailure"/>. Any value other than <see cref="ZipRecoveryMode.Off"/> also lets a package whose
    /// <c>[Content_Types].xml</c> is missing or unreadable open with inferred content types and PS0626 as a warning (FR-PKG-136); with
    /// <see cref="ZipRecoveryMode.Off"/> such a package fails with PS0626.
    /// </summary>
    public ZipRecoveryMode Recovery { get; init; } = ZipRecoveryMode.OnFailure;

    /// <summary>
    /// Gets the relationship types that the format reader knows, spelled as the format spells them (FR-PKG-156). A type in a relationships part
    /// that matches one of them only when the case of letters is ignored is read as the known type and reported with PS0634. The default is
    /// <see langword="null"/>: no type is known and every type is kept as written.
    /// </summary>
    public IReadOnlyCollection<string>? KnownRelationshipTypes { get; init; }

    /// <summary>
    /// Gets a value indicating whether Strict relationship types of the Office document vocabulary are read as their Transitional counterparts
    /// (FR-PKG-302), in the package relationships and in those of every part; <see cref="Relationship.OriginalType"/> keeps the written type. The
    /// default is <see langword="false"/>: types are kept as written until the writer maps them back (FR-PKG-304, FR-PKG-307). Format readers that
    /// look for relationships by Transitional type set it. The conformance class (<see cref="OpcPackage.Conformance"/>) does not depend on it.
    /// </summary>
    public bool NormalizeStrictRelationshipTypes { get; init; }

    /// <summary>
    /// Gets the policy of the blob store that holds the content written to the parts of the package (FR-PKG-183): how much of it stays in memory
    /// and whether the rest may go to temporary files. Parts that are not written stay in the source and take none of it. The default is
    /// <see cref="BlobStoreOptions.Default"/>.
    /// </summary>
    public BlobStoreOptions Blobs { get; init; } = BlobStoreOptions.Default;

    /// <summary>Checks the options.</summary>
    /// <exception cref="ArgumentException">
    /// <see cref="Recovery"/> is not a member of <see cref="ZipRecoveryMode"/>, or <see cref="Blobs"/> is <see langword="null"/> or invalid;
    /// <see cref="ArgumentException.ParamName"/> names the property.
    /// </exception>
    public void Validate()
    {
        if (!Enum.IsDefined(Recovery))
        {
            throw new ArgumentException("The recovery mode is not a member of ZipRecoveryMode.", nameof(Recovery));
        }

        if (Blobs is null)
        {
            throw new ArgumentException("The blob store options must not be null.", nameof(Blobs));
        }

        try
        {
            Blobs.Validate();
        }
        catch (ArgumentException exception)
        {
            throw new ArgumentException("The blob store options are invalid: " + exception.Message, nameof(Blobs), exception);
        }
    }

    /// <summary>Gets a value indicating whether a missing or unreadable content-types stream is recovered by inference (FR-PKG-136).</summary>
    internal bool RecoverContentTypes => Recovery != ZipRecoveryMode.Off;
}
