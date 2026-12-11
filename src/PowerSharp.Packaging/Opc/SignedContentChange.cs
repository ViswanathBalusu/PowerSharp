// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System.Collections.Generic;

namespace PowerSharp.Packaging.Opc;

/// <summary>Signed content that changed since a package was loaded, as <see cref="PackageSignatureInfo.ReportSignedContentChange"/> reports it (FR-PKG-208).</summary>
/// <param name="Signatures">The signature structure of the package.</param>
/// <param name="ChangedParts">The changed signed parts, in the order of the signature structure and without duplicates. A changed relationships part counts as a changed part.</param>
/// <param name="AffectedSignatures">The signatures that cover a changed part, or whose list of signed parts could not be read.</param>
public sealed record SignedContentChange(
    PackageSignatureInfo Signatures,
    IReadOnlyList<PartName> ChangedParts,
    IReadOnlyList<PackageSignature> AffectedSignatures);
