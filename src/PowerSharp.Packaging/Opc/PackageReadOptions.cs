// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Collections.Generic;
using PowerSharp.Packaging.Zip;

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

    /// <summary>Checks the options.</summary>
    /// <exception cref="ArgumentException"><see cref="Recovery"/> is not a member of <see cref="ZipRecoveryMode"/>; <see cref="ArgumentException.ParamName"/> names the property.</exception>
    public void Validate()
    {
        if (!Enum.IsDefined(Recovery))
        {
            throw new ArgumentException("The recovery mode is not a member of ZipRecoveryMode.", nameof(Recovery));
        }
    }

    /// <summary>Gets a value indicating whether a missing or unreadable content-types stream is recovered by inference (FR-PKG-136).</summary>
    internal bool RecoverContentTypes => Recovery != ZipRecoveryMode.Off;
}
