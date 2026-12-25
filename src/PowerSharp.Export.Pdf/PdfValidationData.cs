// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System.Collections.Generic;

namespace PowerSharp.Export.Pdf;

/// <summary>What the validation of a signature needs later, when the certificates have expired and their issuers may be gone (FR-PDF-465).</summary>
/// <param name="Certificates">DER certificates: those of the chain, and those of the issuers of the responses and lists.</param>
/// <param name="OcspResponses">DER <c>OCSPResponse</c> values.</param>
/// <param name="Crls">DER certificate revocation lists.</param>
public sealed record PdfValidationData(IReadOnlyList<byte[]> Certificates, IReadOnlyList<byte[]> OcspResponses, IReadOnlyList<byte[]> Crls);
