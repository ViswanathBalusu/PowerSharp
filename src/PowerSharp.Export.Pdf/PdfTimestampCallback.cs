// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Threading;
using System.Threading.Tasks;

namespace PowerSharp.Export.Pdf;

/// <summary>Sends an RFC 3161 request to a time-stamping authority and returns its response. The library never opens a network connection; the caller does (FR-PDF-464).</summary>
/// <param name="timestampRequestDer">The DER <c>TimeStampReq</c>, the body of a request with the media type <c>application/timestamp-query</c>.</param>
/// <param name="ct">A token that cancels the request.</param>
/// <returns>The DER <c>TimeStampResp</c>.</returns>
public delegate ValueTask<byte[]> PdfTimestampCallback(ReadOnlyMemory<byte> timestampRequestDer, CancellationToken ct);
