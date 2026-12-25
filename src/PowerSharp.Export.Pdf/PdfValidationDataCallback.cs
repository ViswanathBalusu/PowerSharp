// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System.Collections.Generic;
using System.Security.Cryptography.X509Certificates;
using System.Threading;
using System.Threading.Tasks;

namespace PowerSharp.Export.Pdf;

/// <summary>
/// Obtains the validation data of certificates for a signature of level B-LT or B-LTA (FR-PDF-465). It is called once with the certificates of the signer and
/// once with those of the time-stamp. The library never opens a network connection; the caller does.
/// </summary>
/// <param name="chain">The certificates, the one that signed first.</param>
/// <param name="ct">A token that cancels the work.</param>
/// <returns>The data; its lists may be empty.</returns>
public delegate ValueTask<PdfValidationData> PdfValidationDataCallback(IReadOnlyList<X509Certificate2> chain, CancellationToken ct);
