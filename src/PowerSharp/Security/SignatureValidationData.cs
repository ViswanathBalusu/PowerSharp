// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Collections.Generic;

namespace PowerSharp.Security;

/// <summary>What the validation of a signature needs later, when its certificates have expired and their issuers may be gone (FR-SEC-146).</summary>
/// <param name="Certificates">DER certificates: those of the issuers up to the trust anchor, and those of the issuers of the responses and lists.</param>
/// <param name="OcspResponses">DER <c>OCSPResponse</c> values (RFC 6960).</param>
/// <param name="Crls">DER certificate revocation lists (RFC 5280).</param>
public sealed record SignatureValidationData(
    IReadOnlyList<ReadOnlyMemory<byte>> Certificates,
    IReadOnlyList<ReadOnlyMemory<byte>> OcspResponses,
    IReadOnlyList<ReadOnlyMemory<byte>> Crls);
