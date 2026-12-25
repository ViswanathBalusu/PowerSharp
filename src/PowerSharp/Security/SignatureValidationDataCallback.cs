// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System.Collections.Generic;
using System.Security.Cryptography.X509Certificates;
using System.Threading;
using System.Threading.Tasks;

namespace PowerSharp.Security;

/// <summary>
/// Obtains the validation data of certificates for a signature of level B-LT or B-LTA (FR-SEC-146). It is called once with the certificate of the signer and
/// once with the certificates of its time-stamp. The library never opens a network connection; the caller does.
/// </summary>
/// <param name="chain">The certificates, the one that signed first. They are valid only during the call.</param>
/// <param name="cancellationToken">A token that cancels the work.</param>
/// <returns>The data; its lists may be empty.</returns>
public delegate ValueTask<SignatureValidationData> SignatureValidationDataCallback(IReadOnlyList<X509Certificate2> chain, CancellationToken cancellationToken);
