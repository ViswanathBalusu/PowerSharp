// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System.Collections.Generic;

namespace PowerSharp.Packaging.Opc;

/// <summary>One XML signature part of a package and what its structure says it covers (ECMA-376-2:2021 clause 12, FR-PKG-207).</summary>
/// <param name="Part">The name of the signature part, for example <c>/_xmlsignatures/sig1.xml</c>.</param>
/// <param name="SignedParts">
/// The distinct parts that the signature's package manifest references, in the order of the references. A reference to a relationships part
/// lists the relationships part, whose relationships are the ones the reference selects. Empty when <see cref="SignedPartsKnown"/> is
/// <see langword="false"/>.
/// </param>
/// <param name="CertificateParts">The existing certificate parts that the signature part's relationships refer to, in the order of the relationships.</param>
/// <param name="SignedPartsKnown">
/// <see langword="false"/> when the signature part could not be read: it is missing, is not well-formed XML or is not an XML signature. The
/// package layer then cannot tell what it covers, and treats it as covering everything.
/// </param>
public sealed record PackageSignature(
    PartName Part,
    IReadOnlyList<PartName> SignedParts,
    IReadOnlyList<PartName> CertificateParts,
    bool SignedPartsKnown);
